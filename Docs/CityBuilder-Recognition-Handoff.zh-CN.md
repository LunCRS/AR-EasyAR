> 历史阶段文档：当前已接入 72 类 / 13 池识别、规范化建筑及快速收集。最新规则与验证结果见 [本次接入报告](RecognitionIntegration-Handoff.zh-CN.md)。下文保留当时状态供追溯。

# CityBuilder 十分类、锁定前一秒统计与结果牌

交付日期：2026-10-31。目标 Unity：2022.3.53f1c1，Android ARM64。本文记录在前两份交接文档之后的增量实现；原文中的三分类及分类尚未接入城市的描述属于历史状态。

## 当前行为

`Assets/Scenes/EasyAR_CityBuilder.unity` 已完成场景接线，无需重新生成场景。进入城市后，模型加载成功便从现有 EasyAR 图像流持续分类；不等待锁定平面、手势初始化、检测到手或城市 Ready。

城市分类间隔为 0.15 秒，实际频率取决于图像供给、MediaPipe 和 TFLite 的同步 CPU 耗时。独立识别场景的序列化配置和服务默认值仍为 0.5 秒。原来服务中的推理间隔 0.5 秒代码下限已改为 0.02 秒。

屏幕始终显示最近一次成功推理的 Top 3，按得分降序、同分按类别索引排序。原始模型分数直接显示为小数，没有额外 softmax。完整十类结果通过 `ElementClassifierService.ResultReady` 发布；`ClassifierSample` 包含帧 ID、流代次、本机采集/完成时间、十类分数副本、耗时和输入诊断。

只有 `HorizontalPlacementController.TogglePlacement()` 通过原放置校验且从未锁定变为已锁定时，才发布 `PlacementLocked(t0)`。协调器立即冻结采集时间处于闭区间 `[t0-1,t0]` 且完成时间不晚于 t0 的样本。采集、完成、窗口及锁定时间均使用 `Time.realtimeSinceStartupAsDouble`；手势原有 Stopwatch 时间戳不进入分类统计。

未就绪、未完成一秒预热或窗口无样本时仍正常放置，冻结结果为“采样不足/未识别”，并显示原因。锁定后不会补采样改写结果。实时结果继续更新，供下一次重新锁定使用。

## 模型、预处理与累计

仅迁移源目录的 `model_unquant.tflite` 和 `labels.txt`，目标原 metadata 保持字节不变。原三分类数据及本次修改前的现有文件保存在 `Backups/CityRecognition-20261031/`，未放入 StreamingAssets。

源模型 SHA-256：`ba281d27be3b0976f67fb7a071fe74bbb362325772f443d5cccdb7e8cbffde00`。标签 SHA-256：`9eeb9afb030718bdef695eb8dcb05c9e64dc98a6370cc6e14eb30e01ff68150f`。迁移后与源文件逐字节一致。

运行时校验 FLOAT32 `[1,224,224,3] -> [1,10]` 以及以下固定标签顺序：

| 索引 | 标签 | 建筑池 |
| --- | --- | --- |
| 0 | stone | Rock |
| 1 | water | Tidecity |
| 2 | leaf | Forest |
| 3 | black cat | 无直接映射 |
| 4 | grass | Forest |
| 5 | road | Road |
| 6 | stone wall | Rock |
| 7 | fire shua | Mechanical |
| 8 | tree gan | Forest |
| 9 | mail xiang | 无直接映射 |

`EasyARHandFrameSource` 的一次原生图像读取与转换供手势和分类共用。分类直接使用已转正、左上起始、RGBA 通道、未做推理镜像的 CPU 缓冲；ClassifierFrame 设置旋转 0、RowsBottomToTop=false、VerticallyMirrored=false。显示镜像不再应用于模型输入。继续整幅缩放及 RGB /255f，不改训练归一化。

同步回调结束前完成预处理和推理，不排队借用的 packet、纹理或图像缓冲。历史存储独立的十类分数副本；手势服务也改为只保留映射元信息，不再持有复用 packet。

每类累计 S[i] 使用全部有效样本。Rock=S0+S6，Tidecity=S1，Forest=S2+S4+S8，Road=S5，Mechanical=S7。按累计分选最大池，同分依次 Rock、Tidecity、Forest、Road、Mechanical。没有标签投票、Top 3 截断或按池类别数平均；black cat/mail xiang 得分保留，其他映射类别的残余得分照常选池。牌上的“池均分”为池累计分/N，按小数显示。

## 场景接线与参数

`City Builder - Composition Root` 新增三个组件：

- `ElementClassifierService`：引用现有 StreamingAssets 模型/标签，IntervalSeconds=0.15，RequireCityModel=true。
- `CityRecognitionController`：引用同一 EasyARHandFrameSource、上述分类服务、原 Placement Controller 和结果牌；MinimumPoolMean=0。
- `CityRecognitionResultSign`：引用原 CityGameController。

原 EasyARCityBridge 和 CityBuilderDiagnostics 分别引用此协调器，用于呈现冻结结果及最新 Top 3。桥接继续掌管原有位姿、readiness 和 BeginReveal/ReplayReveal；锁定当帧暂未 ready 时保留待展示状态，后续 ready 使用已冻结的结果。跟踪恢复不重判、不重播；真正解锁再锁定才更新。

| 参数 | 默认值 | 含义 |
| --- | --- | --- |
| Classifier.IntervalSeconds | 0.15 秒 | 城市期望推理间隔 |
| Recognition.MinimumPoolMean | 0 | 最大池累计分/N 的最低值，低于此值显示未识别 |
| ResultSign.OffsetInCells | (-6.5,1.7,-1.5) | 城市局部偏移，乘 Settings.CellSize |
| ResultSign.SizeInCells | (4.2,1.8) | 牌面宽高，乘 Settings.CellSize |
| ResultSign.FaceCameraYaw | true | 只围绕竖直轴调整牌面朝向 |

结果牌运行时生成且复用唯一对象，父节点为 Game.WorldRoot，避开 Square 的 0.3 缩放。默认处于背包相反侧、当前采集环外。位置固定于城市局部空间；复用 Game.HintFont 中文字体，使用世界空间 Canvas，无 Collider、GraphicRaycaster 或 BuildingView。解锁隐藏同一牌子；跟踪丢失随 WorldRoot 隐藏，恢复后保留冻结结果。

暂停、相机关闭/断流、流代次变化、会话重建或模型重载会清空实时结果与历史并重新预热。仍锁定时的冻结结果保留；原地图生命周期导致放置失效时随原 Placement 解锁清除。

## 文件变更

新增：

- `Assets/IndependentFeatures/Runtime/Recognition/ClassifierSample.cs`：不可变完整结果和稳定 Top 3。
- `Assets/IndependentFeatures/Runtime/Recognition/CityRecognitionWindow.cs`：滚动历史、预热、精确窗口、五池累计和冻结结果。
- `Assets/CityBuilder/Runtime/Gameplay/CityRecognitionController.cs`：共享图像适配、事件协调、实时 HUD 文本和冻结。
- `Assets/CityBuilder/Runtime/Gameplay/CityRecognitionResultSign.cs`：唯一世界空间结果牌。
- `Assets/CityBuilder/Editor/CityRecognitionChecks.cs`：生产代码验证及 Android Player 脚本编译入口。
- 上述脚本 metadata 和本交接文档。

增量修改：ClassifierPreprocess、ElementClassifierService、IndependentFeaturesChecks、EasyARHandFrameSource、HandTrackingService、HorizontalPlacementController、EasyARCityBridge、CityBuilderDiagnostics、目标城市场景、模型和标签。

CityGameController、CityModel、手势状态机、交互控制器、颜色环、背包/FIFO 和建筑动画实现保持原样。没有建筑池预制体抽取、自动入包或悬浮召唤预览。

## 实际验证与边界

主工程编辑器当时保持打开。为保护未保存的用户状态，在 `Library/CityRecognitionValidation` 复制完整 Assets、Packages、ProjectSettings 和本机已有包缓存，使用同版本 Unity 2022.3.53f1c1、Android 目标执行批处理。最终验证涉及的 32 个源码/场景文件与主工程逐字节一致。没有将独立验证工程的场景或设置反向覆盖主工程。

| 项目 | 结果 |
| --- | --- |
| 完整验证工程 Unity Editor 导入及编译 | 通过，批处理退出码 0 |
| 识别、结果生命周期与场景接线 | 121 项断言通过 |
| 原城市玩法回归 | 原 CityBuilderChecks 170 项断言通过 |
| 原独立功能检查 | 31 项断言通过 |
| 真实十类 TFLite CPU 推理 | 通过，生产模型类及生产服务使用合成 RGB 输入 |
| 生产服务实际节流、完整结果发布及帧去重 | 通过，验证 0.15 秒配置不会被钳制到 0.5 秒 |
| Android Player 脚本 | 通过，包含 Assembly-CSharp、Recognition、Core、MediaPipe、TFLite 及设备条件分支 |
| 模型迁移、目标 metadata、包清单 | 源模型/标签哈希一致；原 metadata、manifest、packages-lock 字节保持 |
| 相机与输入约束 | 场景加载检查：一个 Camera、一个 MotionTracker、共享 CPU 图像，无独立 WebCam 组件 |
| 图像方向 | 合成图覆盖四方向与 RGBA/RGB；实际手机画面尚未验证 |
| 完整 APK / IL2CPP / Gradle | 本轮未执行 |
| 真机摄像头、手势体验、识别准确率及帧率 | 本轮未执行 |

断言包含闭区间端点、窗口外及锁定后完成样本排除、重复帧、Scores 数组副本、Top 3 同分顺序、全部十类累计、未映射标签和残余分、池同分、阈值、预热、无样本、流重置、结果冻结/重新锁定、牌子复用与无碰撞、手势未就绪仍能供帧、延迟 ready 和跟踪恢复行为。

日志：`Logs/CityRecognitionValidation-Final.log`。早期日志 `Logs/CityRecognitionValidation.log` 记录批处理初始空场景造成的旧模块检查异常；最终入口已修复并完整重跑通过。Android 编译仍输出原有 ModuleWorkshop.scrollAccum 未使用警告，以及 codecoverage ReportGeneratorMerged.dll 的 System.Numerics.Vector4 元数据扫描诊断；两者可在先前交接日志找到，未阻断本次编译。

没有安装或启用 ARCore、AR Foundation、ARSubsystems。Packages 清单及锁文件原样保留。EasyAR 包原有的可选 ARFoundation 桥接程序集名称可能出现在编译输出中；没有安装其对应 Unity XR 包或启用对应功能，城市仍明确指定 MotionTrackerFrameSource。没有复制 AAR/SO、修改 manifest 或引入旧项目 XR 设置。

复查菜单：`Tools > City Builder > Recognition > Run Recognition Checks (No PlayMode)`；Android 脚本菜单：`Tools > City Builder > Recognition > Validate Android Scripts (No APK)`。批处理入口：`CityBuilder.Editor.CityRecognitionChecks.RunBatch`。

## 真机操作步骤

1. 在主 Unity 编辑器刷新文件并确认导入完成，打开 EasyAR_CityBuilder 场景。无需再次运行 Set Up；若编辑器提示磁盘场景已变化，应先保留用户未保存编辑，再加载本次已接线版本。
2. 用原 `Tools > City Builder > 4. Build Android APK` 导出并安装。保持现有 EasyAR License、包名和 Android 配置。
3. 允许相机后，先不锁定、不出手，观察 Top 3 连续更新。对准带明显颜色/方向的实物检查输入方向和识别结果；如需查看实际模型输入，可在连接调试时检查 Classifier.ModelInputPreview。
4. 连续有效采样超过一秒后锁定平面，城市出现时左侧结果牌显示冻结池。改变镜头使实时 Top 3 变化，牌面应保持。城市展开期间也不重新统计。
5. 解锁时牌子隐藏；换目标再采样并重新锁定，原牌子更新。短暂跟踪丢失时城市和牌子一起隐藏，恢复后保留同次结果。
6. 切后台、恢复或断开相机，确认实时旧结果清空并重新预热。在预热完成前锁定应显示采样不足，不会稍后自动变为某池。模型失败时仍应允许原放置。
7. 回归收集、五槽背包/FIFO、非法放置回滚、捏合拖动、单指选色及展开动画。记录机型、Android 版本、横竖屏、实际推理耗时和 `[CityRecognition]`/EasyAR/MediaPipe 日志。
