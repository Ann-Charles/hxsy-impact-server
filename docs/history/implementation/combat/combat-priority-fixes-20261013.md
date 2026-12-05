# 战斗计算重点漏算修复（2026-10-13）

本次按用户“解决重点问题”接续[技能覆盖审查](../../validation/combat-calculation-skill-coverage-review-20261013.md)，修复公共计算与生命提交链，不按职业或技能ID加例外。
生产实现已修改；增量编译与18文件复用检查通过。新增验证用例仅登记，**未编译测试项目、未运行回归、未部署、未实机验收**。

## 已接入的公共链

| 审查项 | 修改后的行为 | 实现位置（均在 src/server/Impact.Server） |
| --- | --- | --- |
| R1 玩家普攻目标漏算 | 请求携带目标快照；读取动态防御/闪躲、额外闪躲、抗暴率/抗暴伤、通用/类别承伤及物理减伤。资源提交前预检目标通道，避免扣耐久后才发现属性缺口。 | Domain/CombatDamageCalculator.cs、SharedScenePlayerOrdinaryCombat.cs |
| R2 技能漏算额外闪躲和物理减伤 | 玩家/怪物技能共用目标核心及2086额外闪躲；2059物理减伤仅在元素0生效。周期伤害攻击项也读取目标快照防御。 | Domain/CombatDamageCalculator.cs |
| R3 怪物健康效果被玩家资格挡住 | 已映射怪物可作为1003即时伤害与周期伤害来源、接受自身周期恢复；怪物到玩家伤害和自身恢复走现有准备/护盾/生命提交/死亡/通知链。怪物HP上限Buff变动同步MaxHp，降低上限只截断当前HP。 | Domain/SharedScenePeriodicHealth.cs、SharedSceneBuffAttributes.cs |
| R4 怪物攻击方Buff不参与计算 | 普攻、技能读取怪物最终攻击/暴击/暴伤/命中核心；技能选择来源元素、技能组与条件暴击通道，普攻选择物理增伤与条件暴击。怪物没有玩家武器同属性基线；元素Buff仍按已映射来源选取。 | Domain/CombatDamageCalculator.cs、SharedSceneAutomaticCombat.cs、SharedSceneMonsterSkills.cs |
| R5 Fury略过有Buff目标 | 移除“任何目标Buff都略过”，携带目标快照后按公共即时伤害入口计算；不完整状态、未知来源或台账不一致仍明确拒绝。 | Domain/SharedScenePlayerFury.cs |
| R6 基础率和暴伤边界 | 基础百分比接受有限负值和超过100的增幅；合成基础值及倍率下限为0，最终属性按既有范围约束。暴伤保留未封顶来源合计，面板单独限制100–300；战斗在条件/技能/目标抗暴伤叠加后限制100–300。 | Domain/PlayerAttributeBuildPlan.cs、PlayerBattleAttributeSnapshot.cs、StatPointAttributeContribution.cs、BiologyCombatAttributeCore.cs；Persistence/ClientData/ClientMainWeaponCatalog.cs |
| R7 直接物理技能分支和技能组 | 直接物理技能统一附加有序执行适配器，范围目标也使用公共目标资格；2215命中附加效果复用原EffectKeys时间点。补全旧分支技能组上下文，避免技能组暴击/增伤漏选。 | Hosting/ZoneSession.cs；Domain/SharedScenePlayerOrderedEffects.cs、SharedScenePlayerTargetSkill.cs |

## 计算和提交边界

- 唯一伤害入口仍为 `CombatDamageCalculator.Resolve`。属性汇总在来源更新/到期时完成；战斗不重新读装备、解析装备宏或重建属性工厂。
- 快照版本、有效期、缺口诊断、来源/目标选择标记继续校验；重复选择同一帧贡献会拒绝。已捕获的多段总值和随机结果继续复用；怪物普攻承伤仍按切片阶段读取，不在总值阶段重复施加减伤。
- 生物公共来源资格核对KnownEnchants、当前incarnation、效果运行时状态和属性贡献所有权。未知状态不能当作空Buff，Fury也不能以未知状态命中。
- 怪物技能附带立即伤害/恢复与主伤害在同一准备批次中计算最终HP；批次后发布最终当前HP，避免主伤害旧回执覆盖附带效果后的面板值。
- 组合生命提交只接已注册的内存生命权威；不能用独立持久化回调冒充跨角色数据库事务。单独周期批次保留已有单角色持久化权限边界。护盾、死亡奖励预接纳、防重与通知发送失败后的提交语义保持公共实现。
- 未扩展玩家互伤/PvP、怪物互伤或跨角色治疗资格；怪物自身恢复与攻击玩家已有明确关系。生物吸血的恢复所有权仍缺映射，保留诊断。

## 证据与候选政策

本次是源码缺口修复，没有新增IDA字段或算法证据；当前资料身份及原始静态统计见审查文档。
Impact .58资料/协议继续决定宏ID、参数、技能组和目标模板身份；V15已登记的命中、暴击、防御和元素阶段仍仅为当前实现的候选政策，不宣称完全复刻或已实机确认。
物理承伤最低倍率25%、暴伤100–300、最终基础值下限及面板范围沿用已登记策略。
生物没有玩家武器元素加成；对玩家同元素减伤缺少玩家属性身份出口时仍不启用该匹配。非零对目标元素增伤必须有生产者发布的上限，不能自行补默认常数。

## 检查结果与待集中测试

- 生产增量构建：`dotnet build src/server/Impact.Server --no-restore -p:HxsyBuildRoot=F:/AI/hxsy/work/build/combat-equipment-cache/ -v:quiet`，0警告/0错误。
- `server:reuse:check -- --files ...`：18个本次修改生产文件通过；未确认新字段，未执行资料库语义迁移。
- `tests/Impact.Server.Tests/CombatPriorityFixTests.cs` 已登记到测试入口，覆盖目标动态防御、通用/物理减伤方向与移除、2086闪躲、怪物攻击/元素增伤/移除、自身恢复、抗暴抵消、暴伤先汇总后封顶、基础率负值及大于100；**未编译或执行，待集中测试**。
- 场景待测：Boss自身HP上限/回血Buff及到期；怪物施法附带DOT/1003与主伤害的护盾、死亡和最终面板HP；Fury对带属性Buff目标；普通物理技能的2215命中附加效果、范围目标与多段EffectKeys；未知/外部效果台账拒绝和来源到期一致性；装备与Buff连续变动后的快照版本。

## 尚未解决

审查中的31条直接根能力缺口、46个未确认C_Spell字段没有因本次修改而消失。
R7中的地面领域/召唤等独立执行族仍需逐类补齐命中附加效果能力；R8副武器资格与主副手组合算法未完成当前映射。
技能61/62等非零暴击修正、未知范围/关联/特殊职业参数、非零目标韧性/穿透、玩家属性身份、觉醒与PvP条件继续列为缺口，不置0、不加ID白名单、不宣布所有职业技能可用。
