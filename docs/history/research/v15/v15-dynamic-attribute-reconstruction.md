# V15动态属性getter还原（B03）

日期：2026-10-08。本批把B01装备、B02固定/比例效果贡献追到角色最终MaxHP、Attack和Defence，
恢复了普通链的算式、武器消费、点数/等级修正、属性互转及取整边界。
**HP点数与比例修正相乘，攻击修正相加；不能把全部属性套入一条统一倍率公式。**
基础成长对象类型已经确认，但填值/按职业等级选择的写入者仍需后续恢复。
本轮仅研究和文档，没有修改源码、数据库、IDB或运行服务。

## 样本、当前来源与完整性

- 参考ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：ZoneServer，ELF64，base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  下文VA、RVA和对象偏移均属于此样本，不作为当前Impact结构。
- 已先运行`uv run --frozen task ida:check -- --port 13338`；握手成功，
  `input-identity.json`实际读取模块及完整输入哈希。查询只用显式项目MCP端点13338。
- 本批raw：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-03/attributes/`。
  下文短文件名相对此目录；复用B01证据时另给目录。
- `evidence-index.json`索引49份MCP结果，无isError或stderr。
  MaxHP、Attack、Defence汇编分页完整覆盖267、279、379条唯一指令。
  SetLevel反编译失败已补齐192条汇编，未改类型绕过错误。
- `base-growth-windows.json`和`character-type-detail.json`有输出截断，已从同一MCP端点下载
  对应`*-full.json`。前者采用相关初始化窗口；后者的广泛类型/虚表发现结果未用于猜测结构，
  GameData关键槽另用`game-data-attribute-slots.json`定向验证。
- 主反编译MaxHP142行、Attack161行完整分页；Defence224行复用B01完整分页并补本批全汇编。
  Recover219、Critical228、Dodge236行也已分页保存，仅归档它们的派生入口，不声称全部分支已恢复。

当前数据先查规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`，
`current-metadata.json`保存dataset、source_tables/source_layouts、字典及各选表两条原始行。
game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 当前表 | 列数/条数 | 原文SHA-256 |
| --- | --- | --- |
| C_Level.ini | 97 / 150 | ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5 |
| C_Parameter.ini | 3 / 976 | d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831 |
| C_Class.ini | 54 / 15 | e6632baa2b22ce9a208249bc87d443e72c4b860f0f31818ab0fc00da4ee26fad |
| C_SpellFormula.ini | 22 / 180 | 8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc |
| C_Biology.ini | 71 / 27,006 | 10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450 |
| C_Enchant.ini | 63 / 68,061 | a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |

C_Level与C_Parameter字典目前仅ordinal1为source_key，其余列unverified。
本批不将旧对象偏移改写成当前fieldOrdinal，不把15行C_Class当成当前21种武器职业成长定义。
用于AttrBasePlus的SpellFormula与本批角色成长LevelData是两条不同输入，不能因都有六项属性而互换。

## 已确认地址与贡献输入

| 消费者 | VA / RVA | 证据 |
| --- | --- | --- |
| CCharacter::GetMaxHP() | 0xA1FED0 / 0x61FED0 | character-max-hp.json |
| CCharFormula::MaxHP(Character,bool) | 0x988E80 / 0x588E80 | max-hp-formula-*.json、max-hp-asm-*.json |
| CCharacter::GetAttack(float,bool) / GetAttack() | 0x9CEDE0 / 0x5CEDE0；0xA1FDE0 / 0x61FDE0 | character-attack-*.json、attack-default-asm.json |
| CCharFormula::Attack(Character,float,bool) | 0x97ED20 / 0x57ED20 | attack-formula-*.json、attack-asm-*.json |
| CCharacter::GetDefence() / CCharFormula::Defence | 0xA1FE80 / 0x61FE80；0x983610 / 0x583610 | B01 character-defence-getter/formula；本批defence-asm-*.json |
| CCharFormula::MeleeDamage / MagicDamge | 0x9822B0 / 0x5822B0；0x982360 / 0x582360 | B01 character-melee-formula.json、character-magic-formula.json |
| DemandParam / CalculateSurplusDefence2HP | 0x982CF0 / 0x582CF0；0x988C90 / 0x588C90 | demand-param.json、surplus-defence-to-hp.json |
| CCharacter::RefreshAPAttr | 0x9E7720 / 0x5E7720 | refresh-ap-attribute.json |

B01 raw指`work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/equipment/`。
复用文件及当前源码哈希均索引于本批`evidence-index.json`。

所有下面的角色普通链均先在包装getter判断状态word `+0xBEC`：
signed负值或bit1置位走关联Biology分支；关联对象不存在返回0。
本批恢复Character正常分支，未将变身/关联生物算法混入其中。

令六项顺序为原生`Attack/Critical/Recover/MaxHP/Defence/Dodge`。
名字Recover保留原样，不能自动解释成每秒HP恢复。

| 输入 | V15位置/已确认来源 |
| --- | --- |
| G：基础成长 | owner+0x6A8指向独立CLevelData；六项为对象+0x14..+0x28 |
| EQ：公共装备汇总 | owner+0x6B0..+0x6C4；B01穿脱实际增减22项，武器排除索引0/11 |
| I：固定效果贡献 | owner+0x170属性块的+0..+0x14；B02 AttrBase模式0/Plus模式1写入 |
| R：比例贡献 | 同属性块+0x58..+0x6C；B02 AttrBase模式1/2写入 |
| Q：另一整数贡献 | owner+0x7AC..+0x7C0；旧日志称EQPet，本批未展开其全部写入者 |
| T：称号整数贡献 | owner+0x8A8..+0x8BC；RefreshAPAttr遍历拥有项，经QueryTitle查定义并逐项累加 |
| PP：已分配点数 | owner+0xBCC..+0xBE0；SetLevel汇编另确认与攻击/防御点数余额联动 |

成长对象类型不是由日志名推断：`CCharacter::Init@0xA0C7A0`的
`0xA0D3DC`分配0x208字节、`0xA0D401`调用CLevelData构造器、`0xA0D414`存owner+0x6A8。
初始化窗口在`base-growth-windows-full.json`；对象后续如何填值及选择成长行尚未闭合。

GameData实际虚表`0x116B020`的槽`0x268`为QueryLevel `0xC243D0`，
槽`0x260`为QueryTitle `0xC24AC0`，见`game-data-attribute-slots.json`。
RefreshAPAttr不是读取同名能力/职业表：它清空旧称号汇总，查询每个拥有title ID，
定义+0x48的等级要求通过后把+0x30..+0x44六项加入T，再按需NotifyRefreshAttr。
本批没有把这些旧偏移当成当前C_Title的源列。

## 精度约定与点数/等级修正

下文是**不溢出、有限float、定点中间结果非负**的普通有效输入伪代码。
原生某些求和先按32位、乘除再按64位，过强负效果、溢出、NaN与超大无符号转换另留边缘输入；
不把C++潜在回绕写成当前C#默认政策。

- `f32`表示每次单精度运算；先相乘再相加的顺序必须保留。
- `roundf`为实际lroundf，半值远离0；`trunc`为cvttss2si向0截断。
- `udiv`表示实际无符号64位整数除法。普通非负输入下是向下取整。
- 原生多阶段`(numerator + divisor/2)/divisor`是整数阶段舍入，不能提前合并成一次float乘法。
- `P@offset`是AllFormulaParas所指内存的float字段，offset为V15字节偏移；
  尚未证明offset/4就等于当前C_Parameter client_id。

已分配点数的主要输入为：

```text
pp_attack = roundf(f32(100 * f32(PP[Attack] * P@0x04)))
pp_hp     = roundf(f32(100 * f32(PP[MaxHP]  * P@0x10)))
pp_def    = roundf(f32(demand(level, awaken) * f32(PP[Defence] * P@0x20)))

demand(level, awaken):
    square_plus = f32(f32(float(level) * float(level)) + 30)
    if level > trunc(P@0xE4C) and awaken > 0:
        return max(0, f32(square_plus / float(awaken)))
    return clamp(f32(square_plus / 20), 0, 280)
```

awaken来自QueryLevel(level)返回对象+0x15A的signed short；缺定义时为0。
普通分支最大280，而超过阈值且awaken有效的分支没有同样的280钳制。
参数/等级当前源字段映射待补，不能凭150条C_Level记录猜当前阈值或分母。

## 最终Attack：比例与点数相加

输入`equip_attack`是float32，由武器选择链提供。实际算式：

```text
r = clamp(R[Attack], -500, 99999)
base = trunc(f32(float(G[Attack]) + equip_attack))
multiplier = trunc(f32(float(pp_attack) + f32(f32(r * 10) + 10000)))
accumulator = base * multiplier + 10000 * (I[Attack] + Q[Attack] + T[Attack])

if attr_conversion:
    accumulator += trunc(f32(f32(Defence(false) * E@0x10C) * 100))
    accumulator += trunc(f32(f32(Recover(false) * E@0x118) * 100))
    accumulator += trunc(f32(f32(Critical(false) * E@0x12C) * 100))
    accumulator += trunc(f32(f32(MaxHP(false)   * E@0x140) * 100))

extra = E@0xC8 <= -100 ? 0 : roundf(f32(f32(E@0xC8 + 100) * 100))
value = udiv(accumulator * extra + 50000000, 100000000) + trunc_int32(E@0xE0)
return clamp(value, 0, 99999999)
```

E表示owner+0x170属性块，互转系数、额外倍率和平加仍按原始字段命名。
基础/点数/固定贡献在`0x97EDE0–0x97EE3A`；额外倍率、末端平加和钳制在
`0x97EE88–0x97EF00`；互转分别为`0x97F0CD/0x97F13F/0x97F1AD/0x97F21B`后各自的乘截断链。
互转调用其他getter时传false，避免再次执行同层互转；并不是让全部buff失效。

反编译中出现的“多一个float参数/默认equip_attack未初始化”是类型呈现问题，
没有照此写算法。参数化Attack汇编`0x97ED37`保存xmm0；默认GetAttack()
`0xA1FE15 xorps xmm0,xmm0`明确传入equip_attack=0，再尾调用Attack(true)。

互转处还调用了`lroundf(other * coefficient/100)`，但结果保存到日志用局部量；
真正加入定点accumulator的是随后`other * coefficient * 100`的cvttss2si结果。
例如Attack互转在`0x97F0FF`的lroundf与`0x97F132`的截断用途不同。
不能以日志显示整数替代参与最终计算的分阶段定点量。

### 普通攻击与技能攻击的武器输入

MeleeDamage `0x9822B0`已经完整保存：

```text
W = GetWeaponItem(owner, equip_loc)
weapon_attack = W != null ? W.Attribute[0] : 0
equip_attack = f32(float(EQ[Attack]) + float(weapon_attack))
return clamp(GetAttack(equip_attack, attr_conversion), 0, 99999999)
```

默认GetMeleeDamage()选择原生equip_loc=5、attr_conversion=true。
因此不能先把全部武器攻击加入公共EQ[0]，再额外消费武器一次。

MagicDamge `0x982360`原函数名保留；它是按技能武器需求选择攻击输入，不能仅凭名字限定为法师技能。
普通主/副武流程恢复如下：

- 有spell：主武在mask=0或对应武器bit命中时纳入；副武只在对应bit命中时纳入。
  旧类型索引是template_type−7且范围0..17，这个枚举范围不复制为当前21职业的判断。
- 无spell：优先主武；没有主武才取副武；都无时取CWeapon::TwoHand的基础输入。
- 命中的副武类型还读取E+0x4F4中的对应signed short修正。
  实际修正作用于已选武器攻击总和，不应凭“副武”名称只乘副武那一项。
- 计算`equip_attack = EQ[Attack] + weapon_sum + f32((sub_rate/100)*weapon_sum)`，
  再调用GetAttack(true)，最终钳到0..99,999,999。

主武存在但不符合某技能时不会一律以空手替换；实际空手分支检查的是主武对象是否存在。
当前要复用选择算法，但武器掩码、部位与类型仍从当前ClientSkillCatalog/物品定义映射。

## 最终MaxHP：比例与点数相乘

HP的第一个整数阶段保存的是百分之一HP定点量，取整后才叠加互转和后续倍率。

```text
r = clamp(R[MaxHP], -500, 99990)
rate = trunc(f32(r + 1000))
base = G[MaxHP] + EQ[MaxHP]
fixed = I[MaxHP] + Q[MaxHP] + T[MaxHP]
accumulator = udiv(base * (pp_hp + 10000) * rate + 10000000 * fixed + 50000, 100000)

if attr_conversion:
    accumulator += trunc(f32(MeleeDamage(false) * E@0x100))
    accumulator += trunc(f32(Recover(false)     * E@0x120))
    accumulator += trunc(f32(Critical(false)    * E@0x134))

surplus = max(0, CalculateSurplusDefence2HP(owner))
surplus_multiplier = roundf(f32(surplus + 100))
extra_multiplier = E@0xD4 < -100 ? 1 : roundf(f32(f32(E@0xD4 + 100) * 100))
value = udiv(accumulator * surplus_multiplier * extra_multiplier + 50000000, 100000000)
value += trunc_int32(E@0xEC)
minimum = owner.flag_102_bit1 ? 10 : 1
return clamp(value, minimum, 99999999)
```

普通主算式在`0x988F26–0x988F7D`；超额防御及额外倍率在`0x988FC4–0x98905F`；
下限/上限在`0x989075–0x9890BA`及`0x9893CF`。
HP额外倍率低于−100时实际采用整数1；等于−100时按公式得到0。
这与Attack/Defence的“<=−100时0”不同，不能合成同一个不带策略参数的helper。
flag_102_bit1完整业务命名未恢复，仅记录它导致最小HP从1变为10。

与Attack的区别可用普通非边缘输入说明：若pp的定点增量=1000、R=100，
攻击在倍率中相加，约为1.20倍；HP将1.10与1.10相乘，约为1.21倍。
还应保留HP第一阶段的整数舍入，不能把这个例子当成忽略取整的完整公式。

### 超额防御转HP

`CalculateSurplusDefence2HP@0x988C90`的62行完整反编译已经恢复：

```text
limit = trunc_int32(P@0xC50)
if limit == 0: return 0
d = demand(level, awaken)
defence = Defence(false)
if limit <= 75:
    surplus_defence = defence - trunc(f32(d * limit))
else:
    first = trunc(f32(75 * d))
    width = f32(max(P@0xD0C, 1) * d)
    second_ratio = min(P@0xD08, max(0, f32((defence - first) / width)))
    surplus_defence = defence - first - trunc(f32(width * second_ratio))
if surplus_defence <= 0: return 0
return clamp(f32(powf(float(surplus_defence), 0.5) / 13), 0, 20)
```

这里的参数值没有按当前C_Parameter猜填，表映射仍待做。
MaxHP(false)仍会调用这个helper和Defence(false)，false并不关闭所有派生关系。
本批没有把防御超过面板75%直接解释为恒定加20%HP。

## 最终Defence：点数固定加算，无同样的末端钳制

```text
pp = pp_def
r = clamp(R[Defence], -500, 99990)
multiplier = trunc(f32(f32(r * 10) + 10000))
accumulator = (G[Defence] + EQ[Defence]) * multiplier
accumulator += 10000 * (I[Defence] + Q[Defence] + T[Defence] + pp)
if attr_conversion:
    accumulator += trunc(f32(f32(MeleeDamage(false) * E@0x104) * 100))
    accumulator += trunc(f32(f32(Recover(false)     * E@0x124) * 100))
    accumulator += trunc(f32(f32(Critical(false)    * E@0x138) * 100))
extra = E@0xD8 <= -100 ? 0 : roundf(f32(f32(E@0xD8 + 100) * 100))
value = udiv(accumulator * extra + 50000000, 100000000) + trunc_int32(E@0xF0)
return int32(value)
```

Demand与点数在`0x983679–0x9836DE`；主贡献在`0x98376E–0x9837A1`；
额外倍率/平加/返回在`0x9837E9–0x983869`；三项互转在`0x9838C5/0x98393D/0x9839B5`。
**这份Defence函数和普通GetDefence包装没有Attack/HP的0..99,999,999末端钳制。**
不能把别的getter的钳制当成此函数隐含行为；负值/超范围如何按当前领域限制应另作策略。

旧日志字符串包含Mhp2Def，但完整函数实际只有攻击、Recover、Critical三项互转，
没有GetMaxHP调用来添加那一项。日志字段或名称不能代替消费者证据。
Defence数值还不是客户端显示的减伤百分比；DefenceRate/PVP等后续消费者未在本批全量恢复。

## Critical、Recover、Dodge与未恢复范围

已归档派生入口：Critical `0x9845D0`（RVA0x5845D0）、Recover `0x983E30`
（RVA0x583E30）、Dodge `0x982D70`（RVA0x582D70）。
普通点数分别读PP[Critical]*P@0x08、PP[Recover]*P@0x0C、PP[Dodge]*P@0x24，
再按DemandParam与lroundf计算；其基础、装备、固定/比例、辅助与称号输入与上面六项索引对应。

这三项的全部反编译已归档，但本批没有逐条汇编闭合所有特殊分支，
不把它们标为已经完成当前可执行算法：Critical有Attr转换与NoBuffCritial独立开关；
Dodge的NoBuffDodge不等同统一Attr转换开关，仍有多项互转；Recover的评级不等于实际恢复HP。
后续暴击率、恢复率、闪避率、命中/元素/PVP和转生/变身消费者需分开核对。

其他明确缺口：

- CLevelData成长填值、按武器/职业/等级选择及升级重建；本批SetLevel只补证点数余额流程，
  没把通过GainExp重走等级的控制逻辑称为已恢复成长公式。
- AllFormulaParas构建/原生参数ID到数组偏移、当前C_Level/C_Parameter的对应源列。
- Q辅助整数贡献全部写入者，当前称号/装备成长/实例词条输入，以及额外倍率与互转命令的当前宏映射。
- 关联Biology/变身getter、native负数/溢出/NaN边缘语义及全部统计率。

## 当前实现差距与可复用接口

当前`Domain/CharacterInitialProfile.cs:36–49`保存S8825的本地派生字段基线，
`Create`在第52行起仍以观测到的一级class mask4及其他职业占位创建Profile。
第64行保留362/351的观测值；这不是上述可随装备、点数和buff变化的getter实现。

`Protocol/InitialStatsPackets.cs:10–41`是当前Impact的S8825 codec；MaxHp的当前字段映射已确认，
其余仍保留DerivedField位置名。`Hosting/ZoneSession.cs:171`入场下发这个Profile，
没有基于本批贡献层重算最终值。格式和字段证据可以保留，不能因为旧端参数语义更清楚，
就把旧通知key或结构体搬进这些当前报文。

建议实现的业务接口为独立的六项贡献快照及纯计算器：Growth、公共Equipment、所选Weapon、
FixedEffect、RateEffect、PointAllocation、Title、辅助来源和额外修正分层输入。
先复用B01单件/装备贡献与B02实际贡献台账，计算基础getter，再按false基线做有限的属性互转，
最后统一映射到当前Profile/属性更新codec。一次装备、点数或buff变更触发同一条重算路径。

可保留现有当前资料接口、装备/强化实例事务、药水HP提交和当前通知codec；
需新增通用属性模型、按来源贡献及重算调度。基础成长映射未完时可继续保留已实测一级基线，
明确其来源，不能用旧C_Class编号或旧内存布局填充所有职业。

已确认：三个Character主getter的普通数值消费、武器选择、精度/钳制与上述来源关系。
候选：分层纯计算器和贡献台账是当前C#适配方案，不是声称旧端具有同样类结构。
待验证：当前字段/参数/成长来源映射及本页列出的特殊消费者。
本批算法没有接入运行服务，也没有新增功能实机验收；统一检查由根任务汇总。
