# 普通生物最终属性候选（B16）

日期：2026-10-09。**已确认V15普通CBiology的模板装载、初始效果贡献和六个最终getter链；
已实现独立C#候选计算器，定向测试与格式检查退出0。**
当前Impact资料布局独立已映射，算法仍标记V15业务候选。
本模块不扣血、不生成攻击计划或协议，不推定活体已满足空效果资格。
root只在场景审计中显式采用空效果假设；运行自动攻击资格需另外建立。

## 样本与资料边界

开始前读取README、layout和[服务端参考规则](../../snapshots/20261016/project/server-reference-policy.md)。
执行新的`uv run --frozen task ida:check -- --port 13338`，退出0；
随后MCP identity断言真实模块`ZoneServer`、base`0x400000`和完整SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
参考ZIP SHA-256为`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
新查询只经显式13338的`task ida:read`，没有读取或切换IDB。
新原件位于`work/exports/v15-server_ff7e039fe330/biology-final-attributes-b16-20261009/`。

当前Impact `18.0.1.58 game.bin` SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
先复用B13/B14已读源码与原件，再以只读SQLite核对source_tables、source_layouts、field_dictionary和选定原键。
规范库查询前后SHA-256均为
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。

| 当前规范来源 | 版本 / 原列数 / 行数 | 原文SHA-256 |
| --- | --- | --- |
| C_Biology.ini，source17 | V.11 / 71 / 27,006 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Parameter.ini，source85 | V.1 / 3 / 976 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |

当前原14/17/18/19/20/22/25/26是现有`CandidateBiologyCombatDefinition`的八项typed来源，
布局证据分别见[B13当前属性](../combat/ordinary-combat-attributes-20261009.md)和
[B14近战候选](../combat/ordinary-melee-damage-candidate-b14-20261009.md)。
字段字典的相关业务意义仍为unverified；本批未修改数据库、Catalog或这些历史文档。
当前原24是未知DWORD，不能沿旧版原24读取暴击倍率。
新`current-source-scope.json`是22个选定原键、来源和旧证据索引，不是运行时并行资料源。

## 已确认：模板到最终getter

复用完整`GetAllMonsterTemplate@0x882F60`的500+171行，以及旧生物prefix和完整公式。
普通出生把命中模板指针绑定到`biology+0x688`，见B07已有`0xA4DEC0/0xA4DEC7`。
以下对象偏移均属于上述V15样本，不能证明当前对象布局。

| 输入 | V15原列 → Data → Template写入 | 模板getter / 最终getter → 公式 | 当前原列候选 |
| --- | --- | --- | --- |
| Attack | 18 → +168 → +60，`883260` | `94AC60` / `94AF70` → `980CA0(true)` | 18，DWORD+264 |
| Critical | 19 → +172 → +64，`883269` | `94AC80` / `94AF60` → `9805D0(true)` | 19，DWORD+268 |
| Recover | 20 → +176 → +68，`883272` | `94AC90` / `94AF50` → `980260(true)` | 20，DWORD+272 |
| Defence | 22 → +180 → +76，`883284` | `94AC70` / `94AF20` → `97FE50(true)` | 22，DWORD+276 |
| CriticalDamage | 24 u16 → +188 → +152 float，`8832B3` | `94ACC0` / `94AEF0` → `981870` | **25**，word+288 |
| HitRate | 25 u16 → +190 → +172 float，`8832E1` | `94ACD0` / `94AF00` → `9813E0` | **26**，word+290 |

四个base直接复制，所读装载段没有以等级缩放这些赋值。
普通模板getter直接解引用模板；六个最终公式不查询玩家C_Level成长行。
`GetLevel@94ACF0`读取Template+32的word；这不意味着特殊模板、实例倍率或副本参数永远不存在。
本模块限定caller已建立普通、未额外缩放的模板输入，且排除现有资料层标记的63499/63500。

CriticalDamage parsed word为0时，`0x8832CB`读取`AllFormulaParas+40`（P10）；
HitRate parsed word为0时，`0x8832F9`读取`+44`（P11）。
旧`S_Parameter.ini` V.1/3、SHA
`1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`实际P10=130、P11=0。
当前C_Parameter同原键也为130/0，但相同键和值只提供资料对照，不能证明当前最终算法。
显式0和原文空0均进入默认；`WasEmpty`不是这两个分支的条件。

## 已确认：初始化的零贡献范围

新真实指令窗口闭合：`CBiology::CBiology@949680`先调用基类`ILifeEntity@A3BE90`；
`94974D`申请0x468字节、`949842`分配、`94984D`调用`SEffectAttribute@94DBD0`，
`949872`将对象写入biology+0x170。
完整Effect构造器172行最后在`94DDFA`调用完整`Reset@94D880`（194行）。
Reset先清前428字节，覆盖六个公式的贡献与互转系数。

| 六项计算用到的E字段（十进制偏移） | 初始/reset值 |
| --- | --- |
| 固定Attack/Critical/Recover/Defence：0/4/8/16 | int32 0 |
| 比例Attack/Critical/Recover/Defence：88/92/96/104 | float32 0 |
| Hit附加112、CriticalDamage附加160、CriticalDamage上限附加76 | 0 |
| 各属性互转float系数256..332 | 0 |

不能把整个效果结构称为全零：Reset另写E+68和+80为100、E+136/+144/+148为float1。
这些非零默认不参与本批六项公式。
`GetEquipAttr@94ACE0`恒0，普通虚槽+0x3E8已由B07直接读表确认。
true公式仍调用false源属性并各自lroundf互转项；本分支系数0且源属性为有限int，因此每个贡献精确为0。
本计算器仅接受caller显式确认这一分支，不能把未知buff、装备、特效或实例修正当作零。

首次CBiology构造器整体反编译失败（`949986`），原失败保留并排除作为完整body证据。
同一MCP补读的116条初始化真实head窗口证明上述分配和绑定；
基类窗口78条只是prefix，不宣称完整基类构造流程。

## 候选算法、精度与边界

令`f32`为每次单精度运算，`round`为`__lroundf`半值远离0。
E只在已确认普通初始化/空效果分支取上述值，Equip=0：

```text
emptyBase(B, cap):
    X = f32(signed32(B))
    P = f32(X * f32(0 + 1000))
    Q = f32(P / 1000)
    R = round(Q)               // 实际native long返回，随后低32使用
    return clamp(R, 0, cap)

FinalAttack  = emptyBase(AttackBaseRaw, 99_999_999)
FinalCritical= emptyBase(CriticalRaw,   99_999)
FinalRecover = emptyBase(RecoverRaw,    99_999)
FinalDefence = emptyBase(DefenceBaseRaw, 99_999)
Tcrit = CriticalDamageRaw != 0 ? float(CriticalDamageRaw) : P10
Thit  = HitRaw != 0 ? float(HitRaw) : P11
FinalCriticalDamagePercent = clamp(round(f32(float(Equip15)+f32(Tcrit+0))),0,300)
FinalHitRatePercent        = clamp(round(f32(float(Equip6) +f32(Thit +0))),0,75)
```

新ASM实际`cvtsi2ss → mulss → divss → __lroundf`：
Attack `980D38/41/45/49`、Defence `97FEEB/F4/F8/FC`、
Critical `98066B/74/78/7C`、Recover `9802FB/304/308/30C`。
返回后的固定贡献使用32bit add；本版没有非零固定或互转输入。
Hit `98142E/432/439`和CriticalDamage `9818C0/C4/CB`确认整数装备转float后再相加。

不能取消乘除：8,589,973先准确转float，但乘1000/除1000后得到8,589,974；
16,777,217先转为16,777,216，最终也为16,777,216。
代码分别保留float局部；不能换成double再一次取整，也不能在运算前夹上限。

CriticalDamage最终getter是**0..300**；只有后续物理暴击乘法才夹100..300。
所以当前48365的raw50产生最终getter50，不应在这里改为100。
HitRate是最终附加命中输入，后续还要加P12并扣目标Dodge，不能当绝对命中率。
Recover是供后续恢复比率/攻击速度消费的rating，不是本模块每秒恢复HP的效果。
参见[B13攻击切片候选](../combat/ordinary-combat-adaptation-plan-20261009.md)与[B14伤害模块](../combat/ordinary-melee-damage-candidate-b14-20261009.md)。

**明确的本地拒绝政策：**当前Catalog的uint只表示存储宽度。
本版拒绝四个base超过signed32；也拒绝float取整结果超signed32，避免把原生low32窄化当作合法普通输入。
例如int.MaxValue先转float2,147,483,648，不能由CLR强转冒充旧lround/窄化结果。
这些拒绝发生在最终cap之前，不是V15所有超界分支的仿真。
参数须有限；Unknown分支、等级0/>100、特殊模板明确拒绝。
getter本身没有用level做缩放；1..100是本轮和普通damage/timing一致的显式支持范围。
有符号负模板、NaN/Inf、非零效果、属性互转、觉醒和复杂实例不在本版支持范围。

## API、当前可实施范围与验证

新增`Domain/CandidateBiologyAttributeCalculator.cs`：

```csharp
CandidateBiologyAttributeCalculator.Calculate(
    CandidateBiologyCombatDefinition source,
    ushort level,
    CandidateBiologyAttributeBranch.OrdinaryLowLevelEmptyCombatEffects,
    CandidateBiologyAttributeParameters.V15Defaults);
```

返回`CandidateBiologyAttributes`，保留原Source引用、Level及六项明确Final字段。
`V15Defaults`是显式候选P10/P11政策，不是当前协议或从相同ID推得的公式。
计算器不读取RawFields、源表、旧偏移或另一个JSON，也不选择RNG、攻击动作、HP和deadline。
八项资料中的Wave/Interval保留在Source，不由最终属性公式改写。
非零Wave是否能做伤害仍由既有damage模块拒绝，不影响独立属性计算。

本批只读规范查询复核S002的53处type5源、22个定义；等级1..20，
Attack/Critical/Recover/Defence最大分别1813/1528/1528/11456，均在支持域。
这里是资料资格，不等于53只都可主动攻击、都有动作切片或都已获得空效果运行资格。

| 当前原键 / level | FinalAttack / Critical / Recover / Defence | FinalCriticalDamage / HitRate |
| --- | --- | --- |
| 40323 / 3 | 11 / 20 / 20 / 146 | 130 / 0 |
| 48365 / 20 | 1813 / 1528 / 1528 / 11456 | 50 / 75 |

专用`CandidateBiologyAttributeCalculatorTests.Run`由root注册。
独立runner只链接definition、新计算器和新测试，build/run exit0；
日志`work/logs/20261009/candidate-biology-attributes-b16-tests.log`。
仅这两个新文件执行whitespace format exit0，日志`candidate-biology-attributes-b16-format.log`。
回归覆盖上述current原值的合成typed fixture、Source引用、两类float32精度边界、四个最终cap、
parsed0默认不依赖WasEmpty、lround半值、百分比上限/负值夹0、level不参与成长、
unknown/特殊/超级别/无穷/超signed输入与结果拒绝。
回归没有以该合成fixture证明当前官服最终公式。

缺口由caller负责：运行actor的普通模板与空效果资格、实例缩放、目标当前最终属性、
动画切片、lease/range/death/persistence仍属各自模块。
本批不修改Catalog/Hosting/Program/公共状态文档，不执行fullcheck或runtime操作。
原件、复用完整性、源码/测试/报告及日志哈希见新`evidence-index.json`。

## 独立复核

同组另一代理只读复核本计算器和全部专用测试，未发现已支持分支的实际阻断。
该复核未运行测试或新IDA；初始化和公式证据仍以本批MCP及复用完整原件为准。

按root后续任务，本代理另行只读检查`PlayerCombatCacheSnapshot`、
`SharedSceneInstance.ApplyCommittedProfile`、攻击plan revision和ZoneSession注册/药水恢复桥，
并阅读专用缓存、共享攻击、实际TCP药水测试，没有编辑这些文件或重复执行它们的测试。
缓存仅接受本地level1/class4/既有来源标记及非负signed域，known0与缺值区分；
保留DerivedField36/40原持久化字段名，旧JSON缺属性继续采用既有本地baseline默认。
snapshot不证明官服最终装备/效果计算；ValidLevel仍由caller另外提供。
值相同的新profile不增加revision、不取消计划；字段或level发生实质变化后，
共享gate内增加cache revision，下一次UpdateActors使绑定旧revision的pending计划失效。
HP-only receipt保留缓存，实际Zone恢复返回完整committed profile，因此也会接入更新。

复核发现并报告一个profile-bearing receipt边界：受控damage Store原先未在commit前拒绝Level0，
若After被送入新profile桥，会在SQLite提交后由ApplyCommittedProfile抛错。
root已在`CharacterCombatStore`写HP前增加Level0拒绝，并在真实SQLite测试中加入
Level0/HP50仍不改HP及未来JSON字段的回归；本代理随后只读核对修正及测试源码。
旧B14仅返HP的callback没有触发该问题，报告不把未来profile桥描述为已运行自动攻击。
修正后在本次受控输入范围内未见新的阻断。
任意第三方callback先commit再throw/null/错误receipt仍不受支持，不能声称外层可撤销已提交事务。
审查时源码/测试哈希见`cache-profile-readonly-review.json`；统一check和runtime事实由root总报告记录。
