# Game / Archive：首批纯值协议基础

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

日期：2026-10-14。状态：**首批 Contracts 源码已接入；PG 执行、双进程业务迁移及容量验收尚未完成。**

对应[底层架构方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)与[部署契约](../../architecture/game-archive-deployment-plan-20261014.md)的 P1。本页只记录共享协议基础，不能用握手或类型存在宣称运行 PG 已分进程。

## 实现边界

新增 [Impact.Persistence.Contracts](../../../../src/server/Shared/Impact.Persistence.Contracts/Impact.Persistence.Contracts.csproj)，继承根目录 .NET 8 / nullable / warnings-as-errors 构建约定。没有引用 Impact.Server、Npgsql、SQLite、ASP.NET 或额外 NuGet 包；没有数据库连接、事务、游戏对象、可执行委托或在线状态修改。

| 文件 | 负责内容 |
| --- | --- |
| [ArchiveProtocol.cs](../../../../src/server/Shared/Impact.Persistence.Contracts/ArchiveProtocol.cs) | 版本、消息/能力/错误/完成状态、双实例/传输/恢复身份、owner 与 batch/operation/版本/序号 DTO，以及可配置限额 |
| [ArchiveJson.cs](../../../../src/server/Shared/Impact.Persistence.Contracts/ArchiveJson.cs) | 严格 typed JSON、必需字段和重复键检查、节点/深度/集合/字符串/数值限额、版本化规范 JSON |
| [FrozenArchiveRequest.cs](../../../../src/server/Shared/Impact.Persistence.Contracts/FrozenArchiveRequest.cs) | 冻结固定结果、独立持有不可变值与规范字节、SHA-256、收到批次重算 hash、同 ID 异内容冲突校验 |
| [ArchiveAuthentication.cs](../../../../src/server/Shared/Impact.Service.Transport/ArchiveAuthentication.cs) | 32 字节随机 nonce、HMAC-SHA256 proof、固定时间比对；不跨线传输共享秘密 |
| [ArchiveValidation.cs](../../../../src/server/Shared/Impact.Persistence.Contracts/ArchiveValidation.cs) | message/owner/生产者与恢复者形状、版本/水位、能力和完成状态共同验证 |
| [ArchiveFrameCodec.cs](../../../../src/server/Shared/Impact.Service.Transport/ArchiveFrameCodec.cs) | 异步 Stream、4 字节网络字节序长度、读取前限额、截断拒绝、写入前整帧验证与有界序列化 |

共享 Contracts 表示惰性值和通信状态。具体资产 payload schema 的授权执行、来源归属、数据库版本、原事务串行点、receipt 恢复与持久保存由后续 Archive adapter 完成，不能收到通用 JSON 就执行任意 SQL 或重新规划游戏结果。

## 固定身份、完成语义与 hash

`ArchiveRequestIdentity` 保存原 `ProducerGameInstanceId`、`ArchiveOwnerIdentity`（AccountId / CharacterId / OwnerToken / OwnerEpoch）、BatchId / OperationId、ExpectedAssetVersion、FirstSequence / LastSequence、PayloadSchemaVersion 与 CanonicalizationVersion。普通批次必须有 BatchId，不能伪装成严格 Operation；严格类型要求 OperationId，但本批仅提供结构，尚无严格业务执行实现。

`FrozenArchiveRequest.Create(identity, ArchiveJson.ToElement(fixedValues))` 在任何发送前冻结结果；`ToSubmitBatch()` 返回同一固定值与 hash。原始调用者后来修改数组/字典不会改变冻结请求。序列化只用值，不传 callback、Task、PG transaction 或 Scene capability。

hash domain 为 `impact.archive.fixed-request.v1`，SHA-256 覆盖域、完整原始 identity 和完整固定结果。**不包含** CorrelationId、TransportSessionId、当前 ArchiveInstanceId、RecoveryGameInstanceId、尝试次数或分帧信息。重连/恢复沿用原 producer/owner/ID/hash；恢复 caller 仅在 envelope 中标明，并仍须通过宿主的接管/fence 授权，不能凭一个 recovery 字段获准重放。

规范 JSON v1：对象键按解码后名称的 `StringComparer.Ordinal` 排序，数组顺序保留；字符串保持原 Unicode scalar 内容，不做可能改变业务标识的 Unicode 归一化；writer 确定转义；所有数值精确转为十进制展开、删除无意义零。`1`、`1.0`、`1e0` 同 hash，`-0` 规范为 `0`，不会经 double/decimal 舍入大型 long/ulong ID。NaN/Infinity、不合法 JSON 数字、超过配置的尾数长度或指数都拒绝。后续修改规范须新版本，不能让旧批次采用另一规则重算。

`ArchiveRequestHash.RequireSameHash` 拒绝相同稳定请求的不同指纹；`RequireSameRequest` 还比较完整 identity。它们只是公共核验原语，未构成 Archive 的持久防重表或在途登记；PG 将来的 receipt 必须保存并重验同样 hash。

`Received / Queued / Processing / Busy` 都不确认保存。只有 `Committed` 可以带实际 AssetVersion 和**完全匹配原请求 LastSequence** 的已保存前缀；其他状态不能夹带版本/序号假 ACK。`CommitUnknown` 保留原 ID/hash，不能换 ID 再规划；原事务是否还能提交仍要由后续公共数据库串行点解析，不能用一次未找到回执判断失败。

## 身份协商与传输约束

Hello → HelloChallenge → HelloProof → HelloAccepted。proof 绑定 Game/Archive 实例与 build、传输 session、channel、双方版本/schema/hash/policy 信息、nonce 与期限，至少 32 字节共享秘密留在本机忽略配置。helper 不代替宿主的允许列表、单次 nonce 消费、单调期限、已注册 session、owner 接管或服务权限验证。

codec 没有监听地址和全服锁。同一 Stream 的读/写分别由唯一读者/写者推进；宿主/client 负责有界队列与公平性。干净 EOF 只允许发生在新 header 的第一个字节之前；部分 header/body、零/负长度、超限长度、未知成员、重复键（含转义后同名）、未定义 enum、缺失必需字段或错误数值/身份均拒绝。payload 校验先于业务处理；完整有界序列化成功后才写 header。

`ArchiveProtocolLimits` 明确限制 FrameBytes、PayloadBytes、JSON 深度/节点/数组/对象字段/字符串/数值、标识与诊断长度。默认候选帧 1MiB、逻辑 JSON 32MiB；实际宿主可以分别配置 control/data frame limit。缓冲写入器有硬字节预算，预算不足直接拒绝，不能无限扩容。

**大逻辑批次分块/重组尚未实现。** 当前一个 envelope 必须能装进一帧；32MiB 逻辑 JSON 上限不表示 1MiB 帧可以运输 32MiB 批次。运行保存迁移前必须补分块/重组及总字节/年龄/在途预算，并在 Game 原子接纳前预留可保存容量。这一批不开放远端保存主路径，不移除旧保护或添加故障回本机 PG。

## 本批检查与待集中测试

本模块作者只做必要源码自审与修改文件静态检查；工程登记、必要构建及集成结果由本批根处理者记录。未执行测试、数据库、网络、IDA、结构升级、备份或部署。不能把源码编译/静态检查等同于运行验证。

待集中测试：

1. 对象/字典排序、整数边界、指数/负零、Unicode/转义同名键与非法数值；跨进程同固定值稳定 hash。
2. 原数组/字典变更、重连换 correlation/session/Archive 实例、合法 recovery 保留 producer，同 ID 异 hash 明确冲突。
3. 逐字节碎片读、干净 EOF、部分 header/body、非法长度、超深/超大 JSON、必需字段缺失与未知字段，均不能进入业务执行。
4. 不支持版本、伪造身份/channel/schema/hash、proof/nonce 篡改、过期/重放，宿主拒绝且无秘密输出。
5. Received/Queued/Unknown 不推进水位；Committed 缺版本或前缀不匹配拒绝；原请求消费者授权和 receipt 原事务解析沿公共入口。
6. 两宿主完整构建、控制/数据公平队列、分块重组与百人压力。只有后续完整纳管的 Archive PG 路径才能验证原子性/防重与独立部署效果。
