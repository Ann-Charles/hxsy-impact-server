# 036 星天球释放的负持续时间子图拒绝

2026-10-19，只读定位与候选设计；本记录未修改服务端、PG、测试代码或运行进程。原失败与保留账号数据继续保留。

## 实际故障与确定的源码路径

node034、原 harness024，保留角色 2980、技能 53319。`work/logs/20261019/remaining-starball-release-left-036/` 有一次 accepted、一次动作、零 Buff；Map `work/logs/20261019/services/map/0b7d8fdcf59f4a149550b66c94141cd9/stdout.log` 在 11:46:38.3346269+08 明确拒绝 `self-effect-buff-publication-rejected: A past-due finite addition needs its separately mapped native duration branch`，随后同一次施法报 `self-skill-effect-commit-rejected`。因此动作接纳不等于效果提交。角色以 Confirmed epoch6/v169 释放。

C_Spell 53319 的主根为 53319、基础持续时间 20t，额外根 11133/150t。此次 1 点命运的主时长乘数为 1。即使主根时长合法为正，也不能改变以下子宏的原始负值：

| 来源 | 普通 Once 子宏 | 原始子持续时间 | 子或祖先 End 清理 |
| --- | --- | --- | --- |
| 53319 | 1082 → 122613、122627、122628 | 各 -3 | End7002 → 122614/1t |
| 122613 | slot4 1082 → 122667，P4=1 | -3 | 本身无 End，由 53319 的 122614 清理 |
| 122667 | 1082 → 122668、122669 | 各 -3 | 本身无 End，由 122614 清理；两子有各自条件 |
| 122627 | 1082 → 122508 | -3 | 本身无 End；2069 为四次 8% 盾，无 break/expire 子 |
| 122508 | 无普通子 | 已由父传入 -3 | End7002 → 122614/1t |

122614 的三个 1823 宏清理集合分别为 `[53311,122613,122614,122508]`、`[53319,122627,122628]`、`[122667,122668,122669]`。它覆盖本图普通子来源，但这是按效果 ID 的既有显式移除语义，不能改称新的通用精确父子依赖账本。122628、122668、122669 需要的来源条件未满足时可以 suppress；无条件的 122613/122667、122627/122508 已足以产生错误。

`ClientEffectCommandHandlers.DecodeChildEffect` 把 1082 P3 与 7020 P6 保留为命令 `DurationTenths`；`CandidateCombatEffectRuntime.ExecuteOnce` 再原样送入 Apply。`ResolveEffectDuration` 遇到所有负数直接返回。Lifecycle 仅将 -1 交给直接命令分支、-2 作为永久，其余负值按 `now + duration*100ms` 建实例；Clock 也保留该负预算。因此 -3 可以在同一场景切点立即形成 `deadline=now−300ms` 的 Added，再被公共 Buff 预发布拒绝。它不需要场景时钟二次推进，也不依赖 JIT、墙钟延迟或新的未部署诊断值。

`PrepareBatchCore` 使用 PrepareOperationTime；主自体提案由 PlannedSelfEffects 传入当次 `elapsed`，TryCommitPlayerSelfSkillEffects 以 `advanceActors:false` 提交。静态路径支持负子持续时间这一根因，原运行日志尚未包含新加的 effect/instance/deadline 详情，故不指定“首个实际报错实例”的 GUID 或推测其运行时间。

11133 缺少 11128 时有条件 suppress；它不必参与上述主图错误。其 End3036/3037 终端当前未因此次动作得到提交或验收。

## 当前整类原值

规范只读库 `impact_client_18_0_1_58_idx_f6ca849d0efe.db`，C_Spell V.16/87 列、C_Enchant V.3/63 列，来源与布局沿当前字典核对。此次统计当前子宏的持续时间参数：

- -3 共 83 个宏槽、50 个来源效果：1082 为 81 槽，7020 为 2 槽；全部是普通槽，不是原 EventMacroSlots。
- 81 个 1082 中，P4 空值 67 槽、P4=1 的 swap 14 槽。14 槽全指向 122667；只有实参 caster==target 时保持同 owner，真实队友受益者场景可能跨 owner。
- 52 个槽的直接父有 7002 End，其余需要祖先清理或另外的来源限定，不能声称每个直接父都自带 End。
- 子 flags 包括 32、4128、4192、96、4160、0；不能用单个 0x20 bit 替代完整资格，也未确认该 bit 的新业务语义。
- 两个 7020 是当前 120723/120757 的模式子图。其 End 分别走 120725/120759，显式清理全部五个条件子；左还清 120745，右还清 120728/120917。因此同样的负时长问题也可能阻断随后真实模式子技能登记。
- 当前 C_Spell 主持续时间的负值只有 -2，共 1888 行；未发现主根 -3。当前其他子宏负值统计仅 -2；不能把它们并入 -3 新策略。

原件：`work/exports/18.0.1.58_21b311448cd9/starball-past-due-036-20261019/current-negative-child-durations.json`，SHA-256 `f74b231a4abc29d1987463b84530975a32a78813b788cdbc2ebb08ebaa6d5013`；细分普通/事件槽、P4、End、子 flags 与原说明：同目录 `minus-three-shapes.json`，SHA-256 `f06127776d6f62741d9322a7b3c8ac66eabf1cea42592c0325a15d4c717d339c`。

## 公共 typed 候选与边界

建议保留命令原值 -3，新增显式“受准确有限父来源约束”的生命周期资格。最低范围先限实际同 owner、父实例为当前执行帧中的准确 GUID/来源、父有正有限 expiry、当前完整父/祖先 End 图明确清理该子，并保持当前 C_Enchant 来源与完整命令诊断。资格不足返回定位诊断；不把 -3 全局改成 -2、0 或正数，不改变普通 1823 的删源含义。

在公共 child 调用点解析该 typed 资格，继承父已完成主时长/命运点/宏修正后的剩余有效期，避免对子再乘命运点或再次添加 2100 延长。原始 raw 值与候选映射分别记录，不能升级字段字典为 confirmed。当前这些宏都是普通 Once，递归通常共用同一个场景 now；通用实现仍应限制最终绝对 deadline 不晚于父，避免未来非整 t 切点的向上取整延寿。

Runtime 目前没有可直接复用的通用准确父→子依赖账本：SkillOrigins、PeriodicSpells 记录施法上下文；TransientEffectScopes 是显式范围快照；ExecutedSpells.ParentInstance 只是追踪；OwnedSummon SourceInstanceId 及终态防线属于召唤物。7003 的 InheritFiniteParentLifetime 仅继承数值，不提供父提前撤销依赖。

如果推进通用“来源存活约束”，需要独立记录 `(parentOwner/incarnation,parentInstanceGuid) → (childOwner/incarnation,childInstanceGuid)`，随 Owner fork、proposal/rebase 比较、移除/到期/死亡/退休共同处理。父在 Once 中暂时 detached 是正常执行阶段，应以执行帧中的准确父和最终提案存活性判断，不能因临时离开 Snapshot 误拒绝。仅复制 TTL 无法表示父提前退出；跨 owner 的 14 个 swap 槽不能靠同 owner 方案顺带宣布支持。

下一步最小复现应仍只输入 53319，保留 036 原失败；核主与子正有限 Buff、准确 source、主期限和 End 清理，随后再分别核模式父正登记。3036/3037、完整队友增益、后续真实攻击触发和 Boss 验收均需各自证据。本次仅提供设计，不执行修补或验证。

## 后续同批源码补丁：准确场景依赖与到期支付组

以上只读设计及 036 原失败保留。后续经总负责人安排，根节点先实现完整 End 资格、有限自体 `-3` 继承与提案守卫；此次在同批补齐了已识别的撤源缺口，尚未编译或运行该补丁。

仅有 End 原值证明还不保证未来撤源：公共 NoBuff 计数会拒绝 Kind1 清理包装，而普通 NextID 忽略该拒绝。新增 Owner 内 `childGUID → InheritedChildLifetimeScope` 的准确依赖，只存在于本次场景内；Owner.Fork、SameOwner、已有提案/健康派生复制与 rebase 都携带它。不存在 PG 表、持久化或跨重登恢复依赖。

`ApplyChild` 在成功新增后登记准确 child GUID、同 owner/incarnation、原 root GUID/效果、已解析的期限和完整清理集合；明确 refresh 仅允许更新同一个 source GUID 的绑定。不同 source、既有未绑定实例被刷新后要求认领、持久实例、环形依赖均拒绝，不能静默改源或认领旧 Buff。旧 child 在同 GUID 父延长后可保留原短期限；若仍存 child 晚于父当前新期限，整提案拒绝，不静默延寿或缩时。

`Cleanup` 处理任何 source GUID 时，先经相同 Cleanup 入口移除其准确 child GUID，并删除被移除 child 自身的依赖；贡献、盾、时钟、动作控制、正常 End 和通知继续走公共路径。递归 End 已清理的 sibling 不会再次移除或重放 transition。普通 1823 本身仍按原规则删指定效果 ID，新依赖入口不会把它改成只删某快照。

中央守卫核本次 WrittenOwners 的全部既有依赖及新增绑定，验证真实源/子实例、caster、有限期限和非持久资格；未参与本次事务的其它 owner 到期钟不会阻塞无关业务。CreateProposal、rebase、standalone Apply/Advance/RemoveIds 均复用该守卫。

同期限还存在 GUID 排序造成的潜在再入：如果先执行 122508 的 End → 122614，后者移除 53319，父 End 又会请求同一个尚 detached 的 122614。新增依赖组时钟候选后，对本 owner 的 `TakeDue(now)` 只调用一次并保存其原始 dispatch 集；某个准确 anchor 或其 bound child 到期、且该 anchor 确实已到期时，先对同 source GUID 下真正 due、generation 仍 current 的每个周期 child 各执行一次原 EmitPeriodic，再先 Expired 清理准确父，由依赖 cascade 撤子并执行正常父 End。没有制造 tick、补跑延迟次数或二次 TakeDue，未属于该组的实例保持原逐条顺序。

已支付的 child dispatch 只在其真实 generation 仍 current 时 Complete；其中 Final 实例先保留精确对象。若支付期间实际移除/刷新 anchor，旧 anchor generation 失效，不强制撤销新来源；已支付且未被真实移除或刷新过的 Final 实例继续走一次正常 Cleanup(Expired)，防止留下已无时钟的过期状态。Self refresh 导致 Complete=false 的 child 保留新 generation。未支付项回原逐条路径，已支付项因已 settle 不会再次支付。这些均为场景内候选顺序，尚未验证真实时钟结果。

本批仍要求 anchor 的 PeriodTenths 为 0，完整纯 End 资格保持；直接父和 child 可以有当前已映射的周期。53319 主图及源核炮两种模式的相关图无周期；当前另外四条周期边 53310→122610、53318→122610/122624/122625 均为 period10t，已纳入上述“应付周期→准确父 End→子撤除”处理。122610 自身的 Once→122667 也沿同一个祖先 scope，不能因直接父有周期误拒。周期 anchor、跨 owner 与未取得准确 source 的负持续时间仍拒绝，不能扩大为一般依赖拓扑时钟支持。

改动文件仅 `CandidateCombatEffectRuntime.cs` 与 `CandidateCombatEffectRuntime.InheritedChildLifetime.cs`，清单 `work/tmp/remaining-inherited-child-dependencies-files.json`。修改文件 reuse 与 diff 轻量检查通过；未执行构建、原生输入、PG 操作或服务启停。待测包括 53319 首次真实提交、同期限正常撤除、NoBuff 下提前撤父、53310/53318 的真实周期和末次支付、支付中准确 source refresh/remove 的 generation 分支、同 source 延长/缩短与明确 metadata 重叠拒绝。跨 owner、周期 anchor、持久来源、图形客户端与多机制 Boss 均未扩大验收。

## 045 首周期失败后的固定绝对期限补丁

node040/harness041 的真实 045 原件保留于 `work/logs/20261019/remaining-starball-periodic-right-045/`。53318 接纳一次、动作一次、六根 source482 的 Buff 成功加入，首帧 239t；请求后 476.679ms 的本人 HP +2883 是初始恢复。Map 12:24:15.663 的首周期明确报 `effect-clock-admission ... inherited-child-final-source-or-lifetime-unavailable/effect122610/source53318`、`faulted=True`。不能用初始恢复、随后自然撤除或协议侧零失败帧把周期结果判为通过。runner 由总负责人核为 Closed/exit0，真实角色 Confirmed epoch9/v180、无 owner，账号与数据保留。

静态根因是旧通用 Clock 在每次 Complete 后按实际 `now+period` 续排，只从有限预算扣除名义 period；其 `Deadline=Due+Budget` 因场景切点迟到而整体滑动。受限子首次真实周期后，Effects.SetDeadline 会把子 expiry 移到准确祖先固定期限之后，中央依赖守卫因此正确拒绝。该根因不要求 JIT 或墙钟推断，也不能通过放宽守卫、只截短显示期限或伪造周期成功解决。

本次仅在公共 Clock 增加可选的 FixedDeadline；Runtime 只对已经通过完整 -3 资格的实际子实例，在初次/真实 refresh 的 Set 传入已解析的准确父绝对期限。Set 核原持续时间为正、期限未来且差值精确等于整 0.1 秒持续时间。Schedule、Fork 和 SameSchedule 均携带它；Clock.Deadline 始终返回该固定值。续排取 `min(now+period, fixedDeadline)`，最后不足一个整周期时调度一次实际末次支付；TakeDue 在实际 now 跨过固定边界时将该唯一 dispatch 标为 Final，仍然不补跑迟到次数、不伪造 dispatch。Complete 保留 generation 门，实际刷新/移除使旧 dispatch 失效；已达固定期限则撤钟，不再续排。

准确祖先的 period0 资格、原完整 End 清理、场景内 registry、最终期限守卫及同期限依赖组“应付周期 → 准确父 End → 子撤除”的顺序均保留。无 FixedDeadline 的普通有限/永久时钟走原分支，不用当前候选改写历史来源标签；未增加跨 owner、周期 anchor、持久依赖或客户端协议结论。

本补丁源码仅 `CandidateCombatEffectClock.cs` 与 Runtime 的 Clock.Set 调用一处；冻结清单为 `work/tmp/remaining-inherited-child-fixed-clock-files.json`。两文件 reuse 与 diff 轻量检查通过，未由本子任务构建、运行测试、操作 PG 或启停服务；该源码不属于运行 node040。下一独立复测需覆盖 53318 真实中间周期、固定期限前后最后一次付款、父子准确撤除、尾窗不再付款/重加及无同类 fault；NoBuff 早撤、实际 refresh/remove generation 分支和长延迟跨界仍须各自证据，045 不回填。
