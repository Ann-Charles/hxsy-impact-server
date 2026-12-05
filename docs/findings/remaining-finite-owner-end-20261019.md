# 当前附加根的有限 owner End 图候选（2026-10-19）

## 原故障与来源

真实保留角色2980在`remaining-starball-left-030`和`remaining-starball-right-031`中分别实际发送六个已登记的释放输入，均在附加根11133的`original66..68-recipient-or-stage-unqualified`处拒绝。基础与部分专精攻击另有实际HP变化，不能用这些攻击替代释放验收。

来源为Impact18.0.1.58，Game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。原C_Spell附加列66..68保留原文；C_Enchant11133含条件、法术组与属性贡献及有限End子节点，11134含3037/3036配对终端。原件位于`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/starball-additional-family-current-030b.json`；资源终端的完整静态分类另见[3036/3037实施说明](starball-resource-terminal-20261019.md)。

## 公共映射

`PlayerSkillExecutionAdapter.TryQualifyAdditionalRoots`增加整图资格：附加根有正有限时长，普通owner属性/条件/子图全部通过原公共校验，所有End都是概率100、原施法者、己方、有限正时长的目标模式6或13子节点；每个终端必须通过`CandidateStarballResourceCapabilities.IsFiniteOwnerTerminal`完整资格，且不能直接递归回父节点。没有按技能或效果ID放行。

资格检查只对普通属性图使用去除End的只读视图；运行仍提交原完整程序，End没有从执行图中删除。条件不成立沿用公共Suppress成为无操作，不能因此拒绝主根；终端、职业、来源和有限生命周期仍由公共运行时校验。未知End形状继续返回定位诊断。

这只是原值、说明和已有能力组成的本地映射候选，不证明官方原66..68阶段或官服算法。资格检查成功也不表示实际产生资源恢复；必须在真实条件、准确来源及实际终端到期的条件下另行验证。

## 验收边界

本资格已随[node034](../history/deployments/remaining-professions-public-node034-20261019.md)构建及发布。真实036的53319已越过原11133资格门，但主图的`-3`子期限在发布前被算成过去期限，导致有动作、无已提交Buff；不能记为主释放通过，也不能记3036/3037资源终端通过。独立原件、正常Confirmed及后续候选见[036–038审计](../history/validation/remaining-starball-source-cannon-native-036-038-20261019.md)和[子期限定位](starball-past-due-child-lifetime-036-20261019.md)。

待用保留真实账号复测主释放、条件不成立、条件成立后有限End恢复、重置与点数要求、重复输入及来源消失边界。030/031和036原失败证据保留，不改写为修复后通过。
