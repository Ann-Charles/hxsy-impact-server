# 普通 NPC 购买成功链路 B23

> 2026-10-09 文档校正：商品与可买店统计只对应本批资格快照，后续范围见[B23购买](npc-shop-purchase-adaptation-b23-20261009.md)、[B27耐久](../../research/impact/client-entry-durability-crash-b27-20261009.md)及[P0扩展](npc-shop-priorities-p0-20261009.md)。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。

日期：2026-10-09。用户要求优先走通既有拒绝链路，后续逐条追完整业务。本批实现普通 coin1、plain 材料/配方购买的事务核心；NPC10836 当前 store151 的三个原生商品索引均在此范围内。成功后的库存、金币及商店刷新由 Zone 集成发送；实机表现仍待验证。本报告不把其他币种、装备随机属性、出售或买回计为完成。

## 样本与入口

本轮分别执行 `task ida:check -- --port 13336` 与 `--port 13338`，均通过；随后在指定 MCP 查询实际身份：

| 样本 | 模块/base/SHA-256 |
| --- | --- |
| 当前 Impact | game.bin / `0x140000000` / `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| V15 参考端 | ZoneServer / `0x400000` / `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前资源索引 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

新原件分别保存于 `work/exports/18.0.1.58_21b311448cd9/npc-shop-purchase-b23-20261009/` 和 `work/exports/v15-server_ff7e039fe330/npc-shop-purchase-b23-20261009/`。B22 已归档的完整请求/商品/parser/BuyItems 证据继续使用，见[购买检查点](npc-shop-purchase-checkpoint-b22-20261009.md)。规范库保持只读，生产通过现有 ClientResourceCatalog/ClientItemCatalog 查询原始 client_id，不建立商品 JSON/CSV 并行来源。

## 当前请求、成功通知和界面链

```text
C27827 合法交互 → C58997 服务端菜单选择
  → 服务端保存 actor/biology/incarnation/player lease/scene/store/shop type
  → S65429 原生 ShopWnd
  → C56923 u16 index/u16 NUMBER/u8 mode
  → 再验当前 NPC、AOI、10单位谈话范围、lease、scene、incarnation
  → 资料库精确原生 vector 索引
  → SQLite 单事务：持有者 + 最新 profile + 权威背包 + 价格/余额/容量
      → 合并/新实例 + 扣 gold key1
  → COMMIT
  → S17962 权威格位差量 → S30580 当前金币绝对值 → S49136 商店完成刷新
```

当前 C56923 是 Zone ordinal21，factory `0x1410B6140`，writer `0x140385C40`。当前普通 producer `0x140D897F0 / 0x140D8C8B0` 经 sender `0x14039B2B0` 发出 index/NUMBER/mode0。请求未携带 itemID/storeID/金额，不能将客户端输入直接当权威商品或报价。

当前 **S49136** 是 Zone ordinal457，factory `0x1410D1020`（RVA `0x10D1020`），actual vptr `0x1415710E0`，reader thunk `0x1411288D4`，body writer `0x140017B60` 为空。dispatch `0x14116D5F0` → 已安装 inventory bridge vptr `0x1414C6588` 的 slot320 → `0x14042E800` → ShopWnd UI1004，刷新当前页/控件/buyback 页。本地只在事务成功后发送它；该空通知本身不提交金币或库存，也不携带成功状态码。

**更正 B22 的未闭合末端**：普通请求后 `0x14055E7D0(8)` → `0x14054C330` → `0x140431B10` 本轮完整反编译到 `"sound\\"` 资源查找 `0x140549D90` 和播放入口 `0x140546B10`。该末端是音效播放链，不能当网络 pending-action 锁。未据此新增或猜测客户端等待清理消息。

## V15 业务与当前适配政策

V15 `BuyItems@0x4D7820` 使用已保存的 ShopOp，并重验 TargetInTalkingRange。普通 coin1 factor=1，unit=`floorf(float(price)+0.5f)`；stackable 的 NUMBER 是数量，不乘 Store 默认 quantity，且不超过源堆叠上限。非 stackable 只买单件并收一个 unit。V15 实际入包后才调用 GainCoins，本地改为 SQLite 同事务，外发通知在 commit 后。

V15 购买函数完整代码没有把 requiredLevel 当购买资格。当前 `0x140D8B640` 在 class/requiredLevel 不满足时进入 DropDlg606，并安装 `0x1407EAD70` callback、保存 INDEX/NUMBER；这是额外确认流程，不能把等级条件直接借给服务端入包。购买高于角色等级的商品仍可成功，其穿戴/使用资格由相应模块决定。

本轮继续读取 V15 `PutIntoContainer@0x4AF6D0`，反编译失败；同 MCP `py_eval` 保存完整649条汇编到函数末端 `0x4B01B2`，没有跨端点/直接读 IDB 替代。`SetItemPlusParam@0x48CF40` 同样反编译失败，用完整62条汇编闭合六项随机参数写入。装备质量/随机属性尚未适配，不把该分支扁平化为普通实例。

V15 `SAddItemExtend::SAddItemExtend@0x44FEB0` 默认字段：`+0x30` word=1，`+0x3F` byte=1，bind `+0x78`=0，其他扩展量零。`CItem::Clone@0xA8AD30` 对 clone `+0x30` 的绑定 mask0x10 默认不置位；静态 flags8 经旧 `SetItemFlag@0x8A2300` 写 runtime CItem flag，不能直接当作当前 wire 的绑定 byte8。当前 DataItem mandatory byte 与 runtime+4 的关系使用[库存协议](../../snapshots/20261016/protocols/inventory.md)独立证据。

因此明确的本地 plain-instance 候选为：当前 type57/58、flags0/8、正常数量字段、无效果/四项参数/保留实例输入，无 prestige/rank 条件；新实例沿用既有 InventoryStore 发货合同 BindFlags=0、Field58=1、模板初始耐久、无强化。该默认值属于 V15 参考和当前 wire 已映射后的本地适配政策，不把旧对象偏移或未知当前字段名升级为当前事实。

当前 priceType1 → 本地金币 ExtendedProperties key1，以及 factor1 的交易价是显式普通币适配候选。key1 当前 S30580 绝对同步复用已接入[强化协议](../../snapshots/20261016/protocols/equipment-strengthening.md)。未将 ShopWnd 特定 priceType5 展示价附加百分比推广到所有交易或币种。

## 当前资料与索引

当前 C_Store V.3/123列 parser `0x14123FA00`：col1 原键、skip col2、col3 未命名量；40组从col4开始的 `{itemID,skip,defaultQuantity}`。只追加非零 item/quantity、共享 C_Item/C_ItemMall getter 接受且 native 限制过滤未移除的条目。

ClientNpcShopCatalog 保留原槽和完整接纳 vector 的 nativeIndex。业务暂不支持的商品仍在原位，不能删除后重编号。非零 col69 mask 依赖尚未闭合的 availability-set 生产链，整店索引标未确认，不能猜测前缀之后的索引。未知模板/重复源也不假定 getter 默认对象为可购买商品。

| store151 nativeIndex | 当前 itemID/type | 原 stack/价格 | 本次核心 |
| --- | --- | --- | --- |
| 0 | 30702 / 58 | 999 / 1 | 按 NUMBER 扣金币并入包/合并 |
| 1 | 30703 / 58 | 999 / 1 | 按 NUMBER 扣金币并入包/合并 |
| 2 | 30711 / 57 | 1 / 5 | 单件实例、单价扣款 |

三项均为 flags8/priceType1、requiredLevel8、原过滤mask0，扩展资格输入空。type57 单件路径已实现，因此本次成功资格真实覆盖当前已打开商店的全部三件商品；没有以堆叠类型子集替代该店全部商品。

## 事务和验证

[NpcShopPurchaseStore](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/NpcShopPurchaseStore.cs)在写事务内核对账号归属、最新存活 profile、余额与库存。通过既有 InventoryStore 的兼容实例规则合并/分配背包，满包时整体回滚；成功只修改最新 JSON 的 ExtendedProperties[1]，保留未知字段及刚提交的 HP/其他属性。不能拿会话旧 profile 覆盖最新数据库状态。

`NpcShopPurchaseTests` 的独立短检查已通过：数量不乘默认量、兼容堆叠不更换实例、非堆叠单件/单位价、level1购买高等级模板、未知 profile 字段保留、满包部分合并和金币整体回滚、最后一个金币并发只有一次购买成功、当前规范库 store151 三个原生索引全部接纳、store514 不猜未映射过滤；S49136 无正文及差量格位编码也通过。日志为本批当前目录 `short-check.log`。

服务端工程本批编译通过。未操作运行账号数据库，未启动/停止运行服务，未发送真实客户端交易；角色背包/金币显示、ShopWnd 刷新与关闭仍须实机观察。买回mode1、出售、装备品质/随机属性、其他币种、非零过滤集合属于这条业务后续明确缺口，不能用通用拒绝响应将它们计作接通。
