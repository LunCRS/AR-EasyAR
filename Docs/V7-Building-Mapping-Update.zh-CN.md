# V7 建筑映射更新（2026-12-02）

## 结果

按用户提供的《V7建筑类型与模型类别映射.xlsx》更新了实际建筑奖励映射。40 个识别类别中，38 类可发放建筑，共覆盖 83 种 V7 资产；“天”和“黑天鹅”只显示识别结果，不发放建筑。新增 47 个模型包装，建筑目录由 69 项增至 116 项。

- 跑道：新增 `12 红色跑道`，进入 `track` 池。
- 物质塔：按表接入 `79 BinAltar`，进入 `utility` 池；保留表中“待确认”的状态和外观确认备注。
- 商铺、地毯、室内地面、座椅、栏杆、树、桌、水泥路、水面、石头、石头地面、管道、绿植、花、草地、键盘扩展为表中指定的多种造型。
- `41 苹果`、`69 塑料半透明墙`、`76 邮箱`、`80 BlackCat` 不进入本次识别奖励映射。历史资产仍保留。
- 旧目录 69 项的原有内容、顺序、StableId 和 Prefab 引用保留，新增项全部追加；没有重写旧 Prefab。

## 实现方式

1. `Tools/update_v7_building_mapping.py` 使用 openpyxl 只读提取附件的“映射表”，核对 40 个模型索引和标签，解析每一项 V7 序号与名称，匹配项目中 `Assets/Scenes/MonumentCourtyards` 的真实 Prefab GUID。写入前检查序号唯一、候选完整、标签一致和稳定 ID 唯一。
2. `V7BuildingMapping.json` 保存来源文件名及 SHA-256、全部 40 类候选 GUID、状态、备注和原有稳定 ID。它是可审阅的导入清单，不在运行时加载。
3. `BuildingNormalizationSeed.json` 追加缺少的 47 项。同一识别细类使用同一个 BuildingId，每种新增造型使用 `v7-三位V7序号` VariantId，例如座椅 `jhyx40.chair/v7-030`。
4. `BuildingCatalogGenerator.GenerateMissing()` 复用已有 Prefab，只生成缺少的包装，然后刷新实际运行时目录。新包装引用原始 V7 模型，按包围盒归一化到一个格子，底部落地，并附加地面元数据及 BoxCollider。
5. 运行时沿用现有 `EnvironmentBuildingPool`：环境快照中的建筑池先筛选到实际命中的细类，再随机选择该细类的模型变体。例如识别座椅只会从表中的 5 种座椅资产中选择，同池其他类别不会混入。
6. `jhyx40.json` 启用物质塔和跑道，其余模型标签顺序、识别阈值及推理配置沿用原值。

## 修改的已有文件（7 个）

| 文件 | 修改内容 |
| --- | --- |
| `Assets/CityBuilder/Editor/BuildingNormalizationSeed.json` | 追加 47 个候选包装条目，原有条目保持原值及顺序。 |
| `Assets/CityBuilder/Resources/CityBuilderBuildings/Catalog.asset` | 追加 47 项实际可抽取的建筑模型引用。 |
| `Assets/IndependentFeatures/Resources/CityBuilderRecognition/jhyx40.json` | 物质塔映射到 utility，跑道映射到 track。 |
| `Assets/CityBuilder/Editor/BuildingCatalogGenerator.cs` | 新增仅生成缺失包装的入口，复用已有 Prefab，统一目录条目创建。 |
| `Assets/CityBuilder/Editor/Update20261130Checks.cs` | 同步 38 类、16 池、116 项断言；核对全部 Excel 候选 GUID 和旧稳定 ID；新增应用映射并验收的菜单。当前报告改写到新文件，保留历史验证报告。 |
| `Assets/CityBuilder/Editor/CityOnlineEntryChecks.cs` | 目录数量更新为 116，唯一性断言随目录长度检查。 |
| `Docs/Validation/NormalizedBuildings.txt` | 更新生成记录：66 个原有包装复用，47 个新包装生成。 |

## 新增文件

- 下表的 47 个 `.prefab`，每个都新增对应的 `.prefab.meta`（共 94 个文件）。
- 新目录元数据：`Assets/CityBuilder/Buildings/Normalized/jhyx40.tower.meta`、`jhyx40.track.meta`。
- 映射清单：`Assets/CityBuilder/Editor/V7BuildingMapping.json` 及其 `.meta`。
- Excel 导入工具：`Tools/update_v7_building_mapping.py`。
- 验证报告：`Docs/Validation/V7BuildingMapping-Checks.txt`。
- 本说明：`Docs/V7-Building-Mapping-Update.zh-CN.md`。

共新增 101 个文件，其中 96 个为 Unity 模型及相关元数据。未修改原始 Excel，也未复制附件进入工程。

## 已完成验证

- Unity `2022.3.53f1c1` 批处理执行 `CityBuilder.Editor.Update20261130Checks.ApplyMappingAndValidate` 成功，包含脚本编译、47 个模型生成、713 项集成断言。
- 逐类校验全部 40 类、83 个源资产的 GUID 和建筑池；模拟单类别识别并执行实际建筑抽取；“天”和“黑天鹅”没有建筑奖励。
- 校验每个映射包装的源 GUID、地面元数据和碰撞体；抽取模型的尺寸、底部轴点、材质与 Shader 检查通过。
- 真实 40 类 TFLite CPU 推理成功，输出维度 `[1,40]`、概率范围及总和检查通过。
- 现有存档快照往返检查 18 项通过。
- 对比 Git 基线确认旧目录 69 项文本内容逐字保留，旧 Seed 条目未改；再次导入新增 0 项，没有重复模型。
- `git diff --check` 通过。Unity 日志：`Logs/V7BuildingMapping-Unity.log`（本地忽略文件）。本次未做 Android 打包或真机相机测试。

## 如何验收

1. 使用 Unity 2022.3.53f1c1 打开工程，等待编译完成。
2. 执行菜单 `Tools > City Builder > Buildings > Apply V7 Mapping and Validate`。它会复用已有模型，并重新核对映射。Console 应出现 `[Update20261130Checks] PASS`，详细结果见 `Docs/Validation/V7BuildingMapping-Checks.txt`。
3. 在 `Assets/CityBuilder/Resources/CityBuilderBuildings/Catalog.asset` 中确认 Entries 为 116。查看本清单中新增的 Prefab，尤其 `jhyx40.track/v7-012`（跑道）和 `jhyx40.tower/v7-079`（物质塔）。物质塔需人工确认 BinAltar 外观是否符合预期，这是原表保留的待确认项。
4. 真机打开正式 EasyAR 场景并收集：重点检查跑道、商铺、座椅、树、桌和绿植；同类别可以出现表中不同造型，重复识别不保证立即遍历所有随机变体。“天”和“黑天鹅”不产生奖励。旧存档中的建筑造型应仍能正常恢复。

## 新增模型完整清单

路径均相对于工程根目录；每行均包含同路径追加 `.meta` 的 Unity 元数据文件。

| 识别类别 | V7 资产 | 新增 Prefab |
| --- | --- | --- |
| 商铺 | 85 PebbleHouse | `Assets/CityBuilder/Buildings/Normalized/jhyx40.storefront/v7-085.prefab` |
| 地毯 | 6 电梯地毯 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.carpet/v7-006.prefab` |
| 地毯 | 19 灰地毯 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.carpet/v7-019.prefab` |
| 地毯 | 45 浅棕灰色地毯 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.carpet/v7-045.prefab` |
| 室内地面 | 4 地砖 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.indoor-floor/v7-004.prefab` |
| 室内地面 | 38 木地板 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.indoor-floor/v7-038.prefab` |
| 室内地面 | 72 体育馆木地板 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.indoor-floor/v7-072.prefab` |
| 座椅 | 30 蓝塑料椅 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.chair/v7-030.prefab` |
| 座椅 | 46 软椅子蓝 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.chair/v7-046.prefab` |
| 座椅 | 47 沙发蓝 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.chair/v7-047.prefab` |
| 座椅 | 75 硬椅子红 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.chair/v7-075.prefab` |
| 栏杆 | 26 栏杆2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.railing/v7-026.prefab` |
| 栏杆 | 27 栏杆3 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.railing/v7-027.prefab` |
| 栏杆 | 28 栏杆4 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.railing/v7-028.prefab` |
| 栏杆 | 62 树底白栅栏 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.railing/v7-062.prefab` |
| 树 | 58 树底1 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.tree/v7-058.prefab` |
| 树 | 59 树底2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.tree/v7-059.prefab` |
| 树 | 60 树底3 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.tree/v7-060.prefab` |
| 树 | 61 树底4 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.tree/v7-061.prefab` |
| 树 | 63 树干 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.tree/v7-063.prefab` |
| 桌 | 11 红木桌 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.table/v7-011.prefab` |
| 桌 | 17 饭桌 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.table/v7-017.prefab` |
| 桌 | 39 木纹餐桌 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.table/v7-039.prefab` |
| 桌 | 44 浅木纹椭圆桌 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.table/v7-044.prefab` |
| 桌 | 71 梯形浅木纹方桌 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.table/v7-071.prefab` |
| 水泥路 | 18 灰地 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.cement-road/v7-018.prefab` |
| 水泥路 | 66 宿舍门口路 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.cement-road/v7-066.prefab` |
| 水泥路 | 77 砖路 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.cement-road/v7-077.prefab` |
| 水面 | 65 水（红豆汤） | `Assets/CityBuilder/Buildings/Normalized/jhyx40.water/v7-065.prefab` |
| 物质塔 | 79 BinAltar | `Assets/CityBuilder/Buildings/Normalized/jhyx40.tower/v7-079.prefab` |
| 石头 | 51 石头2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.stone/v7-051.prefab` |
| 石头 | 52 石头横阶 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.stone/v7-052.prefab` |
| 石头 | 55 石头墙面 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.stone/v7-055.prefab` |
| 石头 | 67 宿舍门口石头 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.stone/v7-067.prefab` |
| 石头 | 82 Brick | `Assets/CityBuilder/Buildings/Normalized/jhyx40.stone/v7-082.prefab` |
| 石头地面 | 54 石头路2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.stone-ground/v7-054.prefab` |
| 管道 | 8 管道2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.pipe/v7-008.prefab` |
| 绿植 | 35 绿植 蒋介石办公室 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.plants/v7-035.prefab` |
| 绿植 | 36 绿植2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.plants/v7-036.prefab` |
| 绿植 | 74 叶子 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.plants/v7-074.prefab` |
| 花 | 14 花3 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.flower/v7-014.prefab` |
| 花 | 15 花4 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.flower/v7-015.prefab` |
| 花 | 16 花5 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.flower/v7-016.prefab` |
| 花 | 86 RedFlowerPark | `Assets/CityBuilder/Buildings/Normalized/jhyx40.flower/v7-086.prefab` |
| 草地 | 3 草地2 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.grass/v7-003.prefab` |
| 跑道 | 12 红色跑道 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.track/v7-012.prefab` |
| 键盘 | 5 电梯按键 | `Assets/CityBuilder/Buildings/Normalized/jhyx40.keyboard/v7-005.prefab` |
