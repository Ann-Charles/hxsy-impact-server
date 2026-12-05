# 全职业主武器穿戴修正

后续：2026-10-11已接入[副武、普通防具/饰品与钓具通用穿戴](remaining-equipment-wearing-20261011.md)。本文保留2026-10-09阶段记录，副职业未接入描述不是最新状态。

日期：2026-10-09。状态：原因已确认；21种主武器共用穿戴逻辑及独立检查通过；运行已更新，实机待验证。

## 实机日志与原因

`work/logs/20261009/local-server-183527-727.out.log` 中角色2在19:24:07–19:25:00
多次发送C54095，服务端拒绝为`EquipmentUnverified`。只读业务库核对角色主职业掩码
`1048576`，背包武器实例14、模板`110196`。当前规范资料库该模板原类型27、部位9、
需求等级1、职业掩码1048576，原16/17附加条件为空。

原`ClientItemCatalog`仅将type9/part9双手斧映射到group0/slot5，其他主武器的
`EquipmentSlot`为空，自动穿戴和显式拖拽均会被拒绝。此次未改真实角色、背包或资料库。

## 当前Impact证据

- 模块：`game.bin` 18.0.1.58，base `0x140000000`。
- SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 规范库：`work/runtime/sqlite/impact_client_18_0_1_58.db`，按原client_id查定义。
- C_Item来源payload SHA-256：`908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`。
- 已有MCP原件：`work/exports/18.0.1.58_21b311448cd9/costumes-20261008/equipment-slot-compatibility.json`
  与同目录`weapon-costume-class-match.json`；本轮复核归档结果，未发起新的IDA查询。
- `0x1411E6360`（RVA `0x011E6360`）读取原9/10为type/part。
- `0x1404ABEF0`（RVA `0x004ABEF0`）part9分支在`0x1404AC130`调用
  `0x140346990`，slot5要求返回0、slot6要求返回1。
- `0x140346990`（RVA `0x00346990`）计算`1 << (type - 7)`，依次比较
  PlayerData主/副职业掩码+1960/+1964；当前普通武器类型范围7..27。

以上穿戴映射采用当前Impact证据，无V15地址、字段或算法参与本次修正。

## 共用实现与边界

`ClientItemCatalog`统一将type7..27且part9映射到普通装备group0/slot5，
不按模板ID或某一职业写特例；保留等级上下限、原69职业掩码及未知附加条件拒绝。
`InventoryStore.ValidateEquipment`独立核对由type计算的主职业位，
即使模板原69为空也不能装备其他职业的主武器。

21种职业全部复用既有C54095、自动slot65535解析、显式slot5、占槽交换、
自动卸下、事务保存、S45251真实格位确认与S17962权威更新。未变更线格式。
副职业尚无持久化状态，slot6仍未接入；各职业战斗属性和技能资格不是此次穿戴修正的范围。
后续共用武器战斗定义、技能主手选择及核心持久化契约见[全职业主武器共用战斗契约](../combat/all-profession-main-weapon-combat-contracts-20261009.md)，其中单独标明各模块集成与实机边界。

## 验证

- `ClientItemDefinitionTests`：21种type、part边界、最大等级及未知条件拒绝。
- `InventoryAutoEquipTests`：已有自动穿戴确认、交换、归属及失败回滚检查。
- `OrdinaryWeaponEquipmentTests`：从规范库选取全部21种真实武器原ID，type27优先复现
  实机模板110196；逐一验证自动穿戴、显式占槽交换、重读持久化、自动卸下，
  并清空模板职业掩码验证独立武器family检查和拒绝后库存不变。
- 独立项目直接编译生产Domain/Persistence/Protocol源码，以上检查全部通过：
  `work/logs/20261009/all-weapon-equip-isolated-r3.log`。
- 初次整服构建遇到既有ZoneSession战斗代码错误，本次未修改这些代码。
  后续工作区整服构建与项目源码/格式检查通过；统一check中本次装备相关检查全部通过，
  包含注册的全部21种真实武器测试。现有强化迁移回归另有失败，按本次范围未处理；
  日志为`work/logs/20261009/all-weapon-equip-full-check-r2.log`。
- 19:40由RMI主流程统一更新运行副本，本任务没有另行重启。服务端PID36276，
  日志`work/logs/20261009/local-server-194021-964.out.log`已显示login/world/zone监听就绪，
  stderr为空。运行DLL与最新常规构建SHA-256一致：
  `53e6c766e4c0f2aba295c4ef1601e7bc2955adddfbd2fa24e5ad39238601847d`。
  主流程另报告部署前后schema11及19个库存实例保持；本任务独立核对运行DLL、监听与日志，
  未写真实角色或库存。客户端重新登录后的实机穿戴效果仍待用户确认。
