# 当前任务 RewardExp 与成长事务接口接入

日期：2026-10-10。范围：任务模块消费已交付的成长接口、返回准确提交收据，并使用当前任务 3234 做奖励事务联测。没有接入任务客户端网络或更新运行服。

## 证据与责任边界

当前 `game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，`packageindex` SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范库仍为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，不另建任务、经验或等级来源。
`C_Mission.ini` SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；`C_Level.ini` SHA-256 `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。

任务及 V15 普通交付链见[第一批候选实现](quest-native-lifecycle-candidate-20261010.md)和[V15 研究](../../research/v15/v15-quest-lifecycle-reconstruction-20261010.md)。
当前玩家经验字段、阈值选行、成长/装备基线及升级通知由[成长模块](../character/character-experience-growth-20261010.md)提供，不在任务模块复制另一套算法：

- `CharacterInitialProfile.Experience` 保存当前等级余经验；不将它写入猜测的 ExtendedProperties 键。
- `ClientCharacterGrowthCatalog` 从当前 `C_Level[currentLevel+1]` 原字段2取正常阈值；一级为 543，下一阈值为 1230。
- `CharacterExperienceStore` 在传入的任务 SQLite 连接/事务内发放基础经验，升级时重建完整属性并补满 HP。
- 一次基础奖励最多升一级、余量钳制及普通上限100是成长模块明确的 V15/本地候选策略，不是当前官服完整算法证明。

本轮只消费稳定接口，没有执行新的 IDA 分析或改写成长、战斗模块源码。

## 已实现的组装及提交收据

`NativeQuestStore.CreateCurrent(path, resources, inventory, equipment, ...)` 组装规范 `ClientQuestCatalog`、原生规则和事务执行器，并调用 `CharacterExperienceStore.RegisterQuestRewards`。
低层自定义执行器若未配置经验，仍在完整任务接取前诊断拒绝；该诊断不再代表当前正常组装缺少经验消费者。

`CreateCurrent` 接受 `activeEquipment` 和 `activeAttributeSource`，直接转交成长模块。
在线调用方须在同次共享场景 gate 内捕获 immutable 活动属性来源，并提供合格 `IPlayerEquipmentContributionAdapter`；getter 不得再查询场景。
`null` 来源只表示隔离业务验证中的明确无活动路径，不能拿固定零替代在线角色实际 Fury 来源。
提供非空来源却缺适配器时，成长消费者抛错，整个任务交付回滚。

新增 `ExecuteWithReceipt` 返回 `NativeQuestCommit`：

| 字段 | 含义 |
| --- | --- |
| Commit | 任务规划/提交结果；发布方必须先检查 Planning.Success |
| Before / Profile | 同一奖励事务内捕获的前后完整角色 Profile |
| BeforeInventory / Inventory | 同一事务内捕获的前后库存快照 |

旧 `Execute` 复用该方法并返回 `Commit`，保持既有调用者契约。
前后快照不是提交后重新打开数据库取得，不会把另一笔事务的经验、等级或库存变化误归为本次交付。
预检失败可没有快照；业务拒绝不是成功提交，不能据结果构造成功通知。

可选 `validateCommittedProfile` 在所有效果执行后、SQLite 提交前校验将交给在线场景的完整 Profile。
校验必须只验证，不发包、不重入场景/会话；抛错会同时回滚 XP、等级、HP、金币、物品、目标清理与任务完成登记。
该入口用于满足场景的“先校验，再提交”契约，不能在数据库提交后才拒绝发布 Profile。

## 在线调用合同与尚未接线部分

战斗模块已提供 `ZoneSession.CommitPlayerProgressAsync<T>` 与 `PlayerProgressCommit<T>`：会话 operationGate → 共享场景 gate → 完整奖励事务 → 场景/session Profile、等级、缓存 revision/Fury 更新 → 网络发布。
任务侧未来应把 `ExecuteWithReceipt` 作为同步 persist 委托，返回 `ScenePersistedHealth<NativeQuestCommit>`，保持捕获的活动来源；提交失败不发布，传输失败不再次执行交付奖励。
提交后只发送一次实际等级/HP delta；重入使用状态同步。本人派生属性和经验不能覆盖其他玩家的数据。

本轮没有修改 `ZoneSession` 或接入 C59378。其请求处理本来已持有 operationGate，不能直接调用再次获取同一锁的 public 包装。战斗负责人已按接口请求提供 private `CommitPlayerProgressCoreAsync<T>` 供本类请求处理直接复用，public 包装负责取锁再调用核心。
同时提供 public 纯 `ValidatePlayerProgressProfile`，任务运行调用方可将它传入 `ExecuteWithReceipt` 在提交前验证角色身份、正常等级/HP及完整攻防缓存。核心提交后再次验证并同步 Profile；任务侧运行接线尚未实现。
publish 在场景 gate 释放后进行，也不能重新进入同一个 session 的 operationGate。战斗模块报告的定向验证见[战斗记录](../combat/all-profession-skill-combat-repair-20261010.md)末节及 `work/tmp/skill-growth-combat-20261010/session-r5.log`，本模块没有重复执行该模块测试。
完整任务窗口、进度通知/全量同步、NPC 对话及死亡生产者接线仍待下一批完成，不以本批收据或成长 codec 代替任务网络实现。

## 当前任务 3234 的定向联测

`NativeQuestExperienceTests` 使用当前 `ClientQuestCatalog` 与 `ClientItemCatalog` 的实际任务 3234：
两项 `MonsterKilled 40323 1 0` / `40324 1 0`、`RewardExp 302`、`RewardGold 1 11`、`RewardItem 10534 5`。
测试角色在隔离业务库中明确置入前置任务 3261 完成记录；这不表示新手任务 3261 的关闭其他任务/buff 分支已经跑通。

已验证：

1. 完整预检不再包含 RewardExp 缺口；接取与两项目标进入 Ready。
2. 一级余经验400 + 当前基础奖励302，按当前阈值543变为二级余经验159；重建/回血、金币11、物品10534×5及完成状态一起提交，攻防缓存可以由新 Profile 创建。
3. 同时交付只有一次成功；重开后再交付不改变经验或再次升级；逐目标计数清理。
4. 经验/升级成功执行后，后面的物品奖励遇到满包：XP/等级/HP/金币全部回滚，任务保持 Ready 且计数保留。清空背包后原奖励只执行一次。
5. 目标满足后角色死亡：成长消费者拒绝，任务及其他奖励保持不变，不借发经验复活。
6. immutable 活动 Attack50 来源经任务组装转交合格适配器，升级属性保留其贡献；来源读一次且收件角色一致。缺适配器不提交部分状态。
7. 提交前在线 Profile 校验抛错，整笔奖励和计数清理回滚；前后收据与持久化状态一致，未知角色 JSON 字段保留。

活动属性用明确输入验证转交契约，没有把该夹具宣布为真实 Fury 生命周期或在线场景联测；该生命周期由战斗模块定向验证。

新增测试由既有 `QuestEngineTests.Run → NativeQuestLifecycleTests.Run` 调用，未修改公共 Program/Task。
只编译和运行任务定向组，未执行全量 check 或全量服务端测试。

```powershell
dotnet build tests/Impact.Server.Tests/Impact.Server.Tests.csproj --no-restore -p:HxsyBuildRoot=F:/AI/hxsy/work/build/quest-lifecycle/
dotnet work/build/quest-lifecycle/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll 'Quest script slots, fail-closed preflight, authoritative goals and atomic exactly-once delivery'
```

结果：编译0警告/0错误，任务组 PASS；日志 `work/logs/20261010/quest-lifecycle/quest-xp-build-02.log`、`quest-xp-directed-02.log`。
隔离测试目录为 `work/runtime/sqlite/quest-xp-tests-<GUID>/`，复用已有成功清理/失败保留夹具；没有操作在用角色数据。

## 当前状态

任务RewardExp与成长事务接口业务接入及真实资料联测已完成。后续[3227点击修复](quest-click-3227-network-20261010.md)已实现运行组装、同次会话/场景调用和普通任务窗口/状态/奖励消息，TCP定向通过；尚待统一运行更新与客户端实机，其他宏家族及全量集合仍待完成。上述“未来/尚未接线”段落保留本轮经验接口首次交付时的边界，以后续修复记录为当前口径。
源码的新表迁移归 schema12，由总负责人登记；运行更新仍由总负责人集中安排。本模块没有部署、重启或推送。
