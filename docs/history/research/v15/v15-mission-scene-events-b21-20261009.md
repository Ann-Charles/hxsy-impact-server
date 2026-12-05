# Mission 场景条件、启停与排期消费者（B21）

日期：2026-10-09。本批只读新开放的 V15 MissionServer MCP 和当前规范 SQLite；没有修改生产、测试、资料库或运行服务，在线游戏未重启。

**生成启停和事件参数已经有真实 Mission 消费者。** `Event_RebornMonster` 第二参数5恢复生成器，其余值暂停；第三参数8另外清除已有实体，其余值保留。`Event_TriggerEvent` 第二参数是整数秒延迟，注册的第三参数未消费。变量属于节点实例，比较模式1/2/3/4分别为≥/≤/=/≠；Variable 模式10减值，其余模式加值，RanDomVariable 是闭区间赋值。

**这不授权在启动时播放全部场景事件。** ServerStart 创建 type8 场景脚本并置初始状态0；每支结果动作位于条件通过后的另一条 transition。825的已知首次入口仍是10218条件对白；411/432的原11生成回调则分别引用885/895。完整链可作为 C# 通用业务候选，未知副作用仍须整支拒绝，不能先扣物再省略后续事件。

## 身份、来源与验证

| 对象 | 本批身份 |
| --- | --- |
| 实际 MCP / 模块 | `http://127.0.0.1:13339/mcp`，`MissionServer`，base `0x400000` |
| MissionServer 完整 SHA-256 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |
| V15 参考包 SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 当前规范库，读取前后相同 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6` |
| 当前 Impact 同样本布局，复用 B14/B18/B19 | `game.bin` 18.0.1.58，base `0x140000000`，`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| S002 原资料 | source193，resource hash `24679f16d884470a`，SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| 当前 Biology 原资料 | source17，V11/71列，SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |

重新读 README、layout 和 reference-policy 后执行独立 `uv run --frozen task ida:check -- --port 13339`，新 identity job 核上述模块及完整哈希；每项新 IDA 查询都显式13339，经 MCP 读取当前已加载模块。没有替换13338会话、直接读 IDB 或猜端口。新原件目录是 `work/exports/v15-server_ff7e039fe330/mission-scene-events-b21-20261009/`。

当前小范围查询先读 dataset、source_tables、source_layouts、field_dictionary，再按原 `client_key` 查询26个事件、9个布置及10218/30607。C_Mission 原key825仍为0行。`canonical-scene-event-scope-b21.json` 是研究快照，不是服务端并行资料源；SQLite 以 `mode=ro` 打开，查询 exit0，前后完整哈希相同。原字段字典没有写回。

除特别标注外，下表 VA 均属上述 MissionServer；RVA=VA−`0x400000`。保存的反编译 metadata 检验完整性；`ScriptEntry` 的500/664前缀与470起完整尾、`ProcessTransitionOutput` 的300/418前缀与280起完整尾联合覆盖。未把单个截断响应称为完整函数。一次 Python locator 的 NameError保留并排除，已用新原件修复；两次本地 job 输出路径/单项数组包装错误在 MCP 握手成功后修正，没有发生端点失效或绕过。

## 文本入口、真实脚本和 typed AST 的区别

实际帮助文本/函数指针 tuple 已从该模块加载内存的注册数组核对，不只依赖字符串名称：

| tuple cell | 帮助文本 | 实际函数 |
| --- | --- | --- |
| `0xF02A90` | `CheckTrigger ServerID= <number> NodeEventID= <number> SelectID= <number>` | `0x6C2450` |
| `0xF012E0` | `Event_If_Level <number> <number> <number>` | `0x54BD50` |
| `0xF012F0` | `Event_If_Monster <number> <number> <number>` | `0x54DA20` |
| `0xF01300` | `Event_If_RebornMonster <number> <number> <number>` | `0x54D960` |
| `0xF01320` | `Event_If_EventState <number> <number> <number>` | `0x54DB50` |
| `0xF01330` | `Event_If_Variable <number> <number> <number>` | `0x54D790` |
| `0xF01B70` | `Event_RebornMonster <number> <number> <number>` | `0x5609A0` |
| `0xF01B90` | `Event_Variable <number> <number> <number>` | `0x5607C0` |
| `0xF01BA0` | `Event_RanDomVariable <number> <number> <number>` | `0x5605E0` |
| `0xF01BC0` | `Event_TriggerEvent <number> <number> <number>` | `0x560410` |

`TC_CheckTrigger@0x6C2450` 获取执行角色上下文，取 ServerID signed16、NodeEventID int32、SelectID signed16。先调用 `CSceneEventCmds.ExecuteCommand@0x5203C0`；随后无论该返回值都尝试 `ScriptEntry(interface,actor,actor.NodeTID,type8,nodeEventId,SelectID,0,0)`，再发送 ClearTriggerAreaID文本。**SelectID没有传入 typed ExecuteCommand，更不是已证明的 branch索引。** ClearTriggerAreaID 的客户端/Zone后续消费不在本批扩展范围。

typed AST 完整算法在 `Initialize@0x5212C0`、两个 `ExecuteCommand@0x5203C0/0x520280`、条件/动作列表助手`0x5205D0/0x520630`中已经可读：每支条件按顺序短路AND，全部通过后依次执行动作，动作false停止该支，然后继续下一个branch；不会在首支成功后退出。空条件/动作列表为true。查不到event/server/node或角色则拒绝；返回1不能概括成生成成功。

但本次真实文件加载 `LoadEvent@0x7580A0` 初始化 SEventData+8/+16/+24 typed vector为空，N个脚本只追加至+40/+48/+56字符串vector，没有向typed vector写分支。Initialize中的工厂表仅注册条件1Level、3RebornState、4RebornSum，以及动作1Transport、3RebornState；不能用这张不完整注册表省略其他当前宏。**已读文本场景的通用执行链是另一条：**

```text
LoadEvent(7580A0): map原key与event低16组合；原col2保存Open；N条脚本文本
  → ConvertEvent(443910): Initialize登记初始EventState；逐条非空原脚本
  → ConvertEventOneCmd(443620): '#'分段，':'拆条件/结果
  → CreateOneCheckTrueScript(443290): 每branch建type8 NodeEvent scenario
  → ScriptEntry(47EFF0): MissionData[type8][组合eventKey]中的全部branch
  → 同节点EventState gate
  → DoScriptTrigger(460A40): 从状态0取transition，条件通过选true transition
  → ProcessConditionTransition(54F4C0): 非空条件顺序AND，未知/false拒绝
  → ProcessTransitionOutput(54F8F0): 已注册宏本地执行；其他宏打包发Zone
```

`ProcessTransitionOutput` 不是原子事务：native text handler不返回业务成功；未知transition命令可转发Zone，不表示已成功处理。因此本地适配应在开始改变库存/变量/生成关系前校验整支所有 handler；未知动作整支保持 deferred。无需照搬旧内部网络命令来执行本地业务。

## 初始化和 node/world 作用域

`CreateOneCheckTrueScript@0x443290` 把 scenario登记在 ServerStart字串下。精确创建四个内部state ID，其 `(missionState,executionerState)` 对分别为A=(−1,0)、B=(0,0)、C=(0,1)、D=(0,2)；三条transition为A→B、B→C、C→D。条件只附B→C，结果宏只附C→D，不能把这里的执行者state1/2当节点EventState enabled。`InitMissionServer@0x46BE70` 排 ServerStart事件；`CEventCreateMissionEvent.TriggerEvent@0x54F0E0` 对该字串直接创建mission；`CreateMission@0x462B40`→`ScheduleNewMission@0x462AF0`→`InitMissionData@0x462960`登记 `MissionData[scenarioType][scenarioOriginalKey][内部missionID]`，调用`DoEventTriggerTransition@0x550A80`，最后 mission State=0。

初始transition的输出函数实际为`0x550220`变体，其已保存前100/371行明确 args.ID<=0直接返回；startup调用args.ID=−1。更直接的是**场景结果根本没有放在A→B**。后续`DoScriptTrigger@0x460A40`还分别维护mission State与按执行者ID存的state；ScriptEntry传入最后参数true，实际查询/写回最小执行者state后才取out transitions。启动登记不是触发所有原event，更不能把内部自增missionID替代当前原event或C_Mission key。

`Initialize@0x5212C0` 为 node模板写 `EventState[组合eventKey]=(原event列2==5)`。`CNode`实例克隆构造`0x68D3A0`完整296行，在`0x68D706–0x68D78B`按key复制模板EventState至新实例；EventVariables初始化为空，不从另一个运行节点复制。`0x68BE40`模板构造也明确这两个独立容器。

`GetExecutionerNode@0x4BF6E0` 普通角色路径使用角色WorldID、NodeTID对应server和NodeUID查运行node；WorldID==FFFF或缺失则无node。系统NodeGod ID>2000000000按合成server/runtime-node定位同一实例。实例构造末端`0x68D93B`生成 NodeGod.ID = 2000000000 + 100000×ushort(serverId%1000/10) + ushort(runtimeNodeID)。**因此变量、事件enabled和生成器属于具体运行node，不是每角色任务进度，也不是所有同地图实例共享一张全局变量表。**

本地可用 SharedSceneInstance gate保存每实例的事件enabled/变量/generator状态。角色触发须保留当前lease及来源实例；跨图后继续在另一实例执行旧key，或新登录复用旧选择票据，均不应成为本地默认行为。绑定instance/lease和取消无效计划是本地适配合同，不能声称旧端所有跨图行为都已如此实现。

## 条件与变量的最小可实现算法

| 宏/typed入口 | 已确认消费 |
| --- | --- |
| Event_If_Level `0x54BD50` / CSceneCondLevel `0x520130` | 取权威Level；模式1≥、2≤、3=、4≠，其余false。文本GetLevel的−1 sentinel拒绝；注册第三参数未消费 |
| Event_If_Monster `0x54DA20` / Sum `0x5201C0` | 查同node handle `(TemplateID<<16)|u16placement` 的CurrentAmount；文本signed16返回−1拒绝；比较1≥/2≤/3=/4≠；不是按HP过滤现场alive实体 |
| Event_If_RebornMonster `0x54D960` / State `0x520240` | 同handle生成器enabled；value5测mask0x01置位，其余测未置位。文本注册第三参数未消费；缺生成器须区分nativehelper返回与本地严格拒绝 |
| Event_If_Variable `0x54D790` | variableKey窄为signed16且必须1..999；node.EventVariables[key]缺值插入0；Expr `0x54C6C0`按signed int比较1≥/2≤/3=/4≠，其余false |
| Event_Variable `0x5607C0` | key1..999；mode10将third取负，然后`value += delta`；其余mode也加third。native是32位整数算术，没有赋值模式 |
| Event_RanDomVariable `0x5605E0` | key1..999，min≤max，`GetIntRand(max−min+1)+min`赋值；min==max确定写该值。极端差值溢出/随机helper全域保证本批未泛化 |
| Event_If_EventState `0x54DB50` | 同node、同template组合key；5测试true，其余测试false；missing通过operator[]初值false；第三参数未消费 |
| Event_EventState `0x560CF0` | 同key，第二参数5写true，否则false；普通分支只改enabled。SkyTower特定额外hook明确不属于本次普通S002候选 |

native Variable wraparound可按已读int32写回作为显式V15候选，当前已查实际值0/1/100不需要借极端溢出行为设计业务。不能把mode9命名为随机、把mode10命名为赋值，或把读变量21=0视作这个角色个人尚未完成任务。

CurrentAmount的 reservation/death/report 更新、Resume满量条件、Suspend取消timer、bulk0x04与出生请求mode3/4的责任，见并行[Mission生成器完整消费者](v15-mission-spawn-population-b21-20261009.md)。旧Zone的登记集合统计含待清理尸体，见[B19](../../implementation/quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md)；两者不能被一个“活怪数”字段代替。

## 生成开关、现存实体和事件排期

`TC_Event_RebornMonster@0x5609A0` 先取执行者的运行node；first窄为u16 placement并组合handle。second==5调用`CNode.SetRebornMonsterResume@0x68CA10`，其他值调用`SetRebornMonsterSuspend@0x68C9B0`。third==8另调用`ClearMonsterByHandle`，其他值不调用。typed `CSceneActionRebornMonsterState@0x5206A0`相同选择虚槽+40/+32，并在third8发ClearMonsterByHandle文本；不能把它当旧SetRebornResult0/1/2的同一枚举。

| 当前可用原参数 | V15已确认 / Impact候选业务 |
| --- | --- |
| `(placement,5,7)` | 尝试恢复生成器；保留现存实体 |
| `(placement,6,8)` | 暂停生成器并清除现存实体 |
| second其他值 / third其他值 | native permissive else分支分别Suspend/保留；本地未支持的值可严格拒绝并记录差异，不能静默当未知true |

peer已完整确认：Resume只在Current<Max时设enabled mask0x01；有timer不重复创建，无timer初次delay0（有日历值时走GetBornTime）。满量时不会强制重新enable。`CRebornMonster.Suspend@0x68F5E0`本体取消旧event.valid、释放timer并清enabled；**只有文本宏调用的`CNode.SetSuspend@0x68C9B0` wrapper再设bulk0x04**。typed Action直接虚+32以及SuspendAll直接虚+32都没有这项额外OR4，不能把这几条入口的bulk效果说成完全相同。本地Suspend提案选择文本wrapper合同。清现存实体仍是第三参数8的另一步；停止生成、清实体、定义删除和返程/死亡是不同业务操作。

事件排期链：`TC_Event_TriggerEvent@0x560410`只pop first eventId和second signed int delay；third注册参数未使用。取运行node与NodeGod.ID，保存执行actor、node模板、组合eventKey和Zone接口，`AddEventTriggerEvent@0x68CDE0`每次新建一个对象。

`CEventTriggerEvent.Ctor@0x6A0720`→`CRealTimeEvent.Ctor@0x878AF0`复制global Timer的(sec,usec)，`ICurrentTime.Update@0x875170`从gettimeofday更新；`0x6A079B/0x6A07A6` ASM确认signed32 delay扩为64位并直接加deadline.sec。**单位是整数秒；原180即180秒V15候选，0表示到当前时刻的独立排期，不是直接递归或次数。**

`CEventQueue.PushRealTime@0x878B90`按(sec,usec)堆排序；`Dispatch@0x879010`到期出堆，先virtual+32 IsValid，再+40 Execute，之后+72 Continue决定是否回堆。实际Trigger vptr槽核到`0x6A0E20/0x6A07D0/0x6A0E30`；Execute完成`ScriptEntry(type8,originalKey)`后valid+34=0，因此一次性，不能把第三0解析为无限重复。

每次调用新建对象，无按eventKey去重。后继delay基于执行时global Timer，不基于被延迟的旧deadline，所以慢观察时不会自动补播全部过去阶段。NodeGod存在时事件还加入该node.EventTriggerEvent集合；Execute定位运行node并移除其集合引用，实际ReleaseAll取消边界复用peer报告。角色离场、实例重建、日历/跨world系统节点的完整特殊政策不在本批泛化；本地候选计划须绑定instance epoch，角色动作另绑有效lease，并限定支持的非负延时，避免未知负延时形成即时循环。

## 当前825和881/891链的准确解释

原脚本、全部branch和原source身份复用[B18](../../implementation/quests/scene-event-activation-reconstruction-b18-20261009.md)，本批再次从规范库按原key小范围读取。表中的含义来自上面真实V15消费者，作为Impact候选，不写回当前未验证字段字典。

| 当前event / source | 原参数与候选含义 |
| --- | --- |
| 825 /1369 | Level≥1；恢复158且保留已有；变量21确定置1；DeleteBuff13/45308；2秒后827、23秒后833 |
| 830 /1374 | 暂停并清158；恢复159且保留；另有PlayEffect/MonsterAction；3秒后831 |
| 833 /1377 | 同instance EventState833 enabled；暂停并清159和158；变量21确定置0；另有两项SetAchievement |
| 881 /1538 | generator413 CurrentAmount≥1；暂停并清411，恢复412保留 |
| 882 /1539 | 同413 CurrentAmount≥1；恢复411保留，暂停并清412 |
| 883 /1540 | generator411 CurrentAmount≥1；变量881加1，1秒后884 |
| 884 /1541 | generator411 enabled且变量881≥100；排881 delay0，另有ShowMessage，再变量881置0 |
| 891 /1547、892 /1548 | 与上述881/882同形，源generator434、互换432/433 |
| 893 /1550、894 /1551 | 与883/884同形，变量891、generator432、触发891 |
| 885 /1542、895 /1552 | 检查411/432 enabled；MonsterAction各自原完整参数；180秒后886/896 |

这些“enabled”和“CurrentAmount”不等于活动日期、玩家任务接受/完成或当前alive数。881/891有884/894回边，不能据此任意启动闭环。825没有所查scene event入边，已知10218原col50入口为：

```text
#:Talk 5449 5450 #:Event_If_Variable 21 3 0:If_InventoryItem 30607 1 1:::#:InventoryItem 30607 10 1:Event_TriggerEvent 825 0 0:::##30607   :
```

它仍是6个`#`分段，825不是C_Mission key。现在已读消费者给出：同node变量21==0；物品30607计数≥1；执行时要求扣1并排825 delay0。`If_InventoryItem@0x54B640`权威查背包数量+仓库数量，sum窄为signed16，模式1/2/3/4比较如上；`InventoryItem@0x55C620` mode10构造`drop_item 30607 1 -f -s`发Zone，mode9构造clone_reward_item，其余Assert。这只闭合物品动作意图和转发，**不证明本地背包/仓库总数接口已实现，更不保证旧跨服务扣物与场景排期原子成功。**

现有QuestEngine接受30列C_Mission及自身phase格式，不接受这种6段对白；不能造一个任务825或用个人Quest事实替代节点变量21。合法选项可以在后续增加整支条件对白plan：显示和选择时都校验NPC incarnation、玩家lease、AOI/距离、权威库存与节点变量revision；库存事务成功后用可恢复outbox提交场景计划。末段`30607   :`用途、对白原生完整分段/后续展示及特殊副作用保持待映射。

生成首次回调由peer闭合：原11→BornEvent，Born在reservation/birthrequest之后以NodeGod.ID调用type8 ScriptEntry，**早于证明Zone实际成功**；因此411原11=885、432=895有通用出生事件入口。精确call VA为`0x68F8C3`，其节点参数读取Node+2的TemplateID，执行actor读取NodeGod+12，arg1/arg2/nodeGodId为0；出生请求另取Node+0运行ID，两者不能混淆。原10→DeathEvent；OneDie先decrement，再以有效killer或NodeGod上下文触发，`0x68FCAD/0x68FD34`同样读取TemplateID。当前字段原10/11布局有同样本解析证据，但触发采用V15候选政策，需要由本地generator实施并记录“请求后”与“成功后”的适配选择。原27战斗首次事件另复用B18，不等同原11；没有新增Mission born_area选点消费者，XY/pointIndex仍按生成报告和既有Zone出生报告边界处理。

## 可实现合同与本批保留的缺口

最小通用模块现在有足够已读算法作为候选：从当前ClientResourceCatalog读取原event的N个完整branch；保留原scene/event/placement namespace及source；节点实例持有enabled、int32变量、generator状态；显式支持Level/Variable/EventState/RebornState/CurrentAmount条件，以及Variable/RanDomVariable/Reborn/Trigger动作；顺序AND与顺序结果，unknown整支deferred；排期绑定原实例epoch，生成及死亡修改复用共享gate。

```text
ExecuteSupportedBranch(context, branch):
  validate origin + authoritative identity + complete supported branch
  if event disabled or any predicate false: no effects
  build ordered immutable action plan from one authoritative snapshot
  commit persistent actions transactionally, if present
  apply scene actions under same instance gate / recoverable post-commit plan
  Trigger creates one deadline = actualDispatchClock + delaySeconds
  Resume/Suspend update generator; Clear-existing remains separate
```

这是本地适配提案，不是宣称旧C++采用上述原子合同。两个旧executor不可对同一原branch重复执行；不能因为typed工厂少几种宏就丢弃未知条件。计数比较需分别记录current/reserved和registered-population，不创造alive替代。当前只有一个actor/布置时，不能把Count≥1扩大成MaxAmount已全部满足。

825链尚含DeleteBuff、RebornDialog、MonsterAction、PlayEffect/DeleteEffect、SetAchievement等本批未展开副作用；883/893阈值支含ShowMessage。这些精确阻断相应整支生产执行；不阻断已明确的独立纯handler/排期/生成器模块实现。普通无条件Talk/Shop继续沿既有协议，不应受未知活动branch影响。411/432不能因名字或旧日期硬编码删除，158/159不能因存在825而预先开启。当前npc interaction、场景事件、生成器与持久物品事务的整合由后续生产分配负责，本批没有开启它们。

证据索引`evidence-index.json`分别登记新MCP完整/部分覆盖、失败诊断、当前readonly查询与复用原件SHA；`validation.json`记录检查身份、覆盖与无写入范围，manifest绑定报告和索引。没有生产构建、全套check、协议注解改动或实机阶段切换；报告不把MCP算法闭合等同真实客户端验收。
