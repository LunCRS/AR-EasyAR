# EasyAR 水平面放置测试

场景：`Assets/Scenes/EasyAR_HorizontalPlacementTest.unity`。

## 手机上的操作

1. 启动应用并允许访问相机。
2. 对准有纹理、光照充足的地面或桌面，缓慢左右平移手机。避免只在原地转动、扫描纯白墙面或反光表面。
3. 中心准星命中 0.3～4 米内的水平面后，出现边长 30 cm 的绿色正方形。预览随准星更新，短暂稳定后按钮可用。
4. 点击“固定当前位置”，正方形变为蓝色，并保持当时显示的位置与朝向。可以绕行观察，或移开镜头后返回。
5. 点击“重新放置”回到预览模式。

应用使用 EasyAR 自有运动跟踪的 SLAM 模式，不依赖 ARCore。界面显示设备质量等级和当前跟踪状态；其他机型仍需实际测试 EasyAR 运动跟踪支持情况。

## 位置保持的边界

位置只保留在当前运行的同一张 SLAM 地图内。固定后不会停止相机或 SLAM，也不会把正方形挂在相机下面。

跟踪暂时丢失时隐藏正方形、保留坐标，恢复同一地图定位后再显示。原生跟踪器关闭重开、会话重建或应用重启后，需要重新放置。实际定位可能漂移，不能保证所有环境下始终准确。

此版本的水平面命中 API 返回三维点，没有公开平面边界。因此预览表示命中了水平面，不保证整个 30 cm 正方形都落在桌面边缘以内。当前场景不执行空间地图持久化、网格重建或真实物体遮挡。

## Unity 与 APK

菜单 `Tools → AR Placement` 提供生成场景、配置 Android、检查场景和构建 APK 四个命令。重新生成场景会重建该测试场景。

构建命令输出：`Builds/Android/EasyAR-HorizontalPlacement.apk`，并生成同目录的 `BuildResult.txt`。该命令仅打包测试场景，适合安装验证。

设置使用 IL2CPP、ARM64、最低 Android 7.0 / API 24、自动选择已安装 Target SDK、OpenGLES3、竖屏与 APK 格式。测试 APK 使用开发构建和调试签名。

`Assets/Plugins/Android/LauncherManifest.xml` 排除了 EasyAR 权限 AAR 因旧 target SDK 被合并器隐式追加的电话状态和外部存储权限；当前测试只需相机和网络权限。以后如果加入读写公共存储的功能，应重新检查相应权限与 Android 存储 API。

Android 包名已按 License 绑定值设为 `com.mycompany.myproject`，保留已填写的 EasyAR License。EasyAR 自带 BuildProcessor 会校验授权并将配置及所需着色器带入构建；无需把 License 放进业务脚本。如果提示包名或授权不匹配，应在 EasyAR 后台和 Unity 设置中核对，不应直接忽略校验。

## 本次构建验证

2026-10-31 已成功构建 APK，Unity 报告 0 错误、0 警告。安装包大小为 42,247,618 字节（约 42.25 MB），APK v2 签名校验通过。

已核对最终 APK：包名为 `com.mycompany.myproject`，最低 API 24、目标 API 35，原生架构仅 `arm64-v8a`；包含 EasyAR 原生库与已填写的 License 配置，没有 ARCore 必需项。权限仅为 `CAMERA` 和 `INTERNET`，已移除合并器隐式追加的电话与存储权限。

Unity 场景引用与构建检查已通过，中文界面预览见 `Builds/Validation/Placement-UI.png`。当前未连接 Android 设备，尚未验证小米 15 Pro 的相机、运动跟踪和位置保持效果；以下步骤需要在真机执行。

## 真机验收

- 扫描地面、桌面并上下切换，确认预览高度和方向正确。
- 固定后绕行一圈，观察是否仍与原位置对齐。
- 移开镜头、短时遮挡后返回原扫描区域，观察重新定位表现。
- 切到后台再返回，区分暂停恢复与跟踪器重建提示。
- 点击重新放置，确认能够再次命中并固定。
- 在小米 15 Pro / Android 16 与其他目标机型分别验证，不以编辑器 Play 模式替代传感器测试。

中文字体使用 Noto Sans CJK SC，许可位于 `Assets/ARPlacement/Fonts/OFL.txt`。
