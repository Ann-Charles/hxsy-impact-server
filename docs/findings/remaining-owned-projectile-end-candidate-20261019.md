# 拥有者普通投射攻击的无hit动作结束候选

2026-10-19，原源码节点补齐完整公共能力，node150当时未包含；后继160取得Catalog资格，170配合公共队列修复后，[174真实批](../history/validation/remaining-cannon-timed-vector-173-174-20261019.md)两后缀各2个实际动作，每次单个正伤害且HP独立闭合。173单自体输入缺hostile前置保持action-only，163资格通过但后缀未发射的旧失败保留。这里只通过当前准确owned图/单目标/有限两轮，不升为原生hit键、官服时钟或投射旅行/碰撞验收。

## 现有结构与最小映射

`ClientMonsterSkillCatalog`原本只接纳存在实际Motion hit键的AI动作。当前owned `SharedSceneOwnedSummons`按`SceneMonsterSkillAction.Hits`中的业务时刻调用公共`TryCommitBiologySkillSlice`，使用准确source/target incarnation、原受体选择、当前属性/RNG、共同效果提案与HP提交，并没有独立kind6投射飞行对象。本批复用该执行链，在严格限定的无hit类别中把**实际原动作End**映射成一次业务结算时刻；不为此新增飞行对象或伪造Motion hit键。

新`CandidateOwnedProjectileEndTiming`保存完整原时间轴、projectile原文、visual speed和候选来源；`SceneMonsterSkillAction.CandidateEndSettlement`标明`Hits`遗留业务时刻向量中这一项的真实性质。两个Catalog入口统一资格：interaction4 owned、71/87字段完整、kind6/target4/shape8、category2、mask0/flags0/selector0、正action、正有限range/extent、普通正伤害系数、无任何根/额外根/linked/蓄力/keeping/特殊控制；只允许列出的普通身份/文本/视觉/伤害输入非零，其它非空非零控制返回原列号诊断。

同时要求实际当前KFM模型链接与所选action存在、同model/action的当前Motion106来源、KEY_INFO声明恰好两键，实际键恰好`start@0`及一个正有限`end`，所有额外Motion事件参数为空或数值0。未知键、混合时序、非零事件参数、缺失/重复End、action/model缺口、其它kind/普通interaction5都不借此兜底。有真实hit的原路径及其时序、reaction、效果键不变。没有按技能、biology或action编号写例外。

预算是每动作一个结算项；现有每召唤物一个pending cast、准确目标身份、owner/source寿命、公共目标存活/范围门、原冷却和动作恢复继续约束执行。结算reaction0和`EffectKeys=false`是本地候选；图已证明无根，不能借false吞掉实际效果。shape8在现有owned消费者走单个准确主目标，本批不把原42扩成多击或多目标，保持原42未验证状态。视觉速度不当成服务器旅行或命中时间，也不额外加distance/speed延迟。

## 当前资料与整类审计

规范只读SQLite `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，先核`source_tables/source_layouts/field_dictionary`，按原`client_key`查询。C_Spell为87列V.16，SHA-256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；Motion19列/106，SHA-256 `48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。当前Impact输入全SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；没有新IDA或V15分析，也没有确认新字段语义或做物理迁移。

全6120条kind6中，完整plain图的当前来源族是52867/52869：action1001、target4、shape8、projectile原15=`s35931$50`、原17visual speed40、range50/extent3、原42单项6、原46 target visual repeat20、攻击/公式系数各85、原60为10、原87为3，所有根和额外控制为空。**原43为空；20并不在原43。**这里列出的两项是全库形状审计结果，不是实现中的ID白名单。原42仍为unverified raw vector；本候选仅接受单个正整型原值，不裁定其用途，不生成六次伤害。

39000及39897当前AI10019可引用该族；其实际模型m345的KFM SHA-256 `d87794b743f40ab0b074aeb24f72b1594a85a64425cfed93f5c8af6cf60067d6`，action1001实际链接`M345_battle01.kf`。Motion `DB13674`声明两键，`DB49613 start@0`、`DB49614 end@1.333328`，没有hit。资料确认的是原值/布局与实际静态模型动作；从End安排一次伤害结算仍是本地S端调度候选，不是官服时钟或客户端实际命中行为确证。

完整审计导出 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/owned-projectile-end-current-134.json`，SHA-256 `6b6c8eb44bf857511ad785dced0f7789fa1cd4c1dfc92ed9f70bfc760a3df09b`；脚本`work/tmp/audit-owned-projectile-end-134.py`。含全部字典、来源/布局、整类完整原87字段、KFM及Motion原件；导出仅作证据，不是运行时平行数据源。

## 交付与待验

三个产品源码：新`Domain/CandidateOwnedProjectileEndTiming.cs`，`Domain/SceneMonsterSkillProfile.cs`的typed元数据，以及`Persistence/ClientData/ClientMonsterSkillCatalog.cs`的两个无hit入口和一次资格日志。没有修改Runtime、WorldEffects、Program、召唤三文件冻结组、测试、业务库或服务。

原源码冻结清单`work/tmp/remaining-owned-projectile-end-source-stable.json`；selected3+database轻检日志`work/tmp/remaining-owned-projectile-end-reuse-134.log`。源码阶段当时未编译/部署/实打；后继node160/170与173/174实际结果分别见有限报告，不回填旧阶段。

174已从合法52101选敌→52110父输入生成当前39000，核S47988及52867/52869各两次S8941真实source/target与独立HP闭合，分离主人装备42620和其它伤害；接收墙钟约1.505—1.509秒不冒称精确SceneEnd1.333328。两批未捕获pet Remove，−2召唤根及120874/400t主人buff分别记录，准确父撤源后不再结算仍待验。手里剑其它相同AI来源、换目标/死亡/换incarnation、受体预留失败、未知混合图和其它普通NPC/源神没有由本次覆盖通过；物理旅行、碰撞、原生视觉、多目标/六击与官方时钟均未验。
