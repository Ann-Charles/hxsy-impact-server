# 魔枪真实003：灵魂消费与效果期限诊断

日期：2026-10-18。真实原件 `work/logs/20261018/six-lance-right60-003/`保留；独立逐hex/选择before-after与原件SHA在 `work/tmp/lance003-resource-clock-independent-audit.json`。这是一份原失败与源码修复记录，新源码尚未实际发布复测，不能记为真实消费或期限问题通过。

## selector27接纳但未消费

真实52957选择前为52917红3，接纳后仍红3且原绝对期限不变；52958前红2蓝1，接纳后仍红2蓝1。两个准确输入窗口的原hex没有52917/52918移除、减层或返还添加，因此没有“先正确消费再被实际事件返还”的证据。52957四本人根确已发布，证明7003公共修复的该子链开始执行，不能代替资源扣除。

根因在`CandidateLanceCast.PrepareLanceCast`：selector27对现有marker调用`Apply(..., stackDelta=-instance.Stack, duration=-1)`。-1是直接Once命令分支，不管理索引实例；纯marker没有Once，因而返回Accepted却未减层。附加根缺失的早退门已核对，不是本次原因。

修复复用`CandidateCombatEffectLifecycle.DiminishStack`与`Cleanup`，在原准确caster/level/容量、两marker组合和Expected状态资格后，以真实instance ID减尽现有层数并退休时钟、贡献及End。与附加根仍属于同一个detached proposal，资格或提交失败不消耗，不新增另一个资源出口、不重放主根、不按技能ID放行。真实返还若由后续合法事件产生，应有独立原始移除/返还与来源证据；本批不存在该证据。

## 52925静态来源过期后继续挡技能

目标3221226319的52925/120129在02:35:48.057发布TTL59，02:35:54.084移除，相隔6.027秒，符合自然六秒期限，没有提前dispel证据。随后52955、52958、52963、52971被`effect52925: source-basic-attribute-snapshot-unavailable`拒绝。该source诊断也由普通target资格复用，不能仅凭字样认作52925残留在本人。

`CurrentCombatBuffFrames`会独立隐藏`ExpiresAt<=elapsed`的实例，而生物属性factory也按ValidUntil撤来源。因此原生28356与属性过期不能单独证明Runtime已完成删除。实际`DueClockOwners`遍历所有已注册owner，没有AI0/47941筛选；但进入`PrepareClockAdvance`前的参与者注册/图发现失败曾静默continue，既可能留旧marker，也不一定形成ClockFault。多处ClockFault仅入有界队列，旧stdout未见字样同样不能证明无fault。

总负责人要求的最小算法排查只构造临时内存场景，未创建PG/schema/账号夹具，未启动服务或发协议。当前canonical47941无AI、20亿HP，实际52924→52925(level0)与120129，再于5.95秒加入52958；7秒后Runtime/Entry.Known/factory均正常移除旧两根、保留52958并资格通过，Faults为空。记录 `work/tmp/lance-expiry-readonly-repro-20261018.json`。**该最小链未复现真实失败，不能据此宣布真实根因、AI0问题或期限循环已确认。**后续主要复用真实保留角色与现场证据，不持续扩造场景。

## 公共边界修复与定位

`ClockRequiresParticipantDiscovery`只读取实际due时钟实例。全部程序完整无Gap且没有PeriodicHealth、PeriodicCommands、End或Shield后继时，仅删除已拥有的属性/控制生产者，不再依赖无关新参与者发现；detached proposal、准确owner、CAS、known/control基线、属性批次和提交门保持。任何未知程序、周期/End或护盾后继仍走原完整发现与执行资格，不把未知End当普通删除，也不删除资料中的来源来放宽技能资格。

前置失败与ClockFault新增去重`effect-clock-admission`：包含准确actor/incarnation、全部根及instance ID、实际期限/due、caster与预约根、控制、Runtime revision/fault状态；注册/known/control/新owner基线/图失败保留具体原因。同一owner同原因不逐tick刷屏，成功或离场后清除诊断状态。Ready健康仍不代表每个效果时钟正常。

本次5生产文件必要隔离MapHost构建0警告0错误、修改文件reuse5 PASS；目录 `work/build/lance-clock-admission-20261018/`，Core SHA256 `c148c95bd3e7ae9f6d2ca1c5721e5a70d0299e9dc1f392e33b70e28006c69c7c`。日志 `work/tmp/lance-clock-admission-20261018-{build,reuse}.log`。没有default build、服务启停、账号操作或实际协议复跑。总负责人统一更新后应以同真实序列核对：先精确灵魂消费，再辨合法返还；旧target根真实退出后新技能资格恢复；如仍拒绝，读取新准确clock诊断。静态改动不抹除003原失败。
