# 五服务 S1b：共享管理控制传输与真实停服观察

日期：2026-10-14。依据[五服务部署方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，在 S1 纯值与传输提取后补齐五宿主共用的管理控制通道。本批是 S1b 公共宿主基础；不表示方案 S2 的 Gateway 业务迁移已经完成。源码实现和静态复核已完成，生产编译由总负责人统一执行；未运行测试、监听端口、访问数据库或部署服务，以下功能和故障场景均待集中测试。

## 唯一实现与依赖

`Impact.Service.Transport` 继续只依赖纯 `Impact.Persistence.Contracts`、`Impact.Service.Contracts` 和 .NET 8 BCL，不引用兼容业务、游戏宿主、Npgsql 或 SQLite。管理通道不执行游戏操作、SQL 或任意远程方法。

| 文件 | 职责 |
| --- | --- |
| `Impact.Service.Contracts/ServiceControlContracts.cs` | 独立管理 principal、管理操作及权限、原始排空根、排空观察值 |
| `Impact.Service.Transport/LengthPrefixedFrameCodec.cs` | 唯一四字节大端长度与完整帧读写；EOF、半包和长度限制 |
| `Impact.Service.Transport/TransportMessageAuthentication.cs` | 唯一随机 nonce、HMAC-SHA256 与固定时间校验 |
| `Impact.Service.Transport/FairTransportOutbox.cs` | 唯一有界、owner FIFO、按帧轮转的单 writer；前缀等待、Drain、Abort |
| `Impact.Service.Transport/ServiceControlWire.cs` | 管理 v1 闭集线值、规范 hash、认证上下文、连接绑定及顺序校验 |
| `Impact.Service.Transport/ServiceControlOptions.cs` | client/server 预算与受信应用适配接口 |
| `Impact.Service.Transport/ServiceControlClient.cs` | 精确目标连接、受限请求、恢复与观察；调用方取消仅中断等待 |
| `Impact.Service.Transport/ServiceControlServer.cs` | 真实监听与准入、原根防重、已接纳工作及回复的退休 |

既有 `ArchiveFrameCodec`、`ArchiveAuthentication`、`ArchiveTransportOutbox` 改为上述共享原语的协议适配器。Archive v2 的命名空间、JSON 信封、固定 ID/hash、四字节帧头、认证上下文域、32 字节 nonce、分块与 owner FIFO 不变；`ArchivePayloadTransfer` 保持原有唯一实现，管理消息受限为小帧，不复制第二套分块机制。纯 `ArchiveJson` 增加复用同一序列化配置与预算的 `DeserializeValue<T>`；既有 Archive 专属字段校验仍由原 `Deserialize<T>` 保留，管理 decoder 自己使用闭集字段注册表。

## 身份、权限与重放边界

管理方是 `ServiceControlPrincipalKind.Management`，具有独立 principal ID、每次进程的 instance ID 和 pair key，不伪装为 Gateway、Game 或 Archive.Game。宿主身份保留真实 `ServiceKind`、deployment ID、runtime instance ID；当前管理监听和客户端均只接受字面 loopback 地址。

Hello/Challenge/Proof/Accepted 双向认证绑定双方新鲜 32 字节 nonce、管理 principal、目标身份、session、版本、协商预算和 build hash。后续每帧绑定握手 hash、严格递增 sequence、session、实际 principal/目标、correlation 和规范 payload hash；输出 sequence 仅由该连接唯一 writer 按物理写出次序分配。缺字段、越预算、错序、换身份、换 hash、错 proof 或未知消息阶段仅关闭该连接。

操作权限显式区分 `Health`、`BeginDrain`、`ResolveDrain`、`Quiesce`。真正接纳的变更 RequestId、hash 和原始排空根在该宿主实例生命周期保留；同 ID 改内容被拒绝。只读观察与恢复 alias 使用有界近期窗口，不持续占用原根保留额度。

同一已授权管理 principal 可用新的管理进程 instance/session/request ID 恢复同一 operation ID。服务器返回原 BeginRequestId、原创建者、原 hash 和原目标，不重新开始排空。新的宿主 runtime 拒绝旧目标操作；客户端成功认证后也固定该 runtime，重连不能自动改指新实例。

## 排空、停服与完成证据

`IServiceControlApplication` 由公共 Hosting 适配真实应用生命周期。DTO 的阶段构造只是声明校验，不能授予执行权或自行证明业务排空。

1. `BeginDrain` 建立一次原始根，并调用应用关闭新业务准入、观察已接纳工作。socket 断开或请求等待超时不取消该 owned task。
2. `ResolveDrain` 动态观察应用晚到完成；初次 Unknown/RecoveryRequired 不永久缓存为最终状态。所有结果继续核对原根、principal 和实际目标。
3. `Quiesce` 只有原根已真实 Drained/Quiesced 才接纳一次 Stop。提前请求仅返回当前观察，不缓存成已执行的 Stop，后续合格重试可以实际停服。
4. Drained/Quiesced 值必须没有 pending 或 unresolved 工作；Received、Queued、超时、断链或强杀均不算成功。
5. Quiesced 终端回复实际写完后才回调 `OnQuiesceReplyWritten`，Hosting 据此释放正常退出信号。完整五服务停服先后顺序由 Manager 统一管理；Archive 原业务结果/Resolve/Confirm 通道保留到最终停服。

`FairTransportOutbox.FlushAcceptedPrefixAsync` 在自身 gate 内只捕获当前已接纳 item 的完成任务，gate 外等待全部实际写出或明确失败；不关闭新输出，也不以最大已写 sequence 跳过早期未完成 owner。`DrainAsync` 才封闭后续输出准入。独立 control/data 物理连接各自拥有预算与 writer，不共享输出锁。

`ServiceControlServer.StopAsync` 仅取消调用方等待，不撤销 owned stop task。实际停止先封管理准入、停止 accept，等待所有已接纳 reply dispatch，再重新捕获 owned 应用工作，覆盖准入后 Entry 尚未发布的竞态；随后收尾全部连接和 writer 并清零私钥。`ResourcesRetired` 只有这段真实退休完成才置 true，它只证明控制资源退休，应用退休必须由 Hosting 另行证明。历史 accept 故障仍使退出非零；faulted Completion 本身不能证明退休，也不冒充正常停服。

启动预算仅约束 `StartAsync`，不绑定已启动监听寿命。构造验证先于私钥内部复制；客户端/服务端退出清零其私钥副本。错误回复为固定诊断，不透出密码、任意 SQL 或异常文本。

## Manager 接线只读复核

已核对总负责人编写的 Manager 实际 API 使用：发 Begin 前 journal 保存 operation ID 与精确目标 runtime；重启管理进程使用新 instance/session，但保留已获原始根；Resolve/Quiesce 不改变该根；只有真实 Quiesced 回执、目标正常退出码及安全 stopped 状态一致后才标记完成，没有强杀路径。此结论是源码复核，不能替代运行验收。

## 待集中测试

本模块已完成 13 个修改文件的尾随空白、冲突标记检查及本文相对链接存在性检查，均通过。该检查不编译代码或验证运行行为；统一生产编译和项目复用检查由总负责人记录，不能把本模块源码检查当作测试通过。

- 旧 Archive v2 帧、HMAC、chunk/hash、owner FIFO、32MiB 完整请求、control/data 预算和完成回执兼容。
- 新管理握手错误 key/principal/role/deployment/runtime、重放 proof、改 session/sequence/hash、半包与取消仅关闭本连接。
- 原始 Begin 已接纳后丢回复，新的 Manager instance/session 恢复同根；新宿主 runtime 明确拒绝旧 operation。
- 早 Quiesce 不缓存 Stop；随后 Drained 后可接纳；同根多次 Begin/Quiesce 只执行一次真实应用动作。
- Begin/Quiesce 初次观察超时后晚到真实完成，Resolve 返回最新阶段；未决工作不能被声明 Drained/Quiesced。
- Health/Resolve 长时间轮询及新请求 ID 不耗尽变更原根预算；有限观察窗口内同 RequestId 改内容被拒绝。
- 跨 owner 前缀公平轮转：早项未完成不能被晚项序号越过；Flush 不封准入，Drain 封准入，故障唤醒全部已接纳等待者。
- 管理慢连接隔离、并发连接上限、最大 frame/retained budget、终端回复写失败后保留宿主与归属，不宣布正常退出。
- Stop 与 Admit/Entry 发布交错、accept 历史故障、startup 预算到期、实际退休证明与非零异常退出一致。
- 五宿主整体 Begin/Resolve/Quiesce 停服依赖、Archive 最后停止、正常最终保存及 unresolved 恢复；尚未进行端到端验证。

相关基础证据见[S1 传输提取](five-service-transport-extraction-20261014.md)。本批不修改运行配置、不启动或停止任何进程，也不宣布五服务业务 Ready 或容量验收。
