# 生物效果来源的期限与安装账资格（CUT12，2026-10-18）

C10 `boss-ab43460-cut10-001` 的B队第二轮确有角色2960效果钟故障，原Map stdout `work/logs/20261017/services/map/73f0d3479c1245aa8cad67aa37a2920d/stdout.log` 第48825行、bytes `[8115676,8117029)`，本地时间06:10:59.2027654。owner为 `2960/e925bc04443e4808894695417c8f323c`，错误是 `periodic-health-biology-effect-sources-unqualified`，正式根56175/56176的caster为 `C0000374/a1af74dc2df64ff498e5ad881106b7fe`。故障发生在Boss首个原生死亡之前约1.729秒，不属于Close或死后清理。全员释放、Ready/未决0与此owner效果钟故障分别记录；不得将本批改写成零ClockFault。

## 定位与公共改动

`BiologyCombatEffectsQualified`原来先验证当前生物核心、完整KnownEnchants、准确runtime注册/ClockFault和堆叠账，再要求runtime中每个basic实例的EffectId出现在 `factory.ReadSnapshot(now).Totals`。两个视图具有不同生命周期：ReadSnapshot只选择预编译期限帧，达到期限会排除旧值，却不Sweep真实source rows；runtime则按owner逐个推进，另一owner此刻准备周期HP时，来源owner的正式实例及安装账可能尚未Cleanup。这一公共时序能够使已安装的到期来源被误判成无来源。

现场临界前有Boss上的50435有限2034投影：06:10:53.x附近刷新、当前原持续6秒，与06:10:59.2027654接近。54055、42620等根亦保留在原日志中。原拒绝未记录内部失败分支和来源实例，因此“具体由50435临界触发”仍是相关推断，不能回填成已独占证实的根因；本轮纯值回归验证公共时间视图断口，真实C12复测负责收口实际故障。

改动保留原核心、完整KnownEnchants/精确堆叠、runtime ClockFault及原source/incarnation门。`PlayerAttributeFactory.OwnsSourceRows`只读取实际安装行，核actor/effect且拒绝diagnostic-only来源；`BuffAttributeContributionBridge.QualifiesCombatAttributeSource`核同owner/incarnation、Combat producer及instanceGuid。未到期实例仍须在当前frame有同一准确来源；已到期但未Cleanup实例只承认真实安装行，不把过期值重加到公式、不提前推进其它owner，也不据bridge旧通知列表代替实际sink。实际Cleanup或source删除后即不能借旧来源通过。

`SharedSceneMonsterSkills`改用此共同所有权证明；`SharedScenePeriodicHealth`只扩展原拒绝诊断，携带准确source GUID和具体资格分支。C11实际命中、Siphon预算/共同HP及其日志修复均保留。没有按Boss、技能或effect ID增加生产例外，没有修改随机、伤害、期限、归巢或显示资格。

## 最小回归与冻结

新增 `tests/Impact.Server.Tests/BiologyEffectSourceOwnershipTests.cs`，入口 `BiologyEffectSourceOwnershipTests.Run()`，建议总负责人登记 `--biology-effect-source-ownership-repro`。它只读当前规范50435已编译2034事件投影，使用factory、bridge和实例纯值；没有创建Scene、runtime owner、账号、PG/schema或数据库夹具。原B2 actor/incarnation仅作为明确的值层身份，不是新的真实actor登记。

用例检查期限前、正好deadline和之后：旧effective-only谓词在deadline为false，而ReadSnapshot后的正式行仍保留；准确来源证明可以通过。异instance、异incarnation、异producer、已移除sink和diagnostic-only源均须拒绝。它不证明整场玩法、概率、Boss恢复或实际原生DOT已通过。

4个修改生产文件的 `scripts/dev/check_server_reuse.py --files ...` 通过；修改文件diff-check通过。冻结清单及完整SHA见 `work/tmp/biology-source-ownership-cut12-checkpoint.json`。本处理者未build、run或操作服务/账号；由总负责人统一必要C12构建与定向回归，C11固定构建/原失败仍保留，当前不能写C11或C12已发布。

后续总负责人已完成[第十二次正常发布](../../deployments/ten-profession-native012-20261018.md)：整体9生产文件reuse、生产7.53秒0/0、tests009 6.07秒0/0，本用例和monster-siphon单repro均exit0；本用例原日志 `work/tmp/biology-source-cut12-wire009-repro.log` SHA256 `C62424303A08F42BC85841D0BF1964121EDCE9DF24A77CA99E6B830D06FE0A8D`。旧C10五服务forcedfalse正常排空，新C12五服务Ready/47依赖/四端口/Unresolved0，Archive Pending1保留。C11固定构建没有发布；这条后续发布事实不覆盖上一冻结时边界。当前源码、纯值和发布通过，实际Boss同序列故障复测仍待验。
