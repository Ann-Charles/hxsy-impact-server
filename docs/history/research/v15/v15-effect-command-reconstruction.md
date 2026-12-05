# V15 效果命令与可逆属性修改还原（B02）

日期：2026-10-08。本批恢复了 `AttrBase`、`AttrBasePlus` 两族的参数、实际贡献算式、
叠层与回滚，以及宏3002到`CEC_HP`、恢复量计算、角色HP写回和结果通知的普通路径。
现有固定持续回血处理器可以保留；通用属性贡献、按来源叠层与回滚仍需新增。
**V15 的 AttrBasePlus mode0 执行与回滚不对称，不能无条件移植其回滚。**
本轮只读研究，没有修改服务端、资料库、业务库或IDB，也没有运行参考包程序。

## 样本与原始证据

- ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
  发布者的V15.001.01.16标签未作为独立版本证明。
- 模块：`ZoneServer`，ELF64，基址`0x400000`，输入SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  本文所有VA、RVA、偏移、枚举和旧通知键均绑定这个样本。
- 已先执行`uv run --frozen task ida:check -- --port 13338`并成功握手；
  `input-identity.json`再次读取模块名与完整输入哈希。
  查询全部使用项目`ida:read -- <job> --port 13338`，未使用默认绑定MCP工具。
- 本批原始目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-02/effect-commands/`。
  下文短文件名均相对此目录；`*.cpp.txt`、`*.asm.txt`仅是已归档结果的阅读格式。
- `evidence-validation.json`核对54份MCP结果。Plus Execute/RollBack、HP Execute、
  Character GetCure的小页分别完整覆盖150、188、401、187条唯一指令。
  五份反编译失败保留原样，算法改用MCP反汇编确认，没有更改IDB类型。
- 三份初始结果带`output_truncated`：`load-all-effect-calls.json`、`decode-entry-asm.json`、
  `decode-selected-cases.json`；均另保存同一13338端点提供的`*-full.json`。
  Decode巨大函数只读取相关分支，完整导出页不等于完整函数已经分析。

当前资料先查只读规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`的来源、字典与原始行，
保存为`current-effect-metadata.json`。绑定game SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`及packageindex SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 当前来源 | 列数/条数 | 原文SHA-256 |
| --- | --- | --- |
| C_Enchant.ini | 63 / 68,061 | a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |
| C_ItemMallEnchant.ini | 63 / 4,025 | 6fa01074acda2ecbfdf741b365c498b87b36eebd3d10fe4de4e437ce3b59c280 |
| T_Enchant_cn.ini | 6 / 67,286 | 757a3c1debe9446e3e436b97df070b439e170594c20ef8ccd685db8300fda6f3 |

两张定义表的全局字典仍只有首列source_key已命名，其余列unverified。
已有当前HP家族局部证据可以继续使用，不能由本批旧代码把整张当前表的字段标成已确认。
本批没有另建长期运行资料源。

## 命令入口、参数与地址

| 消费者 | VA / RVA | 证据 |
| --- | --- | --- |
| CEffectFactory::InitEffectCommandTable | 0x461590 / 0x61590 | registry-windows.json |
| CEffectFactory::Execute / RollBack | 0x45F810 / 0x5F810；0x45F870 / 0x5F870 | effect-factory-execute.json、effect-factory-rollback.json |
| CEC_AttrBase::Init | 0xAC8FF0 / 0x6C8FF0 | attr-base-init.json、attr-base-init-tail.json |
| CEC_AttrBase::Execute / RollBack | 0xAC8A40 / 0x6C8A40；0xAC8800 / 0x6C8800 | attr-base-execute.json、attr-base-rollback.json |
| CEC_AttrBasePlus::Init | 0xAC92C0 / 0x6C92C0 | attr-base-plus-init.json |
| CEC_AttrBasePlus::Execute / RollBack | 0xAC9560 / 0x6C9560；0xAC8CC0 / 0x6C8CC0 | attr-base-plus-*-asm-*.json |
| SEffectToLifeArg::GetEffectLv | 0x460880 / 0x60880 | effect-arg-get-level.json |
| CSpellDBO::DecodeEffectCommand | 0x8B46C0 / 0x4B46C0 | decode-selected-cases-full.json、hp-macro-body.json |
| CEC_HP::Init / CanExecute | 0xB07400 / 0x707400；0xB06BB0 / 0x706BB0 | hp-init.json、hp-can.json |
| CEC_HP::Execute / RollBack | 0xB07680 / 0x707680；0xB09040 / 0x709040 | hp-execute-asm-*.json、hp-rollback.json |
| CCharacter::GetCure | 0x9C4590 / 0x5C4590 | character-get-cure-asm-*.json |

Factory Execute先调用命令虚表`+0x18`的CanExecute，成功才调用`+0x20`的Execute；
RollBack调用`+0x28`。两种Attr的CanExecute均检查参数存在、ArgType为0、目标非空。
执行函数中的无效参数路径并不具有独立安全保护，应保留工厂校验，不能直接调用不受控原生函数。

本批实际使用的SEffectToLifeArg状态：`+8`目标、`+0x10`施法者、`+0x20`Enchant实例、
`+0x30`备用等级、`+0x3C`有符号层数增减量。GetEffectLv优先取实例`+0x54`的signed short等级，
无实例才取备用等级。目标和施法者是不同参数；药水自用不代表所有命令只能以自己为目标。

生命周期衔接已由[B01运行时报告](v15-enchant-runtime-reconstruction.md)恢复：
添加/Reset执行Once和Start，周期执行Periodic，到期/移除撤销Start并执行End；
回滚保护避免重复撤销。本批`CEnchant::ExecuteCommands@0xB47E00`又确认周期命令逐项进入Factory，
没有在这里直接加HP。Start/Periodic等组的当前资料映射仍需按Impact消费者核对。

## AttrBase：整数与比例贡献

Init消费`AttrBase <word> <mode> <value>`。模式存signed short，value存signed int32；
value为0拒绝。模式0/1/2时属性名必须匹配下表。其他模式的Init存在放行路径，
不能据此把未知模式当成支持功能。

| 属性word | 原生索引i |
| --- | ---: |
| Attack | 0 |
| Critical | 1 |
| Recover | 2 |
| MaxHP | 3 |
| Defence | 4 |
| Dodge | 5 |

令`I[i]`为目标Effect属性块的signed int32贡献，`R[i]`为同块的float32比例贡献。
原生属性块指针为目标`+0x170`，I位于`4*i`，R位于`0x58+4*i`。
这里只命名贡献，不把它直接等同最终面板属性。

```text
execute_attr_base(target, i, mode, value, delta):
    if delta < 0:
        rollback_attr_base(target, i, mode, value, delta)
        return true
    if mode == 0: I[i] += int32(value * delta)
    if mode == 1: R[i] += float32(int32(10 * value * delta))
    if mode == 2: R[i] += float32(int32(value * delta))
    target.CalcAttackSpeed()
    notify_refresh_and_contribution(target, i, mode)

rollback_attr_base(target, i, mode, value, delta):
    layers = abs(delta)
    if mode == 0: I[i] -= int32(value * layers)
    if mode == 1: R[i] -= float32(int32(10 * value * layers))
    if mode == 2: R[i] -= float32(int32(value * layers))
    notify_refresh_and_contribution(target, i, mode)
```

整数加算实际在`0xAC8B20`；mode1/2在`0xAC8C5B/0xAC8C8E`。
回滚对应`0xAC884A/0xAC89B7/0xAC8A2A`。负value有效，因此降低属性不必另写一套命令。
未见贡献存储钳制；算式先int32相乘再转float，溢出及INT_MIN绝对值不纳入普通路径伪代码。

Execute的`0xAC8A9C`调用虚表`0x2F8`，已实际核对CCharacter目标为
`CalcAttackSpeed@0x9C48F0`、CBiology为`0x94AE40`，见`target-vslots.json`。
角色CalcAttackSpeed清除缓存后调用AttackSpeed和CalcuteSurplusMultiStrokeByRecover，
不是仅发UI更新。RollBack完整函数没有这次直接CalcAttackSpeed调用；
其NotifyRefreshAttr内部全部消费者尚未展开，不能据此声称回滚绝不重算任何派生状态。

角色类型7和ElfPet类型1291分别调用NotifyRefreshAttr(full=true)。随后通知自己的贡献字段：
mode0使用旧key`1009+i`及I[i]；mode1/2使用旧key`1015+i`及
`trunc(clamp(R[i],-500,99999))`。**钳制在通知值，未回写R[i]。**
mode1的内部10倍与mode2的1倍已确认，但所有最终属性getter的单位未恢复；
不把这两个模式统一换成当前界面百分比，也不复制旧通知key到Impact。

## AttrBasePlus：等级公式与不对称回滚

Init消费`AttrBasePlus <word> <mode> <parameter>`，六属性索引相同。
mode和parameter均存signed short；parameter为0和未知属性名拒绝，未见明确限定mode范围。
与AttrBase的int32 value宽度不同，当前C#映射应显式校验范围。

Execute/RollBack都按GetEffectLv在ZoneServer`+0x5E8`公式map进行精确key查询；
没有该等级时记录SpellFormula LV错误，Execute返回false，RollBack不更改贡献。
不是找邻近等级或最后一行回退。六项base[i]读取公式对象
`+0x28/+0x2C/+0x30/+0x34/+0x38/+0x3C`的signed int32。
旧S_SpellFormula与当前C_SpellFormula的180行、22列逐值相等已有
[资料对比](v15-combat-reference.md)，这不自动证明这些对象偏移对应当前源列。

```text
execute_attr_base_plus(i, mode, parameter, level, delta):
    base = formula_exact(level)[i]             // 缺行失败
    if mode == 1:
        one = lroundf(float32(base) * float32(parameter) / 100.0f)
        I[i] += int32(one * delta)
    else if mode == 0:
        I[i] += parameter                     // 没有乘base或delta
    notify_refresh_and_integer_contribution()

rollback_attr_base_plus(i, mode, parameter, level, delta):
    base = formula_exact(level)[i]             // 缺行不改贡献
    layers = abs(delta)
    if mode == 1:
        one = lroundf(float32(base) * float32(parameter) / 100.0f)
        I[i] -= int32(one * layers)
    else if mode == 0:
        I[i] -= int32(base * parameter * layers)
    notify_refresh_and_integer_contribution()
```

mode1执行`0xAC977F–0xAC97B6`为cvtsi2ss/mulss/divss/lroundf后才乘层数；
回滚`0xAC8F3B–0xAC8F63`采用同样取整顺序。
分母`0xF04490`已由MCP读字节`00 00 C8 42`验证为float32 100.0，见`rounding-constant.json`。
`lroundf`为舍入最近整数，半值远离0；不能替换成每层累计后一次取整或默认银行家舍入。
两者都只操作I，随后角色/Pet属性刷新及旧key`1009+i`通知，未见直接CalcAttackSpeed调用。

**mode0不对称是实际汇编，不是反编译猜测。** Execute `0xAC96D0–0xAC96E0`
只加parameter；RollBack各switch分支如`0xAC8EDA–0xAC8EE6`先乘base再乘abs(delta)。
例如合法公式base=100、parameter=5、delta=1时，执行加5而撤销减500。
尚未确认mode0的实际资料覆盖与外层调用约束，不能把它称为已证实的官方设计或直接修正成旧端本意。
当前移植建议采用“按效果实例/来源保存实际贡献，移除撤销保存值”的C#业务策略，
明确这是避免漂移的适配决策；不是宣称与这个旧mode0分支逐条等价。

## 宏3002：真实转换与HP恢复提交

已确认的数值宏转换链：

1. `CSpellDBO::DecodeEffectCommand@0x8B46C0`内`0x8BE25D cmp eax,0xBBA`、
   `0x8BE262 jz 0x8BE3CA`命中3002分支。
2. `0x8BE3CA–0x8BE474`取原命令double参数p1–p4，构造
   **`HP p1 p2 0 p3 p4`**后跳共同输出点`0x8B4ED0`。
   原参数对象`+8/+0x10/+0x18/+0x20`读取与逐段字符串插入均可复核。
   `hp-prefix.json`实际读取`0x11016C5`的`48 50 20`（`HP `），并非仅凭函数名推断。
3. `InitEffectCommandTable`的`0x461604/0x46160C/0x461613`把HP格式与
   `CEffectCommandGeneratorImpl<CEC_HP>`虚表address point`0xF0B2F0`登记到Book。
4. `LoadAllEffectData@0x8D19D0`存在Decode调用`0x8D2131/0x8D35C0`和
   ParseEffectCommands调用`0x8D1F19/0x8D2445`，连接数值资料到文本命令工厂。
   这里只恢复相关调用与3002分支，未恢复整个资料加载器。

`CEC_HP::Init`的五参数处理：前两signed int32按大小排序，保存min和span=max-min；
第三参数仅等于1才保存true；后两存signed short，只有两者都非零才启用攻击相关附加量。
3002插入的第三参数为0，GetCure实际接收的EffectCommandHPType为其逻辑反值1。
这证明3002属于HP执行命令，不能扩大成所有组合都等于固定量HOT。

普通有效输入、非负跨度的计算为：

```text
layers = enchant exists and enchant.stack > 0 ? enchant.stack : 1
lo = minimum * layers
width = span * layers
amount = lo + random() % (width + 1)           // width+1为0时跳过抽数

if coefficient1 != 0 and coefficient2 != 0 and caster is Character:
    attack_base = IndexAttcckDOTDamge(caster, target, definition.spell)
    if attack_base > 0:
        low  = lroundf(float32(attack_base) * short(coefficient1*layers) / 100.0f)
        high = lroundf(float32(attack_base) * short(coefficient2*layers) / 100.0f)
        amount += random_inclusive(low, high)

amount = relevant_pvp_reduction(caster, target, amount, factor)
if amount >= 0:
    target.GetCure(caster, ref amount, factor, hp_type, add_hate_mode=1)
else:
    target.GetHurt(...)                        // 本批未展开全部伤害分支
notify_actual_result(caster_id, target_id, effect_id, amount, flags)
trigger_positive_cure_when_applicable()
```

固定量在`0xB07726–0xB07757`先缩放min/span再抽一次，并不是逐层独立roll后求和。
附加量`0xB07C60–0xB07D27`实际使用short截断、float32与lroundf；上面只表达普通合法正区间，
高界/区间差的short溢出、反向区间和负系数边缘输入仍待处理，不能扩大成任意精度实现。
负amount且有施法者还会走暴击随机与MagicCriticalDamage，本批没有重做其完整公式。

CanExecute与Execute都读取目标状态标志，实际存在禁止执行/无HP改动路径；
这些旧位的完整命名和当前对应未恢复。`0xB07846`正量普通分支调用CalculatePVPCureReduce，
factor含0x10另走PVPDotReduce。FightBalanceCorrectHeal等后续修正仍是具体待查helper，
不能把命令初始amount称为所有环境的最终恢复量。

角色HP闭环已有完整汇编证据：`0xB07898`调用虚表`0x160`，
实际CCharacter目标为GetCure `0x9C4590`（CBiology为`0x93C0C0`，未展开）。
角色GetCure将负恢复请求置0，再用虚表`0x248`的GetMaxHP（实际`0xA1FED0`）取得上限，
在`0x9C4635–0x9C465A`对当前HP `+0x140`写回并把引用参数改为实际量。
在合法状态`0<=old_hp<=max_hp`下等价于：

```text
actual = min(max_hp - old_hp, max(0, corrected_request))
current_hp = old_hp + actual
ref amount = actual
```

原生代码当前HP超过MaxHP时可能回填负差；不能把上面合法状态简式说成所有异常状态处理。
GetCure还按状态及EAddHateMode调用AddHateToEnemysOfLife，仇恨公式归另一分项。
CEC_HP随后`0xB07951`NotifyClient、`0xB07979`BroadCastToCanSee，结果包含实际量；
正量再经`0xB079E1`CureTargetTrigger，竞技/战场另有回血分支未展开。
旧报文布局不移植，Impact继续使用已确认的HP更新、Buff与绿色数字协议。

`CEC_HP::RollBack@0xB09040`为空：已恢复的HP不因buff到期撤销。
`CEC_HPRecover::Execute@0xB06D80`修改的是Effect属性块恢复字段，未提交HP，
本批明确排除其作为药水回血证据。

## 当前Impact映射与实现差距

当前效果读器`0x14121AFC0`已确认原列10–37是四组“种类u32+六个float参数”，
原列38另保存DWORD；见[物品使用资料](../../implementation/items/item-use-data.md)。列号均为1-based fieldOrdinal。
本轮规范库例子：

| client_id | source_row | ordinal10 | ordinal11/12 | ordinal13–16 | ordinal38 |
| --- | ---: | ---: | --- | --- | ---: |
| 35001 | 1298 | 3002 | 50 / 50 | 空（现有解析按0） | 10 |
| 35002 | 1299 | 3002 | 168 / 168 | 空 | 10 |
| 35003 | 1300 | 3002 | 362 / 362 | 空 | 10 |
| 35004 | 1301 | 3002 | 564 / 564 | 空 | 10 |
| 35005 | 1302 | 3002 | 776 / 776 | 空 | 10 |
| 35006 | 1303 | 3002 | 1002 / 1002 | 空 | 10 |
| 35007 | 1304 | 3002 | 1346 / 1346 | 空 | 10 |

35001的当前中文说明和现有消费者共同支持“10秒，每秒50HP”；
其V15 3002转换后固定min=max=50、无攻击附加量，普通单层提交结果相容。
一秒tick以及现有支持边界有当前资料依据，不需要为了参考旧端推翻已经确认的处理器。
旧命令会读取实际层数，现有药水是同效果覆盖日程；不能因此声称当前完整叠层规则已完成。

| 当前源码 | 已有能力可保留 | 本批确认的缺口 |
| --- | --- | --- |
| `Persistence/ClientData/ClientItemUseCatalog.cs:116–140` | 原始client_id、完整效果列表校验、固定3002家族解析、未知不扣物 | 仅固定整数/无附加参数；没有AttrBase/Plus通用映射、变动HP区间或攻击附加量 |
| `Domain/ItemUseDefinition.cs:7–15`、`Domain/ItemBuffState.cs:5–8` | 已支持恢复定义、实例到期与实际tick量 | 不是通用命令参数、施法者/等级/层数和属性贡献模型 |
| `Persistence/ItemUseStore.cs:100–127` | 消费、共享冷却、恢复日程同事务；按effect ID覆盖 | 尚无effect+caster实例身份、可逆贡献台账、通用冲突/优先级与叠层 |
| `Persistence/ItemUseStore.cs:142–211` | 恢复进度持久化、死亡/上限检查、实际恢复量、到期清理 | 固定HpPerTick×到期次数，无法执行通用Start/Periodic/Once/End或按等级公式修改属性 |
| `Hosting/ZoneSession.cs:475–525` | 先HP提交，再发当前HP增量/绿色实际量，最后移除Buff；重登显示剩余时长 | 自用药水actor同时作为source，未接通用施法者/目标、来源贡献和派生属性刷新 |

源码哈希保存于`evidence-validation.json`，这是本次只读核对的版本，行号可能随以后实现变化。
现有装备/强化/Profile派生属性不联动的缺口还见
[装备合成报告](v15-equipment-attribute-reconstruction.md)与[战斗实现审计](v15-implementation-audit-combat.md)。
有Buff图标、绿色数字和HP事务，仍不等于攻击/防御/上限贡献能参与战斗getter。

## 接入顺序与剩余消费者

可以直接借鉴的业务层顺序：按当前资料解析定义 → 实例保存来源/目标/等级/层数 →
生命周期派发命令 → 计算并记录本次真实贡献 → 重算受影响属性 → 用当前Impact报文通知。
物品所有权、扣物和恢复持久化事务，当前ClientResourceCatalog及HP/Buff/HealingPackets均可复用。

建议优先补三项：

1. 通用Effect实例和命令接口，区分持久属性贡献与一次性HP提交；
   到期/替换只撤销已应用贡献，不能把药水HP反向扣回。
2. 把AttrBase模式0/1/2及AttrBasePlus模式1接入按来源保存的贡献层，
   显式保留float32/取整顺序；Plus模式0按异常分支登记，先不无条件复制原生回滚。
3. 核对当前宏编号到命令参数、公式六项源列以及派生getter/刷新消息，
   再扩展HP随机/比例量；现有固定药水路径保留作为通用执行器中的一个已映射家族。

已确认：两族普通算式、实际Execute/RollBack分支、刷新调用、V15 3002转换、
HP固定/附加量运算入口及角色HP提交。推测/候选：贡献台账是适合当前C#的防漂移策略，
属于适配设计，不是已证实旧端使用的隐藏台账。待验证：

- 当前AttrBase/Plus数值宏编码、源参数布局、公式六项源列以及比例贡献最终getter单位。
- AttrBasePlus mode0实际资料使用和外层约束、缺等级时业务决策；大整数/short溢出边界。
- CalculatePVPCureReduce、PVPDotReduce、FightBalanceCorrectHeal、IndexAttcckDOTDamge的全部公式，
  非角色GetCure、HP负量特殊分支及状态禁止位的当前映射。
- 全量特殊效果、驱散、伤害/资源消耗、掉落和离线保存规则；本批没有称这些系统全部恢复。

本批格式检查另记录到`work/tmp/v15-effect-command-precommit.log`；
统一构建/测试由根任务本批检查汇总，不把文档检查当成新增效果的实机验收。
