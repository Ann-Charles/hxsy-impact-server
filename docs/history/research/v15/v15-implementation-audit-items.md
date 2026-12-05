# V15 对照：背包、穿脱、使用/buff、商城与强化实现审计

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

2026-10-08。结论来自当前 C# 实际入口/调用和少量 V15 MCP 消费者，不依据 README 的功能声明。
本轮没有修改代码、业务/资料数据库或 IDB，没有运行参考包程序；实机功能未重新验收。

## 结论与差异分级

**已有 SQLite 所有权检查、库存事务、订单与恢复日程可以保留。**
最需要补的是普通装备的资料映射、穿脱/强化后的权威属性与效果联动，以及通用效果运行时。
当前商城售价与强化概率属于本地运营规则，不是已经证明“与 V15 相比算错了”的版本适配问题。

| 项目 | 当前实际覆盖 | V15 证据与差异级别 | 可保留部分 |
| --- | --- | --- | --- |
| 背包移动/交换/拆分/堆叠/丢弃 | 请求已路由，所有权/格位/数量及堆叠兼容在事务内检查 | V15 未完整审计这些分支，不能量化相同率；本地容器范围较窄 | InventoryStore、实例身份、事务与权威格位同步 |
| 普通装备穿脱 | 普通槽只支持观测的三个模板；没有装备属性重算 | **高：功能覆盖与属性联动缺口**；V15 实际调用 RefreshEquipChange → 属性/效果刷新 | 现有移动事务、条件验证、Impact 格位/ACK 编码 |
| 时装 | 按当前类型+part、group1、体型/等级/已确认武器条件解析 | 当前 Impact 的已确认适配可以保留；V15 时装专属路径未查，不能宣称等价 | 当前 Catalog、自动穿/脱哨兵处理和自身模型回包 |
| 物品使用/buff | 固定量持续 HP 家族，扣物/共享冷却/同 effect 刷新/恢复 tick | **高：通用执行层缺口**；V15 有使用计时事件、技能工厂、EnchantMgr 和可视广播 | 已确认 HP 处理器、日程事务、Impact buff/飘字 codec |
| 商城 | 当前静态模板、本地目录价格、账户钱包、购买订单及领取入包 | V15 购买/发货消费者未查，**无法定量比较**；运营规则显式本地化 | Catalog 分批、钱包/订单/领取原子事务 |
| 装备强化 | 本地概率/潜力/费用/倍率；单次/批量、卷和金币原子扣除 | V15 强化生产公式未查，**无法定量比较**；其装备属性链实际消费强化等级/加成率，当前属性联动缺失 | 配置热加载、一次批次固定快照、扣物/扣款/实例审计 |

“高”表示需要新增共享业务行为，而非建议推翻现有数据库层；“V15 未查”不等于已证明相同或不同。
本轮不提供总体还原百分比。

## 样本、来源与方法

- 当前工作区：`F:/AI/hxsy`；源码读取时的 18 个文件 SHA-256 记录于
  `work/exports/v15-server_ff7e039fe330/implementation-audit/items/source-audit-sha256.json`。
- 当前程序 `Program.cs:20–23` 绑定只读 `impact_client_18_0_1_58.db`、
  game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、
  索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
  实际各 Catalog 用原始 client_id 查询，不使用自增资料行 ID。
- V15 ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
  发布者版本标签仍未从包内独立确认。
- V15 模块 `ZoneServer`，基址 `0x400000`，
  SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  本页 VA/RVA 均绑定这一旧样本。
- 本轮先执行 `uv run --frozen task ida:check -- --port 13338`，通过 MCP，
  再由 `survey-input.json` 核对输入模块、基址和哈希。查询只使用该端点。
  当前客户端默认 13336 的协议证据没有被旧包地址替换。
- 原始新查询全部保存在
  `work/exports/v15-server_ff7e039fe330/implementation-audit/items/`。

多个反编译因既有类型/调用信息失败，失败 JSON 已保留；未改 IDB。
相同 MCP 的反汇编窗口、完整函数指令和 call 清单作为补证。
`RefreshEquipChange` 183 行用首 180 行和 offset 175 的尾页完整核对；
原始 py_eval stdout 均完整解析，未发现 `_meta.ida_mcp.output_truncated`。
候选 vtable 查询 `character-item-effect-vtable.json` 没有作为物品默认效果路径结论：
匿名虚调用的 this 对象未全核实，不能仅套 CCharacter 主虚表认定方法身份。

## 背包与普通/时装穿脱：事务已接入，覆盖和属性是缺口

实际入口 [ZoneSession.cs:293](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:293)
解析移动/拆分/丢弃；自动卸下识别 kind0/groupFFFF/slotFFFF，调用 MoveToAnyBag，
自动穿戴将 FFFF 目标格解析为定义槽，成功 ACK 返回真实地址。
`HandleAsync:77` 和商城领取 `ClaimMallAsync:90` 都持有会话 operationGate。

[InventoryStore.cs:113](F:/AI/hxsy/src/server/Impact.Server/Persistence/InventoryStore.cs:113)
在同一事务内 RequireOwner、查询实例、校验源/目标、合并/交换/拆分、读回并提交。
兼容堆叠要求模板、绑定、Field58、耐久、强化阶数/潜力/倍率全部相同（295）。
交换临时格 FFFF 只存在于事务中；拆分新建实例。
自动卸下按背包 group/id 升序找空格（129），丢弃 quantity0 解释整堆（213）是明确本地策略。
商城入包目前只选择背包 group0（231），没有完整仓库/多背包业务模型。

**普通装备的资料覆盖仍有硬编码范围。**
[ClientItemCatalog.cs:150](F:/AI/hxsy/src/server/Impact.Server/Persistence/ClientData/ClientItemCatalog.cs:150)
只有 `10067→slot2、10068→slot7、10069→slot8`，其他普通模板 slot=null。
因此静态库里已有大量普通装备不代表能全部穿戴；
InventoryStore:270 会将未确认槽位拒绝。此处应补当前版本的类型/部位消费者映射，而非逐个扩 ID 白名单。

时装则已走 [ClientItemCatalog.cs:66](F:/AI/hxsy/src/server/Impact.Server/Persistence/ClientData/ClientItemCatalog.cs:66)
的类型+part 映射：头1、脸13、身2、背4、武器5，equipment group1。
额外未确认条件列非零或多值武器参数无法确定时不赋槽位。
InventoryStore:280 校验等级/职业/武器时装掩码，284 校验 appearance 的体型位。
这些为当前 Impact 已核实的局部适配，应保留；未声称完整性别、副武或所有附加条件已实现。

**成功移动之后当前只发送 ACK 和库存格位更新。**
ZoneSession:336–354 没有更新 profile、重算属性、套装或效果。
[InventoryPackets.cs:117](F:/AI/hxsy/src/server/Impact.Server/Protocol/InventoryPackets.cs:117)
编码模板、数量/耐久、Field58、绑定、强化字段及局部默认值；
不执行装备属性公式。客户端自身模型刷新不能替代服务端战斗属性。

### V15 实际装备联动证据

| 函数/调用 | VA / RVA | 确认内容 |
| --- | --- | --- |
| CItemFactory::Equip | 0x49BCB0 / 0x09BCB0 | 0x49C973 实际调用 RefreshEquipChange，并有 SaveCloneItem/NotifyChangeEquipment |
| CCharacter::RefreshEquipChange | 0x9EBFF0 / 0x5EBFF0 | 按卸下/穿上对象分别处理，再重算分数与通知 |
| 卸装刷新 | 0x9EC0D4 / 0x5EC0D4 | RefreshEQAttr(卸下物品,false,false)，之前 RecordEnchantByID |
| 穿装刷新 | 0x9EC15F / 0x5EC15F；0x9EC171 / 0x5EC171 | UpdateCloneItemAddAttr(owner,item)，然后 RefreshEQAttr(item,true,is_force_visible) |
| 分数与属性通知 | 0x9EC186 / 0x5EC186；0x9EC1FC / 0x5EC1FC | GetEquipScore 写 owner+0xB3C；NotifyRefreshAttr(true) |
| RefreshEQAttr | 0x9E9F70 / 0x5E9F70 | 0x9EA046 RefreshEquipSet、0x9EA097 RefreshEQBonus、0x9EA0B7 RefreshEQEffect |
| UpdateCloneItemAddAttr | 0x4A9DA0 / 0x0A9DA0 | 0x4AA8A7 GetStrengthenLv、0x4AA905 GetStrengthenAdditionRate，后续 InsertEQEffect |
| GetEquipScore | 0x988530 / 0x588530 | 实际 GetEquipment（0x988579）和 GetStrengthenLv（0x9886AB）调用 |

原始：`use-equip-calls.json`、`enchant-equip-use-windows.json`、
`refresh-equip-change.json`、`refresh-equip-change-tail.json`、
`refresh-equip-full-and-item-spell.json`、`equipment-attribute-getter-calls.json`。
这里确认消费链与职责，未完整展开加成/套装/装备分数公式；
不可把 V15 的偏移、倍率单位或函数结果直接搬到 Impact codec。

## 物品使用与 buff：专用恢复日程还不是通用效果运行时

[ZoneSession.cs:400](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:400)
真实处理 C21783/C5016：批量使用、非自身目标、非空 opaque 参数/尾字段、源神键路径均拒绝。
普通路径固定消耗 1 件，先结算旧效果，再 Use、库存更新、读取新日程并同步图标；
没有将客户端 quantity 或 context 当成授权执行未知效果。

[ClientItemUseCatalog.cs:64](F:/AI/hxsy/src/server/Impact.Server/Persistence/ClientData/ClientItemUseCatalog.cs:64)
仅支持类型57、使用bit0、cast time0、自身/无目标1或2及确认冷却组。
`LoadEffect:128` 仅接受首宏3002、相等正整数恢复量、其他参数和后续宏为0、有限持续时间。
一秒 tick 及最多3600次是这个已确认家族的本地边界，不是全效果宏引擎。

[ItemUseStore.cs:40](F:/AI/hxsy/src/server/Impact.Server/Persistence/ItemUseStore.cs:40)
在即时事务内校验所有权、物品/请求模板、数量、等级/职业、存活/非满血和共享冷却，
原子扣物、写恢复日程和 cooldown。恢复按 `(character,effect_id)` 唯一键刷新（107），
所以不是多来源/多层 stack 模型。
`Advance:142` 限制实际恢复不超 MaxHp；离线补算/死亡与满血仍消耗到期 tick 是本地策略。

[ZoneSession.cs:475](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:475)
先发送已提交 HP 差，再发绿色数字；507 同步 add/refresh/remove。
sourceKey 始终自身 actorId，按 effectId 缓存到期时间；BuffPackets:16 固定 stack1/group0 和局部字段默认值。
当前 buff 确实有生命周期和表现，但只依赖恢复日程，没有任意实体的属性修改、
控制状态、触发事件、冲突/叠层或通用驱散。

### V15 实际使用与通用效果职责

- `CNE_CZ_ZoneServerItemUse::Execute` VA `0x758DE0` / RVA `0x358DE0`：
  检查连接/角色、禁止物品，按容器 kind/group 查角色容器；
  `0x758F49` 调用 UseItemParam。完整141行证据在 `item-use-execute.json`。
- UseItemParam `0x4C5A00` → `0x4C5B72` DoUseItem `0x4C4A40`。
  后者实际有 CheckLimit、CheckIsCoolDowning、IsNoUseItem、Find/RemoveEnchant 等调用，
  并在读到非零计时字段时于 `0x4C5598` 构造 CEventUseItemTime、`0x4C55A6` 交给角色虚调用。
  当前专用药水路径明确拒绝 cast time，不覆盖这个使用事件。
- DoUseItem 的 `0x4C57E4` 分支进入 DoUseItemToSpell `0x4A3100`。
  `0x4A3205` GetItemVariable(1) 取值后查 SSpellData；
  单体分支 `0x4A3524` 调用 **CSpellFactory::CastToLife**，参数为角色、
  UseItemControl+0x10 目标、取出的技能 ID 和 flag。另有位置/扇形/十字工厂。
  这是至少一种物品路径进入共享技能执行的证据，不意味着所有药水都先转技能。
- 通用 `ILifeEntity::AddEnchant` VA `0xA37F60` / RVA `0x637F60`：
  `0xA37FB3` 调用 CEnchantMgr::Add；非空结果后 `0xA37FCB` 重启事件、
  `0xA37FF4` TargetTrigger；其图标同步分支会 NotifyClient（0xA381FE）
  及 BroadCastToCanSee（0xA38218）。这不是只发 buff 图标。
- 装备 RefreshEquipChange 的效果恢复分支还实际调用 CEffectFactory::EffectToLife
  （0x9EC29C/0x9EC354）。本轮未将物品默认分支的匿名虚调用强行连接到 AddEnchant，
  也未复原每个效果宏的算法。

原始：`use-equip-calls.json`、`enchant-equip-use-windows.json`、
`use-to-spell-calls.json`、`refresh-equip-full-and-item-spell.json`。
建议新增共享 effect instance / macro handler / schedule / 属性重算与兴趣广播层，
把已确认的恢复处理器接进去；仍由现有 ItemUseStore 原子提交扣物/冷却/日程。

## 商城与强化：本地规则、协议适配和缺口要分开

商城不是占位：
[LocalServer.cs:182](F:/AI/hxsy/src/server/Impact.Server/Hosting/LocalServer.cs:182)
路由余额/目录/购买/领取，领取交给在线 Zone 会话同步库存。
ItemMallStore:70 校验目录版本、位置、数量、拒绝礼物字段、等级、余额及待领取数量；
扣钱包和订单同事务。121 领取校验归属，将叠堆/入包和 claimed 标记放同事务，满包回滚。
这些基础模块不因参考包数据库/进程架构不同而失效。

`Program.cs:53–56` 实际用当前 C_ItemMall 定义生成本地目录、授予一次测试点数；
[ItemMall.cs:35](F:/AI/hxsy/src/server/Impact.Server/Domain/ItemMall.cs:35)
按 ID 排序、本地统一单价（默认50）、类别映射和少量新品展示，摘要生成16位版本。
这不还原官服实时上架/活动/限购/支付/赠礼。**V15 商城消费者本轮未查，不能比较这些算法。**
应保留已验证的 Impact 分包/类别 codec，运营 Catalog 可按需要扩展，不能导入旧包就覆盖当前协议。

强化实际入口
[ZoneSession.cs:364](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:364)
解析 C64136 kind7，支持已确认 CTFS1/6 和两组 FFFF pair；
校验后调用 StrengtheningStore，先库存/金币，再结果，拒绝解开 UI 等待。
ClientStrengtheningCatalog:21 要求 C_StrengthEnchant 资格，
35 只接受单一卷轴效果；8004/8002 的类别当前来自版本绑定效果名称，8038 解析范围；
未确认的8007拒绝。这里是有界资料解释，不是完整旧/新服务端卷轴消费者。

[StrengtheningStore.cs:40](F:/AI/hxsy/src/server/Impact.Server/Persistence/StrengtheningStore.cs:40)
每批固定一份运营配置；校验所有权、材料类别/阶区/ID范围、实例/耐久、人物条件，
以本地 random + 潜力门槛决定升阶，原子保存材料、金币、绑定、阶数/潜力/倍率和审计。
StrengtheningConfiguration:117/126 定义默认上限30、概率10%/5%/1%、潜力50/1000、
费用目标阶×100、倍率1+目标阶×2%。**这些是已授权本地规则，V15 生产公式未查。**

当前 Store 保存倍率，InventoryPackets:145 编码百分数字节，但 ZoneSession 只换库存及金币 profile；
没有将装备倍率、属性或效果并入角色属性。对照 V15 的实际 GetStrengthenAdditionRate/
RefreshEQBonus/RefreshEQEffect 消费链，这项缺口可明确指出，不能仅以 UI 显示阶数视为战斗加成生效。

## 保留与下一步边界

保留 C# / SQLite 的所有权事务、实例身份、扣物/扣款、恢复日程、商城订单和运营快照；
继续使用当前只读 Catalog 和当前 Impact 协议。

优先补当前普通装备类型/part 槽位映射，再建立共享属性重算和效果实例层，
让穿脱、强化、buff 都通知同一套属性/状态输出。
V15已读清的算法、目标规则和效果宏可作为C#实现参考，完成当前资料字段与消息结构映射后先接入；
旧版参数标明来源，官服采样用于后续校准。当前线格式和数组/标志位映射仍按Impact验证。
本轮文档检查通过只表示记录可提交；没有重新验证商城、使用药水或穿脱的实机结果。
