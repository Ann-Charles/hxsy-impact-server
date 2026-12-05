# 自身职业资源通知 S8034：斧系怒气

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 消息与消费者

样本：Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址 `0x140000000`。该线格式、ID和客户端消费来自当前样本MCP及同版本官方抓包，不来自V15协议。

当前注册身份为 **Zone:782 / S8034**，factory `0x1410D1B80`，注册call `0x1411561EE`、ID global `0x141F5EF3C`。既有完整注册模拟 `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json` 与下面58条官方消息都确认实际8034；单看注册输入ID不足以排除collision。

| wire body offset | native字段 | 当前消费 |
| --- | --- | --- |
| 0 | u32 ClassMask | 4选择AxeTacticWnd；还存在其他职业分支，本次未整体登记 |
| 4 | i32 ResourceValue，保留原dword位 | 斧UI取signed低16位显示怒气；正值乘0.01更新进度条，<=0进度为0 |

body8字节，连u16 message共10字节。例如怒气94：`62 1F 04 00 00 00 5E 00 00 00`。这是自身通知，没有actorID，也不是S53742/S57191的actor属性key消息。

```text
S8034
 → reader141129850：依次读两个dword
 → callback141175120：调用Zone bridge虚槽+688
 → vtable1414C5CF0+688=14041DC20
 → classMask4：AxeTacticWnd event1078，携带message pointer
 → 1409793B0：取message+36 signed低16位
 → 140979450：tooltip Text5811；正值*0.01经140CCFAB0更新进度
```

斧分支只更新职业UI，没有在该桥写入普通Actor/PlayerData属性缓存。UI构造 `0x1409790E0` 初始化值0；本地登入/新lease/death reset及再次显示时的数值通知由服务端状态同步策略生产，不能假定S4038某未知字段就是怒气。

现有当前官方capture `work/captures/20261007/official-initialization-222611-609/game.pcapng`，SHA-256 `7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`，Zone stream2477有58条S8034，全部mask4/10字节。安全分析只导出该消息的packet/frame/mask/value，不导出账号、认证消息或密钥。观察索引 `skill-fury-chain-20261009/fury-official-message-observations.json`，packet-index SHA-256 `ce2abe42db3bed5ce976f013470ece61ea801caa0baf9cb23f5e0a540ab7b777`。

观察有14→8→2→0、19→13→7→1→0和100→94→88…→4→0。它确认本样本常见下降6与饱和0，不单独证明所有职业/效果情况下衰减公式相同。

实现 `CharacterResourcePackets.Fury(int)` 只编码原生消息；数值生产、档位效果及调度见 [当前怒气与候选状态](../history/implementation/combat/skill-fury-chain-20261009.md)。尚未新增实机验收。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/class-resource-fury.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
