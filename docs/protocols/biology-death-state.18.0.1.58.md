# 生物死亡状态通知

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 消息与消费者

Impact 18.0.1.58 `game.bin`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。
当前死亡表现复用已确认的 S63709，不新增消息编号。本文地址均为这个样本 VA。

| Body偏移 | 线格式 | 当前消费 |
| --- | --- | --- |
| 0 | u32 | 已注册生物 actor ID；本地生物使用有符号负ID |
| 4 | u32 | 替换完整运行 ActorFlags；mask1 的0→1触发死亡动作 |
| 8 | byte | 网络缓存的独立不透明字段；本地生物沿用出生政策0 |

含消息号共11字节。reader `0x141133270` 的既有证据见
[输入标志](../history/implementation/combat/control-input-gate.md)，新的生物消费链经13336 MCP确认：

```text
handler 14116D470
  -> negative actor cache 14107C380: flags -> cache+112, byte -> cache+52
  -> primary bridge 14040CD40: find existing actor, virtual+144
  -> Biology 14045D8C0 -> base 1403EC350
  -> manager virtual+48 = 140471E20
       old/new flags mask1 differs and new mask1 is set
       manager byte304 |= 4; clear pending native actions
       manager virtual+208 = 140518090 -> action201 or202
       model 140457C30(action); register action mask2048
```

mask1 属于运行 ActorFlags，manager 的 byte304 mask4 属于内部表现状态；两者不能混用。
死亡动作由当前模型的原生 selector 选择，服务端不硬编码动作201，也不把普通攻击 S219 的
结果mask4当作死亡命令。`0x1403ECF60` 在HP key0仅加值并把负数钳到0，没有进入上述死亡分支。

`BiologyDeathPackets.Died` 对当前本地flags0生物添加mask1；参数允许保留其他已知原flags。
未来增加生物运行flags生产者时，应将其完整当前值传入，不可用此消息覆盖已有状态。

发送次序是实际HP／命中结果、必要的最终坐标Stop、死亡flags，之后才是 S34024。
S34024 `0x1404070D0 -> 0x1403F2230` 还会进入生物state3和原生淡出清理。
现有视野的已资格尸体保留到共享生命周期清理；迟到视野在首次死亡通知之后保留原有500ms死亡窗口。
该迟到补发窗口是本地表现适配，不更改生成器释放、共享注销或Boss保留的业务时钟。
新视野不注册已经死亡的生物，活动关闭和普通AOI离场不发死亡状态。

实现与验证见[怪物死亡表现B28](../history/implementation/scene/monster-death-presentation-b28-20261009.md)。
当前协议、发送顺序与状态门控已确认／接入；真实客户端动作与淡出效果待复测。

玩家自身还需要独立死亡业务/UI通知S22629，见[玩家死亡状态](player-death-state.18.0.1.58.md)；
本页怪物尸体窗口与移除不能用于玩家。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/biology-death-state.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
