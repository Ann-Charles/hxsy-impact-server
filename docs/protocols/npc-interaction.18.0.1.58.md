# Impact .58 NPC 对话与普通商店

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/commerce.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 当前消息与资源

| 当前消息 | 正文线格式 | 当前证据 |
| --- | --- | --- |
| C27827，ordinal10 | `u32 runtimeActorId` | sender `0x14038F910`；writer `0x140385064`；factory `0x1410C9C10` |
| C58997，ordinal11 | `u16 serverMenuIndex` | sender `0x14038F820`；正文 writer `0x140385DA0`，零起始菜单索引；factory `0x1410C5C90` |
| S19722，ordinal436 | `u32 dialogueId; u16 count; count * {u32 menuToken; string16 text; u16 aux}; u8 close; u32 biologyId` | factory `0x1410D43E0`；reader `0x140830690`；dispatcher `0x1411686A0`；consumer `0x140407FA0` |
| S65429，ordinal454 | `u32 biologyId; u16 storeId; u16 priceAdjustmentPercentRaw; string16 shopType` | factory `0x1410D96F0`；reader `0x1411314D0`；dispatcher `0x14116D520`；consumer `0x14042F730` |
| C56923，ordinal21 | `u16 index; u16 number; u8 mode` | factory `0x1410B6140`；message writer `0x140391C30`，ID global `0x14174C180`；body writer `0x140385C40`；当前普通金币商品购买成功子集已接入 |
| S49136，ordinal457 | empty body | factory `0x1410D1020`；reader `0x1411288D4`；inventory bridge slot320→`0x14042E800`→ShopWnd UI1004，完成购买刷新 |

| 来源 | 字段与用途 | source table SHA-256 |
| --- | --- | --- |
| C_Biology.ini，71列 | col11/type3；col49 问候字符串；col50–57 菜单脚本 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Dialogue.ini，2列 | 原始 client_id；确认问候、选项和回复台词存在 | `48740cd2f7869deeab0c09c0b4f42615a37d4bceacaa200bdf71bc1b2c4485cb` |
| C_Store.ini，123列 | 原始 client_id；确认普通商店定义存在 | `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38` |

S65429字段经`14042F730 → StoreWnd event200/203/297`；word+360是价格附加原值，不是完整扣款公式。当前物品原生字段+484==5的分支在基础展示价上加`trunc(basePrice*signed16(value)*0.01)`，不能推广为全部商品。S24346为另一带库存向量/金额的消息，不替代EnterShop。

S19722 header与menuToken有不同消费者。UI206的`14091F260`将header放入对白向量，
`140921E10→140919D20`执行完整对白富文本、角色替换及`#br#`换行。
菜单的`14091CB50→140918560→140920310`正token直接取C_Dialogue文字，不能放整段任务对白。
signed token -9..-1读取包内text，其中-3另查任务；本地多任务选择用-1加当前Catalog任务名，
没有把-2/-3的客户端自动选择语义用于此处。当前MCP核对与边界见[任务对白修复](../history/implementation/quests/quest-npc-auto-dialogue-20261016.md)。

## 业务资格与边界

Game保存服务器菜单/店铺上下文及过滤后的原生Index，Map核准确活NPC/玩家、AOI、距离和incarnation。普通Talk/Service及任务/事件脚本按已接能力执行，不能把早期“只开放无条件脚本”或“所有购买拒绝”写成当前全服状态，也不能删除未知条件后放行。

购买按公共库存、货币和实例创建一次完整Game内存提案，相关Map结果共同完成后发布，Archive后台保存钱物固定批次。未知支付币种/复杂实例/条件继续诊断，不用静态商品槽、NPC名字或单物品白名单绕过资格。当前材料/装备/药水/时装/钓具范围见模块说明，购买成功不等于穿戴/战斗/钓鱼实机通过。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；最新对白消费者通过当前MCP复核，业务最小组通过，运行更新及真实UI另行验收。
