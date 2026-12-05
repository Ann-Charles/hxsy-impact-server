# 玩家附近复活与死亡角色重登

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 当前客户端已确认

Impact `18.0.1.58`、`game.bin`、base `0x140000000`、SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
MCP端点13336，开始执行`uv run --frozen task ida:check`成功，查询逐次校验模块/完整哈希。
原始输出：`work/exports/18.0.1.58_21b311448cd9/player-revive-20261010/`。

- `ReviveMenuUI`初始化`1406290D0`：NearbyBtn标识4，StayHereBtn标识3，ItemmallBtn标识5。
  点击`14062ADF0`对4/3分别调用`14038DC80(4/3)`，商城按钮只打开背包；1另有请求分支。
- `14038DC80`创建当前请求，DWORD参数写对象+8。编号writer`140397360`读取`word14174C17C`；
  body writer`140385064`写一个u32。当前Zone ordinal20、factory`1410C68E0`，注册
  `14114BE29`常数0x248C→9356，调用`14114BE38`，存入`14114BE42`。
- **C9356：u32 mode；附近按钮为4。** mode3是原地按钮，不能当成附近复活。
- **S57178：u32 actorId + u32 flags + u8 field4。** 当前Zone ordinal456、factory`1410E9BD0`；
  `141151BD5`常数0xDF5A、注册调用`141151BE4`、编号存入`141151BEE`。
  reader thunk`141133260`→`141133270`与S63709共用序列化布局。
- handler`14116D5A0`先`14108C630`清缓存dead mask1，再secondary+120→`140425600`，
  actor虚槽168→自身`1403CFA80`：重置目标/动作，`ReviveMenuUI1002`关闭窗口、恢复原生复活状态。
  flags与末字节在这条UI桥接中未完整解释；本地使用完整alive flags与已有独立字节4。
- `14062ABC0`只更新倒计时/按钮使能，不能误称其自动提交复活。`14062A9D0`检查当前地图复活区域使能Nearby。

r10误读整个注册函数导致MCP服务器截断；导出链接随后过期，保留原截断记录，**不使用截断注册正文作证据**。
r12/r16已在同MCP按准确注册地址补读完整小区间；C9356与S57178各自登记身份也与现有规范RMI映射一致。
本批没有以V15编号、旧布局或UI绕过MCP。

## 当前资料与本地策略

规范资料库`work/runtime/sqlite/impact_client_18_0_1_58.db`，资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
通过已有`ClientResourceCatalog`读取map→scene、`revive_area`第二原字段→`position`原client_key，
坐标为position字段2/3。S002仅有复活区原行`1,11,13`，节点11的XY为466.198/437.207。
任务保存的`Profile.QuestRevivePoint`优先；没有合格同图记录时选当前图首个合格复活节点，是明确本地候选策略。
只在当前已加载场景消费目标，不把另一个地图的记录当成当前坐标。

用户要求的1HP作为本地安全点复活政策，不能称官服算法已确认。普通附近复活不扣费；原地/物品复活有独立资格，
不能借其请求免费在原地复活。活体登录不重置HP或位置；死亡登录在离线恢复处理后、S28745/S4038及场景注册之前准备。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/player-revive.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
