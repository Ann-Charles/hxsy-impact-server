# 多人 MMO 全仓代码审查与框架取舍

日期：2026-10-13。对象：审查时的 `F:/AI/hxsy` 工作区，包含当时未提交和未跟踪源码，不仅是Git HEAD或最近一次差异。目标规模按百人单服考虑。

**历史记录定位（2026-10-14更新）**：本页保留2026-10-13的R01–R14缺陷证据、优先级和当时检查结果，不能作为当前源码全部仍有这些缺陷的清单。当前架构方向为[Gateway/Login/Game/Map/Archive五服务独立部署](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，参考[固定提交的AzerothCore源码研究](../research/azerothcore/azerothcore-architecture-study-20261014.md)复用执行、生命周期和发布机制。原同进程角色/场景推断及中期Orleans选型建议均已退役。五服务本轮先定方案，尚未因此实施、切换或验收；历史审查也不替后续实施记录宣布结果。

后续状态：同日已推进第一阶段 R01–R05、R08 的源码修复，当前实施与验证边界见[首批紧急修复记录](../implementation/services/mmo-urgent-correctness-20261013.md)。下文保留审查时证据，不表示后续版本仍原样存在全部问题。

本次是2026-10-13的只读源码审查和官方文档核对。该次审查没有修改业务代码、数据库或运行服务，没有编译、运行回归、压测、故障注入或实机验证。下文“当前”“已确认”、文件行号和版本信息均指审查时快照，不代表后续源码状态或这些故障均已在线发生；性能收益和容量仍待对应阶段集中测试。

当时结论：保留PostgreSQL，优先处理跨角色失败传播、异步提交的终态协调、维护循环退出、场景生命周期与重复计算；继续增大连接池或更换数据库不能解决这些问题。正确性、状态归属、顺序/原子性/防重约束仍适用；部署边界与后续推进以最新五服务方案为准，不再从本报告推导Actor框架替换任务。

## 审查范围和证据边界

全仓清单覆盖 `src/`、`scripts/dev/` 和 `tests/` 的 878 个代码、SQL、项目和脚本文件，118214 行；其中 `src/server` 542 个、`src/tools` 46 个、`src/launcher` 6 个。清单是范围基线，不表示逐行形式化验证了全部代码。全仓检索后重点展开下列调用链，测试源码只作契约和覆盖参考，没有执行。

| 范围 | 本次重点 |
| --- | --- |
| Persistence / PostgreSQL | 角色预约、池容量、事务提交、冻结批次、版本/租约、HP、库存/货币、奖励与地面掉落 |
| Domain / Hosting | 场景 Tick、共享锁、Buff/周期伤害、位移、AOI、快照、切图/离线/实例清理 |
| Protocol / 网络宿主 | 输入边界、收发顺序、取消、慢连接、异常退出 |
| ClientData | 静态资料身份、缓存作用域、首次加载合并与异常恢复、重复大索引 |
| GM / 登录器 / 管理脚本 | 指定角色调用链、本地访问边界、启动/停止及生命周期 |
| tests / 配置 / 项目入口 | 对应契约、当前运行技术栈和集中测试缺口；未执行检查任务或历史全量审计 |

源文件路径、行数和 SHA-256 基线见 `work/exports/mmo-code-review-20261013/source-manifest.json`。审查期间检测到其他工作造成的 14 个服务端文件变化，其中涉及本报告证据的 CharacterAssetCoordinator、ZoneSession.QuestSceneEvents、ClientItemUseRoutingCatalog 已再次核对，问题仍在；变化清单见同目录 `review-result.json`。共享工作区仍有其他改动，后续修复前应重新核对对应代码。这里的源码行号属于本次审查快照，不是运行 DLL 的身份证明。

以下 14 项分为 7 项 P1、7 项 P2。P1 是多人功能或一致性应优先解决的问题；P2 是在特定负载/故障条件下扩大卡顿、拒绝或资源积累的问题。没有足够证据宣称 P0、实际 TPS 上限或百人容量已经验证。

## P1：优先修复

### R01 多人周期回血能使共用 Buff 执行器整体进入故障状态

- 位置：`Domain/SharedScenePeriodicHealth.cs:111–112`；`Domain/SharedSceneCombatControls.cs:284–313`。
- 链路：`Hosting/ZoneSession.cs:240–244`按同一资料/policy注册共用 runtime；`CandidateCombatEffectRuntime.PrepareBatch`推进其中所有 owner；同批出现两个玩家 HP 目标时，周期健康准备明确抛出 `periodic-health-multiple-durable-owners-require-batch-storage`。外层将整个 runtime 加入 `faultedCombatEffectRuntimes`，后续跳过周期和到期推进。
- 触发：两名玩家的 HoT 或吸血回血在同一批到期。虽然后续某些成功提交能清掉故障标记，但相同多人条件仍会再次失败，不能依赖新施法“顺便恢复”。
- 影响：一个角色的问题会冻结同 runtime 中无关角色的 Buff 时钟和到期处理；不只是等待数据库。
- 建议：按实际有相互依赖的参与者划分效果提交；独立角色 HP 走各自内存 authority。跨目标技能仍要保留一次提案的校验、随机结果及原子内存发布，不能简单逐人提交到一半失败。故障隔离到相关 owner/效果，保留可诊断与恢复状态。
- 待集中测试：双角色同 Tick HoT、HoT+吸血、A 无效而 B 的 Buff 正常到期，以及跨目标技能失败不产生半份结果。

### R02 掉落过期清理与已接纳异步拾取冲突，冻结角色整批资产

- 位置：`Persistence/Postgres/PostgresCharacterAssetPersistence.cs:82–88`；`Persistence/MonsterRewardStore.cs:190–207`。
- 链路：`MonsterRewardStore.Deferred.cs:66–79`在有效期内把掉落加入角色内存并记录 `GroundRemoved`；后台过期清理可在该批持久化前删除数据库行；保存要求删除行数必须为 1，返回 0 就抛异常。
- 触发：临近掉落到期时拾取，资产保存排队跨过到期点，同场景其他角色或维护先提交清理。
- 影响：同批背包、金币、经验事务一起回滚；`CharacterAssetCoordinator.cs:355–360`保留失败批次并封住新接纳。源行已永久删除，原批后续重试仍失败。
- 建议：拾取与过期共享掉落终态协调和幂等消费身份；过期处理不能销毁已接纳拾取所需的证明。可以通过角色/掉落顺序协调，或可辨别“拾取完成/过期完成”的终态记录解决。**不能把任意 DELETE=0 当成功**，否则归属和防重失效。
- 待集中测试：到期前接纳、到期后保存，清理与保存交错，重复拾取、重复提交、跨角色错误归属；金币与入包必须同批全成或全败。

### R03 HP 已提交但回执丢失后，旧基线使保存及重登持续失败

- 位置：`Persistence/CharacterCombatStore.Checkpoints.cs:157–163`；`Persistence/CharacterCombatStore.cs:102–103`。
- 触发：HP 从 100 保存到 80，PG 已提交，但 COMMIT 回应阶段连接断开。`Commit()`抛异常，内存未 `Acknowledge`，`PersistedHp`仍是 100；重试读取数据库 80 后，以旧期待值比较并拒绝。
- 影响：以后 HP 再变化也无法通过旧基线校验。`Checkpoints.cs:30–36`在替换角色 checkpoint 前先 retire+flush，故障还可能阻止重新登录。默认在线 HP 定时保存关闭，也不能避开离线/替换时的这条路径。
- 建议：HP checkpoint 使用稳定提交身份、持久化 epoch/版本和可查询回执；提交未知先确认该次结果，再推进保存水位。不能仅以“数据库 HP 等于目标值”证明是本次提交，也不能无条件覆盖别的 incarnation。
- 待集中测试：COMMIT 已成功但回应丢失、真正回滚、保存期间新 HP、退休后重登、旧 incarnation 晚回执。

### R04 一次临时数据库异常会永久结束角色维护循环

- 位置：`Hosting/ZoneSession.cs:1642–1683`，唯一启动处 `614–615`；`Hosting/ZoneSession.QuestSceneEvents.cs:198–204`。
- 链路：`TickRecoveryAsync`的 catch 在整个 while 外；任务事件查询失败时虽然恢复 inbox 并设置一秒重试，随后 rethrow 到外层，整个维护 Task 结束，没有重新启动。
- 影响：该循环还负责药剂恢复、采集完成、死亡奖励、任务事件和退出倒计时。一个存储错误会停止多个职责，直到重登；重试标记实际无人消费。
- 建议：每次 Tick 内按职责处理可重试失败，分别退避并保留已接纳结果；不可恢复错误明确隔离/结束会话并暴露状态。发布失败不得重新执行已提交交易。避免一项失败跳过整轮其他无依赖职责。
- 待集中测试：单次锁超时/查询失败后自动恢复；其间药剂、采集等独立任务继续；奖励不重复。

### R05 死亡奖励的全局接纳容量仍可被一个故障角色占满

- 位置：`Persistence/DeathRewardDispatcher.cs:178–179、223–233`。
- 事实：`staged + retainedWork`共享 896 条额度，另有共享 128 个执行槽，均无角色接纳配额。按角色 FIFO 只保证执行顺序，不保证接纳公平。
- 触发：A 资产冻结、奖励定义不合格或保存失败，但继续战斗产生待处理死亡，A 的记录长期保留并占满全局容量。
- 影响：B 即使在另一个场景也无法接纳新死亡。`ZoneSession.cs:267–268`将接纳挂到 `BeforeDeathPublication`，`ZoneSceneRuntime.cs:280`在发布前调用；满额抛 IOException 会阻止相应发布。规模阈值来自代码，未做实际负载测量。
- 建议：全局上限之外增加每角色未决结果预算和公平调度；A 耗尽自己的额度时只限制 A 的相关后续接纳，并保留已产生的原始结果/随机结果/防重 ID。必须在产生不可丢业务结果前设计背压，不能满了直接丢奖励。
- 待集中测试：A 持续故障并刷怪时 B 在同图/异图仍可领取；全局内存可控；重连与重试不重复奖励。

### R06 客户端位置直接覆盖服务端位置，距离校验可被绕过

- 位置：`Domain/SharedSceneInstance.cs:382–405`；`Protocol/MovementRequests.cs:21–40`；`Hosting/ZoneSceneRuntime.cs:196–197`。
- 事实：C46982 的 SourceXY 只需是有限数；随后仅检查 lease、存活和控制状态，就覆盖 `Actor.Position`。没有按时间/速度预算、地图边界或碰撞验证本次位移。
- 影响：伪造上报可瞬移到怪物、NPC 或掉落旁，后续使用该位置的距离校验也就失去意义。负值或极大的有限坐标同样缺少这一入口的边界拒绝。
- 建议：以最后确认位置、单调时钟、权威移动速度和有限网络容差校验；正常移动、服务器授权传送/冲刺分别使用公共位移入口。异常位置回正并限频，不让客户端提供传送资格。
- 待集中测试：瞬移、加速、穿墙、负/超界坐标；正常抖动/追帧不误拒；击退、跳跃、传送保留各自规则。

### R07 其他玩家的出场和动作同步仍是 MMO 功能缺口

- 位置：`Domain/LocalSceneState.cs:88–94`；`Hosting/ZoneSceneRuntime.cs:407–409、447`。
- 事实：当前 AOI 候选明确只包含 Biology，玩家被过滤；普攻/技能发布只取本观察者玩家。Hosting/Protocol 全仓检索未找到等效的其他玩家创建、移动和完整动作发布链。
- 影响：共享怪物状态并不等于完成多人可见世界。当前这条链无法完整呈现另一玩家及其动作。这是能力缺口，不作为最近拆锁引入的回归。
- 建议：补独立 Player AOI 和当前 Impact 玩家实体协议，统一注册、进入视野、移动、外观、Buff、动作和离开。先完成实体注册再发送依赖该实体的动作；不能用怪物包冒充玩家。协议证据不足的部分按既有 IDA MCP 约束研究。
- 待集中测试：双客户端互见、相互移动/施法、重登 incarnation、同图不同实例隔离、AOI 进出和晚加入。

## P2：隔离、持续运行和可恢复性

### R08 保存一直正常，持续操作仍会被误判超过两秒未保存

- 位置：`Persistence/CharacterAssetCoordinator.cs:340–349`；`CharacterAssetCoordinator.Combat.cs:59`。
- `DirtyAt`在第一笔变化设置；成功保存只有 `Sequence == Persisted`才清零。如果每次保存期间都有新购买/耗材/奖励，保存水位在正常前进，年龄却一直从第一笔算。
- 默认 2000ms 后新资产操作会被拒绝，直到停顿让后台完全追平。每 250ms 正常保存但始终有少量新变化也可以触发；这不是实际未保存数据已经两秒。
- 建议：保存未持久化序号对应的最早时间，成功批次后推进到剩余最早变化。不能每次成功简单置 now，从而掩盖真的老数据。
- 待测：持续操作跨多批但真实未保存年龄很小；真实停写超限；失败重试和严格屏障不绕过年龄限制。

### R09 空副本不卸载，内存和 Tick 随历史访问累积

- 位置：`Hosting/LocalSceneRegistry.cs:14–18、56–68`；`Hosting/SceneTickScheduler.cs:15–35`。
- `(Map, Instance)`世界仅新增，正常退出无卸载；任务传送以角色 ID 建实例。每个已加载世界的 Tick worker 也持续运行，直到整服停止。
- 更多角色访问不同地图后，已经无人使用的世界仍持有怪物、AI、事件和调度任务。
- 建议：场景成员/未完成操作引用计数、空闲 TTL、停止接纳→排空→卸载状态机和 generation 校验；静态资料继续共享，运行实例可回收。不能在仍有已接纳结果时直接删除实例。
- 待测：大量进出角色实例后内存/worker 数回落；卸载与重入竞争；晚回调不能复活旧实例。

### R10 每个观察者在共享场景锁内重复推进和复制完整快照

- 位置：`Domain/SharedSceneInstance.cs:478–486、742–810、847–872`；`Hosting/ZoneSceneRuntime.cs:248–257、277`。
- 每次 `TrySnapshot`都执行 `UpdateActors()`、排序全部实体并复制多类 journal；每连接默认 500ms 读取一次，移动等路径还额外推进世界。
- 按代码默认周期，100 名同图玩家仅刷新就会请求约 200 次/秒全图处理，尚不含移动/技能。这是调用次数推导，不是测得 CPU、延迟或重复产生战斗结果。
- 建议：统一场景 Tick 推进世界，每 Tick/版本发布一份不可变帧；观察者按空间索引和事件游标消费增量。输入在确定的场景时间顺序中处理，不靠删除短状态锁解决。
- 待测：100 人同图、分图、热点怪物和高移动频率；Tick p95/p99、锁持有时间、分配量和客户端顺序。

### R11 Buff 来源字典保留所有历史 incarnation，施法还复制全字典

- 位置：`Domain/SharedSceneSpellParticipants.cs:7–13、27–46`。
- 为全图相关 Biology 及施法者生成 source key，`spellBuffSourceKeys`没有正常 Remove/Clear；每次准备施法都会复制整个字典。owner 清理只移除 runtime owner 和部分绑定，未回收该表。
- 怪物刷新和玩家重登使条目随运行时间增长；R09 又使“场景销毁时释放”的边界长期不发生。每次拷贝在共享场景锁内完成。
- 建议：保留仍被 Buff/延迟事件引用的来源，引用解除并超过必要保留期限后回收；只输出本次相关映射。不能玩家一离线就删来源，导致存活目标 Buff 别名或变化。
- 待测：多轮怪物刷新/重登/施法后字典回收，残留 Buff 来源仍稳定。

### R12 指定 B 的 GM 操作也先等待所有角色的保存屏障

- 位置：`Hosting/LocalGmCommands.cs:65–87`；`Hosting/ZoneSession.Gm.cs:15–34`。
- 已指定 CharacterId 仍先 `OnlineAsync`逐角色执行 status；status 进入 `EnterAssetOperationAsync`并等待资产 flush/奖励等。A 的保存问题会阻塞 B 的命令；查看在线列表本身也触发全员屏障。
- 建议：指定角色直接索引；列表/status 使用只读内存快照；仅修改命令进入目标角色顺序入口。
- 待测：A 慢保存时列表、B status、B 修改命令仍可正常完成，退出中的角色不误操作。

### R13 发送缺传输期限，慢客户端可长期占住会话出口

- 位置：`Protocol/GameConnection.cs:69–95`；`Hosting/LocalServer.cs:268`。
- TrySend 在开始写后使用 `CancellationToken.None`，普通发送通常只有宿主生命周期 token；读取超时无法约束请求处理过程中等待的 WriteAsync。聊天的出队前过期检查也不能取消已开始的写。
- 客户端不读但保持 TCP 存活，写缓冲耗尽后可长时间持有 `sendGate`，该会话其他业务响应、发布和退出继续排队。当前证据主要是会话资源无法及时释放，不能直接称一个慢连接必然冻结全服。
- 建议：独立连接发送期限、持续拥塞关闭策略和有界单写者出口；RC4 已推进且帧可能部分发送时超时应关闭整个连接，不能丢掉半帧后续发。可靠响应保持顺序；允许合并/丢弃的状态按明确业务类别处理。
- 待测：停止读取、缓慢读取、恢复读取、半帧取消、离线清理和加密序列。

### R14 部分静态资料 Lazy 会永久缓存首次读取异常

- 位置：`Persistence/ClientData/ClientNpcShopCatalog.cs:15–22`；`ClientItemCatalog.cs:32–33`；`ClientItemUseRoutingCatalog.cs:96–97`，同类用法见 `CurrentSkillEffectCatalog.cs:137–138、170`。
- 这些入口用 `ConcurrentDictionary<key, Lazy<...>>`合并读取，但 Value 抛异常后没有按实例移除失败 Lazy。一次临时 SQLite/文件读取失败就会让同 key 的所有后续调用重复抛同一异常，直到重建 Catalog/重启。
- 新增 `ClientDefinitionCache`已有失败尝试移除能力，尚未覆盖以上公共入口；不能只因为场景资料改过就认定全静态资料都具备恢复能力。
- 建议：同类入口统一失败策略，瞬态失败移除准确的失败尝试并有界退避；确定的不支持/损坏定义保留诊断。对只读静态快照的更新使用明确换代，不偷偷混用不同来源版本。
- 待测：第一次 I/O 失败后恢复、同 key 并发只构建一次、不同 key 独立、旧失败不能清掉新成功值；确定错误不形成无界重试风暴。

## 性能优化建议：与确定缺陷分开

### 1. 连接池隔离后，仍要解决阻塞线程共享

`BusinessDatabase.cs:32`同步等待租约；`CharacterAssetCoordinator.cs:395–408`同步等角色门和 flush；`BusinessConnection.cs:192–196`把 PG 异步调用变成 `GetAwaiter().GetResult()`；工作池在普通 ThreadPool 上同步执行 callback。网络、场景 Tick 和续租也使用该线程池。

这证明存在阻塞线程占用路径，**不证明必然死锁，也不能据此认定当前两秒卡顿全部来自 ThreadPool**。PG 三类名额隔离仍然有价值，但不是线程资源隔离。公共存储接口和工作池逐步改为真正 async/await，传递取消和截止时间；短期难改的同步入口使用有界专用执行器。提高最小线程数只应是测量后的缓解措施。

### 2. 大型静态索引在多个 Catalog 中重复构建

`ClientPlayerOrdinaryCombatCatalog.cs:18–22`、`ClientPlayerSkillTimingCatalog.cs:26–30`各自创建完整 Motion/KFM 索引；`ClientMonsterSkillCatalog.cs:19–22`另建 Motion；SceneCatalog 拥有独立共享索引，Program 还单独创建 GM ModelActionCatalog。它们数据来源相同，但对象所有者不同，最近的共享仅覆盖各实例内部。

建议增加按样本/资源索引身份管理的进程级只读依赖容器，向普通攻击、技能、场景、GM 注入同一不可变索引。按启动和运行热点分层预热，不在百人首批登录时集中解析。先量化构建次数、时间、保留字节，不能将“构造次数减少”直接写成已节省多少内存。

### 3. 建立能区分“排队、锁、数据库、发包”的观测

目前大量文本日志无法稳定拆分端到端等待。建议至少记录：

| 指标 | 用途 |
| --- | --- |
| 角色待处理数、最老序号年龄、已接纳/已保存水位 | 判断连续操作被谁限制；避免 R08 误判 |
| 前台/保存/续租各自 admission 与租约耗时 | 区分连接预算、真实连接建立和执行等待 |
| SQL 执行/事务提交/锁超时/提交未知 | 定位真实 PG 问题和恢复路径 |
| 场景 Tick、gate 持有/等待、快照构建、事件积压 | 识别非数据库引起的 A 拖 B |
| ThreadPool 队列/线程数、GC 分配、活跃/空闲场景数 | 识别调度饥饿和历史实例累积 |
| 连接待发字节、最老消息年龄、慢写关闭 | 防止慢客户端长期持有出口 |

通用指标标签限制为操作类别/通道/结果，不把所有角色 ID 当时序标签；角色与操作 ID 放到按需 trace/log。对已停止的场景/角色维护循环暴露故障状态，不能只依靠进程存活和端口判断可玩。

## 审查时的职责结构与实施顺序（历史）

以下图和顺序保留当时的抽象职责建议，不表示当前部署目标。图中PG直连箭头及角色/场景同宿主的隐含前提已经退役：目标改为Gateway接连接、Login接认证、Game接角色、Map接场景、Archive接全部业务PG。Game/Map间按最新方案协调固定提案及共同完成，现有内存授权/委托不能跨进程复用。

```mermaid
flowchart LR
    N[连接解码与输入限流] --> C[角色有序入口]
    C --> S[场景权威内存与固定 Tick]
    C --> A[角色资产内存与序号]
    S --> F[不可变场景帧与 AOI 增量]
    F --> O[每连接有界顺序出口]
    A --> P[按角色公平的异步保存]
    P --> D[(PostgreSQL)]
    D --> R[带批次和版本的完成回执]
    R --> C
    C --> H[商城等严格资产事务]
    H --> D
```

该历史图仅保留职责归属的思路。相同角色业务顺序、真实参与者协调、数据库/网络等待移出共享场景临界区，以及Tick内输入/技能阶段因果仍需保留。它不能证明五服务已经拆分，不能把同进程短提交解释成跨进程瞬时原子性。

1. **先修正确性与隔离：**R01、R02、R03、R04、R05、R08。优先把已接纳结果、未知提交、过期/拾取终态和重试循环做完整，不先扩大并发掩盖错误。
2. **再补多人基本能力与输入权威：**R06、R07；Player AOI 的协议研究和内存架构可以分别推进。
3. **收敛长期运行成本：**R09、R10、R11、R12、R13、R14，同时把公共 PG I/O 改为真正异步并接观测。
4. **集中验证：**先双角色故障隔离/原子性，再百人混合负载和长时间运行。保留既有普通资产异常退出回退窗口；不把它误报为缺少 PG WAL，也不擅自改成每次玩法同步刷盘。

本次没有重复提出已经完成的“所有角色先占 PG 连接再等自己资产门”旧问题，也没有把有限池本身等同于全服大锁。新池分流、每角色版本和冻结批次仍应保留。

## 2026-10-13框架/组件对比（历史，原推荐已退役）

以下保留审查时的对比与官方来源，供历史查证；不是当前引入清单或新的实施授权，版本描述也未在本次文档整理中重查。最新方向是复用现有C#/.NET 8成果、按五服务职责拆分，借鉴AzerothCore的内部执行机制；没有选用Orleans、Akka.NET、SuperSocket或ET替换当前服务端。框架也不自动提供资产原子性、防重复、跨服务完成或低延迟。

| 当时对比对象 | 审查时讨论的位置 | 历史取舍与来源 |
| --- | --- | --- |
| **OpenTelemetry .NET + Npgsql instrumentation** | 请求、角色入口、场景Tick、保存、PG、出口分段追踪 | 当时Npgsql为9.0.5，报告建议补分段诊断；本记录不表示组件已引入。自定义admission/等待仍需埋点，语义/配置按实际版本锁定，不记录凭据或敏感参数。[Npgsql tracing](https://www.npgsql.org/doc/diagnostics/tracing.html)、[metrics](https://www.npgsql.org/doc/diagnostics/metrics.html) |
| **System.Threading.Channels** | 角色mailbox、保存完成事件、网络单写者有界队列 | 审查时项目已有该.NET标准组件。配额、公平性、生命周期和准确完成语义仍须由业务契约提供；当前五服务方案复用既有队列成果，不等于框架替换。[官方说明](https://learn.microsoft.com/en-us/dotnet/core/extensions/channels) |
| **Microsoft Orleans** | 角色/账号Grain、调度与持久化适配 | 原中期试点评估建议已退役，未纳入当前选型。审查时指出非重入Grain等待数据库仍阻挡本Grain后续请求，重新适配关系表/事务成本较高；该对比不能替代五服务跨域协议。[概览](https://learn.microsoft.com/en-us/dotnet/orleans/overview)、[调度](https://learn.microsoft.com/en-us/dotnet/orleans/grains/request-scheduling)、[持久化](https://learn.microsoft.com/en-us/dotnet/orleans/grains/grain-persistence/) |
| **Akka.NET** | Actor、mailbox、监督与dispatcher | 当时作为Actor框架候选比较，未选用。报告指出默认mailbox/投递语义需另补有界准入和业务幂等，Reliable Delivery确认不等于PG事务恰好一次；不再作为Orleans备选推荐。[mailbox](https://getakka.net/articles/actors/mailboxes.html)、[dispatcher](https://getakka.net/articles/actors/dispatchers.html)、[可靠投递](https://getakka.net/articles/actors/reliable-delivery.html) |
| **SuperSocket 2** | 网络拆包和连接管理 | 当时对比其PipelineFilter能力，未选用。Impact握手、RC4、字节布局及ACK顺序仍须保留；网络框架不负责场景/角色资产正确性。[官方协议过滤器文档](https://docs.supersocket.net/v2-0/en-US/Implement-Your-PipelineFilter) |
| **ET** | C#游戏服务端模块、Actor/mailbox参考 | 当时作为架构参考比较，未整套引入。其整体客户端路线与封闭Impact客户端适配不同，不能用示例替代当前协议、PG资产契约或资源证据。[官方仓库](https://github.com/egametang/ET) |

当前实施目标以[五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准：保留PG与规范静态SQLite，复用角色顺序、Map实时内存、固定批次、严格恢复根和有界传输。AzerothCore的auth/world默认结构只作内部机制参考，不是Gateway/Login/Game/Map/Archive已实现的证据。不保留“中期评估Orleans”的推进路线，也不因服务拆分自动增加外置MQ或第二业务数据库。

本次整理仅更新文档定位和过期建议；不安装框架、不变更包锁、不实施五服务、不运行编译/测试/服务。源码中仍有效的同进程保护须在迁移期间保留，直到替换的值契约、故障解析与共同成功出口经过对应验证。

## 2026-10-13交付及待验证状态（历史）

- 交付：本报告、文档目录入口、全仓源码清单及后续关键证据核对记录。
- 业务源码修改：无；运行数据库修改：无；编译/测试/压测/部署：均未执行。
- 审查完成时R01–R14尚未修复；同日后续R01–R05、R08已推进，见本文顶部修复记录，其当时边界仍保留。本页没有复查全部后续修复或重新验收；当前状态读对应实施记录。本报告不宣布多人MMO或五服务已验收，不以源码推导代替双客户端结果，也不以历史静态审查作为当前安全认证。
