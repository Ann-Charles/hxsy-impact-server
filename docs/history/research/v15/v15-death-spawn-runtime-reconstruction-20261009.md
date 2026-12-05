# V15 死亡清理、实体寿命与生成器边界（B12）

日期：2026-10-09。只读研究；本批未修改生产源码、规范资料库、字段字典、协议编码或 IDB，未打开其他 IDA 数据库。

**已确认：**ZoneServer 在死亡时先停 AI/战斗，再安排 type36 清理事件。事件基础截止为当前时间加 0.5 秒，第一次执行先发送生成点死亡报告；普通非 Boss 同次注销实体，Boss 则把同一事件延至执行时刻加 30 秒再注销。新闭合的队列只按截止执行和重入；它不消费 `MaxAmount/RebornSeconds`，不能用作普通补刷算法。

**当前可接入：**共享世界的死亡提交、关系清理、独立尸体清理期限，以及具备明确出生资格实体的限时寿命候选。**仍缺：**Mission 侧死亡/失败报告的非空消费者、生成器活体数量、下一次出生排期与事件启停。不能把死亡实体恢复满血、AOI 重新显示或按一个 placement 固定刷一只称为完整生成器。

S002 当前 391 条基本布置中有 63 条数量字段大于 1，数量合计为 574；现实现为 391 个实体。14 条正值寿命布置全部 col14=0，仍应等待事件启用，不因接寿命模块而解除生成门控。

## 样本、方法与覆盖

| 对象 | 身份 |
| --- | --- |
| V15 参考包 | ZIP SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 实际 IDA 输入 | `ZoneServer`，ELF64，image base `0x400000` |
| V15 模块 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| Impact `game.bin` | 18.0.1.58，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

先执行 `uv run --frozen task ida:check -- --port 13338`，成功后使用 `task ida:read -- <job.json> --port 13338`，显式访问 `http://127.0.0.1:13338/mcp`。新 `input-identity.json` 核对实际模块、基址与完整输入哈希。没有查询或推测 Mission 的 MCP 端点，没有切换/关闭现有数据库。

本批先完整读既有[生成定义与寿命](v15-spawn-definition-reconstruction.md)、[出生与注销](v15-monster-spawn-reconstruction.md)、[场景事件边界](v15-scene-spawn-event-reconstruction-20261009.md)，以及死亡报告相关旧 raw，再补同端点实际消费者。以下地址均是上表 V15 ZoneServer 的 VA；RVA=VA−`0x400000`。旧内存偏移和旧内部消息宽度不代表当前 Impact 布局。

新 raw 目录：`work/exports/v15-server_ff7e039fe330/death-spawn-runtime-20261009/`。`response-integrity.json` 保存 19 份 MCP 响应的哈希、覆盖、错误与当前源码快照哈希。`AddUpdateEvent` 反编译在 `0x93D678` 失败，原响应保留；同端点完整 74 条汇编补足。`KilledBy` 新读为 60 条生产窗口，完整控制流复用同哈希的既有 398 条汇编，不将窗口称为全函数。

| 函数/契约 | VA | 本批实际阅读范围 |
| --- | --- | --- |
| `CBiology::KilledBy` | `0x940280` | 旧 B01 全 398 条汇编；新 `killedby-report-event-producer-asm.json` 的 180..239 窗口 |
| `CBiology::Die` / `ILifeEntity::Die` | `0x946620` / `0xA3B270` | 复用 B01 完整反编译 |
| `CEventEradicateMonster` 构造 / Execute | `0xD06D00` / `0xD067F0` | 复用 B01 完整 55 / 152 行 |
| `CBiology::EradicateMonster` / `CNode::UnRegMonster` | `0x949490` / `0xA558B0` | 复用 B01/B02 完整 107 / 87 行 |
| `CRealTimeEvent` 构造 | `0xD1F1A0` | 新完整 24 行 |
| `CBiology::AddUpdateEvent` | `0x93D5A0` | 新完整 74 条汇编 |
| `CSJFramework::PushRealTimeEvent` | `0xD1E110` | 新完整 11 行 |
| `CEventQueue::PushRealTime` / `Dispatch` | `0xD1F2E0` / `0xD1F760` | 新完整 81 / 384 行 |
| type36 `IsValid` / `Continue` / `IsA` | `0x644310` / `0xD06E60` / `0xD06E40` | 新虚表解析和各完整小函数汇编 |
| `CBiology::RemoveUpdateEvent(TypeOfUpdateEvent)` | `0x941BE0` | 新完整 56 行，静态槽分支 |
| `ILifeEntity::Clear` / `RemoveAllUpdateEvent` | `0xA3BAF0` / `0x941B10` | 新完整 63 / 59 行 |
| `CBiology::OnLeaveNode` | `0x93CB70` | 新完整 12 行；特殊模板细节不推广 |
| `MonsterDieReport::Serialize` / Zone `Execute` | `0x7D6120` / `0x7D57A0` | 新全 26 / 1 条汇编 |

复用 raw 分别位于 `reconstruction/batch-01/death-loot/`、`reconstruction/batch-02/spawn/`、`reconstruction/batch-03/spawn-definition/`；本报告补齐旧报告未展开的基础取时、实际入队和 Continue 机制，不重写奖励、位置抽样或场景宏结论。

## 死亡生产与 type36 静态事件

`KilledBy@0x940280` 先检查 `LifeEntityCanDo(action=0)`。普通路径解析 killer/宠物主人，调用死亡触发和死亡召唤，处理组关系，再在 `0x94059F` 调真实虚槽 `+0x178 → Die@0x946620`。Die 取消 AI 更新事件并进入 `ILifeEntity::Die` 的状态/停战处理；后续不是继续用 Roam 计时器等待重生。

`0x9405D8–0x940600` 捕获 server ID、reason=0、killer ID、`mob+0x758` 的生成点 handle，调用死亡清理事件构造，再通过实际 biology vptr `0x11212B0` 的 `+0x80 → AddUpdateEvent@0x93D5A0` 入队。handle=-1 的另一普通路径同样安排清理，只是不关联生成器报告。运行 actor ID 与 handle 分别保存，不能互换。

事件实际 vptr `0x1175CF0` 的 `IsA@0xD06E40` 返回 **36（0x24）**。`AddUpdateEvent` 在 `0x93D5C7–0x93D5CE` 按 type35/36 分支处理：

```text
index = event.type - 35
if index in {0,1}:
    slot = owner.StaticUpdateEvents[index]
    if slot != null:
        log existing static event
        slot.active = false
        release slot reference
    owner.StaticUpdateEvents[index] = event
    retain event reference
else:
    retain in owner ordinary UpdateEvents list

Framework.PushRealTimeEvent(event)
```

静态事件数组指针在 owner+`0x10`；type36 是 **数组第 1 槽**，不是 owner 普通事件链表。旧事件会被置 active=false，队列仍可能持有其引用，但执行前 `IsValid` 检查使其不再 Execute。由此可参考“每实体一个当前死亡清理任务”的本地约束；这不是跨进程持久化幂等或可靠重试证明。

Execute 注销前在 `0xD069A9` 调虚槽 `+0x88 → RemoveUpdateEvent(TypeOfUpdateEvent)@0x941BE0`，参数36。该函数静态分支清 active、释放并置空同一槽（`0x941CA2–0x941CB7`）。`IsValid@0x644310` 与 `Continue@0xD06E60` 均直接返回 event+`0x22` 的 active byte。

## 本地时钟、截止队列与两阶段清理

`CRealTimeEvent(true)@0xD1F1A0` 在必要时更新 `ICurrentTime`，将 `Timer` 的秒/微秒复制到事件+`0x10/+0x18`。`CUpdateEvent` 再将 active+`0x22` 设为1。死亡事件构造在 `0xD06D84` 加 500000 微秒，并以 1000000 作商/余数规范化。因此 **0.5 秒从构造时的基础实时时刻起算**，不从 AOI 移除或首次队列执行起算。

`PushRealTime@0xD1F2E0` 保持最早截止在堆首，比较先秒、后微秒。`Dispatch@0xD1F760` 以截止不晚于当前时间为 due，检查 IsValid 后调用 Execute；只有 Continue 为真才重新加入堆。重新加入先暂存在独立容器，到本轮 due 循环结束后合并，避免同一次 Dispatch 无限执行未推进的事件。函数还有未推进截止的诊断；没有消费生成点数量或重生秒数。

死亡清理事件可以表达为以下 **V15 控制流程**（省略宠物查找回退、奖励细节和日志）：

```text
OnKilledBy(mob, killer):
    if !CanDo(action0): return
    resolve killerId; run death trigger/summon/group handling
    mob.Die()                       // 停 AI 与战斗关系
    e = EradicateEvent(actorId, nodeRef, serverId, handle, reason0, killerId)
    e.phase = 0
    e.active = true
    e.deadline = constructionNow + 0.5 seconds
    mob.AddUpdateEvent(type36, e)

EradicateEvent.Execute():
    active = false
    mob = lookup(actorId, capturedNode)
    if absent: return
    if phase != 0:
        mob.RemoveUpdateEvent(type36)
        mob.EradicateMonster()
        return

    phase = 1
    if handle != -1 && MissionConnection != null:
        send MonsterDieReport(serverId, nodeRuntimeId, handle,
                              reason, killerId, mob.pointIndex)
    if killerId != 0 && mob.virtualType == 11:
        preserve existing rewardId; fill only if zero
        mob.GiveReward()

    if !mob.template.IsBoss():
        mob.RemoveUpdateEvent(type36)
        mob.EradicateMonster()
    else:
        active = true
        deadline = actualExecutionNow + 30 seconds
```

普通清理最早是构造后0.5秒，实际执行可以更晚；Boss 的后30秒从 **第一次实际执行时刻** 起算，不是统一死亡后30秒。第二阶段不再次发报告或给奖励。既有[Hunt/Return 研究](v15-hunt-return-runtime-reconstruction-20261009.md)闭合旧 `IsBoss` 来源类别4/11；不能把30秒用于所有可攻击对象，也不能将旧类别直接当当前官服规则。

报告发送在普通注销 **之前**，也在 Boss 尸体延迟 **之前**；是否成功送达、连接断开后的补报、生成器何时减少 liveCount、何时起算重生，均未由本地事件证明。同一事件 phase 是内存内一次阶段门控，不能据此声称完整事务幂等。

## 报告契约与注销职责

`CNC_ZM_MonsterServerMonsterDieReport::Serialize@0x7D6120` 的完整汇编纠正了反编译的无符号强转表现，实际写入顺序为：

| 对象偏移 | 旧内部字段 | 原生 serializer 类型 |
| --- | --- | --- |
| `+0x22` | server ID | ushort |
| `+0x24` | node runtime ID | ushort |
| `+0x28` | generator handle | int32 |
| `+0x2C` | reason | char |
| `+0x30` | killer actor ID | int32 |
| `+0x34` | point index | signed short |

这些是 **V15 Zone→Mission 内部契约**，不分配当前 Impact RMI ID，不复制成当前客户端消息。普通 KilledBy reason=0；既有 BornMonster 位置失败分支发 reason=1、killer=0。同一报告承载出生失败，不能把每份报告都作为战斗死亡、奖励或尸体清理。reason 枚举全集仍未恢复。

Zone 中同类 `Execute@0x7D57A0` 本批完整读到唯一指令 `rep retn`，不是非空消费者。B10 已由 `main@0x4073DF–0x407419` 的实际连接字段闭合目标为配置中的 MissionServer；类名含 MonsterServer 不代表已经研究了另一个独立同名进程。

`EradicateMonster@0x949490` 首先通过真实虚槽 `+0xD0 → ILifeEntity::Clear@0xA3BAF0` 清理附属状态与全部战斗关系。Clear 的虚槽 `+0xA0 → RemoveAllUpdateEvent@0x941B10` 将静态数组和普通事件链表的 active 清零并释放；这与暂停巡逻或只清一个目标不同。随后：

```text
UnRegMonster(node, actorId)           // 非 dummy node
erase global actor index
remove all seen relationships
OnLeaveNode(mob)
node.OnLeaveHere(mob)                // grid / 节点关系
release node reference
destroy mob
```

`UnRegMonster@0xA558B0` 擦除 actor 索引、type11 占格、ZoneMonster 子索引及其移除通知，减少 **node+0x220 的 MobIDIndex 数量**。它没有使用生成点 handle、MaxAmount、RebornSeconds，没有调用下一次 BornMonster。节点实体计数不能冒充生成器 liveCount。`OnLeaveNode@0x93CB70` 另有旧特殊模板10045清三个节点字段的支路，本批不将其推广成普通死亡重生逻辑。

## 已出生实体的限时寿命

这部分复用 B03 已读代码，与本批队列相衔接：

- `RebornInfo` col13→int32+`0x44`，正值在 incoming Reborn 成功后设置 monster 标志 mask`0x02`、清 AI+`0x19C/0x19D`，写 AI deadline+`0x114 = low32(Timer.tv_sec)+lifetimeSeconds`（`0x8234BC–0x8234F0`）。
- 普通虚类型11的期限检查还有 monster+`0x104` mask`0x04` 与 AI 标志门槛。比较严格为 `signExtend(int32(deadline)) < now.tv_sec`，相等尚不触发。
- permission 允许后调用 `KilledBy(null,false,0)`，进入本批 type36 清理链；没有直接补刷下一只。permission 拒绝时继续当前消息/FSM，未读到清掉期限。

可接的本地候选应让寿命属于 **一次出生的实体 generation**，由统一死亡入口处理。以 .NET 单调 elapsed 保存期限是本地实现选择；若改为 `>=` 或小数秒触发，也必须标明与旧整秒严格小于的差异。不要复制旧低32位墙上时间溢出行为。

普通类型、state permission、活动宏、特殊期限位尚不能覆盖全部当前对象。S002 正寿命行当前全部不具备基础出生资格，因此接普通限时死亡模块不能让它们无条件出现。

## S002 当前规范库数量与期限统计

SQLite URI `mode=ro`，先读 `dataset/source_tables/source_layouts/field_dictionary`。来源：`S002.ini` source_id193，`data/scene/S002.ini`，resource hash `24679f16d884470a`，1580总行；SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。biology 470行均30列，globe声明V8。

当前 Impact reader 的原列布局已有证据，业务名称依据 V15 候选；规范字典第4/5/13/14列仍标 unverified，本批未改字典。以下原值统计是当前数据事实，不能单独证明官方补刷算法。

审计 raw：`current-s002-quantity-reborn-lifetime-audit.json`。usable/compiled 分组按既有 `ai-motion-business-20261009/scene-audit-v2.json` 中的原 source row 关联；记录该审计的 SHA-256，未按 SQLite 自增 ID 或模板名分组。JSON 是研究结果，不是运行时并行资料表。

| 分组 | 布置行数 | col4=1 | col4>1 | col4合计 | col13正值 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 完整原始 biology | 470 | 404 | 65 | 656 | 14 |
| Catalog 可用布置 | 459 | 393 | 65 | 645 | 14 |
| BasicPlacement 已生成 | 391 | 328 | 63 | 574 | 0 |

完整原始 col4 分布：0×1、1×404、2×13、3×20、4×14、5×8、6×1、7×8、8×1。Basic 分布：1×328、2×13、3×18、4×14、5×8、6×1、7×8、8×1。Quantity 是候选 MaxAmount，不是当前已经运行的 actor 数。

| Basic 当前交互类型 | 布置/现 actor 数 | col4合计 | 多数量布置 |
| --- | ---: | ---: | ---: |
| type2 可攻击物件 | 38 | 138 | 23 |
| type3 NPC | 300 | 310 | 4 |
| type5 普通怪资料 | 53 | 126 | 36 |

例如原 placement29数量4、placement38数量7；当前仍各建一个 actor。不能只给怪物乘数量，也不能为了补齐574直接把 NPC/木箱无条件复制。生成点到多个 point index、位置范围、出生失败及 liveCount 的消费者仍需要恢复。

| col5原值（候选秒） | raw470 | basic391 |
| --- | ---: | ---: |
| 0 | 374 | 317 |
| 1 | 1 | 1 |
| 2 | 6 | 6 |
| 3 | 4 | 2 |
| 4 | 1 | 1 |
| 5 | 8 | 8 |
| 6 | 21 | 21 |
| 10 | 21 | 21 |
| 20 | 4 | 4 |
| 30 | 3 | 3 |
| 180 | 2 | 2 |
| 3600 | 13 | 5 |
| 108000 | 12 | 0 |

原始 col13：0×456、5×8、6×5、10×1；这14个正值行全部 col14=0。当前抑制53条 InitiallyInactive、14条 EligibilityConditionUnimplemented、1条 InvalidDefinition（quantity0且activation0，先走invalid）。不存在“接寿命后解除14条抑制”的依据。

## 当前共享世界能接的部分与实现前提

本次源码快照见 integrity。`SharedSceneInstance` 已权威保存 HP、目标 lease、实际伤害 hate 和 Dead AI；`CommitHealth` 只在HP正→0发一个 `SceneDeathEvent(sequence,actorId,killer)` 返回调用者，清该实体 threats。`UpdateActors` 停止死人巡逻；其余普通 AI 清失效目标并 Return。

当前 dead entry仍永久留在 authority 字典，没有尸体期限、注销、补充队列或新出生 generation。`LocalSceneState` 将非活体排除，`ZoneSceneRuntime` 下次视图更新发送最后HP差值、必要Stop和Remove。2秒 ReentryDelay 属于活实体的显示重入保护；既有HP正/零状态不会由重入复活。

| 可先实现的职责 | 已足够的业务证据 | 本地必须明示/保留的边界 |
| --- | --- | --- |
| 死亡提交与关系清理 | Die / Clear / UnReg / phase36完整链 | 实际damage、current state/permission、奖励事务仍独立；不可假设奖励已接 |
| 延后注销 actor | type36+0.5秒，Boss执行后+30秒 | .NET单调时钟与当前尸体显示方式是本地策略；30秒只用于有映射资格的候选Boss |
| 普通限时寿命 | col13出生写入与普通到期→KilledBy | 只处理已允许出生且普通资格已映射者；任务/活动门控不放开 |
| 新生实体建立 | BornMonster每次独立ID、模板HP、AI和索引 | current编码沿用；位置/pointindex未读者保持受限；不是把Dead AI重新打开 |
| 一placement维护N活体及下一计划 | 尚无非空Mission消费者 | 只能另设明确本地策略，不能称V15还原；Reborn0立即/禁刷/其他含义也未知 |

落地设计建议（**本地接口设计，未提交源码**）：

```text
ActorGeneration = (worldInstance, actorId, birthGeneration)
DeathIdentity   = (ActorGeneration, deathSequence)
ActorLifecycle  = Alive | Dying | Removed
DeathRecord     = identity, finalActorSnapshot, killer, cause,
                  generatorHandle?, pointIndex?, reportPhase, cleanupDeadline
SpawnOutcome    = generatorIdentity, pointIndex, birthGeneration,
                  actorId? or failureReason
```

死亡先同步提交不可再受击/移动及终态快照，取消目标/普通事件和寿命任务；0.5秒候选任务执行报告阶段及清理。新生要建立全新 HP/AI/patrol/threat 状态，不把旧 controller 的 Dead 改回 Roam。旧报告失败 reason1 与死亡 reason0分开进入 generator 接口，AOI移除不通知 generator减活体数。

**必要的视图前提：**若 authority 到0.5秒就从 `actors` 删除而不保留终态记录，落后观察者可能丢最后HP/Stop。当前 transport 只遍历 `snapshot.Actors` 发HP，Remove时也从当前快照找 finalActor。应先提供带 generation/sequence 的终态快照或有界死亡 journal，让每个视图按游标取最终位置/HP，再发当前已确认消息；不能靠“500ms tick恰好赶上0.5秒”保证顺序。无观察者也应完成 authority清理，不能让业务寿命依赖可见性。

若为可玩性先加本地补充模式，需要单独明确最大活体、何时起算、Reborn0、失败重试、取消、instance结束和身份分配规则，并在诊断中标本地策略。仍不能自动放开受任务宏控制的布置。真正 generator 需要独立 enabled/live/pending/failure 状态，而非复用视图entry或死亡actor。

## 精确下一接口与本批停止点

本批新闭合本地调度、静态事件替换/取消和报告serializer；没有新增 Mission 非空消费者。已到确定跨模块边界，因此停止重复 Zone 字符串/偏移搜索。

1. 下一实际输入是 **MissionServer 模块** 中 `CNC_ZM_MonsterServerMonsterDieReport` 的命令注册/非空 Execute，及 Set/Modify/Remove/RebornResult 关联消费者。本批未打开该模块，故不编造其VA；Zone的同类Execute `0x7D57A0` 确为空。Zone Deserialize符号 `0x7D60B0` 可定位契约，但不能代替 Mission 执行。
2. 必须闭合 handle/pointIndex 对应活体和 pending 状态，reason0/1分别如何计数、`MaxAmount/RebornSeconds` 的读取、初次补满、失败重试、死亡/清理/报告哪一步起算，以及启停取消。队列只执行消费者设置的deadline。
3. 已知 Zone 回程入口：`CNC_ZM_ZoneServerRebornMonster::Execute@0x8233C0`、SetRebornResult `0x825D40`、RemoveReborn `0x86D030`、ClearMonsterByHandle `0x60D850`。它们并未闭合上述排期。SetRebornResult的0/1/2不能映射成当前宏5/6/7/8；清掉actor不能映射成停generator。
4. 当前 `Event_If_Monster` / `Event_RebornMonster` 的实际参数消费者和 col14首次读取/写回仍缺。B10已经记录真实宏原文及连接来源；本批没有凭旧布尔或任务编号补造当前条件。

完成状态：**V15 Zone 普通死亡→本地截止调度→报告→权威注销已闭合；限时寿命已有可参考链；真正生成器数量/补刷/启停待Mission非空消费者。当前统计与源码差距已核对，未改生产。**
