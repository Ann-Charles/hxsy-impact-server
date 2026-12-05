# S002 场景事件入口与生成启停边界（B18）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](../../research/v15/v15-mission-scene-events-b21-20261009.md)、[数量/补刷](../../research/v15/v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

日期：2026-10-09。本批只读当前规范资料与 V15 ZoneServer；没有修改生产、测试、规范库、运行进程或公共状态文档。

**新确认：本地落点旁的 158/159 有来自当前 NPC 对话的事件入口。** S002 布置12的 Biology10218 原列50包含条件与 `Event_TriggerEvent 825 0 0`；825→827→828→829→830→831→832，以及825→833，构成两种布置的资料链。现有普通对话目录主动暂缓该条件/动作脚本，所以当前本地不能执行此入口。

**旧 Zone 的实际场景检查入口已闭合，但仍不能执行当前启停枚举。** `CSceneEventCmds::ExecuteCommand` 查已知 event key，带 actor ID 将 `CheckTrigger` 文本转发到 Mission 连接；它没有求条件或执行 RebornMonster。因而本次把“下一个真实消费者”缩小到这条具体 Mission 命令，而不是继续研究 Zone 中的空 Execute。411/432 仍只能保持原始初始阶段，不能按反向脚本把它们永久隐藏或强制切到412/433。

## 样本与可复核来源

| 对象 | 本批身份 |
| --- | --- |
| 当前规范库（查询前后相同） | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256 `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6` |
| 当前 Impact 模块 | `game.bin`，18.0.1.58，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| S002 原资料 | source193，`data/scene/S002.ini`，resource hash `24679f16d884470a`，SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| 当前 Biology 原资料 | source17，`C_Biology.ini`，V.11/71列/27006行，SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| V15 实际 MCP / 模块 | `http://127.0.0.1:13338/mcp`，`ZoneServer`，base `0x400000` |
| V15 完整输入 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 参考包 SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |

先读 README、layout 与 reference-policy；执行新的 `uv run --frozen task ida:check -- --port 13338`，再以新的 identity job 核实际模块与完整哈希。本批所有新 IDA 读取均经显式13338的 `task ida:read`。没有改用其他会话、直接读取 IDB、切换模块或打开 MissionServer。

当前查询先读取 dataset、source_tables、source_layouts、field_dictionary，再按 `client_key/client_id` 取原行。SQLite 使用 `mode=ro`，前后完整文件哈希相同。当前原列/原生解析链复用 [B14](scene-event-consumers-b14-20261009.md) 与 [B15](scene-event-consumers-b15-20261009.md) 的同模块证据，本批未重新访问13336。字典中 event2–8及相关业务字段仍为 unverified，不写回字典。

新原始目录：

- 当前：`work/exports/18.0.1.58_21b311448cd9/scene-event-activation-b18-20261009/`。
- V15：`work/exports/v15-server_ff7e039fe330/scene-event-activation-b18-20261009/`。

当前 `canonical-scene-event-evidence.json` 保存来源、原行、全部原始分支及入边；它是研究快照，不能作为服务端的另一个运行资料来源。原始文本的已有编码损失原样保留，不借 NPC 中文名推断业务。

## 当前全分支范围与计数修正

S002 `[biology]`470行，`[event]`369行。按当前 Biology 原列11值匹配，有397条 type2/3布置：38条type2、359条type3；这个计数包括暂缓行，不能与现有338个基础静态实例相混。

当前 parser `0x1411FBF20` 按 event 原列3读取 N 个脚本列，描述位于其后。B13早期引用审计只检查第一个脚本列。此次按所有分支读取，得到：

| 引用范围 | 次数 |
| --- | ---: |
| RebornMonster 首分支 | 122 |
| RebornMonster 全分支 | 146 |
| 全分支 RebornMonster 引用的不同 placement 原 key | 58 |
| 全分支 TriggerEvent | 178 |
| 分支 `#` 三段结构错误 | 0 |

这是引用审计口径修正，不是新的启停资格或实际执行计数。查询只记录命令名与原 token；没有把 ASCII 空格压缩后的语法冒充完整原生执行器。

## 本地落点的 158/159：入口与脚本状态

本地测试 position key11/source225 的 XY 为 `(466.198,437.207)`，原列8是830。`born_area` key1/source3为 `(1,1,97,原注释)`；event_area97/source210 为 `(515.188,298.706,-8.48516,4,4,BORN,2.35619,原注释)`。两处参照应分开；没有证据把 position 的830直接当进入场景必须触发的事件，也未闭合 born_area→实际选点消费者。

| placement/source_row | Biology/patrol 原 key | XY | 原列10/11/13/14 |
| --- | --- | --- | --- |
| 12/694 | 10218/57 | 466.694,435.512 | 0/0/0/1 |
| 158/835 | 20339/156 | 467.15,438.231 | 0/0/0/0 |
| 159/836 | 20340/13 | 466.93,438.229 | 0/0/0/0 |

**当前原文入口**是 Biology10218/source217/col50：

```text
#:Talk 5449 5450 #:Event_If_Variable 21 3 0:If_InventoryItem 30607 1 1:::#:InventoryItem 30607 10 1:Event_TriggerEvent 825 0 0:::##30607   :
```

这闭合了“该 S002 NPC 的某个对话分支引用825”，也明确它不是无条件地图启动脚本。变量21、物品30607及参数3/0、1/1、10/1都是当前原值；尚未读到求值/修改消费者，不称 mode10已确认扣除物品，也不称变量归属玩家或场景。`Talk 5449 5450` 的两个原对话 key 不等于执行器已接入。

现有 `ClientNpcInteractionCatalog.GetDialogue` 对非空条件、效果或事件片段记录 deferred issue，不生成可选项。本分支不会被普通 Talk/Shop处理器执行；后续事件实现必须从合法对话选择、同一玩家身份与实际条件求值接入，不能直接每次入图排825。

| event/source_row | 原条件与动作摘要（参数不命名） |
| --- | --- |
| 825/1369 | If_Level `(1,1,0)`；RebornMonster `(158,5,7)`；RanDomVariable `(21,1,1)`；DeleteBuff `(13,45308,0)`；TriggerEvent `(827,2,0)` 与 `(833,23,0)` |
| 827/1371 | If_Level；RebornDialog；TriggerEvent `(828,3,0)` |
| 828/1372 | If_Level；RebornDialog、MonsterAction；TriggerEvent `(829,3,0)` |
| 829/1373 | If_Level；ScreenMessage；TriggerEvent `(830,3,0)` |
| 830/1374 | If_Level；RebornMonster `(158,6,8)` 与 `(159,5,7)`；PlayEffect、MonsterAction；TriggerEvent `(831,3,0)` |
| 831/1375 | If_Level；RebornDialog、DeleteEffect；TriggerEvent `(832,3,0)` |
| 832/1376 | If_Level；RebornDialog |
| 833/1377 | If_EventState `(833,5,0)`；RebornMonster `(159,6,8)` 与 `(158,6,8)`；RanDomVariable `(21,0,0)`；SetAchievement `(1019,0,0)` 与 `(7185,0,0)` |

825没有来自 S002 event 的 TriggerEvent 入边；本批找到上述同场景的对话入口。全 C_Biology col49–57对目标事件825/833/881/882/891/892的文本检索有6处命中，只有10218同时出现在 S002。本表以外的模板不能只因同样引用825就跨地图关联。全 C_Mission 原行中的 TriggerEvent/CheckTrigger 文本共591处，按所查宏文本和目标 key 边界没有直接命中；这是有限原文检索，不证明所有任务路径都不能触发这些事件。

158/159原列14均0，当前基础出生暂缓符合现有候选门控。上述资料解释了为何它们属于可由事件改变的场景关系，仍不足以把5/6与7/8命名或直接执行。2/3/23也不因数值合理就自动命名为秒。

## BORN 附近411/432：反向阶段与实际缺口

| placement/source_row | Biology/patrol 原 key | 原列10/11/13/14 |
| --- | --- | --- |
| 411/1090 | 14314/407 | 0/885/0/1 |
| 412/1091 | 14315/408 | 0/887/0/0 |
| 413/1092 | 14313/409 | 0/0/0/1 |
| 432/1111 | 14858/430 | 0/895/0/1 |
| 433/1112 | 14859/429 | 0/897/0/0 |
| 434/1113 | 14857/431 | 0/14857/0/1 |

六行 qty1、Reborn0、Lifetime0；原17–27/30均0，28空、29为0。当前原列10/11的 native DWORD+36/+40布局已确认，但触发时机仍未知。

| event/source_row | 条件原值 | 后续原值 |
| --- | --- | --- |
| 881/1538 | If_Monster `(413,1,1)` | RebornMonster `(411,6,8)` 与 `(412,5,7)` |
| 882/1539 | If_Monster `(413,1,1)` | RebornMonster `(411,5,7)` 与 `(412,6,8)` |
| 883/1540 | If_Monster `(411,1,1)` | Variable `(881,9,1)`；TriggerEvent `(884,1,0)` |
| 884/1541 | If_RebornMonster `(411,5,0)`，If_Variable `(881,1,100)` | TriggerEvent `(881,0,0)`，ShowMessage，RanDomVariable `(881,0,0)` |
| 891/1547 | If_Monster `(434,1,1)` | RebornMonster `(432,6,8)` 与 `(433,5,7)` |
| 892/1548 | If_Monster `(434,1,1)` | RebornMonster `(432,5,7)` 与 `(433,6,8)` |
| 893/1550 | If_Monster `(432,1,1)` | Variable `(891,9,1)`；TriggerEvent `(894,1,0)` |
| 894/1551 | If_RebornMonster `(432,5,0)`，If_Variable `(891,1,100)` | TriggerEvent `(891,0,0)`，ShowMessage，RanDomVariable `(891,0,0)` |
| 885/1542 | If_RebornMonster `(411,5,0)` | MonsterAction `(411,821,108631,4,57,0)`；TriggerEvent `(886,180,0)` |
| 895/1552 | If_RebornMonster `(432,5,0)` | MonsterAction `(432,821,113218,3,57,0)`；TriggerEvent `(896,180,0)` |

881/891有从884/894返回的资料入边；882/892在所查 S002 event 中没有入边，所查同场景 NPC 对话也未发现入口。这里不能将“没有文本入边”推广为不会由外部任务、日历或生成回调触发。180、100、1/1及5/0的单位/比较意义仍未闭合，当前读到的是原参数。

14314/14315的原普通 Service 指向店385；14858/14859指向店406。相关模板还保存带 Buff 条件与效果的 Talk 分支；它们不是生成阶段的充分条件，现有交互目录仍暂缓这些脚本。无条件普通商店可沿既有合法交互处理，不应因生成事件尚未接入而伪造活动结束或修改原店 key。

因此“411/432常驻”的准确本地原因是只有初始阶段实例化，没有权威宏执行器改变其生成关系。需要修的是通用生命周期，不能按 NPC名字或这些特定 key做删除名单。

## V15 实际消费者：加载、检查转发与战斗入口

以下 VA/RVA仅属于上述 V15 ZoneServer，RVA=VA−`0x400000`。

| 入口 | VA / RVA | 新证据 |
| --- | --- | --- |
| CSceneEventLoader.LoadEvent | `0xC144C0/0x8144C0` | 完整317条 ASM，`cursor.done=true`；反编译失败另保留 |
| CSceneEventCmds.Initialize | `0x8F1040/0x4F1040` | 完整107行 |
| CSceneEventCmds.ExecuteCommand | `0x8F0C70/0x4F0C70` | 完整40条 ASM；反编译失败另保留 |
| CDBAgent.Command(int,const char*) | `0x87EBC0/0x47EBC0` | 完整39行 |
| CCarrier.TriggerArea | `0x97BFF0/0x57BFF0` | 完整36条 ASM，补正反编译的迭代器/actor混淆 |
| CAI.CheckTriggerBattleEvent | `0xA73930/0x673930` | 完整67条 ASM；反编译失败另保留 |
| CAI.CheckTriggerBattleTimer | `0xA72D00/0x672D00` | 完整15行 |
| CPlayerFactory.DeadTrigger | `0x573710/0x173710` | 完整22行；排除为场景生成入口 |

### LoadEvent 与 CheckTrigger

LoadEvent遍历旧节点资料，Reset/GetLine寻找 `[event]`，按逗号分列。原列1的低16位与旧 map16左移16位组合为 event key（`0xC14531–37/0xC145F3–0xC14604`）；原列2写 eventData+4的word（`0xC14612–17`）；原列3按signed short检验正值，随后读取N个脚本（`0xC14627–0xC146BA`）并调用 FixCmdParamsCount，再保存描述。这里确认的是旧文件读取与字符串保存，不是条件求值或生成动作。当前应沿当前 parser使用场景原 key，不复制16位打包契约。

Initialize仅给已加载 event key建立 CEventCmd列表；新对象的两组列表为空，没有在该函数编译或执行脚本。ExecuteCommand查该索引，未知key返回0；已知key执行：

```text
text = format("CheckTrigger ServerID= %d NodeEventID= %d SelectID= %hd",
              ServerStatusID, requestedEventKey, selectedShort)
CDBAgent.Command(lifeEntity.actorId, text)
return 1
```

实际 format 位于 `0x11101E0`；actor ID从 lifeEntity+0x38读取（`0x8F0CCE`），调用在 `0x8F0CDB`。CDBAgent在 MissionServerConnection存在时构造命令：actor ID→+36、text→+40、字符串`command`→+48，经 `ComposeOutput@0x87ECD3` 发给 Mission。连接不存在时直接不发送；因此返回1仅是已知 key的转发尝试，不能当条件成功、可靠入队、生成成功或启停确认。

直接 xref 的两处调用在 CCarrier.TriggerArea（`0x97C031/0x97C064`）；完整 ASM逐个从成员容器条目+0x20取实体，最后使用 carrier对象+0x30的实体指针，原 event key/select参数不变。这条真实入口不是普通 biology出生后自动调用的证明。

### 普通战斗的单次事件检查

CheckTriggerBattleEvent先要求 Mission连接存在与AI+0x33为0，再按 owner+0x758的生成handle查询RebornInfo。info+0x3C必须正值；它按节点map与该值低16位建立key，将 `type=8`、执行node id、map id、key和三个0参数交给 `CNC_ZMis_MissionServerListDialogue`（`0xA73A1B–0xA73A2C`），再 ComposeOutput，并置AI+0x33为1。

旧 [生成定义](../../research/v15/v15-spawn-definition-reconstruction.md) 的 col27→info+0x3C已确认；复用完整 `ai-owner-constructor-head.json` 的 `0xA74969–0xA74987`：若存在定义，初始AI+0x33 = `(info+0x3C<=0)`。所以无正值定义会在构造时抑制这条检查，正值最多从本 gate提交一次。新xref显示真实调用来自CAI.ProcessMessage `0xA77B21` 和Combat.Attack `0xA80518`。本批不将type8解成当前客户端枚举或任务成功状态。

当前397条type2/3布置原col27全部0，所查8条关键布置也0。即使将旧逻辑作为候选，这条正值输入门也不能提供411/432的原col11事件入口；还需当前字段语义映射，不能只凭偏移相同套用。

CheckTriggerBattleTimer只把当前Timer低32位保存到owner+2144、node+320的零值字段，不调Reborn、LoadEvent或CheckTrigger。DeadTrigger只按Damage/Result/HurtType gate调用 OnKillEnchant/OnBeKillEnchant；不是col10/11场景宏。两者均排除为本批生成器排期实现。

### 排除项和跨服务边界

ConvertToNewCondition `0xC13C30` 与 ConvertToNewResult `0xC13C60` 只做旧opcode/参数的减4转换；没有查询实体/计数或生成。不能借此把当前5/6、7/8指定为启停值。MissionAcceptTriggerEvent `0xBB2510` 的完整92行是接收角色及事件ID列表并通知客户端，也不是Reborn宏执行器。

已有 [B10](../../research/v15/v15-scene-spawn-event-reconstruction-20261009.md) 闭合的 SetRebornResult0/1/2会在Zone添加/修改/清理生成定义，但与当前宏的5/6/7/8没有闭合映射。RemoveReborn请求、死亡/失败报告仍交配置中的Mission连接。新 CheckTrigger 转发是具体的另一个入口，不证明所有场景宏都只在外部服务。

Mission独立MCP未提供，本批在已证明的连接边界收束；没有反复读取旧空stub。下一确切输入是Mission中`command`分派后的`CheckTrigger`消费者、`CNC_ZMis_MissionServerListDialogue type8`消费者及实际Reborn参数switch。并行客户端资料AST并不能代替这三项运行语义。

## 通用实现需要的输入、状态与可接范围

| 模块 | 当前已有 | 实际仍缺 |
| --- | --- | --- |
| 原 key场景事件目录 | 现有ClientResourceCatalog；S002原event key/branchCount/raw脚本/来源；当前 parser与宏opcode布局 | 可只读解析、引用审计、保留未知参数；无需另提取或建立JSON运行表 |
| 合法交互入口 | 实例actor身份、玩家lease、AOI/距离验证、原Dialogue key | 条件脚本的权威求值与选择票据；不能把未满足条件的分支扁平化成常驻选项 |
| 条件状态 | 当前Level/背包事务已有基础；原Variable/Inventory/Buff/EventState参数 | 每种比较模式，变量/event-state的scope与寿命、读写/重置规则、物品mode10事务；未知时不能执行 |
| TriggerEvent计划 | 当前原目标key及两个中性整数；旧可识别actor/map/event/select的请求边界 | 延迟单位、重复/取消、作用域、离图/重登/实例关闭行为及第一条事件入队者 |
| Reborn动作 | 原placement key、模板、XY、qty/reborn/lifetime/activation、现有单实例生命期与native出现/删除协议 | 5/6、7/8的真实switch；更新generator还是existing actor；pointIndex/liveCount/补刷与取消职责 |
| 初始条件 | 158/159/412/433原14=0；411/432/413/434原14=1 | 不能仅凭受事件引用把1改0；日历或任务阶段没有可读消费者 |

可以先建立以下中性契约作为候选设计，本文未实现：

```text
SceneEventKey = (source scene original key, event original key)
EventDefinition = branches + complete original fields + source/version/hash
TriggerRequest = event key + authoritative actor/lease identity + raw select
EvaluatedBranch = explicit supported predicates + typed state snapshot
GeneratorCommand = only produced by a mapped action switch
```

其中最终两项必须来自已读清的业务逻辑；不能给未知比较条件默认true，也不能给未知动作默认启用。旧已读控制流允许作为C#候选参考，当前布局及原key已可复用，但本轮缺的是启停算法本身，不是等待所有特殊副作用都完成。对当前目标最短后续顺序是：读清实际CheckTrigger→条件与Rebornswitch；映射到当前AST参数；接权威交互/事件state；再经共享generator关系实施阶段变化并发布AOI。没有足够依据在本批更改出生资格。

完成状态：当前两个出生参照、158/159对白入口、全分支引用范围、411/432阶段原值，以及V15已知key检查的真正转发链已归档。生成启停枚举、事件时间和scope保留具体缺口；未修改或启动生产，未进行实机阶段切换验证。响应覆盖、失败排除、旧证据来源及SHA见新目录 `evidence-index.json`。
