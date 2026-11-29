# Monument Render — 基础版使用说明

## v1.2：整套半透明（暂时停用）

当前工作台已隐藏开关并统一输出不透明建筑材质。下方为原功能说明。

透明度滑条与开关仅同步透明相关属性，不重新写入五类材质的主色、分面色或渐变参数。需要覆盖材质配色时请使用「同步调色」。旧版滑条曾调用完整配色同步，可能覆盖直接在材质 Inspector 中修改的颜色，现已分离。注意最终画面仍会随透明度与背景混合而改变观感：显示颜色 = 材质颜色 × 不透明度 + 背景颜色 × (1 − 不透明度)。

选择当前 Palette 后，勾选工作台中的 **整套半透明**，五类建筑材质会立即统一切换并保存。用 **整套不透明度** 调整：0 完全透明，1 完全不透明，默认 0.5。取消勾选会恢复不透明混合、深度写入和 Geometry 队列。开关保存到 Palette，主色系列生成和预设切换会保留该设置；新建包默认不透明。

旧包首次勾选时会自动生成并切换到新版 Shader 副本，保留旧文件。自定义过旧 Shader 的用户应先手工合并代码；自动升级不会合并自定义代码。也可使用窗口中的新版 Shader 升级按钮。只作用于当前 Palette 管理的五个材质，以及所有共享这些材质的场景对象；不修改史莱姆或其他 Palette。

半透明采用普通 Alpha 混合、Transparent 队列、关闭深度写入、背面剔除；不提供折射或玻璃效果。透明模型相互穿插或同一网格内部重叠时可能出现排序问题。不透明度为 1 但开关仍勾选时，仍使用透明排序；需要正常不透明渲染时请取消开关。基础贴图和主色的 Alpha 不参与透明度，统一使用整套不透明度。

半透明模式不投射实时阴影，也不输出烘焙 Meta 表面，避免出现实心黑影。已烘焙的阴影和 GI 不会自动清除，需要手动重新烘焙；作为动态切换对象时建议不要设置 Contribute GI。透明表面的实时阴影接收受 Built-in 限制。

本轮未运行 Unity 编译或视觉测试。请验证：五类材质同时切换、透明度 0/0.5/1、取消开关恢复、旧包升级、保存重开，以及多个透明建筑重叠时的排序表现。新生成的 Shader 资产不会随 Undo 删除。

为另一个 3D 项目建立可迁移的渲染测试环境。目标是复刻《纪念碑谷》的柔和建筑插画风格，而不是还原原作源码、关卡或玩法。

适用版本：当前工程 Unity **2022.3.55f1c1**，**Built-in / Forward**。不依赖第三方包、URP、HDRP、Post Processing Stack 或外部美术资源。

## v1.1 更新：主色系列与面内渐变

本轮新增功能同样尚未进行 Unity 编译和视觉测试。

### 主色色相条 → 系列配色

工作台顶部新增「主色 → 风格系列」：

1. 选择晨雾、落日或月夜作为系列的色彩关系模板。
2. 拖动彩虹色带下方的 **主色色相 H** 滑条，再调整饱和度 S、明度 V；也可以点击主色色块输入 HEX。色带为参照，实际拖动下面的滑条。
3. 下方五个色块即时预览建筑、强调、台基、水面、装饰色，悬停可查看角色名和 HEX。拖动时仅预览，不修改现有资产。
4. 对现有包点击 **生成系列并同步到当前 Palette**：主色成为建筑色，并更新其他材质、分面乘色、AO 颜色和相机叠色颜色。操作保存资产并支持整体 Undo。
5. 对新包勾选 **新建材质包使用此系列**，再点击新建按钮。未勾选时仍使用原来的固定预设。

「从当前建筑色取主色」可将已有建筑材质的 Palette 颜色载入滑条。滑条设置属于工作台窗口状态；生成结果以 Palette 中实际颜色为准，分享 Palette 无需依赖收件人的窗口状态。

生成算法基于已有预设的 HSV 色相关系，统一旋转色相、按主色缩放饱和度和明度；分面等乘色保持模板明度，以免主色亮度被重复衰减。高饱和度时部分颜色会触及上限，S=0 得到灰度系列，V=0 得到黑色主色系列。它是可重复的调色规则，不是感知均匀色彩空间优化，也不保证所有主色都有同样对比度。

**生成系列只修改颜色**，保留高度范围、渐变强度、曝光等数值，以及 AO 贴图、顶点 AO 开关、材质和 Shader 引用。之前的「套用所选配色」仍会重置预设的视觉参数。背景色变更仍需再次点击目标相机配置按钮。

### 轻微面内渐变

Palette 新增三个参数，编辑后点击「同步调色」：

| 参数 | 用途 |
| --- | --- |
| Face Gradient Tint | 渐变着色端的乘色；白色没有变化。 |
| Face Gradient Strength | 0 关闭。新建包和套用预设默认 0.08，可先在 0.05–0.2 之间观察。旧 Palette 默认 0，升级后需要手动调高。 |
| Face Gradient Angle | UV 空间方向；0° 沿 U 从着色端过渡到原色，90° 沿 V，180° / 270° 反转。 |

渐变使用**模型原始 UV0**，不受 Base Texture 的 Tiling/Offset 影响；经过平滑插值后叠加在分面配色上，不依赖灯光，也不需要新贴图或顶点细分。它与世界高度渐变独立，因此水平顶面也能出现轻微变化。

每个面都需要合理的 UV 展开。Unity Cube 各面有可用的 UV；如果自定义模型使用图集，每个 UV 岛只会采样到全局 0–1 渐变的一部分，不会自动按面归一化。镜像或旋转 UV 会改变渐变方向；UV 接缝可能造成颜色不连续，缺少 UV 的网格会得到近似常量颜色。这是 UV 渐变，不是自动检测多边形边界的效果。

### 已有材质包升级

以前生成的 Shader 是独立副本，不会随模板更新。工作台检测到旧副本后，会显示 **为当前五类材质生成并切换到新版 Shader**：

- 在 Palette 所在目录生成唯一的新 Shader 文件，并切换当前五个材质的引用；原 Shader 文件保留。
- 保留同名材质属性，例如纹理、AO、UV 通道和 Lightmap Strength；随后同步当前 Palette 参数。
- 原有材质资产不更换，因此场景中的材质引用继续有效。切换支持 Undo，新生成的 Shader 文件不随 Undo 删除。
- 如果你手工修改过旧 Shader，新副本来自工具模板，**不会合并你的自定义代码**。需要自定义实现时，请自行将新增渐变代码合并到原副本。
- 只升级当前 Palette 管理的五个材质，额外复制的材质不会自动处理。

只使用主色系列无需升级旧 Shader；只有面内渐变需要新版。

人工验收补充（尚未执行）：拖动 H/S/V 查看五色预览；生成后检查建筑色等于主色；Undo 恢复配色；新包勾选开关生效；旧包升级后 AO 贴图保留；渐变强度 0 与旧效果一致；Cube 顶面/侧面在 0°、90° 下可见渐变；自定义 UV 接缝符合预期。

**交付状态：源码实现完成，尚未经过 Unity 编译、运行、烘焙、构建或视觉验证。所有测试由使用者执行。** 没有打开编辑器、运行自动化测试或使用 ComputerUse。首次导入的编译结果以你的 Console 为准。

## 1. 资料与复刻边界

检索日期：2026-10-25。

| 来源 | 能确认的内容 / 阅读状态 | 对本项目的用途 |
| --- | --- | --- |
| [ustwo 官方：8 videos about the making of Monument Valley](https://monumentvalleygame.squarespace.com/blog/2014/12/3/eight-videos-about-the-making-of-monument-valley) | 已阅读官方汇总页；列出技术总监 Peter Pashley 的 Nordic Game 演讲 *Building the Impossible*，以及 Unity 开发者访谈。未观看嵌入视频全文。 | 原作技术资料的一手入口；页面本身不是完整 Shader 说明。 |
| [GDC：The Art of Monument Valley — Ken Wong, 2015](https://www.gdcvault.com/play/1022476/The-Art-of-Monument) | 搜索摘要可读，打开时跳转维护页。摘要提到低多边形艺术、建筑与视觉错觉的结合。 | 确立几何和构图优先的方向，不将摘要当作渲染实现证据。 |
| [Unity 2022.3：Baked ambient occlusion](https://docs.unity3d.com/2022.3/Documentation/Manual/LightingBakedAmbientOcclusion.html) | Unity 的烘焙 AO 功能说明。 | 本项目可选 lightmap 路径的技术依据。 |
| [Unity 2022.3：OnRenderImage](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/MonoBehaviour.OnRenderImage.html) | Built-in 相机图像效果入口；不适用于 SRP。 | 渐变叠色、饱和度、曝光与暗角的实现入口。 |

另找到 [Game Developer 对原作技术演讲的报道](https://www.gamedeveloper.com/design/making-the-impossible-possible-in-i-monument-valley-i-) 可作为后续查证线索；它是二手报道，不代表我们已经取得或验证原作完整管线。

**本项目的实现选择**：使用正交相机、受控色板、按世界法线分面着色、柔和有色遮挡、高度渐变及全屏渐变/暗角近似这种视觉风格。这是工程上的风格复刻方案，不能宣称是原作精确公式或完整渲染顺序。示例建筑为原创方块构图，不使用原作模型和贴图。

## 2. 五分钟开始

1. 用当前 Unity 版本打开项目，等待脚本和 Shader 导入。若出现编译错误，先记录 Console 的第一条错误。
2. 菜单打开 **Tools → Monument Render → 工作台**。
3. 选择「晨雾 / 落日 / 月夜」，保留默认输出目录 `Assets/MonumentRender/Generated`。
4. 点击 **1. 新建 Palette + Shader 副本 + 五类材质**。工具创建独立 `MonumentKit` 文件夹；重复生成会使用新路径，不覆盖已有包。
5. 点击 **4. 生成并保存独立示例场景**。示例以 Additive 打开并保存为 `MonumentDemo.unity`，重复生成也不会覆盖旧场景。
6. 在 Project 中找到新生成的场景，保存你自己的未保存工作后，**单独打开该场景**。Additive 状态下原场景的相机、灯光、物体仍可能参与渲染，不适合直接判断效果。
7. 切到 Game 视图查看。示例不需要进入 Play Mode 即可看到相机效果。建议先用横屏或正方形比例；竖屏可能需要增大相机 Orthographic Size。
8. 在工作台修改 Palette，然后点击 **2. 同步调色到当前 Palette 的五类材质并保存**。相机叠色参数直接读取 Palette，物体材质需要同步按钮。

示例包含悬浮台基、不透明水面色块、塔楼、台阶、桥、亭柱与装饰。相机采用 `(35.264°, 45°, 0°)` 正交视角。默认并未烘焙 AO，初始效果主要用于验证分面、颜色、相机叠色与可选实时阴影。

## 3. 工具操作

### 新建与保存

- **输出目录**：只接受 Assets 下的路径，自动建立缺失目录，拒绝 `..` 等路径跳转。
- **当前 Palette**：可切换已有 `.asset`，支持关闭窗口后继续使用。
- **套用所选配色**：重设视觉参数并同步五类材质，不改现有 AO / 基础贴图、UV 选择和顶点 AO 开关。需要保存时点击同步按钮。
- **补建缺失材质**：仅补齐当前 Palette 缺失的材质槽；不会恢复你删除的自定义 Shader 改动。若 Shader 引用丢失，改用工具原始 Surface Shader。
- 生成资产直接保存到磁盘，**资产创建不属于 Undo**。生成操作重复执行会增加资源，删除无用包请通过 Unity Project 面板操作。
- 调色和场景赋材质支持 Undo。Undo 后若需要把资产状态写回磁盘，请使用 Unity Save Project。

### 将材质用于另一个模型

1. 导入模型并拖入场景，选择模型根物体。
2. 选择配色色槽：Architecture / Accent / Foundation / Water / Ornament。
3. 设置「目标材质槽」，从 0 开始；勾选「包含子物体」可批量处理层级。
4. 点击 **3. 应用到选中 Renderer 的指定槽**。

只处理场景中的 MeshRenderer / SkinnedMeshRenderer，并只替换指定槽，其余槽保留。没有该槽的 Renderer 跳过；不会直接修改 Project 中的 Prefab 资源。Prefab 实例产生可撤销的覆盖。直接更换 Shader 材质不会自动迁移原材质的贴图或 PBR 参数。

共享同一生成材质的对象会一起变色。若想单独调色，复制材质或新建一套 Palette。不要把同一个材质手动填入多个 Palette 色槽，否则最后同步的色槽会覆盖其颜色。

### 相机效果

将场景相机拖入「目标相机」，点击「添加 / 更新叠色效果」。工具会添加 `MonumentComposite`、绑定 Palette 与 Shader、使用纯色背景并设为 Forward；保留相机位置和投影方式。

背景颜色在点击相机配置按钮时复制；之后更改 Palette 的 Background，需要再次点击该按钮。渐变、曝光、饱和度和暗角直接随 Palette 变化。若组件原本被禁用，需要自行勾选启用。

效果默认只作用于附加组件的相机，不处理 Scene 视图。Screen Space Overlay Canvas 通常在图像效果之后绘制，不会一起调色。示例没有 AudioListener；若用于正式运行请按目标项目需要自行配置。

## 4. 渲染流程与参数

物体路径：基础贴图 × 主色 → 法线分面色 → 世界高度渐变 → 有色 AO → 可选主灯实时阴影 → 可选烘焙光照 → Unity fog。

相机路径：曝光 → 饱和度 → 垂直渐变混色 → 椭圆暗角。使用一个全屏 Blit，不需要深度纹理。

| 参数 | 含义 / 建议 |
| --- | --- |
| 五个主色 | 建筑、强调、台基、水面、装饰；水面只是普通不透明材质，不含波纹或折射。 |
| Top / Side X / Side Z / Bottom Tint | 按世界法线绝对分量混合；硬边模型得到明确分面，圆滑法线会连续过渡。X 和 -X、Z 和 -Z 共用侧色。 |
| Face Strength | 0 无分面叠色，1 完整使用分面色；默认 0.8。 |
| Height Bottom / Top | 世界 Y 渐变范围；Top 小于等于 Bottom 时同步会保护为最小正范围。跨项目时按模型尺寸调整。 |
| Height Tint / Strength | 靠近底部的乘色和强度；不是几何遮挡，不可代替 AO。 |
| Occlusion Tint / Strength | 遮挡处颜色及强度；优先用偏冷有色阴影而非纯黑。 |
| Realtime Shadow Strength | 主方向灯投影的可选强度；默认 0.15，设为 0 可获得更平面的画面。 |
| Overlay Bottom / Top / Strength | 画面底部到顶部的混色，并非物理灯光；0 关闭。 |
| Saturation / Exposure | 饱和度，及以档位计算的曝光（`2^Exposure`）；不是 HDR 色调映射。 |
| Vignette Color / Strength / Softness | 椭圆暗角颜色、强度及过渡宽度；Strength=0 关闭。 |

Shader 主体不使用 PBR、高光或灯光颜色来控制分面配色。因此旋转灯光主要改变投影，旋转模型会改变面色。实时阴影依赖场景 Directional Light、Quality 阴影开关/距离及平台支持；**工具不会自动修改全局 Quality 设置**。当前实现不包含多灯 ForwardAdd、实时 GI、Shadowmask 混合语义或光照探针着色。

### 每个材质独立的高级参数

下面参数在材质 Inspector 中设置，Palette 同步时保留：

- `Base Texture`：可选基础贴图；默认白色。
- `AO (R, white = open)`：AO 贴图红通道，白色无遮挡、黑色全遮挡；作为数据贴图应关闭 sRGB。默认白色相当于无 AO。
- `AO UV Channel`：UV0 或 UV1（Unity 的 `mesh.uv2`）。独立 AO 贴图使用网格原始 UV，不自动套 lightmap atlas 的缩放偏移。
- `Use Vertex Color Alpha AO`：开启后读取顶点色 Alpha；默认关闭，避免误读资产原本的 Alpha 数据。
- `Baked Lightmap Strength`：默认 0；设为 1 才完整乘入 Unity 解码后的烘焙光照。**它是完整 lightmap，并非单独 AO**，包含光照强度和颜色，可能导致重复变暗或偏色。

## 5. AO 使用流程

### 方案 A：工具内顶点 AO，适合快速验证

1. 选中需要共同参与遮挡的建筑根物体，开启「包含子物体」。只有选中范围内的启用 MeshRenderer 会成为遮挡物；未选地面不会参与。
2. 确保模型导入开启 Read/Write、具有法线和足够顶点密度。只含 8 个位置的立方体无法表达面中部的接触阴影；增加面内细分而不仅是硬边拆点。
3. 调整半径（默认 1.5 世界单位）和射线数（默认 32，范围 8–128）。半径应和模型尺寸相匹配。
4. 点击「烘焙选中静态网格的顶点 AO」。进度框可取消，取消时保持原始场景 Mesh。
5. 工具生成新的 `AO_Mesh_*.asset` 并赋给 MeshFilter；**原 Mesh 不修改**。顶点色 RGB 保留，Alpha 被 AO 替换；再次烘焙会重新计算，不会在旧 AO 上相乘。
6. 在使用的材质上启用 `Use Vertex Color Alpha AO`，调整 Occlusion Tint 和 Strength。共享材质上的开关也会影响其他对象，请确认其 Alpha 数据用途。
7. 保存场景。Undo 可恢复 MeshFilter 引用；新生成的 Mesh 资产保留，以免破坏其他引用。

算法为确定性的余弦半球采样，按射线命中距离做衰减，在临时独立 Physics Scene 中计算；不向用户物体添加 Collider，不改变全局 Physics 参数。计算量约为顶点数 × 样本数，高密度模型可能耗时。它是近似顶点 AO，不是纹理 AO / SSAO / 光照烘焙，也不支持蒙皮网格、透明遮挡、双面薄片的精确处理。移动物体或改变遮挡布局后需重烘焙。

示例使用 Unity 基础 Cube，顶点较稀，AO 只适合检查接线是否正常；正式观察接触渐变请使用细分模型或方案 B / C。

### 方案 B：外部 AO 贴图

在 DCC 中烘焙 AO，导入 Unity 后关闭 sRGB，赋给 `_AOMap`，选择匹配的 UV 通道。纹理 AO 与顶点 AO 会相乘；先单独启用一种，避免遮挡过重。

### 方案 C：Unity 自带烘焙 AO / Lightmap

1. 模型准备不重叠的 lightmap UV，按需在导入设置生成 Lightmap UVs。
2. 设置参与烘焙的 Renderer 为 Contribute GI，Receive GI 使用 Lightmaps。
3. 在 Lighting Settings 启用 Baked Global Illumination 和 Ambient Occlusion，配置灯光与环境后手动 Generate Lighting。
4. 在材质上把 `Baked Lightmap Strength` 从 0 调高，观察完整光照乘色。

Shader 提供 Meta pass 输出基础 albedo，并读取 `LIGHTMAP_ON` 的静态 lightmap。基础版不实现方向性 lightmap 的方向重建，建议首次验证使用 **Non-Directional** lightmaps。不自动创建 Lighting Settings、不自动烘焙、不把 Unity lightmap 冒充为独立 AO。初次使用请关闭额外顶点/贴图 AO，降低实时阴影，避免叠加变黑。

## 6. 资源结构与迁移

```text
MonumentRender/
  Runtime/MonumentPalette.cs          配色与生成资源引用
  Runtime/MonumentComposite.cs        Built-in 相机图像效果
  Shaders/MonumentSurface.shader      物体 Shader 模板
  Shaders/MonumentComposite.shader    隐藏的全屏 Shader
  Editor/MonumentRenderWindow.cs      生成、调色与批量应用工具
  Editor/MonumentDemoBuilder.cs       独立示例场景生成器
  Editor/MonumentVertexAOBaker.cs      可选顶点 AO 生成器
  Generated/                         使用工具后才出现
  README.md
```

生成的 Shader 是模板的**独立源码副本**，使用唯一 ShaderLab 名称。后续修改模板不会自动覆盖已有包；想使用更新后的模板请新建包或手工同步副本内容。五个 `.mat` 引用该副本；Palette 同时保存材质及全屏 Shader 的显式引用，避免只依赖运行时 Shader.Find。

迁移到另一个 Built-in 项目时，推荐选中完整 `Assets/MonumentRender` 目录使用 Export Package，并包含依赖项；或连同 `.meta` 复制目录。如果把生成目录设置在别处，也要一起带走。相机组件、Palette、材质、Shader 和 AO Mesh 都必须保留引用。Editor 目录仅在编辑器使用，不进入 Player。

为了让 Player 包含这些资源，确保使用它们的场景被加入 Build Settings，或由目标项目的资源加载方式显式收集。导出工具不会自动替你配置 Build Settings，也不会配置 Addressables。

## 7. 交给使用者的验收清单

以下项目**尚未执行，不能视为通过**：

- [ ] 首次导入无 C# / Shader 编译错误；生成材质不是粉色。
- [ ] 三种预设均能生成五类材质，重复生成不会覆盖旧包。
- [ ] 同步材质可看到主色、分面与高度变化；Scene / Game 的差别符合相机效果的预期。
- [ ] 单独打开示例场景后，正交构图、阶梯、桥和亭柱可读；横竖屏构图按需调整。
- [ ] 多材质模型只替换指定槽；子层级开关、Prefab 覆盖与 Undo 符合预期。
- [ ] 关闭并重新打开窗口 / 项目后，Palette、材质与场景引用仍然正确。
- [ ] AO 烘焙完成、取消及 Undo 均正常；未选模型不参与；原 Mesh 资源不变。
- [ ] 在细分测试模型上对比无 AO / 顶点 AO / 贴图 AO，检查接触处、硬边和接缝。
- [ ] 关闭与开启主灯阴影时，只有所需投影变化；Quality 阴影距离足够覆盖模型。
- [ ] 禁用 MonumentComposite 可回到原画面；曝光、渐变、暗角分别可关闭。
- [ ] 如使用 lightmap，完成一次 Non-Directional 烘焙并验证结果与资源保存。
- [ ] 目标平台 Development Build 中 Shader 没有丢失；记录 GPU 帧耗、分辨率与设备。
- [ ] 按目标项目的色彩空间分别确认调色；Gamma 与 Linear 下不能保证相同观感。

基础版本没有覆盖：视错觉路径玩法、原版关卡建模、水面动画、SSAO、色彩 LUT、HDR tone mapping、SRP、XR / 单通道立体渲染、GPU Instancing、透明材质和自动性能基准。

若遇到问题，记录 Unity 完整版本、Console 首条错误、使用预设、目标平台、色彩空间和复现操作，便于下一轮定位。

## 小型史莱姆

菜单 **Tools → Monument Render → 创建小型史莱姆** 生成一个球体和独立材质。先在 Project 选中 Palette 资源，再执行菜单，可取其强调色和遮挡色作为初始配色；这是一次性复制，后续修改 Palette 不会自动同步史莱姆材质。生成球体位于世界原点附近，请按场景移动。

Shader 为 `MonumentRender/Slime`，采用柔和不透明配色、轻微高度渐变和动态顶点变形。进入 Play Mode 观察蠕动；编辑状态可能需要开启 Scene 视图动画刷新。

材质参数：Body Color 主色、Shadow Tint 阴影色、Wriggle Amount 蠕动幅度（建议 0.02–0.06，0 关闭）、Wriggle Speed 速度、Wriggle Frequency 空间频率、Animation Phase 动画相位、Soft Gradient 底部渐变强度。高频变形需要更细分的球体；默认球体用于基础预览。顶点法线按变形近似重算，投影使用同样的变形。

碰撞体不跟随顶点形变；当前为悬浮式柔软球体，没有地面接触约束、透明折射、眼睛或移动逻辑。大幅变形可能超出原网格包围盒，需要为自定义网格扩大 bounds。分享时包含新增 Shader、Editor 脚本及需要的 SlimeMaterials 材质。

本功能未执行 Unity 编译、运行或视觉测试。请检查默认球体动画、幅度为 0、阴影随动、相机叠色，以及目标平台构建。

## 建筑地块与动态角色

工作台现有 75 个关键词地块（原九个加新增 66 个）。在「筛选地块关键词」输入部分标题可缩小按钮列表，例如输入「树底」会显示四个独立版本。新增地块按 [剩余标题建筑提示词](../modeler-brief/剩余标题_建筑提示词.md) 实现为低细节组合；室内标题转为建筑造型，水类使用不透明色块。地块在点击对应按钮后才生成 Prefab。下面的表格列出首批九个地块。

打开 **Tools → Monument Render → 工作台 → 模型与角色**。每个关键词有独立按钮，每次只生成该地块的 Prefab、独立材质和一个场景实例。默认每次换种子；关闭随机后可输入固定种子复现造型。输出使用新目录，不覆盖旧资源。

| 关键词 | 地块设计 |
| --- | --- |
| 砖墙 | 保留砖砌门厅、错缝砖面与侧亭 |
| 井盖 | 保留圆台、六柱、刻纹圆亭与路桩 |
| 书架 | 两座高度和轮廓不同的书架屋，正面陈列书本，地面摆放书堆 |
| 垃圾桶 | 带盖、把手和供奉凹槽的祭坛，两侧配小台 |
| 石子路 | 卵石错叠的房屋立面和通往入口的石子小路 |
| 黑猫 | 带猫耳和眼睛的深色建筑，旁边是弯尾形柱 |
| 小红花 | 曲折石径、红花灌木、花床和长椅 |
| 树 | 曲折石径、四棵树、花床和长椅 |
| 消防栓 | 圆筒主体、圆盖、侧喷口和门前台阶 |

地块采用 3 × 3 × 3 Unity 单位格，枢轴为底面中心。模型不必占满，屋顶不限制为平顶。「石头横阶」「红色跑道」「绿植块」按新提示词重新设计后回到生成列表，旧 Prefab 不覆盖。

每种地块有单独的固有色相。生成时按色环最短方向，从固有色相向滑条色相移动 40%（固有色占 60%），主色仍固定 S=0.25、V=0.96。根据混合后的色相自动使用 Mist（0–120°）、Moon（大于 120° 至 240°）、Sunset（大于 240° 至 360°）；360° 与 0° 是同一色相。此规则只用于地块生成，普通 Palette 继续使用手选预设。黑猫保留同色相的近黑主体，小红花以红色偏移维持辨识度。

新地块增加了台基砌块、柱脚柱头、门框、塔身腰线等细节。生成时会检查轴对齐的盒体，对有交叠且间距不足的同向平面留出约 0.012 单位间距，减少远距离闪烁。这不是通用网格修复，曲面和旋转件不做自动处理。需要重新生成地块才能获得新版几何和颜色，已有 Prefab 不会被修改。

同一区域可点击「生成动态史莱姆材质与球体」，它读取当前 Palette 的初始色。进入 Play Mode 观察蠕动。新增地块未运行 Unity 编译或视觉测试。
