# 社区第一步：账号、多城市与本地存档隔离

## 当前交付

已将现有 Unity 引导接入 Supabase REST API，无新增 SDK 或第三方包：

- 邮箱注册、密码登录；注册后提示浏览器确认邮件，再返回游戏登录。
- 启动欢迎页点击 Start，尝试恢复会话；也可以直接点击 SIGN IN / SWITCH ACCOUNT。
- 登录后查询 profile；缺昵称先命名玩家，无城市则创建城市，有城市则显示“我的城市”。
- 一个账号可创建多座城市，城市列表每页五项，可刷新、翻页和选择。
- 城市名支持 1–40 字符，玩家名支持 1–32 字符；城市 slug 自动提供随机默认值，也允许修改。
- 个人资料页 SAVE PROFILE 更新后端昵称与当前城市名；部分保存失败会说明哪一部分已成功。
- 个人资料页 MY CITIES / SWITCH CITY 返回城市选择；SIGN OUT 退出当前会话。
- 访问凭证临近过期时刷新；数据库请求遇到 401 时刷新后重试一次。
- 请求超时 20 秒；请求期间锁定当前页面的交互，避免重复提交。

本步骤只同步账号和城市基础资料。建筑、背包、居民及 NPC 日志继续保存在当前设备，尚不支持换设备恢复游戏进度。

## 配置与后端约定

配置文件：`Assets/CityBuilder/Resources/CityBackendConfig.json`。

- 已填入本次提供的 Project URL 与 publishable key，该 key 是客户端公开配置。
- `emailRedirectTo` 默认留空，使用后端设置的 Site URL。邮箱确认在浏览器完成后，回游戏输入密码登录；当前没有 App 深链接、网页 callback 或自动接收邮件链接的功能。
- 不要将 service_role、secret key、数据库密码填入配置文件。
- 未执行迁移 SQL，也未改变 Supabase 后台配置。
- 接口字段以 FRONTEND_HANDOFF.md 为准，后端负责迁移及 authenticated 角色的表权限和 RLS。
- 已只读确认 Auth 设置：允许注册，Email 开启，Phone 关闭，注册需邮件确认。
- 未登录访问城市表返回 401 / permission denied；这是匿名访问限制，不能据此判断已登录角色是否配置正确。
- SMTP 是否可对外发信仍需后端负责人确认；测试阶段可能只能使用组织成员邮箱。

## 实现与文件清单

新增四个 Unity 资源文件，各带 `.meta`：

| 文件 | 用途 |
| --- | --- |
| `Assets/CityBuilder/Runtime/Onboarding/CityBackendClient.cs` | 持久化运行的客户端服务、DTO、注册/登录/刷新/退出、读取与修改 profile、多城市查询/创建/改名/选择；UnityWebRequest + JsonUtility。 |
| `Assets/CityBuilder/Runtime/Onboarding/CitySessionStore.cs` | 只持久化 refresh token：Windows 使用 DPAPI，Android 使用 Keystore AES-GCM；不持久化密码或 access token。 |
| `Assets/CityBuilder/Resources/CityBackendConfig.json` | 后端客户端配置，通过 Resources 自动加载，无需手动挂组件。 |
| `Assets/CityBuilder/Editor/CityAccountChecks.cs` | 存档隔离、缓存、重置、旧存档保护、Unicode DTO 和 Windows 凭证加解密检查。 |

修改四个现有文件：

| 文件 | 修改 |
| --- | --- |
| `Assets/CityBuilder/Runtime/Onboarding/CityOnboarding.cs` | 本地手机号占位流程改为邮箱账号流程，加入恢复会话、补全昵称、创建/选择城市及翻页；选择成功后沿用原 AR 入场流程。 |
| `Assets/CityBuilder/Runtime/Core/CitySaveData.cs` | 增加用户/城市作用域，切换时清理内存缓存，使用 UUID 验证目录组成。 |
| `Assets/CityBuilder/Runtime/Gameplay/CityGameController.cs` | 初始化时记住当前存档路径；路径改变后旧控制器不再保存，防止场景退出时写入另一城市。 |
| `Assets/CityBuilder/Runtime/Gameplay/CityPagesUI.cs` | 个人资料改为后端保存，加入切换城市及退出登录入口，场景切换前保存当前游戏进度。 |

新增本文档。不修改场景、预制体、Packages 或后端数据库。

## 存档和会话

新的游戏存档路径：

```text
Application.persistentDataPath/CityBuilder/Accounts/<用户UUID无连字符>/<城市UUID无连字符>/city_save.json
```

旧的 `CityBuilder/city_save.json` 保留，不自动复制或绑定到任何账号。旧昵称/世界名 PlayerPrefs 只作为界面显示缓存，账号和城市信息以后端为准；云端账号登录不会据此跳过命名或选择流程。

会话文件位于 `CityBuilder/session.dat`，使用上述平台加密机制。Windows 加解密已自动检查；Android Keystore 的重启恢复需要真机验收。其他平台目前只保留本次运行的会话，退出 App 后需重新登录；安全存储失败也会回退到此行为并在城市列表提示。

退出登录会清除本地会话，并尝试撤销当前服务端会话。断网时仍可本地退出；此时服务端撤销无法保证成功。切换存档作用域放在旧游戏场景退出后，避免最终自动保存串档。

## 已完成检查

- Unity 2022.3.53f1c1 编辑器编译通过。
- Android Keystore 条件编译分支使用项目 Unity 引用单独编译通过；尚未在 Android 真机执行。
- `CityAccountChecks`：15 项检查通过，包括不同用户/城市独立读写、缓存切换、只重置当前城市、不覆盖旧存档、非法 ID 拦截和 Windows DPAPI 往返。
- Supabase Auth 设置只读连通检查通过。
- 没有使用真实账号完成注册/登录及数据库写入；没有自动发送注册邮件。

日志：`Logs/Community-Step1-Checks.log`；最终编译日志：`Logs/Community-Step1-FinalCompile.log`。

## 最短人工验收

1. 打开 `Assets/Scenes/City_Onboarding.unity` 并 Play，点击 Start。无已有会话时应显示邮箱和密码输入。
2. 用可收信的测试邮箱注册，在浏览器确认邮件，然后返回游戏登录。应进入玩家命名，再创建第一座城市。若收不到邮件，后端确认 SMTP、发送额度和测试邮箱资格。
3. 进入第一座城市 A，收集/放置一栋建筑；从右上角个人资料页点击 MY CITIES / SWITCH CITY，回欢迎页点击 Start，新建城市 B。B 应使用独立的初始存档；再切回 A，原建筑应保留。
4. 修改个人资料并 SAVE PROFILE，重新进入后昵称/城市名应保留；后端可查看对应 profiles/cities 记录确认。
5. 退出 Play 后再次从引导场景启动，点击 Start：Windows 应通过加密 refresh token 恢复会话，出现城市列表。Android 对应完全关闭 App 后重启验证。
6. 在个人资料页 SIGN OUT，用第二个测试账号登录：应只显示第二个账号的城市、昵称和游戏进度；切回第一个账号，其 A/B 进度应保留。
7. 输错密码、断网登录或重复使用已占用的 slug，应显示错误，不能跳入游戏或卡住按钮。

若后端报权限错误，请提供不含 token/密码的界面错误文本，由后端检查 authenticated 的 SELECT/INSERT/UPDATE 权限及 RLS。若提示 profile 缺失，请检查注册自动创建 profile 的触发器。

可手动重跑必要检查：`Tools > City Builder > Community > Run Account Checks`。无需为本次接入重跑模型识别、天气或全部 AR 验收。
