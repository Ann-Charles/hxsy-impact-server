# 技能、战斗与Buff公共执行


## 职责与公共流程

Game拥有已学技能、装备/永久属性、资产/材料资格；Map拥有在线施法/CD、目标/距离、HP、临时Buff/职业资源和实时结算。普通无资产技能只在Map短提交；耗材、换装或任务道具联动走Game/Map固定提案与共同完成。Archive只保存固定结果，不计算随机伤害。

施法按当前类型、flags、宏图、职业资源和能力形成完整预检/执行计划，保留准备、出招、命中、周期、到期、移除等真实阶段。未知宏、条件/参数、目标/动作或资源不足须定位诊断，不能跳过某个效果伪成功或加技能ID白名单。

## 数值与贡献

Game由等级/点数、装备/强化/品质/套装、被动等来源生成永久视图；Map按当前Buff/控制/护盾与目标状态构造不可变攻防帧。公共伤害请求统一处理命中/暴击、元素/技能组、增减伤、护盾及HP实际变化，不在多个消费者重复随机、扣盾或扣血。临时/条件贡献按来源版本撤销，旧保存ACK不能覆盖当前状态。

当前字段布局与公式输入来自Impact；V15已读算法的常数、精度、上下限、时间单位及特殊条件注明候选。C_Spell字段确认数、宏入口数和职业定义数不等于全部技能可用率；未确认字段继续按字典和原文诊断。

## 动作、时序与原生发布

动作使用当前模型KFM登记与Motion真实切片，不把sequence index当动作ID。显式动作可独立资格化，动态默认家族、无hit/end与回退各有边界。C31053普攻与C59811目标技能不同，客户端输入不含可信伤害。S219、S8941、S45144与S53742各有消费语义，不拿飘字代替权威HP。

准备/保持/蓄力、松开/中断、范围/弹跳和多段均复用能力与阶段状态。太刀我流停顿仍有样本研究边界；手里剑、圣剑、御神鞭、星天球等既有修复不推定所有组合已验收。命运选定断线修复统一空施法间隔、selector34准备和资格拒绝，已发布构建的真实连续施法仍待复测。

## Buff、死亡与取消

Buff实例绑定来源、目标incarnation、周期/到期与贡献版本，移除/离场撤销准确来源。效果执行范围、观察缓存、恢复/过期发布和清场退休共用出口，不能留孤立计时器或因施法者离场无条件抹掉所有目标效果。AC生命周期对照中尚未实施的策略不写作本项目已实现。

死亡、技能终态、控制/移动打断与恢复分别在Map处理，相关资产提交由Game共同确认。当前只把实际支持子集的原生表现标清，附近复活不能代表所有复活方式完成。异常双方故障与真实UI按具体构建验收。

## 性能与验证

镰刀技能已核对当前资料与源码，详见[镰刀公共链与缺口](../history/implementation/combat/scythe-skill-integration-20261016.md)。主武根替换/75%继承、DOT、冰冻、次数盾与shape14地带已有公共入口；本批补关系模式7/8、友方召唤物治疗、1002公式即时HP、7005受击次数、1072指定类型亡灵攻击、有时限保持识别及当前bit27固定CD。六选三配置/多模板顺序、2074免死消费、耗材/主副武队伍互斥与重置清理仍有缺口；字段/宏入口不能当作职业完成，新增功能待集中测试，未部署。

百人混合战斗已执行限定主窗与精确资产/退休断言，但混合负载仍扩大无关角色延迟，公共计算/分配压力未解决。无关购买/保存不得阻挡实时战斗；真实耗材或版本依赖继续保序。后续验证以用户安排的战斗/移动混合场景为准，不以购买p95或编译宣告流畅。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [unified-attribute-producers-20261011](../history/implementation/combat/unified-attribute-producers-20261011.md)
- [unified-damage-modifier-completion-20261011](../history/implementation/combat/unified-damage-modifier-completion-20261011.md)
- [combat-priority-fixes-20261013](../history/implementation/combat/combat-priority-fixes-20261013.md)
- [five-service-skill-reserved-qualification-20261015](../history/implementation/services/five-service-skill-reserved-qualification-20261015.md)
- [five-service-mixed-combat-concentrated-test-20261015](../history/validation/five-service-mixed-combat-concentrated-test-20261015.md)
- [starball-cast-disconnect-20261016](../history/implementation/combat/starball-cast-disconnect-20261016.md)
- [whip-skill-integration-20261014](../history/implementation/combat/whip-skill-integration-20261014.md)
- [azerothcore-buff-lifecycle-comparison-20261014](../history/research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md)
