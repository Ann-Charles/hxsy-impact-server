# 手里剑技能实机故障排查（2026-10-12）

后续实现见[资源、影武者与蓄力修复](shuriken-skill-implementation-20261012.md)；本文保留首次排查时的状态。

本次对应用户刚才施放手里剑技能的反馈及两张截图。已定位运行故障并修改两项公共处理；未部署，不宣布完整手里剑职业可用。

## 已确认：刚才的实际故障

运行证据：`work/logs/20261012/local-server-193052-698.out.log`，角色18、主职业8192、等级85、目标`0xC00001B1`。

| 问题 | 实际日志与当前资料 | 处理状态 |
| --- | --- | --- |
| 迅影袭/枫落杀 debuff 有时成功，有时无反应 | 19:39:54、19:40:04等多次 `targeted skill aborted`：子效果52714槽1 `command-2078-consumer-unavailable`、槽4 `command-2087-consumer-unavailable`。根效果1084以60%概率触发52714，触发时未编译召唤分支使整个父技能事务拒绝；不触发时52701/52702新增包17501正常发布 | 本次修改通用NextID子命令的未编译能力预检，跳过整个未编译子效果并留下诊断，父技能已资格化伤害及debuff继续提交。影武者不会因此出现；运行副本尚未更新 |
| 血蚀刺不能用 | 19:40:34、19:41:06等拒绝52703：槽2 `attribute-formula-owner-unavailable`。当前2034参数P1=1、P2=1；第二桶不是零值。`combat.received-periodic-damage.*`此前标为无消费者，使整个根效果编译失败 | 本次接入2034 mask8到已有周期伤害攻击基值阶段，统一编译普通/精英/Boss/敌对玩家类别；不把mask8乘到普通攻击、技能总伤害、B5基础范围或HurtType16合计结果 |
| 刀风棘雨不能用 | 19:40:36、19:41:09拒绝52704，field24=0/1，原因 `current-skill-resource-selector-unavailable`。当前选择器是0，key2=52754、key3=52755，flags=`0x400000000`，属于蓄力半段/满段效果引用，不是“源”消耗 | 检查时当前源码 `TryQualifySkillResource` 已有该参数族资格分支；本次没有再加按技能ID放行。运行副本与当前源码的构建一致性及蓄力实际执行仍待核对，不能仅凭源码已有预检宣布已修复 |
| 忍法“源”未接入 | 当前52705/52706/52707选择器9，key0依次1/2/3；key1是52715/52716/52717，key3分别0/1/0。现有职业Hook仅有1/7/8，未建立手里剑能量恢复、消耗及分身受术入口 | 未接入；不能仅放开selector9、忽略能量或删除其分身参数 |
| 影武者切换没有效果 | 19:42:33、19:42:34收到未命名消息40595，12字节，归档为unknown。截图名称为“影武者-舞”；当前召唤公共链2078及2087也未接入 | 切换请求与该消息的因果关联仍需当前发包入口完整映射；消息未处理与召唤链缺失均已确认，本次未伪造切换成功 |

## 实现范围与候选边界

`CandidateCombatEffectRuntime`仅对 `CandidateEffectChildCommand` 的选中子效果，在任何子状态写入前检查编译资格。缺程序或有编译缺口时不执行任何该子效果宏，记录父技能、命令槽、子效果ID及原诊断。概率失败不生成缺口诊断。直接施放未编译根仍拒绝；已编译子效果发生资格未知、事务异常或图预算超限仍保持原失败/回滚约束，不吞异常。

诊断通过 `CandidateEffectBatchResult.DeferredChildDiagnostics` 保留，单次Apply也返回对应诊断；场景提交事件写入 `local targeted skill child deferred`。资产预约后的局部图重建也保留诊断。没有按52701、52702或52714建立成功例外，没有把召唤效果拆成“部分宏已成功”。

V15 NextID普通子效果接纳失败不传播给父命令是既有参考证据；把“缺编译能力”提前作为整个可选子分支不可执行处理，是本次明确的本地候选策略，不能称V15原生存在相同的C#编译缺口处理。未知参数及直接根继续拒绝。后续真正补齐召唤能力后，该子分支自动进入原完整事务流程。

2034第二桶复用 `PlayerConditionalCombatSnapshot` 的发布时编译：全局与攻击者类别独立桶，含已有Fury mask8来源一次；消费位置仍是 `CombatDamageCalculator.PeriodicAttackBasis`。血蚀刺正常受伤增加参数与周期攻击基值参数各有出口，保留原来源及叠层生命周期。无需新增数据库结构或运行资料副本。

## 当前Impact与V15证据

当前规范库只读查询：`work/runtime/sqlite/impact_client_18_0_1_58.db`。已保存source_tables、source_layouts、field_dictionary核对记录；字段继续使用已具名列，未确认新的字段语义或修改数据库。

- Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- PackageIndex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Spell SHA-256：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
- C_Enchant SHA-256：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。

本次Impact MCP13336与V15 MCP13338分别预检成功，并在各自端点核对模块完整输入哈希。新查询归档：`work/exports/shuriken-troubleshooting-20261012/`。

Impact已确认：`game.bin` VA `0x140427600`（RVA `0x427600`）把消息对象WORD+32写入玩家WORD+3220，并向ShurikenTacticWnd派发事件1179；`0x140A30870`（RVA `0xA30870`）处理1179更新能量图示，处理1178调整三个选择项；`0x140A310A0`（RVA `0xA310A0`）重建三个选择项。当前客户端存在独立WORD能量出口；8034通用职业资源处理器`0x14041DC20`没有8192分支，不能用 `CharacterResourcePackets.Fury`换掩码来发布“源”。能量消息当前NCID、1178通知与40595请求字段尚未闭合，保留待验证。

V15独立样本：ELF64 `ZoneServer` SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，imagebase `0x400000`。本次重新核对恢复入口 `0x9D2D00`，仍读取旧公式float+3204，不能硬编码旧槽对应的当前周期。既有[恢复状态机](../../research/v15/v15-profession-resource-reconstruction.md)确认+1、上限5、100ms tick与既有deadline续期；[施法资源链](../../research/v15/v15-cast-resource-interruption-reconstruction.md)确认selector9在OnCast检查、OnCastDown消费；[分身参数链](skill-generic-executor-field-map-20261010.md)确认key1效果、key2时长、key3来源选择。上述是V15业务参考，当前参数映射/协议仍需Impact证据。2034 mask3/mask8参考及既有消费位置见[减伤记录](player-skill-effects-fury-adaptation-b23-20261009.md)与[3001攻击项](effect-3001-attack-terms-20261011.md)。

## 验证与后续

- 必要增量编译0警告/0错误；5个修改生产文件 `server:reuse:check`通过。
- 补充 `EffectCommandFactoryTests`：可选召唤概率触发/未触发均保留父debuff、触发时精确诊断、直接未编译根仍拒绝。
- 更新 `PlayerConditionalAttributeFamilyTests`：mask8不影响普通伤害、只影响周期攻击基值、当前血蚀刺根可编译。
- 上述测试未执行，待集中测试。没有编译测试项目、运行回归/联测、访问PG业务数据、迁移、重启、部署或提交。
- 待实机：父技能伤害/debuff不再随60%召唤概率消失；血蚀刺实际效果与叠层；刀风棘雨短按/长按/半段/满段的构建与执行一致性。
- 待实现：玩家召唤物公共拥有者/模板/属性继承/容量/到期清理/协同攻击；selector9与3029整类能量命令；当前“源”恢复周期、独立能量消息、切换请求/应答及分身效果状态机。未接入项保持可定位诊断，不宣称整职业完成。
