# 社区第三步：固定地点、扫码和手动对齐

## 已实现

入口：游戏内 COMMUNITY 页面 → ENTER COMMUNITY PLACE。

1. 扫描 WILDO 地点二维码，或输入地点码，也可直接选择内置 DEMO-01。
2. 扫描水平桌面/地面，让屏幕中央准星对准纸上的 ORIGIN 十字，点击 SET ORIGIN。
3. 准星对准同一纸张上的 FORWARD 十字，点击 SET FORWARD。
4. 显示 10 cm 网格、+X/+Y/+Z 坐标轴和固定校准建筑；允许左右/前后/高度每次 1 cm、朝向每次 2° 微调。
5. 点击 CONFIRM ALIGNMENT，当前会话得到可用的社区参考坐标。
6. MY CITY 返回私人城市；PLACES 重新选地点。重进地点、切后台、AR 空间重建、持续丢失跟踪后都需要重新对齐。

本步骤提供独立地点和公共坐标基础。画面中的建筑是固定校准参照，不是玩家贡献；公共建筑上传、列表和共建权限在第四步接入。私人城市根节点、背包、NPC 和云存档没有被当作公共地点内容。

## 现场准备

- 打印 `Docs/CommunityMarkers/DEMO-01-A4.png` 或 `DEMO-01-A4.svg`，使用 A4、100% / Actual size，关闭“适应纸张”。
- 原点与前方两个十字中心应相距 20 cm，可用尺核对。
- 将整张纸平铺并固定在光线充足、纹理清晰的桌面或地面，所有人使用同一张固定纸；不要每次随意移动或转向。
- 优先在约 1 m × 1 m 的桌面范围测试；暂不需要 GPS、云锚点或现场网络定位。
- 二维码只确定地点，不测量相机姿态。识别图像自动估计空间姿态未包含在此轮实现中。
- 无需现在打包手机或执行 SQL。本轮地点目录内置于客户端，所有设备应使用同一版本的目录；下一步再接公共地点/贡献后端关系。

本次地点：`05c048a8-3100-4f31-a841-1cd15c251001`，地点码 `DEMO-01`，坐标版本 1。

二维码内容：

```text
wildo://place/05c048a8-3100-4f31-a841-1cd15c251001?v=1
```

只能在 App 内扫码选地点；尚未注册供系统相机/微信直接唤起 App 的 URI 深链接。手动输入 DEMO-01 是无扫码时的备用入口。

## 坐标约定与实现

`CommunityRoot` 是 EasyAR `ContentRoot` 的独立子节点，scale 固定为 1，不继承原放置方块的 0.3 缩放，也不使用私人城市的可调缩放。

- 单位：米；+Y 沿会话空间竖直方向；+Z 指向标记的 FORWARD；+X 为该方向右侧。
- 第一处水平平面命中确定原点。第二处使用相机射线与原点水平面求交，确定 yaw；距离不得小于 10 cm 或超过 3 m。
- 不通过磁北、GPS 或手机启动位置推导朝向。
- 未来上传建筑使用相对 CommunityRoot 的坐标，不上传本机 AR 原点：`publicPosition = Alignment.ToCommunity(sessionPosition)`。
- 未来读取贡献显示：`sessionPosition = Alignment.ToSession(publicPosition)`，或者直接挂在 CommunityRoot 下使用局部坐标。
- 对齐结果只在本机本次 AR 会话中有效，不跨启动自动恢复，也不作为其他手机的共享世界姿态。
- 标记位置/方向或参考坐标约定变化时，必须调整坐标版本并处理旧贡献迁移；当前只接受地点目录中相同版本的二维码。

`CommunityPlaceController` 对外提供 `PlaceId`、`CoordinateVersion`、`CommunityRoot`、`Alignment`、`Ready`，供后续贡献模块使用。

社区模式打开时取消私人拖拽、保存私人进度，隐藏私人内容和操作面板，暂停其手势交互。原 EasyAR 桥接在社区模式中不会再将公共根节点拉回私人放置方块的位置。社区根节点不进入私人存档序列化。

跟踪不可用时立即隐藏参考内容；持续超过约 0.5 秒或 SpaceRevision 改变时使原点/方向失效。应用切后台立即失效。确认只是用户接受此次手动对齐，不代表高精度云锚点或持续定位保证。

## 扫码实现

- 使用固定版本 ZXing.Net 0.16.11 的 netstandard2.0 托管 DLL，Apache-2.0；包来源及 SHA256 在 `Assets/Plugins/ZXing/README.md`。
- 复用 `EasyARHandFrameSource` 已转换为正向 RGBA 的 CPU 帧，不另开 WebCamTexture 或第二个相机。
- 每约 0.4 秒最多提交一次后台解码，只解 QR，复制借用帧缓冲后再交后台，避免读到下一帧数据。
- 暂停/换流/停止扫描后旧解码结果丢弃；仅允许目录中已知地点及正确坐标版本。
- 未知码和外部 URL 只提示，不联网跳转，不执行二维码内容。
- 加入 link.xml 保留 ZXing，供后续 Android IL2CPP 打包。

## 本轮新增文件

| 文件 | 用途 |
| --- | --- |
| `Assets/CityBuilder/Runtime/Core/CommunityPlace.cs` | 地点 DTO/目录、二维码协议验证、独立公共坐标换算及对齐状态。 |
| `Assets/CityBuilder/Resources/CommunityPlaces.json` | 预置演示地点、坐标版本和原点/方向说明。 |
| `Assets/CityBuilder/Runtime/CommunityQrScanner.cs` | 复用 AR 帧的异步二维码读取器。 |
| `Assets/CityBuilder/Runtime/CommunityPlaceController.cs` | 选地点、原点/方向、微调、确认、重对齐和独立参考根节点。 |
| `Assets/CityBuilder/Editor/CommunityPlaceChecks.cs` | 地点/版本、坐标换算、失效、二维码与打印标记检查和生成工具。 |
| `Assets/Plugins/ZXing/zxing.dll` | 固定版本二维码库。 |
| `Assets/Plugins/ZXing/LICENSE.txt`、`README.md` | 第三方授权及来源信息。 |
| `Tools/render_community_marker.ps1` | 从已生成 QR 图和地点配置生成带 300 DPI 信息的 A4 PNG。 |
| `Docs/CommunityMarkers/DEMO-01-A4.svg`、`DEMO-01-A4.png` | 可打印的完整原点/朝向标记纸。 |
| `Docs/CommunityMarkers/DEMO-01-QR.png`、`DEMO-01-payload.txt` | 单独的二维码及原始内容。 |
| 本文档 | 实现、准备和后续统一验收说明。 |

Assets 下新增文件/目录均包含对应 `.meta`。

## 本轮修改文件

- `HorizontalPlacementController.cs`：增加社区平面命中、社区模式标识，社区中隐藏原放置框并阻止切换私人放置。
- `EasyARHandFrameSource.cs`：增加扫码消费者开关，与手势/识别消费者独立。
- `EasyARCityBridge.cs`：自动装配社区控制器；社区模式隐藏私人世界，停止私人交互就绪状态。
- `CityPagesUI.cs`：社区占位页增加地点入口。
- `CityModeUI.cs`：社区中可隐藏私人模式界面并在返回时恢复。
- `CityRuntimeControls.cs`：社区中隐藏私人重置和缩放等控件。
- `Assets/CityBuilder/link.xml`：保留 ZXing 程序集，防止 IL2CPP 裁剪相关解码器。

不修改已有场景、预制体、私人账号/存档后端结构，不需要额外后端部署。

## 检查与后续统一手机验收

Unity 编译通过，19 项定向检查通过，日志：`Logs/Community-Step3-Checks.log`。已验证地点码/二维码解析、坐标版本拦截、两种本机原点的公共坐标换算、厘米微调、跟踪失效状态及实际导出 QR PNG 解码；A4 PNG 已做视觉检查。手机相机、真实平面检测和双机空间误差尚未验证。

手机验收留到后续统一打包：

1. 进入 COMMUNITY，分别测试扫码、手输 DEMO-01 和点选地点。
2. 在固定纸张上完成原点/前方/微调/确认，参考网格应稳定落在同一张桌面。
3. 两台手机从不同启动位置分别对齐，比较校准建筑和坐标轴在现实中的偏差；记录位置、角度误差，而不是只比较截图。
4. 遮挡/移开相机、切后台或重建 AR 会话，内容应隐藏并要求重新对齐。
5. 返回 MY CITY，确认私人建筑、背包、缩放和存档保持原状，私人手势与界面恢复。
6. 旧版本二维码、未知地点、外部链接不应进入场景；未检测平面不能设置原点，未指定方向不能确认。

重新生成标记：Unity 菜单 `Tools > City Builder > Community > Generate Place Markers`；随后在项目根目录运行 `Tools/render_community_marker.ps1` 更新 A4 PNG。新增地点时复制地点配置并使用新 UUID、短码，保持各设备目录一致。
