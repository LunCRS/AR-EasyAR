# 第四阶段：公共地点建筑共建

## 第三阶段：玩家实际怎样使用

### 进入前

玩家正常登录、选择私人城市，进入游戏；完成已有的模式选择或引导后，点击 COMMUNITY，再点击 ENTER COMMUNITY PLACE。

App 暂时隐藏私人城市，暂停私人建造手势。该玩家的背包、NPC、城市缩放和私人存档仍属于自己的城市，没有被清空或上传成公共作品。

### 选地点

玩家有三种入口：点击 SCAN QR 扫打印纸、输入 DEMO-01 后 GO、直接点击 DEMO-01 地点按钮。三种入口选择同一个地点。二维码不测量空间位置，不会扫描成功后立即把建筑自动贴在纸上。

二维码包含固定地点 UUID 和坐标版本。扫描未知地点、外部链接或不匹配版本会报错，不会跳网页或任意切换服务器。

### 设置原点

将 A4 纸固定平放在桌面或地面，缓慢平移手机让 EasyAR 识别水平面。移动手机，让画面中央“+”指向纸上 ORIGIN 十字中心，点击 SET ORIGIN。

这里不是直接用手指点击屏幕上的纸张位置。用户移动的是手机，按钮负责确认中央准星所指的水平面命中位置。没有有效平面就提示继续扫描，不使用随意的相机距离作为原点。

### 设置前方

继续移动手机，让“+”对准同一张纸上 FORWARD 十字中心，点击 SET FORWARD。程序以已选原点所在的水平面为基准，通过相机射线求得第二个点，确定公共 +Z 方向。两点中心在纸上相距 20 cm。

画面显示网格与坐标轴。白色网格间距 10 cm、青色 +Z 为前方、红色 +X 为右方。上一阶段还显示一个固定的校准建筑供双机比较；第四阶段确认后将隐藏校准建筑，仅显示实际公共贡献，避免被误认为玩家作品。

### 微调与确认

玩家检查网格是否落在桌面上，必要时按 LEFT/RIGHT、FORWARD/BACK、UP/DOWN，每次 1 cm 调整整个坐标框；YAW 每次转 2°。公共坐标尺寸固定为米制，不提供整体缩放。

点击 CONFIRM ALIGNMENT 后才得到可用于公共放置的坐标。微调不会改变云端每栋建筑的公共坐标，只改变当前手机将这套坐标放在现实中的位置和朝向。

切后台、AR 会话换图、持续丢失跟踪约 0.5 秒后隐藏内容并要求重设原点/前方。重新打开地点也需要重新对齐。MY CITY 返回私人游戏。

## 本阶段完整设计与最终功能

### 目标与边界

完成“同一地点里 A 发布，B 独立对齐后看见，B 继续加入，A 刷新可见”的建筑接龙。包含新增、浏览、移动、改色、说明、删除、主人管理、权限和失败恢复。

本轮使用基础操作控件，不接附图的最终视觉稿。拍照帖子、点赞收藏关注、公共 NPC、实时玩家角色、多人实时手势、旋转和多层堆叠属于后续功能。

### 公共场地与私人城市

公共地点和私人城市是不同对象。一个地点有独立管理员，公共作品有独立作者；私人 `cities` 和 `city_saves` 继续处理个人进度。

新增 `community_places / community_buildings / community_operations`，不改同伴原有 `city_contributions`，避免旧接口对“城市”与“现实地点”的含义及权限混用。建筑贡献思想相同，但此实现固定绑定地点、坐标版本和网格。未来需要兼容旧网页共建页时，应由后端提供适配接口。

现阶段客户端仍从 CommunityPlaces.json 识别允许进入的地点，服务器保存相同地点的配置和公共作品。进入时校验两端坐标版本、网格和范围，配置不同就停止放置，不凭猜测加载。

### 地点管理员与开放状态

迁移预置 DEMO-01，最初没有管理员且不允许放置。第一位登录玩家点击 CLAIM DEMO PLACE MANAGEMENT，再确认，服务器原子认领。两人同时认领时只会有一位成功。

认领后默认关闭访客贡献。管理员点击 OPEN VISITOR CONTRIBUTIONS 后，其他登录玩家可以添加和编辑自己的作品；CLOSE VISITOR CONTRIBUTIONS 则关闭。

“关闭”表示禁止访客新增/编辑，仍允许已登录玩家浏览公共作品。作者仍可删除自己的作品，管理员可以删除任何作品。管理员不能改动别人的形状、颜色或位置，只能审核删除。

只有演示地点的 claimable 标志初始开启。正式地点可以由后端预设 owner_id，并保持 claimable=false，不需要开放“先到先得”。

### 浏览与刷新

确认对齐后自动读取公共建筑，放在 CommunityRoot 下显示。默认浏览页显示数量、开放状态和管理员标记，提供 REFRESH 和 BUILDING LIST。

停留在浏览页约每 10 秒刷新一次；操作提交后再刷新。不在列表、说明或编辑草稿时打断用户页面。没有变化时不会反复销毁并重建所有模型。贡献列表每页五条，有作者、模型名称和 MINE 标记。

不是实时多人网络。另一玩家可主动刷新，或返回浏览页等待下次刷新。网络失败显示错误；当前已显示的作品可能是旧快照，不能把本机画面当作服务器最新状态。

### 新增建筑的实际操作

1. 对齐后进入共建浏览页；地点已开放或自己是管理员时可点 + ADD MY BUILDING。
2. 列表提供玩家当前私人城市里已拥有的建筑，包括背包槽位、溢出队列和已放置建筑。固定基座及尚未拾取的临时采集预览不可选。
3. 选择一个建筑，保留稳定模型/变体 ID、最终颜色和种子，建立独立副本草稿。私人原件不扣除、不移走、不改色，不影响 NPC 或个人进度。
4. 移动手机让中央 + 指向希望放置的地面位置。预览按公共 10 cm 网格吸附；当前位置越界或有建筑占格时给出提示。
5. 点击 LOCK POSITION 固定草稿位置。移动手机继续观察，模型不会再跟随准星；MOVE AGAIN 可重新瞄准。
6. CHANGE COLOR 循环使用现有 12 色；说明可留空，最长 160 字符。
7. 点击 PUBLISH BUILDING；等待结果确认后才视为已发布。CANCEL 只丢弃当前未提交草稿。

公共建筑使用统一 0.07 m 的归一化模型缩放，位置为地面 y=0，范围为原点左右/前后各 0.5 m。每格只能有一栋。没有保存/编辑玩家旋转，模型保持其预制体默认朝向。

这是一份可复制的设计贡献，不是物品交易或消耗操作。服务器检查结构、权限、范围和占格；没有将私人背包作为服务器权威经济系统校验。

### 编辑、删除和内容管理

BUILDING LIST → 选择条目后显示作者、格子、版本和说明。

- 自己的作品且仍允许贡献：EDIT / MOVE / RECOLOR，进入草稿。原位置默认锁定；修改颜色/说明后 SAVE CHANGES，或 MOVE AGAIN → 瞄准 → LOCK POSITION → SAVE CHANGES。
- 自己的作品：DELETE... → CONFIRM DELETE，删除公共副本，不影响私人原件。
- 管理员看其他作者作品：有删除审核入口，没有编辑入口。
- 普通访客看他人作品：只有浏览和返回按钮。

删除和认领有二次确认。编辑期间其他设备删除或修改该条目时，服务器拒绝旧版本更新，用户刷新后重新操作。

### 并发、错误与退出

服务器以地点行锁串行处理写入，并通过唯一约束保护格子。A/B 同时瞄准一个空格时可以都看到有效预览，但实际只能先提交的一栋成功，另一方收到格子占用提示。

每个写操作先把请求和 operation_id 保存到本机 `CityBuilder/Community/<用户UUID>/<地点UUID>/pending_operation.json`。收到服务器确认才清理。网络断开或响应丢失时，显示 CHECK / RETRY PENDING CHANGE；用户不能另建一份重复请求绕过未确认状态。

CHECK / RETRY 先向服务器查询同一 operation_id。服务器已成功就恢复结果，没成功则使用同一请求重试。服务器保存回执，重复请求不会重复创建、重复删除或多次递增版本。

明确被权限/版本/占格规则拒绝的事务不会提交，清理该请求后可刷新重新操作；网络结果不确定时保留请求。退出重进后选择相同地点、用原账号继续 CHECK / RETRY；其他账号不会接管这份待确认操作。

未提交草稿在取消、返回或跟踪失效时丢弃；已经提交但未确认的操作不会被“取消草稿”撤销，它可能已经到达服务器，必须查结果。切后台后重新对齐再检查。

## 后端部署

负责人在已有项目的 SQL Editor 完整执行：

`supabase/migrations/202611290002_community_building.sql`

不要重新执行/替换原始 WILDO schema，也不要关闭 RLS。迁移可以重复执行；不会重置已经认领的管理员或删除已有贡献。

新增三张表均开启 RLS，客户端无直接表读写权限。只允许 authenticated 调用：

- `read_community_place(p_place_id)`：一次返回地点配置和当前坐标版本的公共建筑，以及作者昵称。
- `read_community_operation(p_operation_id)`：仅返回当前用户提交的操作回执。
- `mutate_community_building(...)`：claim / mode / create / update / delete，服务器决定 author_id、版本和时间。

PRIVATE 不公开个人城市快照；新表没有任何指向私人背包或 NPC 记录的公开接口。公共作者信息只包含玩家 ID 和昵称，不返回邮箱、密码或登录凭证。

迁移中 DEMO-01 与现有二维码 UUID 一致，无需重印二维码。正式分配管理员可由后端执行类似：

```sql
update public.community_places
set owner_id = '<已存在测试用户的 UUID>', claimable = false, revision = revision + 1
where code = 'DEMO-01';
```

这是后端管理员的设置操作，不应把管理员密钥放入 App。UI 认领足以完成首次演示，不要求运行上面这条可选语句。

## 本轮文件与实现汇报

新增：

| 文件 | 实现 |
| --- | --- |
| `Assets/CityBuilder/Runtime/Core/CommunityBuildingData.cs` | 公共地点、建筑、写请求、回执 DTO，以及权限、网格、边界和数据校验。 |
| `Assets/CityBuilder/Runtime/Onboarding/CityBackendCommunity.cs` | 复用现有认证及刷新机制调用三个 RPC；与私人云存档请求串行，避免共用响应互相覆盖。 |
| `Assets/CityBuilder/Runtime/CommunityBuildingService.cs` | 加载公共数据、保存待确认操作、查询回执、幂等重试、友好错误。 |
| `Assets/CityBuilder/Runtime/CommunityBuildingUI.cs` | 公共浏览、分页列表、建筑来源选择、准星预览、位置锁定、改色/说明、编辑/删除/认领确认及自动刷新。 |
| `Assets/CityBuilder/Editor/CommunityBuildingChecks.cs` | DTO、权限、公共坐标、私人副本、请求日志、RPC 序列化及实际 UI 生命周期检查。 |
| `supabase/migrations/202611290002_community_building.sql` | 三张表、RLS、原子占格/版本校验及持久化操作回执。 |
| `Tools/check_community_backend.mjs` | 本地 PGlite PostgreSQL 集成验证：虚构三账号、真实角色权限和事务，完全不访问线上。 |
| 本文档及 `Docs/Community-Mobile-Acceptance.zh-CN.md` | 详细设计、操作说明、后端部署、文件汇报及完整手机验收。 |

新增 Unity 脚本均包含 `.meta`。

修改：

- `CommunityPlaceController.cs`：拆为 partial 类，自动装配贡献服务；确认对齐后进入公共浏览，隐藏校准建筑，重对齐/关闭时清理公共草稿与视图。
- `CityBackendClient.cs`：拆为 partial 类，允许共建接口复用既有认证/请求层，无重复 SDK。

不改现有私人存档数据格式、不修改原模型或预制体、不改已有共建表。不新增 App 包依赖；本地 SQL 验证工具的 PGlite 安装在忽略的 Logs 目录，运行时 App 不使用它。

## 必要验证与限制

Unity 检查日志：`Logs/Community-Step4-Checks.log`。

Unity 编译及 21 项客户端检查通过，包含实际社区界面的进入、独立根节点、建筑列表、作者编辑/删除入口及退出恢复。

本地 PostgreSQL 31 项验证通过，覆盖迁移重复应用、未登录拦截、直接表权限、认领、开放状态、作者隔离、主人删除、占格、越界/离格/版本/颜色检查、重复操作与私有回执。

本地工具运行方法：

```powershell
npm.cmd install --prefix Logs/CommunityDbCheck --no-audit --no-fund --ignore-scripts @electric-sql/pglite@0.3.14
node Tools/check_community_backend.mjs
```

真实 Supabase 本轮迁移尚未由本任务部署，线上角色/策略差异、邮件与真实账号、Android IL2CPP 包、二维码现场读取和平面对齐误差需要按手机验收清单检查。本地 PostgreSQL 检查不等同于真实手机/线上端到端通过。
