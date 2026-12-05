# 换装保存失败后无法进入场景（2026-10-13）

后续运行状态：用户授权后已于19:33[更新并重启](../../deployments/inventory-entry-fix-deployment-20261013.md)，最终PID35452，端口/health正常；以下未部署表述保留本次源码交付阶段事实，客户端进场仍待重连核对。

## 运行故障已确认

用户反馈无法进入场景、卡在加载。实际运行 PID24228，DLL `work/runtime/server/bb1d73c8e60f4502ab05f428895ac40f/Impact.Server.dll`，SHA256 `12e864aba1d6411b9c69b25c474afaf9eb078fcd4449c38c0833eeab1bad8ea0`；6545–6548仍监听，服务未整体退出。

`work/logs/20261013/local-server-190858-951.out.log`（Asia/Shanghai）记录：

- 19:17:19 角色15完成15433场景加载，之后正常移动。
- 19:18:09、19:18:11 两次54095换装在内存成功。
- 19:18:13后冻结资产批次 `bb771f3bfdc8413fa3ebd10120e4b5f9`、sequence2保存失败，原因 `Deferred ordinary assets changed unsupported item fields.`。
- 19:18:20 后续严格入口再次抛出同一失败，退出位置和HP保存也被旧资产隔离状态拒绝。
- 19:19:38 再登录角色15，`ZoneSession` 构造的 `ItemUseStore.Advance` → `BusinessDatabase.OpenForCharacter` → `CharacterAssetCoordinator.EnterTransaction` 抛出 `Strict asset mutation lost its owner lease/version authority.`，尚未完成本次场景入场。

根因是资产批次保存仍调用奖励投递专用 `InventoryStore.ApplyDeferredDelivery`：它仅允许既有物品数量变化和耐久下降，不能保存已由通用内存提案接纳的地址/强化等变化。非重试型异常将该角色 Entry 隔离；退出排空失败后保留旧 Entry，因此再次入场也失败。不是地图刷怪数量或客户端资源加载导致本条运行故障。

## 通用保存修复

新增 `InventoryStore.ApplyAssetSnapshot`，资产批次改用完整结果快照保存；物品投递专用校验继续供原消费者使用。

- 先验证容器不变、归属、实例唯一、合法地址/数量/数值与模板身份不变。
- 移除和数量减少复用 `InventoryConsumptionStore`；增加复用库存公共数量入口；新实例复用完整插入和附魔出口。
- 交换、整理及跨容器循环使用同一事务内slot65535临时地址，保持实例ID、附魔和外键关系，不删除重建原装备。
- 已接纳的耐久、绑定、field58、强化、品质、组合及附魔值按冻结结果保存；不重新判断施用/穿戴资格、不重抽强化或生成属性。
- 原角色锁、PG owner epoch/token/lease、资产版本、原批次ID、提交未知回执与审计保持原有事务；没有取消真实版本冲突的隔离，也没有直接清空用户资产记录。

`InventoryStore.Insert`与更新共用值参数绑定。生产主改动为新增 `InventoryStore.AssetPersistence.cs`、`InventoryStore.cs` 和 `PostgresCharacterAssetPersistence.cs`。

构建期间对并行在途区域做了必要编译修复：`SharedSceneMemoryItemEffects`缺少Protocol命名空间；目标工具局部变量同名和out参数闭包；自身事件提案精确owner索引消除nullable参数；换职闭包内 `_` 参数不再被当作discard接收技能列表。保留这些区域的业务改动，没有扩展其功能验收范围。

## 本次最小验证

`InventoryAssetPersistenceTests.Run`仅在当前选定PG开发schema中准备一个专属账号/角色，核对三物品地址循环、数量减少、耐久/绑定/强化/品质/附魔冻结保存 → Flush → Detach → Attach → 实际重新加载一致 → 严格入口成功。用例通过，专属测试账号和角色已清理；没有创建测试schema或复制全库。

第一次完整结果写入最小验证通过；数量保存改为完全复用公共入口后，用最新生产构建再次运行同一故障用例，通过。窄运行器在 `work/tmp/inventory-asset-repro/`，仅链接该用例、现有开发数据夹具和生产构建，没有编译完整测试项目或执行模块/全量回归。

最终必要生产增量编译0警告/0错误，8个本次修改生产文件reuse通过，限定文件空白检查通过。新增用例已登记集中测试入口。数量增加/新物品与换装混合、真实多人TCP入场及保存忙/未知提交组合仍待集中测试。

当前未部署、未停服/重启，用户角色15的失败内存 Entry 未被绕过或直接清除。解除本次运行状态需要授权更新服务端后重连；重启会从最后成功保存的PG状态加载，失败批次未保存的换装结果不能当作已持久化结果宣布恢复。
