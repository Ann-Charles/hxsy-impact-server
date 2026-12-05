# 满包落地的资产保存所有者校验修复

日期：2026-10-15。范围：五服务真实协议混合测试中，普通奖励满包落地后的公共保存入口；不改变资料、掉率、保存事务和归属守卫。

## 现场证据

`work/tmp/five-service-mixed-combat-20261015/fixed-probe-v3/` 保留两角色原生技能、死亡和真实落地证据。Game 实例 `e1355a6b8c7949e996779f55ccdb7d25`，Archive 实例 `9eaa843f94454cacb2a28e0499402159`。

角色 1982 在首次满包落地后保留失败批次 `a030413263db43178a138924b4806bf6`、本地前缀 5，旧日志只显示 `CharacterAssetVersionConflictException`，随后正常退休因保存隔离而被拒绝。2026-10-15 当次只读 PG 核查：其资产版本 2、保存及确认前缀均为 2，仍保留原 Game、epoch 1 的归属；失败批次无持久回执，怪物奖励持久回执为 0。角色 1983 已正常释放归属、保存及确认前缀 3。没有据此改 PG、清租约或宣称 1982 正常退休成功。

旧 Archive 没有记录此次实际拒绝点，故不能从旧异常类型推定 PG 行版本争用。源码链条确认公共不一致：

1. `ClientMonsterRewardCatalog` 通过 `InventoryItemFactory.CreateBase(item)` 创建未归属资源原型，`CharacterId=0`；Map 固定掉落保持该原型。
2. `MonsterRewardStore.PlanDeferred` 入包时绑定真实角色，但满包分支交给 `GroundTreasureTransaction.Prepare`，后者原先只设置外层 `OwnerCharacterId`，内层 `Item.CharacterId` 仍为 0。
3. `ArchiveFixedAssetExecutor.RequireBatchIdentity` 在开启 PG 事务前要求每个落地物品的外层所有者及内层物品角色均等于真实批次角色。该合法守卫会拒绝上述原型。
4. Remote 原先把永久协议拒绝和真正版本冲突都包装成同一异常，并丢失原诊断；保存日志又只输出异常类型。另由公共 RPC 负责人补齐 Remote 和 Coordinator 两层诊断，不在本模块重复修改。

## 公共修复

`GroundTreasureTransaction.Prepare` 在固定奖励送达公共边界把未归属原型绑定为真实角色，允许已经属于该角色的物品，明确拒绝属于其他角色的物品。保持原模板、数量、品质、附魔、实例资料、随机结果和地面身份，资源原型不可变。普通奖励及任务奖励落地、旧同步落地均复用该入口。

Archive 所有者校验保持严格。Dispatcher 为协议拒绝、固定值拒绝和版本冲突补充封闭阶段、批次、前缀及异常类型 / 栈诊断，不打印 SQL、配置、口令、归属 token 或完整负载。

旧失败批次不修改、不重新规划、不重新随机，也不把失败记录当作持久成功；其真实恢复及运行证据由集中测试负责保留。

## 验证边界

已补现有 `MonsterRewardDeathReadinessTests.Run`：真实未通知死亡的满包结果必须同时具备地面所有者及物品所有者；原 Map 固定原型不变；同角色物品可落地，其他角色物品被拒绝；序列化往返后调用实际 Archive `RequireBatchIdentity`，正确所有者通过，0 及其他角色被严格拒绝。

本模块只完成源码读取、只读 PG 定位和修改文件检查，没有执行构建、测试、服务操作或 PG 写入。总负责人统一构建及定向测试，随后以新代真实协议验证保存、拾取、防重和正常退休。旧失败不计入通过结果。
