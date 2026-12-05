# 任务/活动 NPC 的 Zone 回包与条件对白边界（B19）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](../../research/v15/v15-mission-scene-events-b21-20261009.md)、[数量/补刷](../../research/v15/v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

日期：2026-10-09。本批只读当前规范 SQLite、现有 C# 任务/对白模块和 V15 ZoneServer。没有修改生产、测试、DB、公共索引或运行进程，也没有访问未提供的 Mission 端点。

**新闭合的非空 Zone 消费者是生成器数量报告，而不是启停动作。** `ZoneServerReportMonster@0x824C70` 对节点中仍登记的实体按生成器 handle 汇总，再经原请求接口返回 `MonsterServerMonsterReport`；已读完整函数及其集合来源，均不检查 HP。旧生成定义 add/modify/remove 回包已经可复用，但仍没有把当前 `Event_RebornMonster` 参数5/6、7/8映射到生成器状态的证据。

**当前 NPC10218 可以保留已有问候，不能执行条件选项中的一部分动作。** 原列50有6个 `#` 分段；事件825不是本库的 C_Mission 原键。现有 QuestEngine 可以复用校验、权威事实和事务规划的设计，但没有原生宏 handler，也不接受这种对白格式。省略未知条件或后续动作，会把带条件的任务/活动入口变成无条件入口。

## 身份与范围

| 对象 | 本批身份 |
| --- | --- |
| 当前规范库，读取前后相同 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256 `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6` |
| 当前 Impact，引用既有同样本布局 | `game.bin` 18.0.1.58，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 本次实际 IDA / 模块 | `http://127.0.0.1:13338/mcp`，`ZoneServer`，base `0x400000` |
| V15 完整输入 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 参考包 SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |

先读 README、layout、server-reference-policy。新的 `uv run --frozen task ida:check -- --port 13338` 成功后，通过新 identity job 核对上述完整模块哈希。所有新原生查询使用显式13338的 `task ida:read`；没有直接读 IDB、切换模块、猜 Mission 端口，或把外部命令在 Zone 中的空 Execute 重复当作业务实现。

新原始目录：

- V15：`work/exports/v15-server_ff7e039fe330/scene-event-routing-b19-20261009/`。
- 当前：`work/exports/18.0.1.58_21b311448cd9/scene-event-routing-b19-20261009/`。

当前快照先查 dataset、source_tables、source_layouts、field_dictionary，再按原始 client_key 查询少量行。它是研究快照，不是另一个运行资料源。字段字典没有被写回；原始编码损失保留，不用乱码名称推断任务意义。

## CSceneEventCmds 实际构建和转发

复用[B18完整证据](scene-event-activation-reconstruction-b18-20261009.md)，本批补读构造与参数修补：

1. `CSceneEventLoader::LoadEvent@0xC144C0` 保存组合 key `(mapId << 16) | eventId`、原始元数据与脚本文本。它调用 `FixCmdParamsCount@0xC13CC0`。
2. `CSceneEventCmds::Ctor@0x8F0BC0` 初始化四个容器。`Initialize@0x8F1040` 遍历已读 event 数据，为每个 key 创建32字节 CEventCmd，其两个 list 都初始化为空，再挂到 key 对应 list。已读完整107行没有条件函数、动作函数或 AST 节点写入这两个 list。
3. `ExecuteCommand@0x8F0C70` 查已知 key，然后构造 `CheckTrigger ServerID= %d NodeEventID= %d SelectID= %hd`；以 actor ID 调 `CNC_DBA_AgentDBACommand@0x87EBC0`。它仅在 Mission 连接存在时 ComposeOutput。Execute 的返回1不能当作条件满足、事件成功或回包已完成。

本批 `FixCmdParamsCount` 完整428指令，以及实际字符串字节，确认分隔符为 `#`、`:` 和 ASCII空格，补值为字面量 `0`。只有 `Event_Transport` / `Event_PlaySound` 被检查为5个 token（含命令名），`Event_MonsterAction` 被检查为7个 token；不足时补0，过多时写错误日志，其他命令保留原文。**它没有解释 TriggerEvent、RebornMonster、比较模式或启停枚举。** `ConvertToNewCondition@0xC13C30` / `ConvertToNewResult@0xC13C60` 的本次 xrefs 为空，也不能以函数名证明运行条件编译器存在。

因此，已读 Zone 路径的下一实际条件/动作消费者仍是收到上述 `CheckTrigger` 文本的 Mission 命令路由。没有独立 Mission MCP 时，不将 Zone 的空列表、返回1或字符串修补充作条件执行。

## 新的真实 Zone 统计回包

`CNC_ZM_ZoneServerReportMonster::Execute@0x824C70` 反编译失败后补读完整350指令。集合来源 `CNode::GetAllMonster@0xA4CCA0` 完整58行，只复制 node 的登记集合到输出集合；也没有 HP、alive 或 activation 判断。

```text
node = Zone.GetNodeByID(command.nodeId_u16)
if absent: return
counts = map<signed16 handle, signed16 count>()
for biology in node.RegisteredMonsterSnapshot():
    handleBits = low16(biology.RebornHandle)
    if handleBits == 0xFFFF: continue
    counts[signed16(handleBits)] = low16(counts[handleBits] + 1)
for pair in counts, in signed-handle order:
    batch.add(pair)
    if batch.Count > 250:
        ReplyToIncomingInterface(ServerStatusId, node.runtimeId, batch)
        batch.clear()
ReplyToIncomingInterface(ServerStatusId, command.nodeId, remainingBatch)
```

关键地址：`0x824D4C` 读 biology+0x758 的低16位；`0x824D53` 排除FFFF；`0x824E8F–0x824E96` 增加并窄化 count；`0x824F24–0x824F2D` 比较 `>250`，实际首批251项；`0x824FF2/0x82520D` 经 incoming command+0x18 的 IInterface 发回。最终空 batch 也发送，没有已读的结束标记。回包真实 vptr `0x10C0E98` 的 RTTI 是 `CNC_ZM_MonsterServerMonsterReport`。

旧 serializer `0x7D5EE0` 完整17行和34指令确认 body 为：ServerStatusId u16、nodeId u16、signed16 pair数，然后重复 signed16 handle / signed16 count。字段宽度以 ASM 的 `operator<<(short/ushort)` 为准，不能采用反编译中的 unsigned-int 显示。以上仅为 V15 内部协议，不能直接发送到 Impact。

可复用的是**生成定义身份与已登记实体分离、按 handle 做数量快照**。不能从此证明 `Event_If_Monster ... 1 1` 查活怪数，也不能把延迟死亡清理中的实体提前当作已注销。若实现本地 alive 计数，是另一个明确本地策略，不能声称复制了这里的统计。

旧全 registry 的已归档原件为 `rmi-comparison-20261009/comparison/v15-network-registry.csv`，SHA-256 `557160394c412649d2c3d8595bdf33f5f6d91781f665d4f2d01ead3b15abbd84`。相关 Mission 注册：

| 旧 ordinal / wire_id | 类 / site | 作用与边界 |
| --- | --- | --- |
| 78 | ZoneServerReportMonster，`0x506948`，factory `0x531880` | 本次非空统计入口 |
| 79 | ZoneServerRebornMonster，`0x5069B1`，factory `0x5319B0` | 已读真实出生链，复用B15 |
| 80 | ZoneServerSetRebornMonsterResult，`0x506A1A`，factory `0x531AE0` | 已读定义 add/modify/remove；真实 vptr+0x50再次核到 `0x825D40` |
| 127 | ZoneServerNPCTalkCheck，`0x507D61`，factory `0x535460` | 本次对白返回消费，仅清角色 byte+6610 |
| 147 | MonsterServerMonsterReport，`0x508595`，factory `0x52AD50` | 本次回复类型与 serializer |

这些 ordinal 是旧注册表值，不是 mutable ID global 在 IDB 中的初值，也不是当前 Impact ID。

## 三项真实生成文本命令，不是当前场景宏

本批从实际 text registration `0x166F5C0–0x1673AD0` 的函数指针和参数字符串核对三个入口，完整 ASM 分别101/151/297指令：

| 注册 / 指针 cell | Zone 实现 | 实际方向 |
| --- | --- | --- |
| `set_rb <number> <number> <number>`，cell `0x166F630` | `TC_SetRebornMonster@0x902720` | actor需满足虚函数返回7、Mission连接存在；非peaceful节点；读取 amount signed16、template u16、seconds signed16，取actor XY，范围0，patrol=-1，构造 SetReborn 到 Mission |
| `rm_rb <number> <number>`，cell `0x166F680` | `TC_RemoveRebornMonster@0x90A620` | 查生成定义并构造 `Remove Reborn Monster node_id = %hd biology_id = %d handle_id = %d` 文本，经 DBA command 类型 `command` 发 Mission；未本地修改启停 bool |
| `set_reborn_monster <handle> <x> <y> <monster_temp_id> <amount> <seconds> <width> <height> <patrol_id>`，cell `0x1670878` | `TC_SetRebornMonsterDetail@0x91ADE0` | handle非负：按当前 node 实体的完整 handle 匹配并检查 LifeEntityCanDo(0)，对已有实体 KilledBy，再发 Modify；handle负：发 Set |

Detail 的 XY/宽高经 strtod 再窄到float；amount/seconds是 word 输入再作为 signed16 / sign-extended integer传递，不是把静态 MaxAmount 当一次召唤数的证据。非负 handle 的匹配/资格/死亡调用在 `0x91B114–0x91B140`，发 Modify 在 `0x91B21D`；负 handle 发 Set 在 `0x91B29A/0x91B2B9`。这是外部修改前清理现有实体的控制流，不是本地原子修改回包，也没有设置 `RebornInfo+0x48`。

rm_rb 的选择分支有“匹配 handle 跳到失败提示，另一正 handle 进入发送”的实际汇编形态，不能按帮助文本重写其验证再当作已确认算法。本批只取其**文本转发、没有本地停用**这个闭合事实，不建议复制管理员命令实现。

复用[B10 SetRebornResult](../../research/v15/v15-scene-spawn-event-reconstruction-20261009.md)：0新增定义、1修改定义、2先清匹配实体再删除定义；它们是该旧回包+0x4C值。**没有任何证据把它们等同当前场景宏的5/6、7/8。** 本次有界 incoming-symbol 查询没有给出新 Enable/Disable 实现；这是本次查询范围的结果，不断言整个模块绝无其他消费者。

另读 `Mission_TC_BiologyTriggerEventCutScene@0x8E9AA0` 完整94行：type==3时按 node 查询角色集合，广播一项字符串表现命令；没有生物生成或条件 AST执行。名称中的 TriggerEvent 不使其成为当前事件825执行器。

## 当前10218对白与规范资料

| 当前来源 | 原键 / 原行 | 本次结果 |
| --- | --- | --- |
| S002 source193，[biology] | placement12 / source694 | Biology10218，原col14=1；当前可保留的普通出生资格不由选项脚本改变 |
| C_Biology source17，V11/71 | 10218 / source217 | 原col49 `5162###`；col50见下；按原key查询，不用SQLite自增ID |
| C_Dialogue source36，V1/2 | 5162 / 3409；5449 / 3696；5450 / 3697 | 问候、菜单及后续文本原行存在；只说明文本可解析，不说明条件可执行 |
| T_Dialogue_cn source136，V1/2 | 5162 / 4942；5449 / 5225；5450 / 5226 | 同原键翻译存在；本次不借文本名称推断宏行为 |
| C_Item source71，V10/69 | 30607 / 17595 | 定义存在，不证明 InventoryItem 参数10/1是数量/增减 |
| S002 [event] | 825 / source1369 | If_Level→Reborn158及后续事件链，复用B18全分支证据 |
| C_Mission source78，V3/30 | 原key825 | **0行**；禁止创建伪任务825进度 |

10218原列50完整原文：

```text
#:Talk 5449 5450 #:Event_If_Variable 21 3 0:If_InventoryItem 30607 1 1:::#:InventoryItem 30607 10 1:Event_TriggerEvent 825 0 0:::##30607   :
```

`Split('#')` 恰好6段：空；Talk；两个条件及空colon槽；两个动作及空colon槽；空；`30607   :`。之前口头“7段”已纠正。末段标记含义仍未知，不能当作奖励或客户端已验证权限。`Event_If_Variable 21 3 0` 的变量scope、比较模式和期望值，以及 InventoryItem / TriggerEvent 的模式/时序都未闭合。

`ClientNpcInteractionCatalog.GetDialogue` 保留无条件问候；对 col50..57 的条件/效果/事件片段记录 deferred 并省略整个选项。不能把 Talk5449/5450单独拿出，导致角色不满足条件也能进入该入口。`ZoneServerNPCTalkCheck@0x85CDC0` 只按命令 actor ID 取角色并把 byte+6610置0；这不是对话条件求值结果，没有生成动作或背包动作。

## QuestEngine 可复用部分与不能接入部分

已读当前 `QuestDefinition/QuestRules/QuestEngine/QuestStore` 和[任务模块说明](../../snapshots/20261016/project/quest-engine.md)，并对整个 `src/server` 搜索构造/注册点：没有生产原生 QuestRuleHandler注册；只有 QuestEngineTests 的 SyntheticFact / SyntheticCount / SyntheticGrant。

- Definition要求当前30列Mission，按原列12/15/16/20建立四phase；每个脚本要求恰好两个`#`部分且首段为空。10218的6段不是这个格式。
- Engine在 Accept/Refresh/TurnIn前检查**整个definition所有phase**；任一未知/不合法指令都拒绝。Evaluate 使用权威 QuestContext.Facts，而不是客户端声明的变量或库存。
- Store先验证角色归属与当前revision，在同一个SQLite事务中规划并应用数据库效果；applyEffects明令只能使用给定Connection/Transaction，不能直接发送网络或改共享场景。

后续可以复用这些安全合同，但需要独立的条件对白 plan：绑定actor incarnation/玩家lease、AOI/距离/menu ticket、原模板/列/source身份；全支 handler预检；在SQLite事务内验证权威库存/变量及revision；提交之后经明确场景计划或outbox驱动场景。未知动作必须让整支拒绝，不能在库存已写入后跳过Trigger，也不能把场景变更塞进SQLite回调并声称能回滚。

目前**能安全继续的具体部分只有已接入问候、无条件普通Talk/Shop，以及原始脚本审计/diagnostic**。对10218条件选项，没有新证据允许执行 InventoryItem、Variable或Trigger的子集。

## 下一项精确依赖与交付

1. 在用户提供独立 Mission MCP之后，核模块/fullhash，再从实际 `CheckTrigger ServerID/NodeEventID/SelectID` 文本路由找 condition/action构造与执行；保持当前map、placement、event、mission四种原键namespace分离。
2. 闭合 Mission 对 MonsterServerMonsterReport147的消费，是否用于 Event_If_Monster、何时请求78、如何处理分批/旧计数；不能预设是alive计数。
3. 闭合 Reborn宏模式→Set/Modify/Remove/启停消费者以及 RebornInfo+0x48真实读写；当前5/6、7/8仍 unknown。825链、411/432链保持原始初始资格，不硬编码NPC ID切阶段。
4. 闭合当前对白6段原生分段与 Variable21/InventoryItem/TriggerEvent 参数，再实现独立权威 handler；有当前资料键并不等于有执行语义。

本批27个新 MCP响应，4个失败反编译明确排除，23个可用；失败入口均补完整 ASM。研究快照查询exit0，DB前后SHA一致；没有构建或实机验证。完整证据索引及manifest位于新目录，记录响应/外部复用原件/当前源码快照哈希，不覆盖B18或更早原件。
