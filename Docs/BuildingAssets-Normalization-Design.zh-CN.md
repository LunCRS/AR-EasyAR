> 当前设计与实现记录：已接入 72 类 / 13 池识别、规范化建筑、建筑池抽取及快速收集。最新运行规则与验证结果见 [本次接入报告](RecognitionIntegration-Handoff.zh-CN.md)。

# 建筑资源规范化、目录与配置设计

设计日期：2026-11-09。状态：规范化输出、目录资源和运行时抽取已接入。配套 [ConfigurationDraft.json](Design/Buildings/ConfigurationDraft.json) 仍是放在 Docs 下的审阅草案，不会被 Unity 当成玩法配置加载。

识别包检查见 [RecognitionPackage-Audit.zh-CN.md](RecognitionPackage-Audit.zh-CN.md)。当前源模型逐项清单见 [SourceModelInventory.json](Design/Buildings/SourceModelInventory.json)。

## 1. 目标与明确约束

建立一条可以重复执行的导入流水线：美术继续按类似方式交付模型；游戏侧生成尺寸、碰撞、地基和配色契约一致的派生资源，然后加入建筑目录。

- 原始 Prefab、Mesh、Material、Shader、贴图、Importer 设置和 `.meta` 均不写入，不通过 Prefab Apply 将覆盖推回源资源。
- 改动只发生在 `CityBuilder/Buildings` 下的派生资源或游戏自有的适配代码中。
- 对源目录的“扫描”只产出待审核清单。没有自动导入回调去悄悄改写模型、重排目录或改变玩法。
- 建筑身份、外观变体、源资源 GUID、识别细类和建筑池是五个不同概念，分别配置。
- 本轮已创建规范化派生 Prefab、目录资源并接入抽取；原始 Prefab、Mesh、Material、Shader 和导入设置保持不变。

## 2. 当前资源与池覆盖

当前有 25 个源 Prefab，按模型名称和用途整理为 18 种建筑候选。砖墙、井盖等存在不同批次外观，先作为同一建筑的变体候选；是否合并仍可在视觉评审时调整。不能凭同名自动覆盖资源。

| 稳定池 ID | 显示名 | 当前建议建筑 | 现状 |
|---|---|---|---|
| `plants` | 绿植池 | 叶子、绿植块（两种批次） | 有候选 |
| `chairs` | 椅子池 | 树公园、黑猫、塑料半透明墙 | 用户指定，三种逻辑建筑 |
| `wood` | 木纹池 | 树公园、黑猫、塑料半透明墙 | 用户指定，三种逻辑建筑 |
| `trees` | 树木池 | 树公园、黑猫、塑料半透明墙 | 用户指定，三种逻辑建筑 |
| `track` | 跑道池 | 红色跑道（两种批次）、垃圾桶祭坛 | 两种逻辑建筑 |
| `flowers` | 花池 | 小红花公园 | 有候选 |
| `gray-floor` | 灰地地毯池 | 跑道 | 当前为临时占位映射，后续可替换为专用模型 |
| `utility` | 栏杆管道消防池 | 消防栓、井盖、栏杆4、树底白栅栏 | 有候选 |
| `stone` | 石头池 | 石阶（两种批次）、垃圾桶祭坛 | 两种逻辑建筑 |
| `stone-path` | 石头路池 | 石子屋 | 有候选 |
| `water` | 水池 | 绿植块 | 当前为临时占位映射，后续可替换为专用模型 |
| `indoor-props` | 室内道具池 | 书架、台灯 | 有候选 |
| `brick` | 砖池 | 砖墙（三种变体）、地砖 | 有候选 |

13 池当前均有可抽候选，共 18 种逻辑建筑、25 个变体。黑猫与塑料半透明墙加入 chairs/wood/trees，垃圾桶祭坛加入 track/stone。目录和 BuildingNormalizationSeed.json 同步维护这些映射。模型加入建筑池与它自身的识别标签是否启用是两回事；识别 profile 保留原规则。

“地砖（尚科二楼）”标签与 Prefab 中“地砖（尚科2楼）”不同，台灯名称也有标点差异。配置用显式别名，不能靠文件名完全相等来接入。

## 3. 三层资源布局

```text
Assets/MonumentRender/Generated/             美术原始层：保持原样

Assets/CityBuilder/Buildings/
  Configuration/
    Profiles/                               规范化规格 .asset
    Imports/                                每个源模型的导入配方 .asset
    Definitions/                            建筑定义 .asset
    Pools/                                  池与候选权重 .asset
    RecognitionProfiles/                    标签顺序、映射、阈值配置 .asset
    CityBuildingCatalog.asset                稳定 ID 到建筑定义的目录
  Normalized/
    monument.brick-hall/
      plot-01.prefab                        派生玩法 Prefab
      batch-plot.prefab
      batch-flat.prefab
      Materials/                           需要时生成的独立材质副本
      Meshes/                              需要时生成的可读/合并网格副本
      Feedback/                            缓存的轮廓、预览数据
  Legacy/                                  仅在以后迁移时使用的旧版本兼容定义

Docs/Design/Buildings/                     本轮设计与清单，不参加运行
Library/CityBuildingNormalization/          以后生成工具的临时构建记录
```

源层路径可保持现状。未来美术提交新版时保留旧资源或保留 metadata；若新导入产生新 GUID，只更新导入配方中的 SourcePrefab 引用，不改建筑稳定 ID。不能按新的目录顺序重新编号。

## 4. 数据对象与职责

以下是未来 ScriptableObject 和组件的设计名称，本轮未创建这些类。

| 对象 | 主要字段 | 负责什么 |
|---|---|---|
| `BuildingNormalizationProfile` | ProfileId、版本、源尺寸/轴向/枢轴、目标单元、缩放策略、容差、碰撞策略、材质策略 | 可复用规范；不绑定某一建筑主题 |
| `BuildingImportRecipe` | RecipeId、SourcePrefab、SourceGuid、人工绑定的 BuildingId/VariantId、Profile、地基与材质槽显式选择、轴向修正、输出路径 | 记录怎样把某个源模型做成派生模型，更新时保留人工决策 |
| `BuildingDefinition` | BuildingId、DisplayName、变体列表、逻辑占格、支撑能力、配色策略、发布状态 | 游戏建筑本身，与识别标签解耦 |
| `BuildingVariantDefinition` | VariantId、Recipe、NormalizedPrefab、变体权重、资源依赖指纹、版本 | 同一种建筑的不同造型；存档精确保留外观 |
| `BuildingPresentationMetadata` | Renderer/材质槽引用、地基引用、语义配色角色、原始启用状态、规范化 bounds、碰撞盒 | 派生 Prefab 的表现契约；运行时不按源名称猜测 |
| `BuildingPoolDefinition` | PoolId、DisplayName、BuildingId/权重、空池行为、重复策略 | 定义可抽候选，不执行识别 |
| `CityBuildingCatalog` | CatalogVersion、唯一 BuildingId 列表、兼容别名 | 查找和验证；不依赖数组顺序 |
| `RecognitionProfile` | ProfileId、模型和标签路径/哈希、输入/输出规格、完整有序标签表、阈值、启用标记、PoolId | 识别模型与主题映射契约 |
| `GenerationPolicy` | 触发方式、时间窗、最低有效样本、池合并规则、生成数量、入库方式 | 未来连接识别与建筑发放的规则；本轮不启用 |

PoolId、BuildingId 和 VariantId 使用固定小写标识；中文名称仅作显示。源 GUID 用于定位，源路径用于报告，均不是存档身份。建筑定义换用新 SourcePrefab 时保持 BuildingId；如果需要让旧存档保留旧外观，另建 VariantId，而不是覆盖旧变体。

池成员只在 PoolDefinition 中维护，BuildingDefinition 的主题标签不再次充当权威池成员表。JSON 草案中 `poolId` 与池成员表用于审阅和一致性校验；实现时选池成员表为权威，避免双向配置漂移。

### 发布状态

定义至少区分 `Draft`、`Normalized`、`Reviewed`、`Published`、`Retired`。只有 Published、依赖未变化且有派生 Prefab 的候选才可发放。JSON 内所有条目仍是 `PendingNormalizationAndVisualReview`，`proposedPoolEligible` 只代表建议归类。

## 5. 规范化输出的层级

```text
BuildingRoot                       localPosition=0 / rotation=identity / scale=1
  BuildingPresentationMetadata      引用地基、材质槽和原始可见性
  InteractionBounds                1×1×1 逻辑单元碰撞盒，底面中心为原点
  GeometryNormalization            只在此层做源坐标转正、平移和统一缩放
    ImportedVisualSnapshot          源层级的派生副本，不把修改 Apply 回原 Prefab
```

现有 `BuildingView` 会持续把 BuildingRoot 缩放为 CellSize、库存比例和动画比例。因此 1/3 等归一化比例必须放在 GeometryNormalization 子层；把 1/3 写在 Prefab 根 scale 上会被现有玩法覆盖。

生成工具在临时 Preview Scene 中实例化源资源，读取并生成独立派生层级，保存到 CityBuilder 目录，然后销毁临时对象。推荐输出可控的视觉快照，而不是让未审核的原 Prefab 层级更新直接传播到已发布玩法资源。普通材质复制到派生目录；原 Mesh 可以只读引用，后续需要合并或可读反馈网格时创建派生 Mesh。所有依赖仍记录指纹，任一依赖变化均将输出标为待重建。

## 6. 尺寸与枢轴规范

### 6.1 第一类：现有 3×3×3 地块

源生成器明确约定 X/Z 为 -1.5～1.5，Y 为 0～3，底面中心为枢轴。使用 `monument-plot-3m-v1`：保留长宽高比例，子层统一缩放 1/3，映射为一个逻辑单元。

使用声明的地块规格，而非对每个模型的最大可见部件分别缩放，避免树、公园、低台阶被不一致地放大。读取所有有效 Renderer 的局部 bounds 验证是否超出规格；超出容差时停止发布，要求单独配方，不擅自挤压、裁掉或截断几何。

### 6.2 第二类：旧批次 `ModuleBatch_799016252`

该批次包含 `Base`、`Flat stack cap` 等不同几何，不能假定也是完整三单位地块。使用 `monument-flat-2x1x2-v1`：先按配方轴向转正，测量源局部有效几何 bounds，再以统一比例放入 1×1×1：

```text
size = rotated source-local renderer bounds.size
s = min(1 / size.x, 1 / size.y, 1 / size.z)
GeometryNormalization.scale = (s, s, s)
GeometryNormalization.translation = -s × (bounds.center.x, bounds.min.y, bounds.center.z)
```

忽略退化轴或直接拒绝零尺寸；宽深没有占满单元时保留余白，不做非等比拉伸。首批同名变体在目录中分开记录，保证选择哪种外观是明确的配置。

### 6.3 测量与碰撞

采用 Mesh 的局部 bounds 经层级变换后的八角点计算目标局部 bounds，不把世界 AABB 直接当作源局部尺寸。旋转、非单位根变换需在配方中显式处理，不能覆盖源设置。

逻辑占格首版统一 1×1×1，与当前 CityModel、放置提示和居民避障保持一致；InteractionBounds 用 center=(0,0.5,0)、size=(1,1,1) 的根碰撞盒，近似选择逻辑格。关闭派生副本中的源 Collider，确保唯一交互体；不要修改源资源，也不要在运行时让 BuildingView 把被禁用源 Collider 重新打开。

低矮地块和尖顶建筑可以在逻辑格内留白。目前叠放、侧面拼接使用逻辑单元，高度小于 1 的模型可能有视觉悬空间隙。首版先保持原有规则，逐款评审；若需要实体接触式叠放，后续通过 `CanSupportAbove`、`CanSupportSide` 和支撑面配置改规则，不能通过拉高原模型解决。

居民避障仍按逻辑占格计算，不在首版引入不同大小的物理 footprint。多格建筑作为后续独立需求，不把 3×3 源单位误解成游戏中的 3×3 格。

## 7. 地基、配色和预览

### 地基

导入时可建议精确名称 `Plot foundation`、`Paving`；旧批次可建议 `Base`。人工确认后记录源对象 local fileID，并在生成结果中解析为直接 Renderer 引用。对 `Paving piece` 不能仅凭前缀一律隐藏，它可能是地砖、道路主体；只有显式选择才纳入地基。

高层是否隐藏地基由表现元数据决定，普通建造时保留；轮廓和放置线框也读取同一列表。命名或 local fileID 更新导致选择失效时必须给出诊断，不能默默切换到另一个同名物体。

### 配色

规范化包装不写回源资源。运行时使用 `MaterialPropertyBlock` 接入 MonumentRender 五色联动：随机颜色和指定颜色只提供主色相，其余角色和 Shader Tint 按 `GenerateSeries` 的 HSV 规则自动派生。

主色基础 S=0.25、V=0.96，严格对应原版地块生成器；其余四色保留原 Palette 的相对 HSV 派生关系。主体通过项目自有 BuildingHueSurface 派生 Shader 在原版所有着色步骤后校正显示色相，保留原版渲染 S/V、纹理、明暗和透明度。侧面、渐变与阴影叠色可能使最终像素的饱和度高于基础值 0.25。派生材质只存在于运行时实例，导入 Shader 与源材质不改写；上一版纯 RGB Shader 已撤回。

未来允许三种策略：

| 策略 | 行为 |
|---|---|
| PreserveImported | 使用原有配色；没有显式用户/环境配色覆盖时不统一刷色 |
| TintAssignedRoles | 只修改配置指定的主体/强调槽，水、地基或标志性颜色可以保护 |
| ApplyEnvironmentPalette | 将环境面积色/对比色分配到角色槽，先按美术策略限制饱和度和亮度 |

绑定以 Renderer + 材质槽为粒度，不能只设置整个 Renderer：一个 Renderer 可能有多个材质。角色为 Body、Accent、Foundation、Water、Ornament、Protected。生成时可建议 `_Color0..4`、`_Body/_Trim/_Detail`，但名称只是建议；台灯等模型并不一定使用 Color0，黑猫的近黑主体、小红花颜色需保护。

`BuildingView.Sync` 对规范化包装交给 `NormalizedBuilding.Tint`，由五色适配器按材质角色写入每个 Renderer 槽的 MaterialPropertyBlock；旧临时模型保留原有 fallback。当前存档仍保存主色，后续若需要保留完整五色快照，可增加显式的颜色版本字段。

### 反馈网格

现有线框与轮廓通过运行时读取 Mesh 顶点生成。当前 25 个源 Prefab 全部引用 Unity 内置 Cube/Cylinder/Sphere 网格，共 429 个网格引用；初版可以支持。美术日后换成不可读 FBX 或 SkinnedMesh 时，工具必须提示支持边界，生成可读的派生反馈几何或明确采用简化格框；不能偷偷开启原 Mesh Importer 的 Read/Write。首版不承诺动画、粒子、LOD 或 SkinnedMesh 的通用自动规范化。

## 8. 可重复生成与美术更新流程

1. 美术将原始模型按原工作方式放入源目录。工具扫描新增/变化，输出提议和重复名称提示，不直接发到池里。
2. 在已有导入配方里更新 SourcePrefab；新增模型创建新的配方并选择或新建稳定 BuildingId/VariantId。
3. 预览尺寸、轴向、枢轴、地基列表、材质角色、碰撞盒和支撑行为。缺少字段或未识别资源类型时阻止发布。
4. 生成临时派生资源，验证通过后替换同一输出路径，保留输出 `.meta`/GUID；重跑不会不断新增带随机后缀的目录。
5. 记录 Recipe/Profile 版本、源 GUID 和依赖哈希，生成可复现报告。再次运行且输入相同时应跳过写入，避免无意义资源变化。
6. 更新目录中的派生引用，进行单栋、背包、叠放、线框和换色预览，再将状态设为 Published。
7. 源 Prefab 被删除、材质/网格变更或对象绑定失效时，标为 Stale/MissingSource，保留上一次输出用于诊断；不自动移除旧存档建筑。

增量更新保留人工配方、池成员、权重和稳定 ID，不能通过“重建目录”把它们重置。生成器必须验证输出路径处于 CityBuilder 派生根目录，拒绝写回 SourceRoot；不实现自动递归清理源资源。

## 9. 识别、池与抽取的配置契约

配置草案已经枚举全部 72 个标签，严格保留输出顺序，显式映射到 13 个稳定 PoolId。66 个类别启用，6 个禁用：蓝色垃圾桶、路面、宿舍门口路、宿舍走廊地、塑料半透明墙、邮箱。

不把外部脚本的 `Contains` 判断作为长期模型目录规则。标签文本、索引、启用标记、阈值和 PoolId 应由 RecognitionProfile 校验。别名仅帮助模型资源对齐，不能改动模型标签文件的顺序。

未来一次生成请求的输入应为不可变快照：RequestId、ProfileId、帧代次、采样时间范围、有效样本数、全部原始分数、真实达标格数、类别/池结果和调色板。当前 `Classified` 无参事件及复用数组需要在适配层复制，避免后一次推理修改正在使用的结果。

池合并建议每个样本按“同池启用且过阈值的细类最大分”形成池分数，再跨有效样本聚合，以减少类别数量不等带来的池大小偏置；连续性、最少样本和胜出差值需要真机数据标定。原五池算法与新版算法分开保留为两个 Profile，不在此设计阶段改变当前行为。

池内抽取先选 BuildingId，再选 VariantId：同一个模型有三份变体不会因此得到三倍概率。第一版建议池内加权洗牌袋，避免连续重复；权重默认 1。空池返回 `NoAvailableModel`，保留原始识别结果供 UI 说明，不随意跨池补一栋，也不再使用临时立方体假装成功。

发放入口以后统一走 CityModel 的一次性建筑登记。RequestId 去重，配色、BuildingId 和 VariantId 在提交时固定；界面重绘、跟踪恢复、重新展开、读取存档都不能重新抽取。现有 `EnsureCollectionMinimum` 还会自动补收集物，届时应与显式召唤共用生成服务并明确计数，避免同一次操作同时获得两份建筑。

### 触发策略保持可选择

- `PlaneLockPreviousWindow`：沿用当前锁定前一秒结果，决定本轮采集主题。
- `ExplicitSummonForwardWindow`：未来新增明确召唤请求后向前采样；独立配置时限、最低样本和落点，不能复用包中无时间戳的演示计数。

本轮仅定义两种策略接口，不增加按钮、不决定实际发放数量。初始城市在识别前已经建立/读档，建议保留为初始配置；新环境结果用于之后生成的新建筑，不重抽已拥有的建筑。

## 10. 存档兼容设计

现有存档 v1 的 Definition 是三款临时模型数组下标。派生模型准备好后，也不能直接重排这个数组。

计划 v2 增加 BuildingId、VariantId、配色覆盖模式/颜色，原 Instance Id、Location、Grid、Slot、FIFO 顺序、PopulationAwarded 保持语义一致。第一次迁移使用固定表：

| v1 Definition | v2 BuildingId | 外观 |
|---:|---|---|
| 0 | `legacy.clock-house` | BuildingPrototype_House_A |
| 1 | `legacy.market-hall` | BuildingPrototype_House_B |
| 2 | `legacy.temple` | BuildingPrototype_House_C |

中心喷泉独立兼容。普通三款旧建筑只作存档兼容，不加入新池。迁移前保存原文件，完整校验后再写新版本；不会默默把玩家保存的旧建筑换成随机新模型。若之后决定默认城市也换新模型，只修改新游戏的初始布局配置，旧存档替换另立显式迁移策略。

未知或停用 BuildingId 保留原记录和位置，尽量加载兼容外观并报告缺失，不将整座城市判无效后重置。退役定义保留查找能力，只停止新增。新旧版本同时运行的兼容行为也需说明：当前旧代码会拒绝 Version>1，所以迁移后不能假定旧 APK 能读取新存档。

## 11. 后续实施顺序与验收

先实现规范化工具和配置对象，生成首批候选并评审，再升级表现适配和存档，之后才更新识别与抽取。

| 阶段 | 工作与完成条件 |
|---|---|
| A：规范化 | 原资产哈希不变；统一根节点、子层缩放、底中心、碰撞；25 变体可重复生成，ID/GUID不随重跑变化；失败不改旧输出 |
| B：表现和目录 | 配色不被刷平；地基、预览、轮廓一致；目录和池无重复 ID/无效引用；空池明确；新模型通过背包、叠放和居民避让检查 |
| C：兼容 | v1 迁移、旧建筑归属、颜色、FIFO 和居民计数保留；原数组顺序变化不影响新存档 |
| D：识别 | 72 类模型独立版本路径、EasyAR 单相机、方向与颜色预览正确、生命周期完整、低分不发放、CPU预算可接受 |
| E：抽取 | 一次请求一次发放、逻辑建筑与变体分层抽取、补充收集物规则统一、存档及跟踪恢复不重抽 |

需要验证的不是“生成文件存在”，而是实际 Unity 导入、引用、尺寸、交互和视觉效果。本轮没有进行这些运行验收，不把配置草案描述为已可直接投入游戏的 Unity 资产。
