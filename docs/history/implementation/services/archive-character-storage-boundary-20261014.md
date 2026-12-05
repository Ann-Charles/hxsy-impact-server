# 角色基础存储与普通成长的 Archive 边界

2026-10-14，承接 [Game/Archive 部署方案](../../architecture/game-archive-deployment-plan-20261014.md)。本记录只覆盖角色基础 Store、任务冷读、地面清理、最终 HP 与四类普通成长的本轮源码；整套进程接线、Host 配置、生产编译和静态检查以本轮集成记录为准。没有运行测试、数据库操作、实机或部署，全部行为验收待集中测试。

## 公共入口

Game 的 `BusinessDatabaseTarget.Archive.Invoke<T>` 传 `ArchiveBusinessOperation`、稳定 account/character 与固定语义参数。当前内存快路径优先；远端分支放在本地 SQL 前。`ArchiveCharacterOperations.TryExecute` 在 Archive 的本地授权 target/UOW 复用原 Store，不传 callback、SQL 连接、事务、Scene runtime 或 RNG。

Archive 的当前 item / quest Catalog factory 在启动时配置；角色冷加载按 account+character 重新读取数据库归属，不能信任 Game 随包提供的 class/appearance 来替代资格。Host 一份 handler 覆盖 Character/Inventory/Profile/Location/Hotbar/Currency、Quest 冷读和事件、Ground 清理、Scene Buff 固定行、已产生场景事件以及最终 HP。不把 unsupported guard 当作实现；整体 enum policy、Journal、冷初始化与资产持久化 bridge 由集成层接线。

## 已落源码范围

- CharacterStore：本地账号、创建、列表和名字检查；CharacterProgressStore：在线 profile 优先（实时 HP 由 RuntimeHealth 投影）、冷 Profile/ListProgress、SecondaryClass 语义调用。
- InventoryStore：冷读取、初始库存、额外容器、耐久上限修复；在线 memory planner 保留。Hotbar 与 Currency 保留在线快路径，冷存取走语义调用；Location 冷读/固定位置写入走 Archive。
- NativeQuestStore/ReadContext：Quest、objective、facts、inventory goal、item transfer 的冷读取走 Archive。任务执行、交付、事件计算依旧 Game 的原纯 memory planner，不在 Archive 重算奖励、选择分支或随机结果；已有来源、条件、Scene lease 和防重不变。
- ItemSceneEventStore：内存 Buff/已产生事件优先；冷固定 Buff 值包括 effect/level/stack/absolute expiry/restore/remove，Host 只保存固定值。持续 Buff 绝对到期时间不会因重连重新起计。替换持久 Buff 只删除已消失的 restore 行，upsert 实际相同值不重写。
- MonsterRewardStore：地面读取、过期候选与确切删除移入 Archive。Game Ground authority 的 ExpirationClaim 保留；只有 Archive 实际 Committed 删除后的 actor IDs 才从 Game 公共投影移除。奖励随机和角色收益规划仍 Game。
- 正常最终 HP：仅 retired 当前健康归属的固定值、incarnation、operation ID、epoch、revision、fingerprint 进入 Archive；HP 修改和 receipt 在同本地 UOW。未收到实际提交确认不 acknowledge，IO/未知结果沿用原不确定回执恢复；在线 HP 不因此新增定时落库。

`ArchiveMemoryOperation` 供没有当前 role turn 的显式 Game 工具/冷调用使用：必要 Prepare 后经受控角色调度调用原 memory planner。已占 live turn 或未确认持久化的角色不能递归 cold Prepare。普通命令只增加原脏前缀、由原异步保存合并，不每次 Flush；正常最终释放/工具 disposal 才等最终保存。预期业务拒绝与取消传播真实结果，未知/fatal 保留隔离。

## 四类成长算法

StatPoint、AdventureRoad、WeaponExpert、FashionAbility 的原算法提取为共享 `PlanState`，本地兼容夹具与 Game memory planner 共用；无按职业、物品 ID 或成功案例回退。金币预览复用公共 PreviewDebit，洗炼材料复用公共 PlanInstance，Fashion 随机候选只在 Game 提案内产生一次，固定 candidate/选择结果进入原共同资产 batch。

各 `PlanMemory` 从同一 CharacterAssetMutationContext 快照计算库存/永久 profile；装备公共 ProjectSnapshot 构造永久属性及活动阶段属性。Zone 的四类入口接 `CommitPlayerProgressCoreAsync(memoryPlan: ...)`，保留 SceneMemoryProfileCommit 的实时 HP、永久属性阶段、普通 async save、防重和实际资产 sequence；Scene 的当前生命/死亡状态不会被过期 profile 覆盖。Fashion 公共装备 receipt 已在共同提交接纳，发布时不再次调用重算/扣物，库存差分只发送一次。

## 待集中测试

1. Game 无 PG 配置/连接，全部上述冷读、初始化、常规写入与最终保存经 Archive；断开 Archive 后 fail closed，不回本地数据库。
2. 新角色初始化、重新登录、已有在线资产冷查询、工具首次 Prepare、退役等待与 owner epoch 恢复。
3. Quest read / accept / event / transfer、固定来源防重、同请求失败不重复随机或奖励；不把 transport callback 放进 Host。
4. 四类分配/重置/学习/切换/洗炼选取，金币/材料不足、不变提案、背包变化、实时 HP 与永久属性投影，普通操作不逐次等待存档。
5. Buff 无变化、过期/移除、叠层、重连绝对到期及 pending scene event 完成；Ground 到期 claim 与拾取并发，实际删除回执只发布一次。
6. 最终 HP ACK 丢失、重复提交、旧 incarnation/revision、断线收尾，正常退出/停服 Committed 水位与 Game memory 完成的区别。

## 范围限制

仍需结合完整集成审计检查其它 Store/管理入口。本文不宣布整个 MonsterRewardStore 的 SQL fallback、旧在线 HP compatibility API 或所有公共工具都已迁完；它们只有真实调用链和完整分支核对后才能认定。旧 SQLite/本地 PG 夹具保留，不构成 Game 允许远端故障退回本地 PG。
