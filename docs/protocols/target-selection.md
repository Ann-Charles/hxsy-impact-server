# 目标选择报告

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 已确认：C18447

开始分析前 `uv run --frozen task ida:check` 通过。项目 MCP 客户端通过指定的
`历史MCP端点127.0.0.1:13336` 核实输入哈希并读取代码；内置工具误连13337的调用失败，未据它分析其他样本。

| Body字段 | 线格式 | 语义 |
| --- | --- | --- |
| TargetActorId | u32 LE | 选中的实例编号；0表示清除选择 |

Body固定4字节，含消息号共6字节。负数域生物实例按原始u32位模式传输，不能缩为u16或拒绝最高位。

- Zone注册调用 `0x14114CEC3`，编号写入 `0x14174C284@0x14114CECD`；当前完整注册模拟得到18447。
- 消息factory为 `0x1410C9D00`。serializer `0x1403985A0` 写消息号，再分派body序列化。
- sender `0x1403AE8B0(int target)` 将参数写入消息对象DWORD+8，再通过 `0x14107EB40` 发送。
- `0x140317410` 先查目标对象、更新控制器+112的选择编号，再发 `TargetInfoWnd` event36，
  经 `0x1403E4DA0` 更新本地选择，最后调用sender报告目标。
- `0x140315770`、`0x140315860` 清除本地目标后调用sender(0)。

所查选择/清除路径不设置等待动作回复的锁。本地按报告解析与记录，不新增独立ACK，
也不发送S1978。不能把C18447当作攻击、伤害或施法成功。

官服 `official-initialization-222611-609` Zone2477 中有18条：7条清除、11条选择负数域实例。
同流16条C59811的目标均等于最近一次C18447报告的目标；该比较只保存计数，不公开原实例编号。
PCAP SHA-256：`7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`。
定目标技能C59811及服务器技能/HP链见[战斗计算边界](../history/implementation/combat/combat-client-server-authority.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/target-selection.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
