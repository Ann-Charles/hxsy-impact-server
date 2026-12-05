# V15 仇恨、攻击目标与奖励归属还原（B02）

> 2026-10-09 文档校正：本批尚未本地接入属于早期交接，后续[B18](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)已使用实际提交伤害建立被动threat。它不证明主动scan、完整奖励归属与全部原生仇恨公式已实现。

日期：2026-10-08。范围：参考 ZoneServer 的普通受伤、战斗关系、仇恨增量、主目标切换与奖励归属交接。本轮只读研究，未修改业务源码、数据库、字段字典或 IDB，未运行参考包程序；还原结果尚未接入本地服。

## 已确认的主结论

V15 将三类状态分开保存：战斗关系表内的累计仇恨、怪物当前攻击目标、怪物奖励归属 ID。普通首次有效正伤害可以建立奖励归属；仇恨累计与目标切换不会随之改写归属。死亡结算优先保留已有归属，只有零归属才回填 killer，不能概括为最后一击独占。

普通怪的 `Think` 也不是每次直接选择原始仇恨最高者：它按二维距离把候选仇恨除以 1.1 或 1.3，再以当前目标的原始仇恨作为初始门槛，严格超过才选中。近远分界实际为 **距离平方 < 2**；初始化写入者已确认，不能写成“距离 < 2”或“2 米”。

以上均是 **V15 样本已确认代码**，不是 Impact 官服已确认规则。当前 C# 具备资料读取、对象显示、光标标志及巡逻基础，尚无这一实体战斗状态链。

## 样本、端点与证据边界

| 对象 | 来源与完整 SHA-256 |
| --- | --- |
| V15 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`；`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| V15 ZoneServer | 基址 `0x400000`；`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact game.bin | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前 Impact PackageIndex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前规范资料库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SQLite URI `mode=ro` |

参考包“V15.001.01.16”为作者标签，非包内独立版本认证。包内路径与配置比较沿用[野外怪参考报告](v15-wild-monsters-reference.md)。

先读取 README、目录规划和持续还原进度，并执行 `uv run --frozen task ida:check -- --port 13338`，MCP 握手通过。本轮仅经项目 `ida:read -- <job.json> --port 13338` 访问已授权参考端点，`identity-call-inventory2.json` 再次核验模块与完整哈希。当前客户端分析仍使用默认端点 13336；本轮没有将参考库当成当前客户端库。

下文地址为该 ZoneServer 的 VA，RVA = VA − `0x400000`；对象 `+0x...` 为此样本内存偏移，不是当前资料表列号。

| 实际函数 | VA | RVA | 读取覆盖 |
| --- | --- | --- | --- |
| CBiology::GetHurt | 0x9441F0 | 0x5441F0 | 入口与归属／仇恨分支汇编窗口；未恢复全函数 |
| CPlayerFactory::AddHateToLife | 0x582A30 | 0x182A30 | 全 291 条汇编，三页 |
| CCharFormula::AddHate | 0x98C100 | 0x58C100 | 全 373 条汇编，三页 |
| ILifeEntity::CanAddHate | 0xA36BA0 | 0x636BA0 | 完整反编译 |
| ILifeEntity::IsAlive | 0xA33710 | 0x633710 | 完整反编译 |
| CBiology::HookFightingRelation | 0x93C6F0 | 0x53C6F0 | 完整反编译，转入通用 helper |
| ILifeEntity::BecomeFightingCandicate | 0xA3A100 | 0x63A100 | 503 行，500 行与末尾重叠分页闭合 |
| CAI::ChangeOwner | 0xA79260 | 0x679260 | 完整反编译 |
| CAI::Think | 0xA73CF0 | 0x673CF0 | 完整反编译及整数宽度／比较汇编复核 |
| CZoneServer::InitAIFSM | 0x6081A0 | 0x2081A0 | 阈值初始化写入窗口 |
| CAI::Update | 0xA78990 | 0x678990 | 调用时钟与 Think 门控窗口；未恢复全函数 |
| CAI::MobChangePursuit | 0xA74010 | 0x674010 | 完整反编译；调用政策待恢复 |
| CAI::ChangeToNearTarget | 0xA72A80 | 0x672A80 | 完整反编译；调用政策待恢复 |
| CBiology::IsMyEnemy | 0x93CE00 | 0x53CE00 | 完整反编译；阵营矩阵消费者未展开 |

## 先查当前规范资料库

本轮先读 `source_tables`、`source_layouts`、`field_dictionary` 的 schema、来源及字段状态，再研究代码。原始查询为 `current_probe.py`／`current-db-source-probe.json`，没有另外建立运行资料副本。

| 当前来源 | 版本／列数／记录数 | 资料接口底表 | 语义未确认列数 |
| --- | --- | --- | --- |
| `data/db/C_Ai.ini`，source_id 16 | V.3／48／5,119 | `data_ai` | 47 |
| `data/db/C_Biology.ini`，source_id 17 | V.11／71／27,006 | `data_biology` | 68 |
| `data/db/C_Enchant.ini`，source_id 42 | V.3／63／68,061 | `data_enchant` | 62 |
| `data/db/C_Spell.ini`，source_id 107 | V.16／87／18,135 | `data_spell` | 80 |

来源内容 SHA-256：

- C_Ai：`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。
- C_Biology：`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。
- C_Enchant：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
- C_Spell：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。

这次来源查询没有 `C_Formula.ini` 记录。因此 V15 的 `AllFormulaParas+0x48/+0x4C` 不能直接从同名当前来源读取；不据此断言当前版本完全没有公式参数。仇恨倍率／附加值、技能组仇恨、阵营及 AI 标记也没有在本次字典检查中取得当前消费者证据，仍需同版本 MCP 验证。查询继续按 `client_id/client_key`，不使用自增主键代替游戏 ID。

## 三类状态与普通受伤入口

| V15 状态 | 实际用途 | 已确认写入／读取 |
| --- | --- | --- |
| 实体 `+0x378` 战斗关系表，节点 `+0x30` signed qword | 对候选实体累计仇恨；键是实体指针 | Hook 建节点，AddHateToLife 写值，Think 与死亡候选读取 |
| 实体 `+0x368` 指针 | 当前攻击目标 | Hook 初始赋值，Think／近目标 helper／Roam 等改变 |
| 实体 `+0x370` ID | Think 优先处理的指定目标 | Think 读取、失败清零；生产者未完整恢复 |
| 怪物 `+0x75C` ID | 显示归属并传入奖励结算 | GetHurt→ChangeOwner；Return 清零；死亡事件读取或回填 |

### 归属建立发生在仇恨门控之前

`GetHurt@0x9441F0` 在 `0x9444A7` 提交处理后的 HP。随后的实际分支要求 offender 非空、处理后的 damage > 0、AI 指针 `mob+0x360` 非空且 `mob+0x75C==0`，由 `0x9444D4` 跳到 `0x944C78`。

该分支在 `0x944C86` 排除 offender `IsA()==11`；普通角色使用 offender 的 ID `+0x38`。`0x44B/0xC0B/0x50B/0x240B` 特殊类型会尝试用主人 `+0x878` 的 ID，`0xC0B` 还有存储主人 ID `+0x880` 的回退。特殊类型的完整业务含义不在本批展开。

在 `0x944D00` 调用 `ChangeOwner`。其 `0xA7926C` 写 `mob+0x75C=ownerID`，`0xA79272` 增加显示字节 `mob+0x440`，取得效果列表并构造 `CNC_CZ_ClientDisplayMonster`，`0xA792FD` 调用 `BroadCastToCanSee(...,48.0,...)`。已确认真实显示通知调用，未把旧命令编号映射为当前 Impact RMI。

构造器 `CBiology@0x949680` 的 `0x949938` 初始化归属为 0。普通新怪的这条受伤路径因此是“零归属时首次有效正伤害建立归属”，不是按最高仇恨持续改归属。脚本／召唤等其他写入者可能预先指定归属，不能扩大成所有实体的唯一首次写入规则。

本轮 `GetHurt` 栈名存在错误别名：`SpellGroupHate` 在相关窗口实为保存的 offender 指针，`Result` 实为 damage 引用。通过入口 `0x94420C/0x944219` 的寄存器保存复核后判读，未按错误自动变量名解释行为。

### 仇恨门控与模式

随后 `0x94453E` 调用虚槽 `+0x190`，经 vtable 确认为 `ILifeEntity::CanAddHate@0xA36BA0`：当 `hurt_type & 0x10` 时，只允许 offender 已在本实体战斗关系表中的情况；其余类型返回 true。该 bit 正式枚举尚未核对，不直接命名为周期伤害。

门控通过后，`0x944548/0x944550` 的 mode 1 转到 `0x944FB0`，`0x944FF2` 将完整的处理后 damage 送入 `AddHateToLife`；AddFestival=true，bKagemushaSetHate=false。mode 2 在 `0x944ED8` 使用向零截断的 damage/2，并在 `0x944F27/0x944F9D` 分别给当前与解析出的另一实体添加。其余模式不走这两个入口。数字模式的正式枚举名与 mode 2 的特殊伙伴语义仍待验证。

归属建立先于上述门控，所以“取得奖励归属”和“本次增加仇恨”不是一个原子条件。代码中的 `IsAlive@0xA33710` 检查 `+0x102 bit0` 与 `+0x104 bit0` 状态，未直接检查 HP 数值；不能仅因致命命中已经把 HP 写零，就断言这一命中的仇恨一定被拒绝。

## 关系建立与累计仇恨

`AddHateToLife@0x582A30` 的普通入口先排除自身，检查双方 IsAlive；若 defender 为 `IsA()==11` 且 `IsSceneObj@0x93E320` 成立则退出，再调用 caster 虚槽 `+0x110` 的 `IsMyEnemy(defender)`。角色侧对应 `CCharacter::IsMyEnemy@0x9DAF90`，怪物侧对应 `CBiology::IsMyEnemy@0x93CE00`；本批只完整展开后者，不能把怪物谓词当成所有实体的完整规则。

通过后调用双方虚槽 `+0x198` 建立战斗关系。怪物 thunk `HookFightingRelation@0x93C6F0` 转入 `BecomeFightingCandicate@0xA3A100`。普通插入路径把新关系 hate 初始化为 0（`0xA3A9A6/0xA3A9AE`，反向节点 `0xA3A989/0xA3A98C`）；若 `+0x368` 原为空，分别把双方作为首个当前目标（`0xA3A953/0xA3A8ED`），并处理战斗状态虚调用。组队／副本、宠物、PVP 等旁支存在，不混入普通单对单伪代码。

随后 defender 为普通怪或匹配宠物类型时，查找 `defender+0x378` 中 caster 节点，并执行：

```text
delta32 = CCharFormula.AddHate(caster, processedDamage,
                             flatHate, hateRate, groupFlat, groupRate)
next64 = previousHate64 + sign_extend_int32(delta32)
node.hate64 = next64 < 0 ? 0 : next64
```

证据：`0x582C7A` 调公式，`0x582C8B cdqe` 将 int32 返回值符号扩展，`0x582C96` 加节点 qword，`0x582C9A cmovs` 负值置零，普通 `0x582CBF` 与调试分支 `0x582DAA` 写回。负增量可以降低仇恨，累计值下限为 0；不存在此处自动提升至 1 的通用规则。算术按有界正常输入表达，不由这段汇编推导任意超范围输入的安全保证。

另有 `mob+0x690` 相关 `+0x170 bit0x20` 且关系数大于 1 时跳过累计的分支（`0x582D75`）。该标记生产者未恢复，保留偏移与条件，不命名为通用“锁仇恨”政策。Festival／分身的附加递归也未并入普通路径。

## 实际仇恨增量公式

`CCharFormula::AddHate@0x98C100` 返回 int32 增量，本身不写关系表。以有限、正常范围数值说明其执行顺序：

```text
P_damage = AllFormulaParas.float_at(0x48)   // 日志名 eAddHate，值未读取
P_cure   = AllFormulaParas.float_at(0x4C)   // 日志名 eCureAddHate，值未读取

若 offender.IsA() == 7：
    F = max(0, offender.effectAttribute.float_at(0x88))
    A = offender.effectAttribute.int_at(0x30)
否则：
    F = 1
    A = 0

若 damage >= 0：
    H1 = lroundf(damage * (F + float(hateRate) / 100)
                 + A + addHate + P_damage)
否则：
    cureBase = float(-damage) * P_cure
    q = trunc_toward_zero(hateRate / 100)  // 先做整数除法
    H1 = lroundf(cureBase * (F + float(q)) + P_damage + A + addHate)

若 offender.IsA() 为 7 或 0x50B：
    multiplier = trunc_toward_zero((100 + groupRate) / 100)
    H2 = H1 * multiplier + groupFlat
否则：
    H2 = H1

若 offender.IsA() == 11 且模板 AI 对象 +0x5B bit0x02：
    H2 = trunc_toward_zero(H2 * 30 / 100)

返回 int32 H2
```

角色 effectAttribute 指针取自 `offender+0x170`，倍率／附加值加载在 `0x98C5C5/0x98C5CD`；这里只按实际 getter 偏移表达，没有映射为当前字段。正伤害部分在 `0x98C17F..0x98C1BA` 使用 float32 运算与 `lroundf`；负 damage 分支在 `0x98C408..0x98C421` 构造 cureBase，`0x98C2D0..0x98C31D` 对 rate 先整数除法再转 float。其实际日志明确称 AddHateForCure，但本批未恢复所有治疗传播入口。

技能组部分尤其需要保留实际运算顺序：`0x98C24A..0x98C258` 先完成 `(100+groupRate)/100` 的有符号整数商，`0x98C25A` 才乘 H1，`0x98C25D` 加 groupFlat。对于原值 groupRate=10，乘数为 1，不是 1.1。旧日志描述的括号不足以替代汇编证据，也不意味着 Impact 应复制这一旧实现细节。怪物 AI 标记分支在 `0x98C2AB..0x98C2C6` 则先乘 30 后除 100。

实际运算有 float32 逐步舍入、int32 中间结果及 `lroundf` 后取低 32 位。上面公式用于解释普通输入；后续适配需明确数值范围与舍入边界，不能笼统改成全 double 或对所有百分比统一浮点乘法后宣称等价。

## 主目标切换算法

### 指定目标优先

`Think@0xA73CF0` 入口要求战斗关系数 `owner+0x3A0` 非零。若指定目标 ID `+0x370` 非零且当前目标 ID 已相同，直接返回，该分支不再重复执行下列 alive／守卫区域检查。

否则按指定 ID 取实体，要求 IsAlive、以 Z=0 的位移通过 `CheckOutOfGuardArea`，再通过 owner 的 IsMyEnemy。成功在 `0xA73FEE` 写当前目标并返回；失败在 `0xA73DD3` 清指定 ID 后落入普通计算。该字段的生产者和强制目标技能完整生命周期未恢复。

### 普通候选与切换门槛

普通计算要求 owner `IsA()==11` 且模板 `+0x688` 非空：

```text
若当前目标存在且 IsAlive：
    若关系表缺它：BecomeFightingCandicate(owner, current); 返回
    bestScore = float32(current.hate64)
否则：
    bestScore = -1

selected = null
按实体指针有序的关系 map 遍历：
    若 candidate 非 IsAlive：继续
    d2 = (candidate.X-owner.X)^2 + (candidate.Y-owner.Y)^2
    hateF = float32(candidate.hate64)
    若 d2 < 2：
        scoreDouble = double(hateF) / 1.1
        若 scoreDouble > double(bestScore)：
            selected = candidate
            bestScore = float32(scoreDouble)
    否则：
        scoreFloat = float32(double(hateF) / 1.3)
        若 scoreFloat > bestScore：
            selected = candidate
            bestScore = scoreFloat

若 selected 非空、不是 current、且 owner.IsMyEnemy(selected)：
    current = selected
```

已确认门槛初始化：`CZoneServer::InitAIFSM@0x6081A0` 的 `0x608290` 把 `CAI::MinRateRangeSQ2@0x1691670` 写为整数 **2**。`0xA73F31..0xA73F3C` 将该整数转 float 后与 d2 比较，严格 `d2<2` 才走近分支，相等属于远分支。常量 `0x1136B00` 字节 `9a9999999999f13f` 为 double 1.1；`0x1136B08` 字节 `cdccccccccccf43f` 为 double 1.3。早期读取到的静态全 FF 字节不能当作运行初始化值。

反编译把当前／候选 qword 仇恨误显示为先转 int32；已按 `0xA73E5C`、`0xA73F1C` 的 `cvtsi2ss ... qword ptr [node+30h]` 修正为 signed int64→float32。大仇恨值仍会损失 float32 精度，但不是低 32 位截断。

这形成相对当前原始仇恨的约 10%／30% 切换门槛，并在选择候选后按修正分数继续竞争。严格大于，等值不替换；遍历顺序是指针有序 map，不是按距离或仇恨预排序。普通循环先只检查 alive，最后才对最佳候选做 IsMyEnemy；若最佳候选失败，本函数没有继续尝试第二名。它也没有在普通循环逐一执行指定目标分支的 guard 检查。

最终写当前目标在 `0xA73F9F`，没有写奖励归属 `+0x75C`。这两个状态不能合并。

### 调度、其他选择规则与敌我谓词

`CAI::Update` 的 `0xA79070` 调 owner 虚槽 `+0xF8`，实参 4；返回 true 后，取 Timer 的第一个字段与 signed `AI+0xF8 + 2` 比较。严格 `now > last+2` 才在 `0xA791BD` 调 Think，`0xA791C2` 保存本次时钟值，再进入 FSM 更新。这里只确认时钟字段比较，本批未独立闭合计时字段单位；不解释为 2 个客户端帧或 2 毫秒。ProcessMessage 另有 Think 调用，其各消息完整政策待查。

`MobChangePursuit` 的已读 helper 可以按旧属性 bit0x02 把全关系仇恨置 1，或按 bit0x04 把当前目标仇恨置 50，再调用 Think。`ChangeToNearTarget` 会从 alive 关系候选找最近的非当前目标，将其设为当前，并复制它所跟踪的最大仇恨值。两者完整调用入口未闭合，不能写成每个普通怪 tick 都执行；后一个 helper 的最大值整数宽度未另用汇编复核。

前批 `Roam::SelectEnemy@0xA851B0` 在无当前目标时，还会从 alive／guard 筛过的战斗候选集合随机抽取；其 `0xA854CF/0xA854EB` 使用随机取余并在 `0xA854FC` 写当前目标。不同 FSM 入口并不全等价于 Think 的仇恨竞争。见[怪物 AI 代码报告](v15-monster-combat-ai-code.md)及原始 `combat-code/ai/roam-select-enemy.json`／末尾分页。

已展开的 `CBiology::IsMyEnemy@0x93CE00` 会排除自身、和平节点、死亡／特殊状态、部分特殊对象类型，并有角色、竞技场、战场、家族等分支。普通回退读取 target 虚槽 `+0x330` 的 `GetAlignment@0x94AD30`，交给 own 虚槽 `+0x138` 的 `IsAlignmentEnemy@0xA33580`。阵营矩阵和角色侧 `IsMyEnemy@0x9DAF90` 还没有完整展开；既不能凭 biology 类别原值猜阵营枚举，也不能把可攻击光标当作这些运行时谓词。

## 与死亡结算的闭合关系

[B01 死亡与掉落报告](v15-death-loot-reconstruction.md)已确认：`CEventEradicateMonster::Execute@0xD067F0` 在 `0xD06AF3` 取 `mob+0x75C`，零值才在 `0xD06B00` 回填 killer ID，然后 `0xD06B0D` 调 `GiveReward@0x942AB0`。本批补足该字段的普通受伤写入者，确认初始伤害归属与延迟结算相连。

B01 中 `Die@0x946620` 遍历关系表，将 `IsA()==7` 且节点 qword `+0x30>0` 的角色 ID 加入 `mob+0x408` 候选集合。当时没有确认该正值语义；本批从实际写入链确认它是 **累计仇恨值**。这不是“最终只有归属角色拿奖励”的证明：`GiveReward` 的距离、队伍、任务／资格等完整消费者仍未闭合，不能把候选集合直接等同最终获奖名单。

回归路径 `Return::Update@0xA82D50` 在 `0xA83A16` 调 `ChangeOwner(mob,0)`，并清战斗关系与当前目标；前批已有实际窗口证据。怪物脱战回归与客户端离开可见范围，是不同层的清理原因。

## 当前 C# 差距与可保留基础

| 当前源码证据 | 实际行为 | 与本批算法的差距 |
| --- | --- | --- |
| [LocalSceneActor](F:/AI/hxsy/src/server/Impact.Server/Domain/LocalSceneState.cs:13) | 仅 actor／placement／biology ID 与坐标 | 无实体 HP、战斗关系、仇恨、当前目标或奖励归属状态；功能缺口 |
| [LocalSceneState.Advance](F:/AI/hxsy/src/server/Impact.Server/Domain/LocalSceneState.cs:68) | 每次按经过时间重新插值巡逻坐标 | 无受伤、追击／攻击／回归状态；当前巡逻是简化显示政策 |
| [可见范围重入](F:/AI/hxsy/src/server/Impact.Server/Domain/LocalSceneState.cs:89) | 为客户端淡出留时间再复用 live ID | 这是观察者可见性间隔，不是怪物死亡或重生时钟 |
| [ZoneSceneRuntime 构造](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSceneRuntime.cs:49) | 本运行实例持有 LocalSceneState | 未构建跨观察者共享的权威战斗实体；不能在各连接里独立累积同一怪仇恨 |
| [显示交互类型](F:/AI/hxsy/src/server/Impact.Server/Domain/LocalSceneInteraction.cs:10) | 当前同版本资料列 11 与抓包支撑 type／flags；type 2／5 可攻击光标 | 保留当前证据，不据旧偏移覆盖；此类明确不实现 aggro AI 或完整阵营矩阵 |
| [目标请求](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:231) | 解析并记录客户端目标选择，日志说明 no skill action | 客户端选择目标尚未成为服务器技能／伤害入口，不能当作怪物当前目标策略 |
| [ClientSceneCatalog 字段映射](F:/AI/hxsy/src/server/Impact.Server/Persistence/ClientData/ClientSceneCatalog.cs:151) | 按 source／section／field_dictionary 复原当前资料 | 可保留；当前资料解析与运行战斗状态应分别建模 |

严重度：这些是基础战斗缺口，直接影响怪物是否还击、多人争夺、脱战重置与死亡奖励资格，不是给现有巡逻添一个光标判断就能补全。当前版本客户端已验证的显示 flag、模型／坐标、原始 ID 与资料来源接口可继续使用；旧端类型常量、阵营和属性偏移需要版本适配。

建议最小接入分三项，作为接口设计建议而非已实现功能：

1. 在共享地图实例建立权威 `WorldEntity`／`FightingRelation` 状态，关系以稳定 actor ID 索引，保存 signed long 仇恨、当前攻击目标、指定目标和独立奖励归属。观察者只负责同步显示；可见性移除不删除全局战斗状态。
2. 在处理后伤害提交处接 `ClaimRewardOwner` 与 `AddHate`，分别门控；`HateFormula` 接收当前版本已经验证的参数，再由 `TargetPolicy` 执行候选选择与防抖切换。不能把 V15 对象地址、raw bit 或参数值硬编码为 Impact 字段。
3. 串接死亡／回归清理与奖励候选快照，并补角色／怪物阵营消费者和完整 GiveReward 资格。先验证两玩家伤害、切目标不改归属、负增量下限、d2=2 边界、严格相等不切换，以及回归后重新归属；再扩展治疗、宠物和强制目标。

## 证据索引、失败与待验证

原始目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-02/hate/`。job、日志和未完成响应保留，便于重放审计，不作为运行资料源。

| 结论／用途 | 原始文件 |
| --- | --- |
| 当前 DB 来源、schema、字段状态 | `current_probe.py`、`current-db-source-probe.json` |
| 模块／完整输入哈希／调用库存 | `identity-call-inventory2.json` |
| 工厂完整关系／累计算法 | `add-hate-disasm-000.json`、`add-hate-disasm-140.json`、`add-hate-disasm-280.json` |
| 完整仇恨增量公式／整数次序 | `hate-formula-disasm-000.json`、`hate-formula-disasm-140.json`、`hate-formula-disasm-280.json` |
| 受伤入口、归属与模式分支 | `hurt-entry-130.json`、`hurt-disasm-000.json`、`ownership-hurt-windows.json`、`target-ownership-field-writers.json` |
| 关系初始化／vtable／alive／hurt bit | `become-fighting-candidate.json`、`become-fighting-candidate-tail.json`、`monster-hook-fighting.json`、`base-hook-fighting.json`、`life-is-alive.json`、`can-add-hate.json` |
| 归属写入／显示通知 | `change-owner.json` |
| 完整普通目标选择及附加 helper | `ai-think.json`、`ai-change-pursuit.json`、`ai-change-near-target.json` |
| 调度与 qword 整数宽度复核 | `think-update-asm-windows.json` |
| 真正阈值初始化／double 常量／敌我虚槽 | `threshold-time-enemy-slots.json` |
| 怪物敌我谓词 | `monster-is-my-enemy.json` |

`AddHateToLife`、`AddHate`、`GetHurt`、`AI::Update` 的首轮反编译失败响应已保存；前二者已用完整 MCP 汇编分页补齐，后二者只读目标分支，不声称完整恢复。关系 helper 首页 500 行标记 truncated，末页从 offset 490 补齐 503 行；检查 MCP 截断标记，不能只因 cursor=done 就宣称全文。早期 `identity-call-inventory.json` 的 Python 变量作用域错误保留，修正后 `identity-call-inventory2.json` 已成功；`min-rate-range-global-init.json` 查到的全局构造没有写阈值，最后以真正 `InitAIFSM` 写入者为准。

仍待验证：当前 Impact 的公式参数／仇恨属性／技能组字段，角色敌我谓词及阵营矩阵，指定目标生产者，特殊减仇恨／重置效果消费者，完整治疗仇恨传播，MobChangePursuit／ChangeToNearTarget 调用政策，完整队伍与距离奖励资格，以及普通重生／生成器交接。本批不据通常 MMO 架构补造这些规则。

文档验证：`uv run --frozen pre-commit run --files docs/findings/v15-hate-ownership-reconstruction.md` 通过。这是记录格式／归档检查，不是本批算法的本地服实现或实机验收。
