# Archive PG 公共执行、归属与固定回执（2026-10-14）

## 范围与状态

按[Game/Archive部署契约](../../architecture/game-archive-deployment-plan-20261014.md)落实真正的 PG 执行侧。本模块已写入 Archive 固定批次、冷加载、ID段、归属生命周期、回执解析/确认和有界公平准入源码；完整业务闭集接口与 Game facade 由同轮集成接入。**本记录不表示已迁库或已启动双进程。** 本模块不执行 DDL、服务启动、数据库探针、测试或部署；必要编译和修改文件检查由本轮统一完成，行为留待集中测试。

Archive 引用既有 Server 程序集以复用存储原语，不启用 `CharacterAssetCoordinator`、游戏 Tick、RuntimeHealth 或地面在线权威。Game 仍持有唯一可修改在线状态。Archive 必须收到同 PG 共池、同业务 schema 的 `ForArchiveExecution` 持久执行目标；其事务不向 Archive 本地 Ground/Scene 投影发布结果。

## 公共执行链

`ArchivePersistenceDispatcher.TryDispatch` 只做有界身份描述和容量准入；具体 JSON 语义校验、PG 及业务执行交给复用的 `CharacterPersistenceWorkPool`。同角色 FIFO、固定工人、Busy 保持原队首并归还工人、后台/前台/续租共池和已有锁超时继续有效。已提交固定批次的输出投递失败不能重执行业务。

准入按传输解码器提供的可信 `RetainedPayloadBytes` 预约数据/JSON开销；记录默认 256 份请求、128MiB 估算保留预算，构造可配置。控制解析遇同 ID/hash 已在途批次直接返回 Processing，不再排一份同批写入，也不因新请求容量满阻断该在途解析。内存登记仅覆盖在途请求，不缓存可修改角色状态或以进程内字典取代 PG 回执。

Host 正常停服先停止接纳，`DrainAsync` 排空已接受的工作与 completion 输出准入，然后传输排空写队列并关闭 socket。socket 断开不撤销已经接受的 PG 请求。超时、无法取得归属串行点或提交未知只返回未解析状态，不能按单次 SELECT 缺失宣布可以重放。

## 角色固定批次

原 `PostgresCharacterAssetPersistence.Save` 拆出 `ApplyFixedBatch(db,tx,batch)`。它只复用既有库存、币值、永久 profile、恢复/冷却、位置、任务、强化、死亡回执和地面固定变化原语；不打开另一条连接、不提交、不发在线状态，也不运行抽奖、技能或任务 Planner。原本地兼容 Save 使用同一原语，取消过去每次写入按近期序号自动删旧回执的逻辑。

远端保存为一个公共事务：

1. 核规范 hash 和完整固定值身份（account/character、原 producer Game、token/epoch、BatchId、expected version 和序号）；不接 SQL、任意 schema、method name、callback 或远程事务对象。
2. 在现有角色归属行锁的串行点查原 BatchId 回执。完整身份和 hash 相同即返回 Committed，**先于期望版本检查**。同 ID 异 hash、身份或遗留无 hash receipt 拒绝覆盖。
3. 核当前 Game/token/epoch/有效 lease，以及 `first_sequence == archive_saved_sequence + 1`、实际 PG version。无关角色的保存不进入这个角色的归属锁。
4. 用同事务授权既有固定资产原语，应用固定结果，推进 PG 实际 version/连续前缀并写 hash receipt，同一事务 Commit。
5. 返回准确 Committed 身份/hash/版本/last sequence。在线 Ground pending 的确认由 Game 应用该完成结果后处理，Archive 不操作第二份地面权威。

普通 Snapshot 不代替最终 HP 保存。正常退休的最终健康请求由闭集 `FinalHealthCheckpoint` 负责，必须接在已确定固定资产前缀之后；本模块不将一个 preserveHealth 的普通 batch 伪标为 FinalCheckpoint。

## 冷加载、ID与归属

冷加载在同公共归属事务登记 Game/token/epoch/lease 并复用 `ReadOwnedSnapshot`；当前同 owner 可重取值，换 owner 先取得原修改相同的串行点且不能夺有效 lease，再换 epoch/重置新归属逻辑前缀。Archive 不把这个冷快照留作第二写者。

ID 段只分配 ID，不分配游戏物品、重抽结果或运行奖励逻辑；核真实 account/character/Game/token/epoch/lease。传输丢失的未使用 ID 可形成空洞，不能变成重复物品。

续租只核身份和活 lease，不错误地把与保存完成同时发生的 PG version 推进解释为归属丢失。Resume/Release 必须核准确版本与已保存前缀，先解析未知批次；Archive 重启后的同 Game 仅在此串行点恢复原归属，不自行产生角色负责人。不同 Game 的冷接管换代并保留原回执身份。

## 回执解析与确认裁剪

新增结构由 `ArchivePersistenceSchema.Install` **显式升级**；普通启动仅 `RequireReady`。复用现有 `character_asset_state` 与 `character_asset_batches`，没有另建资产数据库：

| 字段 | 含义 |
| --- | --- |
| state.owner_game_instance_id | 原Game归属，独立于token/epoch |
| state.archive_saved_sequence | 当前归属已保存连续前缀 |
| state.archive_confirmed_sequence | Game已实际应用Committed并确认的连续前缀 |
| batches.request_identity_json / payload_sha256 | 完整原请求身份及规范hash，同ID异内容不可覆盖 |
| batches.producer_game_instance_id / first_sequence | 固定生产者及准确首前缀 |
| batches.payload_schema_version / canonicalization_version | 固定结果/hash语义版本 |
| batches.confirmed_utc_ms | 明确确认时间，NULL不能裁剪 |

Resolve 同样拿原修改的角色归属行锁，再查完整 receipt 与 owner/version/前缀。原 PG 后端仍可能提交时该串行点取不到，返回未知/重排；明确取得串行点、查不到receipt且原基线未改变后才返回 NotStarted。已处理、确认或被新 epoch fencing 的旧前缀不能因 receipt 缺失重新写入。

Game **在自身保存基线、水位和对应投影确认均完成后**发送 Confirm；收到 Committed 的存储方法本身还没完成这一步，不能提前 Confirm。Host 核原 Game、完整 receipt、准确实际版本/last sequence，再推进确认水位。默认保留 24 小时已确认重传窗口（executor参数可配置）；窗口内重复 Confirm/Resolve保留准确 hash proof。只删除同归属已确认、窗口结束且落在当前确认前缀之前的旧 receipt，最新确认根继续保留；未确认/未知 receipt 不删。超出窗口的旧 prefix 缺失只会拒绝重放，不能伪造原严格结果。

严格业务的自然订单/OperationId、prepared固定结果和恢复根由同轮闭集业务 executor 原子维护；它们不借普通 snapshot 前缀假装原完整订单回执。本模块没有提供任意 SQL、逐语句远程事务桥或反射执行入口。

## 源神、商城与GM固定业务结果

`ArchiveAssetBusinessOperations.TryExecute` 接入明确的源神读取/获取/编队/召回/续期/洗炼完成、商城余额/待领取/账号目录/购买/领取、GM重放/历史/发放操作。外层闭集执行器负责唯一根事务、真实参与者归属和版本资格、完整结果及hash回执；本模块复用原Store业务事务原语，Store借用Archive本地根事务，不传回调或事务跨进程。

Game `EidolonStore`、`ItemMallStore`、`GmItemGrantStore` 的PG业务入口转到typed gateway；原本地实现保留供Archive及兼容夹具调用。洗炼候选的能力ID和候选OperationId由Game一次生成并随固定结果传入，Archive不运行Roller或重新生成候选。Archive需要独立的规范资料候选资格器；当前尚未确认的守护能力池仍关闭，不能仅因收到非零候选就开启功能。

GM在Game逐个生成装备的品质六字节/组合/比例，Archive按同来源原始client_key/client_id、静态基础状态、品质范围、有效组合池/唯一键/抽取次数校验这些固定原型，再用公共入包算法确定地址、合并和数据库实例ID。数据库重试只处理保留的固定原型，不重新抽取。非随机静态物品同样核规范基础值；GM自然发放单仍与库存变化同事务。

商城普通购买没有随机结果：Archive复用原额度、扣款、限购和订单原子算法。领取的模板/数量与基础原型在Game固定；Archive核仍未领取的实际订单、固定模板/数量和当前规范基础原型，再在同订单事务中公共入包及标记领取。账号目录单列 `MallAccountCatalog` 包含限购计数，不和全服目录快照混用。MallManagement/RuntimeConfiguration必须在Archive启动时完成缓存构造，业务工人只读其缓存；购买资格复用原业务连接、同pool的明确商城schema和目录revision行资格，不开启第二个Mall连接。

冷角色快照与固定 `CharacterAssetBatch` 使用 `ArchiveDomainJson` 编码，保留typed字典、元组键和域值语义，不能用普通协议JSON反序列化这些领域类型。

## 运行入口补漏与加密重试根

本轮源码审计发现，禁止Game直接Open PG并不会自动迁移既有调用。具体修正：

- GM经验/等级原先在Hosting直接开PG事务；现接公共进度提交的 `memoryPlan`，复用既有成长算法、同角色资产提案与短场景提交、原技能/属性/等级出口。行政等级调整对仍存活角色恢复满血，Buff End或并发伤害造成最新死亡仍保持0，不能借属性重算复活。
- 原生职业选择原先直接PG修改主/副职业；现用统一属性提案、真实角色装备资格及Fury重置共同提交。固定批次同事务按旧class资格更新 `characters.class_id`，再保存语义profile字段。
- `SaveProfile`此前只覆盖经验奖励字段，固定批次会漏掉职业、状态位、职业冷却、FashionAbilities、任务禁用/复活点等内存产生的长期结果。现按已确认语义列/关系表同批保存这些字段，不写在线HP。
- 冷登录的恢复推进、属性重算和死角色附近复活此前仍直接PG；现通过 `ArchiveMemoryOperation` 接既有公共角色权威，再进入异步固定批次。恢复只消费实际到期次数；复活同时接纳位置/清恢复效果/保留冷却。退休最终HP由公共最终健康入口覆盖，不把冷初始化后的内存HP误当PG已经成功。
- 任务场景事件在运行前准备角色内存权威，远端场景callback不走无Assets SQL fallback。事件冷读/已产生root完成有明确typed读写契约；在线使用内存scene root identity，完成后异步保存。
- 武器公共投影、技能真实扣物和耐久入口也可从Game角色内存完成资格和共同资产提案，随机耐久结果只在Game抽一次。原本地事务实现只供非远端兼容路径。

`ArchiveBusinessJournal`在Game的 `work/runtime` 指定目录保留未决严格操作：SHA256带用途分离派生服务密钥、AES-GCM随机nonce与OperationId AAD；UUID文件名、128项/32MiB硬预算，启动核文件身份/hash。账号密码和固定抽取结果不以明文日志或文件保存。

首次保留及结果实际应用标记均 `Flush(true)` 后原子rename。控制 `Mode=Confirm` 表示本地 `ResultAppliedAwaitingConfirm` 阶段；加载和重试不丢该阶段，确认ACK后才Remove。相同scope/实际参与角色已有未知根时不能覆盖为新操作。共享gate只保护metadata准入、保守字节预约和每root Writing状态；hash/规范编码/加密/Flush/rename/delete在gate外，A磁盘操作只影响A的原请求，其他B不会等待同一磁盘锁。rename结果未知只隔离这个root。

Archive执行准入还预留独立控制预算：默认256请求中普通数据最多224，128MiB保留估算中数据最多124MiB，Resolve/Confirm/Owner及严格操作同类控制不因数据填满失去准入。控制仍保留同角色顺序，不能越过已接受的原修改伪报不存在。

## 待集中测试

- 同 batch/hash 在期望版本已推进后仍取得原 Committed；同 ID 异 identity/hash 永远不应用变化。
- 保存与 Resolve 跨连接、旧 PG 后端迟提交、Archive 重启后的所有未知解析；角色行锁 Busy 不能返回错误 NotStarted。
- ColdLoad/接管/Resume与旧写并发；新 epoch不能接收旧 token，旧 producer不因恢复者进程变化改写 hash。
- 续租与保存 version推进并发、A行锁慢而B保存/加载/续租继续、有界队列峰值及Busy工人释放。
- Game应用Committed之前绝不Confirm；确认ACK丢失重复、24小时窗口与裁剪边界、未确认旧 receipt保留、过期旧前缀不可重放。
- 字节预算、32MiB分块、重复在途请求、多owner严格操作的真实参与者锁序；完成输出失败不得重新扣款/抽奖/授予。
- 最终资产前缀、在线HP退休、最终健康checkpoint与Release按正确顺序执行；正常先停Game、Archive最后排空，无法排空不报告最终成功。
- 源神各入口归属/账号共享并发与会话结束、洗炼固定候选完整重试和过期拒绝；未确认守护池必须在扣物前拒绝。
- 商城充值余额、重复购买防重/限购/版本更改、Claim固定原型与订单同事务、账号目录quota快照一致性；业务schema和商城schema共享同PG根连接。
- GM装备抽取只发生Game、规范原型校验、后台busy/提交未知/丢ACK保留原结果、自然RequestId重复只授予一次、在线资产基线安装后同步。
- GM成长/职业切换的共同属性时序、活人行政满血与最新死亡0不复活、固定职业/状态/Fashion/任务长期字段重启恢复。
- Journal多角色并发磁盘慢、阶段rename/删除失败、未知根禁止覆盖、密钥或密文损坏拒绝、实际应用后确认重试不得再次返还业务结果；数据填满后的Owner/Resolve/Confirm准入。
