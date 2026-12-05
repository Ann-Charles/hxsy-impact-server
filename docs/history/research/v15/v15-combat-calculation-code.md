# V15 ZoneServer 的命中、伤害与 HP 提交

日期：2026-10-08。本文只记录参考包 `ZoneServer` 的实际代码证据。
**已确认：主世界技能在服务端进行命中随机裁定、暴击随机裁定、伤害计算、HP 扣减和死亡分支调用。**
它不是只接收客户端给出的伤害数字再广播。本文没有恢复全部公式、资源消耗、死亡奖励或掉落算法，
也没有证明这些旧版算式与当前 Impact 相同；本轮未修改服务端实现。

## 样本、端点与方法

- ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`；SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：`ZoneServer`；输入路径 `work/database/v15-zoneserver_363784bd6787/ZoneServer`；SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；image base `0x400000`。
- “V15.001.01.16”是包发布者的标注，本轮不据此认定服务器运行版本。
- 用户另行指定的参考样本 MCP：`http://127.0.0.1:13338/mcp`。
  开始前执行 `uv run --frozen task ida:check -- --port 13338`，握手、样本与自动分析状态检查成功。
  查询均执行 `uv run --frozen task ida:read -- <job.json> --port 13338`；项目默认 Impact 端点仍为 13336。
- 只读 MCP 查询反编译、反汇编、符号与虚表。没有修改 IDB、补类型、运行旧端或通过直接读 IDB 绕过 MCP。
  检索限定 `CCharFormula`、`ISpell`、`ILifeEntity`、`CCharacter`、`CBiology`；排除 Card 和 EudemonBattle 计算。

原始 MCP 输出全部在 `work/exports/v15-server_ff7e039fe330/combat-code/damage/`。
下文地址为本样本 VA，RVA = VA − `0x400000`。文件中的 `.cpp.txt` / `.asm.txt` 只是 MCP JSON 的可读导出，
完整证据以 JSON 为准。用于结论的反编译与小页汇编未带 `_meta.ida_mcp.output_truncated=true`；
`HitMagicSkill` 的 239 条指令按 100 条分页读取。

## 已确认：主世界计算与提交链

| 环节 | 函数 VA / RVA | 关键证据 |
| --- | --- | --- |
| 对目标处理 | `ISpell::OnHitLife` `0xAA2350` / `0x6A2350` | `0xAA359A` 调用 `HitMagicSkill`；`0xAA2565`、`0xAA3019` 调用 `OnHitLfeDamage` |
| 命中与暴击裁定 | `ISpell::HitMagicSkill` `0xA99FC0` / `0x699FC0` | 调用命中率、技能伤害、暴击率和暴击伤害函数；服务端 `random()` 参与比较 |
| 命中阈值 | `CCharFormula::CalculateHitRate` `0x985B80` / `0x585B80` | 攻防双方属性、技能修正和技能组修正共同生成阈值 |
| 暴击阈值 | `CalculateMagicCriticalRate` `0x984FA0` / `0x584FA0` | 输出限于 0–10000；非客户端输入概率 |
| 技能伤害 | `CalculateMagicSkillDamage` `0x9878D0` / `0x5878D0` | 技能伤害参数、攻击属性、随机浮动、防御、等级及后续修正 |
| 暴击伤害 | `CalculateMagicCriticalDamage` `0x982970` / `0x582970` | 命中伤害乘服务端计算的暴击倍率 |
| 提交损伤 | `ISpell::OnHitLfeDamage` `0xA9E8B0` / `0x69E8B0` | `0xA9E9DC` 虚调目标 `GetHurt`；随后属性通知、可见范围广播和死亡判断 |
| 普通生物扣 HP | `CBiology::GetHurt` `0x9441F0` / `0x5441F0` | `0x94448C–0x9444A7` 计算并写回 `max(0, HP − damage)` |
| 死亡交接 | `CBiology::KilledBy` `0x940280` / `0x540280` | `0xA9ED29–0xA9ED48` 根据 `GetHurt` 的死亡返回值调用；未展开其全部内部奖励逻辑 |

`OnHitLife` / `OnHitLfeDamage` 名称保留样本原拼写。`MagicSkill` 也保留原函数名；
不能从这个名称推断它只服务法师职业。
前段施法合法性、冷却、事件调度与目标范围由相邻研究分别记录，本文不将它们全部重新归入已恢复的公式。

### 虚函数语义有实际虚表依据

`vtable-slots.json` 读取了 `_ZTVN5lapis10CCharacterE` (`0x112FC60`) 和
`_ZTVN5lapis8CBiologyE` (`0x11212A0`) 的 qword 值及目标符号。
下表偏移从对象实际 `vptr` 的 address point（虚表起点 + 16）计，避免把反编译索引与含头部的原始虚表索引混用。

| vptr 偏移 | CCharacter | CBiology |
| --- | --- | --- |
| `0x158` | `GetHurt` `0x9C8E80` | `GetHurt` `0x9441F0` |
| `0x160` | `GetCure` `0x9C4590` | `GetCure` `0x93C0C0` |
| `0x170` | `KilledBy` `0x9EAB30` | `KilledBy` `0x940280` |
| `0x260` | `GetDefence` `0xA1FE80` | `GetDefence` `0x94AF20` |
| `0x270` | `GetHitRate` `0x9C4360` | `GetHitRate` `0x94AF00` |
| `0x278` | `GetCriticalDamage` `0x9C4320` | `GetCriticalDamage` `0x94AEF0` |
| `0x298` | `GetMeleeDamage` `0xA1FF20` | `GetMeleeDamage` `0x94AEC0` |
| `0x2B0` | `GetMagicDamage(SSpellData*)` `0x9C49F0` | `GetMagicDamage(SSpellData*)` `0x94AF80` |

因此命中反编译中的索引 78、技能伤害中的索引 86 可以确认语义；
本文仍将攻击量称为 `GetMagicDamage(spell)` 的返回属性，不冒充已与最终人物面板攻击值逐项对齐。

## 已确认：服务端命中随机裁定

`hit-rate.json` / `hit-rate.cpp.txt` 给出的通用式为：

```text
H = AllFormulaParas[12] + attacker.GetHitRate()
    + spell.HitRateRevice − CalculateDodgeRate(attacker, defender, spell)
H += player HitRateExt                      // 仅角色类型 7
H += attacker.GetSpellGroupData(13, group)   // 有 spell 时
hitThreshold = lroundf(max(5 − defender.AttrRate[25], H) × 100)
```

返回式 VA `0x985C7E`。最低阈值会被防守方效果属性修正；本函数没有 100% 顶部钳制，
所以不能将它简化成固定“最低 5%、最高 100%”。`AllFormulaParas[12]` 的具体配置来源尚未对齐。

实际裁定在 `hit-magic-asm-000.json`：

- `0xA99FF6` 调用 `CalculateHitRate`，`0xA99FFE` 调用 `random()`。
- 其后整数除法展开实现 `% 10000`（常数 `0x2710`）。
- `0xA9A03C` 使用有符号短整数阈值与随机数比较，`jg` 进入命中分支，即阈值严格大于随机数。
- 普通未命中分支 `0xA9A042` 设置结果 `8` 并将伤害置零；命中初始结果在 `0xA9A0C1` 设为 `1`。
- 特殊目标类型 11 / 浮空状态有另一路检查。这个普通分支不能概括为所有目标无例外的规则。

已读取 `CalculateDodgeRate` (`0x985860`) 和基础 `CriticalRate` (`0x984DC0`)；
它们涉及等级换算和效果修正，本轮没有将全部等级系数恢复成已验证的独立算法。

## 已确认：技能伤害的基础算式与修正顺序

`magic-skill-damage.json` 为 `0x9878D0` 的完整反编译。
正常技能调用在 `HitMagicSkill` 的 `0xA9A173`，效果覆盖参数 `enchant_attack_offset=-1`；
因此取 `SSpellData.AttackOffset`、`Damage`、`InaccuracyRate`、`Attribute`。
另一分支允许效果参数覆盖这些字段。角色变为生物形态时，会转到
`CalculateMagicSkillDamage(CBiology*,...)` (`0x987130`)。

正常路径的起始值是：

```text
B0 = spell.Damage × sp_ref.OnceDamage / 100
     + spell.AttackOffset × attacker.GetMagicDamage(spell) / 100
```

代码 VA `0x98795D–0x987990`。角色条件属性 `AttrPlus` / `AttrPlusRate` 可以增加一项属性伤害；
随后加技能组类型 2 的固定值，以及元素固定伤害。
类型 2 分支 `0x987F1D` 的实际代码是相加；该分支日志模板却写成乘百分比，
不能仅凭日志字符串把它实现为乘区。

令 `I=InaccuracyRate`，随机浮动为：

```text
r = I != 0 ? floating_remainder(random(), I × 10000) / 10000 : 0
B1 = B × (100 + 2r − I) / 100
R = CalculateDefenceReduce(attacker, defender, spell)
D0 ≈ lroundf(B1 × max(25 − defender.AttrRate[23], 100 − R + 2L) / 100)
```

`B` 是前述附加值处理后的基础值。随机浮动 VA `0x987A47–0x987A9C`；防御调用 `0x987ADE`；
取整 `0x987B0B`。`≈` 只表示展示式合并了浮点步骤：原代码依次乘约 `0.0001`、防御因子、100，
实际接入必须保留浮点精度和取整位置，不能通过代数化简声称逐位结果相同。
日志中的 `/100000` 与当前代码算式不一致，应以实际指令和数据流为准。

等级项 `L` 在这条路径中：

- 角色／特定类型掩码实体打同类时为 0。
- 该类实体打其他实体时，使用有效等级差 × 0.25，限在 −10 到 10。
- 其他攻击方等级低于目标有效等级时，使用等级差 × 0.5，负值限在 −40 到 −1；其余为 0。

`D0` 之后还有明确的顺序，尚不能把 `D0` 当作最终伤害：

1. 攻击方技能组类型 1 的倍率；防守方类型 18 的倍率；攻击方类型 0 的固定加值。
2. `CalculateMagicAttributeSkillDamage` (`0x985E60`)。
3. `CalculateMagicAttributeDefenceReduce` (`0x986890`)。
4. 非零结果调用 `CalculatePVPDamageReduce` (`0x986CE0`)。
5. 角色匹配武器类型时应用该武器对应效果倍率并取整。
6. 结果不大于 4 时调用 `CRandom::GetShortRand(generator,5)+1`。

最终随机下限的 helper 是否包含上界未继续验证，不将第 6 项写成未经核对的确切整数范围。
普通路径与生物重载中有浮点转整数、整数除法差异，不宜合并后忽略取整。
`CalculateDefenceReduce` (`0x9854E0`) 有等级系数、效果修正和溢出处理，
不能简单归纳成防御恒定上限 75%。

普通物理攻击另有 `CalculatePhysicalDamage`：角色通用路径 `0x9899D0`，生物路径 `0x988230`。
它们使用 `GetMeleeDamage`、攻击浮动、防御／等级、元素／PVP 修正等；
角色路径还应用觉醒等级系数。已存完整反编译供后续恢复，但本轮没有验证完整普攻数值等价式。

## 已确认：暴击随机与倍率

`magic-critical-rate.json` 的输出：

```text
criticalThreshold = clamp(lroundf(100 × criticalRate), 0, 10000)
```

该概率加入基础暴击、目标效果属性 `AttrRate[20]`、技能 `CriRateRevice`、
匹配武器加成、双方伤害类型修正、技能组类型 8、元素暴击修正。
`0x985120–0x98513E` 实际钳制返回值。

`HitMagicSkill` 的 `0xA9A195` 调用此函数，`0xA9A19D` 再次调用 `random()%10000`；
`0xA9A22A` 的比较仍为阈值严格大于随机数才暴击。
`0xA9A248` 调用 `CalculateMagicCriticalDamage`，伤害为正时 `0xA9A258` 将结果置位 `0x100`。
这证明暴击随机和倍率由服务端执行，不能通过客户端一个表现标志代替。
后面另有觉醒等级额外闪避路径，调用 `ExtraDodgeByAwakenLv` 并使用 `%100` 随机；本轮没有恢复其完整系数。

暴击伤害 VA `0x982970` 的倍率来源为攻击方 `GetCriticalDamage`、技能组类型 9、武器加成、
双方伤害类型加成和元素暴击伤害加成。限值代码 `0x982A87–0x982A91` 是有顺序的分支：

```text
if rawFactor > attacker.Attr[19] + 300:
    factor = attacker.Attr[19] + 300
else if rawFactor <= 99:
    factor = 100
else:
    factor = rawFactor
criticalDamage = max(0, lroundf(damage × (factor + defenderBonus) / 100))
```

目标 signed-short 效果属性 16 在限值之后加入。不能把所有目标固定为“暴击 150% / 上限 300%”；
也不能忽略 cap-before-floor 的条件顺序。

## 已确认：服务端写 HP，并触发死亡处理

`OnHitLfeDamage` 的 `0xA9E9DC` 调用目标虚表 `0x158` 槽。
该槽已通过实际虚表指向 `CBiology::GetHurt` / `CCharacter::GetHurt`，非仅根据函数名推测。
本轮闭合的是普通生物分支，关键汇编存于 `hp-death-closure.json`：

```text
0x94448C  mov eax, [victim+140h]
0x944498  sub eax, [damage_ref]
0x94449A  xor edx, edx
0x94449C  test eax, eax
0x94449E  cmovg edx, eax
0x9444A7  mov [victim+140h], edx
...
0x944595  mov ecx, [victim+140h]
0x94459C  test ecx, ecx
0x94459E  setz al
```

这里 `+0x140` 是扣减后用于判死的当前 HP，先写服务端实体，再返回是否为零。
特殊实体类型、护盾、免死效果和竞技场有条件分支；`damage_ref` 可经前置处理改变。
不能把所有 `GetHurt` 路径缩减成无条件减原始计算值。角色 `GetHurt` 的实际槽已确认，
但未展开其全部护盾／死亡特例。

调用者在 `0xA9E9E3` 保存 `GetHurt` 的 bool，随后有属性通知：
`0xA9EA0C` 读取同一 `+0x140`，`0xA9EA34` 写属性 kind 0，`0xA9EA3B` 写当前值，
`0xA9EA3F` 调 `CZoneServer::NotifyClient`。
`hp-semantics.json` 确认所构造对象的实际虚表名是 `CNC_CZ_ClientUpdateAttr`。
后续 `0xA9EC12` 还有可见范围广播；本轮不将旧版通知 opcode / 包布局直接映射到 Impact。

死亡调用路径在 `0xA9ED29` 测试保存的 bool；非零时 `0xA9ED48` 虚调目标 `vptr+0x170`。
生物槽为 `CBiology::KilledBy` (`0x940280`)，角色槽为 `CCharacter::KilledBy` (`0x9EAB30`)。
因此扣 HP、判死、交给死亡处理的链已闭合；死亡内部状态、经验、掉落、刷新和持久化仍未完整读取。
`OnHitLfeDamage` 还实际调用 `CPlayerFactory::AddHateToLife` (`0x582A30`) 和
`AddHateToEnemysOfLife` (`0x582F90`)；有调用证据，不宣称仇恨全部规则已经恢复。

## 对当前 Impact 的可借鉴内容与验证缺口

当前版本证据见 [战斗客户端与服务端职责](../../implementation/combat/combat-client-server-authority.md)：
`C59811` 是 8 字节定目标技能请求（u16 技能、u32 目标、u16 未知），
当前官服已有 `S40994`、`S16863`、`S8941`、`S53742` 的施法／动作／结果／HP 变化证据。
结合本旧端实际计算链，可优先设计：服务端校验技能与目标，服务端计算命中与伤害，
提交 HP 后发送当前版本的结果和权威属性变化；客户端负责展示对应动作、伤害和数字。

**推测：**两代可以复用这套职责分层和资料驱动的计算器结构。
文本研究还确认旧 `S_SpellFormula` 与当前 `C_SpellFormula` 的 3,960 个字段逐值相同，
见 [V15 战斗文本参考](v15-combat-reference.md)。但同表值不证明最终二进制算式、
`AllFormulaParas` 配置、效果数组索引和客户端 getter 属性都一致。

**待验证：**

- 通过当前 Impact 13336 MCP 及官服观测，核对 `AttackOffset` / `Damage` / `OnceDamage` 的读取与取整。
- 将当前数据字典中的效果属性映射到命中、暴击、防御、伤害类型和元素修正；不能直接沿用 V15 数组下标。
- 补齐当前 `S8941` 结果标志位和不同对象的属性通知方式；当前 `S53742` key0
  已由同版本客户端代码确认是有符号HP delta，不将V15此处的绝对值通知照搬过去。
- 恢复被调公式 helpers 与特殊战斗效果，核对资源消耗、死亡奖励、掉落和刷怪逻辑。
- 做同等级、同装备、同技能的受控官服采样，再与候选算法比较；旧端公式不能直接标为当前官方公式。

已读清的服务端算法可直接作为本项目C#参考实现；接入时按当前Impact映射协议、
数据结构与资料字段，旧版数值保留来源标签和集中策略，实机差异再调整。
官服采样用于校准，不要求先证明所有公式逐值相同才开始实现。
执行边界见[服务端参考与适配约定](../../snapshots/20261016/project/server-reference-policy.md)。

## 原始证据索引与读取限制

| 原始文件（均位于上述 `damage/` 目录） | 内容 |
| --- | --- |
| `health.json`、`functions.json`、`formula-functions.json` | 样本健康状态、类与函数检索 |
| `hit-rate.json`、`dodge-rate.json`、`critical-rate.json` | 基础命中／闪避／暴击换算 |
| `magic-critical-rate.json`、`magic-critical-damage.json` | 暴击阈值与倍率完整反编译 |
| `magic-skill-damage.json`、`biology-skill-damage.json` | 通用／生物技能伤害完整反编译 |
| `physical-damage.json`、`biology-physical-damage.json`、`defence-reduce.json` | 普攻与防御函数 |
| `hit-magic-asm-000.json`、`hit-magic-asm-100.json`、`hit-magic-asm-200.json` | 随机比较、分支与调用的完整分页汇编 |
| `call-sites.json`、`vtable-slots.json` | `OnHitLife` / `OnHitLfeDamage` 实际调用、虚表 qword 值 |
| `on-hit-damage-asm-000.json`、`hp-death-closure.json`、`hp-semantics.json` | GetHurt 交接、HP 写回、属性通知、死亡调用 |

`HitMagicSkill`、`OnHitLife`、`OnHitLfeDamage`、生物 `GetHurt` 的 Hex-Rays 读取失败点分别为
`0xA9A173`、`0xAA3019`、`0xA9EEDD`、`0x9450C5`，因此用只读汇编及实际虚表补证。
没有通过改类型修复反编译。`hp-fields-and-writes.json` 是失败的辅助查询；
`hp-fields-and-writes-complete.json` 的第二组受 Python 查询作用域影响，未用于结论。
`biology-get-cure.json` 反编译失败，未用于公式或 HP 结论；已确认闭环以
`hp-death-closure.json` 与 `vtable-slots.json` 为准。
