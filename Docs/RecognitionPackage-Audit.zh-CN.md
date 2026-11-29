> 历史阶段文档：当前已接入 72 类 / 13 池识别、规范化建筑及快速收集。最新规则与验证结果见 [本次接入报告](RecognitionIntegration-Handoff.zh-CN.md)。下文保留当时状态供追溯。

# 同伴识别包检查与接入方案

检查日期：2026-11-09。检查对象为用户指定的 `ARRecognition_ARTest_完整包(1)` 目录、同名 ZIP，以及目录中的 `ARRecognition_ARTest.unitypackage`。

本轮只读取包内文件，没有导入 unitypackage，没有执行其中的脚本，没有替换现用模型或修改 Packages、ProjectSettings。模型规范化和配置的详细设计见 [建筑资源规范化设计](BuildingAssets-Normalization-Design.zh-CN.md)。机器可读记录见 [PackageAudit.json](Design/Buildings/PackageAudit.json)。

## 1. 最重要的结论

1. **这是基于 AR Foundation / ARCore 的 Android 识别演示包，不能照 README 整包合并到当前 EasyAR 工程。** 依赖片段要求 AR Foundation 5.1.6、ARCore XR Plugin 5.1.6，并要求在 Android XR Plug-in Management 启用 ARCore。
2. **九宫格分类、类别分组和颜色提取算法本身可以保留，图像输入和空间落点必须改接 EasyAR。** 无需为它给当前项目安装 ARCore，也无需第二路相机。
3. **unitypackage 内源码与外面的 Assets 源码不是同一版。** 外面源码有 13 池映射、禁用类过滤和池接口；unitypackage 内没有。后续应以外面的源码为算法参考，并保留本次文件哈希，不能把两种代码交叉覆盖。
4. **模型和标签与当前项目具有同路径、同 GUID，但内容不同。** 整包导入会替换现用十分类资源，使当前严格校验十分类标签的服务加载失败。新旧版本应先并存于不同目录，使用新的 metadata/GUID。
5. **新版是“分块分类 + 多结果展示”，还不是可直接用于奖励发放的可靠多目标检测器。** 它会补入低分结果以凑够数量，正式生成建筑时必须分离“展示候选”与“有效识别”。

## 2. 包内有什么

ZIP 的 24 个文件与当前已解压目录逐项哈希一致。unitypackage 中有 9 条资源路径：8 个文件和一个 Classifier 文件夹；没有完整 Unity 工程、ProjectSettings、依赖包本体、APK 或正式建筑模型。

| 内容 | 用途与边界 |
|---|---|
| `Assets/Scripts/ARElementClassifier.cs` | 相机取帧、TFLite 加载、1/4/9 区分类、结果汇总、主色提取；外部源码另有 13 池映射 |
| `Assets/Scripts/ARStatusHUD.cs` | 显示 AR Foundation 状态、分类、分块结果和色块 |
| `Assets/Scripts/ARBuildingSummoner.cs` | 点击后采样约一秒，产生 2～3 个演示建筑/方块；未连接 CityModel、背包、居民或存档 |
| `Assets/StreamingAssets/Classifier/` | 72 分类模型、标签与 metadata |
| `Assets/Scenes/ARTest.unity` | AR Session、XR Origin、AR Camera、平面和射线管理器、HUD、召唤演示 |
| `Assets/Editor/AndroidGradlePostProcess.cs` | 全局 Android 构建回调；修改生成的 Gradle 文件，不仅对 ARTest 生效 |
| 两份 README | 说明与安装步骤；unitypackage 中说明仍对应旧接口 |
| `Packages_依赖片段.json` | 手动合并用的依赖声明；不是 Unity 自动安装描述文件 |

unitypackage 没有包含 ARCore 的 AAR/SO 或 XR Loader 配置，所以不能仅凭这个包证明同伴原工程的 ARCore Loader 已正确启用。但代码、场景和依赖说明明确以该技术栈运行 Android 演示。

## 3. 两份源码的版本差异

| 文件 | unitypackage | 外面 Assets | 结果 |
|---|---:|---:|---|
| `ARElementClassifier.cs` | 664 行 | 723 行 | 外部增加 `BuildingPools`、`DetectHit.buildingPool`、`TopBuildingPool`、`LastBuildingPools`、`GetBuildingPool`、`IsLabelEnabled` 和过滤 |
| `ARStatusHUD.cs` | 96 行 | 108 行 | 外部增加建筑池显示 |
| `ARBuildingSummoner.cs` | 771 行 | 774 行 | 外部增加禁用类过滤和池名称显示 |
| 包内 README | 246 行 | 270 行 | 外部文档新增池 API 与 13 池表 |
| 模型、标签、场景、Gradle 脚本 | 相同 | 相同 | 逐项字节一致 |

因此，双击 unitypackage 导入后，不能按压缩包根 README 直接调用新版池 API。包内脚本也不会按新版规则排除那些禁用类。

另一个说明与实现差异：README 称“按钮按下时锁定地面”，实际 `BeginSampling()` 没有取落点，`FinishSampling()` 在采样结束后才调用 `TryLockGroundPlacement()`。采样期间移动手机会改变最终落点。

## 4. ARCore / AR Foundation 在哪里，怎样移除

识别脚本并没有直接调用 Google ARCore API，而是通过 AR Foundation 的跨平台接口间接使用 Android ARCore provider。

| 当前位置 | 依赖 | EasyAR 迁移方式 |
|---|---|---|
| `ARElementClassifier.cameraManager`、`frameReceived` | `ARCameraManager` | 订阅当前 `EasyARHandFrameSource.FrameReady`，保留一条相机数据源 |
| `TryAcquireLatestCpuImage`、`XRCpuImage.Convert` | ARSubsystems CPU 图像 | 使用当前已经转正的 RGBA CPU 缓冲，按 tile 矩形缩放到 224×224 |
| `Unity.Collections.NativeArray` | 当前用于 XRCpuImage 转换 | 如果改成现有 byte[] 缓冲并复用 float[]，这部分可移除 |
| `ARBuildingSummoner` 的 `ARRaycastManager` / `ARRaycastHit` / `TrackableType` | AR Foundation / ARSubsystems | 正式生成走已锁定的城市局部坐标和候选格；如需新落点，使用现有 EasyAR 水平面命中 |
| `ARStatusHUD` 的 `ARSession.state`、`subsystem.trackingState` | AR Foundation | 接现有 EasyAR 桥接和诊断状态，或复用当前调试页 |
| `ARTest` 的 Session、XR Origin、AR Camera 等 | AR Foundation / XR Core Utils | 不迁移该场景到正式玩法，保留现有 EasyAR 城市场景 |
| 依赖片段与 XR Loader | ARCore、AR Foundation、TFLite common | 不合并；现有 embedded TFLite CPU runtime 可以作为迁移基础 |

移除 ARCore 不能只取消 Loader 勾选或删除两行 `using`；相机类型、事件、CPU 图像、射线类型和 HUD 也需要一起解耦。否则会编译失败，或没有 provider 提供图像。

建议拆成三层：

```text
EasyAR 图像适配器（现有）
  → 与 AR SDK 无关的分类核心：分块、张量、推理、调色板
  → 不可变完整结果快照
  → 采样与类别/池策略
  → 城市生成请求
```

当前图像 packet 和 `Rgba` 是回调期间借用的数据。不能在九次推理分帧或后台运行时持有它们；若后续为性能而拆分推理，必须先复制到有容量限制的自有缓冲，并绑定同一个帧 ID、采集时间和流代次。不能把九个不同时间的画面当成一次九宫格结果。

## 5. 新旧识别的实际差异

| 项目 | 当前工程 | 同伴外部源码 |
|---|---|---|
| 相机 | EasyAR，共享手部图像流 | AR Foundation CPU image |
| 模型输入 | FLOAT32 `[1,224,224,3]` | 相同 |
| 模型输出 | FLOAT32 `[1,10]` | FLOAT32 `[1,72]` |
| 模型字节数 | 2,093,532 | 2,137,780 |
| 输入预处理 | 转正、左上起始、RGB `/255`、整幅缩放 | 按原 CPU image 切块、RGB `/255`、Conversion transformation=None |
| 分类次数 | 每采样一次推理一次 | 默认每采样一次推理九次 |
| 常态间隔 | 场景 0.15 秒 | 代码默认 0.6 秒；ARTest 场景序列化为 0.5 秒 |
| 召唤采样间隔 | 没有该按钮流程 | 代码默认 0.28 秒；ARTest 场景覆盖为 0.15 秒 |
| 类别汇总 | 锁定前一秒各类累计，再汇总五池选一池 | 每类先取九格最大分；返回 2～3 个细类，再提供去重池列表 |
| 池 | Rock / Tidecity / Forest / Road / Mechanical | 13 个更细的中文主题池 |
| 颜色 | 使用游戏配色和手动颜色环 | 全图 HSV 分箱，最多三个面积色和两个与主色差异较大的颜色 |
| 结果时间 | 有帧 ID、流代次、采集/完成时间，分数独立副本 | `Classified` 无参数，外部读取可复用数组；没有上述时间契约 |
| 冻结时机 | 平面成功锁定前一秒 | 点击召唤后的约一秒；颜色直接取最后一次调色板 |
| 生命周期 | 断流、暂停、模型重载清历史并重新预热 | 有 OnEnable/OnDisable；没有等价的暂停、断流、旧结果失效管理 |
| 与玩法关系 | 判池与结果牌已接线，尚不发建筑 | 独立预览，不进入已有建筑数据系统 |

两版调用代码都使用 RGB `/255`，这只说明调用保持一致，不能证明它与训练时归一化一致。新模型的训练、验证集、准确率和目标机耗时不在包中，需后续实测。

### 已核实的模型标识

```text
当前模型 SHA-256
ba281d27be3b0976f67fb7a071fe74bbb362325772f443d5cccdb7e8cbffde00

新模型 SHA-256
f0877bc2b24783245f656eb36308a467ee7c2a323a7083e406a9fc80a142b3e1

新标签 SHA-256
21fed70f62f1bc3d06e0c3a970d12964caf4971d1dbe4f8bee18242cf0d05a9e
```

新旧张量形状由直接读取 TFLite FlatBuffer 得到，本次没有执行新模型推理。

## 6. 正式接入前需要修正的行为

### 6.1 低分补足不能作为建筑发放依据

`BuildHits()` 在达阈值的候选不足时补到 `minHitsToKeep`。普通类别不必达到 0.18，且会用 `Mathf.Max(1, tileCount)` 把零个达标格显示成至少一个格。水类补足仍受 0.42 限制。

`TopLabel` 对普通类也没有最低分门槛；`PickTopCategories()` 召唤时只对水应用阈值，其他类无论多低都能进入前 2～3 项。

正式结果应保留全部原始分数、真实达标格数、`PassedThreshold` 和可选 `IsDisplayFallback`；有效候选允许是 0 或 1，补足项不能进入奖励计算。水的 0.42、普通类的 0.18 暂作待标定参数。

### 6.2 九宫格不是目标检测

每格输入固定图像分类模型；没有目标框、掩膜或物体追踪。同一物体可能跨格，背景也可能产生高分。跨格最大分不能当作该类物体数量，多个细类可能属于同一池。

正式抽取应先按池去重和合并，再确定一次请求生成几栋；不能简单对每帧 `LastBuildingPools` 循环发建筑，否则会持续重复发放。

### 6.3 性能与方向需要独立验证

常态 0.5 秒九推理约为每秒 18 次模型调用；场景召唤 0.15 秒配置理论上约每秒 60 次，实际还会受同步耗时阻塞。当前手部识别也走 CPU，直接复制该频率可能影响手势与追踪体验。

新脚本没有等价的屏幕方向转正逻辑，`transformation=None` 不能保证与目前 EasyAR 的转正 RGBA 完全等价。应以已有方向约定为统一输入，并保留实际 224×224 tile 预览核对训练样本。颜色为全图提取，不属于某个命中目标；面积比例目前也没有通过 API 输出。

### 6.4 当前十分类契约必须有计划地替换

`ElementClassifierService.RequireCityModel` 校验精确十标签，`CityRecognitionWindow` 固定十类数组和五池公式，城市 HUD 也使用固定标签表。仅替换模型/标签会失败；关闭校验也不能解决统计窗口和 HUD 的不兼容。

应先引入识别 Profile（模型、标签顺序/哈希、预处理、类别映射、阈值），让样本带 ProfileId；不同模型或流代次的样本不能混在一个窗口。原有一秒冻结和断流重置机制值得保留。

## 7. unitypackage 导入注意事项

### 7.1 确定发生的资源冲突

| 路径 | 当前与新包 GUID | 影响 |
|---|---|---|
| `Assets/StreamingAssets/Classifier/model_unquant.tflite` | `88b466afcb83e4840ab96df0d9645537` | 同路径同 GUID，内容由十类变成 72 类 |
| `Assets/StreamingAssets/Classifier/labels.txt` | `d0e80c30a3cf9824cbf95dcdaf4afe62` | 同路径同 GUID，输出顺序与语言完全变化 |

把包文件移动到另一个目录但保留相同 `.meta`，仍会造成 GUID 冲突。未来让新旧模型并存时，必须给新模型资源新的 metadata，并同步修改服务配置路径。不能把原模型与新标签混用。

### 7.2 导入脚本就会编译

即使 ARTest 不在 Build Settings，普通 Assets 脚本仍会参与编译。当前工程没有 AR Foundation/ARSubsystems，直接导入三个运行脚本会产生类型缺失错误；目前精简 TFLite 也没有 `TensorFlowLite.FileUtil`。包中通过 `FileUtil.LoadFile` 读取模型，额外要求 tflite.common。

迁移时复用现有 `UnityWebRequest` 模型加载和 embedded CPU interpreter，就不需要因为这个辅助方法添加整套 common 包。不要覆盖当前已调整 ARM64、Windows Editor 插件平台和 IL2CPP helper 的 TFLite 包。

### 7.3 Editor 文件会影响整个项目

`AndroidGradlePostProcess` 无场景过滤，会给所有 Android 构建加入 UTF-8/path-check 参数，并将 release lint 的 `abortOnError` 和 `checkReleaseBuilds` 设为 false。它是同伴机器上的构建绕行手段，不是识别算法依赖；当前没有依据需要迁入。

### 7.4 推荐迁移顺序

1. 保留原 ZIP、包文件和本次哈希记录。以后需要原样验证 ARCore 演示时，放在单独临时工程。
2. 新模型和标签先进入独立版本目录 `StreamingAssets/Classifier/Profiles/companion72-v1/`，创建新 GUID，保留十分类版本。此步骤本轮未执行。
3. 在现有识别程序集内迁移九宫格与颜色核心；使用现有 EasyAR 帧和 CPU interpreter，避免迁入相机、XR Origin、召唤落点及 Gradle 回调。
4. 使用完整快照、配置映射和有效性规则替换十类硬编码；先在不发放建筑的状态下对照真机输入、时序和耗时。
5. 接入已规范化的建筑目录，最后连接一次性的抽取/发放事务。

unitypackage 只是资产运输方式，导入 Assets 并不会自动完成依赖、XR Loader、模型契约或玩法事务配置。当前包存在源码版本不一致和覆盖冲突，建议后续做选择性迁移，不直接执行 README 的“全部拷入、合并依赖、启用 ARCore”。

## 8. 新版与城市、新模型的组合方式

```text
EasyAR 单相机 → 转正 CPU RGBA
    ├─ MediaPipe → 现有手势与城市交互
    └─ 分块 TFLite + 全图调色板
          → 完整快照（ProfileId、帧、时间、分数、真实命中、颜色）
          → 采样策略（锁定前一秒 / 未来显式召唤请求）
          → 有效类别 → 配置化 13 池 → 同池合并
          → 建筑目录：稳定建筑 ID → 外观变体 → 规范化 Prefab
          → CityModel 一次登记 → 收集区 / 背包 → 拼装 / 居民 / 存档
```

不复用同伴 Summoner 的直接 `Instantiate` 作为正式发放入口，因为它没有建筑归属、FIFO、存档与防重复事务。保留现有城市数据和交互，让新模型只替换表现资源、让新识别只提供生成请求所需的数据。

池层建议采用新版 13 个细主题，旧五池暂保留为旧 Profile 的规则。若美术仍需要“岩层遗城”等大主题，可另加风格标签，不把 13 池强制压回五池。

## 9. 本次检查边界

已完成 ZIP/目录一致性、unitypackage 成员与源码差异、路径/GUID 冲突、TFLite 张量和标签、当前代码接点、模型清点。没有导入或执行同伴代码，没有新模型真实推理、Unity 场景运行、Gradle/IL2CPP 构建或真机精度/性能结果。

只有设计与审计材料写入 Docs。规范化工具、Unity 配置资产生成、识别迁移和建筑池抽取实现均留到后续阶段。
