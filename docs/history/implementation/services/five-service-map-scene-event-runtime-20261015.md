# 五服务 Map 事件图运行入口（2026-10-15）

本记录为本批源码状态，不表示部署或实机验收。整体跨图、Game 角色规划及验证结果由本批整合记录维护。只复用既有 Impact 资料 Catalog、场景算法与共同操作，不新增按任务、地图、物品 ID 的成功例外。

## 统一来源与推进

- `MapRuntime.GameSceneEvents.cs` 统一任务 MC、道具和 Buff 产生的图、网关触发、怪物生命周期产生的角色图以及跨图到达图。原生 Gateway 输入、后台生产与图推进共用角色 `BusinessTurn` 及现有 Game/Map 共同入口；等待远端不占场景门闩。
- `MapSceneEventMessages.cs` 只传固定来源、游标、待执行事件的绝对 UTC 截止、顺序号、Map 条件事实及已准备效果轨迹。Graph、场景对象、委托和真正的预约留在 Map。普通角色长期结果继续内存接受和异步存档，不逐动作等待 PG，也不保存在线 HP。
- 公共 `MapSceneEventProgression` 逐分支判定、逐动作推进，保持原 `SceneEventExecutor` 的分支顺序、AND 条件和动作顺序；每步必须有真实共同完成才更新游标，未知结果保留原根与固定轨迹。当前事件启用状态只在该回调首次分派时判断，图内部关闭自身事件不会错误中断已接纳的后续动作。
- 延迟子事件按实际触发动作时间排队，相同截止按单调顺序执行；不递归补跑过期祖先。重入恢复原游标和绝对截止。跨图动作是明确的 `RetiredByTransfer` 终态，取消旧场景尚未分派回调，不声称这些动作已执行；其他源图在真实退休时记录 `SceneRetired`。
- 屏幕消息、黑幕和过场由 Map 共同结果组发布；装备、持久 Buff 投影、任务谓词和位置提案归 Game；Buff 实例和生成器归 Map。施加 Buff 复用原 `PrepareMapSelfItemEffectBatch`、通知、属性和效果安装算法，事件来源不误用“禁止使用道具”资格。移除效果继续公共 Buff 删除入口。

## 预约及生产原子性

- `SharedSceneMapEventSteps.cs` 只预约当前实际读取或写入的事件键、生成器键与真实受影响怪物 incarnation；纯表现动作不预约整个事件 ID 或全场景。生成器计数涉及对应生成器实际演员。相关冲突重试原未接纳来源，无关角色和生成器继续推进。
- 事件/生成器全局状态没有演员 before-image，因此延迟到双方完成后的 release 才一次发布；生成器自然推进、寿命、巡逻、生命周期脚本在相同真实键冲突时延期，保留待执行回调。无跨进程锁、数据库回调或单例全服锁。
- `SharedSceneMapEventProduction.cs` 给真实生产分配一次 SourceId、场景来源顺序和生产者 incarnation。父共同操作尚未双方完成时，子来源停在其因果缓存；只有父 release 成功后才允许领取。新生产共同操作只在真实双方完成后消费原始队列前缀，Abort 不消费。
- 生产队列与执行窗口分开。Game 可以接受尚未进入 Map 执行窗口的固定根；来源固定回显和共同角色提案才是接纳依据，不要求全部立即派发。后台来源摄入与已到期图交替，已知拒绝按本角色版本变化或一秒截止重试，避免每 Tick 重发及饿死已有图。
- Game 发来的窗口是权威快照，release 先移除已放弃、重接或退休的旧来源，再安装新窗口，清除对应延期记录。真正的已接纳未知操作不会被换根。退休关闭新后台工作，只等待本角色正在执行的来源及真实相关因果操作；未消费来源全量随 typed 最终快照交给 Game，异图来源保留到相应图，当前图记录明确退休结果。
- 冷目录、效果闭包和目的场景资格在真实场景预约检查外预热；目的地规范 map/area、landing、instance、arrival graph、任务生成器以及原始捕获时间都核对，不凭请求坐标猜落点。

## 待集中测试

本模块未执行功能、并发、协议模拟、PG 结构应用、部署或实机测试。必要生产编译与修改文件检查由本批整合执行并记录。

1. 同根丢回包、同来源重传、Prepare/Finalize/Release 期间断连，不能重复扣物、换装、触发子图或发送两份表现组。
2. 多分支、空动作分支、事件启停、生成器计数/暂停/恢复/清理/动作、零延迟及延迟子图，检查顺序与旧公共算法一致。
3. 同一事件内先加 Buff 后判断 Buff、先换装后判断等级/任务，正常禁用道具状态不误拒任务 Buff；Buff 过期、移除与在线 HP 不产生独立同步存储。
4. 两角色读取/修改相同实际事件或生成器的冲突，仅真实参与者等待；纯表现图及不同生成器不互相阻塞，生成器寿命与清理/AOI/Buff owner 正确退休。
5. 网关进入、保持、离开重入，父伤害未完成时的怪物死亡/Buff 子图，以及来源队列拥塞，校验无提前消费、无每 Tick 重复产生。
6. 超过执行窗口的来源摄入、到期图与持续生产公平推进；正常拒绝后补装备、复活、角色状态变化能重试，未知决定保留根不自动重放。
7. 放弃重接可重复任务，旧 QuestKey 的不同 SourceIdentity 不串用历史游标；窗口替换及时清理旧 Map 调度记录。
8. 跨图最终动作取消其余未分派回调并记录原因；同图位置移动、显式同图重新入场、跨实例、任务实例、网关到达链都验证目的地来源和新 actor generation。
9. 原连接退休遇到并行自然事件、未消费生产源、异图根、后台来源已排队，检查最终固定快照不丢来源、不等待自己、不误覆盖目标位置。
10. 正常离线、停服和再次登录恢复期限、游标、来源身份和终态；普通异步模式按既定约定允许极端宕机丢失最近未保存前缀。

## 极端积压的接纳与退休收口

本段为同日后续源码改造，编译、轻检查及部署由整合记录分别报告，未执行功能或压力测试。

- Map 每个真实 lease 的 credit 统一统计尚未消费、父操作 deferred 和已预约来源，计数 O(1)。硬上限仍为 4096，实际额度由 Game 的紧凑 pending 容量余额导出，随 seed/每次共同资产视图传递。跨图重新入场不会重新无条件获得 4096 个槽。
- 效果的整批真实场景事件在 HP/效果提交之前精确预约。批内多个相同来源也各占槽；资格解析不等于容量接纳。实际共同 GM/Fury 固定效果在 Prepare 时保留槽，后续 rebase 只匹配其原 owner/map/event 槽，Finalization 不重新竞争容量。
- 公共 `TryReserveRewardDeaths` 同时预约怪物死亡产生的角色事件槽。实际死亡提交固定 SourceId、来源顺序、真实 killer lease/incarnation 以及 `NotBeforeUtcMs`（原清尸截止）；原清尸不产生第二个来源。共同操作未完成时，来源留在其 deferred 前缀，不因截止到期提前执行。
- credit 不足时整批 HP/效果尚未提交，返回本角色的生产背压；已接纳源在 release 仅从 deferred 搬到 pending，不再以 Append 时的容量异常拒绝已提交动作。固定前缀实际消费后才退槽并更新新 Game 额度。Prepare 另外校验新额度覆盖已预约/未消费来源，防止角色新 outbox 侵占现存 Map 来源的最终保存空间。
- 周期效果的生产背压单独处理：未提交的 clock turn 保持原截止，不标永久故障、不占用其自身消费入口需要的效果 owner；真实角色所需槽仍不足时暂停准备，容量恢复后按当前状态重新准备尚未接纳的 turn。已经共同接纳或结果未知的根仍保持原身份、内容和轨迹，不走该重算路径。
- 退休等待真实已接纳父操作，而不等待清尸时钟。最终快照完整转交全部固定来源及截止；Game 紧凑 pending 与同图退休摘要保证无需把每个待执行来源膨胀为完整游标后才能保存。Map 成功捕获并 detach 后清理该旧 lease 的额度、计数和需求记录，不泄漏跨登录状态。

新增集中验证点：4096 槽临界的效果批/多怪击杀、父操作未知时截止先到、死亡后未到清尸即离线、Map 已满且 Game 余额不足的跨图、含 Gateway 的混合前缀消费、周期背压与本角色消费恢复，以及另一角色在上述情况下的独立推进。核对无事后丢弃、无无限增额、无占用自身恢复入口和无退休等待自身。

## 本次集中测试入口

`tests/Impact.Server.Tests/MapSceneEventProductionCreditTests.cs` 使用纯内存的真实 `SharedSceneInstance`、`CandidateCombatEffectRuntime`、真实生成器和共同操作预约；资料是明确标识的合成程序，不访问 PG、不操作运行宿主、不以自建字典替代生产队列。

- `CreditAndDeathLifecycle`：死亡预留与 Abort、父操作 installed/unknown 时来源不可见、真实双方完成只发布一次、固定清尸 UTC 截止、清尸不重生产、容量不足不改 HP、实际填满 4096 来源、32 前缀的 Abort/未知/完成及缩小额度。
- `PeriodicBackpressureAndRoleIsolation`：真实周期效果在额度耗尽时延期而非故障，本角色消费者仍能预约真实效果 owner，消费后恢复原到期 turn；A 满载或未知时 B 继续移动和事件提交；共同 Buff 固定轨迹在决定前预留并在 Abort 退款。
- `RetirementAndLeaseAllowance`：满 4096 来源完整冻结和最终原子捕获，不等待清尸时钟；旧 lease 清理、新 lease 按导出的 0/1 余额继续限额；已安装死亡因果操作真实完成后才最终捕获，不提前 detach。

集中执行结果：修复后以上三组全部通过（`3 selected / 3 passed / 0 failed`），分别耗时约 320ms、59ms、62ms。使用整合构建产物 `work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll`，测试源码 UTC 03:18:46 早于 DLL UTC 03:18:50，本次复验包含新增的普通批次、连贯效果、命中宏隔离及周期需求污染断言。报告为 `work/tmp/five-service-concentrated-tests-20261015/map-recheck.json`，原始输出为同目录 `map-recheck.log`。执行过程未构建、操作 PG 或启停运行宿主；真实 Game→Map 入场额度传播、跨进程连接故障以及停服全链由整合测试覆盖，本模块结果不冒充跨服务或实机验收。

本次补充了一处来源背压缺陷修复：普通操作的大批来源失败原先也写入角色周期暂停需求，例如角色额度为 1 时拒绝 16 来源的普通批次，会让其后只需 1 槽的周期效果一直等待 16 槽。现在临时接纳失败只记录本次真实需求，只有确实延期的周期 turn 才保留其时钟与实际生产 lease 的依赖；普通失败不污染其他周期，生产者退休及效果 owner 退出后释放相应依赖。集中用例在真实普通批次失败、退款和消费后安装单来源周期验证此边界。

首轮集中执行暴露并修复了另一处真实 A 拖 B：场景已绑定的 `CandidateCombatEffectRuntime` 在普通 `PrepareBatch`、连贯效果执行及命中宏准备时仍补跑所有 owner 时钟，把 A 因容量未接受的周期动作混入 B 的普通提案，导致 B 也被 A 的满队列拒绝。绑定场景后上述业务准备只设置当前操作时间，周期仍由场景逐 owner 的公共 Tick 推进；独立运行的候选 Runtime 保留原先自主推进语义。首轮三组中死亡/前缀、退休/lease 两组通过，周期隔离组因此失败；修复后如上三组复验通过，首轮原报告保留于 `work/logs/20261015/map-event-production-initial.json`。

进一步新增 `MapRuntimeProductionRetirementTests.FullSourceRetirement`：从当前规范 SQLite 的城镇、入场点及空装备角色属性构造真实 `MapRuntime`，经 `MapCommonParticipantAdapter` 的 Prepare/Commit/Finalize/Confirm/Release 完成两个角色入场，复用实际场景效果 Runtime 产生 4095 待消费来源和 1 父操作延期来源。A 的真实 `BeginActorRetirementAsync` 等待该根时，B 经 `MoveAsync` 发出位置回应，真正 Map 定时工作者继续推进 B 周期。父根真实完成后校验最终 4096 来源、HP、持久效果、原子 detach、重放稳定及退休共同参与者收口。合成 `ProgramOverride` 仅是明确标识的测试资料，按现有受信任事件规则固定完整 `RuntimeProgram`；没有生产注入后门。原生 UI 初始化与 Gateway socket 不在本用例范围，外部输出端为内存 `IGameConnection`；不操作 PG 或运行五服务。

该补充用例首跑在真实 `MapRuntime.PrepareActor` 发现公共值编解码缺陷：`ArchiveJson` 缺少 `IReadOnlySet<>` 解码器，连 `SceneKnownEnchantState.KnownEmpty` 的空 `runtimeSpellGroupEffects` 也无法回读，抛出 `NotSupportedException`。此路径亦供 Game/Map RPC 使用，不能以夹具删字段或切换另一套字典 wire 绕过。已在公共 Contracts 注册只处理 `IReadOnlySet<>` 的转换器，保留原数组字段形状，回读为冻结集合并拒绝重复值；补充空/非空 SpellGroup、Shield 集合及数组形状断言。首跑证据为 `work/tmp/five-service-concentrated-tests-20261015/map-runtime.json` 和同名日志；中间一次因测试资料未固定 `RuntimeProgram` 资格而失败的证据为 `map-runtime-recheck.*`，已只纠正夹具。

整合构建后该真实 MapRuntime 组复验通过（`1 selected / 1 passed / 0 failed`，约 6717ms），报告 `work/tmp/five-service-concentrated-tests-20261015/map-runtime-pinned-recheck.json` 与同名日志。测试源 UTC 03:53:29、构建 DLL UTC 03:54:03、执行 UTC 03:54:19，包含集合编解码断言和上述真实退休边界；仅运行此新增组，未重复此前通过的三组。生产工程依赖及 Tests 构建由整合执行并报告，本模块只执行已构建测试及轻检查。

## 公共集合哈希及 Archive 请求隔离补测

`IReadOnlySet<>` 是无序值，冻结/回读可能改变 CLR 枚举顺序。转换器写出时现按元素的规范 JSON 字节排序，保持原有数组字段格式；同一成员集合以不同插入顺序构造、转成 FrozenSet 后回写，固定请求哈希一致，避免非空 Buff 能力快照在 Game/Map 冻结时产生假冲突。

只读复核 Cold 链后修复一处共享连接干扰：`ArchiveClient` 原先在单个响应观察超时时关闭整条共享连接，使其他角色已经发送且仍在自身期限内的请求一起失败。现在仅以原 correlation 将该请求完成为 `MayHaveExecuted=true` 的未知结果，已接纳输出仍由原 outbox 持有；迟回包按原 correlation 忽略。真正的断链、身份/帧错误、写入失败继续关闭物理连接并通知其所有未完成请求。

新增 `ArchiveClientDeadlineIsolationTests.SharedChannelAndCanonicalSets` 使用真实双 TCP 和双向 HMAC 握手：A 不返回直至自身超时，较晚发出的 B 仍收到原成功回包；A 迟回包后 C 继续复用同一数据连接，未重新连接或替换根。集合成员顺序与 FrozenSet 回写哈希也在该组验证。整合重新构建后仅运行此新组和受集合排序变更影响的真实 MapRuntime 满载退休组，结果为 `2 selected / 2 passed / 0 failed`，证据 `work/tmp/five-service-concentrated-tests-20261015/archive-deadline-map-final.json` 和同名日志。未操作 PG、运行五服务或部署。

Cold 的角色加载/ID 预留副作用与固定回执借用同一物理事务，确认由真实内存安装后的 `Loaded` / `IdentifiersInstalled` 钩子触发；换 body 会被固定哈希拒绝，普通锁与等待按真实角色/原根持有。本次复核未再发现确定的原子性缺陷。后续可把 `ConfirmColdLater` 内的同步等待改成真正异步确认，以减少 Archive 长时间无响应时的线程池占用；此建议未在本批另行改动 Cold 实现。

## 真实断线退休暴露的两处缺陷

整合真实五服务测试中，角色已完成入场、GM 成长及 A 行锁期间 B 操作，但断线退休卡住。Map 当时运行证据由 `work/runtime/services/.leases/map/3a7011a10afe4edbbb8a93d5e36cf1a8.state.json` 指向实例 `607b2bea55134bf6893679c79f40790a` 的 `stderr.log`；可定位 `MapGatewayConnection.WriteAsync` / `ConnectionOutputQueue.WriteLoopAsync` 导致的 `MapRouteClose` 保留异常，以及随后 `AbortRuntime` 的退休拒绝。以下为源码修复，不据此宣称运行实例已更新。

- 原生客户端永久断线属于表现出口丢失。`PeerClosed` 现在先终止该原生连接的输出，已接纳输入仍经原 FIFO 消费，不能为清队列直接 Dispose 输入；初始认证发送失败和关闭前 Flush 竞态都使用明确的 `MapPresentationUnavailableException` 分类。停止交付不会伪造 Written 或共同完成，真正的 Game/Map 业务异常仍保留原根等待。共享服务连接保持存活，其他角色不受该原生连接关闭影响。
- `ValidateRetiredActor` 原来比较包含来源、Buff 列表的 record 引用相等；真实 RPC 回读的新列表会让正确退休快照也被拒绝。改为完整规范值哈希比较，仍包含原 actor、owner、HP、来源顺序/身份、期限和效果，篡改值继续拒绝。退休提案的负 Abort 只结束该次未提交的共同提案元数据；此前真实 detach、退休 fence 和固定来源不回滚、不删除，也不重新开放游戏输入。
- 扩展 `MapRuntimeProductionRetirementTests.FullSourceRetirement`：4096 来源退休快照真实 JSON 往返后再送共同参与者，检查改 HP、owner、来源均拒绝，错误提案的负 Abort 完成后原始快照仍可共同完成。新增 `MapGatewayPresentationRetirementTests.AcceptedInputAfterPresentationLoss`，在真实双向认证 RPC 输出未回时关闭原生表现，校验已接纳 FIFO、Flush 明确失败及共享服务连接仍可使用。统一生产工程及 Tests 构建后，这两组实际执行全部通过（`2 selected / 2 passed / 0 failed`，约 7777ms / 96ms），证据为 `work/tmp/five-service-concentrated-tests-20261015/map-disconnect-retirement.json` 与同名日志。未操作当前运行服务或 PG；真实五服务断线最终保存与停服验收由本批整合继续执行，本段不据局部测试宣称其已完成。

随后整合实链已完成 A 退休和重新入场，又暴露关闭观察竞态：`MapRetirementConfirm` 已清除旧 actor，但原 `CloseRouteCoreAsync` 尚在等待 Game 回包，重复 `MapRouteClose` 原先先查询 live seed，误报旧 actor 不存在。现先按完整原 binding 复用已有 route 的原 `Closing`，继续校验来源和 accepted prefix，只有全新未知 route 才资格校验 live seed；最终缓存发布/route 移除夹缝也只接受真实完成 proof，绝不从 actor 缺失推出关闭成功。现有 MapGateway 组增加定向 handler 状态断言：无可再次查询的 live actor，prefix3 重放必须仍等待同一 Task，prefix4 拒绝，原 Task 的未完成结果不能被改写为成功。此断言仅针对真实类型的关闭状态选择，不冒充完整五服务复验；统一构建后仅执行该 MapGateway 组，结果 `1 selected / 1 passed / 0 failed`，证据 `work/tmp/five-service-concentrated-tests-20261015/close-race-final.json` 与同名日志。未重复 Runtime/奖励组，当前运行服务未由本模块中断或更新。

## 实现位置

- Map：`src/server/Services/Impact.Map/Runtime/MapRuntime.GameSceneEvents.cs`、`MapRuntime.GameBusinessCapabilities.cs`、`MapRuntime.GameSelfItems.cs`、`MapRuntime.Retirement.cs`。
- 固定值及纯推进：`src/server/Shared/Impact.Gameplay.Core/Scenes/Contracts/MapSceneEventMessages.cs`。
- 场景能力：`src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneMapEventSteps.cs`、`SharedSceneMapEventProduction.cs`，以及原事件状态、生成器、效果和共同预约 partial。
- 资源资格复用：`ClientQuestSceneEventCatalog`、`ClientSceneTransportCatalog`、`CurrentSkillEffectCatalog`；未确认的资源宏继续明确诊断，不做单个资源回退。
