# 209后受控治疗：D完整候选分类和tests公共门

本次只读使用现有编译后的h221，Core220 SHA-256 `48F056BBD140E2B9616ADB67880E3CBB54127CE4EDD17361BF06EC4BAAE7D1E2`、harness SHA-256 `BAC7A423E0A62B8BC88C1BB1028A1A38E7C2FBD51C2F6A205AB2244CED70049D`。直接构造当前只读ClientResourceCatalog/ClientSkillCatalog/CurrentSkillEffectCatalog及私有BossRecoveryGraphs，实际调用HasPositiveHealth和IsControlledFriendlyRecovery；不创建Role、不启动测试runner、不发原生包、不访问PG/共享journal、不构建或操作服务。旧h199/Core190只读快照另保留`work/tmp/controlled-recovery-catalog-209-pre221.json`，新编译结果没有覆盖其来源。

当前规范库为packageindex绑定的`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，当前客户端SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、资源索引SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_Spell V.16/87列 SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；C_Enchant V.3/63列 SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。先核来源/布局/字典后按原client key读取，未使用库自增id或另立运行数据源。

## 当前D全部恢复形状及实际登记

范围涵盖D四职业所有kind2/18、element7、target1/3/4当前定义共11种；其中包含没有独立原生正值登记的触发/选择行，不能混为已学。另核D共同已学62005/62006/62009；62029当前element空，不属于恢复形状。比较例52882属于火炮32，不是D角色技能。实际登记取保留原件208的S4480/轮转，未在本次登录角色查询或改变技能。

| 技能 | mask | 原生登记角色=正值（0为未登记） | 正玩家HP /实际新准入 | 拒因或能力依据 |
| --- | --- | --- | --- | --- |
| 52403 斩击魂 | 1024 | 2975=88 | false /false | 无正HP路径；完整图有Forms/Grudge与End清理，不能将状态转换当治疗。 |
| 52408 刀语 | 1024 | 2975=88 | false /false | 纯属性2082，无正HP。 |
| 52708 五行灵阵 | 8192 | 2976=88 | false /false | 纯属性2082/2085，无正HP。 |
| 52710 影沼 | 8192 | 2976=0 | false /false | 未正值登记；影沼周期selector5/friend0敌向子图及52714召唤，不是治疗。 |
| 52714 召唤影武者 | 8192 | 2976=0 | false /false | 未独立正值登记；召唤39813/宠属性及生命周期/End图，不是治疗。 |
| 52720 影沼 | 8192 | 2976=88 | false /false | 当前正值登记影沼；周期selector5/friend0、52714召唤及额外根120832，非纯友方治疗。 |
| 52914 回天指弹 | 32768 | 2977=88 | true /true | 当前正值登记88；顶层element7系数18/18正HP，120144条件/1082→120497仅纯属性，完整图无Gaps/事件/召唤/敌向命令。 |
| 52917 摇滚音浪 | 32768 | 2977=88 | false /false | 纯属性2042/2096，无正HP；不将摇滚音浪Buff当治疗。 |
| 52920 魔境音域 | 32768 | 2977=0 | false /false | 未独立正值登记；120151条件/End与120486→TriggeredSpell53186，非立即正HP且未来触发不准入。 |
| 52935 天龙祝福 | 65536 | 2978=90 | false /false | 纯属性2051/2082，无正HP。 |
| 52938 天龙˙解印 | 65536 | 2978=90 | false /false | 解印/属性/移除/表现及End子图，无当前立即正HP。 |
| 52882 机工组装 | 32 | 非D | true /false | 火炮比较例，不属于D；51217周期正HP，但根TriggeredSpell52116混合能力，整图拒绝，不能用治疗部分放行召唤。 |
| 62005 跳跃 | 0 | 2975=1；2976=1；2977=1；2978=1 | false /false | 共同已学跳跃；无正HP。 |
| 62006 二段跳 | 0 | 2975=1；2976=1；2977=1；2978=1 | false /false | 共同已学二段跳；无正HP。 |
| 62009 追击 | 0 | 2975=1；2976=1；2977=1；2978=1 | false /false | 共同已学追击；无正HP。 |

**新编译门实际只准入52914回天指弹，归属2977撼魂弦mask32768，原生已学88。**不是“改完但D仍没有候选”。52914顶层element7友方正恢复来自当前18/18映射；根120144含3107条件、1082子图120497，后者只有2142属性与2039/2085基础属性，Gaps/DirectGaps为空，没有召唤、敌向、未知事件或额外原66根。完整命令图确认有能力，不证明此时资源充足/真CD就绪/治疗对象在范围内或实际恢复量；这些仍由新场公共入口和原帧验收。旧084/085曾见self+6108有限恢复，见[原报告](../history/validation/remaining-string-all-084-085-20261019.md)，不能拿该旧自疗量替代当前D队友治疗。

52882根虽完整且51217有6%周期HP，原根的CandidateEffectTriggeredSpellCommand52116为混合召唤/战斗能力，实际新门返回false，保留整个候选拒绝。没有只摘其治疗部分，也没有按52882或52914添加源码分支。其余10种D行及共同3种均无正玩家HP，不把Buff、变身、解印、影武者或动作当恢复。

## tests修改及命令边界

修改仅三处tests：Healing沿用药物优先，在控制期允许Sustain角色参与候选，但每候选须完整友方正HP门；Observations仅将BossRecoveryGraphs改partial并暴露同Catalog私有lookup；新增ControlledRecovery负责资格。普通轮转、生产算法、Task/Program无本修改。所有实际登记/资源/真冷却/活人HP/目标、beforeSend复核、原phase及总预算、玩家/原宠贡献门不放宽。冻结manifest为`work/tmp/remaining-boss-controlled-friendly-recovery-source-209-stable.json`，三文件UTF8/冲突标记/定向diff检查通过；h221构建结果由主执行部署记录单列。

允许当前完整图的正FormulaHealth/PeriodicHealth/ResolvedHealth，纯属性/条件/表现，且只沿已证明友方/self/party/owned的Child、Conditional、TargetChild与具名Remove遍历Once、PeriodicCommands、End。移除的End也检查。拒绝负HP/伤害/多段/吸血、召唤、触发/强制敌法、宠攻击、场地/未知area、敌方/双方/未知选择；未来Event/SpellHits、未展开原66第二根、授予/交换技能、实体形态/位移/控制/转移及保护延迟子图均拒绝；未知新命令、缺失图、循环或超过128节点也拒绝，不默认为安全。纯属性Start等只在公共编译Gaps/DirectGaps均空时接受。此为保守测试战术资格，不是生产能力缺失裁定或官方算法。

只读快照保留每个当前typed Program与全具名引用，分类派生列出每候选的全部Program IDs、命令通道、End/移除/保护/事件边界及循环/缺口；触发回调不执行，其存在就拒绝该候选。实际新helper对无正HP候选会早拒，不能把false称作它运行了全图；全图清单由独立只读审阅提供。

## 新场验收边界

209原h199确无职业恢复请求且2978死亡，见[209原失败](../history/validation/cde-boss-D-45903-death-209-20261019.md)。本次不回填它；下一场必须在同保留配装新Boss/owner/原宠代次下，用真实52914请求/资源/冷却、准确目标的正HP和来源证据核治疗，并继续原多人受击/阶段/存活/预算/原宠贡献与全部Map诊断门。本只读节点当时没有真实控制期队友治疗，D45903尚未通过，未宣布完整职业/源神/公式/稳定性验收。

原只读快照`work/tmp/controlled-recovery-catalog-209.json` SHA-256 `d9ff6844ed42ec9fd2ef62436763ef0b5dc3841875c890845fa7af2068569ef6`；分类派生`work/tmp/controlled-recovery-D-classification-209.json` SHA-256 `8b6acc8e0654e060df72c82f4e4af5e444810c5873c7fc5edbb9904c2f9fcadf`，保留console与208登记原件hash。无账号/角色/库存删除或数据修正。

后续[225–227原生收口](../history/validation/cde-boss-D-final-batch-225-227-20261019.md)已独立记录真实队友请求/动作/产音与本人正HP，仍保留source0/混合恢复来源边界；该后续不回填本次只读资格节点为当时已实战。用户要求本批后停止，后续从[总停点](../history/validation/remaining-professions-pause-checkpoint-20261019.md)下次继续。
