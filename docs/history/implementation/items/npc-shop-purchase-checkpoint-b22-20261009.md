# 普通NPC商店购买检查点 B22

> 2026-10-11 字段复核：+642/+644 对应原列 **60/61**，旧版本此处误写成57/58；原57..59实际进入+720参数map。价格、期限和商品槽本批已物理具名，完整依据见[道具字段语义](item-field-semantics-20261011.md)。本文其他内容仍是B22阶段记录。

> 2026-10-09 文档校正：商品与可买店统计只对应本批资格快照，后续范围见[B23购买](npc-shop-purchase-adaptation-b23-20261009.md)、[B27耐久](../../research/impact/client-entry-durability-crash-b27-20261009.md)及[P0扩展](npc-shop-priorities-p0-20261009.md)。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。

日期：2026-10-09。本批是只读研究检查点。按用户“做完本轮后停下梳理”的要求停止继续展开，不接入购买源码，不修改规范库、运行服务或既有B21原件。当前C56923仍拒绝购买；对白与开店既有行为保持。尚无本轮购买成功的真实客户端验收。

已确认：当前请求只带商品索引、数量、模式；当前S49136是无body的购买完成／商店刷新对应消息；C_Store原列3是新增字段，商品索引来自当前资料载入后的过滤vector。V15实际普通购买已有上下文、范围、价格、币种、容量、入包与扣款调用链。待验证：当前完整商店过滤资格、交易价格／货币政策、入包绑定／品质副作用及当前拒绝后的交互状态。本文的接口是后续实现提案。

## 样本与只读来源

| 样本 | 身份与本批验证 |
| --- | --- |
| Impact game.bin / 13336 | base `0x140000000`；SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| V15 ZoneServer / 13338 | base `0x400000`；SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15参考包 | SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 当前规范SQLite读取快照 | SHA-256 `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，各查询前后相同 |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

本批先分别执行 `uv run --frozen task ida:check -- --port 13336` 与 `--port 13338`，均exit0，再通过各实际端点读取 `identity.json` 核对完整module/hash。全部新IDA读取经 `task ida:read` 的显式端口。部分函数HexRays反编译失败，不能当完整函数；其中Shop资料消费者用同端点完整汇编补齐，其余缺口明确保留，没有改用IDB、UI或其他会话。

原件目录：

- 当前：`work/exports/18.0.1.58_21b311448cd9/npc-shop-purchase-b22-20261009/`。
- V15：`work/exports/v15-server_ff7e039fe330/npc-shop-purchase-b22-20261009/`。

各自 `evidence-index.json` 记录MCP工具参数、输出完整性与SHA；当前目录另存 `validation.json` 和双目录 `manifest.json`。原件中的早期定位失误、无效反编译和首轮仅C_Item查询保留，但不作为缺失商品或已闭合语义的依据。

先读 `source_tables / source_layouts / field_dictionary`。资料来源如下，按原始client_key查询，不使用自增id：

| 表 | 当前来源／布局 | 表SHA-256 |
| --- | --- | --- |
| C_Store.ini | source111，V.3，123列，515行，resource `7d5c0c5fb54d8d16` | `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38` |
| C_Item.ini | source71，V.10，69列，26785行，resource `dea86bb82828017c` | `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e` |
| C_ItemMall.ini | source73，V.10，69列，14509行，resource `59decff7f594d0aa` | `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1` |
| C_Biology.ini | source17，V.11，71列，27006行，resource `ff79b814adfad478` | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |

`canonical-shop-npc-scope.json`、`canonical-shop-goods-union-scope.json` 是有限研究快照，不是服务端并行资料来源。现有 `ClientResourceCatalog / ClientItemCatalog` 的共享C_Item与C_ItemMall读取应继续复用；两种物品使用同69列解析器，既有证明见[商城资料接入](item-mall-database.md)。首轮仅查C_Item得到37定义，把6种C_ItemMall模板误呈为不存在；最终union快照有43定义，不据首轮结果跳过它们。

## 当前请求与完成回复已确认

| 内容 | 实际链／布局 |
| --- | --- |
| C56923身份 | Zone ordinal21，factory `0x1410B6140`；登记原件为comparison-v11的impact-registry.csv |
| 当前writer | `0x140385C40` 顺序写u16/u16/u8；body5，含u16消息号总7字节 |
| 当前producer | `0x14039B2B0` 写WORD+8、WORD+10、BYTE+12，发送对象 |
| 普通购买 | `0x140D897F0` 与 `0x140D8C8B0` 传商品index、NUMBER、mode0 |
| 买回 | `0x140D89660` 按buyback deque算index，传index、0、mode1；不是普通商店商品购买 |
| S49136身份 | Zone ordinal457，factory `0x1410D1020`，actual事件vptr `0x1415710E0` |
| S49136 body | 网络reader thunk `0x1411288D4` 只调整this、无字段；actual body writer vslot8 `0x140017B60` 只return1；body0，含消息号总2字节 |
| 完成消费 | dispatch `0x14116D5F0` →已安装bridge vptr `0x1414C6588` 的slot320 → `0x14042E800` → ShopWnd UI1004 |

请求没有storeID、itemID、价格或货币。两个word不是模板ID，也不能把NUMBER当源表商品默认数量的倍数。普通商品数量由UI的NUMBER输入传来；买回同wire的模式和索引域不同。

真正 `ShopWnd` handler `0x1407ECB70` 对1004进入 `0x1407ECD36..0x1407ECD69`，窗口可见时刷新当前页、两个页面控件和buyback列表，并转发ShopBthSellWnd1004；完成消息自身不提交金币或物品。`0x1407EEF80 / 0x1407EADB0 / 0x1407EAE00` 原件分别保存刷新链。这里没有证据说明S49136可代替权威金币／库存消息。

UI发请求后调用 `0x14055E7D0(8) → 0x14054C330 → 0x140431B10(8,0,0)`，末端职责尚未展开，本文不称“网络pending必已清除”。现有S1978拒绝也不能自动宣称清除此状态。S49136无状态码，不把发送它当交易成功的唯一证据。

两个早期MCP文件名误标方向：`buy-current-normal-ui-submit.json`实际是 `140D89660` 买回；`buy-current-buyback-ui-submit.json`实际是 `140D897F0` 普通购买。按地址和代码判定，保留文件不覆写。`buy-current-success-candidate-get-id.json`读到的是slot32常量0，不是消息ID；消息身份使用真实登记factory链。

## 当前商品列表与价格输入

当前资源实际holder vptr `0x1415952E8`，slot1032为Store getter `0x1411E28F0`。资料初始化 `0x1411D81E0` 的member2136字节（QWORD索引267）调用 `0x14123FBF0`；包装明确加载C_Store.ini并注册parser `0x14123FA00`。

parser的真实消费是：原col1→DWORD key，skip原col2，原col3→record DWORD+4（语义未命名），随后40组：原 `4+3i`→u32 itemID，skip `5+3i`，原 `6+3i`→u16默认数量。仅在itemID非0、数量非0、物品getter结果非空且限制predicate不返回1时，追加8-byte `{u32 itemID,u16 quantity}`。因此购买index是追加后的vector索引；不能删除“暂不支持购买”的条目再重编号。

物品getter slot776=`0x1411DBB60` 来自共享C_Item/C_ItemMall holder。它对未命中key返回holder默认对象，不保证null；未知物品不能仅凭getter非null被本地认作有效商品。当前资料和本地catalog的严格有效定义需要共同检查。

限制链已读清到：`0x1411E7E50` 返回native type+376是否不等68；slot736=`0x1411C7470` 接受物品原col69→DWORD+696与该bool，遍历mask1..0x100000、调用slot728=`0x1411D7FD0`（实际body `0x14122D110`）查询holder+312集合。mask0直接返回0，所以零mask商品此层不会移除。集合生产／当前职业可用性配置尚未闭合，非零mask商店不能猜过滤结果。完整过滤尚不称通用生产实现。

当前 `0x1411E6360` parser首／中／尾完整有界区间已保存：

| 当前原列 | 当前native读取 | 可用范围 |
| --- | --- | --- |
| 9 | DWORD+376 | 物品type；普通请求preflight对7..27核主／副武职业 |
| 11 | u64+392 | 保留完整flags；不能把旧bind/quality位直接复制到当前实例 |
| 14 | byte+406 | 当前普通购买preflight核最低等级 |
| 16/17 | DWORD+408/+412 | 已读为条件输入；所有sample此处空，不替复杂条件命名 |
| 28 | u16+480 | 堆叠／默认展示数量上限；raw0对应既有耐久型单件规则 |
| 29 | DWORD+484 | native price-type字段，UI主要按low16分支 |
| 30 | float32+488 | 当前显示基础价格输入 |
| 60/61 | word+642 / DWORD+644 | 当前rank显示条件；完整子系统和资格语义待验证，保留编号 |
| 69 | DWORD+696 | 过滤mask，零mask短路已确认 |

`0x140D8B640` 当前普通购买preflight调用 `0x14055AFB0`：type7..27映射职业并比较PlayerData+1960/+1964；requiredLevel+406不得高于PlayerData+12。type40另有参数／数值确认弹窗分支。它不是全部服务端资格规则。原件完整505行由350行prefix与280..尾部共同覆盖。

当前显示价 `0x140D90440` 从物品float+488、列表数量和页面ratio得到subtotal；页面默认ratio为double1（ctor `0x140D87D90`）。仅priceType5分支再使用S65429 Field38的signed16附加百分比。见[B20真实ShopWnd](../quests/npc-interaction-boundary-b20-20261009.md)。这不证明所有币种的交易公式，也不把该条件展示分支用于普通coin价格。

本批原NPC10209/10210/10211/10836解析出store1/3/7/151/514共43种定义：

| 当前store原key | union条目 | 只读结果 |
| --- | --- | --- |
| 1 | 8 | priceType1，mask0；前两项stack999，单价原文2/5；后六项为C_ItemMall单件，原价格41 |
| 3 / 7 | 各6 | priceType1、mask0、stack1，低级装备；flags含旧品质候选相关非零值，不能当普通无副作用入包 |
| 151 | 3 | 原items30702/30703/30711，mask0、priceType1、原价格1/1/5、最低等级8；数量上限999/999/1；尚未购买 |
| 514 | 20 | type7..27、原col69非零；必须先闭合集合／过滤配置与装备副作用，不能复用前面索引假设 |

表中NPC与item只用于复核当前原键，不建议硬编码它们。最终索引记录在union快照；首轮scope里的`nativeCandidateIndex`不包含真实资源过滤，不能作为生产索引。

## V15已确认购买控制流

V15 PC ordinal86 `CNE_CZ_ZoneServerBuyItems`：Execute `0x730960`，Deserialize `0x730B60`；旧线格式u16 index/u16 number/u8 mode。Execute的mode0调用 `CItemFactory::BuyItems 0x4D7820`；非0调用BuyBackItems `0x49D570`，本批不展开买回。旧wire86不是当前C56923编号依据。

`BuyItems` 首708/722行反编译加660..尾部覆盖完整函数。其实际普通路径：

1. 要求pc当前ShopOp存在且虚IsA=`33`（`0x92C090`），使用保存在服务端的npc/store/type；可选check_coin还要求store相符。重新调用TargetInTalkingRange，随后查runtimeStore和index。
2. source Store reader `0xCF0420` 的旧122列是col1、skip2、40组三列（从旧col3起）。runtime loader `0x8B2250` 完整218指令把u32 source item缩成u16、数量保留u16，并受旧Locate过滤，生成stride4 pair；**不能用于当前u32 itemID或123列读法**。
3. `CItemDBO::SetItemData 0x8A7720` 把旧ItemData+328的float位复制到runtimeItem+28；堆叠上限源+320写runtime+24，空上限另按+452／1回退。`SetItemFlag 0x8A2300` 把源+320>1置runtime+368 mask1。旧结构与当前字段分开记录。
4. 普通coin type1的ProduceType `0x98DA80` 为0，factor保持float1；其他币种有生产rank、情侣、family等分支，不能泛化。unit=`floorf(float(factor*runtimePrice)+0.5f)`；这是V15已确认、当前交易候选公式。旧coin1最大值 `0x98D7D0 / 0x98DA48` 为99999999，当前上限尚未校验。
5. 检查旧prestige条件、MaxValue与余额。stackable分支要求number不超过runtime signed16 maxstack，total=`number*unit`，先收集可合并stack与空格。非stackable只收unit并放单件，另涉及quality、随机附加与combo；不把这个分支简化成所有装备固定实例。
6. 校验全部容量和费用后先逐stack修改并Notify；剩余调用PutIntoContainer `0x4AF6D0`。非stackable走SetItemPlusParam `0x48CF40` 与可选GetItemQualityCombo。入包子函数中的绑定、到期、特殊容器、效果等未完整展开。
7. 最后 `0x4D83A7` 调GainCoins(type,−total,0,0,14,95,0)，再 `0x4D8484` NotifyClient ClientBuyUp。旧actual vptr `0xF2C538` 的Serialize `0x4D92B0`为空；旧登记PC ordinal518/template44，供当前S49136业务对应锚点。

旧GainCoins `0xA000F0` 本批反编译失败，未闭合内部持久化和通知；`GetCoins 0x9FF9D0`、`UpdateCoins 0x9FF9A0`只证明旧币余额对象读写。旧BuyItems源代码在入包后才扣币，没有证据证明其跨库存／金币原子事务或失败回滚。本地实现必须补足事务，不能照搬外部包发送顺序来主张原子性。

## 可续接的普通分支接口提案

后续先扩展现有规范资料接口，不创建并行商品来源。建议 `NpcShopDefinition` 保存原store key、Field3Unknown、完整native-index vector与来源；每个 `NpcShopGoodsDefinition` 保存originalSlot/nativeIndex、u32 itemID、defaultQuantity、typed rawStack/priceType/basePrice、等级／条件／flags及source provenance。无法确定过滤vector时整店购买拒绝；已知列表但某商品副作用不支持时仅拒该index，不压缩列表。

会话维护 `NpcShopContext(ActorId, BiologyId, ActorIncarnation, PlayerLeaseToken, StoreId, ShopType)`，在真正合法选择开店时创建；关闭、换图、换租约、目标消失／死亡时作废。购买只按当前上下文查商品，重新验证共享实体alive、当前AOI与距离，不能盲信客户索引或以前的对话对象。

`NpcShopPurchaseStore.Purchase(accountId,characterId,context,request)` 的拟定事务：

```text
validate mode0, server context, current target, exact native index
load supported typed goods; validate positive quantity and supported conditions
begin SQLite write transaction; verify owner, alive current profile, level
read authoritative coin balance and bag inventory; compute checked price
plan all merges/new slots using existing compatible-instance rules
if any unsupported attribute, insufficient coin/capacity: rollback, no mutation
persist all items and profile coin balance together; construct validated receipt
commit; then publish authoritative inventory changes + absolute coin + S49136
```

建议receipt返回Before/After库存、当前profile、实际扣款／数量与受影响实例；复用现有InventoryStore事务内分配能力及完整profile JSON保留未知字段，不能从会话旧profile覆盖新HP／其他属性。当前绝对币消息S30580/key1可复用既有[强化协议](../../snapshots/20261016/protocols/equipment-strengthening.md)，但商品priceType1→本地gold key1仍须作为显式候选映射记录，不能因两边数值1就冒充全币种确认。

数量0、非正价格、乘法溢出、未知过滤／货币／副作用均明确拒绝；这些是安全的本地规则，不能声称每一条都来自V15。按当前已读部分，普通stackable、priceType1、mask0、无rank/prestige条件的资格是可优先接入的目标；绑定实例属性、当前价格／币种政策与入包合同完成前，本检查点不授权把这些商品直接无绑定入包。

## 停点与验证范围

尚缺的具体下一消费者：

- 过滤mask集合的生产／资源配置；非零mask当前完整索引资格仍未知。
- 交易价政策（当前ratio／折扣／币种最终资格）与本地coin上限；B20只确认显示分支。
- 普通PutIntoContainer与SAddItemExtend默认值、当前原flags到bind／quality／期限的映射；特殊装备／货币／type40／买回保持拒绝。
- GainCoins内部通知／持久化，以及post-send状态8末端；不承诺当前S1978拒绝或S49136刷新解除网络等待。

本批只做MCP和有限SQLite只读查询、原件完整性检查；没有生产改动，没有新增业务测试，没有运行全suite，没有重启服务，也没有执行真实购买。B21最终运行事实由root报告负责。下一轮可从本目录直接续读这些缺口，无需重复导出已完整请求、Store parser或BuyItems函数。
