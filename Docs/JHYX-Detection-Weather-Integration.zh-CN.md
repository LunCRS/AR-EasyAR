> 本文为历史阶段记录。当前已更新到 V7 建筑和单模型 40 类，最新规则与验证结果见 [2026-11-30 项目更新](Project-Update-20261130.zh-CN.md)。

# JHYX 检测与天气接入

`Assets/Scenes/EasyAR_CityBuilder.unity` 的 `City Builder - Composition Root` 已启用检测与天气功能。检测使用 EasyAR 已有相机帧和 TFLite 服务；天气使用定位/备用城市、联网实况、粒子效果与屏幕 UI。

## 功能

- 左上角显示“已识别：物体名称”、物体类型、置信度以及最多三个物体名称标签；名称去掉模型编号，相同名称合并显示。未达到阈值或图像中断后清除旧标签，提示重新对准物体。垃圾桶等不参与建筑奖励的类别同样可以显示名称。纹理分类继续单独显示。
- 六个 JHYX TFLite 模型持续参与识别；结果以建筑池 ID 写入项目当前识别快照，继续供城市收集玩法使用。
- 右下角显示天气。首次使用北京备用坐标；点击“定位天气”后申请设备定位并重新请求天气，定位失败时回退备用坐标。
- “天气调试”面板可切换晴、云、雾霾、雨雪和雷天气。点“恢复实况”解除调试锁定并恢复联网结果。
- 雨、雪、雾、雷等视觉效果跟随 EasyAR 相机；可用 EasyAR 当前放置平面更新效果的地面方向，尚未命中平面时用设备重力估算。

模型放在 `Assets/StreamingAssets/Classifier/JHYX`，没有覆盖项目原有的 `model_unquant.tflite`、`labels.txt` 或纹理模型。项目已存在的 `wenli.tflite` 继续提供纹理分类。

## 具体修改

| 文件/资源 | 修改用途 |
| --- | --- |
| `Assets/CityBuilder/Runtime/Gameplay/JHYXMultiModelClassifier.cs` | 新增多模型推理服务，读取对方六模型清单与 50 个输出标签；使用已转正的 EasyAR RGBA、RGB 0～255 输入、多标签融合、水面独立阈值、类别到建筑池的映射、连续结果稳定处理和调色板提取。 |
| `Assets/CityBuilder/Runtime/Gameplay/CityRecognitionController.cs` | 把同一 EasyAR 图像通知新增服务；采集环境时优先取多模型历史快照，新服务未就绪时沿用原 37 类服务。 |
| `Assets/CityBuilder/Runtime/Gameplay/JHYXFeatureRuntime.cs` | 连接功能组件，绑定 EasyAR 实际相机，并把现有放置平面/水平面命中提供给天气效果。 |
| `Assets/CityBuilder/Runtime/Weather/ARWeatherHUD.cs` | 移植同伴的天气网、Open-Meteo、CMA、wttr.in、met.no 请求与天气映射；增加立即定位刷新、恢复实况、默认城市标记和串行刷新。关闭原 IMGUI 常驻界面，由新的 UGUI 显示。 |
| `Assets/CityBuilder/Runtime/Weather/ARWeatherVFX.cs` | 保留雨雪雾雷粒子与闪电逻辑，移除 AR Foundation 相机查找，绑定 EasyAR 相机；支持真实水平面和重力估算。 |
| `Assets/CityBuilder/Runtime/Weather/JHYXFeatureOverlay.cs` | 新增中文、安全区适配的检测/纹理/天气 HUD 和 13 种天气调试按钮；布局避开底部采集键，教程或全屏页面打开时让出界面。 |
| `Assets/Resources/JHYXWeather/WeatherParticles.mat` | 显式保留天气粒子所需 Shader，避免仅用 `Shader.Find` 时在构建中被裁剪。 |
| `Assets/Plugins/Android/LauncherManifest.xml` | 在原有清单中合入网络、网络状态及粗略/精确定位权限，继续保留原电话/存储权限排除项。 |
| `Assets/CityBuilder/Editor/JHYXFeatureInstaller.cs` | 提供幂等安装菜单与 Android 脚本编译入口；组件已经安装并保存，无须再手动操作。 |
| `Assets/CityBuilder/Editor/JHYXNoARCoreBuildGuard.cs` | Android 构建前检查 EasyAR 的 External 设置及 Unity ARCore 包依赖。 |
| `Assets/Scenes/EasyAR_CityBuilder.unity` | 保存新增分类器、天气服务、天气特效、HUD 和运行时桥接组件。 |

对方 AR Foundation 版分类/状态/占位建筑脚本、`ARTest` 参考场景、包依赖片段、AndroidManifest 和 Gradle 修补器没有整套导入。占位建筑召唤的用途由项目现有真实建筑采集流程承担；采集使用新增服务的环境快照、建筑池 ID 和画面主色。

没有新增摄像头、AR Session、AR Foundation 包或 ARCore XR Provider。EasyAR 的 `ARCoreSDK` 保持 `External`，当前场景继续走自有 SLAM。首次检测间隔默认 0.75 秒，每个模型分散到不同 Unity 帧执行；默认整图分类，也可在 Inspector 调整 `gridSize`。一般类别阈值 0.35，水面为 0.50。纹理反馈单独显示，不参与建筑池。

可供后续业务订阅的接口包括 `JHYXMultiModelClassifier.ResultUpdated`、`LastHits`、`LastBuildingPools`、`LastPaletteColors`，以及 `ARWeatherHUD.WeatherChanged`、`Kind`、`WeatherText`、`ForceWeather`、`ClearDebugOverride`。`ARWeatherVFX.SetGroundPlane` 接收世界坐标位置及法线。

## 构建入口

在 Unity 的 `File → Build Settings` 选择 Android，保留当前已经启用的 `City_Onboarding`、`EasyAR_CityBuilder` 场景顺序，然后 Build。当前工程使用 IL2CPP、ARM64、最低 API 24。不要按同伴说明安装/启用 ARCore。

当前工程自带的旧 `Tools/City Builder/4. Build Android APK` 菜单只打包主玩法和水平面测试场景，不包含引导页；本次验收若需要完整引导流程，使用上面的 Build Settings 场景列表。

## 验收

1. 使用 Unity 2022.3 打开 `Assets/Scenes/EasyAR_CityBuilder.unity`，在有纹理的地面或物体前启动 EasyAR 自有 SLAM。
2. 等待左上角显示分类标签；移动视角后观察标签和命中类别变化。进入城市收集流程并采集，确认已有建筑池能获得识别快照。
3. 等天气首次加载备用城市结果；点击“定位天气”并授予定位权限，确认天气文字更新为当前位置结果。拒绝定位权限时应继续使用备用城市。
4. 打开“天气调试”，逐个测试小雨/大雨、雪、雾和雷。应出现对应粒子/闪电；点“恢复实况”后回到联网天气。
5. 构建 Android APK 后在真机验收相机权限、定位提示、EasyAR 跟踪和界面响应。Android 构建前的 `JHYXNoARCoreBuildGuard` 会拒绝非 `External` 的 EasyAR ARCore SDK 设置或 `com.unity.xr.arcore` 包依赖。

这次的合成帧预览记录在 `Docs/Validation/JHYX-Preview.txt`，界面截图为 `Docs/Validation/JHYX-Snow-Preview.png` 和 `Docs/Validation/JHYX-Weather-Controls.png`。它覆盖模型加载/推理、天气请求、粒子切换和 UI；真实摄像头、GPS 权限和设备跟踪仍须用 Android 真机完成最后验收。

编辑器与 Android Player 脚本最终编译通过，结果见 `Docs/Validation/JHYX-Compile.txt`，日志见 `Logs/JHYX-CompileFinal.log`。预览时六模型完成合成 RGB 帧推理、雨雪发射粒子、雷天气切换，并取得默认北京“多云”的联网结果。这不能作为真实环境分类准确率或真机定位结果。未执行完整测试套件、APK 构建或手机安装；临时预览驱动代码已移除，仅保留结果与截图。
