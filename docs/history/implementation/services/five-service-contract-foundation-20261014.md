# 五服务 S1 公共值契约

2026-10-14，依据[当前五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)。本记录覆盖 `Impact.Service.Contracts` 与既有 Archive 身份的显式适配；属于 S1 工程/契约基础，不是 S5 Game/Map 操作处理者、业务迁移、五宿主运行或容量验收。

## 工程依赖与复用

新增 `src/server/Impact.Service.Contracts/`，六个纯值源码文件及项目文件。没有外部包、项目依赖、数据库/网络/宿主/Runtime 引用；`Impact.Persistence.Contracts` 可单向依赖它，其项目引用与整体工程图由本轮集成统一维护。不得反向依赖旧 `Impact.Server` 或把 Runtime 的线程授权放进纯契约。

`Persistence.Contracts/ArchiveServiceIdentityAdapter.cs` 是唯一新增旧契约适配文件，不修改 Archive v2 的 Envelope、字段、Frame、Auth、Outbox、Payload、JSON canonicalization 或请求/回执身份。已有 `ArchiveRequestIdentity`、`FrozenArchiveRequest`、`CanonicalPayloadHash`、业务操作及保存批次继续是存档真值；未创建第二套 SaveBatch/PG 回执或另一份 canonicalizer。

公共 `ServiceContractVersions.Current=1` 是新公共值契约的版本，不能据此改变旧 Archive wire v2。普通传输后续必须明确协商/注册消费者，不靠新 DTO 已可序列化就认为老连接兼容或接入完成。

## 身份与信封

| 公共值 | 明确边界 |
| --- | --- |
| `ServiceInstanceIdentity` | Gateway/Login/Game/Map/Archive 角色、稳定 DeploymentId 与本次 InstanceId；PID/地址和构造 DTO 不授予授权 |
| `TransportSessionIdentity` | 实际源/目标服务与连接 session；重连可换，原业务身份不能因此换 |
| `CharacterKey` / `CharacterOwnerIdentity` | 原 Runtime OwnerKey 的正 account/character 值、实际 Game 权威、owner epoch/token；不是第二角色负责人 |
| `SceneInstanceIdentity` / `SceneActorIdentity` | 原 map key/instance（保留 default instance=0）、实际 Map 权威与 fenced scene epoch、actor/lease/incarnation；后续 Map 必须提供真实代次，不从 token/PID 随意推造 |
| `ConnectionGenerationIdentity` / `ReceivedInputIdentity` | Gateway 的实际连接代次/接收序号；与角色 owner、scene lease 分开，不能按相同参数合并连续合法输入 |
| `CharacterRouteBinding` | 准确 owner、actor、连接与 acknowledged route generation；只是绑定值，实际签发/撤销/鉴权由未来处理者完成 |
| `ServicePayloadIdentity` | 已冻结内容的注册 schema/version、原 canonical hash 和大小；不携游戏对象、反射方法名或 callback |
| `ServiceEnvelopeMetadata` | 新公共版本、消息/通道、transport、correlation、原 CommandId/OperationId、相关 owner/actor/input/route/submit ordinal、固定 payload 身份及准入预算 |

`ServiceAdmissionBudget` 携保守保留字节与剩余准入时长，接收端应用实际配置上限并建立自己的单调期限；不能跨进程比较 sender TickCount，也不能把超时当作已提交操作的取消凭据。完成/Resolve/Abort/路由等消息明确要求保留 Control 容量；契约不创建队列或证明容量已经预约。

不可变记录只公开 get；有集合的 plan/receipt/health 在构造时复制并只读包装，列表有界且拒绝空/重复参与者。readonly struct 的 JSON 构造显式执行校验，默认 struct 后续仍须 Validate；解析合法值不是认证或业务执行证明。

## 健康值

`ServiceHealthSnapshot` 区分 Alive、Ready、Degraded、Draining、RecoveryRequired，携构建 hash/契约、必要 Catalog/schema、准确 ready capabilities、依赖观察与有界队列压力。Gateway/Login 无需臆造 Catalog hash；角色资产/场景 readiness 须声明实际静态身份。能力限制在服务职责内，Alive/Draining/RecoveryRequired 不能宣称新工作准入，超预算仍可报告真实数值但不能假称正常接纳。

本类型不执行数据库探针、不启动服务，也不会因为依赖 PID/Alive 就自动宣称业务 Ready。现有 Archive health wire 尚未替换。

## 共同完成值与校验

`CommonOperationIdentity` 保留原 CommandId/OperationId、owner/actor、固定提案 schema/hash 及 OrdinaryMemory/StrictCommitted 分类。`CommonOperationPlan` 声明全部实际参与角色/实体，至少包含发起 owner/actor，最多 64 项，角色方只允许本阶段单 Game 权威。每项 Prepared 携准确 reservation、前 revision 与固定结果 hash。

`CommonDecisionReceipt` 的 Commit 必须拥有所有已声明参与方的精确 Prepared；严格 Commit 另要求原 Archive Committed 的稳定 root/owner 引用。Abort 不得携已 Committed 的根。`CommonAppliedReceipt` 必须沿原 Prepared/Decision，revision 不倒退；`CommonFinalizeDecision` 验证完整且不重复的 Applied 集合；`CommonCompletionProof` 再验证同一 Finalize 下全部精确 Finalized 集合。一个 Applied、两个无关 revision 或收到/排队状态不能成为组合成功。

Decision/Finalize 的重放校验保留原身份、参与集、reservation、结果 hash、固定决定与对应 applied 集合；不把重连 correlation 当作新的业务根。集合顺序不形成第二次操作或强制重新掷随机。

`CommonOperationProgress` 只提供纯状态边界：

Completed/终态值不能通过构造或反序列化回退为Resolving；CommonPrepared/CommonCommit与其它完成/决策消息须用Control预留通道，较大CommonPrepare提案不据此强塞Control。

`Admitted → Preparing → Prepared → CommitDecided → AppliedBoth → FinalizeDecided → Finalized`；未 Commit 的拒绝可走 `AbortDecided → Aborted`。进入 Resolving 保留 LastCertainPhase 与已确定严格根，不能倒退到 Prepared、跳过阶段或依据 TTL 自动 Abort。已 Committed 的严格结果不能改 Abort；重复观察真实原结果保持原决定。

普通跨域是易失内存协议，未形成持久分布式 2PC。计划允许的“实际执行被 fence/退休后处理尚未发布普通提案”需要后续明确退休证据和真实 handler，本批不凭 deadline 添加此成功/回滚例外。严格永久结果恢复到合法新场景的安装及旧临时伤害不重放，同样是后续完整处理链，不能用本 DTO 宣称已经实现。

## Archive 显式适配

- `ToServiceOwner` 只映射已 acquired 的正 epoch，原 token/account/character 不变，要求明确提供原 Producer Game 的服务身份；冷 Acquire epoch=0 不能伪装有效 owner。
- `ToServicePayload` 直接复用 `FrozenArchiveRequest` 的 schema/canonicalization、hash 与 canonical byte count，不重编码另一份固定结果。
- `ToDurableCommit(ArchiveReceipt, ...)` 只接受现有 DurableOperation 的 Committed、精确 request prefix 和实际版本，原 ProducerGameInstanceId 必须匹配。
- 业务调用重载核对原业务枚举、稳定 OperationId、参与 owner、内容 hash 及真实 Committed 结果，Read/Processing/Unknown 不得成为严格完成引用。
- `DurableCommitReference` 仅引用原存档根；既不创建新持久回执，也不推进水位。Archive 重启后已认证回复实例可以变化，原 root/owner/部署授权不能变。调用端仍须核对实际认证通道、原请求和执行回执，不能信任客户端构造的 DTO。

## 本批与后续边界

本批没有接入新的 Game/Map/Gateway/Login handler、路由、共同提交执行器、退休恢复或客户端载荷，也未修改旧 Runtime 命令/资产入口。原线程 turn、角色顺序、资产版本/防重、场景提交与正常最终 HP 保存继续保持有效；未来通过显式值适配迁移，不能并存两个可写权威。

必要生产编译由集成本轮统一执行，结果记入对应集成记录。本模块仅检查新增文件的格式和依赖边界，未自行编译、运行测试、访问 DB/IDA/网络或部署。

待集中测试：值 JSON 构造/default struct 校验、集合修改隔离与预算；错服务/部署/owner epoch/scene incarnation/连接路由；原 operation 异 hash、重复/缺少参与方、错误 reservation/revision；严格 non-Committed 不准 Commit/Finalize；Applied 与 Finalized 不混用；Decision/Finalize 重放、Resolve 不遗失决定；Archive 重启后的原 root 解析；后续 handler 的认证、实际执行/原子性、防重、跨域各断链点、最终 HP/退出及共同发布/保存前缀。源码、编译或值校验不能代替这些业务验收。
