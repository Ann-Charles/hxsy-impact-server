# AzerothCore 架构源码研究与 HXSY 借鉴边界

**当前HXSY方向（2026-10-14）**：按用户最新决定采用[Gateway/Login/Game/Map/Archive五服务独立部署](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，先定方案、另行实施。Game负责角色资产与永久属性，Map负责场景实时状态，Gateway负责外部连接，Login负责认证，Archive统一业务PG。原角色/场景同Game建议已退役；现有同进程共同提交仅是迁移基础，不能充当Game/Map跨进程一致性证明。五服务目标尚未因本研究实施、切换或验收。

日期：2026-10-14。范围：用户指定的 AzerothCore 仓库架构学习；本轮只研究源码和记录结论，不改变 HXSY 架构决策、业务实现、数据库或部署。

## 1. 来源与结论等级

- 官方仓库：[azerothcore/azerothcore-wotlk](https://github.com/azerothcore/azerothcore-wotlk)。研究基准为 master 提交 `aa8a04c82ffc315277e93e937b4e6a0d7a6aba58`，提交时间 `2026-10-14T01:17:19Z`；后续链接固定到此提交，不依赖 master 漂移。
- 本地浅层源码快照：`work/references/azerothcore-wotlk-20261014/`，Git 忽略；稀疏读取 `src/server/`、`src/common/` 等目录，未下载完整 SQL 历史。该源码参考与 Impact/V15 样本独立。
- **已确认**：下文注明文件、函数和行范围的静态调用链与默认配置。
- **借鉴建议**：基于上述源码和 HXSY 当前代码/方案的工程判断，尚未因本研究接入实现。
- **待验证**：实际线程时序、吞吐、故障恢复、完整 cluster 行为及真实客户端表现。本轮未编译、安装、运行或压测 AzerothCore，也未运行 HXSY 测试。
- AzerothCore 的协议、WoW 数值和资料字段不能作为 Aura Kingdom Impact 的证据。当前 Impact 协议和游戏定义仍按现有 MCP/资料库规则研究。

核心判断：值得学习其“接收队列 → 分执行上下文消费 → 地图推进 → 可见性/变化发布”和“公共能力 + 内容脚本”结构。HXSY按五服务目标复用角色顺序、场景推进、固定批次与确定提交回执；Game/Map间另按最新方案建立固定提案、预约、唯一决策与共同完成证明。AzerothCore默认auth/world两宿主是下文的源码事实，不是我们的五服务部署依据或现成实现。

## 2. 默认进程和数据库结构

已确认：`authserver` 与 `worldserver` 是独立宿主；worldserver 内包含会话、玩家、地图、副本、战斗、AI、脚本和数据库工作线程。地图工作池不是独立 MapServer 进程，也没有为每个 Player 建独占线程。

```mermaid
flowchart TB
    Client[WoW 客户端] --> Auth[authserver 认证与 Realm 列表]
    Client --> Net
    Auth --> LoginDB[(Login MySQL)]
    subgraph WS[worldserver 进程：默认非 cluster 模式]
        Net[网络 IO / WorldSocket] --> Queue[WorldSession 接收队列]
        Queue --> W[世界会话阶段]
        Queue --> M[地图会话阶段]
        W --> MM[MapMgr 调度]
        MM --> MU[MapUpdater 工作池]
        MU --> M
        M --> Runtime[Player / Unit / Creature / Spell / AI]
        Runtime --> Vis[可见性与对象变化汇总]
        Vis --> Send[发送队列 / 网络 IO]
        Runtime --> DB[数据库工作池与事务]
    end
    Send --> Client
    WS --> LoginDB
    DB --> CharDB[(Character MySQL)]
    DB --> WorldDB[(World MySQL)]
```

worldserver 启动注册 Login、Character、World 三类数据库，authserver 注册 Login。三类数据库表示职责，不等于三台机器。worldserver 直接连接数据库；DB worker 是进程内执行者，不是独立 Archive。

源码证据：

- [authserver Main.cpp](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/apps/authserver/Main.cpp#L222-L244)：`StartDB` 注册 Login。
- [worldserver Main.cpp](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/apps/worldserver/Main.cpp#L442-L451)：`StartDB` 注册三类数据库。
- [WorldSocketMgr.cpp](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSocketMgr.cpp#L51-L79)：网络监听和网络执行配置。

**可选 cluster 必须单列**：本提交存在 ToCloud9 对接与角色重定向，配置明确标为实验功能，`Cluster.Enabled=0`。不能说该版本完全没有 Gateway/多 worldserver 支持，也不能把默认架构画成已启用集群。本轮只核其开关与一次保存完成后重定向的链，未研究外部 ToCloud9 工程及完整集群恢复。

证据：[cluster 配置](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/apps/worldserver/worldserver.conf.dist#L4911-L4928)、[重定向保存回调](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSession.cpp#L1612-L1649)。

## 3. 输入执行链：网络接收与玩法执行分离

普通已认证玩法包的实际链：

```text
WorldSocket::ReadDataHandler
  → WorldSession::QueuePacket
  → 会话接收队列
  → WorldSession::Update(diff, PacketFilter)
  → 状态/频率检查
  → opcode handler
```

PING、认证、KEEP_ALIVE 有专属接收处理，不能把“普通玩法排队”推广为所有包都只入队。Opcode 元数据同时包含会话资格和处理上下文：`PROCESS_THREADUNSAFE` 走世界会话阶段，`PROCESS_THREADSAFE` 在玩家已入世界时走地图阶段，`PROCESS_INPLACE` 由过滤器允许通过。名字表示该核心规定的上下文，不能据此把任意 handler 并发执行。

`World::Update` 先更新世界会话，后调用地图更新；`Map::Update` 逐地图玩家调用同一 session 的地图过滤器，再推进 Player/实体。这是阶段化处理，不是两个 worker 随意同时改同一玩家。

接收队列的 `next(result, checker)` 只检查队首，不跳过不合适的包；遇到另一上下文的队首会退出当前消费阶段。因此上下文过滤也可能导致队首等待。会话更新还有处理数量阈值与 AntiDOS；数量阈值不能当队列容量，也不能当耗时预算。

源码证据：

- [WorldSocket.cpp:403–498](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSocket.cpp#L403-L498)：网络特殊包、认证检查与普通包入队。
- [WorldSession.cpp:66–106](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSession.cpp#L66-L106)、[385–607](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSession.cpp#L385-L607)：执行上下文、handler 调用、限额及退出阶段。
- [LockedQueue.h](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/common/Threading/LockedQueue.h#L100-L123)：队首过滤；本类 `add` 未见容量限制，不据此宣称全网络具备有界背压。
- [World.cpp:1225–1254](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/World/World.cpp#L1225-L1254)、[Map.cpp:436–455](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Maps/Map.cpp#L436-L455)。

借鉴：为我们的命令显式说明角色资产、场景、共享归属和生命周期依赖，保留接收序号与有界准入。五服务目标中，Gateway接收/路由，Game消费角色命令，Map消费场景命令；复用现有调度/队列机制，按依赖释放运行槽，不能只贴“线程安全”标签或越过同角色前序。现有共同提交的线程授权和委托不得传过服务边界。

## 4. 地图与副本推进：并行任务 + 每轮等待

调用链：

```text
WorldUpdateLoop → World::Update → MapMgr::Update
  → 调度基础地图任务
  → MapInstanced::Update 再调度副本任务
  → MapUpdater worker → Map::Update
  → pending_requests 归零 → MapMgr 执行 DelayedUpdate
```

`MapUpdater` 使用公共 worker 队列，线程数由配置决定；`MapMgr` 的更新步骤区分普通地图、战场和副本，传入实体更新时间与会话时间，不宜简化成所有对象永远同频更新。副本是独立 Map 对象与实例 ID，仍在同一宿主内。

**实际边界**：`MapMgr::Update` 调度后调用 `m_updater.wait()`；所有待处理任务归零才继续。因此地图可以并行计算，但慢任务仍可能延长这一轮世界循环。不能用它证明“慢地图不会影响其他地图”。默认模板 `MapUpdate.Threads=1` 是候选配置，不是实际运行数，更不是人数容量证明。

证据：[MapMgr.cpp:251–299](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Maps/MapMgr.cpp#L251-L299)、[MapInstanced.cpp:44–78](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Maps/MapInstanced.cpp#L44-L78)、[MapUpdater.cpp:93–192](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Maps/MapUpdater.cpp#L93-L190)。

研究时核对的HXSY [SceneTickScheduler](../../../../src/server/Shared/Impact.Gameplay.Core/Scenes/SceneTickScheduler.cs) 是每场景一个不重叠异步 worker，没有每轮全场景 join；它是后续Map服务应复用的迁移基础，不表示Map宿主已经拆出。保留这个边界，学习地图内推进顺序、延迟移动/删除和生命周期整理，不退回全地图屏障。同一Map进程仍共享线程池/CPU/GC，实际隔离与同图热点继续集中验证。

## 5. 玩家与场景状态：Player 是运行实体，不是分布式 Actor

Player 继承实体能力并与 WorldSession、Map 建立引用；其 Update 由所在地图驱动，技能、事件、恢复和保存计时跟随运行更新。退出由世界会话阶段执行，保存后清理渠道/社交/地图引用，最终删除玩家实体。

冷登录通过 `LoginQueryHolder` 汇总读取并由 `DelayQueryHolder` 异步完成，再 `LoadFromDB` 和入世界；不是每个动作重新加载整份玩家。这说明加载与在线运行职责分开，但它仍是可变 C++ 对象体系，没有在已读路径中体现我们完整的 owner/epoch/资产序号/保存前缀模型。

证据：[CharacterHandler.cpp:783–815](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Handlers/CharacterHandler.cpp#L783-L815)、[退出链](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSession.cpp#L798-L877)。

借鉴实体生命周期和入/离地图顺序；HXSY五服务目标分别由Game持角色资产权威、Map持场景实时权威、Gateway持连接发包基线，Login会话、角色owner、scene lease及连接generation分别建模。跨服务只传固定值与带版本的视图，不把全部状态塞回Session或复制一份可写背包/Player。

## 6. AOI 与同步：空间候选、可见关系、变化汇总

已确认三个相关但不同的机制：

1. 地图按玩家及视点标记附近 cell，管理需要更新的实体列表；这是世界推进范围。
2. `UpdateVisibilityOf` 根据已知对象与检测条件生成进入视野的创建、离开视野的移除，并维护双向可见引用；还存在区域级远可见对象，不能只理解成固定九宫格。
3. `Map::SendObjectUpdates` 消费变化对象集合，按玩家汇总 `UpdateData` 后构包。实际发送由 `WorldSocket::SendPacket` 入发送队列，网络 Update 再组织加密/输出。

证据：[Map.cpp:478–529](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Maps/Map.cpp#L478-L529)、[PlayerUpdates.cpp:1708–1737](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Player/PlayerUpdates.cpp#L1708-L1737)、[GridNotifiers.cpp:36–89](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Grids/Notifiers/GridNotifiers.cpp#L36-L89)、[Map.cpp:1730–1756](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Maps/Map.cpp#L1730-L1756)、[WorldSocket.cpp:166–216](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Server/WorldSocket.cpp#L166-L216)。

借鉴：Map场景提交后产生变化集，可见性决定订阅者，Gateway再经每连接输出发布。跨Game/Map的组合结果须取得共同完成证明，后续依赖事件不能抢先发布。合并可以覆盖为最新状态的更新；施法起止、死亡、拾取、物品通知等有顺序语义的事件保留准确前缀，不能把所有消息都覆盖成最后一包。创建/删除次序、实体 incarnation、进场全量基线仍按 Impact 协议实现。

## 7. 战斗、AI、副本与脚本边界

已确认调用链：场景更新非玩家实体 → `Creature::Update` → 当前 AI 的 `UpdateAI(diff)`；AI 选择攻击时间/目标并调用公共施法能力。玩家施法包从 `HandleCastSpellOpcode` 进入 Spell 对象的准备链；Unit 更新先推进对象事件，再更新技能，源码明确该顺序影响完成状态清理。

内容脚本通过 `EventMap` 表达阶段和计时；本轮用骨髓领主脚本核对 `events.Update`、取到期事件与公共施法调用，仅用于证明模式。副本 `SetBossState` 校验状态变化，更新首领状态、保存，再更新门和相关怪物；`InstanceScript::SaveToDB` 序列化实例进度并排入数据库执行。该保存不等于归档整个场景实时内存。

ScriptMgr 按 Player、Unit、Map 等职责提供 hook，内容代码能复用核心能力；hook 在调用者上下文同步执行，不能把可扩展性理解成自动隔离耗时或异常。

证据：[Creature.cpp:897–908](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Creature/Creature.cpp#L897-L908)、[SpellHandler.cpp:386–559](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Handlers/SpellHandler.cpp#L386-L559)、[Unit.cpp:510–548](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L510-L548)、[首领脚本](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/scripts/Northrend/IcecrownCitadel/boss_lord_marrowgar.cpp#L158-L260)、[InstanceScript.cpp:406–441](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Instances/InstanceScript.cpp#L406-L441)、[Map hook](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Scripting/ScriptDefines/AllMapScript.cpp#L249-L253)。

借鉴：AI 决策、通用战斗结算、副本进度、死亡奖励分别负责，通过公共事件和能力衔接。HXSY 继续依据 Impact 宏类型与资源类别实现整类能力，不能复制 WoW 首领 ID/技能常量作为成功例外，也不能由 AI 和奖励各结算一次死亡。

## 8. 保存链：入队、执行结果与持久回执必须区别

普通角色保存实际链：

```text
Player Update 保存计时 / LogoutPlayer
  → Player::SaveToDB
  → 同一角色事务收集主记录、背包、任务、技能、光环等
  → DatabaseWorkerPool::CommitTransaction
  → TransactionTask 入队
  → DB worker 执行数据库事务
```

`CommitTransaction` 返回 void，调用只是入队；`AsyncCommitTransaction` 另返回 future/callback，事务执行成功或失败后给 bool；`DirectCommitTransaction` 同步获取连接执行。源码对世界/地图同步查询设置告警，但它不是编译期禁止直接 SQL 的边界。

默认配置 `PlayerSaveInterval=900000`，即 15 分钟；另外存在事件触发的局部保存及退出保存。这个模板值不能当实际服配置，也不能照搬为我们五秒合并或损失窗口。主保存聚合大量子记录，但 pet 等另有保存调用，不能宣称所有关联资产都在同一个事务。

普通退出调用 SaveToDB 后继续移除 Player 和发 LogoutComplete，没有在这一条已读链上等普通保存的确定提交回执。另一个 cluster 重定向路径使用 AsyncCommitTransaction 完成结果再回复；两条语义必须分开。

尤其 `_SaveActions` 在把 SQL 追加到事务时就清除对应变化标记；这类设计不满足 HXSY “Committed 才推进准确保存基线”的要求。这里是已读局部机制的差异，不是对整个 AzerothCore 恢复机制的完整缺陷审计。

证据：[PlayerStorage.cpp:7238–7305](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Player/PlayerStorage.cpp#L7238-L7305)、[变化标记处理](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Player/PlayerStorage.cpp#L7335-L7375)、[DatabaseWorkerPool.cpp:258–334](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/database/Database/DatabaseWorkerPool.cpp#L258-L334)、[Transaction.cpp:96–177](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/database/Database/Transaction.cpp#L96-L177)、[配置](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/apps/worldserver/worldserver.conf.dist#L1799-L1833)。

数据库关闭走 queue Shutdown 再退出异步连接/worker，可学习生产者停止后排空的顺序；但队列空、worker 退出或 bool future 不能代替跨进程持久 BatchId/hash 回执及 Unknown 解析。

HXSY按[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)保留存档契约：Game固定角色资产结果与保存前缀，Map固定场景结果/自然来源，Archive执行唯一共池事务；Received/Queued不算成功，Committed才确认准确持久前缀。Game/Map普通跨域操作使用方案中的有界内存协调与异常范围退休，严格业务使用Archive持久恢复根，两者不能混称零损失分布式事务。退出/停服解析未定结果并最终保存，Archive最后停止。不能将C++ SQLTransaction、Player指针、C#线程授权或callback传过IPC。

## 9. 对 HXSY 的采用顺序与不采用项

以下机制按最新五服务目标安排借鉴；它们仍是待实施建议，不能据此宣称宿主拆分或跨进程一致性已经完成：

| 优先级 | 可采用的机制 | 对应现有入口与必要边界 |
| --- | --- | --- |
| 1 | 按状态/依赖声明命令执行上下文 | Gateway有界接收/路由，Game角色顺序和Map场景顺序分别负责；跨域按固定提案与共同完成协调，不增加RMI白名单锁 |
| 2 | 场景内确定推进顺序与延迟删除 | Map复用SceneTickScheduler/SharedScene；事件、技能到期、伤害/死亡、移除/可见性顺序明确，保留无全场景join |
| 3 | 可见关系与变化集统一发布 | Map生成投影、Gateway复用每连接有界出口；合并状态，可靠事件保序，组合结果先于后续依赖事件 |
| 4 | AI/内容阶段调用公共能力 | Map复用技能/Buff/AI能力，Game按固定死亡来源接奖励；同类能力按Impact规范资料实现，不复制内容ID |
| 5 | 统一加载、保存与退出生命周期 | Login认证后Game经Archive加载，Map建立实际lease、Gateway确认路由；固定批次/owner/epoch/hash/receipt与严格恢复保留 |
| 持续 | 分阶段指标 | 接收年龄、命令等待、场景执行、发布/发送、存档队列/事务/回执分别观测，人数不替代延迟数据 |

不采用：每轮全部地图等待、Gateway/Login/Game/Map直接业务PG、以入队或清脏当持久完成、把同进程原子提交当跨进程保证、从配置线程数推算百人容量、引入实验ToCloud9集群作为五服务前置、复制WoW协议/算法/字段或特定ID。

Gateway/Login/Game/Map/Archive独立部署来自用户明确决定；AzerothCore研究只为各职责内部提供实现参考，不替代最新方案，也不构成更换引擎、重写为C++或引入Orleans等框架的决定。其默认worldserver包含地图线程池，不能被描述为已经提供我们的独立Map服务或跨域完成协议。

## 10. 本轮交付与后续验证

- 完成来源固定、默认宿主、输入路由、地图/副本调度、玩家加载退出、AOI/同步、战斗/AI/脚本和普通/异步事务保存链的源码核对。
- 在 HXSY `docs/findings/` 记录结论，补文档导航与目录入口；下载的外部源码仅放 `work/`，不进入 Git。
- 仅文档格式/来源链接与本地文件检查；没有业务源码变更，不编译、不跑服务端回归、不开数据库、不调用 IDA、不部署、不提交或推送。
- 五服务迁移另行实施，需集中验证真实宿主/依赖隔离、同角色多来源顺序、慢图/同图热点、Game/Map决策/Applied/Finalize断链与代次、可见创建删除次序、可靠事件保序、离线最终保存及Archive Unknown/重复回执恢复。外部核心源码存在相关机制，不表示我们的五服务实现、完整协议或百人容量已验收。
