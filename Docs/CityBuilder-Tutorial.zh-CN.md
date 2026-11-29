# CityBuilder 教学流程（2026-11-01）

目标场景：`Assets/Scenes/EasyAR_CityBuilder.unity`。已保存场景接线，直接打开即可，无需重新搭建。

## 玩家看到的变化

- 隐藏屏幕调试参数、实时识别得分、调试入口和原底部说明；保留手部骨骼线、关节点、放置按钮与中心瞄准提示。
- 缩小原平面状态框，在下方加入纯白大字的选面说明；固定城市后隐藏选面说明，重新收起时恢复。
- 城市展开完成后，依次显示四页浅蓝色不透明教学面板。面板浮在建筑上方，完整朝向相机，使用与建筑相同的弹出曲线，确认后缩小消失。
- 每页出现后的前三秒禁止确认；之后四指握拳、大拇指朝上，稳定约 0.3 秒即可确认。翻页后需要先放下大拇指，再次点赞，避免持续保持一次手势跳过多页。
- 第二页用蓝色正方形框圈出当前建筑区，第三页用蓝色长方形框圈出五个背包格。框以约 2.5 秒周期上下正弦浮动，建筑区边界会随实际城市范围更新。
- 背包旁新增固定朝向的“背包区”牌子，教学结束后继续显示。
- 教学期间可以照常抓取、移动、拼装、收纳和换色；面板与蓝框没有碰撞体或 UI 射线拦截组件。

教学正文和选面说明已恢复为用户最初提供的原文，“始终”使用 `<b>` 加粗。长段落自动换行，面板高度随文字增长，避免截断。标题和倒计时使用中性文字。

## 修改文案

- 四页教学正文：`Assets/CityBuilder/Runtime/Gameplay/CityTutorialController.cs` 中的 `Pages` 数组，四个字符串依次对应 Part1 至 Part4；`\n` 表示换行，`<b>文字</b>` 表示加粗。
- 教学标题和确认提示：同一脚本中的 `title.text`、`footer.text`。
- 选面提示：`Assets/CityBuilder/Editor/CityTutorialSetup.cs` 中的 `guidance.text`。修改后执行 `Tools > City Builder > Tutorial > Apply Tutorial and Clean UI`，将文字写入场景。
- 也可以直接在场景层级 `Placement UI > Safe Area > Plane Search Help > Search guidance` 的 Text 组件中编辑选面文字；再次执行上面的菜单时，会使用脚本中的 `guidance.text` 覆盖该值。

手部骨架由 `CityBuilderSettings.asset` 的 `ShowHandDebug` 控制；`CityBuilderDiagnostics.ShowDebugOverlay` 单独控制参数和调试入口，城市场景为开启骨架、关闭调试界面。

## 进度与重置

教学进度只保留在当前游戏运行中。收起城市、跟踪丢失或切到后台不会跳过当前页；恢复后从未确认的页面开始，并重新给予三秒阅读时间。同一次运行完成四页后不再显示；退出后重新进入游戏，从第一页开始。

早期版本曾使用 `CityBuilder.Tutorial.ConfirmedPages.v1` 永久保存页数，旧记录为 4 时会跳过整个教学。现已停止读取和写入该记录，无需卸载应用或清理其他数据。

编辑器重看教学：`Tools > City Builder > Tutorial > Reset Saved Tutorial Progress`，运行中会立即重置当前教学并在下一帧从第一页显示；同时清理旧版教学记录。也可以直接退出再重新进入 Play Mode。

## 代码入口

- `Runtime/Core/HandGestureState.cs`：新增 `ThumbsUp` 和共用 `IsThumbsUp`。使用四指弯曲、大拇指伸直与屏幕向上方向判断，保留现有捏合和指向逻辑。
- `Runtime/Core/CityTutorialProgress.cs`：阅读锁定、稳定确认、防持续手势跳页和步骤续接。
- `Runtime/Gameplay/CityTutorialController.cs`：四页内容、面板朝向、弹出/缩小、蓝框、背包牌及本次运行的进度；`RestartTutorial()` 可主动重看。
- `Runtime/Gameplay/EasyARCityBridge.cs`：选面说明的显示与隐藏。
- `Editor/CityTutorialSetup.cs`：可重复应用场景接线；新建城市场景时也会配置教学。
- `Editor/CityTutorialChecks.cs`：手势几何、时序、续接、场景引用、文字布局、区域提示和教学期间抓取验证，生成面板及选面 UI 预览。

## 验证

使用 Unity 2022.3.53f1c1 批处理执行。预览位于 `Logs/CityTutorialPreviews/`，日志位于 `Logs/CityTutorial-AndroidValidation.log`。

- 教学与手势检查：207 项断言通过，含原文排版、选面说明的高度检查、蓝框切换、面板朝向、固定背包牌、教学期间建筑抓取、骨架与调试入口分离、忽略旧完成记录及主动重看教学。
- 原城市玩法回归：181 项断言通过。
- Android Player 脚本编译：通过，生成包含新教学代码的 `Assembly-CSharp.dll` 和 `CityBuilder.Core.dll`，批处理退出码 0。
- 四页教学及选面 UI 渲染预览：已检查。

恢复原文与骨骼线这一轮在 `Library/CityRecognitionValidation` 中完成验证，保留主工程正在使用的编辑器状态。日志为 `Logs/CityTutorial-OriginalCopyValidation.log`，更新后的预览在该验证工程的 `Logs/CityTutorialPreviews/` 目录中。

教学不显示的修复同样在独立工程验证：`Logs/CityTutorial-PersistedProgressRepro.log` 记录旧进度为 4 时跳过教学的重现；`Logs/CityTutorial-VisibilityFix-PlayMode.log` 记录修复后真实 Play Mode 的首次展示及收起后恢复；`Logs/CityTutorial-VisibilityFix-Validation.log` 记录本轮 388 项检查与 Android 脚本编译通过。Play Mode 验证工程使用独立的公司/产品标识，测试旧进度不会写入主应用存储。

原文件备份位于 `Backups/CityTutorial-20261101/`。本次不生成 APK；真机手势识别手感和 AR 视角需要在设备上体验。
