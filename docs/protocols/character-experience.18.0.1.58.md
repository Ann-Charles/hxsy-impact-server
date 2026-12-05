# 当前玩家经验与等级同步

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/progression.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 已确认：S19201绝对经验属性

Zone ordinal759，factory `0x1410F2370` / RVA `0x010F2370`。
ID getter `0x14114A9C8`读`word_141F5E9A8`，注册call/store
`0x141155CFD/0x141155D07`的base `0x4B01`结合完整注册顺序得到实际ID19201。
不可把ordinal759当消息号。

| 正文偏移 | 类型 | 含义 |
| --- | --- | --- |
| 0 | u32le | 场景actor ID |
| 4 | u16le | 属性key，本模块仅确认并使用1048 |
| 6 | u64le | 当前等级的绝对余经验 |

正文14字节，包含U16消息ID共16字节。reader thunk `0x14113FBAC`跳
`0x14113FBC0`，分别调用u32/u16/u64 reader。
callback `0x14116C780`将key<3000传至primary slot608；桥`0x140416780`
经actor数据槽360调用`0x1403F2200`，key1048完整写PlayerData+144。
自身actor更新触发UI事件234，按等级低byte+1查C_Level。
正常非零SurvivalGhost模式使用LevelRecord+8（当前原列2）；另一模式+200尚未映射。

S4038初次/重登状态对象+240是同一QWORD，初始化`0x1403C3970`写至PlayerData+144。
会话编码从`CharacterInitialProfile.Experience`拆低/高DWORD，不增加或改变相邻槽。

## 已确认：S9190原生升级表现

Zone ordinal435（从0计），factory `0x1410DEF10` / RVA `0x010DEF10`。
ID getter `0x1411478F8 → 0x141147920`读取`word_141F5E9B4`；注册call/store
`0x141151761/0x14115176B`基值`0x23E6`，完整992项注册顺序模拟无碰撞，实际ID9190。
reader thunk `0x14113430C → 0x141134320`读取以下15字节正文（含ID共17字节）：

| 正文偏移 | 对象偏移 | 类型 | 当前消费者含义 |
| --- | --- | --- | --- |
| 0 | +32 | u32le | actor ID |
| 4 | +36 | u8 | 普通升级使用0；其他模式不在本次范围 |
| 5 | +38 | u16le | 绝对新等级；消费者按signed16读，因此编码拒绝超过32767 |
| 7 | +40 | i32le | 绝对当前HP；编码拒绝超过int.MaxValue |
| 11 | +44 | u32le | 仅布局确认；本次普通消费者未读取，发送0，语义待验证 |

callback `0x14116D060 → primary+624 → 0x14040DC70`在mode0先保存旧等级，再通过
actor虚槽368/key1设置绝对等级。新旧不同才通过虚槽128创建`s90351`光效，并调用
`0x14054C330(...,210) → 0x140431B10`从`sound\\`资源路径播放声音；自身同时触发多个UI升级事件556。
随后callback把+40转float，经primary+616桥`0x140415A50`和actor槽352/key0写入当前HP。
槽352 `0x1403F2090`默认分支roundf后调用绝对setter `0x1403F1E90`，key0对应actor.data+8。
所以+40是**当前HP，不能称最大HP，也不能再加一次升级HP delta**；最大HP仍由S8825更新。

完整当前MCP原件位于`work/exports/impact58_21b311448cd9/level-up-presentation-20261010/`，
identity断言包含上述game.bin全hash/base；`notification.json`、`id-reader.json`、`register.json`、
`simulation.json`、`hp.json`分别覆盖消费者、布局、注册器、碰撞模拟及HP绝对setter。
客户端实际显示与声音仍待实机；本次没有用V15编号或旧版资源填补当前消息。

## 已确认：S53742等级增量与发布顺序

S53742线格式复用[HUD属性delta](../history/implementation/combat/self-hud-refresh.md)，正文
actor u32、key u16、delta i32。当前handler `0x1403ECF60`对默认整数key1
累加PlayerData+12的等级；key0是HP delta。该证据只确认客户端消费者，不代表官服升级算法。

该整数增量消费者不会触发升级光效或声音。若先发key1 delta，再发S9190，S9190的新旧等级
比较相等，表现被跳过。2026-10-10修正`CharacterExperiencePackets.CommittedTransition`及公共
`PlayerProgressPublisher`：成功升级只发布S9190（等级/当前HP绝对值）→本人S8825派生/面板比例
→本人S19201绝对余经验；纯codec helper只含S8825，不扩展比例通知。未升级只需经验包。
不再在这次本人升级前后附加S53742等级或HP delta。新视图从S4038恢复，禁止重放S9190。
本人派生及经验包不能发给观察者；本次没有扩展观察者的升级表现广播。

在线成长由Game一次规划并接纳经验、等级、点数及永久属性变化；涉及Map战斗属性走共同完成，再进入Archive异步固定保存前缀。不在scene gate内等待数据库事务，不以旧ZoneSession同步提交入口指导五服务实现。

## 获取文字与百分比

S19201继续表示本级绝对余经验。获得量另走已有S23855/category12，从当次角色/专精/任务奖励明细发布：基础点数、加成点数、总/服务器/属性加成百分比及实际入账；没有新增RMI字段。总加成是阶段乘算后的比例，不能把各百分比相加；现有逐阶段取整与上限截断明确显示，0实际入账不发送获得文字。编码示例、旧总额兼容边界与本次7例定向检查见[通知实现记录](../history/implementation/character/experience-notification-percent-20261018.md)。此处只复用既有通道证据，不新增客户端算法结论；完整业务发送时序及图形显示待验。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/character-experience.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
