# 组队宠物关系包装保留原施法来源 2026-10-18

## 实际问题与证据

四职业47941原生批次 `four-profession-party-152957` 中，镰刀本人52513根成功，三宠出生和52511保护也有原件，但52513窗口没有三宠的53742/219正恢复。因此该批不能宣布宠物治疗通过。此前144351合法Road52512场景的三宠恢复仍是独立正例，不能覆盖这条组队序列。

在用户改为“不同账号、真实持久数据、后续不用夹具”之前，已取得的最小内存复现使用当前右60/no50727、实际52503三宠及52504→52506完整保持→52508→52511→52513公共链。单人恢复三宠各16977；两人和四人均实际缺血、type204条件满足，却没有恢复。三宠施法前实际 `CurrentHp/MaxHp` 为206833/279225、206833/320591、206833/248200；不是仅用出生包差额推断。type204来自各宠永久52568，3101的 `RequirePresent=true`，并非要求类型不存在。效果与技能fault均为空。

原件保留在忽略目录：

- `work/tmp/four-profession-scythe-party-shield-multiplayer-failure-before.json`：完整单人/两人/四人实际HP、属性最大HP、条件、来源和恢复记录。
- `work/tmp/four-profession-final-scythe-party-shield-observer-qualified-repro.log`：对应已结束的运行原件。
- 更早的registration、timing、condition-observer副本和构建错误原样保留；这些夹具/观察器错误不计为生产故障。

用户最新约束生效后停止新增和运行夹具场景，已有代码与原件不删除。后续验收由不同持久账号/角色的真实原生协议执行，不以重跑本复现替代。

## 当前资料与根因

当前规范库 `impact_client_18_0_1_58_idx_f6ca849d0efe.db` 的C_Enchant SHA为 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。只读普查结果保留在 `work/tmp/four-profession-scythe-mode8-current-census.json`。

52513（原行16623）的1081把51324回送原施法者，同时交换当前caster/target。51324（原行16064）的原38为1，7001模式8因此编译到 `PeriodicCommands`，并非Once。组队每位接收者都刷新原施法者身上的同一包装实例，原生命周期会更新实例caster；最后一个队友覆盖该caster。随后模式8按这个队友的准确owner lease选择宠物，队友没有宠物就得到空集合。单人实例caster仍为自己，所以能治疗。51325（原行16065）仍经真实3101/type204和1002公共HP链，没有被条件拒绝的证据。

全库七个模式8来源中，51324、51326、52585都是Kind1、正周期、全部宏为7001/mode8的纯定时关系包装，父链均通过1081回到原施法者。50727、52552、52589、120624使用7004即时关系链。此次以完整编译能力分类处理前三类，不更改后四类和模式8的一般选择规则；没有技能/职业/效果ID分支。

## 公共修复与边界

`CandidateEffectSkillOrigin` 增加进程内、可空的 `CastOwner`，保存ActorId及incarnation。只有通过 `RootAdmission` 的真实spell根首次绑定它；子效果、事件投影和后续交换不能覆盖已绑定身份。沿现有每实例 `SkillOrigins` 归属保存、刷新、周期和End，不新建独立状态桶或持久来源。

1081等普通子命令仍先执行既有参与者交换。只有子目标准确等于原 `CastOwner`，且子程序完整无Gap、Kind1、正周期、无事件槽、所有宏都编译为7001/mode8周期命令时，该纯关系包装以原施法者注册。其后宠物选择、恢复来源、周期来源离场门及清理都复用原路径，避免无关队友接管原施法者的宠物链。其他1081图、模式8选择器、伤害/治疗条件、预约等待和随机回放保持原有机制。

这是根据当前Impact原值、同类完整图和已取得行为证据制定的本地来源映射，不声称官服算法或已确认新协议。未知原值不升级为confirmed。没有新增V15研究或参考。没有合格原根或缺失origin的直接效果/导入旧状态保留现有路径，不推造来源；持久化、断线和重连恢复不在本次源码结论内。

## 检查与验收状态

两个生产文件的 `server:reuse:check --files` 已通过；最初uv缓存/TEMP权限错误保留，改用进程级work缓存与临时路径后通过。后续生产增量构建实际0警告/0错误，原件为 `work/tmp/four-profession-persistent-relay-production-build.log`。本批同时包含有序切片预约等待修复。原五服务全部正常排空并停止，五份终态均 `forced=false`；configure、完整构建及依赖复制、start实际exit0，原件为同前缀的 `normal-down.log`、`configure.log`、`copy.log`、`start.log`。新实例认证健康、47项运行依赖哈希与6545–6548端口核对通过，详见 `four-profession-persistent-relay-deployed-{fleet,dependency-hashes,ports}.json` 和 `-verify.log`。

真实持久准备阶段已通过，原件目录为 `work/logs/20261018/four-profession-persistent-preparation/`。四个独立账号5526–5529分别保留角色2958–2961，职业依次为131072、1、2048、4；均85级、右支等级60。setup如实记录 `ActualSelectedBranch=-1`，后续由原生请求切换。准备记录包含四把主武及各职业材料200份的真实补给提交，不将发放数量冒充任意后续时点的剩余库存。setup-only没有战斗收据，退场记录 `Closed/Released/Retained=true`；账号、角色、物品和本地凭据均保留。

## 真实持久原生验收

真实持久批次 `work/logs/20261018/four-profession-persistent-party-001/` 已取得修复后的组队三宠恢复正例，整轮仍失败。角色2960先真实施放52511并独立验证三宠120625，再通过当前已学52503重新召唤三只新actor；旧宠与保护来源不混入本次准备。由于出生后仍观察到最大HP属性Buff生命周期，harness没有把出生差额直接当施法前缺血，而由队友2958经正常选人退场、Confirmed释放、返图和移动恢复可见性；镰刀及三宠全程留在Map。队友新的S36124确认同一组三宠当前HP/Max与准确owner2960，随后原生52513已接纳、无失败或取消，本人52513根SourceKey465。

| 实际宠物actor / template | 施法前HP / 当前MaxHp | 当前type204来源 | 施法后HP | 正S53742与施法者S219恢复量 |
| --- | --- | --- | --- | --- |
| 3221226320 / 38807 | 210621 / 284338 | 永久52566，SourceKey488，原行16649 | 231229 | 20608 |
| 3221226321 / 38808 | 210621 / 326463 | 永久52567，SourceKey489，原行16650 | 229322 | 18701 |
| 3221226322 / 38809 | 210621 / 252745 | 永久52568，SourceKey490，原行16651 | 231236 | 20615 |

三宠type204按当前Catalog冲突组及51325条件判定均满足；新S36124最大HP已知、无待解释的maximum变化，整个恢复窗actor/owner/队友本地可见性代连续，全部HP账相符。原始准备、队友刷新及旧断言结果分别保留在 `scythe-healing-fresh-summons.json`、`scythe-healing-peer-refresh.json`、`scythe-52513-three-pet-healing.json`；各账号完整原包仍在 `frames.json`。三条S219只由施法者2960收到，source均为0、flags为0x8200、animation为FFFF，恢复量与队友2958的三条正S53742逐宠等额。S219本身不携带施法者或cast身份，也不再次修改HP。

001的原harness错误地只从刷新队友2958的视图要求S219，故其JSON仍如实保留 `Qualified=true / Passed=false`，三宠 `ContinuousActor/ExactHpAccounting=true` 但 `Complete=false`。发送链实际为 `ZoneSceneRuntime` 的效果事件 `item.Source==observerLease` 门，再调用 `EffectDamagePackets.CommittedHealth` 输出源视图的S53742及S219；其他观察者只收最终HP同步。不能要求队友收到仅发给效果来源的恢复展示，也不能拿队友本地generation筛施法者视图。

修正后的harness在实际52513发送前分别捕捉队友当前最大HP基线及施法者三宠视图，从施法者同窗、其各自连续generation的S53742/S219一对一配对，同时保留队友正HP多重集相符、两侧前后HP一致、各自HP账、type204及本人准确根等严格门。测试项目增量编译0警告/0错误，原件 `work/tmp/four-profession-persistent-recovery-view-test-build.log`；本次没有修改生产或重新运行夹具。该修正的真实整轮003仍待执行，不能把人工核对001的恢复正例写成修正后整轮通过。

001最终26个收据，`complete=false / Closed=true / Released=true / Retained=true`；四个独立账号5526–5529及角色2958–2961、物品与凭据全部保留。原driver日志、异常栈、失败JSON及 `retained-roster.json` 保留，不删除或改写为成功。后续002启动未进入战斗的独立问题由[四职业集中记录](../../validation/four-profession-party-protocol-20261017.md)追溯，不改变本节三宠实际恢复结论；完整并发、负例及整轮终态仍待后续真实批次。
