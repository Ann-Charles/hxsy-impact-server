# 百人单服：Game / Archive 分进程部署边界

> 历史方案：2026-10-14已退出当前实施约定，保留原设计与阶段记录。当前架构统一以 [Gateway/Login/Game/Map/Archive五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，参考对象为 [AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)。下文旧部署边界、阶段参数及“未实现”描述仅表示记录当时状态，不能作为当前命令或验收结论。

**后续选型已替换（2026-10-14）**：用户改为 Gateway、Login、Game、Map、Archive 五服务独立部署，本轮只定方案、实施另行安排，见[最新五服务契约](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)。本页的两宿主与角色/场景同 Game 内容保留为历史选型/迁移期参考；Archive 的固定批次、PG 共池事务、Committed/Unknown、归属/恢复与最后停服规则继续复用。源码已有后续[PG执行](../implementation/services/archive-pg-execution-20261014.md)和[IPC接入](../implementation/services/mmo-archive-ipc-client-20261014.md)，下文最初“仅握手”状态只代表当时阶段，不代表最新源码或实际部署。

日期：2026-10-14。状态：**部署契约已记录，共享协议和独立Archive宿主基础已落源码；运行PG职责尚未迁入，双进程切换/部署尚未完成。** 实施状态见[首批记录](../implementation/services/mmo-foundation-first-batch-20261014.md)。

同日[角色/场景/连接接线](../implementation/services/mmo-entry-scene-connection-20261014.md)推进Game侧公共运行边界；Archive依旧仅Handshake/Health，不执行PG。该源码批次没有迁库、启用双进程、更新本机配置或部署，后续仍按本契约统一PG消费者及恢复路径。

用户决定：实时游戏与存档分开部署；角色和场景保留在同一游戏进程；复用现有成果，保留顺序、原子性和防重，先记录清楚再改。本页是[底层架构主方案](mmo-foundation-architecture-plan-20261014.md)的部署契约，取代其初稿中“全部在单进程”的部署选型，不改变角色/场景内存共同提交和普通/严格保存分级。

## 1. 进程和部署决定

两个独立的 C#/.NET 8 可执行宿主、运行副本、PID、启动/停止/健康状态与版本记录：

| 进程 | 包含职责 | 对数据库和另一进程的边界 |
| --- | --- | --- |
| Game（延续Impact.Server宿主） | 玩家连接/协议、角色负责人、场景/AI/战斗、普通资产算法、共同短提交、实时HP/Buff、发布与客户端发送 | 只读静态Impact Catalog继续在启动/门外加载；所有业务PG读写经Archive契约，不拥有业务PG连接池/凭据，不让Archive等待进入scene/role |
| Archive（拟定Impact.PersistenceHost宿主） | 登录/角色加载等持久读取、固定批次保存、严格事务、ID段、租约、订单/回执恢复、业务配置存储和最终保存 | 持有当前PG目标的唯一受控池/事务入口；只保存固定结果，不运行游戏循环/随机Planner，不维护第二份在线资产或地面掉落权威 |

- 默认同机两个独立进程起步；“单服”不等于单进程或两台机器。进程协议不依赖共享内存，以后跨机部署须明确端点/访问配置并另记录，不在本轮开放局域网端口。
- PostgreSQL、只读静态库、现有schema与业务分类保留；不增加MQ、另一业务数据库、分布式事务或整套V15进程。GM/登录器等现有辅助程序不算这两个核心进程，所有运行资产修改仍调用共同角色入口，持久管理动作经Archive授权接口。
- 拟定代码组织：可序列化交接类型从现有值类型提取至共享Contracts边界；Archive宿主复用PG适配/工作池，Game使用IPC facade。本轮未创建工程、移动代码、修改配置或进程。
- 配置只在忽略的work/runtime本机文件保存。Archive保存PG连接配置及schema选择；Game只持ArchiveEndpoint、协商版本和本机服务认证引用。源码不写凭据/端口，config仅放无秘密模板。
- 启动/状态/停服任务未来统一维护在Taskfile及既有服务管理脚本，不能按每个功能另写部署脚本。独立部署表示可独立发布/重启；双端协议和schema兼容必须握手检查。

~~~mermaid
flowchart LR
    subgraph Game["Game：游戏进程"]
        Net["客户端连接／命令路由"] --> Role["唯一角色资产负责人"]
        Net --> Scene["场景／实时战斗"]
        Role --> Commit["同进程共同短提交"]
        Scene --> Commit
        Commit --> Pub["公共状态发布／客户端发送"]
        Role --> Frozen["冻结批次／保存水位"]
        Frozen --> Client["有界IPC客户端／控制与数据通道"]
        Client --> Done["完成回投／仅确认保存前缀"]
        Done --> Role
    end
    subgraph Archive["Archive：存档进程"]
        Server["协商／DTO验证／归属与去重"] --> Fair["每角色FIFO／公平工作池"]
        Fair --> Pool["单数据库目标共池／授权事务"]
        Pool --> Receipt["持久回执／实际版本与水位"]
    end
    Client -->|"固定batch／typed严格请求"| Server
    Receipt -->|"Committed／Unknown／租约与恢复结果"| Client
    Pool --> PG[("现有PostgreSQL")]
~~~

角色和场景的原子接纳仍由Game内的CommitAuthority完成；PG事务原子性由Archive完成。IPC不提供“两个进程加PG瞬时一起提交”的保证，也不作为客户端成功点。

## 2. 状态归属和可复用成果

Game保留CharacterAssetCoordinator.Entry的最新Inventory/Profile/Recovery/Quests/Appearance、LocalSequence/PersistedSequence、固定Before/After和待确认批次，以及SharedSceneInstance和GroundTreasureProjection。保存基线仅确认已保存前缀，不把Archive返回的旧完整Profile覆盖正在运行的角色。

Archive可以持有不可变请求、重组缓冲、每owner排队/执行元数据及已提交回执的受限缓存；这些不是可修改的第二份在线角色权威，不独立推演消费、随机、伤害、任务或Buff时间。冷加载返回一次性DTO；不得借“缓存角色”形成第二写者。

| 现有成果 | Game侧保留 | Archive侧复用/适配 |
| --- | --- | --- |
| CharacterAssetBatch/ICharacterAssetPersistence | 原子内存提案、固定批次、稳定随机/实例和双水位 | 接口改成异步值载荷请求/完成，不传运行对象 |
| CharacterPersistenceWorkPool | 不再阻塞Game；IPC发送也按owner公平 | 复用角色FIFO、忙时归还worker、重试期限和容量 |
| PostgresCharacterAssetPersistence/BusinessDatabase | 禁止直接构造PG执行器，使用IPC facade | 沿原公共事务应用固定批次，receipt先于expected version核验 |
| PostgresConnectionPool | 无业务PG池；不因一个角色保存慢挂起其他运行槽 | 按当前数据库目标共用池，前后台/续租容量与共享借用保留 |
| SceneMemoryProfileCommit/Mutate/公共Planner | 同Game角色+场景原子接纳，存储重试不重做业务 | 不重新运行这些Planner或重新抽取结果 |
| GroundTreasureProjection.AcknowledgePending等 | 根据准确batch Committed回投确认待保存标记 | 移除PG adapter对在线Game投影的本地callback |
| HP退休/位置/持久效果最终捕获 | 先准确退休scene lease，生成最终冻结结果 | 仅在退出/停服请求中保存最终HP及相关水位 |
| Strict订单/额度/DeliveryId、owner/epoch/version | 有关参与者pending槽、真实资格及提交后状态投影 | 同一PG事务、持久恢复根、未知提交解析与防重 |

当前源码仍把Game运行与PG适配放在同一进程，现有Save也直接AcknowledgePending；本表是后续拆分目标，不是完成声明。库内现有批次回执还没有跨进程规范载荷hash，也未按双端稳定确认/重传水位裁剪，必须一起补齐后才开启远端保存主路径。

## 3. IPC传输和握手

选用异步TCP、长度前缀帧及版本化typed值载荷，默认loopback，复用现有.NET网络与System.Text.Json能力；不引入外置broker或把游戏RC4帧当内部存档协议。

- 协商信息：ContractVersion/支持命令类型、GameBuild/ArchiveBuild标识、GameInstanceId、ArchiveInstanceId、transport session、运行schema修订、必要Catalog/资源索引hash及策略版本。
- GameInstanceId标识一次Game运行，ArchiveInstanceId标识一次Archive运行；重连生成新transport session。它们不替代角色OwnerToken/OwnerEpoch、稳定BatchId/OperationId或资产序号。
- 服务认证使用忽略配置中的本机认证材料，绑定允许的Game实例和服务命令范围；服务端验证身份及字段，不能让收到的任意account/schema/SQL直接执行。默认仅loopback监听。
- 握手不兼容时不接纳修改；Game报告ArchiveNotReady并暂停需要加载/严格确认的入口，不回退本机PG或旧SQL。
- 控制与数据使用独立逻辑容量、默认独立TCP会话。控制包含Hello/心跳/健康、租约、receipt解析、owner接管/释放和最终水位确认；数据包含Load/ID段、SaveBatch和typed严格请求。
- 控制RPC仅有界查询/状态转换，不在控制读循环等待PG或全体保存；若需要排空，返回operation ticket，再通过完成消息/有界查询取得结果。业务完整载荷不会阻断续租/回执。
- 读循环只校验帧长度/格式并有界准入，执行转交Archive公平工作池；单连接单写、每角色传输轮转、完成消息优先保留容量。禁止把SQL等待或长反序列化放进所有角色共用的接收循环。

拟定PersistenceEnvelope包含：ContractVersion、MessageKind、CorrelationId、GameInstanceId、transport session、owner身份、BatchId/OperationId、ExpectedAssetVersion、序号范围、PayloadSchemaVersion、CanonicalPayloadHash与值载荷。跨进程禁止传Func/Action/Task、BusinessConnection/BusinessTransaction、AsyncLocal/scope、Scene对象、角色可变引用或运行CommitCapability。

CanonicalPayloadHash使用版本化规范序列化与SHA-256，覆盖命令种类、固定Game/owner身份、前序/期望版本、完整固定变化、来源根、随机/实例结果及语义版本。字典稳定排序，数值/时间/枚举/二进制编码确定；不包括CorrelationId、ArchiveInstanceId、重连session、尝试计数、压缩和分帧等传输易变字段。重连后的同批重发必须保持语义hash不变。

原请求生产者与恢复者身份分开：新Game解析旧严格root时保留原ProducerGameInstanceId、OwnerEpoch、OperationId/BatchId及原hash，另传经过授权的RecoveryGameInstanceId/transport身份。不能将原生产者改成新Game后仍称同hash请求，也不能凭旧Game字符串允许未经接管的任意服务执行。

大载荷可分帧，继承同一BatchId和总hash；重组条数/字节/年龄均受控。完整载荷校验后才开一次PG事务，不能每帧提交。涉及接受前容量预留，不能已经原子接纳后才发现消息大小永远无法保存。

## 4. 普通保存请求、回执和顺序

Game：FreezeCheckpoint → 保留原batch/值/hash → 有界SubmitSave → 收完成结果 → 核身份/hash/前缀 → 推进准确保存基线/水位。保存期间新内存变化继续留在下一批；通常一角色一个固定在途批次，沿现有机制合并后续状态。

Archive：校验/排队 → 每owner FIFO → 原receipt解析 → owner/epoch/version和真实约束 → 授权事务内应用固定batch → 写receipt/实际PG版本 → Commit → Committed回投。

| 回执 | 含义 | Game允许采取的动作 |
| --- | --- | --- |
| Received/Queued | 载荷已收或进入Archive内存队列 | 仅记录传输进度，不能删原batch、推进PersistedSequence或称已持久化 |
| Processing/Busy | 原请求仍在处理，或本次受限重排 | 保留原身份；不再产生新语义请求，不占Game运行槽 |
| Committed | 原事务确定提交或找到同hash已提交receipt | 仅确认对应前缀、实际PG版本和原来源，不重做消费/随机/奖励 |
| NotStarted/RejectedBeforeExecution | 请求未进入修改事务或预检失败且确定没有修改 | 加载/未接纳操作可拒绝；已接纳普通batch须保留并走有关owner故障处理，不伪称从未执行业务 |
| CommitUnknown | 事务提交结果暂不确定 | 原ID/hash查询receipt，禁止换ID或重新规划 |
| OwnerLost/Conflict/Incompatible | 归属/版本/内容/协议无法接受 | 隔离有关资产流并诊断，不强制覆盖，不影响无关角色 |

Committed至少包含Contract/Payload版本、Game/owner身份、BatchId、CanonicalPayloadHash、LastSequence、实际AssetVersion、结果状态。游戏连接代次不决定存储完成合法性。旧socket期间同owner已接纳结果仍需确认；旧owner/旧scene结果不能直接应用新运行状态，应由生命周期/恢复入口解析。

RPC超时只表示没拿到确定结果；不能把NotFound立刻解释为原事务不会提交。Archive先查当前在途登记/PG状态，在旧执行仍可能提交时返回Processing/Unknown并有界解析；普通重复同batch不并发重复执行。同ID异hash拒绝，已提交同hashreceipt在expected version检查前返回；并发恢复发生版本冲突时也先解析原receipt，不能将已提交原请求误判成需要强制回滚的角色故障。

Archive重启后的在途登记可能已丢失，单次SELECT的NotFound仍不授权重放或新接管。正式Resolve/Resume/重试/接管按原参与者OwnerKey顺序，取得与原修改相同的公共数据库归属锁/事务授权，在该串行点重新核receipt、owner、version及已处理前缀；锁Busy仍返回Unknown/有界重排，不持其他owner锁无限等待，也不新增全服大锁。确认原事务不会再产生提交后，才判定未开始/未提交或安全接管。

“收到”“排队”“保存到Archive内存”都不是客户端严格成功或正常退出保存成功。普通业务客户端成功点仍是Game完整内存接纳，严格成功点仍是PG确定提交。

## 5. 回执结构、裁剪与严格恢复根

复用character_asset_state及character_asset_batches；不新增第二套资产数据库。后续P1/P5需明确显式迁移，至少增加或收口：

| 语义字段/记录 | 用途 |
| --- | --- |
| game_instance_id、request_kind、payload_schema_version、payload_sha256 | 绑定固定请求来源、语义版本与内容；同ID异内容可定位拒绝 |
| first_sequence/last_sequence、result_asset_version | 前序与已保存前缀；PG版本仍为单调冲突标记，不当操作计数 |
| owner确认水位/回执保留边界 | 证明Game已应用哪些Committed；Archive据此安全裁剪 |
| 严格operation_id、source_identity/fingerprint、participants、固定结果与recovery/publication状态 | 枚举未解析/待投影的严格根，进程退出后仍可确认原结果 |

字段名在实现阶段核现有表/原语后定稿；本轮不执行DDL。迁移、注释、DTO、保存/解析和裁剪消费者同批更新，不只在传输层增加一份hash。

现有Save按最近序号少量保留回执，未绑定Game的稳定确认及IPC重传窗口。目标规则：
- Game只有应用Committed到自身保存基线后才发ConfirmReceipt；该确认独立于客户端ACK。确认丢失可重发原确认。
- 未确认/提交未知/仍可重试、严格恢复/交接所需receipt不能裁剪；参与方及owner换代仍保留可判定的拒绝/恢复边界。
- 裁剪过的旧前缀必须按保留的epoch/确认水位返回已处理/过期且禁止重放修改；不能把receipt缺失当新batch运行。
- 对需要返回原完整严格结果的请求，必须保留相应结果根到其业务恢复窗口结束；不能仅靠普通前缀水位伪造订单结果。
- receipt预算受控，但达到容量时限流有关新准入、归档满足条件的历史，而非删除仍需要的防重证据。

商城/充值/共享资产使用稳定OperationId和自然订单/额度/DeliveryId来源；提交变化与恢复根在Archive的一次事务内完成。尚无可发现恢复根的能力先明确结构再迁入，不把内存CommandId当宕机保证。目录Version不是购买request ID，内部ID不使跨重连两个同参购买自动成为同一用户意图。

## 6. 严格事务和值载荷接口

Game先预留实际参与方的资产pending槽，捕获并保存需要的前序水位，生成固定DurableProposalDTO：OperationKind、OperationId/hash、自然来源、参与者owner/epoch/expected version、已准备变化和必要持久资格条件。

Archive按白名单typed操作适配现有公共Store/事务原语：
- 只执行归属、前序、版本、余额/额度/领取等持久条件重验与固定结果应用，不接收任意SQL、任意schema或可执行代码。
- 共用授权BusinessConnection/BusinessTransaction，一次事务覆盖所有相关变化与回执；Func/事务对象只在Archive内部使用。
- 业务随机、装备品质、伤害、任务奖励结果在Game原命令固定；Archive重试不得再次计算结果。静态条件重验如需Catalog，使用同hash只读资源版本，不能创造另一套游戏定义。
- Archive返回CommittedDurable/Rejected/Unknown及固定结果；Game通过公共完成/投影入口安装已持久确认差量，不覆盖等待期间的HP/Buff/移动状态。
- 只暂停冲突资产流，无依赖实时动作继续；跨角色共同资产事务只协调实际参与方，不让一个订单占全场景。
- 订单确认后客户端发送失败只重建当前投影或返回原结果，不重复扣款；中断socket/IPC不取消已发起或已提交的严格恢复流程。

数据库读也使用typed接口：Authenticate/CharacterLoad/ResumeOwner/ReserveIds/ReadDurableReceipt/ReadRuntimeConfiguration等。Game不能用“只是SELECT”直接连PG；只读列表优先使用已加载不可变视图，不将每个客户端查询转成Archive往返。

## 7. 租约、身份和双端独立重启

OwnerToken/OwnerEpoch属于Game的角色负责人，Archive只是受授权存储执行者。Game注册/心跳与每角色归属共同决定Archive续租资格；Game消失不能无限续租，Archive重启也不能自动新建角色owner。

GameInstanceId、ArchiveInstanceId/transport session、角色OwnerEpoch、PG AssetVersion和AssetSequence分别表示进程、链路、运行归属、存储冲突与逻辑前缀。不得互相替代。租约有效期在Game以可信返回期限/本地单调计时保守判断；过期或失去归属证明时暂停有关资产接纳，不靠系统时钟跳变无限放行。

| 故障 | Game/Archive行为 | 恢复条件 |
| --- | --- | --- |
| Archive断链/重启，Game仍活 | Game保留冻结batch、hash、未定严格root；普通内存操作仅在预算/owner有效期内继续，严格不提前成功 | 握手后先ResolveReceipt，再同ID/同hash重发或承认原提交；ResumeOwner核归属/epoch/version和未定原请求，不Load旧PG覆盖Game新内存 |
| Game异常结束，Archive仍活 | Archive可完成已交接合法旧epoch固定批，不无限续旧Game租约；未交接普通变化可能丢失 | 新Game由接管入口先解析/排空或fence旧在途批/严格根，再取得新epoch和加载确定前缀；不与旧请求双写 |
| 两进程都异常结束/断电 | 恢复PG已提交前缀和可枚举严格root；未提交普通前缀及依赖链允许回退 | 不能把Archive Received当断电保证，不重新授予已确认权益 |
| Game恢复但owner已被另一负责人接管 | 拒绝旧写/旧租约，记录有关角色冲突 | 经共同生命周期重新加载/交接；禁止强制覆盖或复用旧capability |
| 仅停Archive而Game继续 | Game进入ArchiveDegraded，保留有关挂起/预算和明确状态 | 不宣称最终保存完成；恢复沿原批/原root解析，而非回退Game直连PG |

Archive自身队列是有界内存队列，不是持久MQ。PG WAL只保护已经提交给PG的事务；5秒只是正常合并周期，Archive故障时未保存窗口可能更长。原用户允许的近期损失以最后确定PG提交前缀之后的完整普通结果/依赖链为准，不承诺绝对5秒丢失上限，不增加普通玩法同步应用WAL。

## 8. 公平、预算和隔离

- Game普通内存接纳、冻结/序列化、IPC发送、Archive接收/重组/排队、PG执行、结果/confirm各自有阶段指标与有界预算。
- 复用Archive的每ownerFIFO、公平ready队列、PG共享池和续租SKIP LOCKED；原有worker根据PG容量推导，不因进程分开就按人数新建连接。
- Game IPC对每角色合并固定待保存前缀，每角色通常一个在途batch；传输按角色轮转。一个大批不连续霸占数据发送，一个角色锁忙不占工作者等待其他角色。
- 初始候选：普通帧上限1MiB、一个逻辑batch载荷上限32MiB，超帧分块但仍是一份原子请求。总重组/发送字节、在途数、队列年龄和控制容量由强类型配置维护，候选值须集中测量；最大合法提案在接纳前验证可传输/可保存。
- 序列化/重发副本计入Game总资产/暂存预算，反序列化/重组/工作项计入Archive预算。原512MiB是Game总资产候选，并非两进程分别无限再复制512MiB；另拟Archive交接暂存128MiB起步，PG驱动/其他缓存独立观测，全机实际峰值集中验证。
- ACK、receipt解析、续租、释放及严格结果独立预留容量；数据排队满不能丢失唯一完成消息。续租不能被一个角色Save FIFO头无限卡住，沿现有控制工作类处理，写版本不因此绕过归属。
- 不在Game role/scene gate内同步等待IPC、序列化大批、SQL或网络；Archive业务线程不反向调用Game等待场景资格。Archive实际行为不需要返回“再查一次实时HP”才能完成固定保存。
- 双进程提供调度/故障边界，但仍共享同机CPU/内存/磁盘和PG。不能仅凭PID分开就宣称百人吞吐/延迟达标。

## 9. 冷启动、正常离线、停服与版本更新

冷启动：
1. 显式结构升级由现有PG工具在确有未应用迁移时执行；不由Game每次启动自动全迁移。
2. 先启动Archive，加载本机目标/池，校验schema与receipt结构/协议支持，解析需要恢复的持久根；Ready不等于所有业务都已完成。
3. 启动Game，协商双端构建/契约/schema/Catalog版本，注册Game实例；通过Archive加载/接管角色，再入场景及原生初始化。
4. 确认现有游戏端口/health和Archive健康、链路/兼容状态；Game仅在需要的持久准备完成后开放相关认证/角色入口，不能仅靠进程存在称已就绪。

正常离线：Game关闭有关新准入、完成短内存步骤，捕获最新HP/位置/持久效果并退休准确scene lease；门外解析该角色未定严格原请求并安装已提交固定资产差量，再FreezeFinal最终资产前缀与准确expected version，由Archive保存。严格完成涉及永久属性时，对已退休的最终HP/效果使用公共合并规则，不重开scene或覆盖成旧HP；全部有关Committed应用/确认后才释放owner。未定严格结果不能让scene迟迟不退休，也不能把它尚未安装时的旧Before/After当最终保存。A离线不能加入其他B的屏障。

正常停服：Game停止新接纳/逐角色退休scene并捕获最终实时状态 → Archive公平解析已发起严格结果，Game安装固定差量 → FreezeFinal各角色准确资产前缀 → Archive公平保存并返回逐ownerDurableComplete/失败/Unknown → 确认并释放owner → Game关闭 → Archive最后关闭池/退出。排空控制不能堵控制读循环，应走operation ticket/完成状态。共同截止下失败/未知逐项记录，不提前假定正在执行SQL已回滚，不伪称正常保存完成；最终资产冻结不能越过未解析的严格槽。

更新复用既有“必要增量编译→停服→完整构建及依赖复制→启动→端口/健康确认”流程，并区分两个宿主的最新完整构建与hash；不因两个进程重复编译同一共享产物/重复跑测试。
- Game更新走其角色最终保存/退出边界，Archive可保持运行处理原回执；不能用Game重启替代严格解析。
- Archive独立更新时先关闭新存储数据准入，确认/记录在途事务，Game明确进入Degraded；重启后先协商/解析原receipt再恢复。协议兼容的独立重启可用，但本阶段不承诺滚动无感。
- 破坏契约/schema兼容的更新共同停准入并按显式升级顺序部署，不让一端按新结构另一端仍写旧结构。
- Archive先启/Game后启、Game先收尾/Archive后停成为管理脚本的公共顺序；不能按物品功能创建附属进程或对Archive故障调用exit整服模仿旧端。

## 10. 整体收口与实施阶段

承接主方案P0—P7，不拆成逐物品补丁：

| 工作包 | 必须完成 |
| --- | --- |
| P0本轮补充 | 两进程/配置/状态归属、IPC/回执/恢复/停服契约与项目入口 |
| P1公共契约 | typed Contracts、语义hash、操作/完成状态、双实例/owner身份、严格root与回执裁剪结构、跨进程指标/guard |
| P2/P3运行边界 | Game统一角色执行、场景共同短提交和只读状态；固定结果冻结，不依赖本地PG执行器callback |
| P4连接边界 | 玩家接收/发布/发送流水化；IPC收到与客户端成功、PG完成不混为一谈 |
| P5存档宿主和生命周期 | Archive进程、受控共池/事务、公平工作池、IPC facade、租约/重启/接管/最终保存、显式必要结构升级 |
| P6全部PG入口收口 | 登录/角色创建加载、普通保存、商城/订单、共享资产、配置/GM/离线持久操作等已有消费者按类别纳入typed接口；删除Game PG绕行 |
| P7集中验证 | 两进程身份与故障、重复/异内容载荷、顺序/原子性/防重、同图/分图百人及正常停服、真实客户端 |

双进程运行开关只在相关公共契约、receipt/归属结构、全部运行PG消费者与恢复路径纳管后统一启用。迁移期旧适配明确标记且保留有效保护；不得每功能分别私接Archive、失败回本地PG或另建池。未完全收口前不能宣布“实时游戏与存档已分开部署”。

现有同进程业务Store/Planner不整体重写：Game复用纯算法/运行状态，Archive复用持久原语/事务；语义混合的Store按这两个职责拆开，必要Catalog按同hash读取，不重复一套业务规则。PG adapter中Game内存完成callback必须改成DTO回投；Archive对实时内存修改以guard禁止。登录/加载及严格初始读取允许等待自己的Archive结果，普通在线只读/实时状态不能重新变成RPC逐次查询。

## 11. 待集中验证与本轮边界

以下场景留待集中测试，方案制定和首批基础实现均未运行：
1. Archive慢SQL/行锁/重启期间Game实时操作、角色A/B隔离，strict pending与真实耗材依赖准确。
2. 相同BatchId/hash多次发送，Committed丢失、Confirm丢失、IPC超时、旧receipt裁剪；只保存一次，同ID异hash明确冲突且无状态改变。
3. Frame碎片、重组/队列满、大批开箱载荷和恶意长度；完整校验前不SQL，分帧不能部分保存，控制/续租可运行。
4. Archive独立重启不换Game owner；超过lease/owner被接管正确隔离；恢复不得Load旧PG覆盖仍活Game较新状态。
5. Game重启、Archive仍在提交旧batch；先解析/fence再接管，无新旧负责人并发覆盖；两个进程都重启仅恢复合法PG前缀。
6. 严格提交Unknown、连接/IPC断开、持久root启动枚举与待投影；已付费权益不会丢失/重扣，无客户端稳定key的边界诚实报告。
7. 最新库存/任务/HP/Buff/Fury与旧ACK交错，GroundTreasureProjection仅Game准确确认，不复制在线投影。
8. Game/Archive版本、schema或Catalog不兼容，拒绝有关准入，无本地PG fallback；现有原生帧及RC4顺序不变。
9. 正常离线/两进程停服、公平最终保存、strict Unknown期间先退休scene后解析/安装再FreezeFinal、失败与迟到SQL，Archive最后退出；复活/换装仍无在线HP SQL。
10. 10/50/100角色同图/分图、IPC字节/延迟/公平、SQL/锁/commit、两进程CLR/GC/引用回收与全机资源，附双端构建hash及真实客户端验收。

本轮已只读核对：
- [CharacterAssetBatch/接口](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.cs)及保存完成处理；[PG保存/receipt裁剪](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresCharacterAssetPersistence.cs)、[现有owner/批次结构](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresCharacterAssetSchema.cs)。
- [BusinessDatabaseTarget](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/BusinessDatabaseTarget.cs)当前直接创建协调器与PG执行器；[公平工作池](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterPersistenceWorkPool.cs)、[PG池](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresConnectionPool.cs)和[地面投影](../../../src/server/Shared/Impact.Gameplay.Core/Persistence/GroundTreasureProjection.cs)。
- [V15 Mission交接研究](../research/v15/v15-mission-persistence-consumer-20261013.md)的实时/存档分工作为参考；不复制旧套件进程、字符串SQL、缺连接直接返回或错误清脏策略，也不据其配置认定我们的容量。

方案制定阶段未修改业务代码、配置、数据库、工程/Task/测试入口，未编译、测试、IDA、迁移、备份或部署，仅做修改文档轻量检查。用户随后授权开始改造：共享typed契约/hash、异步帧/认证、角色调度与Archive独立宿主基础已落源码，见[首批记录](../implementation/services/mmo-foundation-first-batch-20261014.md)。PG执行、receipt字段升级/恢复/裁剪、分块重组、实际Game IPC及全部运行消费者尚待纳管；宿主PersistenceReady=false，不返回虚假保存完成。生产编译不是运行保证，继续遵守[开发期和部署约定](../snapshots/20261016/project/server-reference-policy.md)。
