# 退休owned周期：准确时钟代次替代移动结束投影

[172实际](../history/validation/remaining-frost-trap-residual-172-20261019.md)在node170证明trap退出后首个6291 DOT与敌HP闭合，但6秒状态内没有后续周期。原件保留，不以修复源码或后续构建回填。本实现过程完成5个公共功能区修改与静态交叉审阅，没有自行构建、native、PG或服务操作；总负责人随后完成[180统一构建与部署](../history/deployments/remaining-professions-public-node180-20261019.md)。[182真实原件独立审计](../history/validation/remaining-frost-trap-residual-182-20261019.md)确认6次6291、HP合计−37746、原sourceKey457及状态撤销后尾窗无额外结果，有限通过。

## 已定位的公共原因

170的`SameResidualRecipient`把当前ExpiresAt与原捕获ExpiresAt精确相等当作没有刷新。当前`CandidateCombatEffectClock`的普通非FixedDeadline分支在Complete后，以实际执行now重新Calculate下一Due，再由Deadline返回Due+剩余budget；Runtime.Advance每个非final dispatch调用SetDeadline。因此一次正常迟到就会改变该投影值。第一次health commit仍能通过；下一Advance的Prune却误删原proof，之后EmitPeriodic遇已退休caster直接跳过。

这是现有时钟策略与新proof边界不一致，不是金额、原nativeSourceKey、owner lease或C_Enchant/C_Spell命名空间问题。本次不修改全局迟到、预算、final tick或catch-up算法，也不把旧地址/来源注释升级为当前官服计时公式。

## 最小实现

`Clock.Set`本来就对每次新建/刷新生成唯一Generation；Fork复制该不可变Schedule，TakeDue只改变Pending，Complete/Calculate沿用Generation。该已有身份恰好区分合法deadline平移与refresh/移除/同GUID再Set。

1. `CandidateCombatEffectClock`只新增internal只读ReadGeneration，不修改任何调度行为。
2. `CandidateEffectBatchProposal.PreparedClockGeneration`为internal/JsonIgnore getter，准确读取该proposal的detached Work.Owners.Clock。AbsorbDamage、ResolveHealthChange与BindStorageReservation三条adopt均携带新getter；Abort清空。预备不读取live clock，不重新Set或捕获后猜代次。
3. Runtime.CreateProposal填写该准确getter；EmitPeriodic传当前detached owner.Clock代次。对应partial只提供准确published owner的只读clock identity。
4. 原retirement提案预备阶段先要求完整有限负向PeriodicHealth资格，再捕获准确recipient代次；依旧只有实际原提案提交后、原退休出口前才登记。不存在的预备clock给出可定位诊断。
5. Current要求live generation匹配；发射还要求detached generation匹配。保留准确GUID、caster、AppliedAt、level、stack、完整source/raw pins、当前仍finite、原ownerlease/原sourcekey及源快照门。原expiry保留为provenance；仅不再把合法移动的结束投影当刷新依据。Refresh/RestoreWithoutOnce重新Set会换代，Remove/Clear使clock缺失，同GUID新Set也不能重用旧proof。

final tick仍在PublishWork前准备并核原live代次；提交清理clock后不能产生新tick。既有已提交journal的准确历史proof发布门未改，不要求已结束的clock仍存在，避免再次丢失末次结果。没有修改原Caster、伪造owner/alive、单技能/怪物白名单或样本数值回退。

## 源码、静态与待验

五文件路径与SHA固定于`work/tmp/remaining-retired-periodic-generation-172-public-files.json`及`remaining-retired-periodic-generation-172-source-stable.json`。UTF8、冲突、尾空白与定向diff检查通过；独立有限交叉审阅确认detached getter、三条adopt、Abort、live/detached双代次和原历史发布边界，没有发现实质阻断。既有未提交的FixedDeadline/transfer源码仍属之前来源，本批没有把它们重复记为新算法。

182已核准确trap退休/退出、原source key与incarnation、六条真实51208结果和敌HP闭合、完整有限状态结束及末次周期；首条在Map退休后但观察者S34024前约2.5ms，其余五条在S34024后，末条在状态撤销前约2.4ms。刷新/移除重建、owner退出/死亡、保护者分流、换源/复用GUID、迟到观察及整场景稳定性仍按实际覆盖分别记录，不因本次有限通过升级为全类全部场景验收。
