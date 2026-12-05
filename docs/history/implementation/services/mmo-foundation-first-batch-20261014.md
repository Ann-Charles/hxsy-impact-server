# 百人单服 MMO 改造：首批公共基础

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

日期：2026-10-14。用户授权：在[底层方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)和[部署边界](../../architecture/game-archive-deployment-plan-20261014.md)记录后开始改造。本批实施P1/P2公共基础，并建立后续P5复用的独立宿主；没有启用双进程运行切换。

## 已实现与复用

| 公共职责 | 源码及采用方式 |
| --- | --- |
| 角色命令身份与执行 | [Runtime](../../../../src/server/Services/Impact.Game.Runtime/Commands/CharacterCommandScheduler.cs)：每角色FIFO、有界count/bytes、分片轮转和固定CPU工作者；外部等待保留本角色头并让出工作者，无关角色可继续。命令ordinal、资产LocalSequence、PG版本和连接接收序号分别保留 |
| 原资产入口纳管 | [Coordinator授权桥接](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.Commands.cs)：Purchase/Mutate共用一次即时角色授权；有队列/等待时明确Busy，不持场景门等角色队列；已在queued turn内则借用准确owner授权。原MemoryGate、scene资格、暂存ID、整提案原子接纳、自然来源防重和后台保存继续复用 |
| 归属及成功点 | 借用queued turn时在资产门内核实际账号/角色与OwnerEpoch；在planner前拒绝同命令第二次资产接纳，完整安装后标记原ticket，后置发布故障不再误报未执行。线程/turn存活校验阻止旧scope或跨线程scope被复用 |
| 已有状态视图 | 继续使用同一CharacterAssetSnapshot，不创建第二份在线权威；补准确Owner/OwnerEpoch，与Version/LocalSequence/PersistedSequence一同从原入口读取。Profile.CurrentHp不因此变成在线实时HP权威，实时HP继续归场景 |
| 存档固定值协议 | [共享Contracts](../../../../src/server/Shared/Impact.Persistence.Contracts/Impact.Persistence.Contracts.csproj)：独立.NET8纯值工程；双实例/session/原producer/recovery/owner身份、版本化规范JSON/SHA-256、严格必需字段/集合与帧预算、HMAC握手、异步长度帧。hash不随传输重试/session变化；不传委托或游戏对象 |
| 现有批次交接 | [ArchiveAssetBatchAdapter](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/Archive/ArchiveAssetBatchAdapter.cs)冻结原CharacterAssetBatch的固定结果；序列化禁止发生在角色/场景共同内存提交内。核原identity/hash及精确LastSequence，只确定Committed且版本有效才生成前缀确认值；Queued/Busy/Unknown均不推进水位，不覆盖最新在线状态。未来调用必须从同一冻结基线捕获persistedSequence，应用确认前再核当前owner及原retained batch |
| 独立Archive宿主 | [PersistenceHost](../../../../src/server/Hosts/Impact.PersistenceHost/Impact.PersistenceHost.csproj)：显式本机忽略配置、独立控制/数据loopback通道、身份/权限/版本协商、有界连接/入站/出站、单writer与限时关闭。当前只有Handshake/Health能力，PersistenceReady=false；保存/归属/receipt请求返回NotReady |
| 构建及停服边界 | Hxsy.sln登记两个工程，Game引用纯Contracts；Task增加server:foundation:build、archive:build和显式archive:run。Coordinator关闭命令准入并等待真实短turn；命令/续租共用停服deadline。超时保留真实owner/任务，不把取消等待当已结束，不提前保存/释放仍活跃的owner |

角色CPU调度采用独立于PG池的候选工作者数（Coordinator为min(4,CPU数)，至少1），默认4逻辑分片；每角色和全局预算见[角色模块记录](../character/character-command-foundation-20261014.md)。不是按角色创建线程，也不重写已支持道具、宏、装备、任务或奖励算法。

各模块独立记录：[角色命令](../character/character-command-foundation-20261014.md)、[共享协议](persistence-contract-foundation-20261014.md)、[独立宿主](archive-host-foundation-20261014.md)。交叉接口及停服约束由当前处理者直接合并，无聊天审批或另起业务写路径。

## 当前仍未收口

本批公共调度可以接纳命令，但现有Zone/World/GM/场景来源尚未全部迁为typed排队调用；公共Purchase/Mutate当前接即时过渡授权。不能把其余旧handler直接并发派发，也不能称所有角色写者已纳管或连续购买流水已完成。

场景typed Prepare/短Commit、重计算移出场景门、只读视图禁止推进世界、连接接收/出站流水为后续P3/P4；当前真实算法仍可能在原门内计算，慢同步步骤不会被调度器强行抢占。

Game实际IPC client、PG执行迁入Archive、owner生命周期、严格恢复根、持久receipt hash/确认/裁剪、全部业务PG消费者为后续P5/P6。本批没有改数据库/schema、移除现有PG保护或配置运行开关；Archive不接第二在线状态，不在失败时回本地PG。大逻辑批次分块/重组尚未实现，当前一个envelope必须装进一帧，32MiB逻辑预算不代表可穿过1MiB帧。

共同内存原子性继续由同Game的角色/场景入口负责；跨进程Contracts及HMAC只限定值和服务身份，不证明事务已提交、不认证游戏账号、不替代owner fence或持久防重。普通玩法无新增同步应用WAL，近期未保存数据仍按既定异常回退策略处理。

## 必要检查

生产工程分别增量编译：Impact.Server及Impact.PersistenceHost，共享Contracts由引用构建；均0警告、0错误。新增工程锁文件和Game项目依赖更新，保留现有工程指定的Npgsql9.0.5/SQLite8.0.31，未修改包版本。仅首轮为新增项目/引用生成restore结果，Task后续固定locked-mode。停服约束修订后仅增量重编Game，最终`server-build-final.log`同样0警告/错误，Archive结果沿用`archive-build.log`；未编译测试项目。

`server:reuse:check -- --files`选定7个Game源码通过（不涉及资源字段确认）；停服修订后仅复核Coordinator该1文件通过。Contracts/Host及模板/工程/Task/文档的选定文件检查通过，共38文件、1308个相对引用，冲突/空白/JSON/XML/依赖和定向git diff检查无问题；Task只执行summary解析，不运行任务。产物放`work/exports/mmo-foundation-first-batch-20261014/`，`selected-files-check.json`列完整文件清单和3个最终程序集SHA-256；构建放`work/build/mmo-foundation/`。

未运行功能回归、协议/并发/压力、故障注入、真实客户端、数据库/IDA、迁移、备份、停服或部署。历史2026-10-13集中压力失败结果不改写，不能将本批编译/源码保护当作已通过百人容量验收。

## 待集中测试

1. 角色FIFO、公平轮转、同分片热点等待与A/B隔离；容量/取消/完成回收、空闲移除不重用ordinal、故障owner有界保留。
2. queued epoch跨等待/接管失效、legacy不能越过队列、跨线程/旧scope/跨owner借用拒绝；一命令第二次修改在安装前拒绝。
3. 普通购买/耗材/换装/成长/任务/奖励沿旧公共入口的顺序、整提案原子性、原来源防重；接纳后发布故障保留准确票据且不重规划结果。
4. 同值规范hash、long/ulong与Unicode边界、必需字段/重复键/未知字段/超限和截断帧；同ID异hash冲突。未Committed不确认、错误identity/hash/前缀不接受。
5. HMAC错误/过期/重放、版本/schema/hash不兼容、控制/数据预算、慢writer/断链和限时关闭；NotReady不产生虚假Received/Committed。
6. 卡住命令或续租时停服有界报告且不释放仍活跃owner；正常关闭先结束短turn再按原保存/释放路径完成。取消等待不是任务已终止。
7. P3—P6整类迁入后集中验证真实IPC/PG恢复、严格Unknown、双进程生命周期、百人混合操作与客户端表现；本批不提前宣称这些结果。
