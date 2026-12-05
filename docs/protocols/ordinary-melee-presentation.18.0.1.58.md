# 当前普通攻击表现：S219 与权威 HP

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## S219正文与当前消费

当前reader `0x141136600`，动作注册和消费者依据见[当前动作登记](../history/implementation/scene/kfm-action-registry-b18-20261009.md)。

| 正文偏移 | 类型 | 语义 |
| --- | --- | --- |
| 0 | u32 | source actor |
| 4 | u32 | target actor |
| 8 | i32 | 表现amount，不能作为第二次权威HP提交 |
| 12 | u16 | 结果flags；Hit1/Critical3/Miss8为已限定候选子集 |
| 14 | u16 | 显式正signed16动作，FFFF为直接结果 |
| 16 | u16 | Field48，不透明，当前候选0 |

正文18字节，含ID共20字节。动作必须属于当前模型真实登记及Motion切片，不能拿KF sequence index替代。显式动作与动态默认家族门控分开，live加载/特殊状态仍可能拒绝或替换。

起手由`0x1404736B0`消费，正常结束虚+16不显示amount；直接结果FFFF进入`0x1404DD950`。S219不修改HP，实际生命另用S53742的final-minus-sent差量；当前未资格结果位不从旧V15死亡位推定含义。

Map按真实切片/短提交形成有序表现，Gateway按可信观察者与因果前缀发布；起手不是HP提交，保存SQL不再是每次cut的前置。新观察者不重播旧事件，落后/截断只恢复准确当前状态，不能重复伤害。旧100ms/500ms本地调度、SQLite成功后journal和仅自身target广播属于早期记录，不作为五服务时钟或多人范围规范。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/ordinary-melee-presentation.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
