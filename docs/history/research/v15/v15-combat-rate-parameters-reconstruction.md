# V15命中、闪避与防御换算参数（B06）

日期：2026-10-08。已确认参考端公式参数的原键到数组槽映射，补齐普通命中、基础暴击、
闪避和防御减伤的换算契约。**参数槽不减1；防御、闪避和暴击并非总选同一个等级行。**
这些是V15参考算法，不是当前Impact官方公式。本分项没有新增施法或修改数据库。

## 样本与证据

- 参考ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：`ZoneServer`，image base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  下文为该样本VA；RVA = VA − `0x400000`，偏移不作为当前结构。
- 开始前执行`uv run --frozen task ida:check -- --port 13338`，显式端点握手成功；
  项目`ida:read`实际核对模块、基址与完整输入哈希。只读MCP，不切换或修改IDA数据库。
- 本批新增证据：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-06/rates-parameters/`。
  13项实际MCP查询没有工具错误、stderr或服务输出截断；LoadAllFormulaParas完整232条、
  DemandParam完整26条、参数reader完整44条汇编。`load-formula-asm-256.json`是越过尾部的空页，
  保留原响应，覆盖证明只使用0/128两页。
- 命中等四条完整反编译复用`work/exports/v15-server_ff7e039fe330/combat-code/damage/`；
  本批离线复核其完整游标及数据流，没有把既有结果计作本批新查询。

先查当前规范SQLite的dataset、来源记录、布局及100项字段字典，再核对参考端消费者。
当前game SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前C_Level/C_Parameter非键字段的语义不由下述旧端代码自动升级。

## 参数装载：原key就是槽号

| 实际入口 | 证据与行为 |
| --- | --- |
| LoadAllFormulaParas `0x8B0320` / RVA `0x4B0320` | `0x8B0337`查最大参数ID；准备1200个float槽后从key0逐项读取 |
| GameData虚槽 `+0x338/+0x340` | B03 `game-data-attribute-slots.json`实际指向QueryParameter `0xC24BF0` / GetMaxParameterID `0xC23FF0` |
| 参数读取 `0xC24BF0` / RVA `0x824BF0` | 按原uint32键查询CParameterData，返回对象`+4`的float；没有定义返回0 |
| 原文读取 `0xCC0AF0` / RVA `0x8C0AF0` | 原列1经strtol写DWORD键及输出key，列2读float写`+4`，列3读字符串写`+8` |

装载核心汇编`0x8B04F8–0x8B0526`：

```text
key = 0
do:
    value = GameData.QueryParameter(key)       // 虚槽+0x338
    AllFormulaParas[key] = value              // [base + key*4]
    key += 1
while key != 1200
```

没有`key−1`、按source_row排列或压缩缺号。最大ID应为1199：`GetMaxParameterID`实际取
有序树最后节点的key（`0xC24012–0xC2401B`），不是记录数量。
最大ID不同只进入条件日志后继续装载，不能将旧端的日志分支实现成已有拒绝/回滚。
参数row缺失的0来自QueryParameter，与“当前客户端没有同键”是不同问题。

现在可将旧端**float字节偏移/4**换算为旧参数原键；只对这个经过验证的vector有效。
不能把C++对象字节偏移普遍除4，也不能由此确定当前客户端参数消费方式。

参考包S_Parameter原文SHA-256为
`1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`，V.1/3列/1084行。
当前规范库C_Parameter为V.1/3列/976行，原文SHA-256
`d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。
按原始client_key的定向比较见`parameter-source-values.json`：

| 参考消费者 | 旧byte offset / 原key | V15原列2 | 当前同key原列2 | 当前状态 |
| --- | --- | --- | --- | --- |
| 命中基础项 | 48 / 12 | 100 | 无该key | 当前资料缺口，不能默认0代替基础命中 |
| 等级上限等消费者 | 88 / 22 | 120 | 120 | 值对应；本批未验证当前消费者 |
| 防御溢出额外上限 | 3336 / 834 | 5 | 5 | 同上 |
| 防御溢出需求放大 | 3340 / 835 | 3.5 | 3.5 | 同上 |
| 觉醒换算门槛 | 3660 / 915 | 100 | 100 | 同上 |

旧注释仅作为旁证，语义来自实际消费者。缺少key12不证明当前服务端不需要基础命中参数，
也不证明当前客户端最终公式为0；后续可集中设置有来源标签的候选策略，不能伪称规范库已提供该值。
本批未另建运行JSON/CSV参数源，也未将参考端全参数表导入当前资料库。

## 等级需求量：先区分计算等级与查表等级

DemandParam `0x982CF0` / RVA `0x582CF0`的完整26条指令确认float32逐步计算：

```text
if signed16(level) > trunc_to_int32(P915) and signed16(awakenDivisor) > 0:
    q = max(0, float32(float32(level*level + 30) / awakenDivisor))
else:
    q = min(280, max(0, float32(float32(level*level + 30) / 20)))
```

`level*level`由先将signed16等级转float32、mulss再addss完成，不先做整数平方。
高等级且有有效分母时不再限280；fallback传入awakenDivisor=0，采用后一条。
三个消费者取得CLevelData原始`+346`的signed16作为候选分母；该数据属于**C_Level等级行**，
不是C_SpellFormula行。GameData虚槽`+0x268`实际为QueryLevel
`0xC243D0`，B03实际绑定及完整QueryLevel结果证明查询参数是等级的低byte。

普通类型下的区别如下；特殊ElfPet类型1291另用GetValidLevel，保留其边界：

| 函数 | 用于q的等级L | 用于取得+346分母的等级行 |
| --- | --- | --- |
| CriticalRate `0x984DC0` | 攻击方等级 | **攻击方**等级低byte |
| CalculateDodgeRate `0x985860` | 防守方等级 | **攻击方**等级低byte |
| CalculateDefenceReduce `0x9854E0` | 防守方等级 | **防守方**等级低byte |

角色type7攻击普通生物type11时，上述L均改为两者等级的较小值。
Critical/Dodge仍查询**攻击方原始等级**低byte的行；Defence则查询**调整后的min等级**低byte行
（`0x985537`）。例如攻击方1级、目标5级时，Defence取1级行；反过来5级打1级时，
Critical/Dodge取5级行、Defence取1级行。不能顺手把三者统一成“min等级选同一行”。
这是旧代码真实差异，不是笔误修正建议。
没有行时走DemandParam(L,0)。`+346`到原始S_Level列及当前C_Level列尚未闭合，
本批类型辅助查询只取得前向类型而未取得成员，不将它用作字段已恢复的证明。

## 普通命中、基础暴击与闪避

以下算式描述有限数值、q>0的普通链，E是旧EFBonusAttr的float槽，
不是当前buff字段索引。已有完整反编译分别为`hit-rate.json`、`critical-rate.json`、`dodge-rate.json`。

基础暴击：`clamp(float32(Critical/q),0,100)`；MagicCriticalRate之后还加入技能、效果、
元素与武器修正，不能将这一项当最终暴击概率。实际虚槽`+0x238`已核对为GetCritical。

闪避分两层，再加固定比例修正：

```text
d = clamp(float32(Dodge/q), 0, 95)
if E47 != 0:
    overflow = (Dodge - float32(q*95)) / float32(float32(E48/10)*q)
    d += min(E47, max(0, overflow))
d += clamp(float32(E44/10), -50, 9999)
if d <= 95+E47: return max(0,d)
return 95+E47
```

这是普通有效正cap/step参数的展示式；原代码仅检查E47非零，没有同时拒绝E48=0，
负cap、除零与NaN分支不能由这条数学简写声称已作安全处理。
GetDodge实际虚槽`+0x268`对应角色`0x9C4C10`、生物`0x94AF10`；
相同槽号在GameData里是QueryLevel，不可混用对象虚表。

命中阈值仍是：

```text
H = float32(float32(float32(P12 + attacker.HitRate) + spell.HitRateRevice) - dodge)
if attacker.type == 7: H += signed16(HitRateExt)
if spell exists: H += GetSpellGroupData(13, spell.group)
threshold = lroundf(float32(max(5-defender.AttrRate[25], H) * 100))
```

没有10000上限。最终抽签复用完整`hit-magic-asm-000.json`：`0xA9A03C`实际比较
`r13w/r15w`并用signed `jg`，即**阈值低16位按signed16解释**严格大于`random()%10000`才命中。
不能删除这个窄化又宣称逐位复刻旧端；当前候选实现可明确选择安全范围，但须作为本地策略登记。
生物type11的浮空分支`0xA9A078–0xA9A090`可绕过普通命中比较；后续觉醒额外闪避也另处理。
最终成功/未命中标志不能直接当作Impact S8941标志。

## 防御减伤：75%以后仍有消费者

令F=GetDefence，q为前述该函数等级需求量，P为已映射的旧参数原键。
在q>0、cap/step非负且有效的普通条件下，阶段顺序为：

```text
R = clamp(float32(F/q), 0, 75)
consumedOverflow = 0
if F/q >= 75:
    step = max(P835,1)
    e1 = min(P834, max(0, (F-float32(q*75)) / float32(q*step)))
    R = float32(75+e1)
    consumedOverflow = float32(e1 * float32(q*step))
if E45 != 0:
    e2 = min(E45, max(0, (F-float32(q*75)-consumedOverflow) / float32(float32(E46/10)*q)))
    R += e2
return R
```

真实分支`0x9855CD/0x98584F`含“超过或等于75”进入第一层；第二层只消费扣除
第一层已经用掉的防御余额，不对同一余额重复计算。取整分母与乘减分别为float32。
旧P834=5、P835=3.5且无第二层效果时，可达80；不是把所有防御永远钳成75。
但这个返回值还要进入技能伤害中的`max(25-AttrRate[23],100-R+2L)`等后续步骤，
**R=80不自动等于该技能最终减伤80%**。完整伤害顺序见[已有计算链](v15-combat-calculation-code.md)。
特殊效果负值、无效步长、PVP/元素及伤害保护均另有门槛，未由本简式吞并。

## 当前接入边界

1. 可参考上述职责与分阶段公式，用C#显式区分float32、signed16窄化、lroundf的半值远离0取整。
   不合并浮点阶段后声称逐位相同，随机输入由服务端提供并便于受控验证。
2. 当前等级行、属性getter、E槽语义及服务器专用参数仍需当前数据/消费者映射。
   当前同键数值相等只支持对照；key12缺失必须保留，不把整个参数vector当已在客户端库中恢复。
3. B06当前怪物模板HP已有[独立证据](../../implementation/scene/biology-combat-data.md)，
   技能字段状态见[当前技能资料](../../implementation/combat/skill-combat-data.md)。共享实体位置/HP层可先继续接入，
   普通成功施法、完整结果与全部伤害计算仍按对应缺口处理。

辅助完整性索引见`evidence-integrity.json`；本分项和B06的真实源码改动分别登记，
参数研究本身不计作战斗功能已上线或实机已验证。
