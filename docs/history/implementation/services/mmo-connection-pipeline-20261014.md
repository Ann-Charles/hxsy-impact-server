# MMO连接输入与输出流水收口（2026-10-14）

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

后续[2026-10-14测试部署](../../validation/mmo-pipeline-test-deployment-20261014.md)：连接基础8类场景、失败/聊天/公共publisher、退出/World切换及GM组实际通过，生命周期整类幂等准入已修，公共换装slot重复出口已去重。Game已更新PID18796、端口/health正常；本页首轮或待复验状态为历史边界，完整百人性能与实机仍待确认。

## 范围与原问题

本批实现[底层架构方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)中的连接出入站公共边界，复用现有消息编码、两字节长度与RC4格式。原`GameConnection.SendAsync`持单发送门等待socket；角色、场景投影、World目录和聊天均可能通过同一连接的慢写阻塞调用方。原host完成handler才读取下一包，慢业务连带停止socket读取。现在发送入口接入每连接单独的有界FIFO及唯一异步writer，业务发送只接纳拥有自己的不可变帧；socket读取/解密由每连接唯一后台pump负责，业务按原有顺序消费有界FIFO。

本记录仅说明本批连接实现。角色调度及场景提交由本轮总入口另外记录；Archive的PG迁入不在此连接工作包内。队列接纳不等于客户端收到，也不等于业务持久化。typed协议命令预计算及独立依赖流仍需按公共入口续接，不能因为后台接收而任意并发旧handler。

## 公共入口及约束

源码位于`Protocol/ConnectionInputQueue.cs`、`Protocol/ConnectionOutputQueue.cs`和`Protocol/GameConnection.cs`。

| 入口 | 含义 |
| --- | --- |
| `SendAsync(payload, ct)` | 可靠帧完成有界接纳后返回；不等待socket。接纳前取消可拒绝，接纳后原producer的取消不撤销已接纳可靠帧 |
| `SendBatchAsync(frames, ct)` | 整组校验/复制/接纳；容量不够不接纳该组，关闭本连接，让重连重建投影；帧组内顺序保持 |
| `FlushAsync(ct)` | 捕获调用时已接纳前缀，等待writer实际完成；不把后来的帧加入这个前缀；只有初始化/生命周期确需时在业务门外调用 |
| `TrySendAsync(payload, eligible, ct)` | 有损聊天继续返回实际written结果；满队列/producer已取消返回false。writer在RC4前重新核对资格，开始写以后只接受本连接关闭/写超时取消 |
| `OutputSnapshot` | 在途和待写组数、计费字节、最老年龄、接纳/完成序号、接纳开关及失败原因；不形成游戏/存档权威 |
| `Generation` / `Abort(reason)` | 每socket独立GUID及该socket明确失败入口；旧连接引用不会指向重连后的writer |
| `DisposeAsync` | 停止新出站接纳，给予已接纳帧有限排空时间，随后关闭transport；无无限等待 |

默认预算256写组、1MiB保留字节、单组最多4096帧、待写最老2秒、整组写入5秒、Drain5秒。字节计算包含每帧长度头及固定引用开销，在途组仍计入容量；可通过`GameConnection`的`ConnectionOutputOptions`显式配置，不能靠无限队列吸收慢连接。相邻可靠调用最多按64帧/64KiB合并为写组，减少现有逐帧初始化对组数预算的消耗；不重排producer的帧、不重置最老接纳时间。捕获Flush前缀时封住末尾写组，后续接纳不能延长已捕获前缀。

每个writer只处理自己的socket；预算门仅保护队列、计费和水位，不在门内运行资格谓词、RC4或socket写入。握手的明文RSA交换完成后才创建writer，握手只能执行一次。连接仍由一个接收者顺序解密，输出改造不许可并行读取同一个RC4流。

## 唯一接收pump及有界FIFO

`GameConnection.EnableReceiveQueue(ConnectionInputOptions? options = null)`必须在Handshake完成、尚无直接读取期间显式启用。`LocalServer`公共握手后启用，独立夹具仍可使用受单读者保护的旧直接读法；直接读中途取消即关闭该transport，避免重新读取半包。启用后不能换回直接读取或启动第二个pump。

后台pump只做固定帧读取、长度校验和RC4解密，然后交付拥有自己的`byte[]`；不运行角色/场景算法、handler或PG事务。默认64帧/1MiB，预算覆盖排队帧、正在读取的完整payload及上一交付给host但尚未通过下一次`ReceiveAsync`释放的帧。固定2字节长度头先读取校验，payload先预留预算再分配；超限关闭本连接，不能丢可靠包或覆盖旧包。

`ReceiveAsync`启用后是唯一消费者的有界队列读取。host消费等待取消只停止该次等待，pump仍顺序读完原始半包，不会重启RC4或错读下一帧。已有自动迁移仍复用原来的唯一receiving任务。pump清洁EOF在排队帧消费完后交付null；读取/解码故障记录到`InputSnapshot`、唤醒消费者并关闭同一socket。不存在逐帧无界`Task.Run`或读取任务链。

`InputSnapshot`记录计费帧/字节、最老消费年龄、收到/交付序号、正在读payload、EOF及失败。输入FIFO仍按原有先后逐个进入角色公共调度；后台读取可以在handler或PG等待期间继续，但并不声明旧handler已可并行或无关输入已越过真实资格依赖。

正常`GameConnection.DisposeAsync`共享单一清理任务：拒绝新消费/发送，先停止输入pump，再排空已经接纳的可靠输出，最后关闭stream。pump退出5秒、输出Drain5秒均有上限；未能结束的读操作不会替换为新读者。故障`Abort`联动输入/输出队列，唤醒等待者并关闭socket。

可靠预算不足、最老年龄超限、写超时或部分写失败均关闭本连接，唤醒其receive清理；其他连接继续使用自己的队列。失败先发布，再唤醒前缀等待，禁止将部分写失败误认为Drain成功。发送失败不重新执行购买、强化、掉落、扣物或数据库提交。`SendBatchAsync`只保证完整接纳，物理写到一半仍可能失败，故可靠状态由重连后的完整投影重建。

## 已接线公共投影

- 库存及物品通知：`InventoryStatePublisher`将已准备好的整组帧一次接纳。
- Buff增删/刷新：`BuffStatePublisher`先整组接纳，成功后才`Publication.Commit`推进显示基线。
- 面板与派生率：`PlayerDerivedStatsPublisher`整组接纳后推进当前连接的缓存。
- 货币余额与获得提示：`CurrencyStatePublisher`保留原有顺序，在同组输出余额和金币通知。
- 选人列表：`CharacterSession`将计数/列表/完成消息作为一组接纳。
- 其余World、Zone和场景现有`SendAsync`调用自动复用同一writer；聊天继续通过`TrySendAsync`等待实际发送结果。

这些投影门现在等待的是短接纳步骤，不再等待socket。跨来源的游戏提交序号、场景资格及连接生命周期依赖由角色/场景/路由公共入口负责；输出FIFO不会替代业务先行关系，也不能把异步publisher的完成顺序当作业务提交顺序。

## 静态核对与待集中测试

首批实现阶段只检查修改文件的diff、接口及帧/RC4路径，生产编译和修改文件reuse由总入口统一执行；没有启动监听、访问数据库或部署。随后用户授权测试/部署，总入口统一编译和运行相关测试，以下记录不能混作真实客户端验收。

2026-10-14定向测试第一轮`work/exports/mmo-pipeline-test-deploy-20261014/pipeline.json`确认连接新组、加密写失败、聊天隔离、公共货币、面板及玩家通知组通过。新`ConnectionPipelineTests`实际覆盖真实RSA/已知RC4向量、可靠接纳与实际写出的区分、固定帧复制、FIFO/原子组、捕获Flush前缀、producer取消/有损资格、慢连接隔离、原子预算拒绝、半header/payload消费取消、EOF、输入溢出及停读后输出排空。

测试发现两处生命周期适配问题并已修源码：统一`zone-request`的closing拒绝意外挡住原有退出Confirm/Cancel/Request防重，改按公共`IsLifecycleMessage`使用`zone-lifecycle`；closing仍允许该类无修改收尾，disposed输入及普通资产请求仍拒绝。World退出测试原要求持World gate等待scene/socket，现改验证同一pending `SelectionReturn`、门可立即取得、重选不越过标记、准确旧lease及完整实包顺序；`recheck.json`确认该组通过。GM测试文字匹配实际“已排入发送队列”，原33字节包、actor、寿命及尾字段断言保留。

退出组继续定位到旧SyntheticExitTarget缺少`CandidateCombat`，`recheck.log`明确拒绝`ordinary-target-effect-sources-unqualified`。测试补充显式攻击/间隔/防御/Dodge模板及公共Biology core资格预检，保留延迟攻击必须成功接纳、退出后不能提交命中或资源写入的断言；没有放宽生产资格。这两组后续结果由总入口定向复验，本记录不提前宣布通过。

待集中测试：

1. 正常游戏多来源发送的帧/RC4序列；批次不能插入中间，选人/初始化/菜单迁移的真实客户端顺序。
2. 慢socket、可靠组/字节满、在途组计费、2秒队列龄与5秒写期限；只关闭有关连接，已提交业务不得重做。
3. `FlushAsync`捕获前缀后继续发送、合并边界、正常Dispose及强制Abort；部分写失败不能推进完成水位或返回Drain成功。
4. 有损聊天在入队后取消/改变generation/退场，RC4前拒绝；已经开始的写不受producer退休取消影响。
5. 大场景初始视图及连续战斗广播是否在默认预算内；若需调预算，以实测合法批次决定，不丢可靠帧或无限扩容。
6. 队列/引用在断线、失败、重连、正常退出后回收；排空失败诊断、帧复制隔离及外层发布基线一致性。
7. 读包拆分、partial header/payload、消费等待取消、EOF与溢出；始终唯一RC4 reader，可靠输入不丢/不换位，队列与当前帧计费不越界。
8. slow handler/PG等待时A连接继续有界读取，B连接/场景仍独立；自动迁移只保留原receiving任务，断线停pump不重新执行已接纳业务。
