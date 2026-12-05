# V15 ZoneServer事件循环、数据库交接与锁证据（2026-10-12）

2026-10-13补充：[Mission消费者与普通购买完整交接](v15-mission-persistence-consumer-20261013.md)已继续读清，包含缓存/保存周期、按World PG连接、同步SQL执行、新物品插入、部分事务及SQL/连接错误策略。本篇Mission“待验证”是前批边界，不再代表这些主入口未研究；当前C#状态见集中回归报告。

## 结论与适用边界

**已确认：V15样本实际入口调用事件循环，事件在该调用线程中依次执行；已读存档入口构造命令并交给Mission连接的输出队列，没有等待SQL提交回执。** 这与当前C#服务端在会话门、场景锁内同步执行PG事务的等待方式不同。不能把这项结论扩大为“V15整个进程只有一个线程”“所有业务完全无锁”或“存档一定可靠成功”。

本次只研究V15 ZoneServer控制流程，不改当前服务端，不启动、停止或部署服务端。V15可以提供调度参考；Impact协议、字段与算法映射仍须使用当前客户端与规范资料库证据。

## 样本与验证方式

- 样本：V15参考包中的`ZoneServer`，ELF64 x64，IDA映像基址`0x400000`。
- 输入SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 参考包SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 使用独立MCP端点`http://127.0.0.1:13338/mcp`；分析前执行`uv run --frozen task ida:check -- --port 13338`，随后用`ida:read`只读查询。各查询断言模块名和输入哈希。
- 原始任务、响应与文本保存在`work/exports/v15-server_ff7e039fe330/locking-and-database-20261012/`。以下地址均为该样本VA；RVA为VA减`0x400000`。

## 已确认：游戏事件的执行方式

| 函数/位置 | VA / RVA | 证据 |
| --- | --- | --- |
| `main` | `0x406950` / `0x6950` | 实际调用点`0x4074B9`进入`RunRealtime` |
| `CSJFramework::RunRealtime` | `0xD1E3B0` / `0x91E3B0` | 同一循环处理时间更新、事件派发、失效会话清理及网络EPoll；派发调用点`0xD1E521`，EPoll调用点`0xD1E454` |
| `CEventQueue::Dispatch` | `0xD1F760` / `0x91F760` | 先取出本轮即时事件，逐个检查有效性并调用虚表`+0x28`执行；再从时间堆取出到期事件逐个执行，继续运行的事件在本轮扫描后重新入堆 |
| `CSJFramework::Run` | `0xD1E600` / `0x91E600` | 存在另一个框架循环实现，但本次未找到其调用引用，不能用它代替实际入口证据 |

简化控制流程：

```text
main -> RunRealtime
  循环：
    更新本轮时间
    Dispatch：逐个执行即时事件、到期事件，重新安排后续事件
    清理失效会话
    EPoll：处理网络事件
```

本次读取的`RunRealtime`和`Dispatch`函数体没有显示直接互斥锁调用或`lock`前缀指令，也没有把事件分发到工作线程的代码。这支持“该事件派发入口串行执行”，并不证明所有虚调用、网络入口或其他模块都无锁。单个事件耗时过长仍会拖慢后续事件；串行事件循环本身不能消除所有卡顿。

## 已确认：存档交接边界

```text
存档调用者
  -> CDBAgent::Command
  -> CMSTCPConnection::ComposeOutput
  -> IInterface::ComposeOutput
  -> CSession::PutOutputPackets
  -> 输出链表 / 后续连接处理
```

| 函数 | VA / RVA | 已读行为 |
| --- | --- | --- |
| `CDBAgent::Command` | `0x87EBC0` / `0x47EBC0` | 检查`MissionServerConnection`；存在连接时构造`command`事件、编号及文本，然后交给连接输出；连接缺失时直接返回 |
| `CMSTCPConnection::ComposeOutput` | `0xD2B410` / `0x92B410` | 转交`IInterface::ComposeOutput` |
| `IInterface::ComposeOutput` | `0xD1BF00` / `0x91BF00` | 汇编确认命令序列化/复用包，调用`PutOutputPackets`；没有SQL提交回执等待逻辑。反编译返回空，因此本条依据完整汇编 |
| `CSession::PutOutputPackets` | `0xD20970` / `0x920970` | 将包链表转入会话输出链表，然后调用会话关联对象的虚表`+0x38`方法；该虚目标及整个发送路径本次未继续解析 |

因此可以确认**此存档入口返回不代表数据库事务已经提交成功**，也不能把输出入队解释为完全不会发生网络耗时。

其职责分离思路类似消息队列，但已确认的只是Zone内存输出链表和跨服务命令交接，尚未确认持久化MQ、消费确认、重试或积压控制。这里“返回”指存档函数返回给调用者；不能据此断言所有资产业务都先向客户端发送成功，再由另一端慢慢入库。各类客户端成功通知与数据库回执的顺序仍需单独追踪。

此前[HP检查点记录](../../implementation/services/player-health-checkpoint-20261011.md)已确认：受伤/治疗先改内存HP，`SavePlayerCharacter@0x88DB10`构造更新命令并通过DBAgent交接；退出等节点会触发保存。其`Flush All`命令不能仅凭名称解释为磁盘刷写、事务提交确认或某个固定后台保存周期。

## 已确认：存在底层原子同步代码，业务互斥范围仍有限

- `__gnu_cxx::__atomic_add_dispatch@0xE3BE38`：汇编`0xE3BE42`是`lock add [rdi],1`，另一分支使用普通`inc`。调用引用来自`std::string`引用计数/复制函数。这证明样本包含底层原子同步实现；没有本次运行跟踪，不能断言每次调用都走原子分支。原子引用计数与持有业务互斥锁等待数据库不是同一类操作。
- `OPENSSL_atomic_add@0xD4FDB0`包含`0xD4FDB6`的`lock cmpxchg`，但本次未找到调用引用，只能记录为链接库内存在的实现，不能当作实际游戏同步证据。
- 样本有`pthread_mutex_lock/unlock`弱符号槽，本次未找到这些槽的引用；有符号不等于业务实际调用。libpq的`default_threadlock@0xD31BA0`在此样本是空实现。物品`Locked`、地形`Block`等名称是业务含义，不能按名称算线程锁。
- **待验证：**Mission/DBAgent端实际SQL事务、行锁/互斥锁、提交确认与断线恢复；Zone其他未遍历入口是否使用同步；高负载下事件队列及输出队列的耗时和容量。本次没有把这些缺口写成“无锁”。

## 对当前服务端的推论与约束

结合[当前跨职责持锁审查](../../validation/cross-responsibility-lock-audit-20261012.md)，可参考V15将游戏状态顺序执行与持久化交接分开，避免掉落等PG等待占用整个场景。当前实现仍需设计有版本和顺序校验的提交提案/结果回投，防止旧回执覆盖等待期间的新HP、位置、属性与装备状态；不能简单移除锁或把原事务丢进`Task.Run`。

这属于候选改造方向，尚未实施。消费、入库、强化等资产事件仍遵守[高价值持久化约束](../../snapshots/20261016/project/high-value-event-persistence-contract.md)：事务成功后才能确认对应资产结果，失败不发布，提交未知按回执核对。V15这里的“连接缺失直接返回、入口不等提交”不能直接作为资产可靠性方案。

## 本次验证记录

`ida:check`及四批成功查询均通过端点/模块/哈希检查，并核对成功响应的`stderr`。最初发现查询因Python执行作用域出现`NameError`，已修正后重查；失败原件保留，不用于结论。使用反编译、调用引用和关键汇编交叉核对，未修改IDA数据库。仅检查本次文档差异与链接，未跑全量审计或服务端测试；没有运行时性能/线程跟踪，因此不宣布容量或锁耗时验证完成。
