# 五服务 S2：Gateway 真实连接迁入与兼容业务适配

日期：2026-10-14。依据[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，本批将外部连接职责实际迁入 `Services/Impact.Gateway`，`Hosts/Impact.GatewayHost` 接入其应用 factory；旧 World/Zone 仍由唯一兼容业务内核运行，Login 认证由独立 Login 应用处理。这里只记录本模块源码边界。总负责人统一生产 filter 编译及 GatewayHost 定向增量编译均为0警告/0错误，142选中文件、90服务源码复用检查和20生产依赖检查通过；本模块另完成记录/模板空白、冲突标记、JSON语法与链接检查。未启动服务、操作运行配置或数据库、部署或运行测试；功能、故障、性能与实机均待集中测试。

## 工程与职责

`Impact.Gateway` 只依赖 `Shared/Impact.Client.Protocol`、纯 Contracts、共享 Transport/Hosting 和 ASP.NET Core；不引用兼容业务、其他宿主 exe、PG/SQLite 或账号/角色 Store。它实际拥有外部 HTTP6545、Login6546、World6547、Zone6548 的监听、RSA/RC4 握手、唯一解密 reader、有界 plaintext 接收、唯一加密 writer 及原接收/发送顺序。端口、内部端点、key 和预算从显式忽略配置读取，模板为 `config/services/gateway-application.example.json`，没有写本机配置。

| 路径 | 本批职责 |
| --- | --- |
| `Services/Impact.Gateway/GatewayApplication.cs` | 实际 listener/native Login、typed World/Zone 路由、隔离健康、关闭准入及最终退出 |
| `Services/Impact.Gateway/GatewayApplication.Http.cs` | 当前 launcher register/login/health 外部 HTTP，解析和返回协议兼容值；认证由 Login 执行 |
| `Services/Impact.Gateway/GatewayClientSession.cs` | 精确 connection generation/endpoint、输出序号/固定帧 hash、原子组、实际 Flush 与有界顺序安装 |
| `Services/Impact.Gateway/GatewayApplicationConfiguration.cs` | 独立端点/预算、ignored key/config 路径验证和真实服务 client 构造 |
| `Shared/Impact.Client.Protocol/Transport/IGameConnection.cs` | 业务仅持有 plaintext 连接抽象；实际 `GameConnection` 仍是唯一 RC4 transport |
| `Shared/Impact.Client.Protocol/Packets/LoginPackets.cs` | 当前 Impact .58 的 ready、WorldList 和 22-byte ticket 构包，供旧/新入口共同复用 |
| `Shared/Impact.Service.Contracts/ServiceRpcContracts.cs` | 闭集 Login/Archive账号/兼容连接/Gateway输出操作及纯值、输入恢复观察 |
| `Shared/Impact.Service.Transport/ServiceRpc*.cs` | 真实 service RPC 身份、双向认证、顺序、固定 hash、有界完成/恢复及控制预留 |

本批没有复制 `LocalServer` 到 Gateway，也没有把密文 TCP 直接代理到另一个 RC4 socket。总负责人负责兼容内核 `IGameConnection`/remote adapter 和 GameHost 的后端模式；它复用原 World/Zone、聊天、初始化、切图和最终保存处理，不抢 Gateway 外部端口。迁移后的兼容角色/场景仍是暂存权威，不能宣布 S4 Game 或 S5 Map 已完成。

## 真实服务 IPC

新的 RPC 使用实际 `ServiceInstanceIdentity`，不使用 Management operator，也不伪装 `Archive.Game`。Source/Target 的 kind/deployment/runtime、实际 build hash、双方新鲜 nonce、session、协商预算纳入握手 HMAC；帧继续核验实际身份、严格 sequence、correlation、规范 payload hash 和绑定 proof。ACL 可限制来源 role/deployment、runtime 和 build。这里只是受信 pair-key 授权，不把构造身份值或传来的业务字段当执行许可。

RPC 复用已有唯一 `LengthPrefixedFrameCodec`、`TransportMessageAuthentication`、`FairTransportOutbox` 和 bounded `ArchiveJson`。只有公开闭集 operation 和 inert JSON 值过线，不传 SQL、callback、事务、对象引用或任意方法名。每物理链接唯一 reader/writer；业务 handler 通过有界接纳的 owned job 执行，reader 不等待 PG 或旧 handler。反向 GatewayOutput/Flush/Abort 也走这条已认证协议，不另开未授权发布端口。

每次请求接纳与其结果防重绑定实际 Source、固定 request ID/hash。未确认运输结果在宿主内存 ledger 保留，已观察的正常值和 Failure 值都发 transport Confirm；domain unknown 根仍由业务 journal/实际输入来源保留，不能把该 Confirm 当 PG Committed。已消费请求再出现返回“需解析原业务根”，`MayHaveExecuted=true`，不会误判为执行前拒绝或重做业务。短时已确认 tombstone 与客户端晚结果观察缓存有数量/字节上限；它们不替代业务原 ID、序号、receipt 和长期防重。

单请求 deadline/cancel 只结束该调用方观察，保留有界 correlation/原 waiter；健康共享链接继续处理无关请求。原 ID/hash 重试共用 waiter，晚回复可从有限观察缓存取得。incoming/data 容量不足只对新请求返回明确执行前拒绝；small completion、response、confirm 在 ledger 和唯一 outbox 有预留并按容量进展等待。仅真实 socket/writer失败或协议身份/序列/hash破坏关闭物理 peer。大型 GatewayOutput 可在正常排空期间继续准入，但不能占用小控制预留。

普通服务默认绑定首次真实 runtime。仅 `ExpectedKind.Archive`、同明确 deployment、无固定 ExpectedInstanceId 的 durable caller 可显式启用 `AllowArchiveRuntimeRecovery`；原业务 producer/operation/hash、schema/key/ACL/receipt 仍由上层核验，不全局解除易失票据/角色路由的 runtime fence。

## 原生登录与 HTTP

Gateway 保留 .58 Login ready message3、C8六字符串消费 launcher ticket、WorldList message5、C2选择 World 与 message6的22-byte ticket 顺序。当前票据发行/消费由 Login typed API 执行；Gateway 不读账号库、不根据 caller 参数直接认定 AccountId。World token在旧业务第一次 World认证时由真实 Game→Login 受控消费。

HTTP register/login 保留现有 JSON/status、4KiB body、受限并发、Origin/Host拒绝和 no-store。Gateway只做外部请求解析与结果映射，账号验证和存档由 Login→Archive 完成。

同一 native C8/C2 flow 保留原 Login client/runtime。实际 Login link损坏使该旧native socket退场；新 HTTP认证/新native generation建立 fresh runtime-pin cohort，不永久复用已退出的 Login runtime，也不向新 Login重新签发旧票。已进入兼容 Game/场景的在线角色不因 Login重启重新认证。

**明确未迁入**：旧6545上的 `LocalGmEndpoints`、`RuntimeConfigurationEndpoints` 本批没有迁入 typed管理业务；不存在假装已保留的 HTTP盲转发。管理HTTP后续按闭集后端业务接入，不能据本批声称完整旧6545功能已交付。

## 输入、输出与断链边界

GatewayConnectionIdentity 包含实际 Gateway、connection ID、随机 generation 和 endpoint。兼容后端的反向输出必须来自当前精确认证 Game实例，目标也必须完整匹配该 identity；旧连接或别的 endpoint不能接收帧。

Gateway分别记录 produced receive sequence、后端实际 confirmed accepted sequence、未定输入的原 request ID/sequence。已知执行前拒绝不推进真实 FIFO前缀；未知先调用 `CompatibilityResolveInput`，后端通过 `context.WaitForRequestAsync` 等原来已被 transport接纳、尚未启动或执行中的 factory，之后查准确业务入队/退休记录。`NotRetained`、当前前缀或一次未找到都不能直接证明原输入未执行。只根据 accepted 或明确 rejected-before-execution 结果更新准确前缀，再 Close/最终保存。

输出固定组携 send sequence与明文帧；每连接有界暂存序号窗口恢复异步RPC处理顺序，并以原帧 hash拒绝同序号改内容。整组经现有 `GameConnection.SendBatchAsync` 原子接纳，`Admitted`与`Written`独立表示。RequireWritten/Flush等待现有 socket writer实际完成，序号不可跳过未安装前缀，发送失败不重做已经接纳的资产业务。

**Lossy start frontier差异**：旧 backend仍在其唯一 output writer开始阶段核验本地 `eligible`，固定合格帧后进入已认证 RPC；该 callback不跨进程，也不能声称 Gateway在 RC4前远端执行它。Gateway继续核验连接代次、实际后端及顺序，并按请求返回实际 Written。完整 scene-route/producer lease fence需在 S5 typed租约迁移时接线；此差异及退休并发仍待集中测试，不把 S2当旧本地 callback时点完全等价的验收。

健康链接的单调用超时不退休其他角色；实际兼容 IPC链接失效则退休绑定该物理 generation的旧World/Zone前端，旧Input不静默换 peer继续执行。新generation可重新入场，原输入/最终保存仍按旧来源解析。Gateway没有故障回到本地游戏/PG的旁路。

## 正常排空与隔离

关闭准入仅停止新外部HTTP/accept，已有准确结果通路保留。排空逐连接停止新读取，解析未定输入，等待旧业务最终保存/准确关闭，最后收尾 socket可靠输出及内部 client。`GameConnection.StopReceivingAsync`仅退休唯一输入泵，不提前关闭仍需送最终结果的 writer。

某一 route未决时保留该根/route，并使整体 Degraded；真实依赖可用且预算允许时，无关 B仍可新准入。没有把单 route.Unresolved变成全服新连接屏障。停服完成仍要求所有原 route真正 finalized、无未决；不会据 Degraded或客户端 EOF假称安全退出。

RPC最终退休使用 Seal→已接纳工作→reply/outbox实际前缀→peer退出→私钥清零；正常 CloseAdmission/Drain仍允许已发行票消费、Input Resolve、准确 Close、GatewayOutput/Flush、Archive Resolve/Confirm。`ResourcesRetired`只在实际退休完成后为true，历史链路故障与正常退出分别处理。

## 待集中测试

- 当前真实客户端 HTTP→native Login→World→Zone完整顺序、RC4/半包/同连接唯一reader及初始化/切图实际Flush。
- Gateway独占6545–6548，兼容后端不抢端口、无第二RC4/角色权威；旧GM/配置HTTP缺口按后续范围验收。
- 请求超时、HTTP取消和data满只影响原调用；100角色共享RPC的控制预留、公平出队、晚结果、Failure确认不泄漏slots/bytes。
- 同ID异hash、错role/deployment/runtime/build/key、重放nonce/session/sequence、端点/连接代次错投。
- Input factory已transport接纳但尚未运行时Resolve不能假判notAccepted；拒绝、未知、已消费结果及Game关闭准入交错的实际前缀。
- 物理backend断链与role仅慢回调的区分、原peer退休/最终保存、同runtime重连的新generation，不向新peer重投旧Input。
- 多来源可靠原子帧组、异步处理乱序、socket慢写、已接纳后写失败不重做资产；lossy资格检查frontier与生产者退休交错。
- Login独立重启后fresh HTTP/native cohort、旧票fail closed、World新generation消费与在线角色不受登录重启影响。
- Gateway正常Drain保留后台最终输出、Archive最后停服、服务部分启动失败/晚启动和最终Seal的接纳竞态。
- 目录/工程引用及统一必要生产编译；所有功能、并发、故障和实际客户端事项尚未运行，不能由编译推定百人容量。
