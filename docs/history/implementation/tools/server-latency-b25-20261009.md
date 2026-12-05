# 服务端请求延迟诊断 B25（2026-10-09）

本轮针对用户反馈的入城、购买、穿戴卡顿。真实运行日志确认这些请求在服务端已有秒级处理区间；
只读定向测量进一步确认普通物品定义读取重复扫描资料字段字典，是购买、穿戴和库存初始化的共同热点。
首个 Zone 会话的全部 4.806 秒尚无内部阶段计时，不能将整段都归因于字典查询。

## 样本与方法

- 当前 Impact：18.0.1.58，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 本轮原服务端：PID **44852**，独立运行副本 `work/runtime/server/932897f2f5ee475b983cc7bb2d9396fc/Impact.Server.dll`，SHA-256 `0e14ac2a17c8e392af16b33cd4b7ec1560e688e66b8caf82d3654afd945c8eb2`。
- 原始日志：`work/logs/20261009/local-server-143624-382.out.log`，1,481 行，SHA-256 `49e1d95f0cb42572529d48ae9cfc0b88f053fd7da43a3caa8f405ecf21a36efb`。
- 资料来源仍为只读规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，`C_Item.ini` 的 `source_id=71`，表 SHA-256 `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`，resource hash `dea86bb82828017c`。
- 延迟按服务端完成 `ReceiveAsync` 与 RC4 解密后打印的 C→S 日志，至同连接 handler 完成日志计算。原始时间戳保留 100 ns 精度。这个区间包含同步查询、gate 等待、事务与发送；不包含用户点击至服务端接收之前的时间，也不直接测客户端渲染。
- 完整连接 3 共解析 447 次完成请求及 1 次 IOException 中止。请求之间的 host 日志空闲间隔独立保存，没有混入单条请求处理时间。

解析脚本、逐请求 CSV、完整 milestone JSON 及只读 query plan 统一保存在
`work/exports/18.0.1.58_21b311448cd9/server-latency-b25-20261009/`。

## 已确认：真实请求耗时

以下时间为 2026-10-09、UTC+08:00。响应栏列当前映射的完成业务；逐条日志定位见右列。

| 环节 | 请求 → 回包 | 请求时间 | 处理完成时间 | 处理 ms | 日志行 |
|---|---|---|---|---:|---:|
| Zone 认证与玩家会话创建 | C56142 → AuthenticationReady | 14:41:49.7099316 | 14:41:54.5161000 | 4806.168 | 54–56 |
| 场景准备 | C43672 → S28745 | 14:41:54.5418436 | 14:41:54.5469375 | 5.094 | 57–59 |
| 玩家初始状态 | C49132 → S4038 | 14:41:54.6985841 | 14:41:54.7008842 | 2.300 | 60–62 |
| 初始化 2/12 | C17065 → S42300 | 14:41:54.7102088 | 14:41:54.7110216 | 0.813 | 63–65 |
| 初始扩展属性 | C44875 → S57005 | 14:41:54.7189800 | 14:41:54.7216618 | 2.682 | 66–68 |
| 装备与已学技能 | C34542 → S4480 | 14:41:54.7277391 | 14:41:55.2857281 | 557.989 | 69–72 |
| 初始化 5/12 | C2202 → S57168 | 14:41:55.2946434 | 14:41:55.2951875 | 0.544 | 73–75 |
| 初始化 6/12 | C18883 → S54013 | 14:41:55.3033579 | 14:41:55.3037578 | 0.400 | 76–78 |
| 初始化 7/12 | C32821 → S42299 | 14:41:55.3116331 | 14:41:55.3119950 | 0.362 | 79–81 |
| 初始化 8/12 | C55902 → S54920 | 14:41:55.3202130 | 14:41:55.3205751 | 0.362 | 82–84 |
| 初始化 9/12 | C16957 → S62507 | 14:41:55.3280273 | 14:41:55.3284578 | 0.431 | 85–87 |
| 初始化 10/12 | C58694 → S11560 | 14:41:55.3368229 | 14:41:55.3372634 | 0.441 | 88–90 |
| 初始化 11/12 | C46055 → S7429 | 14:41:55.3456343 | 14:41:55.3459230 | 0.289 | 91–93 |
| 背包最终状态 | C42145 → S8383 | 14:41:55.3540525 | 14:41:55.5371730 | 183.121 | 94–96 |
| 加载完成、控制旗标、迁移及首次 AOI | C15433 → S55735 等 | 14:42:02.0341298 | 14:42:02.0678433 | 33.714 | 186–190 |
| 有效 NPC 对话 | C27827 → Dialogue | 14:43:11.7111447 | 14:43:11.8137974 | 102.653 | 858–860 |
| NPC 商店开窗 | C58997 → EnterShop | 14:43:13.3217956 | 14:43:13.3231504 | 1.355 | 861–863 |
| 第 1 次购买 110178 | C56923 → S17962/S30580/S49136 | 14:43:15.1566608 | 14:43:16.9496631 | 1793.002 | 867–869 |
| 第 2 次购买 110178 | 同上 | 14:43:18.7741497 | 14:43:19.4694746 | 695.325 | 872–874 |
| 第 3 次购买 110178 | 同上 | 14:43:20.4172478 | 14:43:21.1409408 | 723.693 | 875–877 |
| 第 4 次购买 110178 | 同上 | 14:43:22.4024841 | 14:43:23.0949192 | 692.435 | 878–880 |
| 穿戴/移动 110178 | C54095 → ACK/格位/属性重算 | 14:43:35.9069261 | 14:43:38.1884275 | 2281.501 | 894–897 |

这里统计穿戴 handler 的全部执行区间。源码顺序是先发送 MoveReply，再发送格位更新，最后刷新装备属性；
原日志没有单独记录 ACK 发出时间，不能断言客户端清除穿戴 pending 必然等待全部 2.281 秒。

6 次 C59811 的完成处理范围为 **787.881–902.860 ms**、中位 **852.650 ms**；都在词条组合未完成属性消费后拒绝。
另有 3 次非取消普通攻击达到 **1097–1339 ms**；取消请求很快，不能将不同 mode 的 7 次 C31053 合成单一“攻击延迟”。
315 次移动的中位处理时间为 **0.407 ms**，其中 14:44:41.3942342 的一个尾部为 **573.802 ms**（日志 1007–1009）；
这一尾部尚无 gate/发送阶段计时，具体根因待验证。

## 已确认：请求间隔与客户端阶段要分开

S8383 的 handler 在 **14:41:55.5371730** 完成，下一条 C56951 在 **14:42:01.3156870** 才进入 dispatch，
间隔 **5778.514 ms**。该区间没有同连接服务端正在执行的请求，不能把它算成服务器处理了 5.78 秒。
它可能属于客户端资源加载、等待或调度；本轮没有客户端计时证据，不能进一步确认。
随后 C15433 的实际服务端处理只有 33.714 ms，包含首次 28 个可见演员发布。

选服、选角与两次购买点击之间的间隔也不计为单条服务端延迟。
同连接串行 receive 会让缓冲报文的 C→S 日志晚于其实际到达；本方法也不能量出这种队首排队时间。

## 已确认：共同热点是反复读取静态物品定义

修复前调用路径：

```text
InventoryPackets.EquipmentState / FinalState / Updates
  → WriteItem
  → InventoryStore.GetDefinition
  → ClientItemCatalog.GetItem
  → ClientDataCatalog.GetItem
  → 字段字典 + items view + typed definition
```

商城定义已在内存中；普通 C_Item 定义修复前没有按 ID 缓存。
每次查普通物品都打开只读资料连接、校验当前游戏/索引身份、查字段映射、查原客户端 ID 并重建定义。
其中字段映射使用 `source_table` 文本过滤。规范库 `field_dictionary` 共 **1,425,171 行**，现有主键索引以
`source_id, section_name, ...` 开始，修复前 SQL 没有使用这一入口。

```sql
SELECT sql_column FROM field_dictionary
WHERE source_table='C_Item.ini' AND section_name=''
ORDER BY source_column;
-- EXPLAIN: SCAN field_dictionary; USE TEMP B-TREE FOR ORDER BY
```

同版本、同来源、同库，将过滤身份改为已解析的 `source_id=71` 后，现有索引可直接命中：

```sql
SELECT sql_column FROM field_dictionary
WHERE source_id=71 AND section_name=''
ORDER BY source_column;
-- EXPLAIN: SEARCH field_dictionary USING INDEX
-- sqlite_autoindex_field_dictionary_1 (source_id=? AND section_name=?)
```

这是对同一规范资料来源的查询修复，不需要修改规范库或增加并行资料副本。
只读独立程序 `work/exports/18.0.1.58_21b311448cd9/equipment-latency-20261009/Program.cs` 的
`baseline.txt` 显示：普通 `GetItem(110178)` 两次分别 **166.263/165.295 ms**；
10067/10068/10069 的重复读取也仍为 **166–175 ms**，没有 warm 请求收益。
完整初始装备属性投影 warm 为 **496.812 ms**；组合词条拒绝路径 warm 为 **332.017 ms**。
同一程序只缓存 typed 静态物品定义后，每次仍重新计算玩家属性，warm 投影降到约 **0.040–0.102 ms**。
这组对照确认重复静态 I/O 是热点；它没有缓存玩家投影或放宽业务资格。

`GetObservedInitialAbilities` 只查启动时已加载的技能内存目录，本次 C34542 的 557.989 ms 不能称为“读技能全表”。
该请求与 C42145 都逐物品走上述 serialization/definition 读取链。

## 已确认：慢查询被串行处理与共享 gate 放大

- `Hosting/LocalServer.cs`：每连接 Receive → await handler → 下一次 Receive。慢请求会阻塞本连接后续 dispatch。
- `Hosting/ZoneSession.cs`：原生 Zone 请求、World 商城领取与恢复 tick 共用 `operationGate`，维持持久化和回包顺序。
- `Protocol/GameConnection.cs`：所有 RC4 回包共用 `sendGate`、逐包 WriteAsync；不能打乱密钥流和业务通知顺序。
- `Domain/SharedSceneNpcShopAccess.cs`：NPC/lease 复验与整个购买 callback 持有同一共享 scene gate，callback 内慢静态查询会让 scene tick、AOI 与其他玩家同 gate 操作等候。
- `Domain/SharedScenePlayerFury.cs`：装备属性重算同样通过共享 gate 执行持久化 callback。
- 所查 Hosting 与上述 gate 路径没有 `Task.Delay` / `Thread.Sleep`。已有 PeriodicTimer 负责场景与恢复调度，不是回复前人为等待。

因此优化应先删除重复的静态查询和无装备变化时的无谓刷新，保留同连接处理顺序、场景权威校验和动态属性重算。
不能用并发处理同连接业务或缓存整个玩家属性投影来掩盖延迟。

## 推测与待验证：首个会话 4.806 秒还需细分

56142 的绝大部分区间发生在 `new ZoneSession(...)` 返回前。
其内部同步调用 profile/库存初始化、恢复协调、装备重算与 Fury lazy 定义加载；
`ClientCurrentFuryCatalog.Load` 会读取 C_Enchant/C_Spell 全表，首次装备定义/效果消费也有冷加载。
原日志没有阶段计时，无法精确分摊 4.806 秒。

共享地图定义已由 LocalServer 在监听前编译并传入各 ZoneSession；
“shared scene joined” 的日志在构造器末尾，不代表这 4.806 秒都在生成地图 NPC。
当前首个 AOI 发布仅 33.714 ms，也不足以解释认证构造阶段的全部慢时间。

穿戴已提交，但原日志同时保留 `Equipment quality combinations need their separate attribute/effect composition.`。
本轮性能修复不能将未消费的词条效果默认为空效果通过；其完整战斗消费属于独立业务缺口。

## 建议的轻量计时点

使用 `Stopwatch.GetTimestamp/GetElapsedTime` 的单调时钟，日志保留 message/character/store/index 等定位字段；
不记录密码、票据、密钥或原账号配置。计时仅观察现有执行顺序，不移动事务或 gate 边界。

| 路径 | 需要分开的阶段 | 能回答的问题 |
|---|---|---|
| LocalServer Zone 认证 | 票据/角色查验、starter 选择、ZoneSession 构造、AuthenticationReady 发送 | 4.806 秒究竟在会话构造还是发送等待 |
| ZoneSession 构造 | profile；初始金币；EnsureInitial；EnsureContainer；恢复协调；weapon Recalculate；Fury TryGetDefinition；注册玩家/Fury；runtime 初始快照 | 区分持久化、静态冷加载与场景注册 |
| Zone handler | operationGate 等待、实际 handler、整体耗时 | 区分排队与业务执行 |
| NPC 购买 | AOI gate 检查；场景 gate/callback 总时；商店/物品/词条资料；实例生成；事务读取/写入/Commit；库存差量编码；库存/金币/完成发送 | 区分缓存 miss、SQLite 写事务与通知耗时 |
| 穿戴/移动 | 库存读取与移动事务；MoveReply 编码/发送；差量编码/发送；装备刷新/属性通知 | 真实 ACK 时刻与尾部属性重算是否相同 |
| GameConnection 发包 | sendGate 等待、WriteAsync、payload bytes | 判断发送竞争或 socket 写入尾部 |

普通请求可只在达到阈值时输出总耗时；上述首登、购买和穿戴关键点保留分段结果，避免对每条移动/AOI 发大量日志。
若后续用户仍感到卡顿，用同一真实操作与新阶段日志对照；不把 host 空闲间隔自动当成客户端渲染时间。

## 已实现：删除重复静态读取，保留动态权威状态

- `ClientDataCatalog.Get` 通过 `source_tables.table_name` 定位 source_id，再走现有字段字典索引。原始列顺序、旧资料库格式及加载时的游戏/索引身份校验保持。
- `ClientItemCatalog` 用 `ConcurrentDictionary<uint, Lazy<ItemDefinition?>>` 缓存同一选定样本的静态定义，含不存在和异常结果；商城优先级与中文名称保持。EffectIds 改为只读集合，原始字段查询仍独立返回，防止调用者污染共享定义。
- `ClientMainWeaponCatalog` 与强化属性目录分别缓存静态 Parameter85；非零品质词条组合在重算资格检查前段报告原缺口，避免加载必不能结算的静态定义。没有忽略词条效果或扩大可战斗资格。
- `ZoneSession` 只在 group0 战斗装备实例发生变化时刷新战斗属性。比较包括格位、耐久、强化与品质；背包移动、拆分及 group1 时装变化保留库存事务、MoveReply 和格位同步，但不再重算当前未消费的时装战斗贡献。
- 服务监听前预热当前已资格 class4 一级初始装备、Parameter85、Fury，以及当前落地地图已符合出生资格的 type3 NPC 对话/普通商店定义。店铺 ID 从当前资料菜单提取并去重，没有硬编码514或全商店预加载。临时装备投影直接丢弃，没有关联或修改账号。

静态缓存属于同一版本/哈希的资料快照；导入或替换资料时仍按既有规范停止消费者并重建目录。
没有缓存玩家库存、HP、怒气或属性投影，没有修改 SQLite 连接池、事务和场景 gate 边界，也没有并发处理同连接报文。

## 已确认：修复后独立测量

同一规范库、同一物品和业务输入，使用修复后的服务程序集单独重测：

| 路径 | 修复前 | 修复后 | 测量边界 |
|---|---:|---:|---|
| 重复普通物品 GetItem | 165–175 ms | 0.002–0.004 ms | 静态定义热读取 |
| 未经过 typed 缓存的 ClientDataCatalog.GetItem | 165–188 ms | 8.9–11.4 ms | 保留打开连接、校验与单行资料读取 |
| 已加载初始装备的完整重算 | 496.812 ms | 0.186 ms | 每次重新组合动态输入，不缓存投影 |
| 已加载装备的非零词条组合资格失败 | 332.017 ms | 0.049 ms | 保留原失败原因 |

上述为只读独立测量，不是更新后真实客户端点击至渲染时间，也不能直接当作整条购买或穿戴请求的耗时。
装备完整静态定义冷加载仍约1.71秒，现移至监听前；预热耗时见新运行日志。
对照原件分别为 `work/tmp/catalog-latency-20261009/{baseline,after}.json` 和
`work/exports/18.0.1.58_21b311448cd9/equipment-latency-20261009/{baseline,after-integrated}.txt`。

## 分段计时与复测边界

新日志保留 Zone 认证的 metadata/session/send、会话创建的持久化/装备/场景Fury、handler gate等待/执行，
以及购买 visibility/business/encode/send、库存 business/ACK/格位/装备刷新。阈值50ms才记录普通 handler，
购买与库存操作固定记录；未增加移动/AOI逐包计时或记录票据内容。
穿戴 ACK 与后续属性刷新现在可分别定位，原日志不能提供的阶段不再推测成同一段。

本轮没有补完整词条战斗消费，也没有把客户端等待下一条请求的5.78秒判定为服务端处理。
更新后的实机效果需要同一登录、购买和穿戴操作回访确认。

## 部署与必要检查

私有构建0警告/0错误，5组必要短检通过：ClientCatalogPerformanceTests、NpcEquipmentShopSessionTests、
CostumeSessionTests、PlayerTargetSkillSessionTests、MainWeaponStrengtheningIntegrationTests。
目标技能Session组新增真实背包移动不重算、主手穿脱仍重算、ACK→权威格位→属性包顺序及持久化属性断言。
日志为 `work/tmp/catalog-session-short-20261009/short-check.log` 与 `final-build.log`。
此前B24统一check已通过；本性能修改完成上述受影响短检，没有重复跑全量回归。

隔离TCP购买总处理17.463ms（business8.534 / encode8.492 / send0.233），背包移动1.019ms、主手卸下1.514ms。
这些fixture自行构造目录、没有经过Program预热：冷主手第一次穿戴仍743.526ms、冷会话3.17–3.92秒，
热重连0.725ms。单件未预热装备静态定义仍可能冷加载；这批数字没有冒称当前真实账号的登录或穿戴性能。

正常服务端构建0警告/0错误后，旧服已停止，新独立运行副本PID **36252**、
`work/runtime/server/c542a684835f41ed8c45ed0bf0d428a4/Impact.Server.dll`，
SHA-256 **194563b534958233543246227fe4ecebb72a114638c1efd863983a241541977f** 与构建一致。
新日志 `work/logs/20261009/local-server-150843-055.out.log` 在15:09:09确认6546–6548监听，
系统也确认6545–6548均由同一PID监听，stderr空。
启动预热初始装备1484.0ms、Fury1654.1ms；当前落地地图215种符合资格的NPC对话/11家普通商店14,334.4ms，
全部11店原生索引可解析，其中514店18个商品的冷加载830.6ms已在监听前完成。
这是把静态冷加载移到启动阶段，未消除所有未访问定义的首次加载成本。

前后只读快照确认业务schema9、integrity=ok、10件现存物品及角色profile内容哈希保持；
规范资料库 SHA-256 `badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1` 保持。
完整运行状态、源文件与检查证据保存在本轮导出目录 `runtime-before.json`、`runtime-after.json`、`final-validation.json`。
真实客户端更新后回访仍待用户重新登录并重复购买、穿戴，不能将隔离测试代替实机验收。
