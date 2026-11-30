# 合并后在线功能与 UI 入口恢复

## 原因与检查结论

检查时当前 HEAD 为 `41c4d14 add_UI_into_the_project`。合并前保存的 `stash@{0}`（Before checking figma_ui_arrangement merge 2026-11-30）同时包含四阶段在线工作和 V7 / 40 类建筑识别更新，但没有重新带回当前工作区。

因此不只是 UI 看不见入口：原有后端/社区新增脚本、配置、数据库迁移和二维码库均不在工作区，引导回到了本地手机号占位流程，个人页只改 PlayerPrefs，社区页还是展示占位图，存档格式也回到旧的本机版本。

本轮从 stash 恢复了对应实现、配置、检查、文档及模型依赖；stash 原件保留，未运行整包 stash pop。新分支的 CityTheme、UI 资产和 1080×2340 比例继续保留，CityModeUI 的新主题与在线调用通过三方合并组合。

恢复源含 37 个既有文件修改和 508 个先前未跟踪文件，涵盖在线功能与更新建筑池的完整依赖；这些是恢复已有工作，不是本轮新开发 545 份功能。逐文件清单见 `Docs/Validation/OnlineEntry-Restore-Manifest.json`。

14 个历史空文件占据了资源目录路径，阻止模型目录恢复；已先移动备份再恢复对应目录。原文件、恢复前既有文件与清单在 `Backups/OnlineRestore-20261130/`。没有清除本机账号/城市进度，也没有执行数据库写入。

## 四阶段接口及实际入口

| 阶段 | 已恢复接口/机制 | 用户入口 |
| --- | --- | --- |
| 1. 登录与多城市 | CityBackendClient 的 SignUp、SignIn、LoadAccount、CreateCity、SelectCity、会话恢复，CitySessionStore 安全存储 | 正常启动 City_Onboarding：Start 恢复会话，或 SIGN IN / SWITCH ACCOUNT；游戏内 ONLINE → SIGN IN / MY CITIES / SWITCH ACCOUNT。 |
| 2. 私人城市云存档 | CityCloudSaveService、ReadCitySave/WriteCitySave、按账号/城市隔离、建筑种子/NPC 类型、冲突/重试；metadataVersion=2 的旧元数据修复仍在 | 自动同步；ONLINE → SYNC CURRENT CITY NOW，或个人页 SYNC CITY NOW；切城到引导选择城市时恢复。 |
| 3. 固定地点与对齐 | CommunityPlaceController、CommunityQrScanner、CommunityRoot、独立原点/前方与版本校验 | ONLINE → COMMUNITY PLACES / CO-BUILD；也可 COMMUNITY 页 → ENTER COMMUNITY PLACE。 |
| 4. 多人建筑接龙 | CityBackendCommunity 的 ReadCommunityPlace、MutateCommunity 和回执；CommunityBuildingService/UI 的发布/列表/编辑/删除/认领/开放状态 | 完成地点对齐后进入公共浏览 → ADD MY BUILDING；BUILDING LIST 管理贡献，待确认请求 CHECK / RETRY。 |

原私人资料页也恢复了在线昵称/城市名保存、切城和退出登录，而不是只改本机 PlayerPrefs。

## 简洁 UI 补充

新增 `Assets/CityBuilder/Runtime/Gameplay/CityOnlineMenu.cs` 与 `.meta`。EasyARCityBridge 自动挂接，无需重新拖场景引用。

屏幕右上区域（安全区域高度约 80%）显示文字按钮 **ONLINE · ACCOUNT / CLOUD**，独立 Canvas sortingOrder=29000，位于普通模式选择、教程和私人页面上方，低于启动加载和公共地点界面。新主题素材缺失或模式页面挡住旧图标时仍可通过此按钮操作。

点击后有：

- PROFILE / EDIT NAMES：进入原个人资料页，保存到后端。
- SIGN IN / MY CITIES / SWITCH ACCOUNT：先保存并尝试同步，回到引导；点击 Start 恢复会话并显示城市，或选择登录/切换账号。
- SYNC CURRENT CITY NOW：保存并上传，显示成功、失败或冲突状态。
- COMMUNITY PLACES / CO-BUILD：直接进入扫码/选地点，不必先找到原社区预览页面。
- SIGN OUT：保存、尝试同步，再退出当前账号并回引导。
- BACK TO GAME：恢复进入菜单前的页面/模式状态。

未登录或直接从 Editor 打开 AR 场景时，菜单明确显示未登录，禁用云同步和共建，仍可通过账号入口返回登录。无需先检测平面、完成私人城揭示手势或关闭教程才能打开 ONLINE。公共地点模式中隐藏这个私人菜单，使用社区自己的 MY CITY/PLACES 返回。

## 本轮新建及调整

- 新增 `CityOnlineMenu.cs` / `.meta`：独立、纯文字可点击入口和操作状态。
- 新增 `Assets/CityBuilder/Editor/CityOnlineEntryChecks.cs` / `.meta`：统一检查四阶段接口、入口、权限状态和建筑资源依赖。
- `EasyARCityBridge.cs`：恢复社区装配并自动装配 Online 菜单。
- `CityModeUI.cs`：合并新主题/画布与切城保存逻辑；补 OpenOnlineProfile 以从独立菜单打开原资料页。
- `CityPagesUI.cs`：恢复在线资料/云存档/社区按钮，公开 AccountBusy，防止请求期间打开另一套操作。
- 其余恢复文件以 manifest 为准，包含后端客户端、存档与种子、二维码/地点/贡献 UI、SQL 和 V7 模型/识别资源。

本轮没有部署 SQL；此前已执行合并部署文件的后端不因入口恢复而要求再执行一遍。恢复的后端路径和表/函数约定保持原样。

## 验证与手机最短验收

Unity 2022.3.53f1c1 编译通过，总计 115 项检查通过：27 项入口/资产、15 项账号、18 项城市快照、15 项元数据、19 项地点对齐和 21 项贡献规则/UI 生命周期。69 个建筑目录项全部解析到预制体，稳定 ID 唯一，识别 profile 保持 jhyx40-v1 / 40 类。

日志：`Logs/OnlineEntry-Restore-Checks.log`。本轮未进行真实账号网络请求、真实 AR 相机或手机打包，所以这些结果不替代真机体验检查。

覆盖安装新包后：

1. 从正常启动场景进 App，应能注册/登录或恢复会话并选择城市，不再出现本地手机号占位流程。
2. 在模式选择页/教程页即能点 ONLINE；登录后菜单显示玩家和城市。
3. ONLINE → SYNC CURRENT CITY NOW，检查状态；重启进入同城应保留进度。
4. ONLINE → COMMUNITY PLACES / CO-BUILD，选择 DEMO-01、对齐、确认，能进公共列表和接龙操作。
5. MY CITY 返回后新模式 UI、私人背包和建筑仍能操作。
6. ONLINE → SIGN IN / MY CITIES 可切城/账号；PROFILE 可保存昵称与城市名。

后续完整双机验收仍使用 `Docs/Community-Mobile-Acceptance.zh-CN.md`。重新合并时把本轮恢复/新增代码、资源和 `.meta` 与 UI 一起纳入版本管理，避免只合并素材而再次留下未恢复 stash。
