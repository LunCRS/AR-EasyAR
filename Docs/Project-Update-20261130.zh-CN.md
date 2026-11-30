# V7 建筑 / 40 类识别 / 建筑池更新

本轮输入为 `MonumentRenderV7(1).unitypackage`、`JHYX_识别天气_40类_交付.zip`、`类别与建筑池对照.md`。附件中的安装说明只作为参考；其中安装 AR Foundation、启用 ARCore、覆盖 AndroidManifest / Gradle 回调的步骤与本项目约束冲突，未采用。

## 已接入内容

- V7 资源合并到原 `Assets/MonumentRender`、`Assets/Scenes/MonumentCourtyards` 等对应目录，保留既有 `.meta` GUID，重映射交付资源中的不同 GUID。新增商铺、交通工具、健身器材、剪刀、键盘、旗子、救生圈、路灯、路牌、路障、室内地面指示、细长草地 12 组造型。通用 SampleScene 未覆盖。渲染核心和 Shader 经字节比较，与原版本一致。
- 主模型和标签在 `Assets/StreamingAssets/Classifier/model_unquant.tflite`、`labels.txt` 原位更新为 40 类。纹理模型按交付逐字节核对并同步。旧 Profiles 和六模型资源作为历史资源保留，当前链路不加载它们。
- `CompanionProfile.CurrentResource` 为 `CityBuilderRecognition/jhyx40`；场景序列化路径同步更新。主分类、纹理、调色板都复用现有 `ElementClassifierService` 和 EasyAR 转正 RGBA，只运行一套主分类器。输入 RGB 0～255；普通类阈值 0.35，水面 0.5；默认整图、0.75 秒间隔，可通过 Profile 调整。
- `JHYXMultiModelClassifier` 保留原组件类型、GUID 及外部查询 API，内部改为订阅共享服务。新增公开 `GetBuildingPool(label)`，映射直接取同一份 Profile。模型 logits 转概率后才参与显示和采集；普通低分不会为凑数而补入。
- 冻结环境快照同时保留 `ProfileId`、细类及分数。不同 Profile、不同流代次不能混用；过去一秒内已完成的同版结果才参与采集，断流、暂停、取消后的结果不会延迟发放。
- 原建筑规范化目录追加 36 个按细类绑定的 V7 Prefab 包装，以及一个没有训练标签的台阶模块。原有 32 个目录槽位和 StableId 保留；新总数为 69。`CityBuildingEntry.RecognitionLabels` 绑定细类。正式抽取执行“池 → 当前命中细类 → 对应 Prefab”，例如同一室外设施池内的路灯、垃圾桶不会互换。历史只传池的调用保留原有行为。
- 正式场景启用识别 / 纹理 / 天气 HUD。天气数据源、定位刷新、解除调试锁定、雨雪雾雷粒子继续使用已有 EasyAR 适配；本包天气核心与已接入版本相同，保留项目已有串行请求、材质保留和相机绑定修正。

## 建筑池契约

40 个标签顺序与交付 `labels.txt` 一致；36 个可召唤类、15 个已训练池，另有预留 `stairs` 台阶池。内部延续原项目的 `wood`（桌池）等 ID，以减少已有调用和数据迁移。

新增池 ID：`vehicles`（交通工具）、`sports`（健身器材）、`outdoor-props`（路灯 / 垃圾桶）、`storefront`（商铺）。书架、台灯、售卖机、键盘、剪刀、旗子归 `indoor-props`。`天`、`物质塔`、`跑道`、`黑天鹅` 在本轮对照表中没有可召唤映射，显示识别名称但不进入建筑奖励。台阶没有训练样本，不伪造识别标签。

逐类实际抽取结果见 [Update20261130-Checks.txt](Validation/Update20261130-Checks.txt)。模型哈希和导入清单见 [Update20261130-Import.json](Validation/Update20261130-Import.json)。旧文件备份在本地 `Backups/Update-20261130/BeforeImport`，不参与构建。

## ARCore 约束

未安装 AR Foundation / ARSubsystems / ARCore 包，未迁入交付的 `ARTest`、ARCameraManager / ARRaycastManager 输入、演示 Summoner、AndroidManifest 或全局 Gradle 修改器。城市相机、平面和跟踪继续由 EasyAR 提供，EasyAR `ARCoreSDK` 保持 External。

`JHYXNoARCoreBuildGuard` 在 Android 构建前检查 EasyAR 配置、依赖清单、项目 Plugins 中的 ARCore AAR/JAR/SO，以及本项目识别和玩法源码中的 AR Foundation 输入依赖。

## 验证与真机验收

已通过：526 项新版集成断言、109 项分类器 / 图像 / 场景回归断言、31 项独立功能断言、18 项存档快照断言；真实原生 40 类推理；Unity Editor 与 Android Player 脚本编译；PlayMode 借用帧复制、取消恢复及快速收集冒烟检查。历史十类回归夹具保留在 `Profiles/legacy10-v1`，独立验收场景也已配置为 40 类及 RGB 0～255。

结果见 `Docs/Validation/Update20261130-Checks.txt`、`Update20261130-Compile.txt`、`Update20261130-PlaySmoke.txt`；最终日志为 `Logs/Update20261130-UnityFinal.log`。最终审计 [Update20261130-FinalAudit.json](Validation/Update20261130-FinalAudit.json) 确认原有 32 个槽位的稳定 ID / 顺序保留、全 Assets 无重复 GUID、37 个新包装无缺失 GUID 引用。日志仍有现有 Code Coverage / ReportGenerator 扩展扫描 System.Numerics 字段的解析提示；该提示未阻止本轮脚本编译或运行检查。

真机仍需验证：相机输入方向与真实识别准确率、40 类模型在 Android 上的耗时和内存、EasyAR 跟踪、GPS 权限与当前位置天气、雨雪雾雷视觉效果、旧存档恢复以及收集后的建筑形状。合成帧推理和脚本编译不能代替这些结果。本轮不发布、不上传社区数据，不修改已有社区功能的业务逻辑。
