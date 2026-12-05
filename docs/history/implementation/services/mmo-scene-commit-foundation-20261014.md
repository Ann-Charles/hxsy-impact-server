# 场景共同提交公共入口（2026-10-14）

> 历史阶段快照（2026-10-14整理）：本文保留对应首批/续批的源码范围、版本与当时验证事实。正文“仅握手、PersistenceReady=false、PG/分块未接”等描述不代表后续源码状态；后续见 [Archive执行](archive-pg-execution-20261014.md)、[角色存储边界](archive-character-storage-boundary-20261014.md) 与 [IPC](mmo-archive-ipc-client-20261014.md)。同进程角色/场景提交是既有迁移机制，不能直接当跨Game/Map原子性。当前架构以 [五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本标记不宣布最新代码、schema或运行验收。

后续[2026-10-14测试部署](../../validation/mmo-pipeline-test-deployment-20261014.md)：新共同提交7类场景及原profile/资源隔离组修后实际通过，内部资格预览误拒已修，公开callback重入仍拒绝；Game已更新PID18796。下文首轮静态范围与待集成复验描述为阶段记录，复杂计算、百人同图延迟与实机仍未验收。

## 范围与状态

按[百人单服底层方案](../../architecture/mmo-foundation-architecture-plan-20261014.md)收口 P3 的共同内存提交。**源码已接入，运行行为待集中测试**；本批不运行服务、数据库、IDA、测试项目或模块回归，不切换 Archive。生产工程必要编译及所改文件 `server:reuse:check` 由本轮集成统一执行，实际结果以集成记录为准。

当前调用链仍使用原 `TryCommit...` 同步外壳，复用已有角色资产 `Mutate`、实例预留、完整提案容量检查、属性工厂未来帧预编译和 Buff 图提交。外壳不再各自实现可以重新进入的提交授权；它们转交共同的一次性 typed capability。该公共入口不含任何物品/技能 ID 例外。

## 公共契约

- `SceneMemoryCommitIdentity` 记录当前实例 key、真实 `ScenePlayerLease`、玩家 `Entry.Incarnation`、本次 proposal ID、业务类别，以及有关攻防/属性 revision 和属性 generation。不用全场景 `version` 废弃无关角色的提案。
- `SceneMemoryCommitAuthority` 绑定捕获的当前玩家、一次同步计算的线程和生命周期。调用前即消耗授权；成功、接受前 Busy/Stale、内部失败均不能重复执行同一授权。接受回调也只能调用一次。
- `SceneMemoryCommitReceipt` 仅在资产和相关场景安装全部完成后生成，含上述 identity 和单实例共同提交序号。它是内存接纳回执，**不是 PG 持久化回执**。每个在线玩家只保存最新共同回执，随真实 `Entry` 生命周期回收；profile 的 `SceneHealthCommit.CommonCommit` 直接携带它。
- 内部异常隔离当前实际参与者，保留授权身份，不把已经开始资产接纳的错误转换为“未成功、重新消费”。标记按参与者写入，不为错误处理持角色门等场景门。所有旧资源资格入口都会看到当前玩家的 fault 状态。

共同路径为：场景 capture/单玩家 reservation → 释放场景门 → 角色纯计算、冻结和容量预检 → `TryEnter` 场景门 → 重验实际依赖 → 资产接受及场景安装 → 共同 receipt → 返回原业务结果。角色门内不能阻塞等待场景门，场景 Busy/Stale 只能在接受前返回拒绝。当前外壳仍保留原业务 busy 处理；自动调度重排仅由统一角色入口按固定操作身份决定，不能重新执行已接纳消费或随机结果。

`SceneMemoryProfileCommit` 的 SQL 禁止检查继续有效。其 profile callback 外壳保留，因为实际 proposed profile 和需要移除的 Buff 由完整资产计算产生；外壳绑定公共 authority 后再安装。不能先异步修改角色、再异步修补场景并称为共同原子提交。

## 已接入口

| 同类入口 | 场景门外计算 | 提交内实际重验/安装 |
| --- | --- | --- |
| 道具库存/钱包/冷却及外观等纯资产 | 原 `calculate` 在单玩家 reservation 内门外运行 | 当前玩家 incarnation、活着/NoItem 资格；完整角色提案接受 |
| 目标工具 | 原道具/任务完整计算门外运行 | 当前玩家和目标对象/目标 incarnation、范围、目标模板及生命周期、当前目标健康预约；消费/任务与目标移除共同接受 |
| 持久自身效果 checkpoint | 捕获固定实例、owner persistent revision 和 scene elapsed，角色快照门外冻结 | 同 runtime、同 owner persistent revision；不受其他 owner 或无关周期 clock 变化触发无效重写 |
| 已生产 scene events checkpoint | 捕获固定事件前缀，角色 outbox 门外计算 | 当前前缀/容器身份仍匹配；前缀删除与资产接受同核完成 |
| 自用/任务 Buff 图 | 持久结果/消费等角色计算门外运行；沿用实际参与者 graph reservation | 固定 Once/随机结果经原 `Rebase` 合并到当前图，无关 owner 更新不废弃提案；原 graph/control preflight、工厂、控制/客户端 Buff 队列共同安装 |
| 换装/成长/职业等 profile | 原完整角色资格与属性输入计算门外运行 | 当前属性 generation/revision、攻防 caches、真实 Buff 实例和已知 enchant 状态；原未来帧预编译与资产、profile/HP共同安装 |

profile 的在线 HP 单独合并：prepare 阶段其他角色/怪物可继续造成伤害；提交时读取最新 HP，按公共成长规则和新最大 HP 合并。已经死亡的玩家不会被迟到的升级提案恢复；资产保存中的旧 HP 观察不覆盖在线 HP。仅实际参与者的属性或 Buff 状态变化会废弃相关属性提案。

源码复核另外收口两条健康合并：固定效果结果 Rebase 复用 `TryRebasePeriodicHealthPreparation`，同时刷新施法者和目标的当前属性/最大 HP 帧，保留原固定伤害或恢复量；profile 最终 HP 在 Buff 回收及其 End/护盾 child 的健康动作提交之后读取，不能用回收前的血量覆盖该动作或恢复已经死亡的角色。这些调用链经静态核对，End/child/属性到期的端到端结果仍待集中测试。

## 本批保留边界

`PreviewMemoryProfile`、多工厂 Buff 批次/未来到期帧、世界效果预编译，以及 capture 时的 `UpdateActors` 继续复用现有可信场景核，**仍有部分计算发生在场景门内**。本批先移出完整角色业务 callback、收口共同授权和依赖重验，没有宣布全 P3 或全部场景重计算完成。后续需要把这些核拆成不可变 prepared state，并证明重验、版本和失败边界后再缩短安装段；不能为了表面去锁并行调用旧处理器。

原效果图提案的 `CanCommit` 使用整个 runtime revision；只放开场景门会把 B 的无关效果更新变成 A 的重试原因。本批复用已经存在的 `CandidateEffectCommitReservation`：按该图的真实参与者预约，提交时沿用原固定结果合并到最新 owner 图，释放预约时不等待存档。角色 callback 不重新执行效果或抽随机。当前图/工厂 prepared 字典仍包含部分未修改 owner，其扫描及完整工厂预检也留待后续拆分，不能声称已经完全做到只安装实际变化 owner。

共同序号是单实例内存 receipt 序号，不替代角色资产 sequence/PG asset_version；跨进程保存仍沿用固定资产批次、hash 和 Committed 确认前缀。内部 proposal ID 不代表客户端存在稳定 request ID，也不构成跨重连的 exactly-once 证明。

## 待集中测试

1. 同角色 FIFO 内的连续道具、换装、成长、任务与效果 checkpoint；一次性授权重复调用、异常后重用、离开作用域和换线程调用均不能再次消费。
2. A 长计算期间 B 移动/战斗/改属性不废弃 A；A 的 lease/incarnation、真实 Buff/属性或工具目标/范围变化只能在接受前拒绝，无部分扣物、CD、任务或目标移除。
3. profile prepare 期间受伤、死亡和临时最大 HP 变化，以及 Buff 回收 End/护盾 child 在同提交恢复、伤害或致死；最终合并采用这些动作后的 HP，迟到成长不能复活，普通换装不会恢复旧血量。多目标固定健康结果在目标临时最大 HP 升降时同时重投当前目标帧，不重抽原结果。
4. 产生新事件期间 checkpoint 的固定前缀提交；接受前失败保留原前缀，成功只移除该前缀，后续事件留给下一份资产提案。
5. 工厂预编译/Buff graph/世界效果的预期拒绝不接纳资产；资产接受后的注入异常不得转换成普通 retry，并只隔离实际有关 owner。
6. 并发提交遇场景 Busy 的固定命令重排/业务拒绝边界，以及场景换代、断连和退出最终保存之间的顺序。未运行这些场景，不据静态检查宣称多人容量或运行原子性验收通过。

## 代码范围与静态核对

新增 `Domain/SceneMemoryCommitAuthority.cs`、`Domain/SharedSceneMemoryCommit.cs`；调整 `SharedSceneMemoryResources`、`SharedSceneItemAssets`、`SharedSceneMemoryItemEffects`、`SharedSceneTargetTool.Memory`/`SharedSceneTargetTool`、`SharedSceneCombatControls`、`SharedScenePlayerResourceCommits` 和 `SharedSceneInstance` 的对应功能区。

本模块 `git diff --check` 已通过；只出现仓库已有 CRLF→LF 提示。本记录为源码契约与调用链核对，没有本次客户端/IDA算法证据或运行测试。

后续用户授权测试部署后，新增 `SceneMemoryCommitFoundationTests.Run` 聚焦组。首轮运行暴露 profile 合法预览中 Buff End 健康资格与原防重入 guard 冲突：共同角色 reservation 的 callback thread 被通用 guard 拒绝。本次修复由公共私有 executor 授予绑定实际 `SceneMemoryCommitIdentity`、持场景门且仅同步有效的内部 preflight scope，只允许内部资格读取；执行资格 callback 时仍设置健康防重入 guard，任意公开场景调用继续拒绝。测试保留 Buff End 致死，并追加资格 callback 试图移动 B 必须拒绝的断言。修后编译/运行由集成统一执行；未取得结果前不记通过。
