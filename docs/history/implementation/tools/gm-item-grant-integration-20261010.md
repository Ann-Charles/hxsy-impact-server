# GM在线道具发放接入

2026-10-10，用户在现有发放单预览界面要求接入实际发送。本模块处理了GM网页、固定loopback代理、游戏服Zone入口及业务迁移；保留现有账号、RMI和其他模块实现，无聊天审批或新IDA分析。

## 已实现

网页6580同源POST `/api/gm/items/grant` 转发到固定的本机6545入口；仅目标已认证且已入场的Zone可以接受新单。请求包含UUID、角色ID、来源、原始client_key/client_id、数量和原因，不接受账号归属输入。账号从Zone取得并在事务中校验。

调用链：`ItemGrantEndpoints.Forward` → `LocalGmEndpoints` → `LocalGmCommands.GrantAsync` → `ZoneSession.GrantGmItemsAsync`（现有operationGate）→ `GmItemGrantStore.Grant` → `InventoryStore.AddItems` → 提交 → `InventoryStatePublisher.PublishAsync`。未另建入包SQL或增量包格式。

业务schema15→16新增`gm_item_grants`，成功单号唯一，审计和所有入包变更在同一事务。重复的相同单只返回原回执；同单号不同内容拒绝。背包不足、未知来源、归属不符、生成策略失败均回滚，包括已经写入的部分堆叠。普通装备每件独立生成品质；其他物品沿公共工厂及堆叠兼容性入包，不执行使用、开箱、穿戴或扣款。

提交后先更新Zone的权威背包缓存，再走公共出口。连接断开/取消不会重做事务，返回`relogin_required`；原单号回执即使角色已离线仍可查询。`sent`仅表示已发送同步包，不表示客户端确认。回执重试不发送历史背包，避免覆盖后续状态；必要时重登加载当前库状态。

网页确认弹窗显示不可变的发放内容；首次发送前将待确认单号及内容保存在浏览器localStorage。重复点击锁定，网络结果不明保留原单并支持刷新恢复。存在未确认单时先恢复确认，不自动建立另一单。成功记录通过GET `/api/gm/items/grants`读取最近50笔，页面刷新后保留。

## 来源与策略边界

当前Impact18.0.1.58：game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

只读规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`。已查source_tables、source_layouts、field_dictionary及source_payloads；C_Item/C_ItemMall均69列，来源SHA-256分别为`908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`、`1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`。来源核验由Catalog完成，按原始键读取且匹配当前共享ID定义；来源覆盖发生差异时拒绝，禁止按另一套来源的同ID静默发送。

**本地测试策略**：GM创建永久、不绑定实例，不推定官服发放/绑定/过期行为。原列25/26非空且非0时拒绝；字典仍为unverified，不因本次门控命名为已确认语义。普通装备类型1–27、37–39使用已有`ClientEquipmentGenerationCatalog`/`InventoryItemFactory.CreateEquipment`候选算法，品质3等未接入规则仍拒绝。候选算法证据沿[装备生成记录](../items/equipment-generation-rules-20261010.md)，不新增V15或Impact协议结论。

Lv28武器箱21599可作为type104、堆叠1的箱物品入包；数量50需要50个可用位置，空间不足整单拒绝。发放箱子不等于已接入开箱，既有[箱包缺口](../items/lv28-weapon-box-static-source-20261010.md)保持待验证。离线新发放、期限实例、绑定选项、管理员权限及远程部署不在本次范围。

## 定向验证

`uv run --frozen task gm:test`只选择4组：GM发放事务/来源、在线GM命令/TCP、业务迁移、当前物品定义。覆盖堆叠拆分、容量失败回滚、并发相同单号只到账一次、不同内容冲突、账号隔离、离线回执、schema15迁移/冲突回滚、当前来源与期限门控、实际加密TCP同步，以及提交后断线不重复发放。SQLite验证仅用公共`SqliteTestDirectory`合成库，没有给真实角色发送测试物品。

GM/服务端编译通过；9个修改服务端文件的`server:reuse:check -- --files ...`通过。未运行全量check/服务端测试/历史审计。运行服务及浏览器确认结果见本模块[工作台说明](../../snapshots/20261016/project/gm-console.md)。
