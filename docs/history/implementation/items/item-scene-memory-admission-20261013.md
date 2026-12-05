# 普通道具施法、自身效果与场景待办的内存接纳

2026-10-13，按用户本轮普通道具与开箱内存化要求完成源码改造。本页记录施法货币道具、自身 Buff／场景事件道具和使用后生命周期部分；即时开箱、其他普通使用及整体编译检查由本轮集成记录统一登记。本模块未编译测试项目、未执行测试、未连接业务库、未升级或部署。

最终生产编译0警告/0错误、35文件复用及修改文件检查见[整合记录](ordinary-item-memory-async-20261013.md)。新增玩法与故障场景仍待集中测试。

## 范围与资料边界

继续使用当前 Impact `ClientItemUseCatalog`、`ClientQuestSceneEventCatalog` 与公共战斗效果 Runtime，不引入新的物品 ID 例外或静态定义副本。资料仍来自 `impact_client_18_0_1_58.db`，原始 `client_id/client_key` 及已有字段解释保持不变。本批未重新查询资料或做 IDA 分析，不增加宏／字段已确认结论。

既有 Catalog 约束的客户端 SHA-256 为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引 SHA-256 为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。V15 不作为本批当前资料或协议证据。

## 已实现的源码行为

- `SelfEvent/SelfBuff` 开始施法只做角色内存预检，`Changed=false`，不扣物、不设置 CD、不推进资产序号。重复开始仍由会话的单一施法状态拒绝。
- 完成时重新核对原实例、槽位、等级／职业／上下限、共享 CD、当前生命与位置、NoItem 控制和当前角色 lease。自身效果列表必须完整匹配当前物品定义；场景 roots 必须等于实际固定效果结果，不能用请求意图补 root。
- `PlanSelfEventItemMemory` 复用公共 source 校验、消耗计划和 CD 算法，将扣物、CD、实际 Buff 叠层／绝对截止时间、每次场景调用的稳定内部 GUID 与任务 Ready 状态放入同一个 `CharacterAssetMutation`。
- `TryCommitMemoryItemEffectState` 复用现有战斗效果提交核心。角色提案先完成冻结和容量检查，再由所有受影响的属性工厂预编译当前及未来期限帧，最后一次接纳资产与实际效果。失败不先消费；内存能力禁止业务 SQL。实际 roots 已入同一角色 outbox，因此 `sceneEventsPersisted=true`，不再同时进另一个场景 producer。
- Ready 计算使用提案后的库存和实际 `ProposedKnownStates[self]`，不会用施用前的 Buff 事实提前或推迟任务状态。
- 施法型个人货币道具开始使用核心 `PlanMemoryUse(validateOnly:true)`，完成使用公共 `TryCommitPlayerMemoryAssets` 和一次 `Mutate`。多币种预检、消费、CD、余额和任务 Ready 同批接纳。它不重建战斗属性、不改变当前 HP；Host 合入钱包变化时保留已有 Fury／Buff 运行属性。
- 施法状态在接纳／发包前关闭，已接纳结果不因发送失败再次计算或消费。移动、受伤、死亡、控制变化和实例替换拒绝仍清理原施法表现。
- 在线持久效果 checkpoint 与场景 producer 转角色待办改走显式内存生命周期能力，保持当前 scene gate／lease，期间只作有界纯计算与一次角色提案接纳。失败不前移效果 revision、不移除 producer 前缀；成功后只移除已接纳前缀。旧释放场景门进行 SQL 的兼容 API 不参与在线路径。
- 纯场景能力内捕获已提交 Buff 事实时不再次推进 `UpdateActors`。能力入口已推进时钟，提案期间的只读事实保持与最初 actor 一致，避免读取触发递归效果提交或跨阶段 HP 变化。
- 异步 PG 保存仍由现有角色资产负责人固定批次、归属／版本检查和批次回执承担；本批不另建保存队列或连接，不要求新 schema。在线 HP 仍由场景内存维护。

SQL 兼容路径与在线路径共用 source、资格、事件分支和 CD 算法。公开 `UseSelfEventItem` 在线仅允许无变化预检；在线完成必须持有真正场景内存能力，错误或暂停状态不会回退 SQL。

防重沿用已映射协议的边界：同一未完成施法、同一固定保存批次与同一内部场景待办身份不重复执行。当前道具请求没有已映射的客户端稳定命令身份；前一操作完成后再次发来的独立相同请求按库存和 CD 重新资格判定，不能宣称具有跨独立请求的网络幂等保证。

场景短门仍用于实体与效果原子发布。这里移除的是等待业务数据库和释放门后接受旧投影的过程，不声称消除 CPU、网络或公共资源的竞争。

## 修改区域

| 文件 | 本模块区域 |
| --- | --- |
| `Hosting/ZoneSession.SelfEventItems.cs` | 开始／完成施法、实际效果与同批 Ready、公共库存／任务出口 |
| `Hosting/ZoneSession.CurrencyItems.cs` | 货币施法预检／完成、公共纯资产能力和运行视图 |
| `Hosting/ZoneSession.QuestSceneEvents.cs` | 两种 checkpoint 与场景待办 Host 共用方法，其他任务区域保留 |
| `Persistence/ItemSceneEventStore.cs` | 在线预检分支、共享资格／分支算法、原有 SQL 兼容路径 |
| `Persistence/ItemSceneEventStore.Memory.cs` | 持久效果和 producer roots 的公共纯计划 |
| `Persistence/ItemSceneEventStore.SelfMemory.cs` | 新完整自身道具提案、实际效果闭包与角色条件 |
| `Domain/SharedSceneMemoryItemEffects.cs` | 效果、checkpoint、producer 的当前 lease 内存能力 |
| `Domain/SharedSceneCombatControls.cs` | `CaptureCommittedPlayerEnchants` 在纯能力内不重新推进时钟的单项 guard |

`ZoneSession.cs` 请求分类、维护调度和退出调用由本轮集成区域修改：在线施法／场景待办不再以资产刷盘完成为运行前置；退出复用新的 `CheckpointProducedItemSceneEvents`。它不属于本模块整份文件归属。

## 待集中测试

本节全部未执行，不能把历史 SQL 夹具或编译结果当成本批运行验收。

1. 同类自身道具与另一条资料记录：零施法、普通施法、附加 Spell 准备、消耗型／可重复型、有限／永久 Buff；一次消费与实际叠层、到期、重入一致。
2. 施法中连续点击、移动、受伤、死亡、NoItem、换槽／替换实例；拒绝后库存、余额、CD、序号、Buff 和 roots 都不变化，施法表现清理。
3. 物品等级／职业／最大等级、错目标、未知事件、无有效分支、效果根缺失／额外／被抑制、root 列表不匹配：在接纳前明确拒绝。
4. 工厂当前帧及未来期限帧编译失败、角色容量已满、当前 lease 退休／暂停／丢失：不先扣物或接受 lasting outbox，不回退 SQL；其他角色继续动作。
5. 自身效果带任务 Buff 条件与库存目标：Ready 使用提案后的真实 Buff／库存，同批保存后恢复一致；发送失败不重做已接纳操作。
6. 施法货币道具多币种上限和共享 CD，第二余额拒绝时整批不改变；重复完成不重复入账，临时最大 HP／Fury 属性不覆盖永久输入。
7. 有正在冻结／失败重试的旧 PG 批次时继续施用和到期；新提案保持角色顺序，旧确认不覆盖后续 Buff、库存、余额或已完成 outbox。
8. checkpoint 同 revision 不重提案，失败保留 producer 原前缀，成功只移除已接纳前缀；actual roots 不在 transient producer 重复派送。
9. 正常离线／停服排空与重连恢复剩余 Buff 截止时间、场景待办稳定身份；同一固定保存批次确认丢失重试不重复消费／触发事件。
10. 多角色交错普通使用／战斗／购买、数据库不可用与队列满边界：A 的保存失败不让无关 B 的施法等刷盘。延迟收益和真实客户端表现仍待测量。
