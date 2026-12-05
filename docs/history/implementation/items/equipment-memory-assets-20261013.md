# 在线换装与背包内存提案（2026-10-13）

状态：实现完成；本模块轻量复用检查通过。生产增量编译0警告/0错误及完整选定文件检查见[本轮集成记录](../services/ordinary-module-memory-20261013.md)。未运行测试、连接开发 PG 或部署，以下场景待集中测试。

## 统一入口与边界

- 在线角色绑定 `CharacterAssetCoordinator` 时，移动、交换、自动穿脱、拆堆、丢弃、整理均基于该角色当前资产快照计算并进入共同异步保存批；不先 Flush，也不在内存未加载时回退写 SQL。
- `InventoryStore.MoveCore`、穿戴资格、装备槽选择和 `EquipOwnedTemplatesCore` 由在线纯提案与脱机 SQL 适配共同复用。继续按资料中的装备类别、主副职业、等级、体型、装备分数及源神分数限制判断，没有新增物品 ID 例外。
- 体型及账号源神分数在角色资产加载时冻结为 `EquipmentEligibilitySnapshot`，与角色属性、背包同一提案读取。账号源神数据的后续变化仍须由对应账号业务触发资产重新加载或有序更新这些资格事实。
- `PlayerWeaponResourceStore.RecalculateSnapshot` 复用现有资料与属性算法，同时给出永久 `PersistentProfile` 和当前 Fury 等活动属性的回执；强化及任务自动穿戴复用这个入口。

## 场景与资产原子接纳

`TryCommitPlayerMemoryEquipment` 持场景短锁，在当前 lease 下进入一个角色资产提案；顺序为场景、角色、属性工厂。回调只允许纯内存计算，`SceneMemoryProfileCommit.IsActive` 与业务数据库入口的禁止 I/O 检查配套。

资产计算、冻结、容量与 ID 预检先完成，随后 `SceneMemoryProfileCommit.Commit(profile, acceptAssets, removeEffects)` 预编译最终属性来源及所有未来到期帧。仅在全部编译成功后调用一次 `acceptAssets`，再发布已编译的场景状态。失败不消费提案保留的实例 ID、不接受库存变化，也不发布新属性帧。范围不包含灾难性内存分配失败；调用方不得在接纳回调中自行执行 I/O 或任意可失败业务。

任务回收 Buff 使用既有公共 runtime 的实际实例身份和贡献来源；装备／成长新计划与 Buff 移除处于同一属性工厂批。未映射或身份不完整的移除仍拒绝，不将其视为“已移除”。`ProjectCurrentHp(profile, removeEffects)` 可预演最终移除后的 HP 上限。

在线 HP 仍由场景持有。提案属性基线不保存临时 Buff 的最大 HP；场景在新完整临时上限内保留当前 HP，成长沿用公共成长回血规则。`SceneHealthCommit.AppliedProfile` 是含完整临时上限的运行视图，保证 `CurrentHp <= MaxHp`；调用方只将 `PersistentProfile` 交给资产存储。

同一个 `SceneMemoryProfileCommit` 只能在创建线程、有效作用域中提交一次；递归提交与作用域结束后重用均拒绝。属性工厂即使来源行完全相同，更换编译器也先验证未来到期帧，避免先接受资产再因计算失败留下半成状态。

场景任务赠予 Buff 的持久状态另通过 `TryCommitMemoryCombatEffectState(lease, proposal, bindings, acceptOwner)` 复用现有效果提交算法。角色回调先冻结／检查其资产提案，再调用一次 `commitScene(acceptAssets)`；公共效果入口预检所有受影响工厂后接纳资产，随后发布控制及 Buff 通知。不使用原先释放场景锁执行存储回调的同步路径。HP／周期直接生效仍遵守原独立效果入口资格，不为任务 Buff 放宽。

## 出口与兼容

聊天与客户端既有入口不变。移动 ACK 后继续走 `InventoryStatePublisher`，派生属性继续走 `PlayerDerivedStatsPublisher`；任务自动穿戴也复用已接纳回执，不二次进入旧同步重算。持久化成功由公共保存批负责，发送失败不重做已接纳提案。

未绑定在线资产的兼容路径仍保留原 SQL 事务、同连接库存移动及属性重算；直接调用 `EquipOwnedTemplates` 不允许绕过已绑定在线角色的原子场景提案。

## 验证记录及待集中测试

- `check_server_reuse.py --files ...`：15 个本模块生产文件 PASS；未涉及新的字段语义，不运行资料数据库字段检查。
- 收口补充效果内存入口后，`SharedSceneMemoryResources.cs` 与 `SharedSceneCombatControls.cs` 两文件复用检查 PASS；任务 Buff 持久状态与效果同批接纳、容量拒绝不生效待集中测试。
- 新增 `SceneMemoryProfileCommitTests.Run` 测试源码，尚未编译、运行：临时 HP 上限下换装不丢失 HP、永久／运行视图分离、非法计划接纳前拒绝、作用域单次使用与关闭、相同来源更换编译器时的未来帧失败。
- 待测：连续换装与战斗来伤、换装期间 Fury 变档与 Buff 到期、成长同时回收最大 HP Buff、强化失败及成功后属性一致性、主副武器与时装资格、背包拆堆／合堆／交换／整理及自动穿脱、任务自动穿戴。
- 待测：保存暂停或短时锁冲突时同角色提案保序且其他角色可继续；容量拒绝时库存、属性、实例 ID 与序号均不前进；冻结旧批提交不覆盖后续换装；退出最终保存；网络发送失败后重连不重复扣物。
