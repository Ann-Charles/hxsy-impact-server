# 目标选择报告

日期：2026-10-08。范围：Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`。
SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
基址 `0x140000000`；以下地址均为该样本 VA。

## 已确认：C18447

开始分析前 `uv run --frozen task ida:check` 通过。项目 MCP 客户端通过指定的
`http://127.0.0.1:13336/mcp` 核实输入哈希并读取代码；内置工具误连13337的调用失败，未据它分析其他样本。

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
定目标技能C59811及服务器技能/HP链见[战斗计算边界](../../../implementation/combat/combat-client-server-authority.md)。

## 实现与边界

`TargetSelectionRequests.Parse(PacketReader/byte[])` 严格读取u32并检查EOF，
返回 `TargetSelectionReport(TargetActorId)`；`ClearsSelection`仅表示字段为0。
合成 `TargetSelectionProtocolTests.Run` 覆盖固定字节、两个入口、负数域位模式、0清除、正编号及截断/多余字节。
Zone已接入解析与私有日志记录，保持无独立回复。
统一检查通过，含26组C#测试，记录 `work/tmp/scene-target-check.log`；
合成TCP在入场后连续上报选择/清除，再完成移动、背包和重进验证。
这些结果不表示已经能攻击或结算伤害。

原始MCP结果：`work/exports/18.0.1.58_21b311448cd9/attack-readonly-18447-*`。
其中 `specific-vtables`、`sender-body`、`selection-callers`、`set-selection` 为上述选择链依据；
`u32-body-writer`中的候选 `0x14036B650` 实为组件析构路径，排除为body写器，不作为格式证据。
普通技能登记与职业映射、攻击请求拒绝时的状态清理、最小伤害回包仍须分别核实。
