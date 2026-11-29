> 历史阶段文档：当前已接入 72 类 / 13 池识别、规范化建筑及快速收集。最新规则与验证结果见 [本次接入报告](RecognitionIntegration-Handoff.zh-CN.md)。下文保留当时状态供追溯。

# 核心玩法恢复与 Android 验收

交付日期：2026-10-31。范围为第二阶段，采用已确认的 test2 实体五槽背包 + FIFO；第三阶段的图像分类、桌面模块编辑器不在本次实现中。

## 运行与导出 APK

1. 使用 Unity **2022.3.53f1c1** 打开此项目，等待资源和脚本导入完成。
2. 打开 `Assets/Scenes/EasyAR_CityBuilder.unity`。该场景已生成并设为 Build Settings 第一场景，**不需要再次执行 Set Up**。
3. 在 Project Settings → EasyAR 中保持当前 License；Android 包名也保持原值。不要把其他项目的 manifest 或 ProjectSettings 覆盖过来。
4. 可直接从 Android Build Settings 导出 APK，或使用 **Tools → City Builder → 4. Build Android APK**，输出 `Builds/Android/EasyAR-CityBuilder.apk`。该菜单产生 Development APK，方便手机日志排查。
5. 原来的 **Tools → AR Placement → Build Android APK** 仍然构建原空间放置 Demo。验收城市玩法时，请使用 City Builder 菜单或确认 Build Settings 第一场景为新玩法场景。

本次准备的配置：Android / IL2CPP / ARM64 / OpenGLES3 / 最低 API 24 / Portrait / APK / Managed Stripping Low。包名、EasyAR License、初始化、相机与 SLAM 配置沿用原项目。没有恢复 Vuforia、ARCore 或 AR Foundation，也没有添加第二个摄像头入口。

原 Demo `Assets/Scenes/EasyAR_HorizontalPlacementTest.unity` 保留为构建列表第二场景，原场景、运行时控制器与编辑器工具文件均未改写。

## 手机上如何操作

- 允许相机权限，扫描有纹理且光照良好的桌面或地面，使用原有按钮固定当前位置。
- 固定后出现初始六栋城市建筑、六栋待收集建筑、右侧实体五槽背包。中心基础建筑锁定，不可拖动或改色。
- 拇指和食指捏合目标并松开：外围收集物进入背包；前五栋占可见槽，第六栋进入 FIFO，队列标志出现。**收集物先进入背包，即使在城市候选格上松开也不直接放进城市。**
- 从背包捏合取出，在城市空置的 X/Z 四邻候选格附近松开完成放置；成功释放槽位后，最早进入 FIFO 的建筑补位。
- 从背包取出的建筑放置失败，会回到原槽位，队列不变；城市建筑在非法位置松开则收入背包或队列。
- 单伸食指指向建筑约 2 秒打开颜色环；指向某个色块约 1 秒确认。颜色环最多打开 8 秒，关闭后冷却 0.6 秒；捏合会关闭颜色环，需松手后重新抓取。
- 短暂丢手时冻结拖动，超过 0.2 秒取消并恢复原归属；暂停、重定位、跟踪中断同样走取消，不会作为正常松手而误收集。
- 相机关闭重开或 EasyAR 地图重建后，保留进程内城市数据，但隐藏空间内容，需重新固定位置。没有新增地图持久化或存档功能。

首次显示手部调试，可点顶部按钮关闭。开启时显示 21 点骨架、捏合中心、目标标记、图像格式/旋转/镜像、推理耗时、各归属数量和总数。骨架应贴合真实手部；坐标偏差必须先排查图像映射，不能靠修改建筑偏移补偿。

## 实际实现与调用关系

```text
原 EasyARController / ARSession / MotionTrackerFrameSource
  ├─ 原 HorizontalPlacementController：水平面放置与地图生命周期
  ├─ EasyARCityBridge：跟踪门控、复制已放置位姿、取消交互、隐藏/恢复内容
  └─ EasyARHandFrameSource：借用 InputFrame 回调并立即复制原生图像
       → 原图格式转换/降采样/转正 RGBA + 每帧元信息与 SDK 显示映射
       → HandTrackingService：MediaPipe CPU VIDEO，单手 21 点
       → HandGestureState：归一化捏合滞回、单指指向、屏幕点平滑
       → HandInteractionController：唯一目标、射线/球形辅助选择、拖动/释放/取消
            ├─ HandColorWheel → CityModel.SetColor
            └─ CityGameController → CityModel → BuildingView / 实体槽位 / FIFO 标志
```

`CityModel` 是城市占用、背包槽、FIFO、颜色与拖动归属的唯一权威。库存拖动时保留原槽，成功提交才释放并补队列；取消与正常释放分开。视觉对象与动画不负责增减记录。收集、入队、补位、放置只改变同一个建筑记录，避免重复生成和丢失。

`GameWorldRoot` 是原 `Placement Content` 下与 `Square` **平级**的单位缩放节点。它复制 `Square` 的位置和旋转，不继承 0.3 倍预览方形缩放；不修改相机、Session Origin 或 EasyAR 的内部流程。

输入侧不使用 WebCamTexture，也不启停 EasyAR 相机。回调内复制 buffer，不保留借用的原生 InputFrame/Image/CameraParameters。识别采用同步 CPU VIDEO，无异步推理队列；结果在下一次检测前复制为普通数据，无手/过期时清空。暂停/禁用会关闭 MediaPipe task、取消模型加载、释放图像缓冲，恢复时重新初始化。VIDEO 时间戳来自 Stopwatch.ElapsedMilliseconds 且严格递增。

图像转换覆盖 Gray、RGB/BGR、RGBA/BGRA、NV12/NV21、I420/YV12，并使用 pixelWidth/pixelHeight 处理行与平面 padding。先按 EasyAR 指定角度顺时针转正给模型，识别后反变换到原图坐标，再通过 EasyAR CameraParameters 的显示映射投到实际相机 pixelRect；镜像与 Fill 裁切由当前 SDK 映射统一处理。MediaPipe 的 Z 只作为关键点信息保留，不作为世界深度；拖动使用抓取时固定的相机朝向平面和抓取偏移。

## 参数和资源入口

集中设置：`Assets/CityBuilder/CityBuilderSettings.asset`。

| 参数 | 当前值 |
| --- | --- |
| 单元尺寸 | 0.048905864 米 |
| 初始城市网格 | (0,0,0) 锁定；(1,0,0)、(-1,0,0)、(0,0,1)、(0,0,-1)、(2,0,0) |
| 收集目标 / 种子 | 6 / 20261026 |
| 收集采样半径 | 按旧实现为 max(1.6,2.25)～3.2 **个单元**，不是 1.6～3.2 米；最多 1000 次尝试 |
| 收集间距 / 城市间距 | 0.95 / 1.05 个单元，并避开背包矩形 |
| 背包 | 固定 5 槽、缩放 0.72，超出 FIFO；中心 (4.2,0,-1.5) × 单元尺寸 |
| 放置 | 屏幕射线落入格内即可；地面空 X/Z 四邻格和有非基点承托的竖直格；禁止负高度、空中放置及抽走上层承托 |
| 动画 | 城市吸附 0.18 秒；背包/补位 0.35 秒 |
| 捏合开始 / 释放 / 确认 | 0.35 / 0.48 / 2 个识别结果帧；保留 held-pinch 移到目标后获取能力 |
| 丢手宽限 / 点平滑 / 拖动平滑 | 0.2 / 0.04 / 0.06 秒 |
| 颜色 | 打开 2 秒 / 确认 1 秒 / 超时 8 秒 / 关闭冷却 0.6 秒 |
| 手部识别 | CPU VIDEO / 单手 / 最高 20 FPS / 输入长边最多 640 像素 |

原来的城市规则不要求移走中间房屋后全城仍连通；也没有额外添加城市候选与背包区域互斥的规则。这些行为按“保留原样”处理。

美术包已导入 `Assets/MonumentRender/`，它提供 Shader、材质、Palette、示例和工具，没有建筑 Prefab。本次只引用 `Generated/MonumentKit` 的 Architecture / Accent / Foundation 材质，**没有修改其 Shader、后处理、材质工具或其他内部资产**，也没有把 Composite 后处理挂到 AR 相机。

建筑 Prefab 位于 `Assets/CityBuilder/Buildings/Prefabs/`：三款 `BuildingPrototype_House_*` 为钟楼住宅、拱廊集市厅和穹顶庭院庙，另有固定灰石喷泉广场 `CityFountain_Base.prefab`。房屋根碰撞盒和外包围为 1×1×1；各模型部件使用美术包 `MonumentRender/Surface`，颜色通过 MaterialPropertyBlock 写入 `_Color`，底座为石灰色、水件为蓝色。叠放时仅隐藏 `Footing_*` 地面部件，屋身和主体碰撞盒保留。

城市放置提示用发光空心正方形展示全部合法地面与叠放格，手指摄像机射线进入可见格内时显示半透明当前建筑预览。未命中格时以松手手指位置的屏幕投影，比较回到来源建筑与最近可用库存格的距离；库存更近才进入背包，否则恢复来源。收集物也可以直接放入城市。初次锁定水平区域后，固定喷泉先出现，普通建筑从中心按网格半径向外弹出，城市约 2.2 秒完成；随后采集建筑逐个弹出，并持续旋转与上下浮动约 2.8 秒后开放交互。

MediaPipe 0.16.3 作为 embedded package 位于 `Packages/com.github.homuler.mediapipe`，保留原许可证；没有整体覆盖 Packages/manifest.json。模型是 `Assets/StreamingAssets/hand_landmarker.bytes`。Android AAR 与旧项目匹配的 ARM64 libc++ 被复用，启动时按 libc++ → OpenCV → MediaPipe 加载。`Assets/CityBuilder/link.xml` 保留 task/protobuf 反射描述符供 IL2CPP 使用。

## 主要新增/修改文件

| 位置 | 作用 |
| --- | --- |
| `Assets/CityBuilder/Runtime/Core/` | 单独 CityBuilder.Core 程序集：数据状态、配置、图像像素转换与手势状态 |
| `Assets/CityBuilder/Runtime/Input/` | EasyAR 图像适配与 MediaPipe 原生初始化/推理/释放 |
| `Assets/CityBuilder/Runtime/Interaction/` | 唯一交互路由和颜色环 |
| `Assets/CityBuilder/Runtime/Gameplay/` | 建筑表现、初始城市/收集生成、实体库存、空间桥接 |
| `Assets/CityBuilder/Runtime/Diagnostics/` | 手机骨架、输入/识别/状态诊断 |
| `Assets/CityBuilder/Editor/` | 场景组装、Android 准备/构建、核心检查、Android Player 脚本编译 |
| `Assets/CityBuilder/Buildings/Prefabs/` | 三款已重绑材质的旧建筑几何 |
| `Assets/Scenes/EasyAR_CityBuilder.unity` | 从原 Demo 派生的正式 Android 玩法入口 |
| `ProjectSettings/EditorBuildSettings.asset` | 玩法场景第一，原 Demo 第二；保留 EasyAR 配置引用 |
| `Assets/MonumentRender/`、MediaPipe package、StreamingAssets、ARM64 libc++ | 导入的美术与必要识别运行资源 |

输入/桥接适配器保留在 Assembly-CSharp 以接入现有 ARPlacement 控制器，纯数据层单独 asmdef；避免为分程序集而修改已经验证的 EasyAR 控制器。

## 已做验证及边界

- Unity Android 目标下资源导入、编辑器脚本编译、场景组装与资源引用检查通过。
- **147 项确定性断言通过**，执行生产 CityModel、FramePixels、HandGestureState 和 CityGameController 初始化/取消代码，覆盖：单一归属、五槽 + 三项 FIFO、失败原槽回滚、取消不补位、成功 FIFO 补位、颜色保留、基础锁定、去重、四邻规则、带 padding 的九种像素格式、四种旋转、镜像/裁切/viewport 偏移映射、捏合滞回，以及默认种子生成六栋城市 + 六栋收集物。
- 场景无 Missing Script；只有一个 EasyAR live frame source 与一个 Camera；游戏根节点比例、Prefab 碰撞体与美术材质引用通过检查。
- Android Player 脚本编译通过，包含 `UNITY_ANDROID && !UNITY_EDITOR` 的设备原生初始化分支。**此项不是完整 Gradle/IL2CPP APK 构建，也不是手机运行验证。**
- 原 EasyAR 场景/控制器/编辑器工具、manifest、GraphicsSettings、QualitySettings 与修改前 SHA256 相同；美术包解包后的 72 个资产/元文件与原包逐字节一致。
- 没有进行 PlayMode、完整 APK 构建或设备运行。实际摄像头图像、MediaPipe native 推理、真实手部对齐、手势拖动/颜色体验、暂停恢复与 APK 安装仍需要手机验收。合成映射断言不能替代真实图像对齐验证。

开发验证入口：**Tools → City Builder → 3. Validate Gameplay and Android**；只检查核心代码可用 **Run Core Checks (No PlayMode)**；只验证 Android 条件编译可用 **Validate Android Player Scripts (No APK)**。菜单 1 为一次性场景生成，已有场景时主动拒绝覆盖。

验证日志：`Logs/CityBuilder-Setup.log`、`Logs/CityBuilder-AndroidValidation.log`。核心检查没有打开相机或运行 native inference。

## 最小手机验收清单

1. 固定空间位置后绕行观察城市；重新放置时没有跟随相机、二次缩放或城市重复生成。
2. 手在画面四周移动，骨架/捏合点与真实手部一致；手离开后骨架消失，过期坐标不继续操作建筑。
3. 依次收集六栋，五槽 + FIFO 1；从库存非法放置回原槽、数量不变；再合法放置，最早等待项补位，FIFO 0。
4. 拖动中遮挡手超过 0.2 秒或切到后台：原建筑归属恢复，不误收集、不丢失；恢复后先松开手才能重新获取目标。
5. 城市合法/非法位置行为与规则一致，锁定基础不动；颜色确认后跨背包、FIFO、城市仍保持。
6. 颜色环满足打开/确认/超时/冷却行为，打开时不会同时拖动。暂停、重新定位会关闭颜色环。
7. 拒绝相机权限或 native/model 加载失败时显示可诊断状态；正常权限恢复/应用恢复后可重新初始化。

若失败，先记录手机型号/Android 版本、调试面板状态与 `adb logcat` 中 `[CityBuilder]`、MediaPipe、EasyAR 相关错误；不要先调整建筑偏移或安装旧 AR 包。

当前没有设备验证结果；CPU 模式的真实耗时、当前原生库组合在验收手机上的兼容性，以及实际 EasyAR 图像/屏幕映射以手机结果为准。本阶段不做广泛机型适配或渲染效果重建。完成本阶段交付后，等待用户验收与确认，再决定下一步。
