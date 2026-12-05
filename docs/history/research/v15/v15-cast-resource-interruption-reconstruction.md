# V15施法资源、材料消耗与打断还原（B03）

本批通过13338的IDA MCP只读分析ZoneServer，区分施法阶段中的资源增加、实际消耗、
前置检查失败和打断清理。V15算法可作为业务候选，数据结构、字段、消息和职业枚举仍需当前Impact证据。
本批未修改服务端、运行数据库、客户端或IDA数据库。

## 样本、验证与适配范围

- V15归档SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：ELF64 x64 `ZoneServer`；SHA-256：
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；imagebase `0x400000`。
- 地址表使用本样本VA/RVA，RVA=VA−imagebase，不适用于当前Impact的PE。
- 根节点先执行`uv run --frozen task ida:check -- --port 13338`，握手成功；
  B03的`server-health.json`及`input-identity.json`核对上述模块和完整输入哈希。
- 当前Impact客户端SHA-256：
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA-256：
  `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 先以只读方式查询规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`的来源、布局和字段字典，
  保存`batch-03/skill-consumption/current-resource-metadata.json`。
  当前`C_Spell.ini`为V.16/87列，源哈希
  `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；
  `C_SpellFormula.ini`为V.4/22列，源哈希
  `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。
  这些来源存在不代表本批旧端资源selector、变量key或材料字段已映射。

## 实际消费者

| 消费者 | VA / RVA | 验证方式 |
| --- | --- | --- |
| `ISpell::OnCast` | `0xAA47D0 / 0x6A47D0` | 分页反编译、实际call窗口、CSpellToLife vtable |
| `ISpell::OnCastDown` | `0xA9E1F0 / 0x69E1F0` | 完整两页反编译、限定call索引 |
| `ISpell::OnFly` | `0xA9CAF0 / 0x69CAF0` | 反编译失败保留；完整259条分页汇编 |
| `GetFury / GetVoid` | `0xA9DE20 / 0x69DE20`、`0xA9DB80 / 0x69DB80` | 完整反编译 |
| `GetGrudge / GetBloodEnergy` | `0xA9DD20 / 0x69DD20`、`0xA9DC20 / 0x69DC20` | 完整反编译 |
| `CCharacter::AddVoidSpell / PopVoidSpell` | `0x9E2E90 / 0x5E2E90`、`0x9D46E0 / 0x5D46E0` | 完整分页反编译 |
| `CCharacter::UseShurikenEnergy` | `0x9D2DF0 / 0x5D2DF0` | 完整反编译及63条汇编 |
| `SSpellData::CheckWeapon` | `0xA99730 / 0x699730` | 完整分页反编译 |
| `CPlayerFactory::CheckItem` | `0x5884E0 / 0x1884E0` | 完整分页反编译及233条汇编 |
| `CPlayerFactory::CheckCastBreak` | `0x572220 / 0x172220` | 完整137行反编译、186条汇编；伪代码有变量分配警告，以汇编为准 |
| `CSpellFactory::SpellBreak` | `0x5EC7E0 / 0x1EC7E0` | 完整反编译 |
| `ISpell::OnBreak / NotifyBreak` | `0xA99360 / 0x699360`、`0xA99180 / 0x699180` | B02完整114条汇编 / B03完整反编译 |
| `CEventCharacterFuryTime::Execute` | `0xD046E0 / 0x9046E0` | 完整反编译及143条汇编 |
| `CEC_Grudge::CanExecute / Execute / Init / RollBack` | `0xB057B0 / 0x7057B0`、`0xB057F0 / 0x7057F0`、`0xB05970 / 0x705970`、`0xB05C60 / 0x705C60` | 完整反编译 |
| `CEC_BloodEnergyDischarge`同四入口 | `0xAE2960 / 0x6E2960`、`0xAE29C0 / 0x6E29C0`、`0xAE2B20 / 0x6E2B20`、`0xAE2DD0 / 0x6E2DD0` | 完整反编译 |

## 已确认：正常施法分支增加资源，不是统一扣费

`OnCast`正常分支先调用vslot `+0x18`并检查返回值，之后才调用四个Get helper。
`CSpellToLife`的vtable实证该槽是`CastTest@0xAB8980`；`BlastTest@0xAB8740`在`+0x38`，
二者不能混称。入口有flag快速分支，可直接进入别的阶段，以下顺序不代表所有特殊施法都必经。

`SSpellData+0x20`在四个helper中分别和1/2/7/29比较；施法者须为type 7角色。
变量从`SSpellData+0x140`的`map<ushort, vector<int>>`按key 0查询，取第一项。
这是V15消费者契约，尚未把selector命名为当前Impact职业编号，也未映射当前资料列。

| helper | 实际修改 | 附加条件与通知 |
| --- | --- | --- |
| `GetFury` | selector=1，first int加入角色`+0x1E90`；结果>99时设100 | 仅越上限分支在此发送mask=4；随后检查event kind 16，无则创建怒气定时事件 |
| `GetVoid` | selector=2，将first int的有符号低16位传给`AddVoidSpell` | 虚无值和技能队列由该helper更新 |
| `GetGrudge` | selector=7且`CheckForm(4)`为false；加入`+0x1E98`，>99时设100 | key存在即发送mask=1024，空vector也走通知 |
| `GetBloodEnergy` | selector=29且`CheckForm(128)`为false；加入`+0x1EA4`，>9时设10 | key存在即发送mask=`0x20000`，空vector也走通知 |

这些入口未统一做下限截断。资源效果命令则有双边clamp，不能将两套入口假定成同一函数。
实际call为`AA4BCF/AA4BD7/AA4C15/AA4C1D`，见`on-cast-resource-phase-asm-window.json`。
`SetLifeData@A99DF0`只重查本node中的施法者和目标，不是资源快照或扣费函数。

### 虚无值与队列

`AddVoidSpell`将有符号short加入`+0x1E94`。结果>49即设0，余量不会保留；
调用`GetIntRand(...,5)`选索引，从`AllFormulaParas[412+index]`的float截断为技能ID。
函数的随机边界/分布尚未独立验证，不宣称该抽样是均匀分布。
技能定义查询使用ID低16位；查询失败直接返回，此时虚无值已经清零，且没有后续通知。

正常队列最多保留3项：追加前vector<int>字节长度>11、即已有至少3项时删最早的一项，然后追加新ID。
不是替换整队列，也不会循环修正任意损坏的超长队列。
`PopVoidSpell`删最后一项，发送剩余队列与当前虚无值，不重置虚无值。
`OnCast`在GetVoid之后检查角色`+0x3A01`标志，非零时Pop并清零标志。
该标志写入器、选择使用哪项技能及队列恢复仍待读，不能仅凭Pop推导完整消耗协议。

### 怒气的定时变化

event kind 16的构造器`D04990`令deadline秒=Timer秒+1；Execute末尾重新写now秒+1。
这确认一秒调度意图，调度器的到期比较和延迟补偿另核对，不能承诺精确墙钟1Hz。

- unsigned怒气0..20：查找并移除公式`+0x604`所指效果。
- 21..40、41..60、61..80、81..100：分别选择公式`+0x604/+0x608/+0x60C/+0x610`的效果；
  缺失且怒气>20时调用`EffectToLife(...,duration=-2,save=false)`。
- 本入口没有显式移除所有旧档位效果；跨档冲突如何处理要结合定义及通用Enchant链验证。
- signed低16位怒气>0时，优先读取角色`+0x170`所指对象的dword `+0x47C`作为衰减值；
  为0时用公式float `+0x600`截断后再取有符号低16位。相减后负数设0。
  比较旧值的有符号低16位与新int值，不等时发送mask=4。

旧公式槽与效果ID只登记来源，不写入当前资源字典，也不做硬编码资料副本。

## 已确认：具体消耗在不同阶段提交

### 手里剑能量在OnCastDown

selector=9的`OnCast`按key 0的first int检查能量是否足够；
`OnCastDown`同样按key取值，再调用`UseShurikenEnergy`。
该helper使用角色ushort `+0x22D8`，按请求的低16位进行无符号比较；不足则清零，否则扣除并写低16位。
正常非负参数下即饱和减法，不能把畸形负数直接按C# signed int正常化后称作旧端等价。

若event kind 24不存在、调用前能量<=5，会先创建恢复事件：
公式float `+0xC84`截断为int，角色`+0x1D21` bit5时乘3，再以signed short传给构造器。
随后扣除并发送当前能量通知。恢复事件的实际增加/停止/单位消费者留下一批。
此外，`OnCastDown`前面的物品使用或效果资格分支可将返回值设false，后续资源分支仍在函数体内执行；
不能自行推导失败必不扣能量，须结合具体调用阶段/flag还原完整契约。

### 一件技能材料在首次OnFly

`OnFly`用参数`first`决定是否走首次检查：false跳过该块；true调用vslot `+0x38`的BlastTest。
通过后，仅对type 7角色调用`CheckWeapon(spell,character,true)`。
该函数实际检查武器容器、武器类型mask、数量和等级限制；本体未读到实际扣耐久指令，
不能按参数名`dec_durability`宣称已经扣耐久。

如果武器检查通过且`SSpellData` ushort `+0x40`非零，调用：

```text
CheckItem(character, neededItemId, number=1, changeItemNumber=true)
```

`CheckItem`先收集多个容器的匹配格子并累计数量，确认足够之后才逐格调用`ItemConsume`。
普通模式排除容器1000；大逃杀模式只搜索该容器。
匹配位置、数量与扣除使用旧short契约，当前Impact不能照搬道具ID宽度或容器布局。
先检查总量、再消耗的普通顺序已确认；事务、并发和持久化原子性不由这一入口单独证明。

BlastTest或武器/材料检查失败会中止后续命中/飞行分支；武器/材料失败先调用NotifyBreak(type=3)，
最终type 7角色调用`PutInDownTime(skillId,group,0)`。
本支未看到材料返还；失败前也未执行材料ItemConsume。
不代表所有施法阶段、所有资源失败都能用同一冷却退款规则。

`CCharacter::ToolsConsumed@9D0B10`直接调用者是制造`StartProduce`和钓鱼等待事件。
本批没有把它当作技能通用材料消耗；缺少通用MP命名命中也不构成“技能没有其他消耗”的证据。

## 已确认：部分资源效果命令永久修改，不在RollBack退款

两命令的参数工厂解析5个token，delta不得为0，末token==0时内部form门控标志设true。
CanExecute主要要求type 0效果参数和type 7施法者；BloodEnergy还要求当前血能>=0。
修改对象来自effect args的caster `+0x10`，不是victim `+0x8`。

| 命令 | 普通提交 | form门控 | 归零处理 |
| --- | --- | --- | --- |
| Grudge | `clamp(old+delta,0,100)`，通知mask=1024 | 标志true、delta>0、form4时跳过并返回true | token2/3经signed short类型范围，token4作为第二个short参数，逐项`RemoveEnchantByType` |
| BloodEnergyDischarge | `clamp(old+delta,0,10)`，通知mask=`0x20000` | 标志true、delta>=0、form128时跳过并返回true | token2存ushort、token3存dword且比较/交换混合宽度；token4为short附加参数，逐项RemoveEnchantByType |

token2/3范围正常化的验证和宽度不同，不能合并成未经验证的统一short范围模板。
两者的RollBack都是空体；持续效果移除不会由这两个RollBack把资源自动加回来。
这证明命令自身的持久修改行为，不证明整个技能没有其他补偿支路。

## 已确认：打断包含状态、事件、消息和指针清理

`CheckCastBreak`入口先检查角色`+0x103` bit5；存在当前spell `+0x280`时：

- 非强制打断会跳过定义flags mask `0x1400000000`或selector=8的当前技能；强制分支不采用该跳过。
- 允许时调用spell vslot `+0x30`，即OnBreak(type=0)，再检查当前指针、释放并清零。
- 不在该状态bit时，定义`+0x1C` bit4会走另一条OnBreak/释放分支。
- 另清理`+0x288`的保持技能、`+0x290`对象，以及物品使用事件`+0x278`；
  其中事件kind 18会清其active byte，普通支路SetEvent(null)/OnBreak(type=10)。
- 使用事件清理会移除kind 12、ReleaseRef、发结束通知/附近广播并RemoveDo(action=6)。
  后续还处理两个指定附魔/操作对象，这不是只发一个客户端“取消”提示。

`SpellBreak`针对另一个目标时还先检查目标`+0x104` bit3，命中则报错误返回；
允许时调用目标当前技能OnBreak(type)，随后释放并清空当前指针。
`NotifyBreak`自身处理施法action=13与物品事件清理，发自身通知和附近可见广播。

`OnBreak`的B02完整汇编确认：
角色/状态与定义flag决定是否`PutInDownTime(...,0)`、是否延长独立施法门控、以及如何通知；
到达`0xA99408`的成功清理支路令施法事件`+0x60`失活、ReleaseRef、清空；
施法者缺失或状态门槛不满足时可转`0xA99450`返回false，未执行该事件清理。
其完整函数体没有通用资源反加或ItemConsume逆操作。
因此已读普通打断不能实现成“所有资源原路退款”，也不能宣称所有技能永不退款。
type=0/3/10等与特殊flag完整语义、上下游补偿仍应按具体调用者恢复。
冷却分支细节见[B02状态与恢复](v15-cast-state-persistence-reconstruction.md)。

## 当前Impact接入边界与下一消费者

已确认的是V15这些具体消费者；当前Impact资源变量、材料字段、职业状态和通知尚未映射，
本地对应功能未实现，也没有新增实机验证。
现有当前物品/buff资料接口与恢复处理器应保留，后续按规范库client_id/client_key读取，
必要时经13336 MCP确认字段，不把上表偏移直接写入当前协议。

可参考的实现划分：阶段前置检查、资源增加、材料提交、职业能量提交、冷却提交、打断清理分别建契约；
记录实际提交结果，补偿按资源/阶段明确配置。该划分是适配建议，不是本批已恢复的源码声明。

下一批具体入口：`CEventShurikenEnergyChargeTime`的恢复/停止，`+0x3A01`写入器及虚无队列使用，
其余职业资源命令、OnCastDown调用者对false的处理、其他spell子类资源条件和技能学习升级。
当前公式槽、key 0含义、材料与状态通知先列适配缺口；不以V15旧资料填充当前缺列。

## 原始证据索引

目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-03/skill-consumption/`。
各job/read.log和对应JSON保留完整请求与返回；分页的truncated=true是主动分页，已配对读取需要的尾页。

- `initial-job.json`：ToolsConsumed直接调用者、SpellBreak、NotifyBreak、OnCast实际call索引。
- `resource-discovery-job.json`：四个Get helper、CheckCastBreak、阶段resource/cost call索引。
- `phase-state-job.json`：SetLifeData、CheckCastBreak两页完整汇编、Add/PopVoidSpell及资源命令入口。
- `resource-lifecycle-job.json`：怒气事件与资源命令Execute、OnCast局部页及vtable槽。
- `cast-cost-followup-job.json`：OnCast后续两页、OnCastDown首段、CheckItem首段及完整关键vslot表。
- `cast-cost-completion-job.json`：OnCastDown/CheckItem尾页、OnFly两页完整汇编及资源命令Init/Can/RollBack。
- `resource-final-lookup-job.json`：CheckItem完整233条汇编、怒气事件完整143条汇编、helper查找。
- `resource-helper-job.json`和`final-tail-job.json`：UseShurikenEnergy、CheckWeapon及实际调用窗口。
- `final-call-retry-job.json`：限定OnCastDown实际调用索引；前次py_eval的局部变量作用域错误保留并重试。
- OnBreak完整114条汇编复用B02 `cast-state/spell-on-break-asm.json`；原反编译失败仍保留。

OnFly和ToolsConsumed反编译失败的原始JSON未删；前者已用同MCP汇编补证，后者没有扩大为技能消费者。
查询中的空分页（CheckItem offset280超过233条）不用于证明未知业务；根节点另核对MCP错误与截断清单。
