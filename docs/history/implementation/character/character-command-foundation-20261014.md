# 角色命令公共基础与迁移授权桥接（2026-10-14）

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](../services/archive-pg-execution-20261014.md)、[角色存储边界](../services/archive-character-storage-boundary-20261014.md) 与 [IPC](../services/mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

本批对应[百人单服底层方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)的P1/P2角色公共基础。角色/场景继续在同一Game进程；本实现不是Archive IPC，不改变现有PG事务、角色资产版本、来源防重或场景共同提交。

## 已实现范围

- [契约](../../../../src/server/Services/Impact.Game.Runtime/Commands/CharacterCommandContracts.cs)：`OwnerKey`必须携带正数账号/角色；不可变`CommandDescriptor`定义owner类别、读写/资格影响域、MemoryOnly/DeferredSave/DurableBeforeSuccess、共同提交与取消边界；不可变`CommandEnvelope`携带真实owner epoch、命令/trace ID、producer/自然来源、连接代次/ReceiveSequence、现有场景/actor/Guid lease与incarnation、单调期限及保留内容预算。
- [执行步骤](../../../../src/server/Services/Impact.Game.Runtime/Commands/CharacterCommandStep.cs)：只有短同步`Complete`、`Yield`和`Wait(Task,next)`；等待结束后把下一步回投角色ready队列，不在外部Task完成线程执行业务。delegate/context只允许同进程使用，不得跨Archive传输。
- [调度](../../../../src/server/Services/Impact.Game.Runtime/Commands/CharacterCommandScheduler.cs)：每角色FIFO、每owner一个ready标记、逻辑分片轮转、固定共享worker、总量与每角色count/bytes双预算；等待外部结果保留角色FIFO头并释放运行槽，不创建每命令`Task.Run`或每角色专属线程。
- `OperationTicket`的owner、ID、CommandOrdinal和完成Task身份固定；进度与取消请求由内部运行状态维护。`CommandReceipt`是不可变值，明确区分排队、内存接纳、PG确定提交、拒绝、故障与Unknown；入队本身不构造业务成功。

## 默认候选容量

统一强类型`CharacterCommandSchedulerOptions`：4逻辑分片/4运行worker、256个活跃或隔离owner、每owner256条/1MiB、全局16384条/64MiB；100ms队列维护、1ms慢步骤记录阈值、关闭阶段5秒截止。

`RetainedBytes`由可信生产者保守估算，必须涵盖固定载荷、planner/closure和被保留引用，当前不是CLR堆实测。后续typed Router需在固定载荷准入时统一计费，不能将客户端声明的字节数作为预算证明。调度不会抢占已经开始的同步算法，超过短步骤预算必须由公共Prepare/CPU池拆分；本批只记录慢步骤数和实际同步耗时。

没有工作、等待或故障的owner立即移出map；隔离owner最多占用`MaximumOwners`，不会无限保留已完成命令历史。CommandOrdinal来自scheduler级单调计数，owner移出再进入不会重用序号；它与资产LocalSequence、PG版本及ReceiveSequence相互独立。

## 即时迁移桥接

`TryEnterLegacyMutation(account,character)`仅即时取得`CharacterMutationLease`，Busy/Closed/身份冲突/容量限制返回null；不在场景门内排队或等待。已有排队命令或等待中的FIFO头不能被旧handler抢过。

授权绑定真实托管线程、仍存活的一次turn、当前准确owner及scheduler登记；使用`ThreadStatic`，不使用可流入其他线程的`AsyncLocal`授权。scope即使被捕获到`Task.Run`也不能通过`AssertCurrent`；旧scope结束后不可复用。同owner的有效执行turn可以借用嵌套scope，归还借用scope不会释放外层turn；跨owner借用直接失败，禁止持有一个角色授权后等待另一个角色。

`CurrentExecution`暴露owner/ordinal/命令ID与OwnerEpoch；queued turn保留原envelope epoch，legacy-only turn不假造DB epoch。业务账号归属与真实DB epoch仍由现有资产入口在角色门内核验，scheduler不认证账号，也不替代资产租约或scene incarnation资格。

`RequireMemoryAcceptanceAvailable(account,character)`在planner/安装之前拒绝已经接纳的queued命令第二次修改，避免安装后才因序号冲突晚拒绝。`NoteMemoryAcceptance(account,character,assetSequence,commitSequence)`供既有公共资产入口在完整内存安装之后、后置发布之前调用：有queued ticket时标记原ticket的固定已接纳身份，后置异常不能误报未执行；legacy-only scope只记录内部已接纳标志，不虚构持久化回执。已接受命令不能用另一序号/提交身份重新标记，DeferredSave不能凭scheduler宣称PG确定提交。Complete返回成功还必须有相应真实Mark，不能凭一个成功枚举夸大接纳；严格Published必须已经MarkCommittedDurable。

本批主集成由`CharacterAssetCoordinator.Purchase/Mutate`接入此bridge，继续复用它们的原角色门、scene资格、资产原子接纳和来源防重。其他旧handler不因此得到并发运行授权。真实排队命令入口与世界/GM/场景来源的完整接线仍为后续公共迁移范围，不宣称全部角色修改已纳管。

## 取消、故障和关闭

- 未开始命令按取消边界/单调deadline完成为CancelledBeforeExecution或DeadlineBeforeExecution；取消不构造业务成功。
- 已开始外部操作只能协作取消，仍保留FIFO头/容量直到其完成；不能因取消或RPC超时声称SQL回滚、放开冲突资产流或遗忘稳定来源。外部adapter必须提供自己的有界执行/Unknown解析，不依靠scheduler强行中断SQL。
- 外部等待task成功/失败均回投原命令；下一短步骤观察真实结果，不自动把Task异常等同于业务未提交。
- 步骤异常或CommitUnknown隔离有关owner，后续同owner票据明确OwnerFaulted，无关owner继续；已接纳标记/序号保留。`FaultedBeforeAcceptance`仅表示scheduler没有已接纳标记，不能当作外部事务必未提交的证明。
- Dispose先关闭新的queue和legacy准入；未开始票据取消，已开始等待票据ShutdownUnresolved，保留已接纳标记且不伪称正常最终存档完成。
- Dispose等待固定worker和既有即时scope，超期报Timeout；卡住的同步turn不会被别的线程强制释放，其ticket明确ShutdownUnresolved。不能把Dispose成功/失败替代既有逐角色最终保存与owner释放；Archive的共同最终存档/退出协议后续接线。
- owner隔离和持久Unknown的正式恢复/接管、旧请求receipt解析及回执裁剪仍需按主方案P5/P6接公共生命周期；本批不添加“清掉faulted就继续写”的旁路。

active CommandId重入会拒绝重复在途请求，但不保留无限已完成ID历史，不能由此宣布跨重连exactly-once。现有自然source、订单/DeliveryId、死亡incarnation、drop claim、资产batch/DB receipt继续承担业务防重；同参连续购买仍是独立请求。

## 验证与待集中测试

本模块只做源码人工复核与修改文件轻量检查：2026-10-14四个选定文件均存在，冲突标记、行尾空白与末尾换行检查通过。未运行测试、压测、DB、IDA或部署。必要生产增量编译和集成reuse结果由本批根记录统一补充，不能把本记录当作编译/多人容量验收。

待集中测试：

1. 同owner FIFO、四分片多个owner公平轮转、热点角色长外部等待时无关角色继续；无每命令Task.Run与无无限重试任务。
2. count/bytes/owner容量拒绝、完成与取消后准确回收，空闲移除后ordinal仍单调；actual closure/heap预算测量。
3. legacy scope不能抢过排队head；同owner嵌套借用、跨owner失败；scope跨线程/已结束复用被拒绝。
4. old envelope epoch经过外部等待后不能修改新归属角色；Guid场景lease/incarnation仍按原入口重验。
5. 共同内存接纳后publisher异常仍保留AcceptedMemory及固定序号，不重跑消费/随机/奖励；无变化不假造接纳。
6. 排队取消与deadline、已开始Task失败/CommitUnknown、owner隔离及关闭截止结果；unknown结果不能被取消或断线误判为未执行。
7. Coordinator正常退出先停止命令准入并排空已有短turn，再沿既有保存/租约流程；有等待头/借用scope/卡住同步步骤时明确诊断而非提前释放。
8. typed Router、场景共同短提交、连接接收/发送流水与Archive IPC后续迁入后，再集中验证跨域因果、未知提交恢复和百人压力。
