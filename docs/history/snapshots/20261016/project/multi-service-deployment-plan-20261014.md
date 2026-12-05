# 五服务拆分与独立部署方案

日期：2026-10-14。状态：**S1公共契约/工程与S1b五宿主/公共生命周期已实施，实际范围见[工程基础](../../../implementation/services/five-service-s1-engineering-foundation-20261014.md)及[宿主基础](../../../implementation/services/five-service-host-lifecycle-foundation-20261014.md)。Gateway/Login首批业务及Game角色入口已接源码，见[Gateway/Login](../../../implementation/services/five-service-gateway-login-business-migration-20261014.md)和[Game迁入](../../../implementation/services/five-service-game-business-migration-20261014.md)。S5共同协议及核心Map场景迁入范围见[Map记录](../../../implementation/services/five-service-map-business-migration-20261014.md)；后续[事件积压容量及五服务发布](../../../deployments/five-service-event-capacity-deployment-20261015.md)已完成首次五宿主运行切换和健康确认；全部原生业务收口、PG原语纯化与集中玩法/恢复/容量验证尚未完成。**

用户决定：从此前“角色/场景同 Game、存档独立 Archive”的选型，改为 Gateway、Login、Game、Map、Archive 五个独立服务，便于分别构建、发布、部署和重启。用户随后明确“先把完整拆分方案定下来，再安排实施”。本页取代旧方案的进程划分及同进程共同提交前提；旧方案的静态资料、资产归属、固定结果、防重、保存水位、PG 事务和开发期验证约定继续适用。

本页是目标设计，不代表工程已经创建、运行已经切换或容量已经验收。迁移前继续使用现有运行路径与有效保护，不把旧 handler 直接搬到多个进程并发执行。

## 当前参考与文档优先级

用户最新指定 **AzerothCore 为架构参考对象**，已确认的固定源码基准和借鉴边界见 [AzerothCore 研究](../../../research/azerothcore/azerothcore-architecture-study-20261014.md)。参考其执行上下文、地图推进、AOI/变化发布、公共能力与内容脚本、异步存档分工；本项目的五服务职责仍以本页为准，不能把自己的拆分目标写成 AzerothCore 已有的部署形态。

本页是当前架构与部署方案的唯一入口。旧单进程、底层初稿、Game/Archive 两宿主目标及已完成的 PG 迁移计划移入 [历史方案目录](../../../README.md)，不再作为现行约定。普通异步与严格持久化分级、在线 HP 内存权威、数据驱动复用以及开发期验证规则由各专项约定继续维护。

此前 Orleans/Akka.NET 等框架比较保留为历史选型分析，不代表已采用或需要安装。既有角色、场景、协议、资产与 Archive 成果继续复用；本次文档清理不改变代码、数据库或运行服务。V15 已确认的游戏业务参考和 Impact 当前协议/资源证据保留。AzerothCore 的 WoW 协议、数值、ID、表布局和存储选型不能替代当前 Impact 映射。

## 1. 最终部署形态

```mermaid
flowchart TB
    Client[Impact 客户端 / 本地登录器] --> Gateway[Gateway 独立网关]
    Gateway --> Login[Login 独立认证服务]
    Gateway --> Game[Game 独立角色业务服务]
    Gateway --> Map[Map 独立场景服务]
    Login --> Game
    Game <-->|场景准入 / 固定提案 / 完成结果| Map
    Login --> Archive[Archive 独立存档服务]
    Game --> Archive
    Map -->|实例进度 / 必要最终场景记录| Archive
    Archive --> PG[(现有 PostgreSQL)]
    Admin[现有 GM 工作台] --> Game
    Admin --> Map
    Admin --> Archive
```

五个独立 .NET 8 宿主，各自拥有进程身份、完整构建目录、运行副本、配置、日志、健康状态与启停入口。第一阶段同机 loopback 部署，初始一个 Gateway、一个 Login、一个 Game、一个 Map、一个 Archive；Map 按地图/实例权威隔离，以后可启动多个 Map 进程。单服不是单进程，五个服务也不要求五台机器。

Gateway 可按已确认路由直接向 Map 送实时命令，不让每次移动/施法都经过 Game 再转发。Game 仍负责角色生命周期、资产资格及 Game/Map 跨域操作。拓扑没有外置 MQ、服务网格、额外数据库、每玩家线程、每地图必建进程或每项玩法微服务。

首阶段只支持单 Game 权威。多 Game 分片与自动接管不在本轮目标内；其涉及跨负责人协调及异常恢复依赖闭包，不能仅复制一个 Game 进程就启用。

## 2. 服务职责与唯一状态归属

| 服务 | 唯一负责 | 不负责 |
| --- | --- | --- |
| Gateway | 外部连接、原生帧/加解密、接收序号、登录/World/Zone 关联、路由代次、限流背压、可靠发送与连接基线、断线通知 | 背包、HP、技能算法、数据库、自行决定角色/地图接管 |
| Login | 账号认证/本地登录策略、登录会话、内部授权证明与失效、认证频率限制 | 在线角色资产、地图 Tick、共享钱包、业务 PG 直连 |
| Game | PlayerActor/角色命令顺序、背包/装备/成长/任务/技能习得/外观、永久属性、普通资产规划、商城玩家资格、账号共享资产协调、自然来源防重、角色加载/退出/切图、跨域操作决策和保存水位 | 玩家 socket、地图实时实体、在线 HP 定时入库、业务 PG 连接池 |
| Map | 地图/副本实例、实体 incarnation、位置/移动、实时 HP、施法/在线技能 CD、临时 Buff/职业资源、AI/仇恨/战斗结算、AOI、地面掉落与实例运行阶段、场景命令顺序 | 第二份可写背包/钱包/任务、重新发放 Game 已接纳奖励、玩家 socket、业务 PG 直连 |
| Archive | 全部业务/商城 PG 读写与唯一受控池、固定批次、严格事务、归属租约、ID 段、回执/恢复根、业务配置、持久实例进度、最终保存 | 游戏 Tick、实时 HP 权威、内容随机重算、跨进程 callback/SQL/事务对象 |

Game 拥有永久角色真值；Map 可以缓存带 revision/hash 的不可变装备/技能/派生属性视图，不能扣同一份库存。Gateway 持发包基线，不能通过自己的缓存决定资格。Login 的 account session、Game 的 character owner、Map 的 scene lease 和 Gateway 的 connection generation 分别建模。

普通技能在线 CD/施法期限归 Map，物品消耗/CD 资格及恢复投影归 Game；同时影响两者时使用第 6 节共同协议。账号钱包、共享仓库、公会等按真实 owner 协调，不能复制进每个 PlayerActor。商城运营持久编辑在 Archive，玩家购买资格与在线差量安装在 Game。

永久成长与装备变化由 Game 的公共属性算法生成新视图；Map 安装后按公共规则合并最新 HP/Buff/职业资源，保存 ACK 不能把旧整份 Profile 覆盖在线状态。跨域组合读使用共同完成身份；无法得到一致版本时返回忙/等待自己的结果，不拼接两个不同时刻的视图。

## 3. 当前源码、应保留成果与真正需要拆开的区域

本轮核对到的源码基础，不视作当前部署确认：

| 现有入口 | 后续归属与处理 |
| --- | --- |
| `Hosting/LocalServer.cs` | 当前集中外部端点、World/Zone 关联、场景调度与业务组合；按功能拆到五个 composition root，不复制一份完整 LocalServer 给每个宿主 |
| `Protocol/GameConnection.cs`、`ConnectionInputQueue.cs`、`ConnectionOutputQueue.cs` | 外部连接/RC4/唯一接收泵和单 writer 移到 Gateway；原生包编码/解码提取纯协议库 |
| `LocalAuthenticationHost/Service` 与登录段 | Login 承担认证；现有 HTTP 登录器端点和原生登录段经 Gateway 路由，保留已确认协议布局 |
| `CharacterSession`、`CharacterCommandScheduler`、`CharacterAssetCoordinator` | Game 复用角色资格、顺序、资产规划、固定批次与 owner/epoch；连接对象依赖改为值消息 |
| `ZoneSession` 各业务区域 | 按资产/场景/连接职责逐类拆解，不能按 RMI 或整个文件分配；混合动作先转换公共跨域提案 |
| `SharedScene*`、`SceneTickScheduler`、`ZoneSceneRuntime` | Map 复用战斗/AI/Tick/实体生命周期；移除在线角色资产写 callback、网络发送与存储绕行 |
| `SceneMemoryProfileCommit/SceneMemoryCommitAuthority` | 留作迁移期同进程保护；跨进程不能传委托、线程授权或声称沿用内存原子提交 |
| `Impact.Persistence.Contracts`、Game Archive facade、`Impact.PersistenceHost` | 保留固定载荷/hash、认证、control/data、公平准入、PG 执行和 typed 操作成果；扩充调用服务身份和实例存档 owner 类型 |
| `GroundTreasureProjection`、死亡/任务来源 | 地面真值归 Map，资产真值归 Game，存储确认返回原来源；自然事件、claim、资产接纳及持久确认分别标记 |

当前 Archive 已有 `ArchiveComposition`、`ArchivePersistenceDispatcher`、`ArchiveBusinessExecutor` 与 Game 的 `LoadForGameAsync`/远端目标源码，不再描述为只能 Handshake/Health。其执行/消费者实现分别见[PG 执行](../../../implementation/services/archive-pg-execution-20261014.md)、[角色存储边界](../../../implementation/services/archive-character-storage-boundary-20261014.md)、[IPC 与管理](../../../implementation/services/mmo-archive-ipc-client-20261014.md)。本轮没有验证其最新构建、schema 应用或运行切换，不替对应实施记录宣布验收。

S1已将Archive和工具的依赖改为唯一旧业务过渡库Compatibility，不再引用游戏exe。S1b增加四个独立宿主和公共管理工具，将现有Archive接入共同生命周期；旧组合脚本保留迁移兼容入口。业务仍待S2–S5整体迁入，不能“多了五个exe，实际都启动旧全服”。

## 4. 工程与依赖目标

以下为目标工程与依赖边界；已提取的公共库和仍待迁移的宿主以[S1实施记录](../../../implementation/services/five-service-s1-engineering-foundation-20261014.md)区分，不能因表格列出工程名就认定业务已经运行：

| 工程 | 内容与依赖要求 |
| --- | --- |
| `Impact.GatewayHost` | Gateway 可执行宿主；仅依赖内部契约/传输和纯客户端协议，不引用业务/PG |
| `Impact.LoginHost` | Login 可执行宿主；依赖认证应用、内部契约与 Archive client，不引用 Map runtime |
| `Impact.GameHost` | Game 可执行宿主；依赖角色应用/资产 runtime、静态 Catalog、协议结果和值契约 |
| `Impact.MapHost` | Map 可执行宿主；依赖场景 runtime、公共战斗能力、静态 Catalog 和内部契约 |
| `Impact.PersistenceHost` | 延续现有 Archive 宿主；依赖存储原语及纯业务规则，最终移除对 `Impact.Server` exe 的引用 |
| `Impact.Service.Contracts` | 纯值消息、身份/路由/操作状态、共同完成证明；不依赖 Npgsql、SQLite、宿主或运行对象 |
| `Impact.Service.Transport` | 认证、版本协商、有界异步帧/关联/公平 outbox；先复用现有 Archive 传输，保留已有契约兼容，不平行复制第二实现 |
| `Impact.Client.Protocol` | 现有 Impact 帧与包布局、RC4、纯编码/解码；不增加未经当前客户端确认的字段 |
| 按职责提取的角色/场景/静态资料/存储类库 | 复用原算法；依赖单向，PG 原语只由 Archive/显式工具引用，纯规则与数据读取不能依赖宿主 |

共享库是代码复用，不形成第二业务权威。只读 Catalog 可在需要的服务按同一资源 hash 加载，继续从规范 SQLite 查询原始 client_id/client_key；不重新导出游戏定义为并行 JSON 数据源。Archive 仅为固定持久条件重验读取必要定义，不重复生成随机结果。

实施时显式记录搬迁路径与旧消费者替换清单。短期旧 `Impact.Server` 可作为兼容组合宿主，但不能和新宿主同时拥有同一个角色/场景；全部纳管后停止其生产组合入口。

## 5. 客户端接入、内部协议与路由

### 5.1 原生接入

保留当前 6545 本地 HTTP 登录入口、6546 登录、6547 World、6548 Zone 这些客户端可见角色与布局；由 Gateway 暴露兼容端点并内部转发，Login/Game/Map 使用独立内部监听。实际端口仅在忽略配置选定，本轮不开放新监听。

Gateway 是外部连接与加密顺序的唯一负责人。业务服务回传按当前纯编码器生成的协议载荷及可信目标身份；不能让业务服务指定任意其他账号连接。重连产生新 connection generation，不替换角色 owner/原操作 ID；旧连接迟到业务结果仍进入正确恢复流程，但不能发给已失效 socket。

客户端没有稳定 request ID 的消息，ReceiveSequence 只防止内部重投递同一接收帧；不能把跨重连两个相同购买参数自动视作同一用户意图。严格订单沿现有自然来源/OperationId 和持久恢复根解析。

### 5.2 公共信封与通道

信封至少包含协议/载荷版本、服务类型与部署授权、源/目标进程实例、传输 session、CorrelationId、原 CommandId/OperationId、account/character owner epoch、scene instance/epoch/actor incarnation、路由代次、接收/提交序号、原内容 hash 与本地预算期限。不同身份不可互代；地址或 PID 不是授权。

每对真实依赖复用长连接、异步单 reader/单 writer；control、实时命令/发布、存档大载荷分别预留容量。按角色/场景轮转，不为每玩家建 TCP，不在接收循环执行 SQL/AI/大批序列化。连接握手双向验证服务角色、允许消息类型、构建/契约和 Catalog/schema；候选第一阶段继续 loopback 与忽略密钥配置。跨机部署另配可信网络/TLS/认证，不因 PID 分开就开放未认证端口。

有界队列必须按条数、保留字节、owner 深度及年龄控制；内部完成/Abort/Resolve/续租/路由撤销保留容量。容量在操作接纳前预约，不能接纳后发现固定结果无法发送。可靠结果不丢弃；可合并位置等状态，施法/死亡/创建删除/奖励等事件保留顺序。不能让一次断链自动切到旧本地 handler/PG。

### 5.3 路由权威

Game 是角色生命周期与选图协调者，向 Gateway 签发准确角色 owner 与 Map lease 的内部绑定；Gateway 核验后才直送实时输入。Map 核验 scene/actor/epoch 与该角色授权范围。路由切换控制按代次有确认，不凭“连接到了另一台 Map”认定原场景已经退休。

首阶段静态服务端点配置，不额外引入注册中心。可重复启动同一种服务依赖独占部署锁与角色/场景租约；新实例必须先 fence/交接旧实例，不能并行抢占后强制覆盖。

## 6. Game / Map 跨域一致性与成功点

### 6.1 操作分类

| 操作 | 执行与成功点 |
| --- | --- |
| 纯 Map：移动、没有资产依赖的施法、在线 HP/Buff/AI | Map 短提交后发布；不等待 Game/Archive，不在每 Tick 查询背包或 PG |
| 纯 Game：不影响在线场景的角色资产操作 | Game 完整内存接纳后响应，后台固定批次保存 |
| Game + Map：耗材施法、药剂、换装影响实时属性、任务场景工具、拾取 | 固定跨域提案、预约和明确决策；两侧结果都解析完成并共同发布后才成功 |
| 严格：商城/充值/共享资产/永久副本权益 | Archive 一次真实 PG 事务和持久恢复根；确定 Committed 后安装固定差量，在线场景变化再解析完成，不重扣或重新随机 |

拆分后不再承诺跨进程瞬时内存原子性；保证的是受控准入、固定决策、依赖隔离、共同成功出口与可定位的未知状态。高频纯 Map 动作保持本地执行；跨域协议有 IPC 延迟，需集中测量，不凭架构图认定性能更快。

### 6.2 普通跨域操作：Game 协调的有界内存协议

状态：`Admitted → Preparing → Prepared → CommitDecided → AppliedBoth → Finalized`；拒绝走 `AbortDecided → Aborted`；断链进入 `Resolving`，不把超时直接判为未执行。

1. Gateway 给原输入稳定 CommandId/接收序号并只重投同一身份。Game 校验角色资产、自然来源及实际参与方，固定物品实例/随机/变化结果，预约角色冲突槽与完成预算；此时没有扣除已发布库存。
2. Map 校验当前 scene/actor incarnation、技能/HP/目标等实时条件，准备固定场景结果，预约真实受影响实体和短提交资源，返回 `Prepared` 身份/hash/revision。不得持 scene 锁等待网络；预约是有界状态，可让无依赖实体继续推进。
3. Game 在原角色 turn 复核版本、准备 Game 变化并记录唯一 Commit/Abort 决策。同 OperationId 异 hash 拒绝；决策固定后不重新抽取结果、不因超时生成新操作。准备失败仅在确认未有 Commit 决策时释放预约。
4. Commit 回投 Map，Map 核验原 Prepared 与参与者代次，在本地一次安装全部相关场景变化并记录固定 Applied 结果；Game 安装固定资产变化。此阶段对有冲突的读/写保留 pending，内部变化不提前作为完整业务成功发布，也不生产依赖该半结果的新资产/奖励。
5. Game 收齐准确 Applied 结果，形成共同完成证明；两侧沿原 ID 幂等 Finalize/Resolve。Map 在得到 Finalize 决策前不发布临时应用结果或解除依赖，Gateway 核对共同身份后按原包序发出组合结果。Game 确认双方 Finalized 才使相关资产前缀可保存/消费；控制回复丢失重发原 Finalize，不能撤销已确定 Finalize 或重新扣物。

Prepare 阶段不能修改永久资产或发布伤害；Applied 未 Finalize 不能进入最终快照或成为新业务依赖。Finalized 结果可以继续使用，但未收到对方确认的恢复元数据仍保留。Game 的保存批次只越过已共同完成的前缀；Map 的完成索引与 Game 保存水位相关，不能只按超时删除唯一防重依据。

Map 后续依赖该结果的发布携共同操作前缀，Gateway 先释放对应组合结果，再释放后续因果事件；不能让另一通道先发出依赖半结果的死亡/奖励/属性通知。共同结果按每连接顺序发布，并不声称所有客户端在同一时刻收到，也不靠两个独立 revision 比较伪造共同读点。

预约 deadline 用于接纳前检查/触发 Resolve，不能自动释放一个可能已 Commit 的操作。对无法解析的实际参与角色/实体停止冲突操作；不挂整个 scene 锁、不占整个执行 worker 等 IPC。已形成 Commit/Finalize 的老请求须先解析，或通过第 8 节确定旧执行被 fence、退休旧场景范围后再取消尚未发布的普通提案。

**这是一份易失内存协调协议，不是有持久日志的分布式 2PC**。保留普通玩法后台保存和允许近期普通进度损失的原约定；异常恢复依赖明确的范围退休，不能宣称任意双端崩溃后零损失。严格业务使用 Archive 持久决策，不能只依赖上述内存状态。

严格事务等待期间只保留真实参与者的资产 pending 与必要场景资格，不持角色/scene 锁或运行 worker 等 PG。Archive 已 Committed 的永久结果不能因 Map 断链改判 Abort 或重新扣款；保留原持久根，由 Game 在恢复后的合法场景安装对应永久属性/恢复投影。无法安装时相关角色保持明确挂起/重入状态，临时伤害等旧 scene 结果不向新 incarnation 重放。

### 6.3 战斗资源与奖励

移动、AI、范围选择、命中、伤害、实时技能 CD 在 Map 同一实例权威内完成。永久属性/技能授权从 Game 安装不可变版本，不能为每次普攻 RPC 回读 Game。涉及真实物品、耐久或长期职业资源的变化仍走跨域协议；后续若要批量授权战斗资源额度，必须单列所有权转移、不可重复消费及未定额度恢复协议，首阶段不先加第二份库存。

Map 产生固定自然事件（scene incarnation、实体 incarnation、事件序号、资格/结果 hash），经有界 outbox 交 Game；Game 用自然来源防重并形成资产提案。`Received`、Game 内存接纳和 Archive 持久提交是三种不同确认。Map 留源事件直到相关确认/退休边界，不因网络发送成功删除；不重新结算同一死亡或重抽掉落。

拾取用 Map 对地面实体的 claim + Game 容量/入包提案共同完成；未决定前不能删掉落，未知结果不释放给第二人。死亡本身可先在 Map 完成，奖励可随后接纳，沿既有异步奖励语义；客户端物品成功只在真实 Game 接纳后发出。永久副本完成/权益涉及多人持久变化时用 Archive 同一事务和稳定完成来源，不能把各人独立保存当全体原子成功。

## 7. 登录、入场、切图和正常退出

**登录与入场**：Gateway → Login 验证现有认证输入 → Game 校验账号/角色归属并经 Archive Acquire/Load → Game 选择 Map 并发送固定角色视图 → Map 建立未发布 lease，返回实际实例/incarnation → Game/Gateway 确认路由 → 按原客户端初始化包序发布。任何失败只清理已确定未接纳的阶段；已接纳/未知操作沿原身份恢复。内部授权不要求客户端增加字段，不借拆服务恢复此前被用户停止的登录器续票研究。

**切图**：Game 阻止相关新冲突输入 → 解析未定跨域操作 → 源 Map 捕获/退休角色，返回准确实时状态及未交接事件前缀 → 目标 Map 准备角色并核资源版本 → Gateway 按路由代次切换并确认 → 目标开始发布。角色 asset owner 不因每次换图新建；源/目标 actor lease 必须换代，旧输入/结果不能落到新 actor。目标准备失败可在原来源未退休或经过显式新 lease 重新入场时恢复，不能让两个地图同时有效。

**正常离线**：Gateway 停止相关准入，Game 解析原未定严格/跨域结果，Map 退休角色并捕获最终 HP/位置/持久效果/事件前缀；Game 按公共合并规则安装永久差量、FreezeFinal，经 Archive 确定 Committed/确认水位后释放 owner。scene 可先退休，但不能跳过未定资产结果直接保存旧最终状态。连接中断不是取消已接纳业务的授权。

跨域处理中最小参与实体可能短暂停止冲突动作；纯无依赖动作不进入全角色/全场景屏障。初始化、切图、退出都有准确 completion ticket 与逐角色状态，不能用一个全服 Task 阻塞全部输入。

## 8. 故障、重启与恢复范围

| 故障 | 行为与恢复 |
| --- | --- |
| Gateway 断链/重启 | Login/Game/Map 仍保留业务权威；旧 socket/路由代次失效，按现有断线宽限和退出策略处理；客户端重连绑定正确 owner，未定根先解析，不能按重新收到相同参数重做订单 |
| Login 重启 | 已认证在线角色继续；新认证暂不可用。Game 核验已有内部授权状态；过期/撤销须真实处理，不凭地址或旧字符串放行 |
| Game/Map 仅 IPC 断开、进程仍活 | 保留原内存决策/Prepared/Applied，恢复后 Resolve；受影响资产/实体冲突流暂停，其他地图/角色按预算继续；不改 OperationId，不靠 TTL 判 Abort |
| Map 进程实际丢失 | fence 原实例/scene epoch，原场景演员退休；Game 已 Finalized 资产结果保留，仅未决普通提案在确定旧场景不能再发布后才允许中止。新 Map 从明确入口重建新的 transient 世界，旧目标伤害不向新 incarnation 重放；真实旧奖励/严格根独立解析 |
| Game 进程实际丢失 | 首阶段单 Game：Gateway 关闭其在线输入，所有该 Game 所属 Map 实例冻结并退休；清理依赖其未持久资产的实时结果后重建。新 Game 从 Archive 确定前缀及严格根恢复，不让仍活 Map 带着旧成本/奖励依赖继续服务新 owner |
| Archive 断链/重启 | Game 普通资产只在归属有效和未保存预算内继续；严格不提前成功，原 ID/hash 查 receipt。Map 仅继续已合法准入且不突破相关依赖/预算的实时链；不回退本地 PG |
| 多服务同时异常/断电 | 以 Archive/PG 已提交前缀与可发现严格根恢复；未保存普通结果允许按完整依赖范围回退。不能以 Prepared/Applied/Received 充当断电保证 |

首阶段不承诺 Game 失败后旧 Map 仍无感运行，也不把 Map 重建等同恢复全部怪物 HP、临时 Buff/掉落。Map 重建后玩家位置/HP 等由仍活 Game 所保留的准确退休视图或已提交退出记录按现有合法入场规则恢复；没有可信旧视图时明确走重入/实例重建，不能把 stale Profile 伪装成最新快照。

Game 丢失时相关实例全体退休，是易失跨域协议的恢复边界。未来多 Game 同图必须先引入可证明的交接/决策恢复和跨参与方依赖范围规则，否则不能缩小为只踢一个玩家而留下依赖旧结果的其他人。

接管需同时证明旧资产写者和旧场景执行范围已被 fence：取得 Map 的明确退休确认，或确认旧宿主已退出并使旧 scene epoch 永久失效，再由 Archive 解析旧在途请求/严格根并授予新 owner。仅网关撤路由、IPC超时、端口不可达、租约到期或一次 receipt NotFound 都不是旧执行不会再提交/发布的证明；无法证明时保持 RecoveryRequired，不放新旧权威并行运行。

服务独立部署表示构建/版本/生命周期可分别管理；涉及实时状态权威的服务重启，需要交接或有序退休。它不承诺五个服务任意强杀都不会影响玩家。

## 9. 独立部署、健康与停服

### 9.1 服务管理

公共管理工具 `Impact.Service.Manager` 与Taskfile的 `services:*`统一五宿主build/config/validate/deploy/start/stop/status及up/down；具体范围和命令见[宿主基础记录](../../../implementation/services/five-service-host-lifecycle-foundation-20261014.md)。S1b已具备真实管理监听与应用生命周期，未迁业务的角色明确Degraded，无业务能力/准入，不能把管理启动写成业务Ready。旧组合运行入口暂保留。

每服务发布包含自身完整依赖与构建 hash、契约兼容声明；共享库不要求同时重启所有服务，但破坏契约/schema/Catalog 兼容的变更必须关闭有关准入并按升级顺序共同发布。构建采用一次必要的增量依赖图，不重编测试项目或重复构建同一公共依赖。仅执行本次确需且未应用的显式 DDL。

本机配置置于 `work/runtime/services/<service>/`，构建/运行副本/日志置于 work 对应子目录。PG 凭据只留 Archive，其他服务只持自身端点及最小服务授权。config 只放模板；GM 复用 typed 管理入口，不因拆服务取得各服务任意状态写权限。

### 9.2 启动与健康

整体顺序：Archive → Login → Game 与 Map 同组启动并分别确认 Ready → Gateway 开放有关外部入口。Game/Map先开启自身内部监听，再连接并核对对端真实实例；管理工具不能先等待Map依赖Game而Ready、再启动Game。Login可以独立Ready于认证存储，不表示角色服务已Ready。Gateway按所需能力开放入口，不将“所有服务PID存在”当全业务就绪。

每服务区分 Alive、Ready、Degraded、Draining、RecoveryRequired；健康至少给出自身实例/build/契约、依赖能力、owner/scene 准入、队列预算与未定完成状态。Archive health 沿现有认证接口，不临时添加数据库探针。控制消息不能被存档或场景大数据饿死。

### 9.3 停服与单服务发布

整体正常停服：Gateway 关新准入 → Login 关新登录 → Game 与 Map 协同逐角色解析/退休及捕获最终状态 → Game 经 Archive 保存准确前缀并确认/释放 → Map 排空事件及必要实例进度 → Game/Map/Login/Gateway 按各自安全状态退出 → Archive 最后排空并停止。Gateway 必须保留控制/结果通路直到它们不再需要，不能第一步就把所有内部连接切断。

单服务发布规则：

- Gateway：优雅处理自身连接与输出，其他服务保留业务结果；现有客户端可能重连，首阶段不承诺 socket 跨进程热迁移。
- Login：停止新认证并排空自己的请求，在线 Game/Map 可继续。
- Map：关闭所管理实例的新准入，与 Game 解析/退休/最终捕获。没有已实现的 Map 内存交接时进行明确重入，不强制把失效实例状态复制给新进程。
- Game：关闭其角色新操作，与 Map 完成退休/最终保存，Map/Archive 可保持进程运行；新 Game 重新获取 owner，不复用旧 capability。
- Archive：按现有独立更新规则关闭新存储准入、记录/解析在途事务，Game 进入受控 Degraded；重启后同 ID/hash 恢复。正常整服停止仍 Archive 最后退出。

逐项超时返回失败/Unknown 及恢复根，不宣称已保存成功，不以强杀补齐“正常停服”。部署授权仍按用户明确安排，本轮不会修改运行配置或启停服务。

## 10. 迁移顺序与阶段退出条件

| 阶段 | 必须交付 | 完成判断 |
| --- | --- | --- |
| S0 方案 | 五服务职责、权威/协议/故障/独立部署契约及入口更新 | 方案可审阅；不等于实现 |
| S1 工程与契约 | 从 exe 提取必要纯库、统一内部身份/有界传输/健康；复用当前 Archive | 生产依赖单向、宿主不引用别的 exe；空宿主不能记业务完成 |
| S1b 宿主与生命周期 | 五个独立composition root、公共配置/管理/健康/排空，真实Archive适配 | 编译与源码边界分别记录；未迁业务明确Degraded，运行与集中测试另行授权 |
| S2 Gateway | 外部 HTTP/TCP 兼容端点、RC4、原接收序号/发送基线和到旧组合后端的受控适配 | 当前原生登录/World/Zone 包序保持，Gateway 真实承担 socket，旧端不抢端口 |
| S3 Login | 当前账号认证与内部授权迁入独立宿主，PG 经 Archive | 认证由 Login 真实执行，重启不改在线角色归属 |
| S4 Game | 全部角色/共享资产来源纳入 Game；场景暂仍作为兼容模块 | 无第二角色资产写者；旧 Zone/GM/商城等来源全部通过值契约，不能仅搬选人 |
| S5 Map | 先完成普通/严格共同协议和退休恢复，再整体迁移场景 Tick/AI/战斗/AOI/掉落 | Map 真实拥有实时状态；Game 不运行第二套 scene，跨域无 callback；协议未成立前不启用分进程 |
| S6 部署收口 | 各宿主独立完整构建/配置/管理，旧组合宿主退出，全部业务 PG 仅 Archive | 五服务分别可管理，端口/依赖/权威/恢复真实检查；不凭工程数量验收 |
| S7 集中验证 | 功能/故障/并发/同图分图百人/实际客户端 | 根据用户安排成批执行，记录双端/多端 hash 与差异，不凭编译推定性能 |

实施按公共机制和整类业务迁移，不按单 RMI 或功能增加旁路。旧适配只作为明确阶段边界，每阶段标记调用/写者范围及退出条件；不同时启用新旧两个角色/场景权威，也不因 IPC 故障切回旧执行者。

## 11. 集中验证清单与本轮边界

实施时补齐但本轮不运行：

1. 原生 HTTP/登录/World/Zone 关联、RC4 顺序、重连/重复帧、旧连接回包及切图路由代次。
2. Gateway/Login/Game/Map/Archive 各自独立启动/停止、版本不兼容、假服务/错角色权限、必要 ready 与 degraded。
3. 跨域 Prepare/Commit/Applied/Finalize 每个断链点、重复/异 hash、迟到 Abort/Commit、超时不自动释放、共同成功/保存前缀。
4. 耗材施法/药剂/换装/任务工具/拾取，同图多人目标/实例转移，依赖预约不能把整个 Tick 或其他角色挂住。
5. 自然死亡/任务事件源、防重、Game 内存接纳/Archive Committed 区分、Map outbox 预算、旧 incarnation 奖励恢复。
6. Game 活而 Map 丢失、Map 活而 Game 丢失、多个 Map 受同 Game 影响的退休范围、双端同时崩溃、严格权益不重扣/丢失。
7. 普通保存/strict/最终 HP 与退出/切图交错，存档 Unknown、同 ID 解析、Archive 最后停止和单服务失败不能冒充正常保存。
8. 单图/分图 10/50/100 人、AOI/战斗/跨域往返、各队列年龄/字节、SQL/GC/全机峰值；容量与实际客户端分别验收。

方案初稿S0只有方案/导航；随后授权的S1公共库/依赖与S1b五宿主生命周期已实施，详见[工程记录](../../../implementation/services/five-service-s1-engineering-foundation-20261014.md)及[宿主记录](../../../implementation/services/five-service-host-lifecycle-foundation-20261014.md)。业务迁移、跨域执行、集中测试及运行切换仍未完成；保持已有Archive和业务模块成果，不以本方案替其它模块宣布验收。

## 当前实施补充：S2/S3首批业务

Gateway实际应用已接外部HTTP/TCP、原生RC4和有界输入/可靠输出；Login实际应用持一次性launcher/World票据，经真实Login身份调用Archive账号事务与固定回执。生产源码按[当前结构树](layout.md)分层。S4/S5前使用明确命名的Impact.Game.Compatibility承接World/Zone，复用同一LegacyGameComposition，禁用其外部listener和本地账号认证；旧组合宿主与新Game使用同一权威租约，不能并行运行两套角色/场景。

过渡Game仍包含旧场景算法，Map没有迁入业务，不能据此宣布Game/Map已分离。后续按角色生命周期/资产和场景类别迁出，不按RMI复制整个handler。跨服务值、双向认证RPC及连接退休共用Shared；输入观察超时不撤销已接纳factory，Close采用准确Accepted前缀，缺失回执保持Unknown。已记录完整后续验收点，见[本批记录](../../../implementation/services/five-service-gateway-login-business-migration-20261014.md)。本轮不创建运行配置、不启动服务、不切换运行路径。

## 当前实施补充：S4 Game角色入口与实际工程

Game已实际拥有角色生命周期及全部现有角色调度来源；原六文件调度提至Game.Runtime，角色来源值在其Commands目录，冻结payload/hash/依赖/持久策略后进入原唯一资产接纳。旧Compatibility库移除，Game不引用它，旧exe只反向复用Game。原公共Domain/Persistence/业务Protocol实际移至Core，Archive不引用Game/Login应用；Core仍含既有场景算法和PG兼容原语，S5/S6继续纯化，不能把共享编译代码视为第二业务权威。

S4阶段的SceneCompatibility是Game内部明确分区，当时尚未独立Map；S5核心场景后续范围见下一节。角色创建/列表/选人/Zone授权/回选人已通过GameCharacterLifecycle，准确代际和选择版本贯穿票据/租约，异常初始化/退出不能提前释放角色。普通异步、在线HP内存、严格Committed、防重与固定批次契约保留。实际源码、必要编译/轻量检查及集中待测见[Game迁入记录](../../../implementation/services/five-service-game-business-migration-20261014.md)。该批未部署或测试。

## 当前实施补充：S5 Map核心场景与共同协议

后续授权已将核心场景迁入 `Impact.Map`，并接 `Impact.World.Operations` 和实际 Game/Map 参与者。现代 Game 的场景构造、Tick、旧Zone和死亡调度关闭，旧兼容分区只在旧薄宿主启用。Zone首包经Game准确票据/owner验证及共同入场，再直接Map；Zone输出只有Map producer，Gateway仍持socket/RC4。固定成本/自然奖励/退休保留同类公共算法、双方完成、防重、真实场景预约和保存屏障；原Native Archive Committed/Release证据用于共同前缀及writer fence，未知不授新权威。

本批源码范围、生产编译/轻量检查与集中待测清单见[Map迁入记录](../../../implementation/services/five-service-map-business-migration-20261014.md)及[路由/宿主](../../../implementation/services/five-service-map-gateway-routing-20261014.md)。普通/严格协议支持与每类原生业务实际接线分别记录，S5源码不能替代S6运行收口或S7多人/故障/实机验收。没有创建运行配置或部署，不修改原运行实例。
