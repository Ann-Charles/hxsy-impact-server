# 冷回执在角色删除后的准确确认与自然来源收件人校验

日期：2026-10-17。范围：本轮四职业47941原生协议集中测试发现的退休未决；当前Impact五服务。未使用V15资料，未修改客户端或归属token。

## 已确认的运行原因

- 旧五服务批次Game实例`677e19a6-cf0e-4503-bd50-f1f9dd26b0b7`、Archive实例`c416970d-3936-41a0-be07-18002dac1ae0`。Axe角色2943的World在22:43:47.268关闭，测试在22:43:50.942完成fixture删除。
- 23:06:59.687采集的Game/Map队列最老年龄分别1392329/1392360毫秒，对应22:43:47.358/22:43:47.327，与2943关闭窗口重合。party2945到22:46:06才入场，日志中它的一次NaturalReward拒绝不是最早未决来源。
- Archive持续失败栈为`ArchiveFixedAssetExecutor.Cold:40 -> BusinessDatabase.RequireOwner:419 -> BusinessTransaction.LockCharacter:141`。当时Cold先要求当前角色行存在，再读取已提交操作回执；因此删除已释放的fixture角色后，原ReleaseOwner的Resolve/Confirm也无法访问其真实持久回执。
- 只读PG证据确认原`cold/ReleaseOwner`根`589e6b14-eee3-4ae7-b8ca-0e17a62cda4a`、hash`994380af86e6609c933a164ddacc38a5a41b54bb053704af76ea746afcdca3f9`、account5497/character2943/epoch1/version4/sequence4。外层状态Committed、结果Released、lease0，`confirmed_utc_ms=NULL`；原账号、角色、asset state及batch行已被fixture删除。此结论依赖真实原根回执，未把角色删除或owner NULL推定为保存成功。

运行原件在忽略目录：`work/tmp/four-profession-final-self-event-predeploy-fleet.json`、`work/tmp/four-profession-final-self-event-predeploy-causal-audit.json`、`work/tmp/four-profession-2943-pg-readonly.json`，及该fleet引用的Archive/Game/Map原日志。尝试只读managed stack时Diagnostics IPC返回UnauthorizedAccessException，未采得栈，未改变权限、制作进程dump或启停服务；原失败保留在`work/tmp/four-profession-retirement-game-managed-stacks.log`。

## 公共修复

`ArchiveFixedAssetExecutor.Cold`保持入口caller/producer、原根、payload hash校验及原根advisory事务锁；先读取并验证原durable receipt，再处理Resolve/Confirm/同根Execute重放。已提交回执不依赖角色的后续存在状态。找不到原根时Resolve/Confirm只返回NotStarted；只有fresh Execute才要求真实角色/账号归属、执行副作用并原子保存回执。同根换body、换producer、换角色仍被拒绝。

原生测试公共`WaitReleased`同时要求准确账号/角色仍存在、当前owner为空，且当前owner epoch的ReleaseOwner回执实际Confirmed；未建立asset state或epoch0的未获得归属角色按原边界处理。它不再把角色不存在、或仅owner NULL视为原释放回执已经确认。此入口只验证Archive释放确认，完整Map/route退休仍须真实运行未决计数和最终健康记录，不能混称。

主处理者在只读证明原durable release后，按准确fixture身份临时恢复原账号5497及角色2943两行元数据；未恢复asset state/batch、未写owner/token、未修改或制造回执。旧Archive随后自行将原根确认，`confirmed_utc_ms=1792250368014`、原结果压缩为Confirmed；原Game/Map/Gateway自行完成原退休链。`work/tmp/four-profession-final-retirement-restored-fleet.json`确认五服务全部Ready、Pending=0、UnresolvedOperations=0。

恢复前核对、准确两行写入及已确认后准确两行清理均有独立证据：`work/tmp/four-profession-2943-identity-{preview,apply,cleanup}-*.json`及对应apply/cleanup日志。apply与cleanup均exit0；cleanup再次确认原根真实Confirmed及旧服务零未决，最终账号/角色/asset state/batch仍为空。此举使原持久回执和真实运行任务继续闭环，没有用删除角色推定保存或通过异常重启遗弃未决。

随后旧五服务正常排空停服全部完成，五项停止记录均`stopped=true, forced=false`、未决为0，证据`work/tmp/four-profession-final-self-event-normal-down.log`。配置刷新、完整复制和启动均已完成，`final-self-event-deployed-{fleet,dependency-hashes,ports}.json`确认新五服务Ready/鉴权、对应构建与可比依赖一致、未决0。152057原生轮虽在独立的51811越距准备处失败，四个测试角色均已Confirmed释放并清理；同实例`final-self-event-party-failed-after-fleet.json`仍全Ready/未决0，未重启且未复现旧退出悬挂。后续完整战斗矩阵仍按主验证报告的实际终态，不据发布健康提前宣布整轮通过。

## 独立自然来源校验修复

Map原natural回执检查把common actor一律等同于最终killer，但MapNaturalEventSource真实产生“首刀A的普通奖励源 + 尾刀B的task-only源”，Game也已经分别计算这两种归属。这是独立公共校验错误，不能据此解释前述2943最早未决。

新增`MapNaturalCompletionQualification`以Map真实保留的recipient admission校验common actor、owner和scene incarnation。普通first-hit来源保留准确首刀角色，允许尾刀不同；task-only及无first-hit归属的fallback仍要求准确killer actor/token。没有按职业、技能或biology ID增加例外。

## 聚焦验证与边界

- `--archive-cold-receipt-retirement-repro`已执行exit0，证据`work/tmp/four-profession-final-retirement-cold-repro.log`。沿用现有开发PG fixture `rgb250bdb3ee35`，不建新schema。真实Load/Reserve/Release及回执提交后，证明owner NULL尚不满足清理观察；删除这份真实Released fixture后，同根Resolve结果精确一致、Confirm成功、旧Execute维持Confirmed；变body/合法新producer的同根重放拒绝；fresh root Resolve/Confirm为NotStarted，fresh Execute因角色不存在而拒绝。删除角色本身不被观察为释放确认；这份fixture已准确清理。
- `--map-natural-completion-repro`已执行exit0，证据`work/tmp/four-profession-final-retirement-natural-repro.log`。真实SharedScene与MapNaturalEventSource中A先伤1、B尾刀9，实际生成两份来源；A普通奖励和B task-only各自通过准确recipient admission，错误recipient/admission/scene/fallback killer拒绝。同人及无首刀fallback保持可用。该组为内存公共校验复现，不冒称整套奖励持久化或客户端表现验收。
- 源码冻结后主处理者统一完成production/test增量构建，均exit0、0警告0错误，证据`work/tmp/four-profession-final-retirement-production-build.log`与`work/tmp/four-profession-final-retirement-test-build.log`。修改的3个生产文件`server:reuse:check --files`通过，证据`work/tmp/four-profession-retirement-reuse-check.log`。新版本已发布并核对健康，必要原生整轮终态继续按主验证报告；新增最小组和退出健康不扩大为全部战斗玩法已经验收。

一次隔离输出目录的Archive `--no-restore`检查因该新目录没有`project.assets.json`立即失败（NETSDK1004，未产出构建），证据`work/tmp/four-profession-retirement-archive-build.log`；随后交由主处理者统一构建，没有额外restore或重复部署。
