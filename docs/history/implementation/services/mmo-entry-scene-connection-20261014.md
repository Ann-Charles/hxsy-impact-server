# MMO 改造：角色入口、场景共同提交和连接流水

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

后续2026-10-14 14:32：[相关测试与Game部署已完成](../../validation/mmo-pipeline-test-deployment-20261014.md)，24组最终通过、PID18796端口/health正常；百人同图延迟与短窗口隔离、最终DLL压力及实机仍待确认。下文“未运行/未部署”是本页初次交付时的范围，不能当作后续运行状态。

日期：2026-10-14。承接[首批基础](mmo-foundation-first-batch-20261014.md)，按用户本次要求继续接线[底层方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)P2、P3、P4。仅生产增量编译和修改文件检查；未运行测试、服务或数据库。本页是实际源码实施范围，不把整个P2—P6宣布完成。

## 角色操作入口

[统一门面](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/CharacterAssetCoordinator.Commands.cs)建立准确账号/角色/epoch命令，所有下列来源复用同一scheduler、原资产算法、资格、自然来源和批次。原同步公开Store仍用于内部受控步骤及兼容阶段，不另建业务数据权威。

| 已接来源 | 路径及边界 |
| --- | --- |
| 已实现Zone请求族 | [HandleAsync](../../../../src/server/Services/Impact.Game/SceneCompatibility/ZoneSession.cs)：复制待处理reader，保留实际连接代次/接收序号，统一角色准入后执行；未知消息继续原捕获入口，不等资产事务 |
| 在线GM状态修改、发物、表现 | ExecuteGmAsync、GrantGmItemsAsync、ExecuteGmPresentationAsync；纯status观察及聊天观察仍读取已发布状态，不进入写队列。聊天是现有有界lossy出口，不变成资产操作 |
| 成长回调 | CommitPlayerProgressAsync进入受控角色Storage lane，旧存储/场景预约和共同提交复用；同owner已在真实turn内的子步骤内联，不能持一个owner等另一个owner |
| 在线商城 | LocalServer的在线Purchase转角色入口；Claim通过原Zone统一入口，PG订单/钱包/额度与DeliveryId事务仍保留；离线/未入场World生命周期和目录读取仍是旧适配，后续纳入Archive |
| 恢复、任务及事件维护 | 每次维护进入角色准入；任务观察从原未受控Task.Run改为detached启动后重新排入Storage lane，重新加载在角色异步步骤内；地面存储维护仍在session/scene门外 |
| 死亡奖励接纳 | [原dispatcher](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/DeathRewardDispatcher.MemoryQuests.cs)的内存提案进入同一角色队列；当前同owner同步步骤可内联，慢前序detached后另接准入。保留原root、固定掉落、死亡incarnation、任务与物品的同批接纳，不能因排队重新roll |
| 正常退出内存checkpoint | 位置、持久效果/已产生事件及Fury清理的最后内存阶段进入同一入口；场景准确lease退休后最终存储继续旧流程。故障owner不能经strict预约、同步交易或Detach释放PG归属 |

[异步过渡adapter](../../../../src/server/Services/Impact.Game.Runtime/Commands/CharacterCommandLegacyCoroutine.cs)使用专属SynchronizationContext，每个捕获的await续段回投原FIFO头，并取得新ThreadStatic turn；外部等待不占CPU工作者。它明确标识LegacyCoroutine，不假装旧SQL是纯typed步骤。CPU与LegacyStorage各有独立固定工作者（后者候选4个），同角色跨lane仍保序；旧同步PG不占全部实时CPU工作者，PG本身容量仍受原池/预算约束。

一次旧协议处理可能先接纳奖励、再购买/恢复，故operation与内部commit身份分层：legacy每笔实际资产安装记录单调AssetSequence和内部commit ordinal/count；typed prepared模式保留一次资产接纳。最终Executed/ExecutedFailure仅表示处理执行结果，不能充当PG Committed或客户端收到的证明。默认64个续段及预留字节预算见[角色模块](mmo-character-entry-scheduler-20261014.md)。

跨ConfigureAwait(false)外逃不会得到写权；只读/存储元数据的await可以不捕获角色ctx，真实游戏写续段必须回投。保存、补ID、场景广播及恢复loop从公共StartDetached启动，不绑在已经完成的请求ctx；后台真正改资产再进新owner入口。

## 交叉等待与关闭修复

1. 严格旧入口若在队首等待尚未完成奖励，其奖励接纳可能排在它后面。公共EnterAssetOperation在任何业务接纳前收集准确依赖，结束这次未接纳尝试；外层在队列外等待原task，保留同一输入及来源，再重新准入/资格核验。已有接纳标记时禁止这类重放；不跳过已接纳head、不换奖励root。
2. 同步EnterTransaction原本等待FlushEntry，而FlushEntry默认await会把保存完成续段排回被同步阻塞的turn。该纯存储元数据等待改ConfigureAwait(false)，Save/Refill启动也detached；不把业务写权改成可传播AsyncLocal。
3. 当前handler里的业务拒绝/运输结束传播原错误，ExecutedFailure保留真实接纳信息，不把普通拒绝永久隔离角色。PG CommitUnknown和未分类严重错误继续隔离；其正式恢复仍在后续P5/P6，不能通过清故障标记继续写。
4. scheduler关闭先拒绝新准入、取消证明未开始的尾项；已开始async头保留ctx、await与真实finally的回投，在有界截止内排空。超期或faulted owner使关闭失败，真实头/任务/归属保留，不Finish一个ShutdownUnresolved来冒充已停止。Coordinator仅允许已有准确turn必要收尾，命令关闭失败不进入Flush/Release。

## 场景共同提交

[SceneMemoryCommitAuthority](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SceneMemoryCommitAuthority.cs)把实际SceneInstanceKey、ScenePlayerLease、incarnation和有关属性依赖绑到一次proposal/receipt。纯资产、profile、目标工具、效果checkpoint、已产生事件、内存效果图等10个源码文件接同一内核，详见[场景记录](mmo-scene-commit-foundation-20261014.md)。

角色完整提案计算在场景门外；提交在持角色授权时只TryEnter场景门，忙或有关资格过期在接受前明确拒绝，不能持角色门同步等场景。工具目标/距离、事件前缀、属性与效果参与者重验；共同提交完成后读取receipt，不根据全场景version使B的无关操作废弃A。

效果图沿用实际参与者reservation和固定结果Rebase，不重抽Once结果。健康Rebase复用公共helper同时更新Source/Target属性帧，保持固定变化；profile在Buff回收及End/child健康动作之后读取最新HP，再走公共成长规则，0不会因旧prepare值复活。接受后异常隔离有关参与者，不返回普通false供上层重新消费。

复杂属性工厂、效果图扫描/未来帧预编译仍保留已有可信核；Snapshot/世界推进的全面分离、技能所有来源typed依赖分段仍未全部完成，不能说所有CPU已移出场景门。

## 连接流水

[GameConnection](../../../../src/server/Shared/Impact.Client.Protocol/Transport/GameConnection.cs)在RSA/RC4握手后显式启用唯一接收泵。网络读取/解密不再等业务Handle完成，ReceiveAsync只消费有界FIFO；每连接64帧/1MiB预算包含解码帧及上一已交付帧。消费等待取消不重启半包/RC4，可靠溢出只终止该连接，不丢包继续错位。详见[连接模块](mmo-connection-pipeline-20261014.md)。

输出统一单writer；SendAsync表示可靠接纳，SendBatchAsync表示完整组接纳，预算包含正在写的帧。库存、Buff、货币、属性面板和选人列表等公共publisher完整接纳后才推进基线；队列超限、过龄或部分写失败仅关闭该socket，不重新执行业务。TrySendAsync的lossy资格在RC4之前检查，结果仍表示实际write或丢弃。相邻小可靠帧可合组，但不重排；默认256组/1MiB、2秒龄、5秒写/排空期限仅候选，尚无容量验证。

初始化在角色ticket/session门释放后显式Flush真实前缀。退出/自动迁移先预约准确World selection，门外完成旧Zone退休及输出前缀排空，再重验World/账号/角色，按原S23181→S60647顺序接纳并门外Flush。冲突World请求在门外等待该预约。已断开的旧Zone不能宣称送达，未发出的投影在重登入场重建；持久结果不重授。GM表现与发物状态改queued，不再把入队当sent。

接收解密/可靠输出流水已实际接线；业务请求当前仍按角色FIFO完成，未任意并发所有handler。同角色严格等待仍可能挡住后续有关操作，纯移动的独立scene dependency route、typed Prepare/CPU分段及完整连接业务流水仍需后续收口，不能宣称全部同角色head-of-line问题已经解决。

## 检查及待集中测试

仅Impact.Server必要增量编译，共享Contracts随引用构建；0警告、0错误，最终日志`server-build-final.log`。Archive实现未变化，沿用首批编译，不重复编译或运行。40个选定源码reuse通过；实际接收序号接线的末次小修改仅再检查2个有关文件通过，记录`server-reuse-final.log`。40源码/11文档的冲突/空白/末尾换行、1306个相对引用和选定diff检查通过。`work/exports/mmo-entry-pipeline-20261014/selected-files-check.json`保存完整清单、各源码hash及最终程序集hash，`server-reuse-check.log`保存公共入口检查；不是行为测试结果。

未编译测试项目、运行功能/协议/并发/压力/故障注入、访问PG/SQLite运行数据、执行IDA、迁移/备份或部署。原2026-10-13集中压力未通过结果保持；当前源码保护不等于百人容量或实机验收。所有待测均待用户安排的集中阶段：

- 同角色跨Zone/GM/World/维护/奖励FIFO、跨lane顺序、多await/多子commit；A慢PG时B的CPU步骤和其他连接仍能继续，真实PG饱和单独计量。
- strict依赖在当前head后方、先奖励再购买/领取、自动任务观察、保存/补ID、cold load与epoch更换；接受前才能重新准入，接受/提交后运输失败不可重做。
- 原装备、道具、箱包、任务、成长及自然防重/限购保持；商城订单与wallet/额度/领取原子性、无稳定客户端key的重复购买边界。
- 场景busy/过期lease/目标替换、有关与无关属性变化、事件前缀、工具移除、效果participants/固定Once；prepare期间受击、Buff End/child死亡与临时最大HP变更。
- 输入取消/EOF/部分帧/预算，输出批次全有全无、慢socket/年龄/半帧失败、RC4连续性、取消lossy帧不推进cipher；大地图初始和多人刷新预算实测。
- 初始化、正常离线、菜单返回/自动迁移两socket顺序、World预约期间重选/关闭、已关闭旧Zone重建；GM queued状态与B端提示兼容。
- 未开始取消、已开始外部等待及未知提交、停服超期后的真实finally/归属保留、quarantined拒绝strict/HP/final detach；完整恢复及Game/Archive生命周期留P5/P6。

业务PG仍由当前本地适配执行，独立Archive继续PersistenceReady=false；没有故障回退、新同步WAL、第二权威或新数据库。后续沿整类入口补P3/P4依赖，再统一迁PG执行/owner/receipt恢复与所有消费者，避免逐功能私接另一条存档路径。
