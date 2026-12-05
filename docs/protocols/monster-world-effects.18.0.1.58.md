# 当前怪物强制位移与浮空通知

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## S44113强制模式

reader0x1411371B0 → dispatcher0x14116D9C0(mode>=100) → 0x14116C130
→ bridge0x140421F40。强制命令复制 **消息sourceXY为目的地**，heading低位清除
后没有额外targetXY。不可先发终点mode101再发跃击，否则起点被覆盖。

| 偏移（含消息号） | 类型 | 内容 |
| --- | --- | --- |
| 0 | u16 | 44113 |
| 2 | u32 | actor ID |
| 6、8 | u16各 | 目的地XY，1/16单位 |
| 10 | u16 | 强制action模式 |
| 12 | u16 | heading，当前发送0，target bit清除 |
| 14 | u32 | opaque0 |
| 18 | u32 | mode108速度 |
| 22、26 | u32各 | 模型action，0由消费者转-1默认 |
| 30 | u32 | opaque0 |

无额外target时34字节。mode105在0x14042235D使用常量0x1414C6490的125f；
mode108在0x140422461..0x1404224AA调用0x1404733F0，将第二DWORD转float，
使用两项模型action。服务端保留配置速度，105控制持续时间按当前消费者125计算。
101取消运动并设位置；其他101..111消费者存在，复杂组合/模式视觉仍待验证。
证据forced-asm-v1等；普通移动桥不作为强制模式证据。

## S47983浮空

注册0x141154EC0：r8d=0xBB6F，word0x141F5EDF4；reader0x141134390读4DWORD和1WORD。
wrapper0x141134374、vtable0x14157D8E8、dispatcher0x1411720C0
→ bridge0x14041FFF0 → 0x1403EE4D0 → motion0x140476A50 / float state0x14047B280。
桥0x14042002D..0x140420045确认height、remaining、total按float传入；total0复位。

| 偏移 | 类型 | 内容 |
| --- | --- | --- |
| 0 | u16 | 47983 |
| 2 | u32 | actor ID |
| 6 | f32 | 起始高度，当前发送0 |
| 10 | f32 | 剩余秒数 |
| 14 | f32 | 总时长秒数 |
| 18 | u16 | accumulation模式，当前发送0 |

总长20字节。WorldEffectPackets按事件时间扣发送延迟，终止时剩余/总时长为0。
证据float-real-v2、float-native-v1、float-native-v2；非S34132（该候选为施法条）。
V15 NotifyFloatMovement不作为当前消息号/布局依据。

宏参数、提交及验证见[通用接入记录](../history/implementation/scene/monster-displacement-effects-20261011.md)。

同日地图碰撞补齐后，S44113仍复用本协议：发送的是通用线段检查后的墙前位置，与场景权威位置一致；同帧不先发终点Stop。资料和候选边界见[当前地图碰撞接入](../history/implementation/scene/scene-collision-adaptation-20261011.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/monster-world-effects.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
