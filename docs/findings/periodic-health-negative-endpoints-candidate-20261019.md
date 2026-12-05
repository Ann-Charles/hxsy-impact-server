# 当前3001负端点的公共候选与源码修复（2026-10-19）

本批仅按当前Impact资料修正完整3001周期图的负端点资格与派生随机区间；不修改静态表，不翻转伤害/恢复方向，不为48795或职业加成功例外。源码已完成，尚未构建、测试、原生运行或部署；实际运行node023及此前批次结论不因本次新源码改变。

## 当前来源与整类原值

只读规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；Game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，PackageIndex SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。先核source_tables/source_layouts/field_dictionary，再按原client_key读取C_Enchant和C_Spell及中文说明。

| 来源 | SHA-256 |
| --- | --- |
| C_Enchant.ini（63列） | `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` |
| C_Spell.ini（87列） | `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` |
| T_Enchant_cn.ini（6列） | `24a608d6edfc000c0db238602b92dfeafb21c59a195cc3aeb999e74d7bdb32ee` |
| T_Spell_cn.ini（6列） | `f9c871696d13a0f423492182c60a1d2561ae198a8c1f23e68f1358f58dfcf011` |

当前3001共1850宏槽，按原signed P1/P2分类：

| 原端点形状 | 宏槽数 | 本批处理 |
| --- | ---: | --- |
| 两端为负且相等 | 1396 | 保留既有资格及计算 |
| 两端为负、P2<P1 | 42 | 仅完整Kind2、正周期、P3..P6全0取得新端点资格 |
| 负至零、数值升序 | 1 | 保留既有资格，不改写为新类别 |
| 两端为正且相等 | 406 | 保留既有资格及计算 |
| 两端为正、数值升序 | 1 | 保留既有资格及计算 |
| P1/P2均零、另有攻击项 | 4 | 保留原攻击项资格及计算 |

42条降序负端点全部P3..P6为0；原Kind2且正周期36条，Kind2但无正周期5条，Kind1/周期5另1条。后六条不因端点修复放行。48795..48798的 `(-100,-200)` 与37420/49288族、54127/54227的 `(-200,-400)`、59147族 `(-150,-200)` 等同形，故不能把问题当作48795单条坏数值。是否完整图和实际等级/层数最终合格仍由公共资格及溢出门决定，36不是36条已运行成功。

宏ID及参数布局按当前字典保留；C_Enchant原8/38的字典仍unverified。本报告按现Catalog候选映射讨论Kind与周期，没有将这些SQL列改称confirmed。既有B5公式、暴击、取整与期限算法的历史来源标签也不因本批改变或升级为官服事实；未新增V15分析。

## 两道检查的一致修复

`ClientEffectPeriodicGroupHandlers.DecodePeriodicHealth` 继续保留原始signed P1/P2，使用公共 `CandidatePeriodicHealthMath.CanOrderCandidateNegativeEndpoints` 资格：只接受Kind2、P1<0且P2<P1、P3/P4为0的新增端点类别；P5/P6为0、正周期、short整数范围以及完整图资格仍在原路径检查。未知mixed、正数降序、非Kind2降序、额外攻击项或无正周期不因本批通过。3023吸取和3024目标MaxHP独立分支保持原门。

Runtime沿原程序把signed端点传入Math，不在Catalog或Program中交换、取绝对值或覆盖它们。Math共用同一Kind/符号/攻击项规则，并排除目标MaxHP类别；先执行原有 `checked(short(rate*stack))`、公式缩放和取整，仅对取得资格的负端点排序这两个派生整数，随后使用原有包含两端的单次随机抽取。区间宽度short上限、溢出、攻击项区间和伤害/暴击路径仍保留；mixed在数学入口也明确拒绝。计算结果保持非正方向，不把DOT变成HOT，也不修改友方负周期的参与者门。

这是依据当前重复端点形状采用的显式本地候选。排序随机域不能证明官方随机分布、公式、概率、取整或所有层数都正确。

## 52321仍是独立来源冲突

C_Spell52321为target4/shape0/element7，攻击/公式系数141/141，当前中繁说明均为飞向友方治疗并给予护佑；其普通根却为48795。48795原Kind2/周期5，第二槽3001为 `(-100,-200,0,0,0,0)`，第一槽1081指向49797；当前48795说明为减爆伤/减被暴率，49797为闪躲+1%。端点区间可以有公共解释，治疗图和负周期根的资料矛盾仍没有由此消失。

`SharedScenePeriodicHealth.FriendlyPlayerHealthAction` 继续只允许正向Kind1友方恢复；本批没有放宽它，没有从元素7推导反转根的符号，也没有忽略48795或其子图。治疗系数、状态/子状态、负周期以及实际受体须分别核对，拒绝、伤害、恢复和仅状态不能合成“治疗功能通过”。

Road017战弓2974的原生登记快照没有52321；本次只读扫描当前2301/2304/2215/1082/1083宏参数也未找到其授予/替换引用。另见C_WeaponSkill原key6、mask原值32的原40列引用52321，但该列仍unverified，不能据此制造战弓授予。此扫描不是所有来源的穷尽证明，后续以真实入场的正值登记及当前完整合法来源为准；没有登记就保留未提交，不伪造技能或借用相邻技能覆盖。

## 源码清单与待集中验证

| 文件 | 修改区域 | 本批稳定SHA-256 |
| --- | --- | --- |
| src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientEffectPeriodicGroupHandlers.cs | DecodePeriodicHealth的3001端点资格 | `4354b8147d6cbfdc0db665eb0428205eb0b5bc335a6412a4e970c5e9a9de5fae` |
| src/server/Shared/Impact.Gameplay.Core/Domain/CandidatePeriodicHealthMath.cs | 共用候选资格、派生随机域与mixed拒绝 | `a24adc2efc6373117e09b1f1bede0dc3a95b7cb8212833a2f8ec786bfb52129a` |

轻量文件清单为 `work/tmp/remaining-periodic-negative-endpoints-public-files.json`。没有编辑Factory注册器、ClientEffectCommandHandlers、PlayerSkillExecutionAdapter、友方参与者或测试入口。仅修改文件空白/冲突轻检通过，未构建或运行测试，未写静态库或业务PG，未启动原生会话、启停服务或部署。

待集中验证应分开记录：当前完整来源的等值正/负与合法负至零不退化；降序负端点在实际B5/级别/层数下产生负HP并保持准确源/目标与表现值闭合；无周期、Kind1降序、mixed、额外项及溢出继续拒绝。真实Bow只用实际正值登记输入；52321缺少合法登记时不发伪输入。若后续具完整合法来源，分别观察单人/真正友方的顶层恢复、48795和49797状态、周期方向及有限退出，不能从本次解析修复宣布治疗成功。已有真实Owned且完整可执行的同形负端点宠物技能可另作敌方周期最小正例，但其结果不替代52321。所有真实身份按原Owner/Confirmed公共门保留。
