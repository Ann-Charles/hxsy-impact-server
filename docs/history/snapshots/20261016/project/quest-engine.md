# 数据驱动任务引擎

2026-10-13：[任务卡开窗后NPC关闭回包回归](../../../validation/quest-card-native-close-regression-20261013.md)：按公共窗口状态阻止尾随actor0重置客户端任务上下文，保留无窗口NPC复位；开发PG内存入口单项TCP最小复现通过，完整UI链待实机／集中测试。

2026-10-12：[任务批量事实与事务快照复用](../../../implementation/quests/quest-query-batching-20261012.md)。事件先匹配、计数批量读、刷新和发布共享快照、NPC正常候选批量资格判断；SQLite／PG查询计数及余项单独登记，未部署。

> 2026-10-12持久化/调度状态：当前业务使用PG公共事务，正文SQLite描述限定原批次。接交任务、扣物、奖励与必要回执仍保持同事务，见[高价值约束](high-value-event-persistence-contract.md)。事件发现已改为[提交后通知与内存调度](../../../implementation/quests/quest-event-notifications-20261012.md)，源码及所选定向验证已交付、尚未部署；余下重复事实/发布查询见[数据库问题](../../../implementation/tools/database-operation-issues-20261012.md)。

2026-10-11：[公共传送、阶段状态奖励与体型事件](../../../implementation/quests/quest-transfer-eidolon-gender-20261011.md)。
同事务传送记录、原 World 自动交接、简单区域生产器、阶段0奖励与四体型条件已接；
3243真实场景生命周期仍阻断，接取前诊断避免空实例；定向夹具与实机边界见记录。


2026-10-11：[任务升级交付断线修复](../../../implementation/quests/quest-turnin-growth-disconnect-20261011.md)。
原生任务回执在同事务内恢复最终属性构建计划，覆盖升级与已装备武器、冒险节点、加点组合；
提交前增加缺计划诊断，日志区分落库和发布，意外连接异常保留堆栈。运行更新与实机边界见记录。

2026-10-11：`ItemGiven/ItemGot`公共NPC生产链已实现，接取派生发物、选择时扣物/领取、
同事务PMS/Ready和提交后库存/任务出口接通；同一场景gate绑定lease/incarnation。
当前84份目标族及完整3240/1079 TCP通过，其他阶段前置与实机分别登记；见
[任务物品整类记录](../../../implementation/quests/quest-npc-item-transfer-families-20261011.md)。

2026-10-11后续：[采集、自动入包与库存目标PMS](../../../implementation/quests/quest-gather-inventory-progress-20261011.md)。
内置采集同类识别、施用/打断、原生成器死亡重生、任务掉落优先入包和满包落地已接入；
MonsterTreasureGot/type2与ItemCollect/type10同步主包部分数量及重登快照，生命周期和客户端实机分别记录。
9组直接定向/23文件reuse通过；14:49运行更新PID25516，已测试DLL及备份见记录，客户端实机待重登。

2026-10-11后续：[捕鸟模式2与1070特殊呈现](../../../implementation/quests/quest-patrol-summon-presentation-20261011.md)。
统一随机点/重复点人口计数与原挂点特效出口，同类捕鸟双物件、31373三段激活、召唤道具及1105链TCP通过。
15组直接定向及12文件reuse通过，运行更新为已测试DLL/PID39928，实际客户端视觉待观察。
定义资格28/212、生成器预检16/212仍不是可玩比例；季节任务接取/奖励、模板AI/战斗及默认召唤FX保留原诊断。

2026-10-11 13:25后续：[1070召唤与生成器击杀玩家上下文](../../../implementation/quests/quest-summon-player-context-20261011.md)。
公共出生/期限/清理、精确死亡玩家与NodeGod分支已接；六种道具完整TCP及1105接取至交付链通过，
11组直接定向通过，运行已更新PID30000。当前212种定义资格28、生成器预检15，仍保留其他前置及实机验证边界。
复测命令 `uv run --frozen task server:quest:summons:check`；不按单个道具或任务加入成功例外。

2026-10-11 后续：[212种自身道具公共能力分类](../../../implementation/quests/quest-self-item-capability-families-20261011.md)。
已接实例EventState、生成器权威预检和纯前置施法阶段；图资格3/212，加入生成器生命周期检查仍1/212，
新增2条不能算接通。下一优先级为118种效果生命周期首阻断与72种生成器生产链依赖；本批尚未更新运行服。

2026-10-11 自身道具后续：[施用与完整事件生产链](../../../implementation/quests/quest-self-item-event-chain-20261011.md)
MCP恢复后已接公共施用、2051普通玩家移速、场景删除Buff、事务回执及有限Buff重登恢复。
真实3237/30300接取至交付、后继3238的TCP验证通过；清点212种直接1076自身道具，完整资格1种，
其余保持具体能力缺口。新增schema18/19，不把静态同类数量视为完整可玩覆盖。

> 2026-10-09 文档校正：业务库schema4“下次启动迁移”是引擎初版交接，后续共享业务库已有更高版本迁移，不能降级回4。任务事务原型仍不等于原生任务宏、网络成功反馈与实机任务闭环，当前边界见[状态](status.md)。

状态：普通原生宏子集、事件计数与奖励事务已实现；3227/职业分支/3234 TCP链及S18443普通角色完整状态定向通过。当前schema12，UI待实机。全库3391任务静态预检544通过、2847阻断，不能作为可玩覆盖；3235起的新手工具/事件/Buff/任务掉落/送物仍缺。完整清单见[任务前置审计](../../../implementation/quests/quest-prerequisites-and-diary-sync-20261010.md)。
本文件记录本地实现决策，不表示已经恢复官服完整任务规则。

## 证据与适用版本

仅使用 Aura Kingdom Impact / 源神启动 18.0.1.58：

- `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- `packageindex` SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- `C_Mission.ini` SHA-256：`47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
- 客户端资料库：`work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5。

**已确认**：本版任务表有 30 列，第 12/15/16/20 列分别提供接取条件、接取动作、目标和奖励脚本。
`game.bin` 的 `0x141215740`（RVA `0x1215740`）经 `0x14120BEA0`（RVA `0x120BEA0`）转换，
脚本按 `#`、`:` 分节。原始空槽保留，宏参数目前保持字符串，不凭名字推断含义。
IDA MCP、当前资料库和官服消息交叉证据见 [任务系统线索](../../../implementation/quests/quest-system-clues-20261008.md)。

**本地策略**：普通一次性任务按“未接取 → 进行中 → 可交付 → 已交付”处理；
`Active=3`、`Ready=4`、`Completed=1` 取自任务 3261 的观测，不能扩展成所有任务的官方枚举。
顶层条件及目标使用 AND；宏内部的列表、分支等由对应处理器解释。
这两项均为显式实现策略，循环任务、共享任务、计时任务及替代目标仍待验证。

## 通用算法

相同算法处理任务定义，不按任务 ID 写接取、判断或奖励分支：

1. `ClientQuestCatalog` 从只读资料库加载 `C_Mission.ini`，校验样本哈希和客户端 ID 唯一性。
   SQL 自增 `id` 不用作任务 ID；客户端 `client_id` 保留原始身份。
2. `QuestDefinition` 将四段脚本解析为“阶段、原始槽位、宏名、参数列表”。
   空的接取/奖励动作允许；未知头部、异常分节及空目标返回诊断。
3. `QuestRules` 按 `(阶段, 宏名)` 查找处理器，先验证整个任务的宏和参数。
   未支持的未来目标或奖励也会阻止接取，避免接入无法完成的半个任务。
4. `QuestEngine` 根据已有任务状态和服务端事实生成状态变化及效果计划。
   接取检查前置条件，动作执行后重读目标；刷新在 Active/Ready 间重新判定；交付要求 Ready 并重新检查目标，避免使用过期状态。
5. `QuestStore.Execute` 在 SQLite 写事务内读取状态及事实、规划、执行效果并更新状态/修订号。
   任一步失败全部回滚；同一任务的并发接取/交付只有一次成功，已交付任务拒绝再次发奖。

扩展一个宏家族即可复用所有包含该宏的任务。目标来源应为服务端维护的事实，
例如实际库存、装备、等级或经过验证的事件计数；不能直接采用客户端报送的“已击杀/已完成”。
当前事实和效果通过回调接入，回调必须使用传入的同一连接及事务。
效果回调不得发送网络消息或执行不能回滚的外部操作；消息同步应在提交成功后进行。

## 实现位置

| 文件 | 职责 |
| --- | --- |
| `src/server/Impact.Server/Domain/Quests/QuestDefinition.cs` | 表字段及脚本结构解析 |
| `src/server/Impact.Server/Domain/Quests/QuestRules.cs` | 宏注册、参数预检、条件判断及效果规划 |
| `src/server/Impact.Server/Domain/Quests/QuestEngine.cs` | 通用一次性任务状态机 |
| `src/server/Impact.Server/Persistence/ClientData/ClientQuestCatalog.cs` | 只读任务模板目录 |
| `src/server/Impact.Server/Persistence/QuestStore.cs` | 角色归属校验、事务提交及持久化 |
| `src/server/Impact.Server/Domain/Quests/QuestNativeRules.cs` | 原生宏参数子集、类型化事实及事件匹配 |
| `src/server/Impact.Server/Persistence/NativeQuestStore.cs` | 当前 Catalog/成长接口组装、提交收据、原始 slot 计数、持久化去重与死亡记录消费者 |
| `src/server/Impact.Server/Persistence/QuestTransactionalEffects.cs` | 同事务金币/物品奖励及回收，经验/品质扩展点 |
| `src/server/Impact.Server/Persistence/QuestPersistenceSchema.cs` | 目标计数和事件收据表的模块迁移入口 |
| `src/server/Impact.Server/Persistence/BusinessDatabase.cs` | schema4 角色任务表及 schema12 目标计数/事件收据迁移的统一登记 |
| `src/tools/Impact.ClientData/Program.cs` | 任务脚本结构审计入口 |
| `tests/Impact.Server.Tests/QuestEngineTests.cs` | 合成宏、持久化和并发测试 |
| `tests/Impact.Server.Tests/NativeQuestLifecycleTests.cs` | 原生宏夹具、事务生命周期与当前资料定向核对 |
| `tests/Impact.Server.Tests/NativeQuestExperienceTests.cs` | 当前3234奖励、升级属性、准确收据、并发及整笔回滚 |
| `src/server/Impact.Server/Protocol/QuestPackets.cs` | 59378读取、14457窗口及13039 kind0普通增量 |
| `src/server/Impact.Server/Hosting/ZoneSession.Quests.cs` | 任务卡/合格NPC窗口、接取交付、当前会话提交与重入状态 |
| `tests/Impact.Server.Tests/NativeQuestSessionTests.cs` | 当前3227的TCP生命周期与消费窗口防重 |

`character_quests` 以 `(character_id, mission_id)` 为主键，保存状态与单调递增修订号。
测试只写 `work/runtime/sqlite/quest-tests-<随机标识>/`；本轮没有修改在用业务库或重启运行客户端。
初版 `character_quests` 归属schema4，不能将业务库降回该版本。总负责人已登记并在12:56统一执行schema11→12目标计数/事件收据迁移，原有表摘要保持；本模块没有重复迁移在用库。

## 当前资料审计

可重复执行：

```powershell
uv run --frozen task client:quest:audit -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9_all-data-20261008
```

入口核对快照 `game.bin`、`packageindex` 与资料库元数据，只读扫描任务，不执行脚本。
2026-10-08 的报告为
`work/exports/18.0.1.58_21b311448cd9/quest-engine-20261008/audit.json`：

| 项目 | 数量 |
| --- | ---: |
| 任务模板 | 3,391 |
| 接取条件宏名 | 11 |
| 接取动作宏名 | 7 |
| 目标宏名 | 17 |
| 奖励动作标记 | 16 |
| 空目标任务 | 63 |
| 原生运行宏适配器 | 0 |

51 个标记按阶段区分；奖励段还包含待解释的数字标记，不能把所有标记都算作已确认的宏。
63 条空目标产生 `structuralErrors` 诊断，含义是当前实现需要额外完成策略，
不表示源数据损坏，也不表示剩下 3,328 条已经可以执行。
报告明确保存 `executableCoverageVerified=false`。

## 已验证与未接入部分

**已验证**：原始空槽保留；未知头部/宏/非法参数拒绝；接取条件和多目标判断；
账户与角色归属；接取/奖励异常回滚；并发和重复发奖防护；交付时重读事实；
状态重开恢复；样本哈希及重复客户端 ID 拒绝。
测试使用明确命名的 `Synthetic*` 宏，不作为原生宏语义证据。
2026-10-08 的 `uv run --frozen task check` 全部通过，包含 24 组 C# 测试、
格式/项目检查、桥接库构建及辅助工具测试；记录为 `work/tmp/quest-engine-check.log`。

**待验证/接入**：原生宏的剩余参数/家族、组队及共享计数范围、装备品质创建、buff等奖励、选择奖励、重复/每日任务及空目标完成策略；已实现的经验事务仍需在线会话及通知接线。
原始slot计数、事件收据和金币/可堆叠物品事务消费者已实现；新表schema12及3227 NPC事件/会话任务子集已在12:56更新，击杀生产者与其他目标家族仍待完成。
NPC 实例到模板的关联及接取/交付距离也需要在场景运行层验证。

后续已接入 C27827/C59378、S14457/S13039 的普通固定奖励子集，见[3227点击修复](../../../implementation/quests/quest-click-3227-network-20261010.md)。窗口状态和任务状态分别处理；S18443全量同步的不明段不以猜测数据填充，重入暂用本角色kind0增量。运行更新与原生客户端验收仍单独登记。

## V15 普通任务业务参考（2026-10-10）

[接取、目标完成与交付研究](../../../research/v15/v15-quest-lifecycle-reconstruction-20261010.md)已通过各自 MCP 核对 V15 ZoneServer/MissionServer 样本，记录调用链、地址、分页证据及适配边界。该研究轮没有修改任务实现；用户随后授权的代码批次见下节，不据此宣布当前网络接入完成。

已确认的普通流程为 `SetFMS 3 → 目标满足后 4 → 交付后 1`。接取后立即检查目标；击杀维护独立 PMS，物品目标按实际库存重算，数量不足可使 4 退回 3。数据宏 `If_FMS ... done` 的完成前置条件为组间 AND、组内 OR。接取资格脚本和实际接取执行检查是不同路径，不应声称全部条件在每个阶段都重复执行。

交付要求 V15 FMS 4，预检条件、空间和选择奖励，组织 Mission 本地效果及 Zone 奖励命令，再登记完成。该链没有等待 Zone 奖励成功应答的步骤，不能作为跨服务原子事务证据。当前 `QuestStore` 的同一 SQLite 事务与重复发奖防护继续作为本地实现约定。

候选适配项为原生条件宏、权威事件计数、接取后即时判定、Ready 的条件失效回退、原生选择奖励及容量检查。初版原型“仅刷新 Active、允许 Active 交付”的策略已在后续代码批次调整。接入时依据当前 ClientQuestCatalog、协议和客户端字段映射处理，不能使用 V15 的 16 位 ID、PMS key 或状态压缩替代当前证据。

## 第一批原生业务代码（2026-10-10）

完整参数范围、补充 MCP 地址、代码接口、验证日志和集成前置见[候选实现记录](../../../implementation/quests/quest-native-lifecycle-candidate-20261010.md)。本批提供 `NativeQuestStore.Execute`、`RecordEvent`、`RecordOwnedDeath` 和 `ReadObjectives`，原生宏计划与事实均使用当前 ID、原始脚本 slot 和同一 SQLite 事务。

已注册 11 个原生宏处理器的明确子集，包括 If_FMS 的 AND/OR、最低等级、武器身份 provider、击杀/NPC/装备/收集目标、接取发物及金币/物品/经验奖励计划。默认可执行金币与普通可堆叠物品；经验没有配置消费者时在完整任务接取前诊断拒绝，装备/品质创建需要现有物品模块合格 factory。不能把宏注册数量当原生任务可执行数量。

最新定向验证为编译 0 警告/0 错误和任务测试组 PASS（`work/logs/20261010/quest-lifecycle/quest-xp-build-02.log`、`quest-xp-directed-02.log`）。覆盖即时完成、库存失效回退、击杀计数/重开去重、非本人击杀隔离、旧事件重放、NPC目标、满包与接取后重读异常回滚、并发交付防重；增加当前3234的经验/升级/金币/物品同事务、活动属性传入、提交收据和异常整笔回滚。未运行全量 check 或全量服务端测试，未更新运行服。

首次核查的 RewardExp 缺口已由成长模块交付接口并完成任务业务接入，见[经验奖励接入](../../../implementation/quests/quest-reward-experience-integration-20261010.md)。`NativeQuestStore.CreateCurrent` 注册 `CharacterExperienceStore`；未配置经验的低层执行器仍接取前拒绝。3261 的 AcceptCloseMission/RewardBuff 等仍未接入，3234测试明确置入其前置完成记录，不代表完整新手链已跑通。

`ExecuteWithReceipt` 返回同一事务内捕获的前后 Profile/库存；会话的纯 `ValidatePlayerProgressProfile` 在提交前拒绝不合格属性。后续任务请求已在同次场景gate捕获实际Fury活动属性和合格适配器，复用已持会话锁的 `CommitPlayerProgressCoreAsync`；外部入口使用public包装，不能重入锁。

总负责人已登记源码schema12并执行迁移定向验证，记录见 `work/logs/20261010/quest-migration-registration/`，本模块未重复执行。后续3227子集通过本模块TCP验证，并由总负责人在12:56联合更新运行库至schema12，详见[运行记录](../../../implementation/quests/quest-click-3227-network-20261010.md#运行更新1256)。客户端实机仍待复测，运行更新不等于验收。

## 3227实际点击修复（2026-10-10）

窗口9是任务卡打开，窗口1才是接取。已实现 `If_CheckCreateLevelUp` 的明确本地普通创建模式及 `AcceptSetRevive` 当前图/节点验证与同事务保存；共13个已注册宏子集。合格NPC对话驱动3227进入Ready，交付经验109、金币10并保存完成；actor0结束NPC上下文不会竞争关闭新任务卡窗口。新增TCP测试验证窗口能力、状态3/4/1、防重与重入；最新日志为 `quest-click-build-03.log`、`quest-click-directed-02.log`，编译0警告/0错误、任务组PASS。细节、当前哈希、V15地址和未覆盖计数语义见[修复记录](../../../implementation/quests/quest-click-3227-network-20261010.md)。

## 后续职业任务修复（2026-10-10）

用户和13:48运行日志确认3227交付；后续职业mask1048576的3233被完整宏后端预检过滤。现已接入当前主职业身份、合格装备factory、AcceptCloseMission未接取分支禁用及RewardBuff1076→当前S002/event26→候选技能快捷栏填充，共15个原生宏子集。前文默认仅可堆叠物品、3261缺close/buff和击杀生产者未接入等描述保留此前批次范围。

`QuestStarterEffects`在同一事务内保存分支禁用和快捷栏奖励，复用物品品质及现有技能Catalog；`CharacterInitialProfile.QuestDisabledMissions`保证后续装备/成长重写保留。`QuestDefinition.StartNpcId`及`QuestSessionServices.AtNpc`区分接取/交付NPC，成功库存操作和NPC开窗前刷新权威目标。会话入口消费本人直接击杀的死亡journal，incarnation持久化去重，入场前/接取前死亡不在之后重放。

后续用户复测发现延迟和兔子数量不更新：改为共享不可变任务快照、静态资格/物品策略/成长缓存及登录/穿戴相同装备适配器，首NPC后端在启动预热；会话250毫秒周期消费死亡，依据当前客户端GetMonsterKilledPMS恢复S13039 kind1数量并重登恢复。交付后自动打开同一合格NPC、刚完成任务done前置的下一任务window1，仍等确认接取。真实记录和MCP地址、TCP防重/计数/自动开窗及本机预热耗时见[延迟与进度修复](../../../implementation/quests/quest-flow-latency-and-kill-progress-20261010.md)。此前kind1未实现和依赖下一玩家请求的描述保留历史批次范围。

最终编译0警告/0错误、任务组及快捷栏/经验/死亡journal三组相关联测PASS，日志`quest-next-build-09.log`、`quest-next-final-directed.log`。TCP覆盖当前3233和3261赠送/穿戴/交付、防重及3234在StartNPC10219接取、两种本人击杀进入Ready。新职业链实机仍待复测，kind1数量、复杂任务和原生PutOnSpell仍有缺口；当前资料、V15地址、候选策略及运行更新见[完整修复记录](../../../implementation/quests/quest-starter-branches-20261010.md)。

## 任务工具整类覆盖调查（2026-10-10）

[任务锤与工具清单](../../../validation/quest-tool-family-audit-20261010.md)按当前规范库列出272种接取配置关联的可使用物品，其中196种关联当前技能、涉及175任务；172种配置正数量接取。全库8种与锤子宏顺序相同，94种只涉及6024/1076/1092的核心宏候选，不能当作已接入覆盖。

V15 ZoneServer指定样本已确认6024→MonsterCheck、1076→ItemTriggerEvent、1092→RemoveMonster的分派及消费者地址。统一实现应复用当前C21783入口、公共物品创建/扣物/状态出口，按完整宏能力检查目标、场景事件及生命周期；单件非装备误分类和场景目标入口拒绝是共性阻断。本轮为只读调查及方案，没有修改运行消费者、持久化或运行副本，任务锤仍待实现/实机验证。

## 任务工具统一消费者（2026-10-10后续）

用户授权接入后，新增完整6024/1076/1092目标工具计划、场景gate目标校验、调用者SQLite事务内任务收据/数量/Ready、公共扣物/CD/状态出口，修复单件非装备接取误分类。155种较宽核心宏候选中15种完整静态计划通过；使用时另检查当前场景完整生命周期，不作为15条任务已验收。

同批补齐合格NPC/物件的生成器死亡事件闭包、初始禁用/启用、寿命、mode4路线动作及台词子集，复用已有运动冻结，保持NPC普通攻击隔离和工具无普通掉落。当前3235接取/使用/即时数量/Ready/交付、醒来NPC动作/台词/消失及睡着工人刷新通过自动验证，3234→3235开窗衔接联测通过。8组直接相关检查、25个修改服务端文件复用检查及新增RMI检查通过；源码、当前/V15证据、运行更新与剩余范围见[接入记录](../../../implementation/quests/quest-tool-integration-20261010.md)，实机待复测。没有重新跑全库预检或全量测试。


## 任务工具实际失败与共用事件执行（2026-10-10）

用户实际点到的S002布置49因其后继mode4路线被错误套用mode3范围门槛而拒绝。现在按资源消费者修复整类资格，并用同一SceneEventCompiler/SceneEventExecutor处理道具、死亡、巡逻事件：完整多支预检、AND短路、顺序动作和场景/后端能力隔离。全部8个当前工人以及44/49 TCP均通过。V15实际MCP模块/哈希/地址、候选边界、验证及本地更新见[事件通用化记录](../../../implementation/scene/scene-events-common-executor-20261010.md)。本批范围不含变量/延时/Buff，后续范围单独记录。

## 后续3236的任务场景事件（2026-10-10）

MC触发根、原子事件队列/schema17、实际时刻子延时、黑屏/过场及同图传送子集已实现。
后续纠正隐藏系统子效果必须取得当前客户端ID的过严阻断，公共Runtime保留本人生成资格与独立到期状态。
真实3236原始根2的领取、父Buff控制、NPC动作分派、黑屏/过场、传送和交付TCP已通过，未替换任务配置。
异体完整2055资格及实机视觉仍待验证；具体证据、范围和运行记录见
[完整控制修复](../../../implementation/quests/quest-full-control-self-system-effects-20261010.md)与
[领取及事件接线记录](../../../implementation/quests/quest-scene-event-acceptance-20261010.md)。

## 任务公共能力整类补齐（2026-10-11）

后续回收批次已接通 CheckBuff 的本人公共 Runtime 原子回收，按 ID 集合完整移除实例、控制与属性，
奖励失败保留效果，角色/集合/线程/单次作用域校验阻止重放；650 同类任务持续扫描，370 个目标族通过，
84 个同类任务完整静态通过，全任务当前 1260/3391。11 组任务定向及隔离原生 Buff 删除 TCP 通过。
其他来源和未实现生产者仍明确拒绝；详见 [Buff原子回收整类记录](../../../implementation/quests/quest-buff-recycling-families-20261011.md)。

后续已接入 CheckBuff 非回收参数族的权威观察、四比较、到期反转与锁内交付检查；650 同类任务扫描，
26 个目标族通过、7 个新增完整静态通过，当前共 1183/3391；9 组任务及 2 组直接场景验证通过。
原子回收和未实现生产者继续诊断；当前 3237 的原始 S002 event1、1076/2051 和施用链已主动定位，未宣告修复。
已备份运行库并于00:48更新本地游戏服，PID36880，运行及实机范围独立登记。
详见 [Buff 整类观察与生产者台账](../../../implementation/quests/quest-buff-observer-families-20261011.md)。

首批实现RewardGold币种、PlayerLevel、NPCItem派生接取动作及MonsterTreasureGot权威死亡/地面拾取链。
同类扫描全部当前引用，3391条任务完整静态预检从663通过增至1176；不表示1176条生命周期或实机验收。
当前3238→3239原始资料TCP连续领取、拾取、即时Ready、回收、重连和跨NPC交付通过。
8组直接相关验证与12文件复用检查通过；剩余CheckBuff、NPC送收物、时限和入场等按类提前登记。
证据、事务入口、重复物品回收、可重复报告命令及运行记录见[整类能力台账](../../../implementation/quests/quest-capability-families-20261011.md)。


## 道具效果与生成器生产者（2026-10-11 后续）

已接入公共道具效果提案、持续时间/日历候选、原子消费及事件记录、schema20恢复、到期撤销，
并补生成器出生/首次战斗/死亡/脱战的受资格约束生产入口。实际TCP验证30300、31128和30181生成死亡闭环；
212种中定义资格6、生成器预检3，不能把原118种生命周期阻断消失当作118种全通。
完整范围、参考地址、回归与剩余缺口见[效果生命周期及生成器生产链](../../../implementation/quests/quest-item-effect-lifecycle-20261011.md)。

效果宏1074/1081与本人Event_If_BuffCheck已按公共Runtime和事件编译器接线；空命令标记Buff及实际叠层持久化统一处理。
32982三段条件汇聚/恢复/到期、当前2727接取至交付和已有村医链TCP通过，前置生产夹具与隔离宏范围单独标明。
212种定义资格21、生成器预检9，均不是可玩验收比例；证据、验证与运行记录见
[效果宏及BuffCheck接线](../../../implementation/quests/quest-effect-macros-buffcheck-20261011.md)。

## 奖励实例、升级属性与后续衔接（2026-10-11）

任务奖励按普通装备、静态单件与当前词条能力生成，不再以耐久线字段套用NPC商店来源策略。
当前3241交付/升级后3242真实开窗接取、两种本人击杀信用、3242静态奖励交付、属性来源保持、
满包回滚和重连通过；47个当前奖励模板实际事务入包、119类57个模板资格/实例检查通过。
已落库成功和后续显示拒绝分开，后继缺口有玩家提示和原始宏诊断，不伪造自动接取。
3243跨图/实例传送、源神成长及性别事件，3247源神/另一MC族仍需公共生产链，详见
[奖励衔接记录](../../../implementation/quests/quest-reward-chain-20261011.md)，当前实例画面仍待实机。
