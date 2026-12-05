# 普通玩家命中后关联飞行：太刀080修复节点

080实际52879被`linked-directional-projectile-generator-unqualified`拒绝，原件在 `work/logs/20261019/remaining-tachi-all-left-080/`，原070b Map line714。问题不是缺投射资源或动作，而是旧方向分支只接kind18的提前辅助发射族。只将Kind门放宽会让普通命中族也提前发射，并裁掉父技能的辅助伤害键，因此本批另建完整typed命中阶段能力；已随node100/harness101构建发布，并由104取得单目标有限结果，原080失败不回填。

## 当前资料与完整动作

本批只读当前f6ca规范库，先核原source/layout/dictionary，再按原client_key读C_Spell、C_Enchant及当前KFM动作元数据/Motion；未使用V15或新增IDA分析。源/game/index身份沿用当前18.0.1.58，完整原值和模型身份见 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/tachi-linked-impact-projectile-080-source.json`；不复制KFM二进制payload为并行资料。

全库original53指向shape1的父共8条：3条kind6/NPC继续原诊断；2条kind18保留原提前方向发射；3条kind2玩家父52877/52878/52879共享child52880，原链接上限分别1/2/3。当前说明按命中目标数量发出有限飞燕斩，该当前类别不按样本ID放行。

| 项 | 当前原值/资格 |
| --- | --- |
| 三条kind2父 | selector7、mask1024、target4/shape0、action2103、group52402；明确当前子链接 |
| child52880 | kind2、selector0、mask0、target4/shape1、action−1，group52402；不补造武器mask |
| child几何/表现 | 原15 `s15721`，原17速度40，range27、extent3，原43=4；无additional/嵌套链接/特殊资源控制 |
| child伤害/根 | 当前风属性1、非零120系数，root52880/概率100/100t；根为3107(50883)及2050(3)的完整条件/属性图 |
| 四body动作 | char/b、g、l、s.kfm均有已解析action2103、各自`*_shoot93.kf`，完整动作来源hash保留 |
| 四body Motion | 每个KEY_INFO声明13项，KEY_Table恰13项；`_hit1`约0.27s、`_hit2`约0.55s、精确`hit`约0.67333s；唯一end约1.66666s，反应值均原0 |

当前Timing Catalog保留三条hit-like伤害键，只有精确`hit`为效果键。旧kind18分支从最早辅助键提前发子波并只保留父effect键伤害；新普通kind2不能复用该调度假设。080已走过当前动作/timing资格并到达Linked门，修复仍要求实际profile完整，不以四body静态表直接伪造profile或动作时间。

## 本次公共候选

新`CandidateLinkedImpactProjectile.Read`核当前父kind2/target4/shape0、正动作及武器mask，子kind2/target4/shape1/action−1/selector0、同当前Spell/Formula来源与非零同group。child武器mask可为原0或完整同父mask；raw旗标只接受当前有限已列形状，未知旗标继续拒绝，不为位值臆测全局语义。

子需非空投射资源、有限正速度/范围/宽度、普通0–6伤害及非零系数、非空不重复有限根（当前概率100），无额外准备/形态/物品、special80..83、附加根/嵌套图等控制。父profile需完整HitOffsets/EffectKeys/CutPresentations、有限单调动作键及唯一末端effect键；全部子根和Once/End/event/periodic后代先走现有完整图资格。原43保留为视觉布局资料，不映射为服务器伤害间隔。

`ScenePlayerLinkedSkillProfile.ImpactProjectile`与旧`DirectionalAttack`分开。新族保留父全部三条伤害键，仅在准确已提交、非Miss的effect hit后，按真实命中目标排序及原MaximumTriggers建立有限子波；没有把3直接当固定三次伤害，也不会在父Miss时预发子波。一次子波一个新child CastId，保留父SkillOrigin；不重做资源/冷却。普通父仍沿原公共准备、资源、冷却与提交门。

每波复用现有S47988 action−1方向表现及公共line-flight：以当前施法者位置指向真实命中位置，重合时用真实面对方向；按原视觉速度扫至原范围，以既有完整矩形宽度、body、线性障碍、准确lease/目标incarnation、死亡/退休/预留门执行共同HP/Buff/C_Spell结果。同波每个准确目标只支付一次，独立波可各自命中，这是明确本地战斗候选，不是当前客户端证明的官服伤害算法。子mask0保持原值，父来源/共同group仍由已有来源修正消费者处理。

## 冻结、检查与待测

4文件清单 `work/tmp/remaining-tachi-impact-projectile-files-080.json`，包含新Domain capability、新Scene impact partial，以及Linked adapter/profile两个局部区域。未改orbit、DamageOnce、held、协议/PG或测试runner。首次冻结的4文件`server:reuse:check` PASS、`git diff --check` exit0，原日志 `remaining-tachi-impact-projectile-{reuse,diff}-080.log`；当时未执行编译/测试/native/启停，后续node100发布与104实际结果另记。

最小新批应在新构建发布后，用保留太刀2975的当前真实正登记52879、左分支、单技能筛选、观察至少5000ms。核父完整三键/实际HP，child52880独立CastId/S47988、真实飞行后结果、root条件合法通过或抑制及HP分账，旧周期/他源分列。现driver固定一只敌方目标，因此该最小批只应期待一个实际命中中心/一波，不能据`$3$0`要求固定3波或宣称1/2/3目标上限通过。

后续多目标1/2/3上限、Miss不发、不同方向/远近、障碍、source死亡/退休及目标incarnation替换分别待集中测试；旧kind18提前发射路径也只复用原记录，不因本节点宣布重新回归。080原拒绝不回填；当前源码已在node100发布并取得下述有限正例，未列反例仍待验。

## node100与104真实有限结果

[104](../history/validation/remaining-bow-tachi-public-fixes-102-104-20261019.md)复用真实太刀2975左分支/登记88，父52879/cast9全部三条各13036保留（合39108），独立52880/cast10真实31885，与两条敌HP合−70993闭合。Map真实记committed-parent-effect-hit、speed40/range27/width3和victims1/distance4.587；45-byte S47988源2975、animation−1、有限端点完整。准确source480的目标52880初见98t，但6秒窗未覆盖100t状态完整自然撤除。仅一目标/一波，未证明最大3波、父全Miss不发、其它方向/障碍/退场/换incarnation或GUI。epoch11/v191正常Confirmed，原080失败保持原结论。
