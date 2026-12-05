# 角色面板造型更换（Impact 18.0.1.58）

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/equipment.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 入口、资格与当前请求

`/BG/FaceChangeBtn`在`0x140C706D0`注册点击回调`0x140C7AFD0`。回调检查能力65非零才打开`FaceChange`并派发本地事件1162，点击本身不发包。服务端在S60647完成阶段及S63789完整能力表统一补65=1，保留原1/2/21/66/133/156。

`0x140890A30`检查当前普通装备group0的slot2、slot1为空；面板入口未满足资格会提示T_TextIndex/6499并关闭。服务端同样检查武器/身体装备，另按当前装备定义BodyTypeMask拒绝仍穿着的不兼容时装；没有为了捏人自动脱装、扣物或删除装备。会话还要求当前玩家代次、已入场、存活、非战斗、非自用施法及非退出状态。

确认按钮`0x140894090`创建确认窗口，`0x140893D20`在panel mode1再次核对65，使用格式字符串`%d %d %d %d %d %d %d %d`，交给`0x1403A1050`；对象vtable`0x1414BE5F0`绑定factory`0x1410BCDB0`，对应Zone ordinal293 / **C13726**。字符串写入器`0x140385220`调用共用`0x141022D90`。外层为u16 UTF-8字节长度，不是时装能力u32 byte-vector。

| 参数 | 当前含义/来源 | 外观QWORD偏移24中的位 | 资料范围 |
| --- | --- | --- | --- |
| 1 | 体型选择，UI+485 | 36..37 | 0..3，对应现有g/b/l/s模型族 |
| 2 | 脸型，UI+486减1 | 6..11 | C_Parameter/34，当前12种 |
| 3 | 发型，UI+487减1 | 12..17 | C_Parameter/33，当前9种 |
| 4 | 发色，UI+488减1 | 18..23 | C_Parameter/35，当前12种 |
| 5 | 肤色，UI+489减1 | 24..29 | C_Parameter/36，当前4种 |
| 6 | 眼色，UI+490减1 | 30..35 | C_Parameter/37，当前20种 |
| 7 | UI+491，由当前PlayerData+208减1取得；业务含义未确认 | 未据此修改 | 当前仅资格化0；非零明确拒绝 |
| 8 | 发送器明确传0 | 未据此修改 | 非零明确拒绝 |

范围由`0x14088F510`读取全局参数getter（Size vtable+1064，当前已确认C_Parameter getter）确认。规范库先核对来源、布局及字段字典：C_Parameter.ini原列2已命名为`numeric_value_raw`，SHA-256 `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。专属Catalog从现有ClientResourceCatalog按原始client_id读33..37，构造时冻结范围并核对四族模型；不另存静态定义或硬编码样本上限。C_CharColor原RGB字段本轮没有新增语义确认或改名。

本地候选政策：面板修改免费，不据客户端无费用显示宣称官服没有隐式费用。T_TextIndex/3492确认文字还提及性别变化会清人气排行得分；现有服务端没有这条排行业务，本轮未虚构扣分状态。道具打开的FaceChange mode0走C21783及道具宏9011，未随面板入口接入。

## S38006自身模型更新

factory`0x1410E28B0`对应Zone ordinal434 / **S38006**；字段reader`0x14041EF20`、handler`0x141168250`及bridge`0x140423CF0`绑定同一对象。bridge按actor ID取得既有角色，再调用virtual+176：玩家`0x1403CD620`→共用`0x14034DB30`。没有重放入场S4038或重建角色身份。

本次输出：`u32 actorId + u8 field36=0 + u32 mask=0x1F8 + u16 count=6 + 六个u32 + u16 extraCount=0`，合计39字节含消息ID。列表codec`0x14041AEE0`确认为u16数量逐u32读入；extra vector仍按原reader保留为空。

| mask | 顺序值 | 消费 |
| --- | --- | --- |
| 0x8 | 体型 | 设置bits36..37，virtual+744→`0x140357CF0`重建模型 |
| 0x10 | 脸型 | bits6..11 |
| 0x20 | 发型 | bits12..17 |
| 0x40 | 发色 | bits18..23 |
| 0x80 | 肤色 | bits24..29 |
| 0x100 | 眼色 | bits30..35 |

`0x14034DB30`结尾经`0x140354DE0`应用当前外观，bridge派发EquipmentWnd事件1004/1163。field36完整语义仍未知，本次使用native factory的0；没有顺带资格化其他mask。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/character-appearance.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
