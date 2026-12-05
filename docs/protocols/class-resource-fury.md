# 自身职业资源通知 S8034：多资源分支与斧系怒气

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 消息与消费者

样本：Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址 `0x140000000`。该线格式、ID和客户端消费来自当前样本MCP及同版本官方抓包，不来自V15协议。

当前注册身份为 **Zone:782 / S8034**，factory `0x1410D1B80`，注册call `0x1411561EE`、ID global `0x141F5EF3C`。既有完整注册模拟 `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json` 与下面58条官方消息都确认实际8034；单看注册输入ID不足以排除collision。

| wire body offset | native字段 | 当前消费 |
| --- | --- | --- |
| 0 | u32 ClassMask | 4／0x400／0x1000／0x20000／0x40000／0x80000选择当前职业窗口分支；详见下表 |
| 4 | i32 ResourceValue，保留原dword位 | 各分支分别消费；DragonPower等按signed DWORD转float，斧下游另取signed低16位 |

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

## 当前多资源消费登记（2026-10-19）

同样本根批次经远程`http://192.168.1.9:13336/mcp`预检及完整身份核对，重新读取`0x14041DC20`。原件`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/job-001.json`、`class-resource-consumer.json`及`dragon-power-window-register.json`确认以下分支；具体wire／UI／候选算法边界合并见[本批资源通知记录](../findings/remaining-profession-resource-wire-20261019.md)。

|class mask|当前消息消费|源码编码及边界|
|---|---|---|
|4|AxeTacticWnd event1078；本桥不写scalar缓存|Fury；原axe抓包与下游signed低16证据保留|
|0x400|TachiTacticWnd event1078；本桥不写scalar缓存|Grudge；增长、支付与容量不是本桥所确认|
|0x1000|message+36 signed int→float写自身player+3120，窗口event1078|HolySword；原值与本地资源算法分开|
|0x20000|非负signed value写float+3128；负值仍派窗口event1078及FunctionWnd1004|BloodEnergy；负值不能经unsigned数值解释或伪造为正增长|
|0x40000|signed int→float写player+3132；DragonPowerTacticWnd event1078|DragonPower保留负值DWORD位；±10容量与平衡档是显式本地候选|
|0x80000|signed int→float写player+3136；PlanetaryWnd event1078|Destiny；现有0..12源码输入约束不是这份MCP给出的完整官服规则|

这六个分支共享同一S8034与reader，没有增加actor字段。其它掩码在该函数返回，不能据同一布局泛化为所有21职业。新双枪S49261、撼魂弦S51698、幻龙偶S39648使用各自独立通知，不能挪入此scalar消息。

本次当前源码已含这些资源的公共编码与相应发布接线；源码存在不代表本批构建、部署或实机通过。旧官方58条消息仅覆盖mask4；新分支负值、显示与真实资源消费仍待保留账号和客户端分开验证。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/class-resource-fury.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。

2026-10-19扩充前的完整正文另存[本批preimage](../history/snapshots/20261019/remaining-professions/docs/protocols/class-resource-fury.md)，并未改写旧axe抓包范围或把新候选算法记为当前已确认。
