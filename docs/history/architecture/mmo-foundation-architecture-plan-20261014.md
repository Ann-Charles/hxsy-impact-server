# 百人单服 MMO 底层架构改造方案

> 历史方案：2026-10-14已退出当前实施约定，保留原设计与阶段记录。当前架构统一以 [Gateway/Login/Game/Map/Archive五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，参考对象为 [AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)。下文旧部署边界、阶段参数及“未实现”描述仅表示记录当时状态，不能作为当前命令或验收结论。

**后续部署决定（2026-10-14）**：用户要求 Gateway、Login、Game、Map、Archive 五个服务独立部署，并明确本轮只先定方案。当前部署/跨域一致性目标以[五服务拆分方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准。下文角色/场景同 Game、同进程共同提交及 P0—P7 保留为此前方案和现有迁移基础；它们不能当作最终五服务的跨进程提交保证。资产顺序、静态资料、固定结果与存档防重契约仍复用，代码迁移另行安排。

日期：2026-10-14。状态：**方案已制定，首批P1/P2公共基础已落源码；完整业务纳管、双进程切换与集中验收尚未完成。** 当前进度见[首批实施记录](../implementation/services/mmo-foundation-first-batch-20261014.md)。

后续本日已接[角色入口、场景共同提交与连接流水](../implementation/services/mmo-entry-scene-connection-20261014.md)：P2主要在线来源、P3资产/profile/效果共同内核和P4传输队列落源码，必要编译/文件检查通过。尚未收口所有typed依赖、复杂场景计算/只读推进以及P5/P6的PG/恢复迁入，不提前宣布各阶段全完成。

用户要求：按约百人同时在线的单服 MMO 收口角色、场景、持久化和连接职责，保留顺序、原子性和防重，复用已有成果，先记录方案再改；后续按公共运行机制和业务类别迁移，停止为每个功能单独添加锁、保存屏障和状态同步补丁。

同日部署决定已补齐：[Game / Archive分进程部署契约](game-archive-deployment-plan-20261014.md)。角色、场景、连接和共同内存提交留在同一Game进程，存档独立Archive进程；初稿“全部单进程”的选型据此替换。固定结果、双向回执/内容指纹、归属/版本、故障与停服边界已定目标；共享协议/宿主基础已落源码，双进程业务运行尚未切换或部署。

本方案承接[百人单服内存资产方案](single-server-memory-assets-plan-20261012.md)、[普通玩法异步保存决策](../snapshots/20261016/project/async-gameplay-persistence-policy-20261013.md)和[服务端复用契约](../snapshots/20261016/project/server-reuse-contract.md)。前者保留历史实施记录；本页成为底层执行、状态归属、统一入口和后续迁移的目标设计。源码已实现、目标设计、实际验证分别记述，不能把本页拟定的接口当作现有实现。

## 1. 范围与架构决定

- 两个独立 C#/.NET 8 宿主：Game包含角色、场景、连接和共同提交；Archive包含业务PG读写、严格事务、租约与最终保存。默认同机部署，角色和场景不再拆进程；PG池只在Archive按数据库目标统一维护，Game不直连业务PG。当前PG/schema和静态Impact只读SQLite Catalog保留。
- 目标为 100 人同时在线，200 人仅作后续容量余量候选。人数不是容量证明；同图热点、操作频率、场景数量、资源与网络必须一并记录。
- Game使用进程内逻辑负责人、有限队列、不可变提案和公共提交协调；经有界typed IPC与独立Archive交接固定批次/严格请求及完成结果。复用 .NET 的网络、任务/Channels、现有调度与保存工作池；不引入外置MQ、分布式Actor、第二业务数据库或新框架迁移。
- 普通单角色玩法以内存原子接纳后响应、后台合并保存为默认；商城、充值、付费权益和跨归属资产按严格持久化确认。正常离线/停服保存；异常退出允许未提交的普通资产及依赖链整体回退。
- 实时 HP、位置、技能、临时 Buff/职业资源由场景内存管理。在线 HP 不恢复定时入库；持久效果的恢复投影、冷却/消耗与长期结果跟随角色资产批次。
- “单写者”指状态的唯一修改权限，并不要求一个玩家或场景独占操作系统线程。跨负责人共同提交仅由公共 CommitAuthority 获取一次性授权；业务不能直接写另一个负责人的状态。
- 架构解决执行隔离和状态一致性；未映射协议、资源字段与宏能力继续依据 Impact 证据研究，不以新架构放行未知业务。

部署执行细节以[分进程契约](game-archive-deployment-plan-20261014.md)为准：Game保留唯一在线资产/地面状态与冻结/保存水位，Archive只持不可变存储任务；Received/Queued不推进保存水位，Committed才确认准确前缀。角色token/epoch属于Game，Archive重启不换角色负责人。游戏与存档独立进程不意味着跨进程共同内存原子性，角色+场景共同短提交始终留在Game。

## 2. 当前源码基础与结构缺口

以下“已有”只表示当前源码存在，未重新执行测试，也不表示当前运行副本包含所有最新改动。

| 当前成果 | 本轮源码依据 | 处理决定 |
| --- | --- | --- |
| 角色内存资产负责人、独立 MemoryGate、Strict | [CharacterAssetCoordinator](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.cs) | 保留唯一资产状态、准入、归属和现有算法，外层补命令运行职责 |
| 纯提案、完整接纳、稳定实例 ID、本地变化序号 | [Combat/Mutate](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.Combat.cs)、[IdentityProposal](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.Identity.cs) | 收为公共接纳内核，不能再复制商店/道具专用状态 |
| 固定保存批次、保存基线/最新内存分离、未知提交回执 | [协调器](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.cs)、[PG保存适配器](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresCharacterAssetPersistence.cs) | 直接复用批次身份、水位、token/epoch/version；完成结果回投负责人 |
| 角色 FIFO、公平队首调度、重试归还工作者、PG共享池与容量 | [CharacterPersistenceWorkPool](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterPersistenceWorkPool.cs)、[PostgresConnectionPool](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresConnectionPool.cs) | 保留并统一观测，不重新实现后台队列 |
| 每场景独立、不重叠的 Tick | [SceneTickScheduler](../../../src/server/Shared/Impact.Gameplay.Core/Scenes/SceneTickScheduler.cs)、[LocalServer](../../../src/server/Services/Impact.Game/Composition/LocalServer.cs) | 保留场景隔离，外部场景命令与 Tick 再收口为一个写入口 |
| 场景单次 commit capability、禁止内存阶段SQL、奖励容量预留与拾取 claim | [SceneMemoryProfileCommit](../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneMemoryResources.cs)、[SharedSceneItemAssets](../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneItemAssets.cs)、[GroundTreasureProjection](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/GroundTreasureProjection.cs) | 作为 typed PreparedCommit 和共同提交内核的过渡基础 |
| 在线HP仅内存、退出退休实例后保存 | [CharacterCombatStore.Checkpoints](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterCombatStore.Checkpoints.cs)、[ZoneSession退出](../../../src/server/Services/Impact.Game/SceneCompatibility/ZoneSession.cs) | 保留准确代次与回执，纳入统一生命周期 |
| 每连接单写/RC4失败关闭、公共状态编码与聊天有界丢弃 | [GameConnection](../../../src/server/Shared/Impact.Client.Protocol/Transport/GameConnection.cs)、[ChatDeliveryQueue](../../../src/server/Services/Impact.Game/Characters/ChatDeliveryQueue.cs) | 保留加密、协议与业务出口，在其前统一出站队列 |

必须由底层解决的缺口：

1. ShardFor 当前只有取模结果，未找到运行调用点；不能称已建立角色命令分片执行器。不同入口仍靠调用者和短锁提供顺序。
2. LocalServer 接收循环等待 ZoneSession.HandleAsync 完成才读下一包；释放数据库等待期间的会话门，仍不能解除同连接后续输入阻塞。
3. ZoneSession 按消息ID/菜单/业务类别选择内存路径、资产屏障、奖励观察，并持会话门 await 发包；业务分类和协调职责继续堆在连接对象。
4. SharedSceneInstance 的移动、Snapshot/TrySnapshot 等外部入口仍可能调用 UpdateActors 推进整个场景；只读查询和世界推进混在一起。
5. 内存道具/换装仍把任意 calculate、assets.Mutate 和部分属性编译放在 scene gate 内；移出 SQL 后，大批计算仍可能拖同场景其他玩家。
6. Session、资产持久基线、场景运行状态各有 Profile/视图，部分业务手工合并 HP、Fury、Buff；需要统一投影规则和版本，防止旧视图覆盖新状态。
7. 严格旧入口仍 pause/flush/reload；角色退出、HP收尾、资产释放与World连接清理没有共同生命周期，停服资产排空仍逐角色等待。
8. 公共回调的接纳后异常、未知提交、迟到发布目前散在业务路径；需要明确操作状态与成功点，禁止错误重做。

当前实现细节必须保留：asset_version 是 PG 单调冲突标记，行级触发器和批次提交都可能推进，不假定每命令/批次恰好加一；LocalSequence 才表示角色已接纳变化顺序。旧 MaximumUnsavedAgeMs=2000 不能作为已生效的2秒暂停规则；实际默认合并周期为5秒，运行保存工作者按PG容量推导，不宣称固定四个。

## 3. 四层职责与状态归属

| 层 | 唯一负责的状态/行为 | 统一入口（拟定语义名） | 禁止承担 |
| --- | --- | --- | --- |
| 角色 CharacterRuntime | 角色资产、永久成长/装备/任务、道具CD资格/恢复投影、已接纳来源、防重与生命周期；归属账号单独核验 | CharacterCommandGateway.TrySubmit；CharacterRuntime.ReadView；Prepare/Accept | socket读写、场景世界推进、同步SQL/文件、手工写另一角色 |
| 场景 SceneRuntime | 实时HP/位置、技能在线CD/施法期限、临时Buff/Fury、怪物/掉落生命周期、可见性及共同交互 | SceneCommandGateway.TrySubmit；CaptureQualification；CommitPrepared；PublishedSceneView | SQL、文件、网络发送、等待角色负责人、未知业务计算回调 |
| 持久化 PersistenceService | Game冻结/确认保存前缀；Archive执行租约/代次、固定批次、严格事务、提交回执与最终保存 | Game IPC facade → Archive typed入口 → PersistenceCompletion | Game业务PG直连、Archive改在线状态/重新随机、跨进程callback或事务对象、场景锁、另起子事务 |
| 连接 ConnectionSession | 认证/票据、ReceiveSequence、协议解码、命令路由、网络投影/发送游标、断线通知 | ProtocolAdapter.Decode；CommandRouter.TrySubmit；ConnectionOutput.TryEnqueue | 资产/HP权威、游戏算法、消息级保存屏障、等待业务完成再读下一包 |

账号商城钱包、共享仓库、公会等按真实归属拥有独立协调键；角色负责人不能复制共享余额。尚未支持的业务只预留相同提交契约，不在本次架构改造中扩出新玩法。

持久基线、实时状态、发包视图可以分别存在，但只有各自负责人可修改：
- 永久属性来自角色资产；实时HP、当前Buff/Fury与控制来自场景；派生属性由现有公共属性算法产生。
- CharacterStateView 统一组合上述不可变视图，携角色/场景及依赖revision，Session只持发包基线/游标。道具消耗关联的CD资格复用角色RecoveryState；技能在线CD/施法期限归场景；实际Buff计时/效果归场景，角色只保存恢复投影。涉及两个域时共同提交，不能各自决定同一CD。
- 保存ACK只改变持久基线与保存水位；禁止回写整份旧Profile。HP合并、最大生命变化与Buff/Fury投影收为统一状态合并入口，保留现有健康与属性计算阶段。
- 跨域一致性读取由公共入口捕获有关视图/版本；不能分别读取两个对象后宣称它们来自同一提交点。共同提交期间PublishedView保持上一完整版本；提交后以共同CommitSequence原子发布/校验组合帧，跨域读不得暴露中间安装状态。两个独立revision的比较不能替代共同提交身份。

~~~mermaid
flowchart LR
    subgraph Game["Game：角色＋场景＋连接"]
        In["连接读取／协议解码"] --> Router["认证归属＋有界命令路由"]
        Router --> Role["角色负责人／资产顺序"]
        Router --> Scene["场景负责人／实时因果"]
        Role --> Prepare["公共纯提案／重计算"]
        Scene --> Prepare
        Prepare --> Commit["一次性授权／同进程共同短提交"]
        Commit --> Role
        Commit --> Scene
        Commit --> Publish["不可变结果／公共状态发布"]
        Publish --> Out["每连接有界发送／单写加密"]
        Role --> IPC["冻结批次／严格值请求／IPC facade"]
        Ack["Committed回投／仅确认保存前缀"] --> Role
    end
    subgraph Archive["Archive：存档进程"]
        Save["DTO校验／角色FIFO／公平保存池"] --> Tx["PG共池／授权原子事务"]
        Tx --> Receipt["持久回执／实际版本与前缀"]
    end
    IPC -->|"固定ID／hash／owner"| Save
    Receipt -->|"确定提交或Unknown"| Ack
    Tx --> PG[("现有PostgreSQL")]
~~~

## 4. 命令、身份和顺序契约

拟定 CommandEnvelope 至少包含：CommandKind、authenticated AccountId/CharacterId、OwnerEpoch、ConnectionGeneration、ReceiveSequence、CommandId、SourceIdentity、SceneLease/actor incarnation、影响域、持久化策略、接纳时间/期限。内部来源无连接代次时使用其真实producer身份，不能伪造网络序号。

统一 CommandDescriptor 按业务类别/能力注册：owner种类、读写/资格依赖、MemoryOnly/DeferredSave/DurableBeforeSuccess、是否需要共同提交、自然防重键、取消阶段、容量拒绝与原生响应适配。协议ID只负责找到解码器/命令类别；不再决定是否Flush。未知消息只走已有记录/拒绝路径，不接触资产事务。

区分四类编号：
- ReceiveSequence：一条连接读包和提交顺序；跨连接、GM和场景事件没有天然全序。
- CommandOrdinal：进入某负责人后的接纳排序；准入失败不产生业务成功。
- AssetSequence：角色已接受资产变化的前缀，延续现有LocalSequence/PersistedSequence。
- SceneSequence及对象revision：世界切片和相关实体的实时因果。OwnerEpoch、PG asset_version与上述序号不能互相替代。

角色命令调度使用有界邮箱、每角色一个ready标记、固定数量公平运行槽。同角色冲突修改不重叠；一个角色步骤结束、等待场景/CPU/存储完成时归还运行槽，不占工作线程。分片只组织ready角色，不能在分片循环 await A 的PG后才执行B；不为每条命令创建Task.Run或每玩家专属线程。

严格资产操作形成该角色的pending槽：后续冲突资产命令不能越过；无资产依赖的移动、实时伤害/治疗和场景Tick可继续。真正扣物/扣币、换装备的技能仍受资产顺序约束，只能完成公共资源预留后推进，否则本角色排队/拒绝。耐久等后置成本需先接纳有界成本义务，不能先造成伤害后因容量不足丢弃消耗。

Router为跨角色/场景命令登记DependencyTicket和明确先行关系。例如同连接“换装→攻击”，换装Prepare未提交时，后续依赖新装备资格的攻击须挂起到相同依赖完成；不能因分流到scene队列抢先使用旧装备。只有没有真实读写/资格依赖的移动、入伤害等可越过；挂起有关命令并返回运行槽，不能堵整条连接或整个场景。Tick仍保留已确认切片与阶段因果。

全角色资产域为第一阶段的保守冲突范围；逐字段并发仅在读写依赖完整证明后考虑。不按“高优先级技能”重排有关资产、死亡或状态帧的因果。

公共操作状态明确为：普通命令Queued → Preparing/WaitingDependency → ReadyToCommit → AcceptedMemory → Published；保存另跟踪PersistedSequence。严格命令ReservedDurable → SavingPrefix → ExecutingTransaction → CommittedDurable/Rejected/CommitUnknown → Published。Queued或等待不是成功；Rejected只能发生在接纳之前，已接纳后发送失败/保存暂败不能改成“本次未执行”。CommitUnknown只由原持久恢复根解析，不能凭超时跳到Rejected。

拟定公共接口的数据契约：

| 入口 | 输入 | 返回/完成 | 执行约束 |
| --- | --- | --- | --- |
| CommandRouter.TrySubmit | 不可变CommandEnvelope及Descriptor、身份/容量证明 | SubmissionResult或明确准入拒绝，成功含OperationTicket | 只表示已入队；不await算法/存储/发送，不提前成功回包 |
| CharacterRuntime.Prepare | 当前AssetSnapshot、QualificationSnapshot、OperationTicket及真实来源 | PreparedCommit或资格拒绝 | 纯算法；用现有扣物/入包/币/任务/属性规划器，固定随机与实例结果 |
| CommitAuthority.TryCommitPrepared | PreparedCommit、Role/Scene一次性授权、DependencyTicket | CommitReceipt或依赖过期/未接纳结果 | 共同短提交；重验失败重新捕获需要的资格，不重抽或换操作ID |
| CharacterRuntime.ReadView | 准确角色身份、所需依赖或共同CommitSequence | 不可变CharacterStateView | 不推进世界、不Flush，不返回可写对象 |
| PersistenceService.EnqueueCheckpoint | 可序列化固定CharacterAssetBatch、owner/水位/规范hash | IPC准入/Queued与PersistenceCompletion分开，只有Committed推进水位 | Archive复用FIFO/共池；不传运行引用，等待归还工作者 |
| PersistenceService.RunDurableOperation | OperationRoot、参与者身份/固定前序、typed DurableProposalDTO与语义hash | DurableCompletion（Committed/Rejected/Unknown） | 授权事务只在Archive内部；禁止跨进程传delegate/事务对象，结果独立于socket生命周期 |
| Presentation.Publish/ConnectionOutput.TryEnqueue | CommitReceipt及不可变PacketBatch、PublicationOrdinal、连接资格 | 完整入队资格或该连接失败 | 公共投影串行，成功后才推进发送基线，不能重执行业务 |
| LifecycleCoordinator | 准确owner/scene/连接代次、退出/交接原因 | Exit/TransferReceipt及逐角色保存/未知结果状态 | 不持共享门等I/O，不让旧清理删除新会话 |

## 5. 场景单入口与重计算

- 每个场景复用现有独立调度器，将Enter/Leave/Move/Combat/Tick/Qualification/CommitPrepared统一排入场景写入口；现有领域算法由该入口调用。
- Snapshot及只读观察改为读取已发布不可变视图，不再UpdateActors。世界只在指定Tick/命令阶段推进，并保留已有战斗phase order、实际技能期限和到期规则。
- 同场景操作使用统一接纳顺序及明确切片阶段；不能把网络到达时间当作已确认世界执行时间。掉帧不无限补Tick，不重跑已提交命中/死亡来源。
- 大批开箱、装备/属性编译、未来效果帧在场景外做纯Prepare。复杂计算使用有界CPU池或可分段步骤，场景只处理相关资格与已准备状态的最终安装。
- 重计算捕获实际依赖：角色本地revision/owner epoch、装备/属性来源revision、scene lease、目标incarnation、掉落claim generation等。禁止用整个scene version使其他玩家移动不断废弃无关提案。
- HP在Prepare期间继续变化；最终按最新HP、已确认最大生命/成长规则合并，不能覆盖计算开始时的HP。随机结果、稳定实例ID和来源身份绑定原命令，重验不重新抽奖。
- 场景异常进入Faulted：停止新的有关修改，冻结可诊断视图，通知相关连接与生命周期入口。不能静默自动重启未知命中，其他场景继续运行。

存在同场景必要交互和共享CPU/PG/网络容量；目标是移除无关I/O与长计算造成的排队，不能承诺A的任何行为永不影响B。

## 6. 普通操作的共同原子提交

普通链：Decode → Submit → Capture/Prepare → Validate → Accept → CommitReceipt → 公共发布 → 后台保存。

PreparedCommit 必须是具名不可变数据，包含已算出的资产After、场景实际影响、资格依赖、来源防重根、保存脏状态、发布差量和预留容量。公共入口禁止任意业务Action在状态接纳后执行可能失败的算法、属性编译、I/O或发送。

共同提交按以下步骤实现：
1. 角色负责人预约该资产槽和一次性RoleCommitCapability；涉及场景/掉落时捕获对应资格。等待Prepare/场景完成时暂停该相关操作，不占运行槽，也不持角色/场景锁。
2. 场景外完成整类算法、完整资格/容量预检、属性未来帧、随机及实例结果。拒绝时不扣物、不设置CD、不推进资产序号，也不留下部分奖励。
3. 公共CommitAuthority在参与者执行边界获得独占、不可重用提交授权；若需短锁，只按确定OwnerKey顺序TryAcquire，任何失败释放全部并有界重排。禁止持一个owner锁等待另一个owner。
4. 短提交段重验真实依赖/代次，安装已准备的角色与场景状态、登记来源/脏状态和共同回执。角色处理器不得同时修改被授权状态；场景不能同步await角色或PG。只允许公共有界原语按最新HP完成最终生命/最大值合并，复用已确认健康/成长规则；最新HP为0不能被迟到成长恢复成活人。有关死亡/奖励容量必须此前预约。
5. 所有有关变更完成前禁止对外发布。普通操作的线性化点是共同CommitReceipt接纳；观察和发布复用该提交结果，不能看到只扣钱没入包或新装备配旧战斗资格。
6. 提交段仅有已准备的状态安装，所有可预期失败在它之前处理。不可预期内部异常标记有关owner Faulted并停止重试该业务，保留操作身份用于诊断，不能把部分接纳当作正常拒绝。
7. 释放授权后公共Publisher消费不可变结果，后台调度冻结批次。发送或后续保存失败不重新执行消费、抽奖、伤害或授予。

现有SceneMemoryProfileCommit/MemoryGate是迁移基础；必须先收为上述typed授权契约，再移出重计算。禁止先Role.Commit，再异步Scene.Publish却宣称已保持运行时原子性；也禁止新增全服共同提交大锁。

掉落拾取使用同一短提交核：scene授予有界claim，角色完整入包和drop removal共同接纳；失败释放claim，过期/重试仍核incarnation与claim generation。经验、任务和掉落奖励复用现有死亡source及完整角色提案，禁止拆成多个无关后台任务。

## 7. 后台保存与严格事务入口

普通保存复用现有双水位和固定CharacterAssetBatch，按[分进程交接](game-archive-deployment-plan-20261014.md)执行：
- FreezeCheckpoint截取已接纳的固定前缀，冻结Before/After、币值、库存、成长/任务、冷却/恢复、限购/领取标记、实际随机结果、实例和来源回执。
- Game EnqueueCheckpoint向Archive交接固定值载荷并保留原batch；Archive使用现有角色FIFO、公平工作池和PG容量。传输收到/排队不代表持久成功；保存途中接受的新变化留在后续前缀，一角色通常只保留一批在途。
- 保存适配器先检查原batch receipt，再核token/epoch/expected version；所有有关资产、版本和回执共用一个事务。子原语复用授权transaction，不能另开连接或自行commit。
- Archive Committed经IPC回投Game角色负责人，核batch/hash/owner/准确前缀，只推进保存基线、水位、实际PG版本及待存档投影确认；旧epoch/旧批ACK禁止修改新状态。同ID异hash拒绝，回执裁剪覆盖双向确认/重传窗口，不能将旧receipt缺失当新修改；详见分进程契约。
- CommitUnknown保留原ID和内容，先查原回执再判断重试；禁止换ID、重抽或直接撤销已使用依赖链。Conflict/OwnerLost隔离相关资产owner，Busy按既有规则释放工作者重排。
- 运行PG主线只在Archive收口为BusinessDatabase/BusinessConnection/BusinessTransaction及共池，所有Game业务PG读写经typed代理；PostgresDatabase可复用能力并入同一池/授权入口，不能在两个进程各启动一套业务池或在IPC失败时回退Game直连。
- 周期保存默认先沿用当前5秒候选；SQL执行、池/行锁等待及未知提交分别观测。长时间数据库故障可能扩大未保存窗口，不把5秒周期写成异常丢失的绝对上限。

严格链：Game ReserveDurableSlot → 捕获有关前序水位 → Archive保存前缀 → typed固定严格请求 → Archive公共PG事务 → 原操作Committed/Unknown回投 → Game公共状态投影 → 成功响应。
- 等待只暂停有关参与方的冲突资产流，不占场景、角色运行槽或连接读循环。
- 初期复用现有reserve/flush，随后删除隐式EnterTransaction在业务任意位置触发暂停/重载的行为；完成回投合并实际差量，不强制重载旧Profile覆盖实时状态。
- 已确定PG提交是严格事件的持久成功点。角色离场或socket断开后仍处理原回执，未发布只补投影，不能重做订单/扣款。
- 严格恢复身份不能只留内存：复用已有持久订单/DeliveryId、参与方与操作回执作为可枚举恢复根，记录固定结果和恢复/发布状态；提交后未发布的结果能在启动/接管时查询。若现有业务缺少这一结构，P1/P5明确字段/索引与显式升级方案后再迁入，不能凭一个临时CommandId宣布宕机防重完整。提交未发生的操作与已提交未发布分开处理，外部支付/退款仍使用真实外部订单身份。
- 商城权益、额度、订单与领取目标必须在其真实归属和同一事务中协调。跨角色/账号转移只预约实际参与者，以确定顺序取得授权，门外一个PG事务覆盖参与方和操作回执；两边各自异步保存不构成原子转移。
- 某严格业务若依赖付费来源/外部不可撤销结果，完整权益和关联领取记录必须持久确认。普通来源异步丢失不能撤销已经确认的付费权利；具体来源策略由同类能力注册，不能按物品ID临时例外。
- PG业务和商城若不是同一可授权连接/数据库，不能假设跨库事务可行；当次整类迁移先核当前目标，再明确已有权益领取交接，不在本阶段自行部署分布式事务。

## 8. 防重和原子性边界

| 边界 | 保证 | 不应宣称 |
| --- | --- | --- |
| 普通角色/场景接纳 | 整份状态与来源回执共同成功；同一内部操作只接纳一次 | 先扣物后另起任务补效果也算原子 |
| PG保存/严格业务 | 相关钱物/进度/限购/领取标记、版本和batch/订单receipt同事务 | 两个独立后台事务等于一个业务事务 |
| 随机/实例 | 原命令固定结果，拒绝不消费staged ID；保存重试复用结果 | 每次保存或版本重验重新抽取 |
| 网络输入 | 同一已接纳命令、服务器来源和完成回投不重复执行 | 无稳定客户端request ID时任意跨重连exactly-once |
| 网络输出 | 帧有序、旧连接代次拒绝、断线重建投影 | 发送入队成功等于客户端收到 |

当前普通购买/使用及商城购买没有通用稳定客户端操作号；商城目录Version不是request身份，DeliveryId用于领取而非购买请求。连续相同点击是独立请求，不能按参数或短时间窗口吞掉。复用死亡incarnation、drop claim、订单/DeliveryId、一次菜单资格和真实额度等自然防重键；服务器CommandId及持久OperationId仅证明同一内部命令/重试身份，不伪造客户端重试身份。商城跨重连购买不能宣称网络exactly-once，后续对应严格能力必须明确可证明的订单资格与实际原生响应链。

单次限购/任务领取标记与扣款、物品/奖励进入同一角色提案及批次；宕机回退应覆盖完整依赖链，不能只回退计数而保留物品。严格额度按账号/订单归属持久化。已确认来源缓存可有界裁剪，但不能删除尚未保存、在途、可能重试或仍可重新触发的真实防重根。

只在真正的接纳/PG提交后成功响应。容量满或未映射能力明确拒绝，不把排队/收到请求当作业务成功。

## 9. 连接输入与出站隔离

输入：
- ReceiveLoop保留每连接唯一RC4读取顺序，解码为不引用可变PacketReader的不可变命令，有界TrySubmit后继续读取；不得用无界Task.Run绕过串行问题。
- 登录/选人/认证阶段仍按生命周期握手顺序；没有有效角色/scene lease不得提前接纳玩法命令。异步初始化期间仅允许其协议明确支持的状态，不能把所有包直接并发派发。
- Socket取消可终止尚未接纳请求；已接纳内存操作、严格未知提交和保存批次归运行负责人，不随socket取消。
- 连接背压、命令满与超限只影响该连接/有关owner，保留其他角色和必要内部完成消息的运行机会。

输出：
- Presentation.Publish生成不可变PacketBatch，复用现有Inventory/Currency/Progress/Buff等编码器及已确认回包顺序；业务只提交发送资格，不await socket。
- 每观察者/连接由唯一投影负责人按共同提交的PublicationOrdinal及资产/场景先行依赖入队，保证跨批次顺序，不能由异步Publisher完成快慢决定先发v11还是v10。发送基线/库存通知游标只在整组有界入队成功后推进；缺失前序时有界等候或重建完整视图，不无限积压，也不重做业务。
- 每连接有界队列限制组数、字节数和最老年龄，独立单写者复用GameConnection的sendGate、RC4和写失败关闭规则；一个慢socket不能卡共享广播/业务循环。
- 可靠资产、初始化、生命周期帧不得悄悄丢弃。容量不足在接纳前尽可能预留；已提交后发送失败仅隔离/关闭该连接，重连重建投影，不撤回资产。
- 出站资格绑定ConnectionGeneration/SceneLease，推进RC4前再次检查。旧finally、旧回投不能清新会话；帧组内协议顺序不被优先级重排。
- 移动等可合并状态仅在原生协议和可重建依赖确认后启用；死亡、Spawn/Remove、Buff删除/添加、资产和订单回包不能随意合并。
- 低价值聊天继续现有每peer64排队+1在途、满/10秒过期丢弃；保持其与可靠业务帧的策略区别。
- 广播先取得接收者与不可变发布批次，再对每连接独立TryEnqueue；不在场景锁持接收者socket，不串行await全部接收者发送。

## 10. 统一生命周期与恢复

生命周期的加载/接管、租约、最终保存/释放均经Archive值载荷请求/完成。双端断链/独立重启、old Game在途批与新Game接管、租约过期及正常Archive最后停服的具体规则见[部署契约](game-archive-deployment-plan-20261014.md)；只停Archive不代表Game已完成最终保存。

统一角色状态机：Loading → Online → Quiescing → DrainAccepted → RetireSceneLease → ResolveDurable → FreezeFinal → SaveFinal → ReleaseOwner → Closed；失败单列DrainFailed/Quarantined。Scene使用Active/Draining/Faulted/Closed，连接只关联自身代次。

- 登录：公共角色加载/接管入口一次取得资产、负责人归属和恢复事实，场景进入完成后生成一致初始化视图。静态Catalog/运行配置在启动或门外加载，以不可变版本发布，不把首次文件/SQLite读取放在共享运行门内。
- 正常离线：停止该角色新资产接纳，DrainAccepted仅排空短内存接纳/共同提交，不等待慢PG或严格CommitUnknown才退休scene；捕获最终HP/位置/持久效果并退休准确lease。门外先解析严格原结果、安装已提交固定差量，再FreezeFinal最终资产前缀/准确版本并经Archive保存，仅等待本角色；需要时对退休实时状态应用公共健康/属性合并，不先冻结会被迟到严格结果改写的旧资产批次。全部有关确认后释放租约/订阅/计时器/游标。无法安全接纳的Prepare取消到明确未接纳状态，不悬挂scene退出。
- 快速重连：优先在共同生命周期内交接仍驻留的角色负责人，或等待明确排空；新ConnectionGeneration/SceneLease拒绝旧网络输出、旧场景发布和旧清理。存储ACK与严格结果按OwnerEpoch/OperationId/BatchId解析，复用同一负责人时必须承认旧socket期间已接纳操作的合法完成，不能用连接代次将其丢弃。旧资产epoch回执由原生命周期/持久恢复入口确认后协调重载，禁止直接写新owner。禁止另建资产写者并加载落后PG。
- 转图：保留角色资产负责人/序列，先预约目标场景容量，停止旧lease新输入并交接实时状态；唯一active incarnation在公共交接点切换，不让两个scene互相await。需要稳定位置时沿既有正常离线/交接策略保存。
- 停服：停止所有新接纳，公平并发处理每角色最终水位/HP/位置与未定严格回执，使用共同截止时间和逐角色结果；A慢保存不能耗尽所有B的排空机会。
- 超过截止时间不伪称保存成功，不强杀正在提交的SQL并当作未发生。未提交普通结果可能按用户授权丢失；严格未知结果保留稳定身份并在下次启动解析。
- 空闲且已保存角色可卸载；在途/未保存/待解析角色保留到明确生命周期决定。严格控制订阅、计时器、callback、source cache及快照引用的解除，失败owner不能永远无诊断驻留。

PG的WAL只覆盖已经交给PG的事务。内存中尚未保存的命令不会因此可恢复；本方案不新增普通玩法同步应用WAL，也不把旧死亡日志当全部资产恢复机制。依据：[PostgreSQL WAL说明](https://www.postgresql.org/docs/current/wal-intro.html)。

## 11. 有界容量、公平与初始预算

下表为实施/压测候选配置，不是已经达到的指标；统一放强类型运行策略和GM配置，禁止落在各业务函数中。既有有效PG配置不在本轮改写。

| 项目 | 初始候选/继承值 | 约束 |
| --- | --- | --- |
| 角色逻辑执行 | 先以4个逻辑分片候选；固定共享运行槽 | 分片不同于PG worker/物理线程；每角色公平运行，等待I/O返回槽 |
| 每角色命令邮箱 | 256条或1MiB；全局16384条或64MiB | 先达到任一预算即背压有关来源；队列与条目按真实保留内容计费 |
| 角色执行切片 | 至多16个短步骤或约1ms调度预算 | 非抢占计时不能中断已开始的算法；超重步骤必须提前拆分/转CPU池 |
| 场景执行 | 每场景唯一逻辑写入口；约2ms切片/1ms短提交目标 | 继承原技能/AI期限与phase，不通过改变宏/数值达标 |
| 重计算CPU池 | 2个起步，根据CPU和角色公平性测量调整 | count/bytes有界，不在role/scene gate内等待 |
| 资产保留量 | 继承总量131072条/32MiB、pending增长16384条/4MiB每角色上限 | 是保守估算，不是CLR实测；另拟全局512MiB总资产保留上限，覆盖当前/已保存基线/冻结/Prepare/回执，不预分配每角色上限 |
| 保存周期/队列 | 继承5秒候选、每角色固定批次与公平池 | SQL慢不按旧2秒/256次硬停；实际增长达到预算才限制有关资产 |
| PG容量 | Archive沿现有单目标共池、前后台/续租保留与共享借用 | Game无业务PG池；worker按已有容量推导，不按人数盲目增加连接 |
| 可靠发送 | 每连接256帧组或1MiB，最老2秒初始告警/隔离候选 | 初始化大视图需协议兼容分组和预算预留；不得拆坏原生帧或丢可靠结果 |

内部保存完成、提交释放、退场和错误解析保留独立容量/信号；不能让客户输入满队列后丢失唯一完成消息。ready通知按owner合并，实际操作/严格receipt保持身份，不把共同完成随意DropOldest。

Game IPC冻结/序列化/发送与Archive重组/排队另设有界公平预算及独立控制完成容量，详见部署契约。32MiB角色估算不是传输天然可用大小，最大合法提案须在接纳前具备可传/可存预算。一个大batch不垄断IPC，一次SQL不堵共享接收循环；双进程仍共享机器/PG资源，不因拆分宣布零互扰。

冷加载、Prepare及接纳之前均先预留容量，临时大提案取消/失败后释放；不能等最终Accept才发现Prepare已突破全局上限。全局总资产预算涵盖已加载/已保存驻留基线，不能按32MiB乘角色上限无限加载。场景、Catalog、发送缓冲另有可观察预算，资产512MiB并非整个进程堆大小上限。

容量到达时先拒绝/挂起尚未接纳的冲突资产操作，实时无依赖状态继续。全局CPU/内存/PG真实饱和会影响服务整体，需要可诊断限流；不得宣称任何规模都零互扰。内存预算是后续集中测量的候选，需要记录当前/保存基线/冻结/Prepare/出站缓冲的引用共享与真实CLR峰值。

采用Channels时明确有界策略、TryWrite准入和消费者调度；默认Wait也会造成等待，SingleReader本身不保证业务依赖排序或原子性。执行上下文关闭同步continuation内联，防止生产者顺手执行另一个负责人的工作。原语依据：[Microsoft Channels文档](https://learn.microsoft.com/en-us/dotnet/core/extensions/channels)。上述业务排序和共同提交是本项目设计，不是Channels自动提供的事务能力。

## 12. 公共约束与项目组织

拟定语义接口允许沿用现有稳定名称，禁止以“建立新架构”为由复制第二套算法、资产缓存或PG数据源：

| 拟定职责 | 复用/收口位置 | 本阶段后续改造方式 |
| --- | --- | --- |
| CharacterRuntime/Gateway/StateView | CharacterAssetCoordinator、ZoneSession资产视图及现有纯提案 | 旧Entry继续唯一资产状态；新运行壳调度它，Session变只读投影 |
| SceneRuntime/Gateway | SharedSceneInstance、SceneTickScheduler、ZoneSceneRuntime | 现有算法内收至执行入口，保留观察者游标/协议投影 |
| PreparedCommit/CommitAuthority | SceneMemoryProfileCommit、MemoryResources、Mutate能力 | typed一次性授权取代任意回调；公共依赖重验/短提交 |
| PersistenceService / Contracts / IPC facade | 现有值类型、BusinessDatabase事务、PostgresCharacterAssetPersistence、WorkPool | Game保留运行/冻结及完成处理；Archive内共池/同事务，存储callback改值回投，旧接口仅作有标识过渡适配 |
| CommandRouter/Output/ProtocolAdapter | LocalServer、ZoneSession handler、GameConnection、各Publisher | 传输与业务移出同一await链；保留原生帧编码 |
| LifecycleCoordinator | 现有Attach/Detach、HP退休保存、World/Zone compare-remove | 按角色和场景身份统一交接/排空 |

后续可将Game运行协调逐步置于src/server/Impact.Server/Runtime/下，Domain保留纯算法，Hosting/Protocol保留连接与编码；从现有值类型提取共同Contracts，另建拟定Impact.PersistenceHost存档宿主复用存储适配。本轮不创建工程/目录或搬文件；先稳定职责/API，不以目录或PID分开代替边界实现。

将现有MemoryBoundary/BusinessDatabase guard扩展到公共执行上下文：role/scene/commit段禁止数据库、文件和网络I/O，禁止等待别的owner、未授权状态写及接纳后业务callback。静态检查覆盖新增入口与旧绕行，运行断言记录违规CommandKind/owner/trace；regex检查不是并发正确性证明。

双进程完成条件增加Game无业务PG凭据/连接工厂，登录/加载/商城/配置读取/GM及离线持久操作也按真实归属经公共代理；Archive禁止修改在线角色/scene或运行随机Planner。只读静态SQLite允许在启动/门外按现有Catalog规则访问。不得把delegate/transaction对象塞入IPC载荷，或让存档反向同步等待场景。

模块仍按业务职责维护资格和算法。新业务只登记同类CommandDescriptor、纯Planner与公共状态结果；不新增IsMemoryX、消息级Flush例外、局部PG池、单物品成功白名单或独立ExitSave。持续消耗/延迟事件通过公共时序及真实source驱动，不另写每功能计时持久化循环。

## 13. 分阶段实施与完成条件

每阶段交付公共机制及整类接入清单；保留他人在途有效改动。迁移单位为修改入口/状态归属，不为每物品/技能创建补丁。**P0文档已完成；P1/P2首批契约、调度和公共资产桥接已实现部分源码，各阶段收口条件尚未全部达到。**

| 阶段 | 工作包 | 收口条件 |
| --- | --- | --- |
| P0 本轮方案 | 四层权威、命令/身份/顺序、共同提交、保存/发送与生命周期；复用及待测清单 | 文档一致、引用可用；不宣称运行问题已解决 |
| P1 公共契约与观测 | Command/Receipt与共享typed Contracts、双进程/owner身份、规范hash/裁剪/严格恢复根、统一StateView、guard与IPC阶段观测 | 直接修改者和全部运行PG消费者有清单；无第二权威，协议/schema协商及身份/成功点明确 |
| P2 角色统一执行 | 有界公平邮箱、ready调度、外部完成回投与最小一次性角色提交授权；Zone/World/GM/场景奖励/保存来源统一接纳 | 全部角色写授权/接纳入口纳管；等待不占分片运行槽；旧scene callback经有标识的授权bridge过渡，未迁移SQL有明确隔离适配标识，不伪装纯命令 |
| P3 场景与共同提交 | 单场景写入口、只读快照、typed Prepare/CommitAuthority、重计算迁出；掉落/属性/资源共同提交 | 外部读取不推进世界；无scene gate内长算法/SQL/发包；正确依赖版本和原子接纳 |
| P4 连接收口 | 接收只解码/提交、每连接有界出站、公共发布；初始化/菜单/退出的协议顺序适配 | LocalServer不await玩法完成才读下一包；Session不持运行门等socket；旧RC4和帧因果不变 |
| P5 存储与生命周期 | Archive宿主/Game异步IPC facade、Archive共池/事务及fair pool、必要显式结构升级、strict pending、断链/重启/接管/最终排空 | 无Game PG绕行或在线HP SQL；删除隐式业务Flush/旧Profile重载；Committed/Unknown和两进程启动停服顺序准确 |
| P6 存量类别整体收口 | 背包/购买/强化/任务/道具/装备/职业与点数及登录/配置/GM等全部运行PG消费者整类纳管 | 无消息级锁/保存白名单；兼容SQL只在Archive授权执行，双进程统一启用且无本地PG fallback；未映射能力仍拒绝 |
| P7 用户安排的集中验收 | 同图/分图100人、慢PG/慢socket/重计算/提交未知/退出恢复、真实客户端 | 按实际数据判断隔离/容量/玩法，不能用编译或旧测试记录宣布本方案验收 |

P2/P3是P4玩法流水化的依赖；尚未纳管的旧handler不得直接并发执行。P5可与P3/P4按公共接口实现交错推进，但严格顺序、归属和旧入口原子性在整个过渡期必须有效。同一业务类别在任一角色代次只有一个激活写路径，开关/迁移由公共路由管理，失败不回退任意旧SQL。

P2纳管的是所有写授权/接纳，不宣布旧业务全已流水化。旧scene bridge只能即时取得公共一次性角色授权并执行现有受保护短提交；取不到时释放全部门并挂起/明确拒绝有关动作，绝不在scene gate内同步等待角色邮箱。P3再将整类bridge收成typed Prepare/Commit并移出重计算，随后P4放开连接接收流水线。

首个实现工作包固定为P1—P2的公共命令契约、状态视图和角色公平调度；随后接场景typed提交与连接流水化。普通玩法已内存化的成果直接接管，禁止再重写已支持物品/宏算法。

双进程启用须等有关Contracts/receipt/归属结构、存档宿主和全部运行PG调用完成公共纳管；过渡的本地适配必须明确标识且保留有效保护，不能按每功能另接一条远端保存或故障回退本地SQL。P1先定跨进程契约，P5/P6统一收口后才称完成实时/存档分开部署。

不安排数据库重迁、全量备份、每阶段全量回归或额外隔离schema。新增结构仅在确有缺失receipt/归属约束时明确设计/显式升级；现有版本/防重触发保护在所有写入口纳管前保留。

## 14. 观测与集中验收清单

每条操作携TraceId、CommandKind、Account/Character、owner epoch、scene key、command/asset/scene sequence及batch/自然来源ID。分别计时：解码/路由、角色排队、场景排队、Prepare CPU、依赖重验/提交、PG池等待、SQL/锁/commit、发布排队、socket写入。拒绝、正常CD、未知能力、故障、超限与提交未知分类统计，不以总handler_ms推断全是PG慢。

补充双端BuildId/hash、Game/ArchiveInstance、契约/schema/Catalog版本、载荷hash、IPC冻结/序列化/传输/重组/排队与Committed确认阶段。分进程故障、重复/异内容载荷、ACK/Confirm丢失、归属续租和双端恢复清单见部署契约，集中测试同时记录两进程与全机资源。

保存观察：待保存量/字节/最老年龄、冻结批次/水位、每角色队首、PG前后台借用、renew Busy/OwnerLost、重试、strict pending年龄；运行观察：role/scene队列与CPU、共同提交重验失败原因、慢连接、停服逐角色结果和内存引用回收。

验收目标仅为初始预算：正常开发网络下纯内存业务p95≤10ms、p99≤30ms，客户端请求至服务端结果可观测p95≤100ms、p99≤250ms；保存正常时年龄p95≤10秒。协议既定施法、CD、动画和业务资格等待单列，不为达标修改游戏时间。先跑现有测试基线对应范围，测量后调整预算，不能声称已有达标结果。

用户集中测试时执行：
1. 10/50/100角色，同一场景和分布10场景；100人混合移动/战斗、喝药、购买、换装、强化、任务、开箱、退出。增加有记录的持续负载和突发连续20次购买，保留完整Login/World票据链覆盖。
2. A行锁/慢PG/未知提交，B无关角色继续；同连接严格商城pending时移动/无耗材技能仍接纳，真实耗材不会越过资产槽。正常CD/余额不足拒绝不混入性能失败。
3. A最大合法开箱/属性重建CPU，B同图和异图的响应、scene Tick迟延与队列有界性；满包中途拒绝不留钱物/CD/随机局部结果。
4. 慢socket、队列满、广播和RC4写失败；只隔离有关连接，可靠结果不重做，其他连接与场景继续。
5. 保存期间连续变化、迟到ACK、owner切换、CommitUnknown/receipt先于version检查、旧批次和重连输出；无旧Profile覆盖实时HP/Buff/Fury。
6. 同目标两角色工具/拾取竞争、drop过期、死亡与任务来源重复、限购一次/领取标记、随机/强化retry，联合接纳与恢复边界完整。
7. 换装与受伤/死亡交错、Buff到期/来源离场、角色转图/快速重连；依赖revision真实且不因无关移动无限重算。
8. 普通资产异常退出按完整依赖链回退；严格已确认权益不能丢失/重复；正常离线和停服最终HP/位置/资产保存，同role必要等待不拉上其他role。
9. owner/scene Faulted、全局预算与内部完成容量、持续PG失败、公平停服截止与迟到提交；失败不伪报正常成功。
10. 长时反复登录/退出、订阅/计时器/source缓存/不可变快照回收、GC/分配峰值与实际队列字节；验证内存泄漏与容量，不能仅凭有界常量断言无泄漏。

[2026-10-13集中测试](../validation/concentrated-mmo-regression-20261013.md)的百人混合压力当时未通过，后续源码修改未重跑该全量结果。本页不改旧通过/失败统计；后续只在实际执行后追加新报告与对应构建身份。

## 15. 本轮记录、依据和执行边界

方案制定阶段只读审查角色/场景/连接/持久化源码及既有方案，完成本方案与项目文档入口；该阶段未修改业务代码或运行状态，仅做文档轻量检查。随后用户授权“开始改造”，新增工程/契约/调度及公共资产授权，生产工程编译和修改文件检查结果见[首批实施记录](../implementation/services/mmo-foundation-first-batch-20261014.md)，不得与方案阶段或历史回归结果混为一批。

同日追加部署记录：实时Game与Archive分进程、角色/scene同Game、固定批次/hash/回执裁剪、strict恢复根、租约/断链/独立重启与Archive最后停服边界。已明确仅Archive业务PG访问，所有更新仍为文档方案；工程、配置、DDL及运行状态未变。

源码结论是当前已确认存在的机制/结构；公共接口、队列数值、SLO与迁移完成条件为设计决定/候选；顺序、共同原子性、防重、延迟、异常恢复和百人容量仍待集中验证。

公共原语已核对官方资料：Channels只提供可配置传递/背压，本项目另外定义排序/原子提交；PG乐观版本与后台保存不消除行锁，锁等待必须隔离到有关持久化操作，见[PostgreSQL锁说明](https://www.postgresql.org/docs/current/explicit-locking.html)。Context7检索未获得匹配的.NET官方库条目，改以Microsoft官方Channels页面复核，不引用返回的不相关库作为证据。

后续实施沿[开发期推进与集中测试及部署约定](../snapshots/20261016/project/server-reference-policy.md)：只做必要增量编译和修改生产文件的轻量检查，测试留待用户集中安排；实际故障仅做必要最小复现。运行更新另按已授权部署流程记录。本方案没有额外启动实现、集中测试或部署。
