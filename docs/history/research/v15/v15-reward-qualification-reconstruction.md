# V15 死亡奖励名单、队伍扩展与提交门槛（B03）

日期：2026-10-08。范围：从 `CBiology::GiveReward` 补齐死亡候选到奖励调用名单，核对普通单人／队伍路径、经验最终入口及通知边界。本轮只读研究与文档，不改业务源码、数据库、字段字典、IDB 或运行服务。

## 已确认的结论

V15 的死亡奖励不是一个通用“符合距离和存活条件的获奖名单”。实际先构造 **完整奖励调用集合** 与 **仅经验调用集合**，再由各奖励消费者执行自己的条件和提交。直接参与者及奖励归属角色进入前者；特定节点 flag 下，参与者队伍中同节点的其他成员进入后者。两组按角色指针去重，后者排除前者。

`GiveReward`、死亡候选收集和队伍成员扩展本身没有逐人坐标距离或 IsAlive 检查；但最终 `CCharacter::GainExp` 会检查死亡状态和等级门槛。经验被拒绝后，外层仍继续调用物品／金币等消费者，不能把“入集合”或“调用 GiveExp”等同所有奖励已经提交成功。

这些是 **V15 样本已确认代码**。当前 Impact 的数值、列号、节点 flag、状态 bit、阵营和网络消息需按当前版本适配；本批没有新增本地实现或实机验证。

## 样本与访问方式

| 对象 | 来源与完整 SHA-256 |
| --- | --- |
| V15 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`；`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| V15 ZoneServer | 基址 `0x400000`；`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact game.bin | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前 Impact PackageIndex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前规范资料库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SQLite URI `mode=ro` |

“V15.001.01.16”为参考包作者标签，非包内独立认证版本。开始前阅读 README、目录规划及分批还原进度，执行 `uv run --frozen task ida:check -- --port 13338` 并成功握手。后续只通过项目 `ida:read -- <job.json> --port 13338` 的显式 MCP 端点查询，`identity-givereward-calls.json` 核验模块、基址与完整输入哈希；不使用绑定其他 IDB 的内置工具。当前 Impact 客户端仍按默认 13336 分析。

本文地址为此 ZoneServer 的 VA，RVA = VA − `0x400000`；内存偏移不等于当前资料表源列。

| 实际函数 | VA | RVA | 本批覆盖 |
| --- | --- | --- | --- |
| CBiology::GiveReward | 0x942AB0 | 0x542AB0 | 全 798 条汇编，7 页且地址无重复 |
| CZoneServer::GetLifeEntity | 0x6100C0 | 0x2100C0 | 全 42 条汇编 |
| CZoneServer::GetCharacter(id,node) | 0x608C70 | 0x208C70 | 完整反编译 |
| CNode::GetCharacter | 0xA48530 | 0x648530 | 完整反编译 |
| CNode::CheckNodeFlag | 0xA491E0 | 0x6491E0 | 完整反编译 |
| CForceTeam::GetLocalMembers | 0x9C2150 | 0x5C2150 | 完整反编译 |
| CForceTeam::GetLocalNodeSize | 0x9BC960 | 0x5BC960 | 完整反编译 |
| CCharacter::IsMyTeam(id) | 0x9C9D70 | 0x5C9D70 | 完整反编译 |
| CCharacter::GainExp | 0xA05970 | 0x605970 | 入口 128／698 条及拒绝／普通保存通知窗口 |
| CCharFormula::ExpFinal | 0x98D0C0 | 0x58D0C0 | 全 123 条汇编及反编译纠偏 |
| CCharacter::GainWeaponExpertExp | 0xA07B00 | 0x607B00 | 入口 80／465 条；其余状态未全部恢复 |
| CCharacter::GetLevel | 0x9C3FE0 | 0x5C3FE0 | 完整反编译 |

死亡、经验候选计算和掉落抽选直接复用 [B01 结算报告](v15-death-loot-reconstruction.md)；仇恨及 `mob+0x75C` 的普通写入者复用 [B02 归属报告](v15-hate-ownership-reconstruction.md)，没有重复全量读取它们。

## 当前规范资料库先查结果

先检查 `source_tables`、`source_layouts`、`field_dictionary` schema、来源与字段状态，原始记录为本批 `current_probe.py`／`current-db-source-probe.json`。

| 当前来源 | 版本／列数／记录数 | 相关字段状态 |
| --- | --- | --- |
| `data/db/C_Biology.ini`，source_id 17 | V.11／71／27,006 | 名称／类别与原键登记，68 列语义未确认 |
| `data/db/C_Ai.ini`，source_id 16 | V.3／48／5,119 | 原键登记，47 列语义未确认 |
| `data/db/C_DropItem.ini`，source_id 38 | V.2／149／10,370 | 原键登记，148 列语义未确认 |
| `data/db/C_Level.ini`，source_id 75 | V.34／97／150 | 原键登记，96 列语义未确认 |
| `data/db/C_WeaponExpert.ini`，source_id 120 | V.1／18／66 | 原键登记，17 列语义未确认 |

上述来源内容 SHA-256 分别为：

- Biology：`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。
- Ai：`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。
- DropItem：`bf28599c23b05c30a749f4d02979ca37198db581000fc402d30026f1f088daa6`。
- Level：`ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
- WeaponExpert：`9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3`。

同次查询还返回 BiologyList、SpellFormula 等来源，完整清单留在原始输出；没有 `C_Formula.ini` 来源记录。旧公式参数、节点 flag0x40、AI `+0x5D bit0x04`、掉率与等级相关偏移不能直接映射为这些当前列。继续复用只读资料接口，按原始 `client_id/client_key` 查询；本批没有制造 CSV／JSON 运行资料副本或修改语义字典。

## 死亡候选到两个调用集合

### 输入与归属解析

B01 已确认死亡延迟事件取 `mob+0x75C` 作为 rewardID，零值才回填 killer。`GiveReward(rewardID)` 在 `0x942ACF` 用 `GetLifeEntity` 取归属实体；匹配宠物类型掩码 `0x40B` 时，从实体 `+0x880` 换成主人 ID，并从 `+0x878` 换成主人指针。

`GetLifeEntity@0x6100C0` 处理正 ID 时查 Zone 的角色哈希表，未命中转 `GetCharacterDummy`；负 ID 转怪物查找，零值返回空。此入口不限制为 mob 当前节点，也不是“必须在线”的证明：Dummy 的完整状态／用途未恢复。

本批为容器临时命名：

- `full`：角色指针 set，完整奖励调用集合。
- `xpOnly`：角色指针 set，仅经验调用集合。
- `teams`：队伍 AutoPtr set，按队伍对象去重。
- `participantIDs`：从死亡候选解析出的非归属角色 ID 向量。
- `reportIDs`：随后遍历 full 时写入的 ID 向量。

### 实际处理顺序

```text
rewardEntity, rewardID = 解析传入奖励归属（宠物可换主人）
full = {}; xpOnly = {}; teams = {}
participantIDs = []; reportIDs = []

按 mob[+0x408] 的 ID set 遍历：
    ch = GetCharacter(candidateID, mob.node)
    若 ch 为空或 candidateID == rewardID：继续
    full.insert(ch)
    participantIDs.push(ch.id)
    若 ch.team 非空：teams.insert(ch.team)

若 rewardEntity 非空且 IsA()==7：
    full.insert(rewardEntity)
    若模板不存在或模板 AI[+0x5D] bit0x04 未置位：
        若 rewardEntity.team 非空：teams.insert(rewardEntity.team)

若 mob.node 非空且 CheckNodeFlag(0x40)：
    对 teams 中每个队伍：
        GetLocalMembers(mob.node.ID, members)
        对每个非空、IsA()==7 的成员：
            若成员不在 full：xpOnly.insert(member)

对 full 的每个角色：
    若 mob[+0x7C4] bit0x08：
        依次调用 GiveExp、GiveItem、GiveGold、GiveDKP、
                 GiveProduceExp、GiveHeroIntegral(rewardID,ch)
        再执行情侣经验相关配对分支
    reportIDs.push(ch.id)
    执行成就／击杀活动／情侣任务／REKillMonster 交接

若 mob[+0x7C4] bit0x08：
    对 xpOnly：GiveExp(rewardID,ch)

若 MissionServerConnection 存在且 reportIDs 非空：
    发送 MobDieReport(serverID,nodeTID,mobTemplateID,X,Y,reportIDs)
若 rewardEntity 为角色：调用 SendCaptchaTest
```

容器地址与分支证据：候选 set 是 `mob+0x408`，`0x942C36` 查同节点角色，`0x942C4F/0x942C53` 排除 rewardID；full 的临时 tree 位于栈 `+0x130`，xpOnly 位于 `+0x160`，teams 位于 `+0x190`。`0x943982` 将归属角色另行插入 full，`0x9439B8` 的 AI bit 决定是否收集归属队伍；它不撤销已经收集的其他参与者队伍。

`0x942D73` 查节点 flag0x40，`0x942DE4` 取该队伍的本地成员，`0x942E63..0x942E9C` 排除 full 中的角色，`0x942EA2..0x942EFD` 向 xpOnly 做唯一插入。两组指针 set 保证单次调用不会让同一指针既领完整调用又领第二次 xpOnly 调用；不等于跨死亡事件的持久幂等账本。ID 向量的 push 自身不执行去重，普通 ID set／角色注册关系保证其正常输入来源，不把所有可能别名 ID 的情况概括为已验证。

`CBiology` 构造器 `0x94990C` 将 `+0x7C4` 初值设为 `0x18`，所以 bit0x08 初始开启。本批确认该 bit 门控上述物质／经验调用，但完整关闭生产者尚未恢复。bit 关闭后 reportIDs 与任务相关调用仍执行，不能把该 bit 命名为“所有死亡事件都停用”。

### 节点、距离和存活的准确边界

`CZoneServer::GetCharacter(id,node)` 只转 `CNode::GetCharacter`；后者按 ID 在该节点角色 tree 中找指针，没有坐标距离或状态筛选。直接参与者因此在结算时必须仍能从 mob 节点索引取得；归属角色的另行插入使用全 Zone 的实体查找，没有相同的节点查询门槛。

`GetLocalMembers@0x9C2150` 遍历队伍记录，要求成员记录类型为 1、全 Zone 能取得角色、角色有节点，且节点的 word `+0x16C` 等于传入 nodeID；返回后 GiveReward 再检查实体 `IsA()==7`。它没有检查与怪物的距离、HP 数值或 IsAlive。这里比较的是节点 ID，不把它自动等同地图模板 ID、节点指针相等或现实米制距离。

`CheckNodeFlag` 实际为传入 mask 与 node 的配置对象 DWORD `+0x3E8` 做 AND；本批未恢复 0x40 的正式枚举名，也不根据名称推断“所有野外／所有副本都扩队友经验”。

前批 `Die@0x946620` 对普通分支取 `IsA()==7` 且累计仇恨 > 0 的关系角色，不查距离／alive；模板类别 5 及 AI `+0x5D bit0x04` 有不同分支，沿 B01／B02 记录。上述“没有距离筛选”只覆盖已闭合消费者，不断言物品拾取、特殊活动或其他服务也没有距离政策。

## 实际奖励调用与参数

已按 CBiology vtable 地址点（header `0x11212A0 + 16`）核验，不能只依据符号名称猜调用：

| full 集合调用顺序 | 调用 VA | 虚槽 | 实际消费者／参数 |
| --- | --- | --- | --- |
| 1 | 0x943114 | +0x3F8 | GiveExp@0x946D20(rewardID,ch) |
| 2 | 0x943127 | +0x400 | GiveItem@0x948AB0(rewardID,ch) |
| 3 | 0x94313A | +0x408 | GiveGold@0x93DA80(rewardID,ch) |
| 4 | 0x94314D | +0x410 | GiveDKP@0x93FD80(rewardID,ch) |
| 5 | 0x943160 | +0x418 | GiveProduceExp@0x93DD80(rewardID,ch) |
| 6 | 0x943173 | +0x428 | GiveHeroIntegral@0x93F7F0(rewardID,ch) |
| 配对分支 | 0x9431EB | +0x420 | GiveCoupleExp@0x93C690(partnerID,ch) |
| xpOnly 集合 | 0x9435AB | +0x3F8 | GiveExp@0x946D20(rewardID,ch) |

每个 full 角色的前六项调用均保留同一个解析后的 rewardID，接收角色为当前 full 成员。调用之间没有按前一项实际收益来筛除后续项；金币／DKP／生产经验等的完整公式不在本批还原。

情侣经验分支遍历其他 full 成员及当前角色的情侣关系集合，要求对应记录 word 值 > 0，并且 `IsMyTeam(partnerID)` 返回 true，才调用 GiveCoupleExp；其具体收益消费者和配对重复规则留后续。它不是对 xpOnly 自动执行的通用奖励。

## 经验资格、归属倍率和最终提交

### GiveExp 调用不等于 GainExp 成功

B01 的全 312 条 GiveExp 汇编已确认：模板基础经验 `+0x24<=0` 则返回；按双方虚 `GetLevel` 调 `ExpDeclineRate`，衰减可把经验降至零；队伍加成不是除人数平分。normalExp > 0 才依次调用 `GainExp(normalExp,0)` 与 `GainWeaponExpertExp(expertExp,0)`，即使 expertExp 正值，也不会在 normalExp 非正时单独走这两个提交。

归属系数：角色 ID 等于 rewardID，或 `CCharacter::IsMyTeam(rewardID)` 成立时为 1；否则为 float `0.30000001192092896`。该队伍谓词完整实现遍历当前角色队伍记录并比较成员 ID，不检查成员距离、节点或存活。它决定收益倍率，不负责把任意路人加入候选。

队伍人数由 `GetLocalNodeSize(nodeID,exclude=currentID,count_unconscious=true)` 取得。本批完整读到该 helper 的存活条件为 `count_unconscious || !(member[+0x102]&1)`；调用传 true，所以状态 bit 置位成员仍可计入加成人数。它另外要求成员记录类型 1、角色存在且 IsA 7、不是当前角色、节点 ID 匹配。这里不是按实际收到 XP 的名单计算人数。

### 最终角色经验入口的拒绝门槛

`GainExp@0xA05970` 的本批入口与跳转落点确认：

1. `0xA05984` 检查角色 byte `+0x102 bit0`，置位直接到 `0xA06050` 返回。这个状态与 B02 IsAlive 的部分状态检查相同，但不是此入口的完整 IsAlive 调用，也未直接读 HP 数值。
2. `0xA05991` 检查 word `+0xB38==1`，同样返回；该字段正式业务名未恢复。
3. `0xA059C1` 比较基础等级 word `+0xB28` 与 FunctionSwitch 1 的值，达到或超过即返回。
4. `0xA059EB/0xA05A06` 检查该等级是否落在 Zone 两组经验阈值向量内，超界返回。
5. `0xA05A15` 调 ExpFinal；最终值非正且等级为正时，`0xA06062..0xA06065` 返回，不提交正向经验。

`GetLevel@0x9C3FE0` 在 `+0x1648` 指针非空时委托另一实体的 GetLevel，空时返回基础 `+0xB28`。因此 GiveExp 的虚等级比较与 GainExp 的基础等级门槛也需分别建模，不能把两个 getter 视为始终同一值。

本批未读完 GainExp 的所有升级／特殊阶段分支。已确认普通“不升级”窗口：`0xA05F75` 保存 exp 字段，随后构造 `CNC_CZ_ClientUpdateAttrLong`，属性编号 `0x418`，值取角色 `+0xB30`，`0xA05FBE` 调 NotifyClient。通知不是 Impact 当前 RMI 编号，也未证明数据库调用与通知处于 SQLite 风格原子事务。

### 额外 ExpFinal 修正

`ExpFinal@0x98D0C0` 全 123 条汇编确认，以 exp_type 索引角色 effectAttribute 对象的两个 int→int map（`+0x5A0` 与 `+0x5D0`，缺项默认插入 0）：

```text
bonusPctF = float32(rateMapA[expType]) + float32(rateMapB[expType])
extra = lroundf(bonusPctF * float32(exp64) / 100)
result64 = max(0, exp64 + extra)
```

首次转换 `0x98D0C2` 字节 `f3 48 0f 2a c6` 确认 signed int64→float32，修正反编译中错误的 int32／指针参数显示；仍有 float32 精度损失与普通范围前提。若第二 map 对应值非零，exp_type 为 0..2 且 switch 表对应值非零，`0x98D229` 另调角色虚槽 `+0x360`。该消费者未展开，不仅凭这一调用称其为一次性 buff 扣除或完整效果回滚。

### 武器熟练经验有另一套门槛

入口 80 条汇编确认：FunctionSwitch `0x36` 必须开启；角色 `+0x102 bit0` 与 `+0xB38==1` 都会拒绝；word `+0x21C0` 必须 ≤1，基础等级必须 **>59**；对应武器熟练记录等级须低于 `AllFormulaParas+0x8D8` 的阈值并落在熟练经验向量中。其类型 0 另有公式参数缩放。这里只登记旧端门槛，不把 59 或这些偏移写成 Impact 当前规则；后续升级／保存／通知未完整恢复。

## 物品调用中的归属差异

复用 B01 的 GiveItem 入口与掉落链，本批补查实际常量：接收者非 rewardID 且不在其队伍时，若模板类别 word `+0x30` 不是 4 或 11，则 additive dropRate 加 **−2.0**（`0x948B4D`，常量 `0x104BA3C` 字节 `000000c0`）。加上节点掉率和接收角色属性修正后，上限为 **0.5**（`0x948B7F..0x948BA6`，常量 `0xF363B0` 字节 `0000003f`）。有限普通数值下的实际选择是 `min(rate,0.5)`：cmpnltss生成`0.5>=rate`的mask，andps保留rate、andnps保留0.5，再OR。

这是 GenerateDrop 参数差异，不是简单的“非归属者无掉落”：full 集合内仍会对该成员调用 GiveItem。模板 ID 1..40000 的入口在 `0x948ADE..0x948AE2` 转到 `0x9490C2` 并返回，不走这条普通物品消费者；当前高位模板 ID 不能按旧宽度／区间复制。

普通 `0x948C79` 调 GenerateDrop，参数为 eDropType=0、运行表 `mob+0x840`、fixed_count=0、上述修正率；影响抽选的 killer 是 `GetCharacterAll(rewardID)` 取得的归属角色，monster_id 参数实际截为 ushort。`0x948E52` 的 DropTreasure 则把当前接收者 ch 作为 owner。抽选参考角色与物品接收／落地归属是不同身份，沿 B01 的累计权重及拾取失败落地算法，未重复恢复抽选公式。

没有把这次局部入口／调用证据推广成 GiveItem 全部旁支、拾取或其他服务均无距离／存活限制。额外掉落、金币、DKP 及活动收益仍各有尚未展开的消费者。

## 调用资格矩阵与典型路径

下表区分外层调用资格与消费者最终结果：

| 情况 | full 调用集合 | xpOnly 集合 | 已确认后续差异 |
| --- | --- | --- | --- |
| 归属实体存在且为角色 | 单独插入，未重查 mob 节点 | 被排除 | XP 归属倍率 1；仍有最终状态／等级门槛 |
| 有正仇恨的非归属参与角色，结算时可从 mob 节点取到 | 插入 | 被排除 | 同队 XP 倍率 1，否则 0.3；非同队物品修正有类别分支 |
| 上述参与者队友，自己不在 full | 不因扩队友而插入 | 仅 flag0x40 开启、同 nodeID 并为角色时插入 | 只调用 GiveExp；不能自动获得物品或 full 的任务／活动调用 |
| 死亡状态 bit 置位，但角色仍被节点／队伍解析取得 | 外层未统一拒绝 | 外层未统一拒绝 | GainExp 拒绝；队伍加成人数可以计入；其他调用仍继续 |
| 普通参与者结算时已离开 mob 节点 | 同节点 GetCharacter 返回空则排除 | 是否扩展另看队伍 nodeID 条件 | 归属另行插入的路径不遵守这个同节点查询门槛 |
| 没有被关系候选或归属／队伍扩展选中 | 不入 | 不入 | 0.3 倍率本身不会给任意路人发经验 |

普通单人：仅归属角色时 full 至少包含该有效角色，xpOnly 为空，按 gate 调六项奖励；经验仍需经过等级差与最终提交门槛。多个参与者可以同时进入 full，其收益有归属差异，不能写成归属角色独享全部六项。

普通队伍：有正仇恨的队员先作为直接参与者进入 full，未参与队员仅在 node flag0x40 的扩展政策下进入 xpOnly；队伍加成人数另按当前 nodeID 收集并包含被允许计数的死亡状态成员。不是“全队先平分掉落和经验”，也不是把候选平均分成同一奖励事务。

## 通知、去重与待恢复消费者

full 角色循环在 `0x943226` 把 ID 写入 reportIDs；此处与后续成就／任务相关交接在物质奖励 gate 之外。`0x943468` 调 `SetMonsterKillActivity(ch,0)`，`0x94353C` 将 participantIDs 传给 `SetMonsterCoupleMission`，`0x943559` 调角色 `HandleREKillMonster(mob)`。xpOnly 不经过这个 full 循环。

最终 `0x9436F1` 将含 serverID、nodeTID、monsterTemplateID、XY 坐标与 reportIDs 的消息交给 MissionServer ComposeOutput；已按 RTTI 确认为 **CNC_ZMis_MissionServerMobDieReport**。成就文本相关命令 RTTI 为 **CNC_DBA_AgentDBACommand**。这两类是跨服务交接，不是已经恢复客户端任务 RMI；实际 MissionServer 条件／目标计数消费者尚未读取。

GiveReward 的 pointer set 去重只在本次局部调用有效，函数未建立持久死亡序号账本，也没有因一次 GiveExp 拒绝便取消整个角色的后续调用。B01 延迟事件的阶段值负责其已确认调用路径的一次性处理；后续 C# 实现仍需明确物品／经验／任务幂等和提交边界，不能仅复制集合遍历就宣称奖励事务完整。

## 当前结构映射与最小实现建议

当前 [LocalSceneActor](F:/AI/hxsy/src/server/Impact.Server/Domain/LocalSceneState.cs:13) 只有 ID 与位置；[ZoneSceneRuntime](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSceneRuntime.cs:49) 维护显示／巡逻状态，[目标选择入口](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:231) 仍记录 no skill action。本批奖励候选依赖共享实体、死亡快照、归属、战斗关系和队伍，尚无对应业务链，沿[世界实现审计](v15-implementation-audit-world.md)与 B02 界限。

建议保留当前资料接口、客户端已经验证的显示协议与背包事务，分三项补齐：

1. `DeathParticipationSnapshot` 保存参与 ID／归属 ID 与死亡序号；`RewardRecipientSelector` 构造 full／xpOnly／report 集合。node 作用域、队伍扩展与归属角色 lookup 分开，当前 Impact 规则映射后才设政策值。
2. 各奖励消费者返回提交结果，独立实现 XP 状态／等级、物品生成／入包、任务报告；角色经验与武器熟练经验用不同门槛，不把 GainExp 失败误作所有奖励失败。旧属性 map／数值只作算法参考。
3. 以死亡序号及角色／奖励类型做幂等提交与日志，验证归属单人、两个非同队参与者、未参与队友、死亡队员计数、结算前换节点、经验满级但仍走物品调用等边界；实机再核对当前 UI／掉落表现。

待恢复的具体消费者：节点 flag 与 AI bit 的正式来源／当前映射，完整关闭奖励 gate 的生产者，GetCharacterDummy 生命周期，全部 GainExp 升级／特殊阶段及熟练经验提交，ExpFinal 虚槽 +0x360，GiveGold／DKP／ProduceExp／HeroIntegral／CoupleExp，活动／情侣任务／REKillMonster／MissionServer 条件，以及物品事务和跨服务幂等。它们不能凭通常 MMO 架构补成已确认规则。

## 原始索引与验证

本批原始目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-03/reward-qualification/`。

| 内容 | 原始文件 |
| --- | --- |
| 当前 DB schema／来源／字段字典 | `current_probe.py`、`current-db-source-probe.json` |
| 模块身份／输入哈希／入口调用库存 | `identity-givereward-calls.json` |
| 完整 798 条奖励分派与去重 | `give-reward-asm-000.json`、`give-reward-asm-128.json`、`give-reward-asm-256.json`、`give-reward-asm-384.json`、`give-reward-asm-512.json`、`give-reward-asm-640.json`、`give-reward-asm-768.json` |
| 实际消费者虚槽 | `biology-reward-virtual-slots.json` |
| 节点查找与队伍规则 | `get-character-in-node.json`、`node-get-character.json`、`node-check-flag.json`、`team-local-members.json`、`team-local-node-size.json`、`character-is-my-team.json` |
| 全 Zone 归属查找 | `zone-get-life-entity-asm.json` |
| XP 最终资格与普通通知 | `character-gain-exp-asm-000.json`、`xp-return-level-mission-names.json`、`character-get-level.json` |
| 完整 ExpFinal 与宽度纠偏 | `exp-final-asm-000.json`、`exp-final.json`、`command-types-and-xp-width.json` |
| 熟练经验入口门槛 | `weapon-exp-gates-asm.json` |
| gate 默认值／物品常量与补充窗口 | `qualification-helper-inventory.json`、`reward-gate-and-loot-constants.json` |

GiveReward、GetLifeEntity、GainExp 的反编译失败响应保留；前二者用完整分页汇编补齐，GainExp 明确只恢复选定分支。GiveReward 7 页各 128 条，末页 30 条，合计 798 个独立地址；本批结果未见 MCP `_meta` 截断标记。ExpFinal 全 123 条，额外 offset 128 页为空并标 done，不把空页误作缺失分支。所有原始 job／日志均在忽略的 work 目录，未作为新运行数据来源。

文档检查 `uv run --frozen pre-commit run --files docs/findings/v15-reward-qualification-reconstruction.md` 通过；统一工程检查由主任务汇总。这些验证不等于本批算法已经本地接入或完成实机验收。
