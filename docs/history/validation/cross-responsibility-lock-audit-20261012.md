# 不同职责共用锁及持锁I/O审查（2026-10-12）

> 历史阶段快照（2026-10-14整理）：本文的库选择、锁路径、往返与缺陷描述属于记录日期的审查/验证快照，保留原始失败和结论，不能作为当前源码缺陷的实时清单。后续实现须按相应模块记录核对；独立测试schema等旧流程已由共用开发库约定替代。当前架构以 [五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)。新方向不要求重复迁库、重跑历史验证或删除旧证据。

后续普通聊天已按用户要求[移除角色/World/场景门等待并改为有界独立投递](../implementation/character/chat-lock-decoupling-20261012.md)；下表聊天行记录审查时的旧实现，不作为改造后状态。该改造仅增量编译与静态检查，回归待集中测试。

用户要求检查掉落/经验结算之外是否还有类似耦合。结论：有。当前多条存储链在共享场景锁内执行；会话输入、聊天、状态发布也共用会话门；HP保存器还有跨角色写入门，部分纯读误用角色写锁。以下是当前源码路径确认，不是运行锁等待或吞吐实测。本次只审查、记录，不修改生产实现或在途HP保存工作。

## 三种锁须分开理解

| 锁 | 实际范围 | 必要职责及问题边界 |
| --- | --- | --- |
| `ZoneSession.operationGate` | 一个角色会话；请求处理、250ms任务/恢复tick、部分GM、商城领取、聊天 | 避免同角色状态并发覆盖；当前锁内包含存储等待和网络发送，导致不同操作排队 |
| `SharedSceneInstance.gate` | 同一场景实例的玩家、生物、效果、AI与生命周期 | 短时权威检查/变更必要；持久回调在此锁内等待PG，会影响同场景其他角色 |
| PG角色/账号行锁 | 公共写事务锁`characters`或`accounts`行，持有至事务终止 | 消费/入包/奖励的资产一致性需要协调；纯查询不应为了归属检查拿写锁，不能把它与场景锁混称“锁库” |

共享锁本身不能判为错误；要看是否保护同一份权威状态、等待是否必要、是否把数据库/网络等待扩大到无关角色或业务。当前场景锁按实例划分，并非整个游戏进程共用一把场景锁。

## 已确认的其他耦合

| 类别 | 持锁路径与实际等待 | 影响范围及判断 |
| --- | --- | --- |
| 普通物品使用、药剂到期恢复、复活及GM生命修改 | `TryCommitPlayerHealth`/`TryRevivePlayer`在场景锁内执行`ItemUseStore.Execute/Advance`、`CharacterReviveStore.Commit`或`GmHealthStore.Set`，前置还可能flush HP | 不只是该角色使用道具，其他同场景角色也可能等待。HP、日程、扣物原子语义要保留，数据库等待需从全场景锁移出 |
| 持久Buff保存及效果状态 | `PersistPlayerItemEffects`在场景锁内回调`SavePersistentItemEffects`；`TryCommitCombatEffectStateCore`在锁内执行变化持久化回调 | 无变化已经不写；真正增删/叠层/到期仍持场景锁等待。差量优化解决写量，没有解开长锁 |
| 任务/网关/生成器事件根保存 | `PersistProducedPlayerEvents`持场景锁调用`SaveProducedSceneEvents`；自身任务道具经`TryCommitItemEffectState → UseSelfEventItem`保存扣物及事件/效果 | 新提交后通知已经取消空轮询，但生产根提交仍可能拖住同场景战斗。提交前不可标记完成，回滚不能丢掉待处理根 |
| NPC购物与NPC任务物品转交 | `CommitNpcShopPurchase → NpcShopPurchaseStore.Purchase`、`CommitNpcInteraction → ExecuteItemTransfer`把NPC资格检查与数据库事务包在同一场景锁内 | 一名玩家买东西或交任务物品会占用场景战斗门。资产事务必要；NPC incarnation、距离和租约应以可验证提案/短时保留机制协调，不能简单拿掉资格锁 |
| 任务接交、成长、职业切换及装备派生重算 | `CommitPlayerProgressCoreAsync`/职业切换/`RefreshWeaponAttributesAsync`复用`TryCommitPlayerWeaponAttributes → TryCommitPlayerHealth`，场景锁内读Profile并执行存储 | 成长影响战斗属性，最终发布必须排序，但不应让整段读库/重算事务占全场景锁。强化资产提交及后续派生重算目前还有阶段边界 |
| 普攻/技能真实扣物、耐久及HP屏障 | `SharedScenePlayerOrdinaryCombat`、`SharedScenePlayerTargetSkill`持场景锁调用资源回调，施法/命中前会调用`CheckpointHealth` | 无消耗/未扣耐久回调已有内存快照；真实资产变化仍等待PG。HP为脏时屏障可能写库，不能因此宣称每次施法都零I/O，也不能说每刀都扣耐久。必要消耗须完成，影响范围应限制在相关角色/操作 |
| 同地图任务传送及日常位置保存 | `TryTransportPlayer`持场景锁调用`CharacterLocationStore.Save`；普通移动的`SaveLocation(false)`在会话门内同步保存 | 前者可拖同场景操作，后者拖同角色后续技能；普通保存已有至少5秒间隔及不变去重，不是每移动包写库 |
| HP多个角色共用保存门 | `LocalServer`持有一份`CharacterCombatStore`，其`checkpointWriter`在`FlushRuntimeHealth/FlushPendingHealth`覆盖SQL及批次提交 | 同主机其他角色甚至其他场景的单角色屏障可等待同一保存门；场景锁内等待此门会扩大阻塞。默认在线周期保存关闭，但退休失败重试与显式屏障仍使用该门。没有脏数据不会写SQL，获取门仍可能等待别人保存 |
| 地面内存可见投影与数据库终态提交 | `GroundTreasureProjection.Commit`按场景取得`entry.Gate`后执行数据库Commit，再更新投影；`Lease.Snapshot`也取得同一门；冷加载也持该门读库 | 纯内存可见读取仍可能等终态提交，进而延长调用者的会话门。此锁不是全部奖励SQL期间持有，只覆盖终态提交/发布或冷加载；现有顺序用于避免冷加载遗漏与掉落复活，后续缩锁必须保留这些保证 |
| 聊天观察、投递及网络发送 | `ObserveChatAsync/DeliverChatAsync`取得与技能相同的会话门；投递期间等待`SendAsync`。外层还持该用户World门；`PlayerChatService`逐个等待所有在线会话观察，再顺序投递 | 不涉及资产事务仍与技能互等；一个繁忙会话可能拖延其他用户聊天的扫描/后续投递。没有同时持两名玩家的Zone锁，不能据此认定存在双会话死锁 |
| 纯查询误用角色写事务 | `HotbarStore.Get`及`CharacterCurrencyStore.GetBalance`使用默认`BeginTransaction()`，只执行读取但调用`RequireOwner` | 当前PG进入`LockCharacter → SELECT account_id FROM characters ... FOR UPDATE`，会与库存/奖励/HP等同角色写事务争用角色行锁。这两项未被此前任务Pending只读改造覆盖；调用频率须单独统计 |

快捷栏Get已确认由Zone初始化请求调用。角色`CharacterCurrencyStore.GetBalance`在本轮`src/`调用搜索中未找到生产调用者，只作为公共入口缺口登记；World调用的`mall.GetBalance`是另一种账号钱包接口，不能把它误认成这条角色纯查询或按此推算当前在线频率。

掉落/经验前置结算路径见[数据库问题台账](../implementation/tools/database-operation-issues-20261012.md)。同期[死亡奖励往返收敛](../implementation/quests/death-reward-pg-roundtrips-20261012.md)减少批内SQL，但报告明确仍未解耦持锁I/O、未部署，不作为上述锁问题已解决的证据。

`GameConnection.sendGate`必须串行编码/写入同一连接的RC4流；不能删除这把锁或乱序并发写。应讨论的是有界发送队列、状态/生命周期复核与业务门释放顺序，避免慢网络一直占会话状态门。池的有界容量也是必要预算，池排队不能自动归类为错误事务锁。

## 建议优先级及约束

先处理场景锁内数据库等待（奖励、药剂/Buff、NPC资产操作等公共持久回调）及HP跨角色保存门的放大；再处理纯读拿角色写锁、聊天/发送与会话门耦合、位置和地面投影提交等待。具体耗时排名仍待对应路径采样，不能把源码顺序当作实测排序。

统一拆分边界为短时权威提案/资格保留、持久事务、版本校验与提交结果发布。保留公共入口和[高价值事件原子性](../snapshots/20261016/project/high-value-event-persistence-contract.md)，按租约/incarnation、角色版本、操作身份及状态所有权处理并发；不能把每个模块各起后台Task或各建锁当成解法。已提交结果不能因版本变化而重复扣款，发布失败需可靠恢复；旧回执不能覆盖期间伤害、升级或装备变化。

只读归属查询可明确使用公共只读快照；真实入包、扣物、货币、成长及领取保持事务内重验。不同职责同时修改同一角色资产时，合理串行仍须保留，不以“换细锁”取消原子性。这里是问题和改造边界记录，尚未实施新的提交协调器。

## 源码证据与验证范围

Hosting核对`ZoneSession.cs`及Chat、QuestSceneEvents、SelfEventItems、TargetTools、QuestItemTransfers、Quests、Revive、Gm、WeaponClasses、MonsterRewards等分部，`LocalServer.cs/Chat.cs`与`PlayerChatService`。Domain核对`SharedSceneInstance`与相关持久回调、普通攻击/技能、NPC、事件、传送、复活及HP屏障入口。Persistence核对公共归属/事务、HP保存器、地面投影、快捷栏和余额Get；Protocol核对`GameConnection.SendAsync`。

当前源码SHA-256、观察行号及审查摘要保存在`work/exports/cross-responsibility-lock-audit-20261012/`；行号按此次快照理解，文中入口不增加Impact/V15字段或算法证据。只读调用链审查及文档限定diff/文件链接检查；没有访问PG运行表、注入延迟、压测、重启或改代码，因此不运行生产复用检查、模块业务测试或全量检查。当前源码不等于全部已部署运行副本；各模块部署以对应报告为准。


## 2026-10-12续查：仍可能A角色拖住B角色的入口

在药剂/普通奖励内存化、角色核心关系化和15:28更新之后，按本轮最新源码核对。运行指针PID34524；未做多人阻塞实验、回归、库写入或部署，以下是源码可达的等待关系，实际时长待集中测试，不把旧审计每项都算成当前仍未修。

| 范围 | 剩余入口 | A影响B的方式 |
| --- | --- | --- |
| 同场景实例 | `TryCommitPlayerWeaponAttributes → TryCommitPlayerHealth`仍在`gate`内执行严格回调；任务接取/交付、属性点、冒险路、职业切换/重置、部分GM进度使用此链；`TryRevivePlayer`及部分Buff回收亦持场景门提交 | A的PG查询/事务/自身资产屏障等待期间，B移动、攻击、技能、AI和HP等需要同一场景门的操作等候 |
| 跨角色HP保存器 | LocalServer复用同一`CharacterCombatStore`；`checkpointWriter`包住`FlushRuntimeHealth`/整个`FlushPendingHealth`的SQL与提交，批内按角色串行提交 | A的HP保存或角色行等待拖延B的checkpoint、退出/替换会话等；B若在场景门内调用checkpoint，会把等待进一步传给B所在场景。普通内存战斗不等于每击都走这条保存链 |
| 跨角色死亡工作队列 | LocalServer复用一个`DeathRewardDispatcher`，单`RunAsync`工作者逐项await资产落库/任务事务；公共`admissionGate`下还会写日志，`Save`使用`Flush(true)` | A的落库拖住B的后台奖励/任务完成；A同步日志落盘也可让B的奖励接纳等门。已有内存快照时B仍可先获即时普通奖励preview，不能宣称所有奖励或技能都排在该工作者后面 |
| 同场景地面投影 | `GroundTreasureProjection.Commit`持每场景投影门执行终端DB commit；严格落地/拾取可走`BusinessTransaction.Commit → GroundTreasures.Commit(... Native.Commit)` | A提交慢时B地面快照/拾取可等待，B自身场景刷新又可能影响其后续会话输入。该门独立于世界权威门；普通异步资产的内存投影提交回调无SQL，不把两条路径混同 |
| 全服共享容量 | 有界PG连接池、兼容连接准入和资产保存工作池 | 慢操作占满连接或工作者时其他角色排队/受有界背压。单个角色一次操作通常不会占满整个池，属于容量竞争，不是同一角色行锁直接锁住全服 |

已排除的误判：`operationGate`及角色Strict门按会话/角色区分，不会直接锁B；PG角色行锁通常仅锁该角色。四个逻辑资产分区会短时串行同分区内存计算，保存在门外，不再因一个PG保存慢长持分区门。`TryCommitPlayerEquipment`通过`RunPlayerResourceCommit`在存储回调前`Monitor.Exit(gate)`，装备重算资源入口已移出场景长锁，不继续按旧报告列为场景持锁PG。在线普通药剂、普通战斗耗材/耐久和正常内存奖励亦复用已改入口。

优先进一步解耦严格业务的场景回调、跨角色HP写入门及死亡工作队列角色间调度。角色内顺序、资产原子性/版本和场景短时权威修改仍保留，不能以“去掉全部锁”代替改职责。此次仅更新审查记录，未触碰其他负责人在途代码。


后续第一轮源码改造见[场景存储解耦](../implementation/scene/scene-storage-decoupling-20261012.md)：无需Buff回收的通用进度/HP入口、显式及进退场checkpoint移到场景门外，HP写入按角色分开，死亡队列改为角色FIFO与4个公平工作者。必要编译和12文件检查通过，回归待集中测试，未部署；Buff回收/复活、同步日志和严格地面投影仍按新记录保留边界。


续批源码已处理第一轮余下的Buff回收/复活、地面投影加载/终端提交和死亡日志接纳公共门；同时移出持久Buff/已产出场景事件的快照保存。共享门仅做捕获/元数据/短时发布，日志、SQL及角色接纳计算在门外。详见[续批实现与集中待测](../implementation/scene/scene-storage-decoupling-20261012.md#续批buff回收复活地面投影与日志接纳)。此前表格为审计时状态，不能继续当作这些入口当前持锁证据；新授予/Once效果的严格回调及全服池背压仍存在，不以本批编译证明多人等待全部消失。本聊天未部署，未执行回归。


三个余项续批：新授予/Once、目标工具及同场景传送的存储回调已通过公共角色预约移到场景门外；前面的“严格回调仍有门内提交”是此前源码状态，详见[最新改造与待集中测试](../implementation/scene/scene-storage-decoupling-20261012.md#三个余项续批授予once目标工具同场景传送)。保留相同owner/角色/目标预约，其他对象短门内操作继续。必要编译0警告/0错误与15修改生产文件检查通过，未回归、未部署；最新编译收口记录以实现文档为准。


## 再审查：仍有A拖住无关B的入口

2026-10-12用户要求“再查查还有A锁B的情况吗”。本次只读当前源码和运行入口装配，不改生产代码、不连接数据库、不编译或执行测试、不备份或部署。下列是源码已确认的等待机制，延迟幅度与触发频率待集中采样；不能当作已经复现具体玩家卡顿。

### 优先处理的三项

| 范围 | 当前源码与链路 | 可确认的影响 | 建议 |
| --- | --- | --- | --- |
| 所有使用同一商城管理Store的角色 | `Program.cs`装配共享`mallManagement`；`ItemMallStore.CapturePolicy → management.Catalog → Snapshot`，`ItemMallManagementStore.cs:52`在`lock(gate)`内Open、Begin只读事务、SELECT revision及必要的商品/树读取。即使cached revision相等，每次仍先执行revision查询并在门内释放事务/连接 | A打开/查询/购买商城等待PG时，B同Store目录读取等同一个应用门。只读查询不会因此变成PG写锁，但共享应用门仍将网络等待串行化。该路径不等于普通NPC商店 | 按已有`ConfigurationSnapshot`方式后台刷新不可变商品目录；请求无锁读取已发布版本，实际购买原事务内校验商品/版本与资产，保留商城高价值保障 |
| 所有活跃角色资产租约 | `CharacterAssetCoordinator.RenewLeases`把所有角色交给一次`persistence.Renew`；`PostgresCharacterAssetPersistence.cs:154`以一个事务UPDATE多条`character_asset_state`，读完全部RETURNING才commit，未拆角色故障/超时。全批异常还会写入所有非隔离角色的Failure | A状态行被占用时，整次续租等候；执行中已更新的B行可一直持锁到这批commit/rollback，B保存也可能被拖住。持续续租失败拖到健康B租约过期后，B内存资产准入也会被拒绝。这不是B角色行天然锁A，而是一个事务把它们绑在一起 | 独立于保存/加载的续租工作，按角色或不等待冲突行的小批次接纳；被跳过/超时的角色单独重试，健康角色及时确认。不能把被跳过的角色直接判为owner被替换，也不能一批失败冻结所有角色 |
| 配置了活动策略的场景 | `SharedSceneInstance.UpdateActors → AdvanceActivities → SceneActivityPolicy.ReadOpenStates → ClientSceneActivityCatalog.ReadCurrentSchedules`；`ClientSceneActivityCatalog.cs:68`持共享门，每2秒同步`File.ReadAllText`并解析校验设置。调用者当时还持其场景门 | A场景刷新活动文件慢时，B使用同Catalog的场景等待共享门；A自身场景也被文件I/O拖住。未配置活动策略的场景不走此链，不能说全服每个Tick都读文件 | 后台刷新不可变活动快照，Tick只读已发布状态；保留坏文件关闭活动及来源一致性规则，不能为了无等待永远保留过期开放状态 |

### 仍有等待，但需要区别性质

1. **4个资产逻辑分片的计算门**：`CharacterAssetCoordinator.Gate`按`character % Shards`选择共享门，默认Shards=4。`Purchase`和`Mutate`在门内执行calculate、复制/扫描背包及publishMemory；奖励/拾取的publishMemory还进入地面投影短门。A的大背包、批量奖励或嵌套投影等待可推迟同分片B读取/操作。PG Save/Load/Refill已经在门外，不能再写成“保存PG时持资产分片门”。此外`inventory.GetDefinition → ClientItemCatalog.GetItem`是按物品Lazy加载，首次资料缺失缓存可能在calculate内读取静态资料，不能将所有候选计算绝对断言为零I/O。后续先采样门内时长，分离资料预备、计算及短时发布，保留角色版本/顺序。
2. **资产共享FIFO工作池**：`CharacterAssetCoordinator.Worker`默认4个工作者，同队列执行保存、加载、ID预留、续租和释放。B登录重载/ID补充可排在其他角色后台保存之后；多个慢操作占满工作者时会波及其他角色。属于共享容量和任务优先级问题，未发现新增“单A保存长期持全服资产门”。死亡奖励目前已按角色公平队首调度，不能拿旧全服单工作者描述它。
3. **HP批次完成屏障**：`CharacterCombatStore.Checkpoints.cs:60`虽然按角色Writer并行最多4项，但`Parallel.ForEach`完成整批后才返回，宿主下一批保存等前一批。一项慢保存可推迟未进入该批的B；同批健康B已经成功的事务不回滚。默认关闭在线周期保存时仍可能在退役重试或显式批保存触发，不能写成每击等待此屏障。
4. **静态资料首次加载门**：碰撞Catalog在共享cache门内读取/解码网格，独立Biology reader在共用门内加载相关资料。A首次进新地图、首次召唤/定义解析可推迟B同类首次加载；已加载场景并非每击重新读碰撞库。缓存首次加载与活跃战斗应分别计时。
5. **共享容量**：PG连接池、兼容连接准入及.NET线程池仍有有界/调度容量限制。新的每场景独立Tick没有每轮join或全场景foreach同步Dispatch，但同时多个同步回调耗尽线程/连接时，独立循环仍可排队。不能把“逻辑隔离”说成物理资源无限隔离。

### 应保留、或已排除的误报

- 会话`operationGate`、角色Strict/HP Writer、同目标工具预约、同owner效果预约：保护同一状态顺序。A与B操作同一目标/owner会冲突，这不等于无关角色被全服门阻塞。
- `BusinessDatabase.RequireAccount`在商城购买/领取及账号共享源神等事务中锁同一account行：同账号两角色可能等待，这是共享账号钱包/资产的原子性边界；不同账号不因这一行天然串行。
- `ServerRuntimeConfiguration.Current`使用`ConfigurationSnapshot.Current`的Volatile不可变快照读取；后台Reload自己的门内SQL不要求游戏Current读者拿门。不能和上述商城Snapshot/活动文件回调混同。
- 模式升级/开发角色整备的advisory/table锁是显式维护入口，不是正常每次战斗执行路径，本批未执行这些命令。
- 前批通用严格角色回调、Buff回收/复活/新授予/Once/目标工具/传送，及地面投影终端commit已门外保存；场景Tick已独立。未把历史源码状态继续列成当前剩余阻塞。

建议顺序为：商城目录同步查询、跨角色批量续租、场景活动配置I/O，然后按采样结果处理分片计算、工作池优先级和HP批调度。集中待测应覆盖：A资产状态行持续占用而B续租/保存成功、A目录刷新PG变慢而B打开商城不等、活动文件慢读/坏文件而无关场景Tick继续，以及大量后台保存时B登录/补ID的等待时间。此轮只更新审查记录，不以源码结论替代压力实测。


三项优先入口已按后续用户指令改造，见[商城／租约／活动配置解耦](../implementation/services/mall-lease-activity-decoupling-20261012.md)：请求读取发布目录，购买同事务校验；续租按角色SKIP LOCKED并独立调度；活动Tick只读带新鲜度期限的后台快照。上表为改造前审查证据，不再代表这三处当前源码仍持共享门执行I/O。只做必要编译/修改文件检查，集中验证及部署未执行；其他分片计算、工作池与批屏障范围仍保留。


## 2026-10-12 本轮三项处理进展

资产分片计算、保存工作池排队与HP批次屏障已按[角色隔离记录](../implementation/services/asset-work-health-isolation-20261012.md)改造；默认分片只表示逻辑映射，运行HP不等整批。原事务、版本、冻结批次防重保留。仅必要编译及修改文件检查通过，多人延迟、容量与故障场景待集中测试，未部署。


## 2026-10-13 角色等待与共享连接容量续批

新发现并改造：严格操作在租PG连接之前进行角色预约与脏状态提交；已有钱包余额读取不再执行账号写锁。见[本批实现与待测](../implementation/services/cross-role-connection-wait-20261013.md)。33生产文件检查及必要编译通过，跨角色容量/取消/事务故障待集中测试，未部署；真实共同钱包消费、多角色事务参与者及静态冷加载另列，不宣布所有等待已消除。


## 2026-10-13 共享容量与静态首次加载续批

PG统一池加入前台、后台保存和续租容量/队列预算，后台HP不占前台准入；静态碰撞、生物、地图与事件首次加载使用公共按键合并入口，重用不可变依赖并在监听前预热。见[改造与待测](../implementation/services/pool-static-isolation-20261013.md)。必要编译和14生产文件检查通过，未测试/部署；物理容量、同类饱和和同键依赖等待仍有明确边界。
