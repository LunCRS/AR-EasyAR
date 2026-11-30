# 社区第二步：建筑、背包、NPC 种类与城市云存档

## 交付范围与启用条件

Unity 客户端已实现城市完整快照、自动上传、入场前恢复、离线本地保存、失败重试和版本冲突处理。数据库结构以独立迁移交付，**尚未部署到 Supabase，也未做真实账号端到端读写**。

请后端负责人在原有 WILDO schema 部署后执行：

`supabase/migrations/202611290001_city_saves.sql`

此迁移新增 `city_saves` 表和 `save_city_snapshot` RPC；用户提供的 publishable key 无权创建这些结构。未部署时，客户端会显示云存档不可用；已有本地城市可以明确选择继续本机进度，新设备/无本地存档的城市不会跳过下载检查直接生成默认城市。

不需要现在打包手机或完整验收。完成后续功能后，可按本文末尾清单统一验证。

## 保存内容

| 内容 | 保存方式 |
| --- | --- |
| 建筑形状 | `StableDefinition`：稳定建筑 ID/变体 ID；兼容旧索引 `Definition`，有稳定 ID 时优先解析。 |
| 建筑位置 | 城市局部格子坐标 `Grid`，另存 `CellSize`；不保存当前手机的 AR 世界原点。 |
| 建筑颜色 | 每栋建筑的 RGBA，直接恢复最终选色。 |
| 建筑种子 | 每栋新增建筑 `HasGenerationSeed / GenerationSeed / GeneratorVersion`；旧建筑未知原种子则保持未知，不伪造。 |
| 城市种子 | `HasCitySeed / CitySeed`，新城市生成一次并保存，旧城市继承原默认生成种子。 |
| 后续采集 | `CollectionSequence`，与城市种子计算每批确定性种子；每批随机袋重置，避免依赖上次运行的内存随机状态。 |
| 背包 | 五个槽位中的建筑 ID、建筑记录及 FIFO 溢出队列顺序。 |
| NPC 种类 | 预制体名称 `Kind`，同时保存旧版 `Expression` 索引；载入时按 Kind 重新定位类型。 |
| NPC 身份 | 数量、ID、颜色序号、名字及人口增长计数；行走、行为、动画和相互交谈的瞬时状态重新开始。 |
| 其他 | 城市缩放、教程完成标记及累计放置数量。 |

建筑当前主要来自已生成的固定预制体，没有运行时按种子重建网格的生成器。因此实际复现已有建筑的依据是**稳定模型/变体 ID＋最终颜色＋位置**；种子记录生成来源并支持后续稳定扩展，不能脱离相同资产版本独自还原形状。环境识别输入也会影响新采集结果，单独的种子不代表能重放某次摄像头识别。

稳定建筑 ID、NPC 预制体名称不可随意改名或替换为不同形状，否则应增加资产版本/迁移。缺失建筑、缺失 NPC 类型或未来存档版本会停止恢复，保留原文件，不再静默生成默认城市覆盖它。

尚未拾取的采集预览不保存；拖拽中的建筑按拖拽前的归属和位置保存。没有新增旋转字段。

## 同步流程

### 手机元数据兼容修复（2026-11-29）

已复现旧版 Unity JsonUtility 会将 null 的 pendingSnapshot 写成空内联对象，重读时错误触发“Local cloud-sync metadata is unreadable”。成功同步、重启再进入城市也可能触发，并不代表城市存档或后端损坏。

客户端已改用 metadataVersion=2，待传快照作为 JSON 字符串保存，避免空对象歧义；读取旧格式时只修复无待传 ID 的空占位对象，保留 revision/baseHash，并备份原 cloud_sync.json 为带唯一后缀的 .bak。真实待上传快照保持原操作 ID；真正损坏或不支持版本仍保留并停止覆盖。

此修复需要重新打包、覆盖安装同一应用。无需执行额外 SQL，不要先清除应用数据或卸载。对应脚本 CityCloudSaveService.cs，新增回归脚本 CityCloudMetadataChecks.cs 及 .meta；15 项定向检查通过，日志 Logs/CloudMetadata-FixChecks.log。验收：同步成功后完全关闭 App 再进入同城，连续重复两次应正常且进度不变。

1. 选择城市后，在进入 AR 场景前下载云端快照，读取本机该账号/城市的存档和同步元数据。
2. 本机无修改时恢复云端；本机有待上传修改且云版本未变化时保留本机继续上传。
3. 游戏改变先写本机 `city_save.json`，约两秒后合并上传；连续修改不会不断推迟上传。
4. 写入前把待传快照和唯一 write ID 保存到 `cloud_sync.json`；上传使用 expected revision。成功后保存服务器回执和内容指纹。
5. 网络超时后重读云端 write ID，确认“服务器已写入但响应丢失”的情况，避免重复更新版本。
6. 失败保留本机数据，约 20 秒后重试。切换城市/退出登录前会尝试同步一次，再关闭当前同步任务。
7. 两端均修改时停止自动上传，返回城市列表后选择 USE CLOUD PROGRESS 或 KEEP THIS DEVICE'S PROGRESS。替换前保留 `city_before_cloud_restore.json` 或 `cloud_conflict_backup.json`。

这是单人城市快照同步，不是多人共建记录流。`city_contributions` 后续独立接入；不会把背包及私人 NPC 数据发布为访客可读取的建筑贡献。

断网/被系统杀进程时不能保证最后一次网络请求完成，但本机进度和已排队快照保留，下次选择该城市时恢复同步。删除本机数据前，应确认同步成功。冲突目前整座城市选择一个版本，不自动合并建筑与背包。

## 数据库接口

`city_saves`：`city_id` 主键、`revision`、`snapshot jsonb`、`last_write_id`、`updated_at`。

- authenticated 角色只有自己城市快照的 SELECT 权限，私有快照不因城市开放共建而公开。
- 禁止客户端直接 INSERT/UPDATE/DELETE 表；写入只走 RPC。
- RPC 校验登录用户为城市主人，锁定城市记录，检查 expected revision 后写入并递增版本。
- 相同 write ID 和相同内容重复请求返回原回执；相同 ID 不同内容拒绝。
- 版本不同返回 `CLOUD_SAVE_CONFLICT`，客户端提示人工选择。
- 快照 JSON 最大 5 MiB，检查版本及主要字段类型；Unity 额外检查建筑归属、背包引用、格子支撑和 NPC 身份。

RPC 参数：

```text
save_city_snapshot(p_city_id uuid, p_expected_revision bigint, p_snapshot jsonb, p_write_id uuid)
```

## 本轮新增文件

- `Assets/CityBuilder/Runtime/Core/CitySnapshotCodec.cs`：云快照裁剪、稳定指纹、数据完整性检查及确定性种子混合。
- `Assets/CityBuilder/Runtime/Onboarding/CityCloudSaveService.cs`：跨场景同步、持久化上传队列、恢复、冲突和备份。
- `Assets/CityBuilder/Editor/CitySnapshotChecks.cs`：JSON 往返、背包/FIFO、种子、NPC 身份及丢失回执恢复检查。
- 上述三个脚本对应 `.meta`。
- `supabase/migrations/202611290001_city_saves.sql`：后端迁移，由后端负责人执行。
- 本文档。

## 本轮修改文件

- `CitySaveData.cs`：版本从 2 升至 3，增加种子、格子大小、NPC 类型和保存成功事件；不可读/不支持版本的原存档禁止覆盖。
- `CityModel.cs`：建筑种子和 NPC Kind 的导入导出；快速采集提交时传递种子。
- `CityResidentPopulation.cs`：NPC 记录增加 Kind，恢复身份时保留。
- `EnvironmentBuildingPool.cs`：每批使用确定性种子，记录每栋建筑的抽取种子。
- `CityGameController.cs`：恢复城市种子和尺度，保存采集序号，传递建筑种子，按 Kind 恢复 NPC，异常存档停止覆盖。
- `CityBackendClient.cs`：新增快照查询、RPC 写入、回执 DTO 和响应校验。
- `CityOnboarding.cs`：选城前检查/恢复云进度，加入离线继续和冲突选择；账号请求与后台同步串行执行。
- `CityPagesUI.cs`：显示同步状态、SYNC CITY NOW，切换城市/退出前尝试同步。
- `CityModeUI.cs`：返回主页前保存并结束当前同步任务。

未新增第三方依赖，未修改模型、场景、预制体或后端现有共建表。

## 本轮必要检查

- Unity 2022.3.53f1c1 编译通过。
- `CitySnapshotChecks` 18 项检查通过：形状标识、颜色、格子、背包、溢出队列、NPC 种类、种子、数据校验、持久化上传回执。
- 日志：`Logs/Community-Step2-Checks.log`。
- SQL 文件尚未在真实 Postgres/Supabase 执行，RLS、RPC、跨设备同步和手机生命周期行为待统一联调。

## 后续统一手机验收

1. 后端先应用迁移并确认 authenticated 的原 `cities` 查询权限正常。
2. 手机 A 登录、进入城市，记录形状、改色、格子位置、背包及溢出队列；等自动同步或点击 SYNC CITY NOW，应显示 City saved to cloud。
3. 手机 B 使用相同版本资产和账号进入同城，确认建筑、背包、NPC 种类一致；NPC 无需处在相同位置/行为。
4. A 断网修改后退出重进，确认本机仍保留；恢复网络后上传，再从 B 重新进入检查。
5. A/B 各自在旧版本上修改，确认不会静默互相覆盖；回城市列表选择云端或本机版本后再继续。
6. 切换城市及账号，验证隔离；重置城市并同步，再从另一设备确认结果。
7. 退出/切后台再恢复，验证进度与上传重试；确认缺失模型或不支持版本不会覆盖原存档。
