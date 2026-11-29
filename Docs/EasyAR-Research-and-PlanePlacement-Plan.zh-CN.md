# EasyAR 调研与水平面放置测试场景计划

调研日期：2026-10-31。后续实现已加入独立水平面放置测试场景与 Android APK 构建工具，使用说明和验收步骤见 [水平面放置测试](HorizontalPlacement-Test.zh-CN.md)。下文项目实况表记录最初调研时的状态；当前已填写 License，并已配置 Android 构建。

## 1. 已确认的目标

- Unity 2022 项目，最终发布 Android APK。
- 首台测试设备为小米 15 Pro、Android 16，之后还要覆盖其他手机。
- 手机当前不能使用 ARCore，首个场景明确走 EasyAR 自有运动跟踪。
- 相机扫描真实环境，寻找水平地面或桌面。
- 通过屏幕中心，即相机正前方的射线，持续更新一个水平正方形预览。
- 按“固定”后，正方形保持在物理空间中的放置位置，用户可以绕行、移开镜头再转回来观察。
- 定位保持范围是同一次运行期间，不要求杀进程、重启应用后恢复，也不要求跨手机共享。

“固定”是停止应用对放置位姿的更新，同时继续运行运动跟踪；实际空间稳定性取决于跟踪与重定位。不能承诺在所有光照、纹理、遮挡情况下零漂移或永不丢失。

## 2. 当前项目实况

| 项目 | 检查结果 | 对下一轮的影响 |
| --- | --- | --- |
| Unity | 2022.3.53f1c1 | 符合官方建议的 Unity 2022.3 系列 |
| EasyAR | Sense Unity Plugin 4003.2.0+5332.a9f798278 | 按当前包的公开 API 实现，避免套用旧版本教程 |
| MCP | 已安装 com.coplaydev.unity-mcp | 不构成 Android AR 运行时能力；本轮没有可调用的 Unity MCP 工具 |
| AR Foundation / ARCore XR | manifest 中未安装 | 首版不引入这两项依赖 |
| 场景 | 只有初始 SampleScene；Build Settings 场景列表为空 | 下一轮新建独立测试场景并加入构建列表 |
| EasyAR 配置 | 自动初始化开启，LicenseKey 为空 | 运行前需要与 Android 包名匹配且包含所需功能的许可证 |
| 空间地图服务配置 | AppID、APIKey、APISecret 均为空 | 会话内放置不接入云地图；以后使用相应地图服务时再配置 |
| Android 包名 | applicationIdentifier 尚未显式配置 | 必须先确定包名再匹配 License |
| Android 最低版本 | 当前 API 22 | 自有运动跟踪要求至少 Android 7 / API 24，下一轮应调整 |
| Android 架构 / 后端 | 当前 ARMv7，未显式设置 IL2CPP | 测试 APK 计划使用 IL2CPP + ARM64 |
| Android Target API | 当前自动 | 打包时核对本机 SDK 与 Android 16 安装、权限行为 |
| 输入 | Legacy Input Manager | 首版 UI 可以直接使用现有 UGUI / EventSystem |

EasyAR Settings 当前的 ARCoreSDK 枚举值是 ARFoundationOrOptional，不能把“项目中有这个配置项”理解成“手机支持 ARCore”。本轮没有改动这些设置。

## 3. EasyAR 如何使用

EasyAR Unity 插件通过 ARSession 组装相机帧源、跟踪和可选的空间地图处理模块，并更新相机位姿及背景图像。此次任务的最短路线是：

1. 在 EasyAR 控制台创建应用，设置 Android 包名并取得匹配的 License，在 `EasyAR > Sense > Configuration` 中配置。
2. 从 Package Manager 导入需要的官方样例，优先参考 MotionTracking_DeviceMotionAndPlaneDetection。不要同时重复导入 All Samples 和同一份单项样例。
3. 创建 Motion Tracking Session，使用公开的 MotionTrackerFrameSource，明确选择自有跟踪源和跟踪模式。
4. 将中心模式设为 SessionOrigin，由跟踪结果驱动 AR 相机，业务内容保存在会话空间中。
5. 在会话更新之后调用水平面命中测试，驱动预览；点击按钮后保存预览位姿并停止更新该物体的位置。
6. 配置 Android 的包名、License、相机权限、API 版本和 ARM64，构建 APK；核心空间能力必须在手机上验证。

编辑器中的普通摄像头画面不能代替手机 RGB + IMU 的真实空间测试。首版使用现有渲染管线；若项目后续切到 URP，需要按插件文档配置背景渲染。

### 3.1 跟踪源和跟踪模式是两件事

跟踪源决定相机位姿由谁提供，例如 EasyAR Motion Tracker、ARCore、AR Foundation。模式则是 EasyAR 自有 Motion Tracker 内部的工作方式。

| 自有跟踪模式 | 平面检测 | 丢失后的重定位 | 内部锚点校正 | 本次用途 |
| --- | --- | --- | --- | --- |
| VIO | 无 | 无 | 无 | 不适合此次需求 |
| SLAM | 有 | 有 | 无 | 下一轮的明确基线 |
| Anchor | 有 | 有 | 有；点云 hit test 会触发保存内部锚点 | 需要时另行比较稳定性和资源占用 |
| LargeScale | 有 | 有 | 有 | 面向更大景深场景，首版不采用 |

SLAM 同时提供此次需要的平面检测和重定位。单纯把 Unity Transform 留在会话空间中，不等于创建了 SDK 锚点。当前接口中也不能把水平面 hit test 描述成 CreateAnchor 操作。

插件无空间地图组件时可能默认选择 Anchor，有稀疏或稠密组件时可能选择 SLAM；本测试会显式设置 SLAM，避免默认行为随场景组件变化。若后续采用 Anchor，必须按当前 SDK 的点云命中流程验证，不能仅切换枚举就声称正方形已获得内部锚点校正。

## 4. 不支持 ARCore 的具体影响

EasyAR Motion Tracker 自行使用摄像头和加速度计、陀螺仪做真实尺度的六自由度视觉惯性跟踪，不以 ARCore 为前提。

| 能力 | 不支持 ARCore 时的情况 |
| --- | --- |
| EasyAR 自有运动跟踪 | 仍可使用，但需要 EasyAR 支持该设备、真实传感器和有效授权 |
| 此次水平面检测 | 可以通过 EasyAR Motion Tracker 的 SLAM / Anchor 路线实现 |
| 会话内固定放置 | 可以基于 EasyAR 会话坐标实现，稳定性受实际跟踪质量影响 |
| EasyAR 稀疏空间地图 | 可基于 EasyAR 自有六自由度跟踪使用，另需检查模块可用性及服务配置 |
| EasyAR 稠密空间地图 | 不因缺少 ARCore 自动失效，仍需单独检查能力、授权和性能 |
| EasyAR 图像识别、图像跟踪、物体跟踪 | 不因 ARCore 缺失直接失效，分别遵循对应模块要求 |
| ARCore 提供的跟踪、平面和深度能力 | 不能作为该手机上的可用后端；EasyAR 不会自动补齐所有 ARCore 功能 |
| ARCore Cloud Anchors、Geospatial 等服务 | 不能依赖它们实现本机功能，需要分别设计替代路线 |

特别注意：EasyAR 的 Surface Tracking（表面跟踪）不是水平面检测。它不识别环境中的平面结构，也不提供此次需要的等价真实尺度空间定位；参考特征丢失后改变参考点的行为不适合长期保持放置位置。不能把它作为“所有手机都能同样固定”的降级方案。

### 4.1 小米 15 Pro 与其他手机

官方 EasyAR 自有运动跟踪设备表将 `Mi 15 Pro` 列为 **Good**。这支持选择自有 Motion Tracker 作为首测路线，但不是对当前 Android 16 固件的实际测试结论。

运动跟踪的基础要求包括 Android 7 / API 24 及以上、摄像头、真实加速度计与陀螺仪；满足基础条件仍不足以保证兼容，设备标定和系统固件也会影响效果。

设备质量等级与逐帧跟踪状态必须分开判断：

- DeviceQualityLevel 描述该设备的整体能力：NotSupported 不可用；Bad 尺度稳定性弱，适合受限桌面体验；Limited 适合房间级；Good 更适合准确尺度和较大场景。
- MotionTrackingStatus 描述当前这一帧是否定位正常：Tracking、Limited、NotTracking。

首版以 Limited 或 Good 设备作为完整功能的支持目标。Bad 设备应明确说明限制并单独验证；NotSupported 不提供虚假的平面放置效果。运行时显示实际源、设备等级和跟踪状态，而不是只凭品牌或系统版本判断。

未来若引入其他跟踪源，要为其接入配套的平面接口。只有 ARCoreFrameSource 提供位姿，并不表示 MotionTrackerFrameSource 的平面 API 可以调用；AR Foundation 路线需要它自己的平面与射线管理器。

## 5. 下一轮场景设计

拟建场景：`Assets/Scenes/EasyAR_HorizontalPlacementTest.unity`。本轮没有创建此文件。

### 5.1 用户体验

1. 打开后显示相机画面、中心准星和“请缓慢移动手机，扫描有纹理的地面或桌面”。
2. 跟踪正常且中心命中稳定水平面时，显示半透明正方形预览，“固定”按钮可用。
3. 移动、转动手机，预览持续跟随中心射线的有效命中点；没有合适命中时不凭空生成地面。
4. 点击“固定”，保存用户当时看到的正方形位姿，切换为实色或高亮边框；按钮变为“重新放置”。
5. 用户绕行、看向别处再看回来，正方形通过持续的相机跟踪保持在放置处。离开视野只是不再显示在屏幕上，不删除物体。
6. “重新放置”返回预览状态，复用同一会话，不重置世界原点。

初始正方形边长为 **0.30 米**，可在 Inspector 调整，尺寸不随相机距离变化。正方形位于 XZ 平面，法线对齐会话的重力上方向。预览朝向可以由相机前向在水平面上的投影决定，锁定后位置和朝向一起保持。

材质使用清晰轮廓及双面显示，避免从侧后方看时因背面剔除误以为位置丢失。首版不包含真实环境遮挡效果；仅检测平面并不等于已经获得遮挡用网格。

### 5.2 场景结构与职责

```text
EasyAR_HorizontalPlacementTest
├─ AR Session（MotionTrackerFrameSource，SLAM，SessionOrigin）
│  ├─ AR Camera / Camera Image Renderer
│  └─ Origin
│     └─ PlacementContentRoot
│        └─ SquareVisual（预览与已固定两种状态）
├─ PlacementController
└─ Canvas + EventSystem
   ├─ 中心准星
   ├─ 扫描 / 跟踪状态提示
   ├─ 固定 / 重新放置按钮
   └─ 调试信息
```

以上为逻辑结构，具体节点由当前插件的 Session 组装方式确定。业务通过公开 Origin 绑定内容，不访问 internal 的 DefaultOriginChild。内容不作为相机子物体。Origin 与内容根保持单位缩放，测试起始 Origin 保持单位变换，避免坐标和尺寸混淆。

计划脚本职责：

- `HorizontalPlacementController`：订阅会话更新、候选筛选、预览、固定、重新放置和丢失恢复状态。
- `TrackingStatusView`：显示实际跟踪源、设备等级、TrackingStatus、命中距离与必要诊断信息；区分 License、权限、机型不支持和初始化中。

首版显式组装 EasyAR 自有跟踪源，不直接依赖默认预设的多后端优先级。默认 Motion Tracking 预设可能优先选择系统后端，不能仅凭“Session Ready”认为当前源具备所需的水平面能力。

### 5.3 命中与预览算法

- 在 `ARSession.PostSessionUpdate` 中读取本帧更新完毕的跟踪状态及相机位姿，再处理候选，避免依赖不确定的脚本 Update 顺序。
- 对公开 `MotionTrackerFrameSource.HitTestAgainstHorizontalPlane(new Vector2(0.5f, 0.5f))` 进行中心命中。
- API 已做屏幕到图像坐标转换，以及 EasyAR 到 Unity 的 Z 轴转换，业务不能再次翻转 Z。
- 返回值只有点列表，没有公开的平面 ID、边界多边形、置信度和任意平面法线。其含义是当前水平面上靠近射线的点，不能把它包装成完整的有界平面识别结果。
- 在跟踪正常时，筛选位于相机前方、距离合理的点；初始有效距离建议 0.3～4 米，在 Inspector 中配置。候选选择考虑与中心射线的贴合程度、距离与上一帧连续性，不假定列表已按业务需要排序。
- 要求连续数帧命中稳定后才开放“固定”。对同一高度层做轻量平滑；明显换到桌面或地面另一高度时重新确认，避免平滑穿过两个高度。
- 无命中或跟踪不可靠时立刻禁用固定；短暂宽限后隐藏旧预览，避免用户固定过时位置。相机接近水平朝向、中心射线无法命中地面时提示稍向下观察。
- 四角或邻近采样只能作为同高度一致性的额外检查，不能证明整块正方形完全位于桌面边界内。首版把“合适”定义为跟踪正常、命中稳定、距离合理的水平面候选。
- 不用 Unity `Physics.Raycast` 冒充真实环境检测。它只能命中项目中已有的 Collider，官方样例中对虚拟平面的物理射线也不是现实平面检测本身。

返回点遵循转换后的会话坐标。首版保持 Origin 为单位变换；若以后改变原点变换，必须核对并处理会话点到 Unity 世界点的变换。

### 5.4 点击固定与位置保持

按钮仅在当前预览有效、TrackingStatus 为 Tracking 时可用。点击时保存**当前实际显示的预览位姿**，不再在同一点击内重算一个可能不同的命中点。

固定后停用候选点对物体 Transform 的驱动，保留相机、传感器与 SLAM 更新。正方形保存相对会话原点的位姿；移动手机改变相机与它的相对关系，从而产生正确视差。

这实现的是会话内空间放置，不是随相机移动的 HUD，也不是跨运行持久地图。没有接入地图服务时，应用重启后不恢复位置。

### 5.5 跟踪丢失与恢复

```mermaid
stateDiagram-v2
    [*] --> 初始化
    初始化 --> 扫描: 跟踪源可用
    初始化 --> 不可用: 权限或授权错误 / 设备不支持
    扫描 --> 可固定: 跟踪正常且命中稳定
    可固定 --> 扫描: 命中失效
    可固定 --> 已固定: 点击固定
    已固定 --> 扫描: 重新放置
    已固定 --> 等待重定位: NotTracking
    等待重定位 --> 已固定: 在原会话地图中恢复定位
```

- 看向别处但仍在正常跟踪时，保持已固定内容，不因当前画面没有水平面命中而删除或移动它。
- Limited 时禁用新放置，已有物体可按 SDK 允许继续显示，并提示跟踪受限。
- NotTracking 时保存已固定位姿、隐藏其渲染，提示回到已扫描区域缓慢移动；避免显示错误的空间位置。
- 只有在原会话坐标系中成功恢复定位后，才重新显示已固定内容。
- 不静默重启 Session、不自动重设原点、不重新把已固定正方形贴到屏幕中心。
- 如果跟踪器无法恢复原地图，或会话确实重建，不能谎称原位置仍有效。提示重新扫描和放置，必要时由后续空间地图方案增强恢复能力。

## 6. 后续“空间地图”的路线

| 目标 | 应使用的能力 | 与此次场景的关系 |
| --- | --- | --- |
| 本次运行内移动观察已放置内容 | Motion Tracker 的 SLAM 会话 | 首版需要 |
| 保存房间特征，重新进入应用后回到同一位置 | Sparse Spatial Map | 后续阶段；还需保存物体相对地图的位姿等应用数据 |
| 多手机共享同一空间 | 稀疏地图加载、定位及内容同步 | 后续阶段，不等于仅保存 Unity 坐标 |
| 获取环境几何、网格碰撞与遮挡 | Dense Spatial Map | 后续阶段，单独检查可用性和手机性能 |

稀疏地图建立视觉定位参考，稠密地图提供环境网格；二者用途不同。稠密网格本身不等于持久定位。空间地图仍依赖稳定的六自由度跟踪，使用 EasyAR 自有跟踪可避开对 ARCore 的依赖，但仍要检查各模块的设备支持与许可证。

对应官方样例包括 `SpatialMap_Sparse_AllInOne`、`SpatialMap_Sparse_Building`、`SpatialMap_Sparse_Localizing`、`SpatialMap_Dense_BallGame` 及 `Combination_SpatialMap_Sparse_Dense`。

## 7. 下一轮实施与验证清单

1. 配置包名和匹配 License，确认所需功能授权；在 Console 检查初始化结果。
2. 创建新场景、显式 MotionTrackerFrameSource + SLAM + SessionOrigin，并添加到 Build Settings。
3. 完成方形显示、中心命中、稳定性筛选、按钮和跟踪状态处理。
4. 配置 IL2CPP、ARM64、API 24 以上、相机权限，不把 ARCore 声明为安装必需条件。不需要的麦克风、位置权限按实际功能精简。
5. 检查编译和 Android 构建；不能把编辑器编译通过当成空间功能已验证。
6. 小米 15 Pro / Android 16 实测，记录实际跟踪源、设备等级、帧率、位置漂移和恢复表现。
7. 后续至少增加一台其他品牌的支持设备；对低等级和不支持机型验证明确的限制提示。

真机验收包含：

- 有纹理的地面、桌面能产生稳定水平预览；无有效命中时不能固定。
- 移动手机时预览跟随中心候选，边长始终为 0.30 米；切换高度时不在空中插值停留。
- 点击瞬间正方形不跳到新位置；固定后不继续跟随中心射线。
- 在已扫描区域绕行，从多个角度观察，比较正方形边角与现实特征的位置关系。
- 镜头移开后再返回，位置保留；短时遮挡导致丢失时按状态提示恢复，不错误重置。
- 白墙、反光桌面、暗光和快速运动时不输出“永不丢失”的错误状态。
- “重新放置”、权限拒绝、后台返回，以及跟踪器无法恢复时的行为清晰。

首轮记录实际漂移，尚不承诺厘米级精度。若会话内稳定性达不到体验要求，再比较 Anchor 模式及稀疏地图方案；这些需要真机证据决定。

## 8. 依据与源码入口

官方文档（2026-10-31 查阅）：

- [Unity 快速入门](https://www.easyar.cn/doc/zh-cn/develop/unity/getting-started/quickstart.html)
- [运动跟踪介绍](https://www.easyar.cn/doc/zh-cn/develop/motion-tracking/intro.html)
- [自有运动跟踪支持设备：Mi 15 Pro 为 Good](https://www.easyar.cn/doc/zh-cn/develop/motion-tracking/devices-easyar.html)
- [不同运动跟踪系统的关系](https://www.easyar.cn/doc/zh-cn/develop/motion-tracking/comparison.html)
- [水平面检测](https://www.easyar.cn/doc/zh-cn/develop/plane-detection/intro.html)
- [平面检测支持设备](https://www.easyar.cn/doc/zh-cn/develop/plane-detection/devices.html)
- [表面跟踪](https://www.easyar.cn/doc/zh-cn/develop/surface-tracking/intro.html)
- [稀疏空间地图](https://www.easyar.cn/doc/zh-cn/develop/sparse-spatial-mapping/intro.html)
- [稠密空间地图](https://www.easyar.cn/doc/zh-cn/develop/dense-spatial-mapping/intro.html)

当前已安装包的源码，以下路径相对 `Library/PackageCache/com.easyar.sense@c8599dfb2ac8/`；该缓存目录哈希可能在重新解析包后变化：

| 路径 | 核实的内容 |
| --- | --- |
| `Runtime/Device/FrameSource/Builtin/MotionTrackerFrameSource.cs` | DeviceQualityLevel、DesiredTrackingMode、水平面/点云 hit test、坐标转换和模式默认选择 |
| `Runtime/Binding/csapi.cs`，约 13532 行起 | VIO / SLAM / Anchor / LargeScale 能力区别；原生设备类为 internal |
| `Runtime/Workflow/ARSession.cs`，约 99、120 行起 | PostSessionUpdate、SessionOrigin、公开 Origin、TrackingStatus |
| `Runtime/Utility/ARSessionFactory.cs` | Motion Tracking 预设及跟踪源排序，不应假定默认一定选择自有源 |
| `Samples~/MotionTracking/MotionTracking_DeviceMotionAndPlaneDetection/Scripts/Sample.cs` | 自有源的公开水平面 API，以及 AR Foundation 的独立分支 |
| `Samples~/MotionTracking/MotionTracking_DeviceMotionAndPlaneDetection/Scripts/SessionRestarter.cs` | PreferEasyAR 排序示例 |
| `Runtime/SpatialMap/` | 稀疏地图构建、加载及稠密地图网格模块 |

官方平面样例使用偏下方的视口点，且不是每帧无条件更新平面位置，尺寸也随距离改变；它可作为 API 参考，不能直接视为已经满足本项目的中心连续预览、固定真实尺寸与按钮锁定需求。
