# Game / Map 共同操作、资产预约及退休证据（2026-10-14）

现行依据为 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)。本记录描述源码接入和机制边界，不表示部署或实机验收。当前批次不操作数据库、不跑功能/并发回归、不部署；必要生产工程编译由集成负责人统一执行。

本模块修改文件的复用边界检查通过（21 个 C# 文件）；25 个所列文件的 UTF-8、冲突标记/行尾空白、JSON 与工程 XML 轻量检查通过。文件清单位于 `work/tmp/map-common-protocol/modified-files.json`；未执行功能测试，编译结果以集成记录为准。

## 已接源码

`Shared/Impact.World.Operations` 只依赖公共纯值契约，复用既有 `CommonOperationContracts` 和 `CommonOperationProgress`。共同账本、参与者账本及退休账本只在短元数据锁内更新；游戏计算、真实状态安装、IPC 和 Archive 等待均在锁外。稳定身份包含真实 Game 实例、角色 owner epoch/token、真实 Map 场景/actor incarnation、原 operation/command、typed proposal vocabulary/schema/hash/大小。

`CharacterAssetCoordinator.CommonOperations` 已接真实角色资产入口。Prepare 计算后冻结原 `CharacterAssetMutation`、入包/地面 ID 预约和结果；不安装。唯一 Commit 后通过普通 Mutate 共用的 `FreezeMutation → AcceptFixedMutation` 安装一次；无修改提案允许 revision 不变、不消费 ID、不制造资产写入。已安装但未共同放行时，读取返回冻结 Before；新保存批次不能包含这个提案，较早已冻结批次可继续解决。共同控制分阶段进入本角色内存 turn，跨 IPC 的等待只属于该 owner 的协程，不占共享工作者。

实际 Game/Map 调用链在 `GameMapBridge`、`MapCommonRpcHandler`、`MapCommonParticipantAdapter` 和真实 Map 运行入口：

1. Game 固定 proposal、预约当前 owner 的连续提交序号，角色和 actor 各自 Prepare。
2. Game 发唯一 Commit 或 Abort。资格失败需双方真实负回执；未知通信结果不能推断未执行，Commit 不因超时改 Abort。
3. Commit 后双方实际 Apply，再收到唯一 Finalize 并实际 Finalized。
4. 双 Finalized 形成 proof；双方各自 ConfirmCompletion，再以双方确认的 coordinator snapshot 执行 Release。仅本地 Finalized 或本地确认不能越过本地预约/保存屏障。
5. 后台每角色独立观察实际 Archive Committed 保存批次，按原 `LastSequence` 映射已完成共同前缀；Map、Core 及 coordinator 同步确认后裁剪 terminal 明细。

普通异步资产入口、角色归属/版本与原生防重继续复用。没有 callback、场景锁或数据库 transaction 穿过 IPC；Game 不故障回本地 PG。

## 真保存、无修改与有界恢复

`ArchiveClient.CallVerifiedAsync` 返回实际原响应实例；`RemoteCharacterAssetPersistence` 保留原 native `ArchiveReceipt` / `ArchiveOwnerReceipt`。保存证明必须来自实际 Committed，包含原 batch ID、canonical payload hash、asset version、LastSequence 和响应实例；归属释放必须来自实际 Released。连接当前健康状态、Received/Queued、Acquire/Load 或构造 DTO 都不能代替这些证明。原 v2 存档语义未伪造或降级。

首次入场保存真实初始 `CharacterLocation` 和 CapturedUtcMs，作为一次长期位置结果走普通异步批次。原 seed/hash 保持固定；Admission 的最终 ProposedAssets/Revision 也传给 Map 并在激活前安装。这个真实结果使后续无修改共同操作能沿实际已提交批次确认前缀；不能把它叫空基线，也不为每次耐久判定 Flush。普通位置结果不包含在线 HP 变化。

共同库默认 512 个数据提案、每 owner 32 个、32 MiB 数据预约；否决控制使用独立有界预算。Game 未解决的 cost/natural recovery 共 1024 条、64 MiB，单 owner 32 条、16 MiB。已解决回执另设 1024 条、16 MiB 有界缓存；真实退休结果 128 条、16 MiB，退休入场 header 2048 条，未发布入场负回执 256 条、4 MiB。容量不足在准备前否决，未知根不会因淘汰、断链或 TTL 消失。

Map 成本源有真实 actor 的 `OwnerCostSequence`，固定后重试不重计。Game 对完成或明确未准入的成本推进 compact 前缀；详细旧回执裁剪后旧 sequence 不能重新执行业务。自然事件使用 owner/scene 的严格连续 OwnerSequence，源事件等待前缀发生在 owner gate 外。全场景最大已观察序号仅作诊断，不能充当角色退休的完整前缀，也不为 A 的缺口无限保留 B 已完成序号。

## 业务算法复用

技能扣物和耐久沿 `PlayerWeaponResourceStore.PlanFixedSnapshotSkill / PlanFixedSnapshotWear`，旧本地入口与共同 Prepare 复用同一完整装备资格、扣物、耐久和派生属性算法。原 roll 只冻结一次。拾取复用 `MonsterRewardStore.PlanClaimedGroundPickup` 和公共 InventoryDeliveryPlanner，Map 保留真实 claim/距离/incarnation 权威；GroundAdded/Removed 一并交给共同结果。

自然源在真实 Map 死亡处冻结普通 FixedDrops 和 SourceEnchants，Game 不重抽普通掉落。Game 复用 `PlanDeferred` 和 `NativeQuestStore.PlanOwnedDeathsMemory`，原任务固定种子和物品 prototype 在资格重试间保留；任务、库存、经验、防重及溢出地面掉落属于同一 Mutation。只有真实双方 Abort 的可重试 Busy 才创建原自然源的新提案 attempt；source/death/drop/任务随机事实不变。普通奖励按 first-hit RewardOwner，任务按真实 killer；不同参与者的任务源以 TaskOnly 分开，不重复普通经验/掉落。客户端任务帧仍复用原 QuestPackets。

附近复活复用 `CharacterAssetCoordinator.PlanFixedRevive`，Map 先冻结真实死亡 incarnation/序号和当前资源库安全点。Game 在角色 turn 外核资料，在纯值 Prepare 中核角色 revision/等级/永久 max HP，统一清持续恢复、持久任务 Buff、死亡标志并保存长期位置；Map 恢复实时 HP、Buff、仇恨和动作。当前在线 HP 不随该长期结果写入。

## 退出与失败入场

正常退休保留真实 Game/Map 两侧 capture、原自然 owner 前缀、Map detached fence、原 Archive final Committed 和原 Archive owner Released。两侧实际 fence 及最终保存完成后才确认退休；断链、超时或租约到期不等于旧执行者已停。成功最终结果在 UI 通知及细节根清理前固定到有界缓存；发送失败不会再执行已完成退休。

Prepare 拒绝用原唯一 Abort 释放真实 Map 预约。已经双方 Abort 且 actor 从未发布的入场，再获得实际 Archive Released 后使用 `CommonRejectedOwnerRelease` 清理旧 owner/token 明细，并缓存完整负回执；未知、Applied 或 strict Committed 根不能用此入口清理。正常活跃/已提交 actor 必须走完整退休，不能走失败入场路径。

Map 在本 owner 的保存/裁剪元数据 gate 内先检查实际 Aborted 与 `RequirePreparationWindow`，再执行真实 Compile 和 journal Prepare；旧 saved/retired/negative 根不得先重占真实 actor/自然预约再由账本拒绝。该 gate 不跨不同 owner，也不等待 IPC。

严格 `ArchiveCommitted` 根及故障退休证据的库约束已实现；本批 GameMapBridge 业务提案为 OrdinaryMemory。不要把纯契约支持写成商城/充值等严格跨服务业务已经迁移或重启恢复已验收。真实 Map 业务迁入和未支持 Game-owned 原生消息的边界见集成记录。

## 待集中测试

- 每个阶段断链、超时、Consumed transport、重复/异 hash、延迟 Prepare 与原唯一 Abort；Map 换 incarnation 时拒绝移交未知根。
- 半安装读取 Before，原 ID 预约不提前消费；双方确认前不能保存越前缀，较早批次可完成；actual Committed 的 LastSequence/hash/issuer 错配拒绝。
- 入场最终 asset revision 同步；无修改耐久连续超过 32 次仍通过真实保存裁剪，未知 A 不占 B 工作者或全场景前缀屏障。
- 成本与自然奖励同时争 actor/owner 的反向依赖：双方 Abort 后资格重试，固定掉落、任务随机及 prototype 不重抽；owner 事件不越序。
- A 首击 / B 终击的普通奖励与 B 任务计数，各角色 overflow ground/pickup、任务帧、复活、安全点及冷却保留。
- 真实退出 capture/HP、final save/Release、双 fence、UI 发送失败后原根观察；失败入场 actual bothAbort+Released 后可以重新取得新 owner。
- 各个 count/byte 上限、终态裁剪与 retired cache 淘汰，pending/unknown 不淘汰；服务 drain 等待所有已接受原根，Archive 最后停止。
