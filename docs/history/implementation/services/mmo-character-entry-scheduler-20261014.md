# 角色旧入口纳入公平调度：受控异步续段

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

后续[2026-10-14测试部署](../../validation/mmo-pipeline-test-deployment-20261014.md)：新增scheduler基础组6类场景实际通过，资产百角色/归属恢复及相关协议验证最终通过；晚到真实头完成后的闲置workers/维护资源释放已补，原关闭失败不抹去。Game已更新PID18796。本页后续“待测/未部署”保留初次交付边界；百人最终DLL性能与P5/P6仍待确认。

2026-10-14，承接[百人单服底层方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)及[首批公共基础](mmo-foundation-first-batch-20261014.md)。本记录覆盖 Runtime 公共机制；Hosting / Persistence 实际接线及最终编译结果由本轮集成记录汇总。

## 已确认的原入口问题

- `CharacterCommandScheduler` 原入口接受同步短步骤，授权是实际线程上的 `ThreadStatic ExecutionTurn`。直接在步骤内开始整个 async handler、然后只等待其最终 Task，会让 await 后的公共 `Mutate` 失去当前授权；该角色又保持 Waiting 队首，旧即时桥接不能进入。
- `ZoneSession.HandleAsync`、GM、领取及每 250ms 维护仍靠会话门顺序，旧 handler 默认 await 会捕获上下文。维护和 `ZoneSceneRuntime.StartAsync` 在当前初始化请求中直接启动长期 async 循环；资产 `Refill` / `Save` 从当前调用中起步并首先 `Task.Yield`。这些后台任务必须脱离请求的续段通道。
- 没有独立 `WorldSession.cs`；World 来源实际是 `LocalServer.HandleWorldAsync` 及 `WorldConnectionState.Gate`。商城购买和 Zone 领取不能各自构造第二套角色顺序。
- `DeathRewardDispatcher.AdmitAsync` / `ExecuteRewardAsync` 使用 `ConfigureAwait(false)` 和自己的按角色 FIFO。其真实内存奖励接纳应作为公共角色同步子步骤执行，保存或原根恢复继续遵守原 ID / 预览 / 防重机制。

## 本轮源码

`Runtime/CharacterCommandLegacyCoroutine.cs` 新增 `TrySubmitLegacyAsync<T>`。准入返回 `CharacterLegacyOperation<T>`，其中 `Ticket.Completion` 是调度回执，`Result` 是旧 handler 原结果。调度拒绝在入队前显式返回；旧 handler 的结果只在原队首退出后交给调用者。

每个已接纳 coroutine 有一个私有 `SynchronizationContext`，`Post` 仅收续段和唤醒。每次同步续段重新进入该角色实际线程上的短 `ExecutionTurn`；下一次 await 时归还 CPU / 存储运行槽。不能在 socket、PG 或 Task 完成线程 inline 执行业务，不能只等最终 Task 导致续段无法运行。

续段队列默认最多 64 项；每项按默认 512 字节预收保守预算，叠加到角色和全局队列的既有字节限制。超限进入明确故障，不丢弃一段后假称操作成功。一个角色仅保留一个 FIFO 队首，不创建每请求 `Task.Run`、专属线程或无界后台任务。

`CommandDescriptor.ExecutionLane` 区分 `Cpu` / `LegacyStorage`。后者仅允许过渡 coroutine，使用独立、固定、有界的运行槽和 ready 队列，默认 4 个存储运行槽；实际同角色队首跨 lane 仍保序。同步旧 PG 消费者不能占满 CPU 调度槽后拖住无关的内存命令。存储 lane 仍共享有限容量，也不是 PG 异步执行或 Archive 迁移完成。

`CurrentExecution.Mode` 显式区分 `PreparedSteps`、`LegacyCoroutine` 和 `LegacyBridge`。typed 短步骤仍只有一次原子接纳；过渡 coroutine 可包含多笔已经存在的公共原子修改，真实 `AssetSequence` 必须严格向前。回执中的 `AcceptedCommitOrdinal` / `AcceptedCommitCount` 只记录这些内部执行提交，不能当作场景共同提交版本或 PG 版本。

普通旧 handler 正常结束使用 `Executed`，预期拒绝或连接关闭由 Hosting 提供明确异常分类，使用 `ExecutedFailure` 并传播原异常。两种结果都保留真实 `Accepted` / 资产序号；不会因执行完一个 handler 宣称 `CommittedDurable`。未分类故障继续隔离该 owner，不影响其他 owner；任何已接纳后的发送失败都不能擦掉已有接纳或重做业务。

嵌套同角色新命令显式返回 `NestedOwnerCommand`，防止当前队首等待自己后面的命令。必要同步子入口可在当前真实 turn 下复用已有授权；不能从外部线程 inline。一个仅用于拒绝的 AsyncLocal reservation identity 检出 `ConfigureAwait(false)` 外逃后再向自己提交，绝不授予写权限、借用或 inline 资格。资产写权限始终要求确切线程、活 turn、owner 及真实资产 epoch。

`CharacterCommandExecution.StartDetached` 是长期维护、场景观察、ID 补充和保存的公共启动边界。它在同步启动 factory 时临时清空请求上下文并抑制 ExecutionContext 传递，随后恢复调用者状态；不使用每操作 Task.Run。factory 的首次同步段只允许后台任务启动或必要元数据动作，不能借此绕过角色入口；后续 gameplay 修改必须重新经过明确角色 / 场景入口。

关闭分清“拒绝新准入”和“停止原执行者”。`DisposeAsync` 关闭新命令 / 新即时桥接，只取消尚未开始的尾项；已经开始的 async 队首保留真实 Task、private Context、待续段和归属，继续经原 CPU / LegacyStorage 调度收尾。关闭不伪造 `ShutdownUnresolved` 完成去删除活 head，也不在等待期间 Retire 掉它的 await / finally 通道。

关闭所有步骤共用一个有界期限。到期仍在运行 / 等待时，Dispose 明确失败并保留原 owner / head / Context，晚到的真实完成仍可收尾；不能把 deadline 当作 rollback 或允许持久化释放 PG owner。quarantined / unknown-commit owner 也使 Dispose 失败；`CanReleaseOwnerAfterShutdown` 提供逐 owner 的明确检查，只有新准入已关闭、无全局调度故障且该 owner 已实际退出执行边界才可释放。Persistence 生命周期必须应用这个检查；不能捕获调度排空错误后继续释放所有角色。

`CancelledBeforeExecution` 的旧 handler `Result` 是真正的 Canceled Task，等待者得到取消语义；`DeadlineBeforeExecution` 返回 TimeoutException。独立 Ticket 保留完整原因和真实接纳字段，不能把正常取消包装成未知内部异常去关闭维护来源。

## 保留的边界

- private Context 是过渡旧 handler 的机制；具名不可变命令、纯 Prepare、typed 共同提交仍按方案逐类收口。它不把任意 delegate 当作跨进程契约。
- 同角色仍是一个 FIFO 队首；strict 资产等待期间，无资产依赖的移动 / 伤害能否继续取决于场景路由及真实依赖接线，不能仅凭本 Runtime 改动宣布已解决同角色所有排队。
- `ConfigureAwait(false)`、未等待的旧子任务不能沿用写授权。后台启动必须使用公共 detached 边界；未接入的同步 Store 和长计算尚不因此异步化。
- `Executed` 不是业务防重回执。保留原来源、死亡 incarnation、商城额度 / 领取标记、固定奖励随机和资产保存批次根；连续合法点击不按新 CommandId 自动去重。

## 验证与待集中测试

本模块只做源码检查，未执行编译、测试、网络运行、数据库或 IDA 操作；最终必要生产编译及修改文件检查由集成负责人记录。

待集中测试：

1. A 在数据库 / 网络等待时 B 内存角色继续运行；同角色 CPU / LegacyStorage lane 队首顺序。
2. 连续默认 await / `Task.Yield` / 已完成 Task / 立即 Post / 完成与准入竞争，不漏唤醒、不重入、无 worker 长期占用。
3. 超限、正常拒绝、关闭、真实 fatal、已接纳后失败和停服未知结果；不得自动撤销或重复消费。
4. typed 仍一次接纳，legacy 多笔子修改严格资产序号，重复 Note 不变成第二次提交；保存水位不被执行回执冒充。
5. 同角色嵌套等待、`ConfigureAwait(false)` 和 `Task.Run` 外逃 fail closed；跨角色提交不获得对另一角色的 inline 权限。
6. detached 的 Recovery / Scene observer / Refill / Save 不绑定已经结束的请求，上下文和 reservation 不外泄。
7. continuation / owner / byte 容量与关闭保留边界，长期回调退休后不恢复写权限；实际百人协议压力及玩法收益尚未验收。
8. 关闭时尚未开始项取消、已开始 SQL / 外部等待返回及 finally 完成；共用期限超时保留真实 head / Context，Dispose 失败时不得释放 pending / quarantined owner。晚到真实完成和未执行期限分别验证，不能将合成回执当作真实任务停止。


## 后续源码：真实冲突域与连接准入（2026-10-14，待集中测试）

本节覆盖前文“同角色仍单 FIFO 队首”的初次交付边界。当前源码按公共 `CommandDescriptor` 的 Reads / Writes / Qualifications 判断冲突：同域命令保持原准入顺序，无冲突命令可从等待中的前项后取出，CPU 与 LegacyStorage 各有独立、固定、有界的 ready/worker 通道。一个角色可以同时保留互不冲突的实际 coroutine；每条续段仍只在原私有 Context 及确切线程 turn 获得原 descriptor 权限，写 Assets 必须声明该域，旧会话 handler 自动保留 LegacySession 串行域，不直接并发旧 handler。

`CharacterCommandAccess` 区分 Assets、PermanentAttributes、RuntimeHealth、SceneState、Movement、LegacySession、Lifecycle，并另分 AccountWallet / Delivery。普通商城钱包购买只读永久资格，写账户钱包和订单交付域；真正领取入包保留 Assets。实际物品消耗、装备耐久变化及永久属性修改仍与同类资产入口冲突。移动与不产生真实耗材的场景算法经 `ZoneSession.SceneCommands` 独立执行，不进入旧 operationGate、奖励观察或资产事务；技能依据当前 Catalog 的施法耗材及实际耐久策略声明资格，不能按成功样本、概率或 RMI 白名单越过真实耗材约束。

`LocalServer` ready 后输入经 `ConnectionGameplayDispatch` 同步解码并准入，保存有限 pending 任务和字节；不再逐包等待整个 handler 才读取下一包。不产生每请求 Task.Run。初始化、退出、自动换图等生命周期入口先排空已准入项；超时保留真实 role / scene 归属，不能释放尚未收尾的角色。

延迟到实际命中时才产生的装备耐久义务，经 `SceneDeferredAssetCommit` 保留单个固定角色命令；场景短 tick 只观察结果，未完成时保留原 action，不能在场景门内等待存储。技能当前来源、目标 incarnation、取消状态重新核对后才提交真实耗材；耗材提交成功之前不产生对应伤害，重试观察不重复掷随机、不重复扣物。

这轮仅落盘源码；原基础组与上一轮部署结果不能证明新冲突域、输入 pipeline 或 Archive 分进程接线通过。必要生产编译和修改文件检查由本轮集成记录汇总，未做功能测试或部署。

待集中测试：同角色商城钱包严格等待期间移动/无耗材技能继续；真正扣物/耐久/换装与资产同域顺序；同角色跨 lane / 多等待续段、公平唤醒和容量拒绝；角色/场景 epoch 与目标替换；延迟义务取消与提交后的真实结果；生命周期排空、断线和晚到收尾。依赖 before-accept 退回后重新准入的旧处理仍需核对原输入顺序，不把这种重纳称为已验证同域 FIFO。
