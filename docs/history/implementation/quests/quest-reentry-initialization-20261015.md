# 五服务任务重登初始化遗漏修复（2026-10-15）

后续实机反馈与当前修正见[追踪残留修复](quest-tracker-live-refresh-20261015.md)：已定向确认角色191保存了3227／3232完成记录与3234活动记录；S18443还会替换追踪槽，日常刷新改走增量，入图顺序改为历史全量→MigrationDone→界面通知。下文保留本批原实现、部署与当时未核实的边界，不再作为最新追踪呈现结论。

## 现象与证据

用户反馈重新登录后任务显示回到第一个，且不能接取。当前Game日志（实例`d8deee2c37a24364bff79484ac1a5a74`）记录角色191的任务卡请求在`game-plan`阶段被`Task card prerequisites are not met or task was already delivered.`拒绝。旧诊断混合了已交付和前置不满足，且不含任务ID，不能仅凭此断定用户的PG进度回退或已丢失。

对比实际新旧入口确认：`SceneCompatibility/ZoneSession.cs`在15433场景就绪、MigrationDone和场景初始化后发送`QuestPackets.Snapshot`与逐任务状态／目标通知；现代`LocalServer.PrepareMapSeedAsync`只准备角色、背包、属性等初始化及ReadyFrames，遗漏任务全量状态。MapRuntime按15433发送这些固定ReadyFrames，不会自行读取Game任务，也不存在其他入图任务初始化出口。因此客户端初始任务条件看到空历史，会重新显示早期任务；服务端仍按Game持有的实际记录拒绝不合法接取。

这是五服务迁移时入图呈现流程漏迁，独立于上一批[奖励领取者修复](quest-reward-owner-binding-20261015.md)。后者解决交付前奖励帧构造失败，不负责重登UI恢复。没有新协议、字段命名、V15算法或IDA分析；沿用当前Impact .58已映射的S18443任务全量包及S13039状态／目标包，样本SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

## 公共修复

- `GameQuestBusiness.PrepareInitialization`以已加载的唯一Game角色快照调用`NativeQuestStore.ReadMemorySnapshot`，先生成全量任务历史／禁用分支／完成数，再复用原`ProgressFrames`生成状态、击杀和背包任务物品目标通知。
- `LocalServer.PrepareMapSeedAsync`把该组帧接在MigrationDone之后的ReadyFrames中；15433后由现有Map统一发包。适用于普通入图、重登和切图，共用完成历史、活动与可交付任务，没有按任务ID补状态。
- 入图诊断记录角色、owner epoch、内存序号、完成任务数、未交付任务ID／状态／revision、目标计数条目数。任务卡拒绝拆分为实际已交付与未接取资格失败，包含任务ID和可用拒绝原因，便于核对用户后续实机反馈。
- 没有新增任务轮询、业务SQL查询、直连PG旁路或第二份任务权威；同一入图快照生成整组帧。没有迁移、重置进度、补发奖励或修改用户角色191。

## 最小验证

显式故障组`Quest reentry Archive history, native initialization and successor eligibility`，Task入口`server:quest:reentry:repro`，只编译测试工程并选中该组。验证真实Archive领域序列化／反序列化后的角色加载值到公共任务初始化帧，使用合成定义49950等隔离机制，不代表游戏任务ID或成功例外：

- 完成／进行中／可交付状态、禁用任务和完成数恢复；全量历史先于状态通知。
- 部分击杀进度与背包任务物品数进入同一初始化全量包，并产生对应目标通知。
- 已完成任务不再允许重复接取，其前置约束的后续任务恢复可接取资格；空任务记录不制造完成历史。
- 不打开业务数据库，不新增开发schema，不改用户角色。Archive wire roundtrip不是实际PG保存／加载的完整验证，也不是客户端显示验收。

首轮夹具误用脚本slot0（`#:`后实际首指令slot1）导致计数断言失败；按解析后的真实slot修正夹具后`selected=1 passed=1 failed=0`，没有为修复夹具修改生产计数算法。日志为`work/logs/20261015/quest-reentry-{build,repro}.log`。必要五服务生产增量编译0警告／错误，见`quest-reentry-five-services-build.log`；两个修改生产文件reuse通过。没有运行整组历史任务测试、全量测试或数据库巡检。

## 运行与实机边界

本批沿用此前用户授权的任务修复与更新范围，使用当前五服务管理入口：增量编译、`down all`排空、停止后刷新构建pin、`deploy all`完整构建及依赖、`up all`。停服正常完成，无强杀；Archive最后停止，PendingOperations／UnresolvedOperations均0。管理证据为`work/logs/20261015/quest-reentry-{refresh-pins,fleet-down,fleet-deploy,fleet-up}.log`。

2026-10-15 23:35～23:37更新后，管理器认证确认Archive33220、Login4996、Game29476、Map33804、Gateway33952均Ready／AdmitsNewWork=true；6545–6548由Gateway33952监听。新Game运行副本`Impact.Game.dll` SHA-256为`e4bea88a8410cfaf7a242bfbd42a87ea4f09dfaa88a1627405c4710a8ced2020`、Core为`60a72f8dd93d223f5ad7a8e074d3508f08eac93915cf76e5f99d278402e59eec`，与完整GameHost构建依赖一致；保留上一批奖励领取者修复。证据为`quest-reentry-fleet-after.json`及`work/exports/quest-reentry-20261015/{fleet-ready,game-snapshot}.json`。

当前源代码证据足以确认初始化遗漏，尚未据此宣称角色191的完整PG历史已核实无损。实际重登日志和客户端显示、后续任务接取及跨图恢复仍需实机核对；其它任务脚本族与故障恢复待集中测试。
