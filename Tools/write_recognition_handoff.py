import json
from pathlib import Path
d=json.loads(Path('Docs/Design/Buildings/ConfigurationDraft.json').read_text(encoding='utf-8-sig'))
names={'plants':'绿植池','chairs':'椅子池','wood':'木纹池','trees':'树木池','track':'跑道池','flowers':'花池','gray-floor':'灰地地毯池','utility':'栏杆管道消防池','stone':'石头池','stone-path':'石头路池','water':'水池','indoor-props':'室内道具池','brick':'砖池'}
models={'monument.bookshelf':'书架','monument.brick-hall':'砖墙建筑','monument.desk-lamp':'台灯建筑','monument.floor-tile':'地砖建筑','monument.hydrant-house':'消防栓建筑','monument.leaf':'叶子建筑','monument.manhole-pavilion':'井盖圆亭','monument.pebble-house':'石子屋','monument.planter':'绿植块','monument.rail-4':'栏杆4建筑','monument.red-flower-park':'小红花公园','monument.stone-step':'石阶建筑','monument.track':'跑道建筑','monument.tree-fence':'树底白栅栏','monument.tree-park':'树公园'}
entries={e['buildingId']:e for e in d['catalog']['entries']}
text='''# 13 池识别与建筑收集接入报告

本次已接入外部包松散 Assets 中的 72 类模型与 13 池映射，复用现有 EasyAR 图像流、相机和 SLAM。没有导入包中的 ARTest 场景、AR Foundation/ARCore 依赖或 Gradle 后处理。

## 当前操作

- 普通建造：扫描并锁定平面后，用既有握拳 → 张掌手势展开。每次实际展开都清除上批未收集建筑，并按当时环境重新生成 2 或 3 个。两种数量各 50%；收集之后不会补位。追踪恢复不会触发新一批。
- 快速收集：本次启动尚未首次展开建筑区时，右滑屏幕进入，左滑返回。下方只有一个圆形按钮；点击即读取按钮触发前一秒的识别结果，清除原来的未收集建筑，尝试生成一对新建筑。
- 快速模式通过 EasyAR `HitTestAgainstHorizontalPlane` 在画面中随机尝试最多 48 条射线；只接受相机下方至少 0.15 m、相距相机 0.35–2.5 m 的水平命中。两点间距至少 max(0.20 m, 3 × CellSize)。未找到两个有效位置时整对不生成，并提示重试。不会虚构地面，也不会在只找到一个点时生成半批。
- 快速建筑固定在同一 EasyAR 会话的 ContentRoot 坐标中，生长 1.2 秒并旋转。拇指与食指捏取，松开即收集；建筑在 0.45 秒内飞向屏幕左下角，提示“已收集到背包！”。失手/追踪中断取消抓取；会话空间重置清除未收集物。
- 两种模式共用 CityModel 的五格背包和 FIFO 队列。收集在松手时只提交一次，飞行动画不拥有物品。已收集数据立即走现有保存流程，返回正常建造后可见。

## 完整随机规则

1. EasyAR 已转正、未镜像的 RGB 图像送入新 FLOAT32 224×224 模型，RGB /255。默认 3×3 九宫格，每格一次 CPU 推理、2 线程；每个类别取九格最高分，同时记录达到阈值的格数。
2. 每份九宫格任务复制一份有界图像缓冲，分九个 Unity 帧执行，避免同一帧连续九次推理。新任务起始的最小间隔为 0.35 秒；任务未完成时不叠加任务，实际更新速度受设备和手势推理耗时影响。
3. 展开/圆钮触发时记 t0，仅纳入捕获时间在 [t0−1 秒, t0] 且推理完成时间 ≤ t0 的结果。对每类在这些结果上的分数取均值；没有可用结果、模型/输入不可用时不发放。
4. 排除六个未启用类别。普通类别要求均分 ≥0.18，水类 55/56 要求 ≥0.42；按均分选最多三类，同分按模型输出索引排序。不会为凑够两类把低于阈值的结果当成有效命中。
5. 将这些有效类别映射到池。同一个池出现多类时，以其中最高均分作为该池权重，避免同类标签多的池仅因标签数量获得额外权重。空池保留提示；如果还命中其他有模型的池，就只在那些实际命中的可用池中按权重归一化抽取。如果全部为空，则本批为 0 个，等待用户指定占位模型。
6. 每个建筑独立按池权重抽池。例如绿植 0.6、砖 0.3，则每次抽池分别约 66.7% 与 33.3%，同一批可以来自同池。
7. 每个池内先抽“逻辑建筑”。所有逻辑建筑等权，使用跨批次洗牌袋：本轮候选未用完前不重复，用完重新洗牌。单模型池需要两个/三个时会重复同种建筑；跨洗牌袋边界也可能相邻重复。
8. 抽中逻辑建筑后，再在它的所有已接入版本中等概率抽外观版本。有三个版本的砖墙不会因此比只有一个版本的地砖更容易作为逻辑建筑被抽中。
9. 颜色来自该秒内最后一份有效图像的全图 HSV 直方图：最多三种大面积色、两种对比色，再等概率选择一种。颜色不是按识别标签或建筑分别从对应局部区域采样。包装器保留原始多色材质，只对非底座、非高饱和/非深色区域施加 35% 混色调制，不改源材质。
10. 普通模式的环绕位置按随机角度与随机半径选取，避让已有城市、背包和本批建筑；极拥挤时在后段尝试扩大半径，最多 1000 次。场地完全无可放位置时数量可能不足，并显示实际数，不自动补位。

原包会用低分普通类别补足最低命中数量。本次将这种显示兜底与建筑发放区分：界面仍可显示实时 Top 3，发放必须达到阈值，避免无关建筑。快速模式读取“过去一秒”，也替代了原包按钮后等待下一秒的方式。

## 每种扫描结果与候选建筑

以下每行列出该池全部有效扫描标签。任意一个标签命中该池后，都有机会抽到同一行列出的全部逻辑建筑；并非“识别台灯只能获得台灯”。括号内为模型版本数。空池未配置占位。

| 建筑池 | 模型输出索引与全部扫描标签 | 可能出现的建筑（版本数） | 逻辑数 / 版本数 | 数量评价 |
|---|---|---|---|---|
'''
for pool in d['pools']:
    pid=pool['poolId']; labels=[l for l in d['recognitionProfile']['labels'] if l['enabled'] and l['poolId']==pid]
    members=[entries[m['buildingId']] for m in pool['proposedMembers']]
    scan='、'.join(f"{l['outputIndex']} {l['modelLabel']}" for l in labels)
    candidates='、'.join(f"{models[e['buildingId']]}（{len(e['variants'])}）" for e in members) or '**空，待用户决定**'
    count=len(members); variants=sum(len(e['variants']) for e in members)
    assessment='尚不可发放' if count==0 else '单种偏少，2–3 个必重复' if count==1 else '两种可用，3 个会重复' if count==2 else '可支持 2–3 个批次的种类变化'
    text+=f'| {names[pid]} | {scan} | {candidates} | {count} / {variants} | {assessment} |\n'
disabled=[l for l in d['recognitionProfile']['labels'] if not l['enabled']]
text+='\n未启用、不发建筑的输出：'+ '、'.join(f"{l['outputIndex']} {l['modelLabel']}" for l in disabled)+'。\n'
text+='''
合计：13 池，9 池有模型、4 池为空；15 种逻辑建筑、22 个可抽外观版本。另生成了垃圾桶祭坛、黑猫、塑料半透明墙三个包装，但未加入任何识别池。总共 25 个规范化包装。版本之间外观差异可能很大，例如 batch-flat 是原有平顶模块，并非 plot 的简单换色；见[全部模型预览](../Logs/NormalizedBuildingContactSheet.png)。

**待用户决定的四池：椅子池、木纹池、灰地地毯池、水池。** 没有使用喷泉代替水池，也没有擅自借用黑猫等未映射模型。

现有数量足以验证流程，单模型池不适合长期收集玩法；建议优先补齐四个空池，再给树木、跑道、花、石头、石头路五个单种池补至少一种逻辑建筑。不要把同一建筑的多个版本当作池内种类充足。

新建存档仍有固定基座与五个初始建筑。它们属于城市初始内容，不是周边采集批次：五个初始建筑使用既有固定 seed，从已启用的 22 个版本中等概率选取；存档恢复保留已建建筑。三个旧临时模型只保留在目录的 legacy 槽位 0–2，用于旧存档兼容，不进入环境抽取池；固定喷泉基座继续承担原有中心建筑功能。

## 资源与后续美术更新

- `Assets/CityBuilder/Resources/CityBuilderBuildings/Catalog.asset`：运行时建筑目录，包含稳定 BuildingId/VariantId、池、源 GUID、包装预制体引用。
- `Assets/CityBuilder/Editor/BuildingNormalizationSeed.json`：可维护的规范化输入。后续美术新增/重导入后，在此登记新源 GUID、稳定逻辑 ID/版本 ID、目标池、底座 GameObject 的 local fileID。
- `Assets/CityBuilder/Buildings/Normalized/`：项目自有嵌套包装，源 Prefab 保持引用，不写回源文件。3 米地块统一缩放 1/3；旧平地模块测量后等比适配，当前缩放 1/2。根节点单位缩放、底部中心归零、统一逻辑单格碰撞体，显式记录底座渲染器。
- Unity 菜单 `Tools > City Builder > Buildings > Regenerate Normalized Catalog (Preserve Art)` 重建包装与目录。源不存在、超出声明尺寸、底座 fileID 不匹配都会报错，不默默扭曲模型。更新源 GUID 后复用原 BuildingId/VariantId，可保持存档身份；删除已发放的稳定 ID 前需要另写迁移规则。
- `Assets/IndependentFeatures/Resources/CityBuilderRecognition/companion72.json`：精确 72 类标签顺序、启用状态、池和阈值。
- `Assets/StreamingAssets/Classifier/Profiles/companion72-v1/`：新模型和标签，使用新 GUID，保留旧十类文件支持旧验收场景。
- 模型保留真实高度与比例，逻辑建造仍按原框架的单位立方格吸附；低矮模型叠层时可能有视觉间距。这次未为填满格子拉伸美术模型。

原始 MonumentRender 下 442 个受保护文件逐一 SHA256 核对，均未变化；见 `ProtectedArt.json`。材质、模型、shader、Importer 与原有 meta 均未被规范化过程改写。

## ARCore 与冲突处理

相机采样改用 EasyAR 共享帧；`XRCpuImage`/`ARCameraManager` 不进入新流程。地面查询使用现有 `MotionTrackerFrameSource`；没有第二个 AR Session、XR Origin 或相机。TFLite 保留项目已有 2.16.1 CPU 插件，使用 UnityWebRequest 加载 StreamingAssets，支持 Android APK 内资源，不导入缺失的 tflite.common/FileUtil。

主场景仅使用 EasyAR 内建 `MotionTrackerCameraDevice`。现有 EasyAR Settings 的 `ARCoreSDK = External (3)`、`AREngineSDK = Disabled (2)` 保持有效；结合未安装 ARCore loader，EasyAR 的 BuildProcessor 会排除其自带 Google ARCore AAR。SDK 发行包本身仍包含可选 ARCore 绑定/库文件，但本场景不实例化它们，也没有把新功能建立在它们之上。

没有执行整个 unitypackage 导入，因此避免了同路径模型/GUID 覆盖、重复脚本类、AR Foundation 包冲突和全局 Gradle lint 设置变化。没有采用 unitypackage 内较旧的脚本。

存档升到 v2，记录稳定建筑 ID，目录最前面保留三个历史整数槽位，兼容 v1。未收集建筑及其正在拖动的来源不写入存档；旧存档里的残留周边建筑加载时被清除。已建城市、背包、FIFO、居民与教程继续走原保存机制。

## 验证范围

隔离项目中的 Unity 2022.3.53f1c1 编辑器编译、Android 条件脚本编译通过。检查包括 96 项新集成断言、181 项核心断言、123 项识别断言、207 项教程断言和 33 项缩放检查；另在 PlayMode 验证了真实九宫格协程、借用图像复制、取消与恢复、快速 UI 进出、共用背包提交。25 个包装使用原材质渲染并核对。

Windows Editor 九宫格实际 CPU 耗时见 `CompanionCpuInference.txt`，约 0.10 秒总计；这不是 Android 帧率保证。没有执行完整 APK/IL2CPP/Gradle 构建，也没有 Android 真机相机、地面稳定性和真实捏取验收。下一步真机重点检查：首次启动采样预热、连续快速刷新、两个地面点、追踪丢失/恢复、背包满五格进入 FIFO、收集后退出重启、左滑返回后手势展开、再次展开不保留旧批次。

最终验证日志：`Logs/RecognitionIntegration-FinalValidation.log`。修改前备份：`Backups/RecognitionIntegration-20261109/`。当前打开的 Unity 编辑器没有被关闭或代替用户保存未保存的场景。
'''
Path('Docs/RecognitionIntegration-Handoff.zh-CN.md').write_text(text,encoding='utf-8')
print('Wrote complete handoff: 72 label coverage, 13 pools, rules, maintenance, validation and limits.')
