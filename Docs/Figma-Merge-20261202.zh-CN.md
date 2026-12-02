# Figma 新版合并与在线功能保留（2026-12-02）

## 合并范围

将 `origin/figma_ui_arrangement` 的 `f9d9591` 合入 `develop`（原 `a2c46a0`），保留新版页面素材、全屏背景、顶部导航、进度页、导入插件和 Newtonsoft.Json 3.2.2 依赖。

- `CityModeUI.cs`：使用新版导航和模式选择背景，保留首次进入教程修复、社区隐藏/恢复、在线个人资料入口。
- `CityPagesUI.cs`：使用新版个人主页、社区页与进度页，保留在线保存、切城、同步、退出和公共地点入口。
- `CityOnboarding.cs`：采用新版封面、命名、过渡与加载素材，保留真实账号、云端城市、独立存档和存档冲突处理。
- `EasyAR_CityBuilder.unity`：`JHYXFeatureOverlay.showHud = 0`，与对方分支一致。
- 删除冲突的 `Assets/Resources/.DS_Store`，新增 `.DS_Store` 忽略规则。

## 功能入口

| 入口 | 行为 |
| --- | --- |
| 封面 Start | 恢复会话并加载账号，按账号状态进入登录、命名、建城或城市列表 |
| 封面 SIGN IN / SWITCH ACCOUNT | 进入邮箱登录/注册 |
| 游戏 Home → 社区页 | 保留 Figma 背景；ENTER COMMUNITY PLACE 进入已有地点选择、扫码、对齐及共建流程 |
| 个人主页昵称 + SAVE | 调用在线资料保存接口，显示成功或错误状态；不会仅保存到 PlayerPrefs |
| 个人主页 Citizen Log | 进入现有居民观察日志 |
| 个人主页 My Cities | 先保存、暂停当前云同步，再进入城市列表流程 |
| 个人主页 Settings | 修改玩家名和城市名、保存资料、切城、立即同步和退出账号 |
| 个人主页 Album | 显示相册空状态；照片采集仍未实现 |
| 独立 ONLINE 菜单 | 保留所有在线服务入口，沿用浅色背景及青/粉色按钮；全屏页面打开时收起悬浮入口 |

新增面板复用现有背景、角色、图标和输入框素材。按钮采用现有青色、粉色与深色文字；圆角使用九宫格拉伸。账号操作期间禁用控件和页面切换，全屏页面拦截穿透到游戏的点击。

## 本地改动保留

合并前将全部未提交修改和文档保存为 stash，消息为 `codex: preserve local repairs before figma UI merge 2026-12-02`，备份继续保留。

原有 `CityModeUI.cs` 教程修复和 `CityOnlineEntryChecks.cs` 检查已整合到本次实现。以下原有社区修复恢复到工作区，保持未提交：

- `Assets/CityBuilder/Runtime/CommunityBuildingUI.cs`
- `Assets/CityBuilder/Editor/CommunityBuildingChecks.cs`
- `Docs/Community-Overlap-Fix.zh-CN.md`

## 验证

- Unity **2022.3.53f1c1**：编辑器编译及 306 项断言通过，包括 71 项入口/资源/导航/页面、15 项账号、18 项快照、15 项元数据、19 项地点和 168 项共建检查。
- Android 条件下全部玩家脚本编译通过。
- `node Tools/check_community_backend.mjs`：本地 PGlite PostgreSQL 31 项断言通过。
- 实际渲染并检查 14 个页面/状态，输出为 `Logs/FigmaMergePreviews/`；包含个人主页、设置、社区、在线菜单、引导命名、建城错误提示和存档选择。
- 统一验证入口：`CityBuilder.Editor.FigmaMergeChecks.ValidateMerge`；编辑器菜单 `Tools > City Builder > Community > Validate Figma Merge and Android Scripts`。
- 最终验证日志：`Logs/Figma-Merge-Final.log`。日志和预览图片属于本地忽略文件。

验证使用合成账号与本地测试数据，没有操作线上数据。本次没有构建 APK 或进行真机 AR、双机共建验收。
