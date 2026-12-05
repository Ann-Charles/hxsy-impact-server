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

法书基础幽能链已接源码：selector2读当前行增量，达到50生成，阈值有当前TextIndex5812说明；溢出归零、三项满队淘汰最早项沿用V15候选。selector3由准确队尾临时授予隐藏技能，继承已登记解放控制等级进入公共Formula，成功OnCast只消费一项。资源属于Map现有incarnation效果Owner，队列revision防止过期请求消费新队尾，状态经独立S37227公共观察出口发布。1021吸魂复用实际命中回执和公共HP提案，只恢复施法者HP。基础候选要求恰好五个互异技能；当前极意五行同组同根，生成条件/权重未确认，按资料组记录明确缺口，不按记录数赋权。主手与已有极意状态仅确认属于增益条件。公共技能映射对非零原66拒绝漏掉附加根的部分执行，原66..68受体/阶段仍缺证据。临时等级、溢出及抽样为候选，功能/主副武/中断/跨图重登与实机待集中测试，未部署。当前协议见[法书幽能与队列](../protocols/book-void.18.0.1.58.md)，最新证据与受影响范围见[极意条件与权重续查](../history/implementation/combat/book-void-mastery-generation-20261016.md)。

## Buff、死亡与取消

Buff实例绑定来源、目标incarnation、周期/到期与贡献版本，移除/离场撤销准确来源。效果执行范围、观察缓存、恢复/过期发布和清场退休共用出口，不能留孤立计时器或因施法者离场无条件抹掉所有目标效果。AC生命周期对照中尚未实施的策略不写作本项目已实现。

死亡、技能终态、控制/移动打断与恢复分别在Map处理，相关资产提交由Game共同确认。当前只把实际支持子集的原生表现标清，附近复活不能代表所有复活方式完成。异常双方故障与真实UI按具体构建验收。

## 性能与验证

双刀的[公共链核对](../history/implementation/combat/dual-blade-public-chain-20261016.md)补完整原始状态类型ID、非消费被动类型门、3105施法者条件、2216持续伤害组修正和2095闪躲溢出上限，回血复用公共1002。当前客户端参数与旧说明冲突分别保留；高位类型匹配及V15阶段公式仍标候选。[额外技能与层数续查](../history/implementation/combat/dual-blade-linked-back-stack-20261016.md)已补瞬影杀51806→51816的公共命中额外链、背后位移/产气共同提案、背击候选结算及Reset旧ID层数条件视图，散华雪二层沿当前参数触发封技。[当前客户端背击续查](../history/research/impact/dual-blade-back-client-boundaries-20261016.md)已确认S8941的0x400/Field57=1到文本167“背击！”及普通数字橙色路径；暴击数字仍按黄色优先。[消费者续查](../history/research/impact/dual-blade-back-consumers-20261016.md)重新连接并核完整样本，排除client.ini设置及面板暴击换算误命中，确认一处×1.5是数字显示缩放而非伤害值；bit45强制背击映射与伤害1.5/截断仍候选，0x400尚未接入服务端结果出口。主武新增条款来源和印记消费/互斥仍缺。上一实现批次必要Game/Map编译与12文件静态检查通过；本次仅补证据/文档，最后派发绑定查询再次TCP超时10秒，未握手，已停止依赖IDA操作。测试均留集中阶段，未更新运行服务。

镰刀技能已核对当前资料与源码，详见[镰刀公共链与缺口](../history/implementation/combat/scythe-skill-integration-20261016.md)。主武根替换/75%继承、DOT、冰冻、次数盾与shape14地带已有公共入口；本批补关系模式7/8、友方召唤物治疗、1002公式即时HP、7005受击次数、1072指定类型亡灵攻击、有时限保持识别及当前bit27固定CD。后续[六选三与死亡保护补充](../history/implementation/combat/scythe-selection-death-protection-20261016.md)已接C40595资料驱动选择/永久快照、三个不同模板轮换与同组复召、三项候选出生效果/type204、主人3109条件、2052普攻间隔及2074统一HP消费/恢复/子效果；死魂复生与冥界庇护复用同一机制。狂魔之力原36耗材已确认复用现有CastItem共同完成/统一扣物链，[队伍增益互斥/副武重置清理](../history/implementation/combat/scythe-team-buff-lifecycle-20261016.md)已补按技能能力/准确施法来源撤销、旧受益者预约及真实Map清理提案与Game扣券共同完成，21条职业队伍资料共用；来源随离场撤销为本地候选策略，出生字段映射与模板等级仍保留候选边界；新增功能待集中测试，未部署。

百人混合战斗已执行限定主窗与精确资产/退休断言，但混合负载仍扩大无关角色延迟，公共计算/分配压力未解决。无关购买/保存不得阻挡实时战斗；真实耗材或版本依赖继续保序。后续验证以用户安排的战斗/移动混合场景为准，不以购买p95或编译宣告流畅。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [unified-attribute-producers-20261011](../history/implementation/combat/unified-attribute-producers-20261011.md)
- [法书幽能与虚空队列公共链](../history/implementation/combat/book-void-public-chain-20261016.md)
- [虚空的极意生成条件、权重与公共资格边界](../history/implementation/combat/book-void-mastery-generation-20261016.md)
- [unified-damage-modifier-completion-20261011](../history/implementation/combat/unified-damage-modifier-completion-20261011.md)
- [combat-priority-fixes-20261013](../history/implementation/combat/combat-priority-fixes-20261013.md)
- [five-service-skill-reserved-qualification-20261015](../history/implementation/services/five-service-skill-reserved-qualification-20261015.md)
- [five-service-mixed-combat-concentrated-test-20261015](../history/validation/five-service-mixed-combat-concentrated-test-20261015.md)
- [starball-cast-disconnect-20261016](../history/implementation/combat/starball-cast-disconnect-20261016.md)
- [whip-skill-integration-20261014](../history/implementation/combat/whip-skill-integration-20261014.md)
- [azerothcore-buff-lifecycle-comparison-20261014](../history/research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md)
