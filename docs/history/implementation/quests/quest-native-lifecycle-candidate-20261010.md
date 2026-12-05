# 普通任务原生宏与事务消费者：第一批候选实现

日期：2026-10-10。用户在本聊天授权参考 V15 开始服务端代码实现。本批负责普通任务的业务消费者、持久化和定向验证；没有修改场景/战斗事件生产者、共享测试入口或运行服，没有登记客户端真实任务完成。

## 依据与范围

本页保留第一批范围。后续[3227实际点击修复](quest-click-3227-network-20261010.md)已接入运行组装/任务TCP子集及两个新宏（普通创建标志、设置复活点）；第一批“尚未组装/网络未接”不是后续源码现状。

当前版本仅为 Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，`packageindex` SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
任务资料读取现有 `ClientQuestCatalog` / `ClientResourceCatalog`，来源为规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，`C_Mission.ini` SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
四阶段字段依据当前客户端 `0x141215740 → 0x14120BEA0`，NPC/任务/物品/怪物定义继续使用原始当前 ID。

业务顺序来自[V15 普通任务调用链](../../research/v15/v15-quest-lifecycle-reconstruction-20261010.md)：V15 MissionServer SHA-256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，两者基址 `0x400000`。
本批另外检查 Mission MCP 13339 并核对模块/输入哈希，补读宏解析函数，原件在 `work/exports/v15-server_ff7e039fe330/quest-native-implementation-20261010/`。

| 补读函数 | V15 Mission VA | 已确认的参考含义 |
| --- | --- | --- |
| MC_IfCharLevel | `0x5513A0` | mode1 写接取最低等级；mode2 写完成等级，本批只接 mode1 |
| MC_IfCheckWeapon | `0x550EA0` | 参数作为武器身份的位索引；当前身份须由合格 provider 提供 |
| MC_FinishEquipItem | `0x5515E0` | 第一个参数为所需装备模板；后两参数在此 V15 路径丢弃 |
| MC_FinishItemCollect | `0x5561B0` | 物品/数量生成持有目标及完成回收，后三参数为查找节点/位置线索 |
| MC_FinishNPCTalk | `0x5549C0` | 使用任务的交付 NPC/物品生成一计数目标，不按对白参数直接确认目标完成 |
| MC_RewardExp | `0x551960` | 基础经验量写入任务奖励；最终成长消费仍需当前模块接入 |
| MC_RewardItem | `0x554CF0` | 固定物品 ID、数量 |
| MC_RewardGold | `0x555580` | 币种、数量 |

上述函数均分页终止于 `cursor.done=true`，原件为 `macro-<VA>.json`。当前同名宏的业务语义标为 **Impact 候选策略**，没有据此宣布全部当前参数、限制或官服行为相同。

## 已实现

### 状态与事务

- `QuestEngine.Refresh` 处理 Active/Ready，按新事实得到 3 或 4；不满足目标不再等同于刷新操作失败。
- `TurnIn` 要求 Ready，并重新读目标；过期 Ready 不发奖励。
- `QuestStore.Execute` 在接取效果执行后、提交前重读事实，调用 `FinalizeAcceptance`，一次事务直接保存 Active 或 Ready。重读/目标检查异常与接取动作共同回滚。
- 交付奖励、收集物品回收、目标计数清理及完成状态写入使用同一 SQLite 写事务。保留原有角色归属、并发接取/交付和一次性防重。

单次接取可能直接保存 Ready；这一内部提交策略实现 V15 的即时检查语义，不表示已恢复客户端应收到的 `3→4` 两条通知顺序。

### 原生宏参数子集

`QuestNativeRules` 注册 11 个阶段处理器；注册名称不等于所有参数家族或奖励后端已经可运行。

| 宏 | 本批支持边界 |
| --- | --- |
| If_FMS | `id;id done` 组内 OR，多个指令组间 AND；`id open` 要求 Active/Ready，多 ID open 暂留诊断 |
| If_CharLevel | `1 minimumLevel`；完成等级 mode2 尚未接入 |
| If_CheckWeapon | 当前 21 职业的位索引范围，要求同事务的 main-weapon 身份 provider；未配置时预检诊断，不用职业/装备猜测替代 |
| MonsterKilled | 当前 `monster/count/0`；计数依原始脚本 slot，第三参数其他值尚未映射 |
| NPCTalk | 无参数家族；当前任务交付 NPC 关联必须非零，事件来自验证后的对话，带对白参数的家族留诊断 |
| EquipItem | 当前 `item/1/1`；检查实际装备容器里的模板 |
| ItemCollect | `item/count/node/x/y`；目标与回收当前只覆盖已映射主背包 group0，不执行物品生成/定位脚本，不扩大到仓库或辅助库存 |
| AcceptInventoryItem | `item/9/count` 发放候选；执行器真正加入物品并检查容量，不把 9 当容器 ID；其他 mode 留诊断 |
| RewardItem | `item/count`；默认只创建普通可堆叠且不用耐久的物品，装备/品质由现有物品模块通过合格 factory 提供 |
| RewardGold | `1 amount`；更新最新角色 JSON 中 coin1，保留其他字段；明确沿用现有本地 int.MaxValue 上限 |
| RewardExp | `amount` 解析；后续 `CreateCurrent` 已接入成长同事务消费者，未配置经验的低层执行器仍接取前诊断 |

未知宏、非法参数、缺奖励后端和空目标继续在整个任务预检时拒绝。没有新增任务硬编码、静态 CSV/JSON 数据源或假经验账本。

### 权威事件与持久化

`NativeQuestStore.RecordEvent` 是服务端内部消费 API，没有客户端进度报送入口。源事件必须先由生产者确认资格。
每个事件在同一事务内给所有匹配的 Active 任务记原始 slot 计数，重算状态、保存修订号；已 Ready/Completed 的任务不继续增加击杀计数。

`RecordOwnedDeath` 直接消费现有 `SceneBiologyDeathRecord`，检查死亡记录、怪物模板与 incarnation，一批只采用 **直接击杀者** 的本地策略；他人击杀不计数。共享任务/组队资格尚未移植。
生产者传入由其会话持有的玩家 actor ID，不能使用客户端填写的 killer 或把角色 ID 当 actor ID。

模块迁移入口 `QuestPersistenceSchema.Create(connection, transaction)` 创建：

- `character_quest_objectives`：角色、当前任务 ID、原始脚本 slot、计数，外键关联 `character_quests`。
- `character_quest_event_receipts`：角色、事件类别、源身份 GUID、当前模板 ID。死亡身份采用 incarnation，对话身份采用验证后的唯一交互身份。

事件收据在重开后仍去重；同一源身份对应不同模板会报错。没有活动任务时也保存收据，防止旧事件在后续接取后被重新计入。
交付清除目标计数，保留完成状态和事件收据。收据的长期保留/压缩策略尚未制定，不能在生产者可能重放前随意删掉。
新表没有复用 V15 packed PMS key 或状态位压缩；当前协议的目标键映射仍独立待验证。

## 代码与调用入口

| 文件 | 职责 |
| --- | --- |
| `Domain/Quests/QuestNativeRules.cs` | 原生宏子集、类型化权威事实、事件匹配和效果计划 |
| `Domain/Quests/QuestEngine.cs` / `QuestRules.cs` | 即时完成、可回退状态、完成回收效果 |
| `Persistence/QuestStore.cs` | 接取后重读事实与统一状态写入 |
| `Persistence/NativeQuestStore.cs` | 规范 Catalog 定义消费、事实读取、事件去重与业务 API |
| `Persistence/QuestTransactionalEffects.cs` | 同事务金币/物品奖励及回收、经验/品质扩展点 |
| `Persistence/QuestPersistenceSchema.cs` | 模块新表迁移入口；不自行改共享 schema 版本 |
| `tests/Impact.Server.Tests/NativeQuestLifecycleTests.cs` | 原生宏夹具与可用时的当前资料定向核对 |
| `tests/Impact.Server.Tests/NativeQuestExperienceTests.cs` | 后续当前3234经验奖励、提交收据及整笔回滚联测 |

文件路径均相对 `src/server/Impact.Server/`，测试行除外。后续完整当前组装使用 `NativeQuestStore.CreateCurrent`，或由合格调用者传入 `ClientQuestCatalog` 和已注册的执行器；resolver 重载供隔离测试使用，不从请求构造任务定义。
`effects.Register(QuestNativeEffects.Experience, validate, apply)` 的执行器必须复用给定连接/事务，不另开 Store 或提前发送消息。

## 实际验证

独立构建目录 `work/build/quest-lifecycle/`，只编译服务端/测试项目，只运行既有任务测试组，没有运行全量服务端测试或全量 check。

```powershell
dotnet restore tests/Impact.Server.Tests/Impact.Server.Tests.csproj --locked-mode -p:HxsyBuildRoot=F:/AI/hxsy/work/build/quest-lifecycle/
dotnet build tests/Impact.Server.Tests/Impact.Server.Tests.csproj --no-restore -p:HxsyBuildRoot=F:/AI/hxsy/work/build/quest-lifecycle/
dotnet work/build/quest-lifecycle/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll 'Quest script slots, fail-closed preflight, authoritative goals and atomic exactly-once delivery'
```

2026-10-10首批：编译 0 警告/0 错误，定向测试 PASS，日志 `work/logs/20261010/quest-lifecycle/build-04.log`、`directed-tests-02.log`。经验接入后的最新定向组也通过，见[后续验证](quest-reward-experience-integration-20261010.md)。
覆盖接取发物后即时 Ready、uint ID、不足库存回退与过期交付拒绝、AND/OR 前置、逐 slot 多目标、源 incarnation 去重和重开、角色归属、非本人击杀、旧事件重放、NPC 目标隔离、满包/接取后事实读取异常回滚、并发交付及目标清理。
测试数据库仅在 `work/runtime/sqlite/quest-native-tests-<GUID>/`，复用既有夹具；成功后清理，没有改在用业务库。

当前私有资料库存在时额外只读核对 `C_Mission` 来源、任务 3234/3261 及现有 ItemCatalog：
首批未配置成长执行器的夹具中，3234唯一诊断为未配置 RewardExp；该低层缺后端诊断继续验证。后续 `CreateCurrent` 已通过3234完整预检及奖励事务联测。3261 的110178未截断，`AcceptCloseMission`/`RewardBuff` 保持诊断，不据此宣布新手链或实机验收完成。

## 集成与剩余前置

- 本模块没有修改公共测试 `Program.cs`；新增任务验证由既有 `QuestEngineTests.Run` 调用。总负责人已将 `QuestPersistenceSchema.Create` 登记到源码 schema12，并执行迁移与任务定向验证，日志 `work/logs/20261010/quest-migration-registration/`。实际运行库仍为 schema11、运行 DLL 未更新，不能假定在用任务新表已存在；本模块没有自行执行共享迁移或重复根迁移检查。
- 首次核查的 RewardExp 接口缺口已由成长模块交付 `CharacterExperienceStore`，任务模块完成同事务接入及当前3234联测，见[经验奖励接入](quest-reward-experience-integration-20261010.md)。在线升级同步仍待任务请求调用；不注册空消费者或平行经验表。
- 下一批任务内部事项：AcceptCloseMission、RewardBuff、AcceptSetRevive、选择奖励、完整条件/目标家族、空目标策略与循环任务；继续按当前数据和模块效果接口接入。
- 运行入口尚未组装 NativeQuestStore，事件生产链尚未调用消费者；C59378、S14457/S13039/S18443 的网络成功链及当前目标键/不明集合仍未实现，不能仅发送猜测零字段宣布跑通。
- 自动验证已通过，运行服未更新，客户端实机尚未验收。本批是可验证的服务端业务代码第一批，不是完整的起始任务客户端闭环。
