# 任务内存奖励未绑定领取角色导致交付拒绝

日期：2026-10-15。当前链路为Gateway／Game／Map／Archive五服务，本文不使用旧组合宿主指导运行更新。

## 已确认的故障

用户反馈任务无法交付。当前Game日志`work/logs/20261015/services/game/bc067077ebc64b7383ae590a8fdafd88/stderr.log`多次记录角色191在`kind=GameBusiness; phase=game-plan`拒绝，原始原因为：

```text
Pickup notification actor unavailable: character_id=0, client_id=110193.
```

共同提案在规划期拒绝，未进入双方共同完成，不能把此错误描述为“任务已交付但提示漏发”。日志中另有装备RequirementNotMet，未据此放宽装备资格或改用户角色数据。

`ClientQuestRewardItemCatalog`／`QuestStarterEffects.ItemFactory`按资料生成未绑定角色的原型，`QuestItemRewardFactory.Create`仅接收物品ID；这是模板生成阶段的既有约定。`QuestTransactionalEffects.CreateItemPrototype(id, character)`此前直接返回该原型，没有绑定传入的领取角色。SQL入包会按调用者角色写入并返回正确实例，因此旧SQL链未暴露此问题；`RegisterInventoryMemory`直接将原型交给公共InventoryDeliveryPlanner，新建实例保留CharacterId=0。GameQuestBusiness在规划公共库存／获得提示时触发严格校验，整份奖励与Completed提案被拒绝。

## 公共修复与范围

唯一生产修改位于`Shared/Impact.Gameplay.Core/Persistence/QuestTransactionalEffects.cs`的`CreateItemPrototype`：

- 要求领取角色ID为正数，保留原物品身份／数量／资料资格检查。
- 原型未绑定角色时，在公共任务原型入口绑定实际领取者；已经属于该领取者时保持其归属。
- 原型属于其他非零角色时明确拒绝，不允许把已有实例静默转归。
- 使用不可变复制保留原始品质、随机词条、绑定、耐久、强化等完整生成结果。未改S31688或获得提示的归属校验。

所有使用该任务工厂的奖励、接取派生发物、NPC物品与任务掉落共用此入口；没有按110193或某个任务ID加成功例外，也没有绕过Game唯一资产权威／Map共同完成／Archive异步保存。普通道具开箱等不经该工厂的入口不在本次修复范围内。无需迁移、补发奖励或直接改用户任务记录。

本批未研究新字段／协议、没有IDA读取。规范库仍为`work/runtime/sqlite/impact_client_18_0_1_58.db`，测试通过现有Catalog核对当前样本及资料来源，不另建物品资料副本。

## 最小复现与编译

新增唯一显式故障组`Quest reward prototype owner binding and native pickup publication regression`，Task入口为`server:quest:reward-owner:repro`：

- 使用当前资料中的110193装备与30297任务工具，工厂按原能力资格生成并冻结实例；合成任务49950仅测试公共交付机制，不代表游戏任务ID。
- 通过NativeQuestStore.PlanOperationMemory生成奖励／Completed，再使用与Game相同的InventoryStatePublisher.Prepare。修复前精确重现运行日志相同的character_id=0／client_id=110193异常。
- 修复后确认领取者、实例ID及完整品质数据保持，S31688携领取角色及原始物品ID；Completed重放不再分配／发物，其他角色原型被拒绝。
- 此组为无业务I/O的固定提案／帧验证，没有新建测试数据库/schema，没有访问或修改用户角色191。业务SQL、多人、故障退休／重启与真实客户端交付仍需集中测试或实机核对。

修复前`selected=1, passed=0, failed=1`，证据`work/logs/20261015/quest-reward-owner-before.log`；修复后`selected=1, passed=1, failed=0`，证据`quest-reward-owner-after.log`。必要编译与五服务完整产物依赖同步0警告／错误；1个修改生产文件reuse通过。测试程序集仅为本次实际故障最小复现编译，没有执行整组任务或全量回归。

初次uv轻量检查因本机TEMP目录访问拒绝未执行，改用工作区缓存／临时目录后doctor与修改文件检查通过；未更改系统设置。

## 五服务运行更新

2026-10-15 23:15～23:18（Asia/Shanghai）按当前管理入口完成必要增量构建、`down all`共同排空、停止后刷新构建pin、`deploy all`复制完整产物及依赖、`up all`启动。正常停服无强杀，Archive最后退出并确认无未决操作；未创建备份、执行结构升级、修改开发账号或迁回旧组合宿主。

管理器认证状态：Archive10944、Login35628、Game22760、Map30724、Gateway20916全部Ready／AdmitsNewWork=true；6545–6548均由Gateway20916监听。运行副本中Game／Map／Archive的Core依赖与最小复现实际使用DLL一致，SHA-256为`960a204d2807d155e81076f303e7c60201fca1e14622890d809a90e185a27318`。发布后没有因更新再次运行功能测试。

证据为`work/logs/20261015/quest-reward-owner-fleet-{down,deploy,up,after}.*`、`quest-reward-owner-refresh-pins.log`及`work/exports/quest-reward-owner-20261015/{fleet-ready,core-snapshots}.json`。公共Core构建缓存与宿主打包副本曾存在不同hash，最终按实际测试DLL和本次不可变发布快照一致性核对，没有覆盖运行文件追逐另一个构建缓存。五服务启动健康不代表真实客户端交付验收；用户需重连后再次交付，实机结果待反馈。
