# 任务链 PostgreSQL 高频访问审计（2026-10-12）

> 时点校正：本文核对的是后续00:28更新前的PID7272快照。当前运行已更新为30368，见[部署报告](../implementation/combat/combat-equipment-snapshot-20261012.md)。后续[提交后通知与内存调度](../implementation/quests/quest-event-notifications-20261012.md)已处理前三项P0并完成所选验证，尚未部署；原静态清单失败保留。下表为修改前问题证据，其余重复读取仍待处理，不能继续宣称所有条目未改。

后续进展：用户授权后，前三个P0已通过[提交后通知与到期门禁](../implementation/quests/quest-event-notifications-20261012.md)改造，未部署。以下保留改造前审计快照，不能作为改造后仍每秒扫描的结论。

已确认有必要优化：空闲场景事件轮询、等待期读取任务历史、传送纯查询拿角色写锁、进度发包重复读取，以及无任务掉落的死亡仍读库存/刷新目标。
本轮是当前C#源码和运行身份只读审查，未修改业务实现、配置、数据或进程；不是PG实测吞吐、在线容量或客户端/V15算法证据。
业务为Npgsql/PostgreSQL，静态定义仍为只读SQLite Catalog。连接池已复用，但同步Store仍等待驱动异步调用完成。

## 热点与优先级

| 优先级 | 入口 / 触发 | 已确认的访问 | 改造方向 |
| --- | --- | --- | --- |
| P0 | `AdvanceQuestSceneEventsAsync`，250ms会话tick内 | 每秒分别调用传送Pending、道具PendingSceneEvents、任务Pending。配齐三个Store时，即使全为空也进入3个事务，至少3次归属查询+3次pending查询。 | 会话恢复统一加载根；新增事件在事务提交后通知会话重载，调度在内存；重连/失败重新恢复。先合并读取，再用变化通知收敛空轮询，不能只拉长TTL导致新事件迟到。 |
| P0 | `SceneTransferStore.Pending`，每秒轮询 | 纯查询使用默认写事务；`RequireOwner`在PG进入 `SELECT ... FOR UPDATE`，没有待处理传送也会锁角色行。 | 使用明确只读快照，保留归属校验；创建/完成仍用写事务。PG夹具持角色写锁时验证纯Pending不等待。 |
| P0 | 非空 `questSceneRuns` 的每个tick | 在 `Schedule.TakeDue(now)` 前调用GetAll读取整份任务状态；事件尚未到期也读PG。理论每秒4轮，实际受I/O耗时影响。 | 在读取任务状态前判断是否有到期工作；到期批次保持原快照与执行顺序，等待期不读库。 |
| P1 | `SendQuestProgressAsync`，每个改变的Active/Ready任务 | GetAll、ReadObjectives、ReadInventoryGoals分别进入3个只读事务。没有送收物附加查询时，至少8条业务SELECT：归属/任务、归属/计数、归属/任务/容器/物品；库存目标先读全任务和全背包，之后才筛选当前任务。 | 提交回执携带对应发布投影，或一次只读快照取得整批发布数据；整批只计算一次已完成数量，避免逐任务查全历史/背包。 |
| P1 | `RecordOwnedDeathInTransaction`，直接击杀/采集死亡 | 非重复、非工具移除死亡先读库存，再查掉落目标；没有匹配任务掉落也再次读库存，返回前后快照。Host仅据两个快照非空就设inventoryChanged并RefreshQuestGoals。 | 先筛掉不匹配的掉落目标，再按需要读库存；无库存变化不触发库存发布/目标刷新。真实入包/满包落地/数量限制保留同事务入口。 |
| P1 | `RecordEvent`，击杀/对话事件 | 每个活动任务先ReadCounts再筛是否匹配，不相关任务也查询计数；匹配更新后ReadFacts又读计数、任务历史、Profile/货币和库存。 | 静态目标先匹配，再读计数；同事务批量读取必要事实。批内数据发生变更时按阶段更新/失效，不能拿旧库存判断后续掉落。 |
| P1 | `RefreshActive` + `RefreshQuestGoalsAsync` | 库存、等级、Buff变化及NPC交谈触发。RefreshActive始终进入角色写事务、逐活动/Ready任务读取事实，无状态变化也提交；随后另读库存目标和全任务，再逐变化任务重复发布查询。 | 共用事务内事实、整批返回投影；增加权威变更版本减少重复刷新。若用只读预览，写事务仍必须重验，不能依赖旧缓存决定交付。 |
| P2 | NPC候选任务及后续衔接 | 每个PreviewAcceptance另开事务；ReadFacts已读任务历史，Preview又读一次。当前默认主武器身份回调再次读Profile/货币。 | 同一NPC候选共用只读快照做纯规则筛选；实际接取/交付在写事务重验。已读Profile供默认身份提供者复用，保留自定义后端边界。 |
| P2 | `ReadClientSnapshot` / `ReadInventoryGoals` | 每活动任务分别ReadCounts；送收物目标重复查询同任务计数；没有库存目标也先读完整库存。 | 一次读活动目标计数并分组，只在需要时读取库存；历史、目标和禁用分支保持同一一致性快照。 |

“3个事务/至少8条SELECT”是源码路径计数，不含BEGIN、连接准备或事务结束，不等于网络往返次数。
100个配齐三个轮询Store的存活会话，在这一代码形态下仅空闲扫描就约300次事务入口/秒；这是理论放大例子，不是实测负载或容量结论。

## 已有优化和原子性边界

- 当前源码 `RecordOwnedDeaths` 已按有界批次提交，默认16；无记录/无本玩家击杀直接返回，因此空tick不会开死亡结算事务。
- 库存/等级/Buff观察已有变化判断，并非每250ms无条件RefreshActive；等待计时读库来自另一条场景事件链。
- `ClientQuestCatalog`定义和 `SupportedAtNpc`静态资格已缓存，玩家状态和前置仍实时验证。
- 无匹配任务的死亡回执防止旧死亡在接取后重放，不能为减写直接删除；提交后的发送失败不能重发奖励。
- 接取/交付扣物、入包、货币、经验、状态和防重继续同事务；延迟保存不能破坏掉线恢复和奖励唯一性。
- 计数已有 `(character_id,mission_id,source_slot)` 主键路径。先减重复读取，再按实际SQL/EXPLAIN评估索引。

## 输入延迟

`TickRecoveryAsync`和`HandleAsync`持有同一会话 `operationGate`；任务Store同步等待PG时，同角色移动、技能和交互也排队。
请求前后各检查一次死亡，但有新死亡才结算，不能把调用次数直接当事务次数。
进一步异步解耦应使用现有权威提案/提交边界，不能把这些Store直接放进无序后台任务。

优先顺序：空闲/等待期读库及只读写锁 → 事件事实/发布投影合并 → 只读运行采样后决定异步提交和索引改造。

## 运行身份与范围

核对运行指针、实际PID和DLL哈希：PID7272仍运行，
DLL `work/runtime/server/fdc4fecf604a4e9d99efa79121856b65/Impact.Server.dll`，
SHA256 `eeb80fea2d5204db4c40829e6e38096866f326c6f38bfc60b7638a57a48dceb5`，与指针匹配。
仍是PG切换快照；[死亡批次/临时属性优化](../implementation/services/business-high-frequency-write-optimization-20261011.md)和
[登录/地面掉落读取优化](../implementation/tools/postgres-login-ground-optimization-20261011.md)均源码交付、尚未上线。源码收益不能算成当前实机收益。
本轮未访问PG业务表、未压测、未改业务或运行数据，也未运行模块/全量测试。

主要源码：`Hosting/ZoneSession.cs`、`ZoneSession.Quests.cs`、`ZoneSession.QuestSceneEvents.cs`、`ZoneSession.SceneTransfers.cs`；
`Persistence/NativeQuestStore.cs`、`QuestSceneEventStore.cs`、`SceneTransferStore.cs`、`ItemSceneEventStore.cs`、`InventoryStore.cs`、`BusinessDatabase.cs`及`BusinessConnection.cs`。
