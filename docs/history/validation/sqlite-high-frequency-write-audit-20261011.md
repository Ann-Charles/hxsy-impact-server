# 除实时血量外的 SQLite 高频访问审计

> 历史审计：下方各表按当时源码记录，已被后续优化部分替代。当前处理/剩余项及最新运行身份见[10月12日数据库问题](../implementation/tools/database-operation-issues-20261012.md)；原行号、哈希及失败证据保留，不能将历史缺口直接列为当前未处理项。

最新实现见[高频写入续批](../implementation/services/business-high-frequency-write-optimization-20261011.md)：Fury临时属性不落库、经验Profile单批合并、普通奖励/任务死亡批次、场景过期掉落维护、静止位置去重。下方首次PG复核及20:59表格均为此前快照，药剂到期进度仍保留必要保存；本轮未更新运行服。

## 2026-10-11 PG 切换后的状态复核

下文20:59审计是修改前证据，不代表当前实现。此次逐调用链核对当前源码，未重新压测、重启或修改业务代码；此前迁移及对应模块验证见[PG切换记录](../deployments/postgres-runtime-cutover-20261011.md)。

| 原问题 | PG首轮复核时源码状态（历史） | 当时剩余边界 |
| --- | --- | --- |
| 持久Buff受无关变化触发整批重写 | 已优化。`CandidateCombatEffectRuntime.PersistentRevision(entity)`按owner的持久集合记录版本，只比较effect/level/stack/expiry；`SharedSceneEventState.PersistPlayerItemEffects`使用此版本；`ItemSceneEventStore.SynchronizePersistentItemEffects`只删移除项、更新变化项。无差异不进入写事务。 | 250ms检查仍在，真正增删、叠层、到期变化仍需保存；场景内同步持久化等待尚未全部解耦。 |
| 任务SELECT占写者入口 | 已优化。`PendingSceneEvents`、`QuestSceneEventStore.Pending`及`NativeQuestStore.GetAll/ReadClientSnapshot/ReadObjectives`显式使用`deferred:true, readOnly:true`；PG只读事务不加角色FOR UPDATE锁。 | 查询及连接租用成本仍在；实际任务状态修改仍走写事务。 |
| 战斗无修改仍占写事务 | 已优化无修改路径。`Recalculate`及`CommitWeaponWear`复用`BusinessDatabaseTransactions.CommitIfChanged`：先只读预览，变化才关闭读事务、开启写事务并重读验证；无消耗技能资格、空手和普攻资格使用只读事务。 | 真正耐久、属性及消耗修改仍需事务；此项不代表战斗不查询数据库，也不宣称所有技能消耗路径已验收。 |
| Fury临时档位属性写JSON | 尚未分离。有效档位效果仍经公共`Recalculate/SaveAttributes`保存变化后的属性JSON；相同结果已由无修改预览避免写入。 | 临时属性与持久成长/装备状态分离仍待处理。 |
| 持续药剂恢复 | 部分优化。`AdvanceRecoveryAsync`在无恢复或未到期时直接返回，普攻前空检查不再调用Store。 | 到期时仍保存剩余次数/下次时间，保证重入和恢复进度。 |
| 逐怪击杀结算 | 仍逐死亡结算，奖励、防重及任务修改仍写库；`MonsterRewardStore`仍有逐结算过期掉落DELETE。 | 统一有界结算批次及独立过期维护尚未完成，不可仅因PG切换宣称已优化。 |
| 位置保存 | 保留移动期间至少5秒间隔和退出强制保存。 | 未增加位置未变化去重或共享保存批次。 |

PG切换消除了SQLite单写者瓶颈，但上述真实业务写入、同角色/账号行锁等待、连接池排队和同步数据库调用的成本仍在；在线容量与实际事务频率没有由本次源码复核得出。

审计时间：2026-10-11 20:59（Asia/Shanghai）。状态：下述触发链、SQL 和限频措施已从当前工作区源码确认；实际运行服每秒事务数、写入耗时和锁等待尚未测量。血量缓冲／checkpoint 正由另一项工作修改，本次不修改实现、不重启运行服、不宣称该工作已验收。

这是本地 C# 服务端实现审计，不涉及客户端字段、协议或 V15 算法的新结论。业务写入进入业务 SQLite；当前静态资料库通过只读 Catalog 查询，不能把这里的业务写入称为资源库写入。源码清单及 SHA-256 保存在忽略目录 `work/exports/server/sqlite-write-audit-20261011/source-manifest.json`，行号为本次观察值。

21:05后续：[HP内存权威与合并保存](../implementation/services/player-health-checkpoint-20261011.md)已完成源码及定向验证，未部署。该工作顺带给`AdvanceRecoveryAsync`加了无恢复／未到期直接返回，以下20:59空恢复调用的发现保留为修改前证据；其他审计项没有因此自动完成。

## 需要优先处理的路径

| 优先级 | 路径与触发 | 实际写入／占锁范围 | 当前判断与建议 |
| --- | --- | --- | --- |
| 高 | `ZoneSession.QuestSceneEvents.cs:46` 的 `CheckpointSelfItemEffects`，由 250ms 会话定时器调用；效果运行时 revision 变化才保存 | `ItemSceneEventStore.cs:199` 每次开启即时事务，DELETE 当前角色全部 `restore_without_once=1` 的 `character_scene_buffs`，再为每个持久化实例 INSERT/UPSERT | 有 revision 去重，但依据整个 runtime 的 `AttributeRevision`，不是持久化集合自身的版本。非持久化效果、其他 owner 或周期执行变化也可能令持久化集合原样重写，集合为空也会进入事务并执行 DELETE。优先改为持久化实例专属脏版本／差量保存，删除也必须纳入脏集合。 |
| 高 | 普攻接受前重算属性，攻击资源阶段；技能接受时、首次命中时验证／耐久处理 | `PlayerWeaponResourceStore.Recalculate:14`、`CommitSkill:47`、`CommitUnarmed:81`、`CommitWeaponWear:151` 开启即时事务，读取角色与库存；属性不同才 UPDATE `character_progress.profile_json`，耐久命中才 UPDATE `inventory_items` | 高频进入事务并不代表每次都有磁盘写入。`Program.cs:51` 使用当前默认耐久候选概率 3%，不能说每刀必扣耐久。无武器与技能接受的验证也使用即时事务，即使最后完全无修改仍占写者入口。优先让无修改资格检查使用只读／延迟事务；真实耐久和装备变更仍在公共资源事务中提交，不能丢失实例版本和归属校验。 |
| 中高 | Fury 档位变化、清理时重新计算属性 | `SharedScenePlayerFury.cs:249` 仅在 `EffectCommands.Count != 0` 时调用 `ZoneSession.WeaponClasses.cs:21` 的 `Recalculate`；属性有变化则更新角色 JSON，包括派生属性和百分比 | Fury 数值增加、衰减主要在内存，不能描述为每次怒气跳动都落库。档位切换的临时增益会进入属性持久化，应评估持久装备／成长属性与运行时效果分离，保持公共属性算法和原计算阶段。 |
| 中 | 药剂持续恢复到期，以及普攻／使用物品前主动推进恢复 | `ItemUseStore.Advance:267` 每次进入即时事务；每个到期 recovery 更新 `remaining_ticks/next_tick_utc_ms`，最后一次 DELETE。HP 写入属于正在改造的另一项工作 | 定时器每 250ms 检查，只有 `nextRecoveryUtcMs` 到期才调用恢复；不能说每 250ms 都 UPDATE recovery。普攻前 `ZoneSession.cs:963` 仍无条件调用 `AdvanceRecoveryAsync`，无恢复或未到期时也会读取并占锁。优先避免无到期工作的入口；恢复进度的离线补算、消耗物品和防重复恢复保证需要保留。 |
| 中 | 每次本人击杀的任务事件及普通怪奖励结算 | 任务事件 INSERT 防重回执，即使没有匹配任务也保留；匹配时写目标计数和任务状态。奖励另有事务，写经验／角色 JSON、经验审计、奖励回执及库存／地面掉落 | 250ms 定时器消费死亡通知，空轮询不等于每轮写库；按死亡实例去重。同一次击杀通常有任务和怪物奖励两条事务。群杀可瞬间产生大量写入，优先评估同一次死亡的公共结算／事务复用或有界批次；不能简单延迟钱、经验和物品而破坏防重复发奖。 |
| 低 | 移动请求后的地点保存 | `ZoneSession.SaveLocation:1535` 限制至少间隔 5000ms；每次 UPSERT 一条 `character_locations`，下线强制最后保存 | 已限频，连续移动通常每角色最多约 0.2 次/秒，另加下线／传送／GM 保存。不是逐移动包保存；可再增加位置未变化去重或共享批次。 |

### Buff 重写为什么会被无关效果触发

`CandidateCombatEffectRuntime.cs:188` 的 `PersistentSnapshot(entity)` 只筛选该 owner 的持久化实例，但 `:209` 的 `AttributeRevision` 返回整个 runtime 的 `revision`。`CreateProposal` 提交任何成功 proposal 都在 `:487` 增加该 revision，包括周期推进和其他 owner 的状态改变。

`SharedSceneCombatControls.cs:283` 已按 `NextAt` 避免空 tick 推进，因此本次没有发现“静止且完全没有效果变化仍每 250ms 保存 Buff”的固定循环。问题是“运行时发生变化，但该玩家持久化集合没有变化”仍可能保存；250ms 是检查周期，不是已测量的写入频率。若每个检查周期都有 revision 变化，这条 checkpoint 路径可能接近每角色每秒 4 个事务，显式增删 Buff 的事务还另计。

### 攻击相关事务的具体层次

`ZoneSession.cs:963` 先推进物品恢复，`:973` 附近刷新武器属性，再读取库存。普通持武器路径先调用 `ValidateOrdinary`，到实际攻击阶段调用 `CommitOrdinary`；`ValidateOrdinary` 当前已经使用 `deferred:true`，不能把它计为即时写事务。技能接受调用 `CommitSkill`，首次合格命中调用 `CommitSkillHit`，不是每个多段切片重复扣耐久。

`PlayerWeaponResourceStore.AttributesDiffer:243` 已避免属性完全相同的 UPDATE；真正变化才经 `SaveAttributes:290` 更新角色 JSON。其比较也包含 CurrentHp，这部分及攻击／技能资源边界的 `CheckpointHealth` 屏障与在途血量改造重叠，需由该工作一起核对，不在本次另外修改。

## 只读轮询也有写锁争用

以下入口执行 SELECT，但使用无参数 `BeginTransaction()`，没有显式启用 `deferred:true`，会进入 Microsoft.Data.Sqlite 的即时事务路径。应与“实际修改行／磁盘写入”分别计数：

- `ItemSceneEventStore.PendingSceneEvents:223`、`QuestSceneEventStore.Pending:57`：`AdvanceQuestSceneEventsAsync` 每秒扫描待办根事件；配置了相关服务时，即使没有待办也会调用。
- `NativeQuestStore.GetAll:142`：存在活动场景事件队列时，每 250ms 的处理会读取任务状态，即使当前事件尚未到执行时刻。
- `NativeQuestStore.ReadClientSnapshot`、`ReadObjectives` 等相同模式：按消息／刷新调用，不是固定每 tick 写入；仍值得逐入口改为真正只读的快照事务。

前两类即使没有实际 UPDATE，也可能与血量批次、耐久、奖励事务争用 SQLite 的写者入口。`BusinessDatabase.Open:8` 当前普通连接默认超时 10 秒；多个同步事务还在场景 gate 或会话 operationGate 内执行，锁等待可能拖延共享场景／会话处理。这里只确认阻塞机会，没有据此断言现在发生了 10 秒停顿。

已改善的对照：`InventoryStore.Get`、`CharacterProgressStore.ReadListProgress` 以及 `ServerRuntimeConfiguration.Read` 已显式使用延迟事务；`CharacterProgressStore.GetOrCreate` 仍保留即时事务，不能把整个 Progress Store 都算作只读优化已完成。配置 `Capture(tx)` 读取内存快照，不在每个业务事务里再写配置。静态 Catalog 的资料查询不能算作这些业务写入。

## 正常事件写入与后续边界

快捷栏每个更新请求 UPSERT 一格，没有相同 value 的 SQL 去重条件，但没有发现按键施法每次自动保存快捷栏的路径。购买、强化、入包／扣物、钱包、任务接交、传送出入口与场景事件完成是动作提交，频率由实际动作决定，需要保持公共事务的原子性。

打怪奖励还在每次结算执行全局 `DELETE FROM ground_treasures WHERE expires_utc_ms <= $now`。这是额外的逐击杀 SQL，不保证每次都删除行；可评估把过期清理改为有界维护任务，同时领取资格仍检查到期时间。任务事件回执、怪物奖励回执和经验审计记录持续增长，属于长期体量与保留策略问题，不能在没有防重生命周期约束时直接清理。

建议改造顺序：持久 Buff 专属脏版本／差量 → 高频只读入口解除写锁 → 攻击无到期恢复／无修改属性事务 → Fury 临时属性与持久状态分离 → 保持防重保证的死亡结算批次 → 地点共享批次与回执保留策略。

## 本次验证与未完成项

验证方式为逐调用链阅读和 SQL 对照，涵盖会话 250ms 定时器、每秒任务扫描、移动、普攻、技能首命中、Fury、持续恢复、死亡任务和奖励结算。没有执行全量检查、测试负载、运行库写入、迁移或服务更新；没有新增生产代码，因此不运行生产复用检查或模块业务测试。文档修改执行限定文件 `git diff --check`。

实际压力仍需按事务入口统计次数、修改行数、耗时与 busy/locked 等待，并在空闲、连续普攻、周期 Buff、群杀四种场景做对应模块的短采样。不能仅用 WAL 文件大小、定时器频率或源码中 UPDATE 的数量推导运行服吞吐。
