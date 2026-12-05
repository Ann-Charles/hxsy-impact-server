# Login 账号认证、一次性票据与 Archive 账号边界

日期：2026-10-14。本模块是现行[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) S3 的真实认证应用接线；本批总范围、统一生产编译和静态结果见[Gateway/Login 迁入记录](five-service-gateway-login-business-migration-20261014.md)。未启动、部署、访问 PG/SQLite、跑测试或进行实机验收；S4/S5 角色和场景业务仍未完成迁入。

## 真实职责和复用

`Services/Impact.Login` 负责账号注册/认证的远端调用、launcher 一次性票据、原生 Login 会话以及 World 票据发行/消费。`Hosts/Impact.LoginHost` 已接 `LoginServiceApplicationFactory`，不再使用空业务默认应用。公共 HTTP/native 客户端 socket 和 RC4 属于 Gateway；Login 仅监听经真实服务身份认证的内部 RPC，不能自行启动旧 LocalServer 或建立第二账号库。

Login 只引用 Shared 的 Service.Contracts、Persistence.Contracts、Service.Transport、Service.Hosting，无 Compatibility/Npgsql/SQLite 依赖。原账号结果 DTO 实际从旧 Domain 移到 `Shared/Impact.Service.Contracts/Accounts/LocalAccountAuthentication.cs`，保留原 namespace/字段和枚举，减少现有消费者变更；纯账号/密码输入规则提取为 `AccountCredentialPolicy`，旧 `LocalAccountStore` 与新 Login 共享。PBKDF2-SHA256、600000 次迭代、盐、credential 表和注册事务只留 Archive 的原 Store，不复制到 Login。

旧 `LocalAuthenticationService` 变为共享 `LoginTicketAuthority` 的嵌入模式适配器。现代 Gateway 模式由独立 Login 执行，不能在 IPC 失败后调用该旧适配器补票或回本地 PG。22-byte endpoint 编码提取为 `LocalEndpointTicketCodec`，新 World 与迁移期 Zone/旧嵌入 World 共用原格式算法；随机及保留字节不擅自增加字段语义。Zone 票据及角色/场景资格仍由旧 Game backend 处理。

## 完整登录链与票据根

1. Gateway HTTP `/api/accounts/register` 调 LoginRegister，只有 Archive 实际 Committed 的账号结果才返回注册状态。`/api/accounts/login` 调 LoginAuthenticate；有效账号认证后由 Login 发 64 字符大写 hex launcher token，最多 10 分钟，一次性使用。
2. 原生 Login C8 的原六字符串中 account/token 交 LoginConsumeLauncher。Login 只接受实际 Gateway 源与完全相同的 `GatewayConnectionIdentity`，消费 token 后将 account ID 绑定该 native connection ID/generation；重复认证不得产生第二会话。
3. C2 的本地 world 选择交 LoginIssueWorld，必须引用上述 native 根。返回原 22 bytes World token：既有常量/保留位、IPv4 地址、little-endian 端口及 8 随机 bytes 格式保持，2 分钟一次性使用；公开 World 地址/端口来自明确配置。
4. 旧 Game backend 收到 World C17100 后，通过真实 Game→Login RPC 调 LoginConsumeWorld，传准确原 Gateway connection generation 和 token。只有 Accepted 且实际正 account ID 才建立 World 角色会话；原 native/World 的 Gateway runtime 必须一致。新 Game 调用者必须属于明确 ACL，不借管理身份或 Archive.Game 认证。
5. LoginConnectionClosed 只退休原 native 会话；已发行 World token 保留原 2 分钟期限。票据和 native 会话分别有独立 256 默认上限及过期回收；停止时清空，未复制到数据库。Login 重启使其易失未消费票据失效，已进 Game/Map 的在线状态不归 Login 重写。

票据根由 Login 唯一持有。Gateway 只保存路由/连接 cohort；旧 flow 的 Login runtime pin 不自动变更。新认证/新 generation 可以建立 fresh Login client，旧未决票据不能改到新 runtime 或重签。实际 Gateway cohort 与旧 World 接线由本批总记录维护。

## 注册/认证固定根与密码边界

现代 `ArchiveServiceAccountCall` 是独立账号纯值请求，保留既有 Game v2 call/hash。只支持 AccountRegister/AccountAuthenticate；包含真实 OriginalProducer(Login role/deployment/runtime)、原 SourceBuildHash、大小写敏感账号 ScopeHash、operation ID、固定 hash、Execute arguments、Mode 和版本，无角色 participants/baselines。

ScopeHash 为 `SHA256(UTF8("impact.login.account.v1\0" + account))`，其中 `\0` 表示一个 NUL 字符，保持既有账号大小写，不臆造归一化。固定 hash 覆盖原 producer/build/scope、操作/ID/版本及完整 `{account,password}`；Mode 和 hash 本身排除。Archive 在真实 Login caller/build ACL 下核对；注册与现代认证沿已有事务/回执返回 Committed，不能把空 Read、Received/Queued、Processing 或 CommitUnknown 用来发行 launcher 票据。Archive 的现代桥/权限、执行公平队列及 v2 保留由对应模块维护。

Login 的 `LoginAccountJournal` 每个自然账号/操作一个忽略 metadata 文件，仅存原 ID/hash/producer/build/scope、FrontendRequestId、创建时间、已消费标志和稳定 Archive deployment；**没有 password、credentials arguments 或原认证 payload**。首次可能发送账号操作前记录元数据；纯连接握手失败不制造持久未知根。确认丢失保留原根，新的请求不能覆盖。不同账号使用独立 await scope；全局 gate 只管理有界内存登记/引用，不持数据库或文件等待。scope semaphore 引用退出后释放，非永久每账号对象。

Resolve/Confirm 仅携原根/固定 hash 和空 arguments。实际已提交结果可读回，Decode 验证匹配 ID/hash/status 和成功账号的正 ID，随后沿原根确认。无结果 Read 不是成功；只有用户重新提供、与原固定 hash 完全一致的 credentials 才能再执行原 root。新的凭据不覆盖旧未知操作；后续一次拒绝也不能丢弃此前未决根。更换 Archive deployment 会拒绝旧 metadata 恢复，不能重发到任意新库。

认证 proof 只供原 frontend 请求且受创建时刻最多 10 分钟约束；旧 Committed proof 不能为新的认证请求绕过当前密码验证，launcher 期限也不能因恢复向后续期。新的认证仍调用既有 Archive Store。所有 credential/ticket DTO 的字符串诊断均 redacted；内部 RPC 只保存 hash/result，密码仅在有界实际认证载荷和执行期间短暂存在，不进原始日志/journal。

Archive client 显式开启 `AllowArchiveRuntimeRecovery`，只允许相同授权 Archive deployment 的新 runtime，保持原 producer/build/operation/hash/scope；易失 Login/Gateway/Game flow 仍严格 runtime-pin。运行健康只读本机内存队列、metadata 数量/年龄和真实通道状态，不读取 journal 文件、不做临时 DB 探针；连接依赖只报告 Alive，不能据 TCP 存在宣称 Archive 当前 Ready。首次开放 Login 之前明确调用 Archive 纯内存 BusinessHealth 验证实际执行器准入。

## 生命周期、配置和待集中验证

公共 `ApplicationConfigurationFile` 选择忽略的 `application.local.json`；模板为 `config/services/login-application.example.json`。首批候选 business port6622、Archive账号 port6625，独立 Gateway/Login key 与 Login/Archive key，管理 operator key 必须另有实际材料。部署 ID 示例零值必须显式准备，Game ACL 指实际旧 backend 身份；World 公开端点必须与 Gateway 对齐。仅创建模板，本轮未生成运行配置或 key。

CloseAdmission 停止新注册/认证/native 认证/发票，保留已发行 World 票消费及 native Closed。真实 RPC accepted work/回复先排空，再沿 metadata 解析/确认所有原账号根；Unknown 保留原 owned task 和宿主，不能改称安全停服。即使首次 Archive 握手失败，已构造的恢复 adapter 仍可在其恢复后收口已有 metadata。实际 Stop 只在原 drain 完成后退休 RPC/client、清票据。是否运行就绪仍需实际配置与启动，源码 factory 不是运行验收。

本模块未独立编译或运行测试。总负责人对最终源码统一执行生产 filter `--no-restore`，4.09 秒通过，0 warning / 0 error；已恢复旧 LocalServer 仍用于 CryptographicException 的命名空间引用。修改文件 `git diff --check` 通过，JSON 模板与依赖类型已静态核对。本轮未部署、启动服务、访问数据库或执行协议/业务测试，以下留待集中测试：

1. 既有 HTTP 状态、重复账号、legacy account 凭据补建、错误密码/缺密码、非法 UTF-16、输入体上限与 Origin/Host 行为；PBKDF/注册事务结果一致。
2. C8/C2/World 原帧布局、完整 RC4/FIFO链、launcher/native/World 一次消费、错误账号/generation/Gateway runtime、Closed、期限与容量；Zone 旧票据不改变。
3. 注册/认证丢 reply、CommitUnknown、原 metadata 重启恢复、同 ID 异 hash、新凭据不能覆盖、空 Read 不能发行票；确认失败不重复注册。
4. Login/Archive 单独重启、fresh cohort 与旧 runtime pin、旧票失效而在线 Game 不受影响；Archive 同 deployment 恢复和换 deployment 拒绝。
5. 账号 A 未决/慢 PG 不占 Login CPU等待者或阻塞账号 B；全部实际配额、metadata 文件原子发布、scope 引用回收及无密码日志/journal。
6. 启动失败/迟完成、排空期间 World 完成通路、原 RPC output prefix 与 metadata 未决、安全退出/不强杀；实际客户端及多人容量未验收。
