# V15普通生物基础与动态属性（B07）

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

日期：2026-10-08。**已确认：本样本普通CBiology的HP、攻击、防御读取CMonsterTemplate，
装备贡献为0；所读计算/getter链没有按玩家等级查询C_Level。**
三个属性先执行单精度比例修正、lroundf和平加，再按开关加入属性互转。
GetMagicDamage和GetMeleeDamage均调用同一MeleeDamage入口；该入口没有把攻击buff再算一次。
这是V15参考算法，尚未作为当前Impact公式接入。本批只研究和记录，没有修改源码、DB或IDB。

## 样本、当前资料与完整性

- 参考ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块ZoneServer，ELF64，base`0x400000`，完整SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  下文VA/RVA/对象偏移均属于该样本，RVA=VA−`0x400000`。
- 两轮开始前分别执行`uv run --frozen task ida:check -- --port 13338`，握手成功；
  identity查询断言模块、基址与完整SHA。查询只用显式项目`ida:read --port 13338`。
  当前Impact默认端点仍是13336；没有切换/关闭数据库、改类型或绕过MCP。
- 本批raw根：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-07/biology-attributes/`。
  两轮8+6项共14份MCP响应全部无isError、stderr、反编译失败或output_truncated。
  10个反编译结果均完整：MaxHP69行、Attack90行、Defence90行、Melee36行，6个小getter各4行。
  Melee的53条汇编完整覆盖，实际lines数量与instruction_count/total_instructions一致。
  `evidence-index.json`登记原始输出SHA-256及复用证据；`.cpp.txt/.asm.txt`仅为可读导出。

当前来源先以mode=ro查规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`，
`current-db-source-probe.json`保留dataset、source_tables/source_layouts与字段字典。
game SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
packageindex SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 当前原文 | 版本 / 列 / 行 | 原文SHA-256 |
| --- | --- | --- |
| C_Biology.ini / data_biology | V.11 / 71 / 27,006 | 10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450 |
| C_Level.ini / data_level | V.34 / 97 / 150 | ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5 |
| C_MonsterStep.ini / data_monster_step | V.1 / 4 / 560 | cca538d694c6a000d150b104e67e487301c11461e4bc7a62f975b1591f0ec783 |
| C_Parameter.ini | V.1 / 3 / 976 | d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831 |
| C_Enchant.ini | V.3 / 63 / 68,061 | a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |

本库C_Biology字典仍只确认原始键、列6名称和列7类别，其他列标unverified。
当前第21列的模板出生HP对应已经由[B06当前生物资料](../../implementation/scene/biology-combat-data.md)确认，
但本批没有修改字典，也没有把下面V15模板偏移直接命名为当前源列。

## 已确认地址与基础值输入

| 消费者 | VA / RVA | 本批raw |
| --- | --- | --- |
| CCharFormula::MaxHP(CBiology*,bool) | 0x980940 / 0x580940 | biology-max-hp.json |
| CCharFormula::Attack(CBiology*,bool) | 0x980CA0 / 0x580CA0 | biology-attack.json |
| CCharFormula::Defence(CBiology*,bool) | 0x97FE50 / 0x57FE50 | biology-defence.json |
| CBiology::GetTemplateMaxHp | 0x94AC50 / 0x54AC50 | base-max-hp.json |
| CBiology::GetTemplateAttack | 0x94AC60 / 0x54AC60 | base-attack.json |
| CBiology::GetTemplateDefence | 0x94AC70 / 0x54AC70 | base-defence.json |
| CBiology::GetEquipAttr(EAttrType) | 0x94ACE0 / 0x54ACE0 | equipment-attribute.json |
| CBiology::GetMagicDamage(SSpellData*) | 0x94AF80 / 0x54AF80 | biology-magic-getter.json |
| CBiology::GetMeleeDamage | 0x94AEC0 / 0x54AEC0 | biology-melee-getter.json |
| CCharFormula::MeleeDamage(CBiology*,bool) | 0x982600 / 0x582600 | biology-melee-formula.json、biology-melee-asm.json |

实际CBiology虚表VA`0x11212A0`，vptr address point为`0x11212B0`。
`biology-base-virtual-slots.json`直接读取虚槽，而非根据日志解释数字索引：

| vptr槽 | 实际getter | 读取位置/返回值 |
| --- | --- | --- |
| +0x3A0 | GetTemplateMaxHp@94AC50 | DWORD `[biology+0x688]->+0x48` |
| +0x3A8 | GetTemplateAttack@94AC60 | DWORD `[biology+0x688]->+0x3C` |
| +0x3B0 | GetTemplateDefence@94AC70 | DWORD `[biology+0x688]->+0x4C` |
| +0x3E8 | GetEquipAttr@94ACE0 | 恒返回0，无参数分支 |

MaxHP/Attack/Defence分别在`0x9809AD/0x980D0D/0x97FEBD`调用对应基础值槽，
随后在`0x9809C1/0x980D1E/0x97FED1`传属性索引3/0/4调用GetEquipAttr。
这些索引沿用V15原枚举，不用于猜当前RMI属性键。

### 模板绑定已闭合，模板数值加载未闭合

复用B02 `reconstruction/batch-02/spawn/spawn-index-retry-and-delay-loop.json`：
`0xA4DEC0`从节点模板map命中项`+0x28`取CMonsterTemplate指针，
`0xA4DEC7`直接写入新mob的`+0x688`。
`born-position-and-report-pages.json`的`0xA4DBC1`按ushort模板键查询该map，缺项进入失败分支。
本批`reused-born-template-windows.json`只筛选上述已有汇编窗口，没有进行新IDA读取。

因此这里不是读取玩家独立成长对象`Character+0x6A8`，
也不是在每次GetTemplateAttack/MaxHP/Defence调用时查玩家等级成长行。
三个小getter仅解引用模板，MaxHP/Attack/Defence主体亦无QueryLevel或GetLevel调用。
日志中的“GrowTable”不能据此解释成玩家C_Level。

**尚未确认：**CMonsterTemplate的`+0x3C/+0x48/+0x4C`如何从旧S_Biology/等级/模式加载，
是否在模板创建或副本配置时完成缩放、哪些函数会覆盖这些数值。
本批也未读普通生物GetLevel@94ACF0的实际字段及其写入者，只登记了虚槽+0x218的目标。
“当前计算链未选等级行”不等于“怪物模板永远没有等级或实例倍率”。

## 普通属性算式与精度

E为`[biology+0x170]`指向的属性贡献块；T为`[biology+0x688]`指向的模板。
以下伪代码适用有效非空对象、有限float、普通有符号整数值且中间加法不溢出的输入。
模板getter读取DWORD，但公式把其结果作为int参与求和和float转换；
不把超signed32、NaN、无穷或负模板值的C++边缘行为自动转换为当前C#策略。

`f32`为逐次IEEE单精度运算，`roundf`为实际lroundf，半值远离0。
源表达式的加/乘/除与互转各自舍入顺序保留，不合并成double计算再统一取整：

```text
baseFormula(templateValue, equip, nativeRate, fixed):
    r = clamp(nativeRate, -500.0f, 99999.0f)
    sum = int32(templateValue + equip)
    scaled = f32(f32(float32(sum) * f32(r + 1000.0f)) / 1000.0f)
    return int32(roundf(scaled) + fixed)

Attack0  = baseFormula(T.i32@3C, GetEquipAttr(0), E.f32@58, E.i32@00)
MaxHP0   = baseFormula(T.i32@48, GetEquipAttr(3), E.f32@64, E.i32@0C)
Defence0 = baseFormula(T.i32@4C, GetEquipAttr(4), E.f32@68, E.i32@10)
```

实际基线和除数是**1000**：分别见`biology-attack.json`的`0x980D52`、
`biology-max-hp.json`的`0x9809F5`和`biology-defence.json`的`0x97FF05`。
三个函数的日志字符串却写`(100+Buff%)/100`，不能据日志实现为除100。
此处nativeRate=100意味着该表达式乘1.1；nativeRate的效果写入单位需结合写入者，
不能把当前药水/buff配置中的“100”无换算地塞入这个旧字段。

本批反编译中的数值算式均显式为float，日志参数存在float→double提升，
这些日志提升不参与返回值计算。三个主公式未另补全汇编，超界转换和异常浮点边界仍未恢复。
Melee的日志变量与返回值区分则有全汇编独立补证。

即使nativeRate/fixed/互转全部为0，数值仍经历float32转换和乘1000/除1000。
不能对全值域把“无buff返回模板值”当作精确恒等式。
例如参考表达式中模板值16,777,217会先变成float32的16,777,216，最终roundf仍为16,777,216。
`evidence-index.json`的有限值算式示例只是离线表达式验证，没有运行旧端或证明当前官服同样取整。

### 属性互转按单项roundf累加，不递归套用互转

开关为true时，每项源属性以相应公式的false参数求值，再执行：

```text
convert(source, coefficient):
    return source == 0 ? 0 : roundf(f32(float32(source) * f32(coefficient / 100.0f)))
```

| 目标属性 | 依次相加的源属性 / E内float偏移 | 已确认调用区间 |
| --- | --- | --- |
| MaxHP | Attack(false)@100、Recover(false)@120、Critical(false)@134 | 0x980AA5–0x980B64 |
| Attack | Defence(false)@10C、Recover(false)@118、Critical(false)@12C、MaxHP(false)@140 | 0x980E25–0x980F2E |
| Defence | Attack(false)@104、Recover(false)@124、Critical(false)@138、MaxHP(false)@14C | 0x97FFD5–0x9800DE |

开关false只跳过此层互转，基础比例和平加仍然有效。
Recover@980260、Critical@9805D0仅由已读调用确认，本批未读取其完整生物算法。
有这些非零互转时，需要继续闭合源属性，不将未读Recover解释为每秒回血。
MaxHP本入口没有加入Defence→HP；玩家的SurplusDefence2HP不在此处自动复用。

完成互转后才限幅：

```text
Attack  = clamp(Attack0  + conversions, 0, 99999999)
Defence = clamp(Defence0 + conversions, 0, 99999)
MaxHP   = max(MaxHP0 + conversions, 1)
```

MaxHP尾部`0x980A4D–0x980A7C`只有下限1，未出现与Attack相同的99,999,999上限。
Attack和Defence上限分别见`0x980DB0–0x980DF7`、`0x97FF63–0x97FFAA`。
这些是V15候选政策，不能悄悄夹小当前已捕获的138,229,200 HP模板。

## 技能攻击属性与近战攻击属性共用入口

`biology-magic-getter.json`及`biology-melee-getter.json`均完整返回：

```text
GetMagicDamage(spell) = MeleeDamage(biology, true)
GetMeleeDamage()     = MeleeDamage(biology, true)
MeleeDamage(biology, convert) = clamp(Attack(biology, convert), 0, 99999999)
```

GetMagicDamage没有读取spell、选择武器或应用技能武器mask。
这与玩家MagicDamge的主副武选择链不同，不能把玩家武器选取逻辑套给普通NPC。
也不意味着最终技能伤害忽略spell：既有`combat-code/damage/biology-skill-damage.json`
的CalculateMagicSkillDamage@987130仍使用技能Damage/AttackOffset/浮动/后续修正。
本批只闭合其中的攻击属性输入。

Melee@982600读取E+58，做−50..9999限幅，并留有“Attack*(100+Buff)/100+Buff”的日志。
但完整53条汇编确认：`0x982649`调用Attack；`0x982650`把eax存ebp；
`0x98265B–0x982683`直接对ebp做0..99,999,999钳制并返回。
限幅浮点变量存`rsp+20h`，仅在日志分支`0x9826A8`取出；固定贡献也只传给日志。
**实际返回路径没有第二次乘率或第二次加固定值。**
若按日志重算一次，将重复应用Attack已包含的效果。

## Impact适配边界与可复用契约

当前[生物战斗资料](../../implementation/scene/biology-combat-data.md)已通过18.0.1.58 MCP确认C_Biology第21列
写入当前定义DWORD，并与216条有效官服出生HP对应，空值的8条出生为1。
本地已采用严格正uint模板初始HP与显式fallback；该采样不证明动态MaxHP完整算法。
当前等级仍保留本地1，攻击、防御及模板/实例缩放消费者尚未映射。

| 能复用的业务内容 | 接入前仍需当前证据 |
| --- | --- |
| 普通NPC基础值与玩家成长对象分离 | 当前攻击/防御/等级列、类型和读取消费者 |
| 基础率和平加之后单项属性互转、禁止递归互转 | 当前buff固定/比例贡献定义及单位 |
| 生物攻击属性作为技能伤害输入，由服务器计算 | 当前技能成功与结果协议、当前攻击消费者 |
| HP最小1、Attack/Defence分别限幅的V15候选策略 | 当前上限/精度/特殊副本差异；集中策略配置 |
| 出生初始化后由共享场景权威状态维护CurrentHp/MaxHp | 不在每次快照或AOI重入重置HP，动态上限消息未映射不猜 |

C#建议接口为统一的生物属性计算器：输入当前只读catalog定义、实例修正与效果贡献，
输出有版本/来源标记的属性快照；无需按怪物ID写公式。
普通无效果分支先允许已映射字段，未映射Attack/Defence不静默取0作为真实战斗值。
V15的float32/lroundf/限幅应成为集中候选策略，不能改现有SQLite事务或复制旧原生对象布局。

本轮没有新增运行资料副本、修改客户端字段字典、启动旧端或测试官服最终属性。
当前C_Level的玩家成长值和C_MonsterStep的模型步态线索不能填补上述怪物映射缺口。

## 剩余消费者

- CMonsterTemplate加载/构造及`+3C/+48/+4C`写入者：这是旧模板基础值是否预先按等级/实例缩放的缺口。
- CBiology::GetLevel@94ACF0字段和等级写入，及模板/副本修改这些基础值的特殊消费者。
- 生物Recover@980260、Critical@9805D0、Dodge@9810B0与其模板getter；本批只确认前两被互转调用。
- 玩家变形/关联Biology分支进入这套公式时的模板替换、倍率及生命周期；不把普通出生对象等同变形对象。
- 旧S_Biology字段ordinal→CMonsterTemplate值的加载映射，以及当前Impact各列的独立消费者证据。
- 极端signed32求和、lroundf返回窄化、异常浮点和超范围模板值：未作为普通路径政策恢复。

相邻已读链见[玩家动态属性](v15-dynamic-attribute-reconstruction.md)、
[玩家等级成长](v15-base-growth-reconstruction.md)、
[命中与防御参数](v15-combat-rate-parameters-reconstruction.md)、
[元素伤害修正](v15-attribute-damage-reconstruction.md)。
这些报告的完整函数不在本批重复查询，未完成消费者仍按各自边界保留。
