# Impact .58 NPC 对话与普通商店

状态：当前线格式和 UI 消费链已确认；普通金币购买已接材料、品质4武器、品质0普通武器/防具、药水/品质2身体时装及固定品质钓具/鱼饵子链，真实客户端复测待验证。任务条件、活动条件与复杂脚本效果仍未实现。

样本为 `game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址 `0x140000000`。2026-10-09 通过 `ida:check` 与端口 13336 的 MCP 核对模块、输入哈希并读取；原始结果在 `work/exports/18.0.1.58_21b311448cd9/npc-interactions-20261009/`。

| 当前消息 | 正文线格式 | 当前证据 |
| --- | --- | --- |
| C27827，ordinal10 | `u32 runtimeActorId` | sender `0x14038F910`；writer `0x140385064`；factory `0x1410C9C10` |
| C58997，ordinal11 | `u16 serverMenuIndex` | sender `0x14038F820`；正文 writer `0x140385DA0`，零起始菜单索引；factory `0x1410C5C90` |
| S19722，ordinal436 | `u32 dialogueId; u16 count; count * {u32 menuToken; string16 text; u16 aux}; u8 close; u32 biologyId` | factory `0x1410D43E0`；reader `0x140830690`；dispatcher `0x1411686A0`；consumer `0x140407FA0` |
| S65429，ordinal454 | `u32 biologyId; u16 storeId; u16 priceAdjustmentPercentRaw; string16 shopType` | factory `0x1410D96F0`；reader `0x1411314D0`；dispatcher `0x14116D520`；consumer `0x14042F730` |
| C56923，ordinal21 | `u16 index; u16 number; u8 mode` | factory `0x1410B6140`；message writer `0x140391C30`，ID global `0x14174C180`；body writer `0x140385C40`；当前普通金币商品购买成功子集已接入 |
| S49136，ordinal457 | empty body | factory `0x1410D1020`；reader `0x1411288D4`；inventory bridge slot320→`0x14042E800`→ShopWnd UI1004，完成购买刷新 |

数值均为小端；string16 是 u16 字节长度的字符串。C27827 使用场景实例 ID，S19722/S65429 的上下文使用 C_Biology 原始资料 ID，两者不能互换。

普通购买在服务器选择的店铺上下文内重新核对NPC incarnation、玩家lease、AOI和距离，
原子扣金币、堆叠或新增物品；成功依次下发库存S17962、金币S30580、完成S49136。
首批实际store151的三项plain57/58商品已覆盖，使用等级不作为购买门槛；
B24补当前availability过滤和store514品质4武器；B29补store1两种药水和六件品质2身体时装。
P0首批补通用品质0普通武器type7..27/rawStack0、防具type1..6/rawStack1，
六项属性100..110，类别0一次、类别1两次，类别1比例100..109；当前规范池与额外输入限制仍保留。
P1首批接普通金币type7001..7006钓具/鱼饵固定品质创建；rawStack1每次单件，
鱼饵按NUMBER合并/分堆，购买不执行钓鱼或穿戴。新增148个跨店商品项，普通入口可买店50→70家。
饰品、其他品质、限时实例、额外条件及其他币种仍待映射。实现与检查见
[购买成功链B23](../../../implementation/items/npc-shop-purchase-adaptation-b23-20261009.md)、
[装备商店B24](../../../implementation/items/npc-equipment-shop-adaptation-b24-20261009.md)及
[药水与时装B29](../../../implementation/items/npc-potion-costume-purchase-b29-20261009.md)及
[全部店铺分级与P0首批](../../../implementation/items/npc-shop-priorities-p0-20261009.md)及
[P1钓具/鱼饵首批](../../../implementation/items/npc-shop-p1-fishing-purchase-20261009.md)。P0/P1首批源码与定向验证已完成，
共用运行副本待总负责人集中集成，实机待验收。

S19722 `dialogueId=-1,count=0,close=1` 明确关闭 NpcTalkWnd。菜单文本消费 `0x140920310` 对普通正数 token 查当前 Dialogue，本地化交给客户端；补充汇编确认 `0x14092036C` 把 token 装入 EDX，正数分支直达 `0x14092050C`，`0x140920516` 虚调用保持 EDX，HexRays 原型遗漏了这个参数；`-1..-9` 是特殊菜单 token，不能假设它们与普通台词 ID 等价。`0x14091F260` 消费 UI206，`0x140921E10` 构造对话界面，`0x140919300`/`0x14038F820` 发选择请求。

S65429 消费链经已安装 inventory bridge（构造 `0x14042D250`、安装 `0x140314FB0`、vtable `0x1414C6588` 的虚槽 312）到 `0x14042F730`：设置 Biology 上下文、发送 ShopWnd UI203/UI1001/UI297/UI200，使用 storeId。B20沿真正ShopWnd构造 `0x1407EA830`、布局／组件绑定 `0x1407EB530` 和handler `0x1407ECB70` 闭合UI203→word+360，UI200→store word+440及列表加载，UI297→Biology DWORD+444。

word+360经商品frame getter `0x140D8B130` 到显示价 `0x140D90440`；`0x140D90596`读取后sign-extend低16位。仅当前item原生字段+484==5的分支，将`trunc(basePrice * signed16(value) * double0.01)`加到已计算的基础展示价。零表示此项增量为零，不表示整个价格为零；该条件不能推广到全部商品或作为购买扣款公式。完整来源见[B20交互研究](../../../implementation/quests/npc-interaction-boundary-b20-20261009.md)。S24346 是另一消息，虚槽336/UI205、reader `0x14112ADB0` 包含物品向量与金额列表，不能当作 EnterShop。

## 当前资料映射

只读来源为现有 `ClientResourceCatalog` 对 `impact_client_18_0_1_58.db` 的查询；构造和每次查询校验游戏及资源索引身份。资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 来源 | 字段与用途 | source table SHA-256 |
| --- | --- | --- |
| C_Biology.ini，71列 | col11/type3；col49 问候字符串；col50–57 菜单脚本 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Dialogue.ini，2列 | 原始 client_id；确认问候、选项和回复台词存在 | `48740cd2f7869deeab0c09c0b4f42615a37d4bceacaa200bdf71bc1b2c4485cb` |
| C_Store.ini，123列 | 原始 client_id；确认普通商店定义存在 | `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38` |

客户端 Biology parser `0x14120F780` 把 col49 保存到 definition+392，col50–57 保存到 definition+424 的八个字符串中；本轮对这些服务脚本的业务解释是候选，不声称客户端会执行服务脚本。

支持无条件无效果的 `Talk menuDialogueId replyDialogueId [0]` 与 `Service menuDialogueId serviceKind storeId`。Service1/2 映射 equipment_shop、Service3 映射 item_shop，属于当前资料 tuple 与 V15 商店业务结合的候选映射，需实机确认服务类别；本轮普通 StoreWnd 消费已确认。所有 `If_*`、任务、事件、GiveBuff、InventoryItem 等条件/效果脚本整体保留为 deferred issue，不能去掉条件后永久开放。问候只接受简单数值加空 `#` 段。

当前 S002：10219→5163（无选项）；10209→5153/Service5172,3,1；10210→5154/Service5172,1,514；10211→5155/Service1040,2,3 与1041,2,7。商店1/514/3/7均由当前 C_Store 验证。10213 的库存/事件效果脚本不开放。

## 接入与边界

打开与选择均需连接已经 ready、仍持有效 shared-scene lease、player alive、目标为 shared snapshot 中 alive 的非攻击 Biology、当前连接已发送出生包的 AOI 成员、对应 type3 资料，并重新核对距离。10单位 XY 方框来自 V15，属于候选距离政策，不是当前客户端参数证据。选择只接受服务器刚发菜单的索引，并在执行前清除菜单，拒绝越界、重放、换目标、离开范围与 stale lease。

普通选项发后续 S19722；商店选项发关闭对话和 S65429，价格附加原word继续为0，当前已读条件分支的展示价不增加此项。Service类别仍为候选，其他价类未据此完成。C56923按服务端店铺上下文与原生索引执行已资格购买；业务拒绝返回既有 S1978 通用失败，不把请求字段当任意 store ID、item ID 或金额。

`NpcInteractionTests.Run` 覆盖线格式、资料原始 ID/只读身份、条件脚本隔离、当前 S002 资料、实体/AOI/HP/距离守卫、TCP 原生对话与商店包、重放/越界/远距离/旧 lease；其中拒绝购买用例属于早期打开商店阶段。后续购买成功与当前支持范围见上文 B23/B24/B29、P0/P1 记录。TCP 仅验证服务端编码和状态流；真实客户端 NPC 对话显示、选项跳转、商店列表、关闭和移动恢复仍待实机验证。
