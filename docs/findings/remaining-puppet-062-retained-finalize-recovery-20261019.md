# 幻龙偶062固定安装故障、真实释放核查与公共恢复边界

原062批次、063只读审计、070b发布和071c恢复是独立事实。本文维护只读核对根负责人保存的公开原件，没有读取私有plan或token、重新查询PG、运行输入、编译或操作服务；新恢复不回填062。实际发布见[070b部署](../history/deployments/remaining-professions-public-node070-20261019.md)，新epoch真实释放见[070/071c恢复验证](../history/validation/remaining-puppet-expired-owner-recovery-070-20261019.md)。

## 原故障和063时点未决

原件为`work/logs/20261019/remaining-puppet-same-wing-left-062/`。2978入场由epoch4/v142推进为epoch5/v142；第三次真实请求52929经当前职业映射执行52941，目标`0xC000035B`，原生59811原帧`A3E9C1CE5B0300C00000`，发送于`2026-10-19T04:52:58.0692439Z`。该次记录没有Action、结果或HP，不能算成功或合法拒绝完成。

Map实例`ccdb9dd7-cb66-430e-b039-19087333165b`的stdout在本地12:52:58.0877823记录cast84的`additional-root-effect-proposal-unavailable`。stderr给出准确`character=2978; routeGeneration=13; message=59811; inputPrefix=26`及`Prepared Map skill failed its fixed Finalize: ResourceRejected`，栈为Costs.Install→reservation.Install→TryBegin。Gateway实例`ae7f21a6-82b6-4803-a2bc-52add4ab7f12`只记录connection39停止为IOException，没有保留该异常完整消息或原RPC编号。因此可以关联该输入的Map故障与随后连接中断，不能从Gateway一行独立证明具体RPC抛出点或编造original operation Guid。

Map随后记录presentation-lost；Game world connection13在12:53:02.6416186记录peer closed。062的cleanup-failure来自ClearWhipDummies.Gm读EOF，是后续清理失败，不能代替最初的Map固定安装故障。没有release-2978.json或complete原件。原C_Spell52941的87字段记录中orig36（必需施法物品）为空，且栈精确走Costs的无物品分支；本次没有经过该函数的StartCost或Game/Archive扣物路径。资源profile投影和cast/fault计数已经运行；主pending、cooldown、Started、主资源提交和伤害尚位于该附加根拒绝之后。不能因此撤销此前两次真实输入，或把整次连接写成没有发生任何业务。

保存的fleet062为五个running=true；Map和Gateway的ready=false、healthState=Degraded。Map pending3、retained23412字节、unresolved1；Gateway pending1、unresolved1。不能以进程存活写成五服务Ready。

063原件`work/logs/20261019/remaining-puppet-release-audit-063/release-audit-2978-epoch-5.json`真实exit1：两次读取均为epoch5/v143、OwnerPresent=true、lease1792385993133；OwnerAbsent=false、EpochMatch=true、ArchiveConfirmed=false、OwnerEpochStable=true、AssetVersionStable=true、Errors为空。因此截至该观察角色仍由旧5持有，没有真实Confirmed释放；不能清owner或补写回执。

## 公共边界缺口与后续源码

旧PreflightMapTargetSkill用resourceCommit抛私有完成异常，在真正资源接纳前退出；完整职业/附加根提案原本位于其后，导致可拒绝的领域图进入固定Install。SceneMapActionReservation.Install在调用安装前即置installed=true，未知安装不能改判Abort；无物品分支又只在调用栈保留reservation对象，旧根在异常后未得到正常Confirm/Abort。该规则保留，没有用catch把ResourceRejected变成功、没有重做已提交扣费、没有手动解锁旧根。

后续四个server文件将原附加根函数拆成共同的完整Prepare与原Commit，保留所有职业、目标owner、suppressed、完整Program、控制资格及分层诊断。Map先复用原几何、冷却、施法门和资源入口预检成功，再预备相同完整领域提案；已知领域拒绝因此发生在Install和成本提交前，走真实AbortBeforeCommit。预检自身异常也仅在尚未Install/尚未提交Game成本的区域Abort并保留异常。

首版源码错误地把detached Prepare视为没有RNG副作用：现Runtime.Draw在没有ReplayRandom时直接调用provider。该首版未构建或部署，已在根review后修正。现Map预检和真实安装按准确`(operation, runtime, caster)`复用CandidateEffectRandomReplay，先通过原几何门才允许抽样；同次安装重放原决定，随机域不匹配仍诊断。只在真实Abort/Confirm完成结算后清理该operation的重放；installed未知继续保留。legacy和无Map operation的延期prepared阶段保留原随机路径，不开启嵌套重放。没有把预检描述为完全不消耗随机源。

清单为`work/tmp/remaining-map-skill-preflight-public-files.json`，稳定SHA为`work/tmp/remaining-map-skill-preflight-source-stable.json`。四文件复用轻检及编码/冲突/diff轻检通过，随后随070b必要构建和完整发布；062原失败未重写。新epoch真实接纳/关闭已在071c恢复中成立，合法CastGate/距离拒绝不抽领域RNG、完整领域拒绝不遗留Map预约、同操作预检/安装决定一致及正常冷却/资源/技能结果仍需各自实际复测，恢复不能代替这些条件。

## 保留身份的恢复执行入口

`--retained-release-audit 2978 5`已由根构建运行，只读复用真实remaining journal、LoadExisting、ReadOwner、HasConfirmedArchiveRelease和二读稳定门；本批并未再次运行。泛化恢复另外新增独立partial，复用已有NewbieExpiredOwnerRecovery的ReadRecoveryOwner和正常Role/Archive接纳、关闭、WaitReleased流程，使用原remaining journal，不借用或改名newbie journal，不新增SQL、夹具或删除收尾。

总负责人已实际按以下公共顺序完成本次恢复：

1. 完成必要构建后，公共`services:dev:stop -- all`保存真实development-stop intent、原状态和未决证据，按准确PID/启动时间结束原进程并登记crash-retired；此步骤不要求旧5已Confirmed，也不产生它的Confirmed。
2. 在deploy/up之前设置`HXSY_RETAINED_RECOVERY_PLAN=<新的work私有json>`，调用`--prepare-retained-expired-owner-recovery 2978 5 <实际intent.json> <旧Map stderr.log>`。prepare核旧Game/Map的intent身份、准确退出、crash原件、原状态SHA和运行租约释放，再用原只读observer保存同一真实账号角色、旧token/epoch/Game/lease/完整checkpoint及原route13/prefix26；未知operation没有编造。plan含旧token，只留忽略的work，控制台和普通证据脱敏。
3. 公共部署并up后，以同一plan调用`--retained-expired-owner-recovery 2978 5`；可设置`HXSY_RETAINED_RECOVERY_EVIDENCE=<新的work目录>`。run重核不可变stop/failure哈希、原进程退出、旧完整owner未变与租约自然过期，再以原角色执行无GM、无战斗输入的admission-only接纳。要求Archive真实获取恰好epoch6、新Game/token和有效租约，再正常Close并核新6的OwnerAbsent与实际Confirmed。

Task入口为`server:retained-recovery:prepare`和`server:retained-recovery:run`，均要求显式HARNESS、CHARACTER、EPOCH，prepare另要求STOP_INTENT和ORIGINAL_FAILURE；不自动构建或启停。源码清单为`work/tmp/remaining-retained-recovery-source-stable.json`。harness071先因错误引用另一入口的局部Ready而构建失败；071b修后构建通过，但首次prepare因`$.Target.Kind`枚举字符串缺少公共converter失败、未生成plan。071c在恢复partial加入支持string/numeric的公共枚举转换器后，必要构建24.16秒、0警告/0错误，prepare成功；这些原失败文件保持原位，未降格身份比较门。

公开恢复目录`work/logs/20261019/remaining-puppet-owner-recovery-070/`实际记录：旧5/v143、旧Game70509100…、租约截止05:16:02.630 UTC；05:20:15.8097941 HTTP200 Ready后，同一角色真实接纳新6/v143，Game1e77737e…，随后正常关闭为新6/v145、OwnerPresent=false、lease0、saved/confirmed sequence2/2，Completed与NewEpochConfirmedRelease均true、GameplayInputs=0。私有plan未被本次文档审计读取，普通证据没有token。公开原件和部署派生详见上述两份history报告。

本次开发crash-retirement使旧运行实例实际退出，新6已取得真实终态；旧5仍没有被补写释放。旧route13/prefix26/技能root仍是crash-lost/unknown，不能回写为Abort、Complete或旧epoch Confirmed，也不证明旧内存HP全部保存。恢复不是Puppet技能或全场景稳定性验收；前两次输入、原失败、063审计及所有角色库存、进度和业务数据均保留。改前全文在`docs/history/snapshots/20261019/remaining-puppet-recovery-070/`。
