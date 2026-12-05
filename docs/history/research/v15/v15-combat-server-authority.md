# V15 ZoneServer：战斗职责与处理链

日期：2026-10-08。范围：用户授权的V15参考包原生服务端静态分析。
结论只属于该参考样本；没有将其地址、消息编号或字段枚举用于当前Impact客户端。
本轮没有执行旧端程序、改动运行服务或业务数据库。

已确认：这份V15的ZoneServer承担施法合法性、射程及范围目标筛选、随机命中/暴击、
伤害计算、HP扣除/死亡回调和施法事件调度。客户端请求提供技能/目标意图，
服务端读取自己的实体与技能数据，检查通过后计算和提交效果。
怪物也经服务器AI选技能并调用同一技能工厂。
这是该样本的实际代码结论；当前Impact还需核对同版本定义和协议，不能直接套旧地址或数值。

## 样本及MCP会话

- ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- ZIP内模块：`hxsy/ZoneServer/ZoneServer`，ELF64 little-endian x86-64。
- 输入：`work/database/v15-zoneserver_363784bd6787/ZoneServer`。
- 模块SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 发布者标注V15.001.01.16，完整小版本和参考包配置是否修改仍未独立确认。
- IDA基址：`0x400000`。本文地址为VA，RVA=VA−`0x400000`，不可套用当前game.bin。
- 用户明确指定独立端点`http://127.0.0.1:13338/mcp`，Impact默认13336保留。
  分析前执行`uv run --frozen task ida:check -- --port 13338`，握手通过后经同端点查询。

首次`survey_binary minimal`核对完整输入哈希；识别66,245个函数，其中66,217个具有名称。
有符号名帮助定位，但以下职责还通过调用、分支、虚表和状态更新验证，未单凭名称定论。
查询均经`task ida:read -- <job.json> --port 13338`，原始结果在
`work/exports/v15-server_ff7e039fe330/combat-code/`。

## 已确认：玩家请求进入服务器施法检查

`CNE_CZ_ZoneServerSpellCastToLife::Execute`，VA`0x793D60`、RVA`0x393D60`：

- 从服务器接口取得发起者，检查实体类型；以事件的目标ID和发起者当前node查询目标，
  调用`CZoneServer::GetLifeEntity`，而不是接受客户端提交的目标属性。
- 事件中的技能ID位于`+0x22`、目标ID位于`+0x24`、另一个u16位于`+0x28`；
  这些是V15事件对象偏移，不代表当前Impact消息线格式。
- `0x793E6A`调用`CSpellFactory::CastToLife`；失败分支`0x793EF0–0x793F2F`
  构造并输出拒绝消息。未把V15的拒绝编号移植到当前客户端。
- 存在特殊目标和技能分支；本轮不把未命名状态位或日志条件扩展成通用反作弊规则。

`CSpellFactory::CastToLife`，VA`0x5EFE40`、RVA`0x1EFE40`：

- `0x5EFE97`先调用`CheckCanCast`，失败不创建普通施法实例。
- 根据服务器技能定义的类型跳表，分派到定目标、扇形、链、环形、方向、十字等实现；
  可见`CastToSector`、`CastToChain`、`CastToAnnulus`等实际调用。
  各类型的几何含义须继续看对应筛选函数，不能只根据方法名恢复全部参数。
- 普通路径调用`CSpellGenerator::Generate`创建技能对象，然后使用虚方法执行测试和施法。
- `0x5F04E4–0x5F04EF`普通请求路径调用发起者虚方法`PutInDownTime`。
  这是服务器写入冷却的证据；内部flag某些路径会跳过，不能认定所有触发技能都消耗相同冷却。

## 已确认：技能拥有、职业、武器、状态与冷却由服务端检查

`CSpellFactory::CheckCanCast`，VA`0x5EE350`、RVA`0x1EE350`：

| 检查 | 实际代码证据 |
| --- | --- |
| 定义存在 | `0x5EE3BC`按技能ID查服务器SpellData表，缺失进入失败分支 |
| 技能等级/引用 | `0x5EE67F`调用`GetSpellLv`虚方法，再按结果查询SpellReference |
| 职业 | `0x5EE662`调用`SSpellData::CheckClass`，返回值影响接受/拒绝 |
| 技能拥有 | `0x5EE712`调用`HaveSpell`，不满足进入失败处理 |
| 当前动作状态 | `0x5EE741`调用`ILifeEntity::CanDo(2)`，返回值决定是否继续 |
| 状态限制 | `IsNoUseKungfu`、`IsNoUseMagic`及形态/地图等实际条件分支 |

虚方法名通过V15`CCharacter`虚表`0x112FC60`的条目核对：
`+0x10`为IsA，函数槽`+0xF8`为CanDo，`+0x1A8`为HaveSpell，
`+0x1B0`为CheckInDownTime，`+0x1B8`为PutInDownTime，`+0x300`为GetSpellLv。
槽偏移以运行时vptr为基准，vptr对应符号地址再加`0x10`。

`CCharacter::HaveSpell`，VA`0x9DBB80`，实际在玩家技能组中查找技能，
还存在变身/模板技能例外。它证明服务器检查拥有关系，不等同于所有技能都必须来自同一学习表。

公共`ISpell::CastTest`，VA`0xAA13D0`，进一步检查：

- `0xAA19EA`调用`SSpellData::CheckWeapon`，随后根据返回值分支。
- `0xAA1A49`调用`CheckInDownTime`；`0xAA1A4F–0xAA1A86`比较返回值并处理失败。
  本轮保留返回码原值，不直接命名完整枚举。
- `0xAA1AC9`调用`CPlayerFactory::CheckItem`，该检查路径传入不改变物品数量的参数；
  不能仅凭这里有物品检查就称已证明所有消耗都在该函数扣除。
- 还调用`CEffectFactory::CanCastTarget`、`SSpellData::CheckOpFlag`、位移效果检查等。

`CCharacter::PutInDownTime`，VA`0x9DBCF0`，实际调用`CSpellMaster::PutInDownTime`；
某些较长冷却还进入`CEffectFactory::SavePlayerCoolDown`。
该函数反编译提示局部变量分配失败，本轮仅采信另经汇编核对的调用，
不把全部反编译变量、时间单位或副武倍率直接作为已恢复的通用公式。

## 已确认：施法时间与生效由服务器事件调度

`ISpell::OnCast`，VA`0xAA47D0`、RVA`0x6A47D0`：

1. 按node/ID重新取得施法者和目标，生成效果资料，并处理状态/施法打断。
2. 使用角色`GetCastTime`、`UpdateCastDownTime`等路径取得施法时间条件；
   通过虚方法调用具体技能的`CastTest`，失败会发通知并返回false。
3. 向自身和周围对象通知施法开始；创建普通施法、蓄力或爆发蓄力事件，
   或在即时分支直接执行`OnCastDown`→`OnBlast`。
4. `CEventSpellCasting::Execute`，VA`0xD0EDF0`，到期后清理事件关联，
   调用技能虚方法`OnCastDown`和`OnBlast`，再检查技能对象回收。

`CSpellToLife`虚表`0x113A460`验证上述虚方法：函数槽`+0x18`=CastTest、
`+0x20`=OnCast、`+0x28`=OnCastDown、`+0x38`=BlastTest、`+0x40`=OnBlast、
`+0x58`=HitTest、`+0x68`=OnHit。它们是不同阶段，不能把每个“Test”都解释为概率命中。

`ISpell::OnCastDown`，VA`0xA9E1F0`，还可调用物品施放提交
`DoUseItemFromSpell`，并在相应技能分支执行职业能量消耗及效果处理。
这说明效果和消耗有分阶段逻辑；本轮尚未枚举所有职业和物品路径。

## 已确认：施法距离和范围目标由服务端筛选

`CSpellToLife::CastTest`，VA`0xAB8980`、RVA`0x6B8980`，执行公共测试后，
检查目标有效性，并按技能的CastMinRange/CastRange和实体尺寸调用
`IGameObj::HowClose`，VA`0xA2DDA0`。
`HowClose`实际计算双方二维XY距离平方，并与最小/最大距离的平方比较，
分别返回TooNear、TooFar或范围内结果，未把Z高度纳入这一距离比较。
最大距离还加入双方`GetSize()`、固定2.5补偿及技能组kind11修正；位移技能等有特殊路径。

`CSpellToNearby::GetNearByVictimFirst`，VA`0xABF860`、RVA`0x6BF860`，
在服务端按附近网格收集候选，做半径/体积和技能组修正比较，再按敌我关系等条件筛选。
“First”是通过过滤的首项，本轮没有发现按距离排序取最近的证据。
敌方、友方、队友、宠物友方和自身等判断经服务器实体关系接口执行。

`CSpellToLife::HitTest`，VA`0xAB9FE0`、RVA`0x6B9FE0`，还会进行目标类别、
动作许可、浮空/高度及PVP等条件检查。这里的HitTest是目标能否受到此效果的测试，
与下一节的随机命中概率分开。未确认一般障碍物遮挡或完整视线射线检测。
详细公式、虚方法与原始查询见[射程与范围目标代码](v15-spell-range-code.md)。

## 已确认：命中、暴击和技能伤害在服务端计算

`CCharFormula`读取服务器技能与角色资料进行计算；`ISpell::HitMagicSkill`，
VA`0xA99FC0`、RVA`0x699FC0`，执行概率裁定：

| 阶段 | 实际路径 |
| --- | --- |
| 命中率 | `CalculateHitRate`，VA`0x985B80`，结合技能命中修正、攻击方命中、防方闪避、技能组及角色扩展属性 |
| 命中随机 | `0xA99FFE`调用随机数，模10000；`0xA9A03C`比较阈值，阈值不大于随机值则结果8、伤害0 |
| 普通技能伤害 | `0xA9A173`调用`CalculateMagicSkillDamage`，VA`0x9878D0`；基数包含`Damage × OnceDamage / 100 + AttackOffset × GetMagicDamage(spell) / 100` |
| 暴击随机 | `0xA9A195`计算暴击率，`0xA9A19D`再次取随机数模10000；`0xA9A22A`比较，通过才调用暴击伤害计算 |
| 暴击伤害 | `CalculateMagicCriticalDamage`，VA`0x982970`，位于服务器公式类；正伤害路径设置结果位`0x100` |

伤害公式还包含随机波动、防御/等级、技能组、属性及PVP等修正。
这里的MagicSkill是原生函数名，不能只按名字将其限定为某个“法师职业”；
实际使用范围应按调用和技能类型继续核对。
命中或暴击概率不能用本地固定成功代替该样本行为；也不能把某条宏或某个旧技能数值
当作所有当前技能的通用常量。公式分支、取整与提交链详见
[命中、暴击、伤害计算代码](v15-combat-calculation-code.md)。

## 已确认：伤害提交会修改服务器HP并触发死亡回调

`ISpell::OnHitLife`，VA`0xAA2350`、RVA`0x6A2350`，实际调用技能伤害裁定与提交。
`ISpell::OnHitLfeDamage`，VA`0xA9E8B0`、RVA`0x69E8B0`，
在`0xA9E9DC`经虚槽`+0x158`调用目标`GetHurt`；根据其返回的死亡标志，
在`0xA9ED48`经虚槽`+0x170`调用`KilledBy`。
槽名通过角色/生物的实际虚表读取核对，未从调用偏移猜测语义。

`CBiology::GetHurt`，VA`0x9441F0`、RVA`0x5441F0`，普通分支在
`0x94448C–0x9444A7`读取实体`+0x140`，减去本次伤害、将下限夹到0并写回，
随后比较是否为0作为返回值。此路径证明伤害会改变服务端生命值，
不是只把一个伤害数字转发给客户端播放。特殊护盾、分享伤害和其他实体分支另需核对。

已确认死亡回调被触发，尚未逐项恢复`KilledBy`内的经验、掉落、任务、刷新和归属策略；
不能将“扣血/死亡闭环”扩大成“完整死亡结算已实现”。详细汇编及HP字段补证见
[伤害与HP提交报告](v15-combat-calculation-code.md)。

## 已确认：普通怪攻击和追击由服务端AI驱动

`CAIFSMCombat::Update`，VA`0xA809F0`、RVA`0x6809F0`，根据服务器当前目标和
守卫范围选择后续状态：普通目标丢失/越界路径进入Return，某些附属实体会改走Roam；有目标先尝试技能，
未选技能时按普攻范围/计时器攻击，或进入Hunt追击。
`CAI::CheckUseSpell`，VA`0xA76AA0`，读取已选技能及目标ID，并实际调用技能工厂；
单体分支`0xA77215`调用`CSpellFactory::CastToLife`。

AI技能候选使用配置、阶段和随机权重；返回行为读取怪物组回归点，清理目标、战斗关系及
相应状态后转回Roam。目标选择存在随机候选路径，不能概括成所有怪物总是攻击最高仇恨者。
完整Boss阶段、脱战恢复量、刷新与掉落仍未由这条普通怪路径全部确认，详见
[普通怪战斗AI代码](v15-monster-combat-ai-code.md)。

## 证据完整性及边界

三个请求/检查函数反编译失败，已改经MCP读取完整汇编；没有修改函数类型、patch二进制或编辑IDB。
`CheckCanCast`的首次disasm被MCP输出上限缩成10行，但instruction_count/cursor仍显示全量；
本轮检查`_meta.ida_mcp.output_truncated`并下载该同端点提供的输出归档，恢复全部666条指令。
全文保存在`check-can-cast-disasm-full.json`，最初的截断结果也保留，未用缺失上下文形成结论。

根目录原始证据索引（均相对于`work/exports/v15-server_ff7e039fe330/combat-code/`）：

| 结论 | MCP输出 |
| --- | --- |
| 模块/完整输入哈希/函数统计 | `survey-13338.json` |
| 玩家请求与技能工厂路由 | `request-to-life-disasm.json`、`cast-to-life-disasm.json` |
| 技能拥有/职业/状态检查 | `check-can-cast-disasm-full.json`、`character-have-spell-disasm.json` |
| 角色虚方法身份 | `vtable-slots2.json` |
| 公共校验与冷却调用 | `cast-test-calls.json`、`cast-test-common-gates.json`、`character-check-cooldown.json` |
| 施法时间/冷却getter | `character-cast-time.json`、`character-cooldown-time.json` |
| 施法调度及完成事件 | `ispell-on-cast.json`、`ispell-on-cast-page2.json`、`event-spell-casting.json` |
| 技能生命周期虚表/物品提交 | `spell-vtable-methods.json`、`ispell-on-cast-down.json` |

辅助工具的显式端口覆盖与只读批处理检查通过；统一验证
`uv run --frozen task check`通过，日志为`work/tmp/v15-combat-code-check.log`。
文档补齐后的本轮16份文件pre-commit检查也通过，日志为
`work/tmp/v15-combat-code-precommit.log`。

当前确认的是静态代码路径，不等于已运行V15或完成Impact实机测试。
范围、命中、伤害、HP提交和AI的专项结论另由对应代码报告补充；
不能由当前Impact数据布局与V15符号相似就认定跨版本算法完全相同。
