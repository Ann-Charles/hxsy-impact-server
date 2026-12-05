# 本地账号注册与密码登录

> 2026-10-09 文档校正：文中的密码修改/找回缺口指登录器自助流程；GM管理员重置密码属于另一个已登记入口，见[GM工作台](gm-console.md)。不将管理员重置写成用户自助找回已完成；历史schema6迁移和检查结果保留原时点。

范围：本地 Aura Kingdom Impact / 源神启动服务，不连接官方账号平台。
状态：服务端、WinForms注册/登录和原生票据桥接已实现；检查和部署结果见[当前状态](status.md)。
游戏载荷沿用已记录的 `.58` SDK登录6条字符串，客户端样本SHA-256为
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本文HTTP接口、密码规则和票据期限属于本地业务设计，不代表已复刻官方账号平台。

## 使用

运行 `uv run --frozen task launcher:run` 打开本地登录器。
新账号点击“注册本地账号”，输入账号、密码及重复密码，再点击“登录并启动游戏”。
已有免密本地账号也使用**原账号名**注册一次来设置密码，原账号ID、角色、背包、商城记录保留。
已注册账号再次注册会提示重复，不能覆盖已有密码。

账号为1–32位ASCII字母数字，大小写不同视为不同账号；密码为8–128个非控制字符，
支持合法中文/emoji，首尾空格属于密码。非法UTF-16代理字符拒绝，不进行密码trim或文本正规化。
登录器保存客户端目录、账号及“记住密码”开关到忽略的 `work/runtime/launcher.json`。
默认不保存密码；勾选后，只有注册或密码认证成功才保存本机加密的密码密文。
密码仍需由本地服务端校验，票据不保存。
`task launcher:run -- -AutoLaunch`（程序参数 `--launch`）有可解密的保存密码时，
先执行正常服务端密码校验，再启动游戏；没有保存密码时显示窗口并提示输入。

## 可选记住密码

保存密码使用Windows DPAPI的 `CurrentUser` 范围加密，密文以Base64写入
`ProtectedPassword`，`RememberPassword`记录开关。加密上下文绑定区分大小写的账号；
配置文件不保存明文密码，也不保存登录票据。

切换账号会立即清除原账号的保存密码并清空密码输入；取消“记住密码”会立即清除保存密文。
注册或密码认证失败不会保存本次输入。下次打开登录器时，可解密的保存密码自动填入输入框，
随后登录仍由服务端验证。密文损坏或更换Windows用户导致无法解密时，清除失效记录并提示重新输入。
日志只记录处理状态，不打印密码或密文。服务端数据库仍使用下述PBKDF2密码哈希，不改为可解密存储。

## 存储与迁移

首轮SQLite业务库升至schema6，新增 `local_account_credentials`；该表后续随业务状态迁往PG，见[切换记录](../../../deployments/postgres-runtime-cutover-20261011.md)。凭据结构仍
以 `account_id` 外键关联原 `accounts`，保存登录名、密码哈希、盐、迭代数和算法标记。
密码采用PBKDF2-SHA256、600,000次迭代、16字节随机盐及32字节哈希，常量时间比较派生结果。
盐和哈希不会进入Git、接口响应或日志，数据库不保存明文密码。

旧映射 `local- + SHA256(UTF8账号)前16个大写十六进制字符` 保持不变，避免角色归属变化。
注册在事务中复用旧映射或创建新账号并写入凭据；同名并发只允许一次成功。
密码派生在写锁外执行。登录不隐式创建账号，旧无密码账号提示先同名注册。
用户自行输入首次密码，没有默认密码；密码修改、找回和远程账号服务尚未实现。

## 接口与游戏连接

仅监听 `127.0.0.1:6545`，WinForms使用禁代理、禁重定向的HTTP客户端。

| 接口 | 成功 | 常见失败 |
| --- | --- | --- |
| `GET /health` | 200，`status=ready` | 服务尚未启动时连接失败 |
| `POST /api/accounts/register` | 200，`status=registered`，`existingAccount`说明旧账号复用 | 400输入错误，409重复账号 |
| `POST /api/accounts/login` | 200，`status=authenticated`、`token`、`expiresUtc` | 401账号/密码错误或未设密码，400输入错误 |

POST请求为JSON `{account,password}`；非JSON为415，异常/缺失/未知字段为400，
请求体上限4096字节，超过为413；并发忙时为429/503，存储不可用为503。
Origin及非本地Host请求拒绝403，不开放浏览器跨源访问。
响应禁止缓存。失败返回状态码，不回显密码、验证材料或详细异常正文。

密码成功验证后签发32随机字节转64位十六进制票据，绑定账号和ID、10分钟有效、仅兑换一次。
票据只在服务内存和游戏子进程 `IMPACT_LOCAL_TOKEN` 环境中传递，不写INI、命令行或日志。
重启服务后尚未使用票据失效；票据过期时通过登录器重新登录。
桥接库仍按原生回调接口延后派发，把此票据放入SDK JSON的token字段。
游戏C8第一条字符串为本地账号、第二条为票据；服务端严格读取全部6条后验证，
成功才下发服务器列表并签发已有World/Zone跳转票据。
旧固定token、C1免密路径、重复C8或同连接账号切换均拒绝，不归档含凭据的原始载荷。
错误账号兑换不会消耗正主票据，单票并发兑换只有一个成功。

## 代码与验证

存储/迁移：`Persistence/LocalAccountStore.cs`、`BusinessDatabase.cs`；
认证/HTTP：`Hosting/LocalAuthenticationService.cs`、`LocalAuthenticationHost.cs`；
游戏门控：`Hosting/LocalServer.cs`；登录器：`LauncherForm.cs`、`LocalAuthenticationClient.cs`；
本机密码保存：`LauncherSettingsStore.cs`；回归：`tests/Impact.Launcher.Tests/`，入口`launcher:test`；
原生桥接：`src/launcher/Impact.LocalPlatform/local_platform.c`。

`task check`覆盖schema5→6全部业务记录保留、重复/并发注册、错误密码、持久化及输入边界；
HTTP注册/登录→C8→World角色列表与选角，以及过期、重复、伪造、错账号、身份切换拒绝。
原生回调测试确认动态票据、非法/缺失票据拒绝及无固定token回退。
`launcher:test`使用当前Windows用户的实际DPAPI，独立解密核对范围和账号绑定，
验证非明文保存、损坏恢复、配置大小限制及原子替换失败不覆盖旧配置；
独立STA线程构造真实WinForms控件，验证自动填入、取消勾选与账号切换，不启动游戏或使用真实凭据。
合成验证与WinForms真实操作/游戏实机验收分别记录，不以通过TCP测试冒充界面验收。

2026-10-08统一检查通过，43组C#回归及辅助工具/pre-commit日志为
`work/tmp/local-accounts-check.log`；全工程和WinForms构建0警告0错误。
13:10已部署，账号健康接口ready，四个本地端口监听，stderr为空；数据库schema6完整性正常。
迁移前业务库已备份，部署后所有旧表行内容哈希和数量不变，新增凭据表为空，没有预设密码。
13:10部署的登录器采用不保存密码的策略，已打开供用户自行输入注册密码；
真实界面和游戏密码登录尚待确认。随后新增可选“记住密码”，以上使用说明适用于该功能；
随后本轮`uv run --frozen task check`通过，含17组真实Windows DPAPI及WinForms控件事件回归，
另有44组服务端回归，日志`work/tmp/remember-password-check.log`。
登录器重新构建0警告0错误并以PID37136打开，构建日志`work/tmp/remember-password-launcher-build.log`。
保存后的用户重开验证与`--launch`认证启动游戏仍待实际操作，不以控件回归代替实机结果。
