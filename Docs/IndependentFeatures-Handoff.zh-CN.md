# 第三阶段交付：独立分类与模块编辑器

日期：2026-10-31。Unity：2022.3.53f1c1。目标：Android ARM64 手机验收；模块工具提供独立 Unity Editor 入口，不交付 Windows 应用。

## 1. 新场景与验收入口

### Android 独立分类

场景：`Assets/Scenes/IndependentFeatures_Acceptance.unity`。

- 使用旧项目真实的三分类模型，显示 `stone / water / leaf`、各类分数、最高分、实际 224×224 输入缩略图、相机与模型状态、推理耗时。
- 优先后置相机，最小推理间隔 0.5 秒；同一帧不重复推理。完整图像转正后缩放，不裁中心区域。
- 提供重启相机、切换相机、重载模型按钮。权限拒绝、无相机、加载失败和推理失败会显示原因；不会用假结果代替。
- 单独运行 WebCamTexture；场景内没有 EasyAR Session、MediaPipe 或建筑状态管理，不重复开启 EasyAR 的相机。
- “进入已完成的城市玩法”先关闭独立相机和分类，再进入原 `EasyAR_CityBuilder`。返回分类入口可重新启动验收应用。
- 安全区内可滚动，兼顾较短屏幕及横屏布局。模型输入缩略图用于核对方向与颜色；手机转动后请同时检查预览与实物方向。
- 分类为独立功能，不自动发放建筑或修改库存。

菜单：`Tools → Independent Features → 2. Open Android Acceptance Scene`。

**生成以新分类场景启动的 APK**：`Tools → Independent Features → 5. Build Android Acceptance APK`。

输出：`Builds/Android/IndependentFeatures-Acceptance.apk`。该菜单显式打包新分类场景和原城市场景，并临时选择直接 APK；保留既有包名、EasyAR 配置、签名和用户原有构建选项。

原 Build Settings 的首场景仍是城市玩法，原核心玩法构建入口也保留。直接沿用原来的普通构建入口会继续从城市开始；验收本轮请用上述独立 APK 菜单。

### 独立模块工具

场景：`Assets/Scenes/ModuleWorkshop_Standalone.unity`。

菜单：`Tools → Independent Features → 3. Open Module Workshop (Editor)`，在 Unity 中进入 Play 后操作。该场景不加入 Android 验收 APK。

| 操作 | 含义 |
|---|---|
| 左键点选、拖动 | 选择模块、水平面拖动 |
| Shift + 拖动 | 切到面向相机的自由拖动平面；沿用旧语义，不是复制 |
| 中键拖动 | 环绕视角 |
| 滚轮 | 有选择时累计 5 格升降 1 cm，无选择时缩放视图 |
| E / Q | 上移 / 下移 1 cm |
| A / I | 原缩放因子增加 / 减少 0.01，范围 0.05–5 |
| S | 世界 Y 轴旋转 90° |
| M 或撤销按钮 | 撤销最近一次有效变换，最多 50 条 |
| 重置三种模块 | 清空选择与历史，恢复 Cube / Cuboid / Cylinder |

保留旧尺寸：Cube 10×10×10 cm，Cuboid 20×10×10 cm，Cylinder 半径 5 cm、高 10 cm；根节点位于底面中心。面连接器数量为 6 / 6 / 2。

1 cm 网格，根位置限制 X/Z ±0.5 m、Y 0–0.2 m。沿用旧连接规则：同类连接器、法线相反、法向距离 ≤6 cm、切向距离 ≤12 cm；只沿面法线调整，保留切向位置，再格化与限制根坐标。S 不自动吸附旋转。

这是旧的变换编辑工具：没有持久连接拓扑、布尔建模、实体穿透消除或导出建筑资源功能。合法性沿用旧的根坐标与面匹配规则，不把它描述成完整实体碰撞求解。

为避免输入冲突，拖动期间暂停处理 Q/E、A/I、S；Shift 切换平面时重算抓取偏移。鼠标释放合并为一条撤销记录，滚轮和 M 各有单一消费者。Android 运行时不消费这些桌面输入。

## 2. 功能完成情况与边界

| 功能 | 本轮状态 | 依据与边界 |
|---|---|---|
| EasyAR 空间识别 | 保留，沿用第二阶段确认 | 不改变 Session、相机、内容坐标与原场景 |
| 图像输入与 MediaPipe | 保留，沿用第二阶段确认 | 不改原输入适配和手识别实现；新分类相机仅存在于独立场景 |
| 捏合、拖动、颜色交互 | 保留，沿用第二阶段确认 | 不改原手势状态及玩法接入 |
| 建筑收集 | 保留，沿用第二阶段确认 | 本轮分类不增加发奖入口 |
| 背包与 FIFO | 保留，沿用第二阶段确认 | 继续使用原 CityModel 权威状态 |
| 城市网格与放置 | 保留，沿用第二阶段确认 | 不变更原放置规则和回滚 |
| 三分类 | 新实现与接入完成 | 真实模型 CPU 推理；手机相机效果和精度需验收 |
| 模块工具 | 迁移与必要适配完成 | 独立 Editor 场景；交互体验需在该场景验收 |

第二阶段已有 147 项确定性断言及 Android Player 脚本编译记录，见 `CityBuilder-Android-Handoff.zh-CN.md`。本轮不重复执行无关的核心玩法测试；不把既有确认扩大为本轮手机测试结果。

## 3. 主要文件变更

新增：

- `Assets/IndependentFeatures/Runtime/Recognition/`：预处理、生产推理类、加载/节流/状态服务、独立相机输入；单独程序集仅依赖 TensorFlowLite。
- `Assets/IndependentFeatures/Runtime/AcceptanceSceneUI.cs`、`SafeAreaView.cs`：独立验收界面和安全区；城市切换先释放独立相机。
- `Assets/ModuleWorkshop/Runtime/`：复用旧网格、边界、连接器与 50 步变换历史；适配模块、面吸附、单一输入控制、环绕相机、模块工厂、工具 HUD。
- `Assets/IndependentFeatures/Editor/IndependentFeaturesSetup.cs`：仅创建尚不存在的新场景；菜单打开、校验和独立 APK 构建入口。
- `Assets/IndependentFeatures/Editor/IndependentFeaturesChecks.cs`：必要的预处理、真实模型推理和模块规则检查；不依赖 PlayMode。
- `Assets/IndependentFeatures/Presentation/`：游戏自有网格纹理与美术材质的引用副本；美术包内部文件不改。
- `Assets/StreamingAssets/Classifier/`：旧模型和标签，保持原始文件内容。
- `Packages/com.github.asus4.tflite/`：从旧项目已解析缓存导入的精简嵌入式 CPU 包，版本 2.16.1。上游许可证、来源与局部修改见该包 `SOURCE.md`。
- 两个上述新场景及对应 metadata。

修改：`ProjectSettings/EditorBuildSettings.asset` 追加新入口，不重排原启动场景；`Packages/packages-lock.json` 仅追加新嵌入式 TFLite 解析记录。

未删除既有项目资源。未修改 EasyAR、原城市/水平放置场景、核心业务脚本、原 Android Manifest 或美术包内部实现。

## 4. 依赖与资源

- 本轮迁移的两个独立运行模块不依赖 Vuforia、旧 ARCore 平面/锚点流程或 AR Foundation。未安装这些废弃 AR 包；没有需要从新项目删除的本轮旧 AR 实现。
- 不凭 AR 字样删除 EasyAR 或其内部依赖；原 EasyAR 所需依赖继续保留。
- 主 `Packages/manifest.json` 保持原样；嵌入式包直接随仓库存在，不依赖旧 Library 才能再次导入。
- TFLite 使用 CPU、两个线程；没有添加 GPU 插件或图像转换 Shader。Android AAR 启用 ARM64，C++ helper 只参与 Android；Windows DLL 仅用于当前 Windows Unity Editor 的真实模型检查。
- 模块体引用美术包 `Architecture.mat`；地面网格使用 `Foundation.mat` 的游戏自有副本。高亮通过 MaterialPropertyBlock，不克隆或修改美术共享材质。
- 中文界面引用第二阶段已有 NotoSansCJK 字体，不新增字体依赖。

## 5. 验证记录

本轮仅执行与新增模块有关的检查。原工程当时已在 Unity 中打开，为不关闭用户编辑器，将相同运行时代码、程序集、模型、美术和字体资源放入 `Library/IndependentFeaturesSceneGeneration` 临时工程，用同版本 Unity、同 Android 设置生成并检查新场景，随后将场景及游戏自有资源复制回主工程。源文件和场景使用相同 GUID；已在主工程文件中再检查序列化脚本引用。未把隔离模块编译描述成整个主工程重新构建。

| 验收项目 | 状态 | 验证依据 |
|---|---|---|
| 新代码 C# 检查 | 通过 | Unity 自带 Roslyn，使用当前项目已有 Editor 引用编译新增代码 |
| 主工程 Unity Editor 导入与编译 | 通过 | 用户刷新后，2026-10-31 05:02 生成主工程 Assembly-CSharp、Assembly-CSharp-Editor、TensorFlowLite、IndependentFeatures.Recognition、ModuleWorkshop.Runtime 程序集并完成重载；两个新场景已导入，本次编译段未见 C# 错误 |
| ARM64 原生 helper | 通过 | 当前 Unity Android NDK，API 24，`-Wall -Wextra -Werror` 编译，导出符号正确；不是完整 IL2CPP 链接 |
| 新场景引用与模块规则 | 通过 | 同版本 Unity 实际生成两个场景，引用校验及合计 31 项断言通过；检查尺寸、14 个连接面、网格/边界、吸附、变换与撤销 |
| 真实 TFLite CPU 推理 | 通过接口检查 | 使用生产推理类加载真实旧模型并执行两种合成 RGB 输入，张量/标签/输出概率与释放检查通过；不验证识别精度 |
| Android Player 脚本 | 通过，范围为独立模块 | Android 条件编译生成 TensorFlowLite、IndependentFeatures.Recognition、ModuleWorkshop.Runtime 与独立场景运行时程序集；不是主工程完整重构建 |
| 旧 AR 引用 | 通过静态检查 | 本轮代码、程序集、主包清单与 Android 接口中无废弃框架接入 |
| EasyAR、原核心玩法 | 沿用上阶段确认 | 本轮保留原场景与实现，不重复 PlayMode |
| 桌面鼠标体验 | 未验证 | 数学/变换检查不等于实际鼠标操作 |
| 完整 APK / IL2CPP / Gradle | 未执行 | 已提供独立 APK 构建菜单，留给手机验收前导出 |
| Android 手机 | 未验证 | 当前未执行设备运行；无设备型号、方向和实测日志可报告 |

检查日志：`Library/IndependentFeaturesSceneGeneration.log`。新增模块未进行 PlayMode。ARM64 AAR 中的库名与托管封装选择一致，必要 TfLite C API 导出存在，仅依赖 Android 系统库，无额外 `libc++_shared.so` 副本。它与既有原生库的实际运行仍需手机确认。

保留项核对：原城市/水平放置场景、水平放置控制器、CityBuilderSettings、主包清单和原 LauncherManifest 均与本轮开始时 SHA-256 一致。美术 Unity Package 对照的 72 个原始文件/metadata 字节一致。

## 6. 最小验收清单

1. 用独立 APK 菜单构建、安装，在手机上打开后应进入新分类界面。首次允许相机权限；若拒绝应看到错误且可通过系统设置授权后重试。
2. 对准石头、水、树叶，观察真实画面、输入缩略图、三类分数和最高标签。结果至少间隔 0.5 秒更新；区分输入方向/颜色错误、运行接口错误与模型精度问题。
3. 切换相机和后台恢复一次，确认画面与分类恢复，无结果冻结成成功状态；模型/相机失败时对应按钮可重试。
4. 点“进入已完成的城市玩法”，确认独立取景停止，原 EasyAR、MediaPipe 和城市场景正常进入；本轮分类不应改变原库存。
5. Unity 打开模块工具场景，集中验收一次点选、普通/Shift 拖动、面吸附、滚轮/键盘变换、M 撤销、重置。看清 1 cm 网格与底中心坐标限制。

记录手机型号、Unity 版本、横竖屏、相机/权限状态、分类/切换/恢复结果，以及有问题时的 Android 日志即可。不需要再为每个小操作单独构建 APK。

## 7. 已知边界与后续

- RGB `/255` 沿用旧调用代码，真实模型张量规格由运行校验；原训练归一化资料和真实样本精度尚未补充。若手机精度异常，应先核对实际输入，再决定是否调整训练/归一化，不能仅凭模型名称自行修改。
- 当前分类入口与 EasyAR 城市入口串行切换，不在主城市中并行运行独立 WebCam；将来若要同时分类，应接现有 EasyAR 图像流，不能再开第二个摄像头。
- 模块工具按参考文档提供 Editor 独立入口，不制作 Windows 产品，也不强行加入手机交互；如后续明确要求手机编辑，需要另行确定触屏操作。
- 完整 APK 链接和手机摄像头/推理、切后台、EasyAR 相机重新获取仍待用户手机验收。本轮不宣称这些检查已通过。

本阶段交付后停止扩展，等待用户验收反馈。
