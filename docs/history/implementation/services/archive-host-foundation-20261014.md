# Archive 独立宿主：P1 传输基础

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

日期：2026-10-14。状态：**宿主基础源码已编写，未运行、未部署；PG 执行和 Game 接管尚未接入。**

依据：[百人单服底层主方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)与[Game / Archive 部署契约](../../architecture/game-archive-deployment-plan-20261014.md)。本批建立可单独构建的 `.NET 8` 可执行工程和共用 Contracts 的传输宿主，不迁移已支持业务算法，不产生第二份在线角色、场景或掉落权威。

## 已编写的公共边界

| 文件 | 职责 |
| --- | --- |
| [Impact.PersistenceHost.csproj](../../../../src/server/Hosts/Impact.PersistenceHost/Impact.PersistenceHost.csproj) | 独立 `Exe`，继承根 `Directory.Build.props`，仅引用 `Impact.Persistence.Contracts`，没有新增 NuGet 或 Server/PG 引用 |
| [Program.cs](../../../../src/server/Hosts/Impact.PersistenceHost/Program.cs) | 显式 `--config <*.local.json>` 启动、加载忽略的认证材料、进程身份、关闭信号及退出码 |
| [ArchiveHostOptions.cs](../../../../src/server/Hosts/Impact.PersistenceHost/ArchiveHostOptions.cs) | 强类型运行策略，限制 loopback、不同控制/数据端口、授权实例/build/请求类别、连接数/帧长/队列及阶段期限 |
| [ArchiveProcessIdentity.cs](../../../../src/server/Hosts/Impact.PersistenceHost/ArchiveProcessIdentity.cs) | 一次启动一个 `ArchiveInstanceId`，以实际宿主程序集 SHA-256 标识 build；独占本机锁文件持有至排空结束 |
| [ArchiveFoundationHost.cs](../../../../src/server/Hosts/Impact.PersistenceHost/ArchiveFoundationHost.cs) | 独立控制/数据 TCP listener、各自连接配额、活动连接登记和限时排空，不执行存储 |
| [ArchiveConnection.cs](../../../../src/server/Hosts/Impact.PersistenceHost/ArchiveConnection.cs) | 每连接独立读、有限 FIFO 准入和唯一异步 writer，复用共享 codec、typed DTO、挑战认证及失败出口 |
| [配置模板](../../../../config/persistence-host.example.json) | 无秘密模板；允许的 Game 实例和 build 初始为空，须明确配置后才允许运行 |

入口复用 Contracts 的四字节网络序长度帧、`ArchiveEnvelope`、`ArchiveJson`、`ArchiveProtocolLimits`、`ArchiveAuthentication`，没有另一套 wire JSON、序列化规范或认证算法。控制和数据各用独立 TCP 会话，Hello 必须申明与实际 listener 一致的 channel。

## 身份、能力与成功点

1. `Hello` 绑定允许的 `GameInstanceId`、Game build、合同版本、channel 和非空 transport session。端口、容量及权限来自本机配置，不从业务 handler 决定。
2. Archive 返回新 nonce、实际 Archive build、一次运行的 `ArchiveInstanceId` 和协商版本；Game 使用忽略配置中的随机密钥生成 HMAC proof。协议不传原始秘密。
3. proof 首次消费，内部使用单调计时限制总握手期限；live session 登记防止同时复用已认证 session。后续请求必须匹配 Game/session/Archive 身份，恢复者身份尚未安装，不能借该字段取得 owner 权限。
4. `HelloAccepted` 和 `HealthResponse` 只公布 `Handshake / Health`。Health 可用于本次基础连接心跳和能力检查。两者始终返回 `PersistenceReady=false`，SchemaRevision=0；不是业务 PG 健康或角色归属证明。
5. 本批不能验证实际 PG schema、Catalog 或策略。Hello 要求这些先决条件时返回 `NotReady`，不把本机配置中的期望值冒充实际核验。
6. `SubmitBatch` 只在数据 channel，`ResolveReceipt / OwnerRequest` 只在控制 channel；这些尚未安装的操作统一返回 `Failure(NotReady)`。其它未授权类别或错误 channel 返回 `Unsupported`，身份/协议错误关闭有关连接。宿主不返回 `Receipt / OwnerReceipt`，也不返回 `Received / Queued / Committed` 来模拟已处理。

合同版本、build、进程实例、transport session 各有自己的含义；不替代 `OwnerToken / OwnerEpoch / AssetVersion / LocalSequence`。本批尚未执行 owner 取得、续租、释放、回执解析或任何资产水位推进。

## 隔离和有界关闭

- 控制与数据 listener 拥有独立连接配额。达到上限即关闭新 socket，不新建无界等待任务；数据连接不能耗尽控制连接槽。
- 每连接一条有限 inbound FIFO 和 outbound FIFO，队列不丢可靠帧，满时只对该连接形成有限等待。连接任务在读取前从 accept continuation 分离，避免已缓冲帧的同步解码占住公共接入循环；任务数量受连接配额限制。读、typed 校验和排队不放在所有角色共用的读循环；所有回包，包括挑战/拒绝，均通过同一个 writer。
- 长度、JSON、队列和 read/write/handshake 期限沿共享限制执行。配置另外限制合计**已编码帧等价预算**不超过 128 MiB；这不是 CLR 实际内存保证，JSON 克隆、索引和运行时开销必须在集中测试采样。
- 当前显式停止信号为控制台 Ctrl+C：先关闭两端 listener 和新读取，已入队的基础请求及回包有界排空，再释放独占进程锁。达到排空期限则取消并关闭有关 socket，明确失败退出；本批没有任何在途 PG 事务可宣称已保存。后台管理脚本和两端最终保存接口由后续公共生命周期统一接入，不能用直接杀进程代替正常保存成功。
- `ArchiveInstanceId / PID / 实际程序集 build / endpoint / contract / persistenceReady=false` 在启动日志中明确；日志不回显秘密和任意客户端字段。

当前只是传输基础，**尚未实现按 owner 的存档公平工作池、固定批次执行、PG 回执持久化、分帧重组、ID 段、严格恢复根、双端最终保存和管理脚本部署顺序**。不能因为新工程存在就宣布实时游戏与全部存档已经分开部署，Game 的既有 PG 路径仍须由后续 P5/P6 整类接管。

## 配置约定

只有无秘密模板进入 Git。未来显式启用时，将配置放在 `work/runtime/persistence-host.local.json`，认证材料使用单独的忽略文件；相对文件路径相对于该配置目录解析。宿主不自动生成密钥、不自动填入本机配置、不自动启动服务。模板中的两个 loopback 端口是候选部署配置，未检查其实际占用。

`allowedGameInstanceIds / allowedGameBuilds` 必须明确填入且匹配本次 Game 运行身份；新的 Game 运行需通过后续公共启动/恢复流程登记，不把永久共享密钥直接等同于任意实例授权。`allowedRequestKinds` 仅表达服务类别权限，不能启用尚未实现的 PG 能力。

## 验证边界与待集中测试

本分工只编写源码/模板并进行只读代码核对；未执行编译、测试、TCP 监听/连接、数据库访问/DDL、IDA、备份、停服或部署。根集成记录另记必要编译和修改文件检查结果；本页不提前宣布通过。

待集中测试：

1. 实际 Game/Archive build 与进程身份、合同不兼容、allowlist 不匹配、错误 channel、HMAC 错误、nonce 重放/期限及同 session 并发。
2. 长度截断、部分读取、无效 JSON/未知 DTO 字段、大载荷、队列满、慢读/慢写；数据配额满时控制健康仍可使用。
3. 所有未实现请求始终 `NotReady / Unsupported`，绝不产生持久回执或推进 Game 保存前缀；required schema/Catalog 不能伪匹配。
4. 连接 EOF、单 listener 异常、认证期关闭、排队期停服、writer 超时和独占进程锁，关闭任务/slot/CTS/socket 释放无残留。
5. 配置 NULL/未知字段/上限、总已编码预算和实际 CLR/GC 内存；模板不能误启、日志不泄漏认证材料。
6. P5/P6 接入时再验证 owner FIFO、公平工作池、固定 hash、原子提交与防重、Committed/Unknown 回投、两进程恢复和 Archive 最后停服。不能用本批 transport FIFO 代替这些业务保证。
