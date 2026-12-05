# 当前自身技能登记 S41655、等级更新 S61419 与替换 S49406

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/progression.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 已确认：当前注册、宽度与消费者

Zone ordinal437 / wire41655；工厂 `0x1410DCC80`（RVA `0x10DCC80`）。
注册入口 `0x14114B8A0`，注册调用 `0x1411517CF`，ID写入 `0x1411517D9`，
ID全局 `0x141F5EA9C`；描述器 vtable `0x14158BAB0` / ctor `0x14109F860`。
冻结注册表 `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json` SHA-256
`ddca9bbb72e143d8ae63eebdca81b0bf5c079d0629889d1a9d5374aa97b27c40`。

包 vtable `0x141572F58`；reader thunk `0x14113331C` → `0x141133330`，
writer thunk `0x14115EFB4` → `0x14115EFD0`。字段按下表顺序序列化，小端；
消息ID另占2字节，完整包12字节。对象+38的内存对齐空洞不进入网络。

| 消息体偏移 | 对象偏移 | 宽度 | 名称 | 证据范围 |
| --- | --- | --- | --- | --- |
| 0 | 32 | u16 | LearnedKey | 自身已学技能表的键 |
| 2 | 34 | u16 | DefinitionId | C_Spell定义查找、UI刷新所用ID |
| 4 | 36 | u16 | RawValue | 自身技能值表写入的原始WORD；完整推进语义未确认 |
| 6 | 40 | u32 | Field40 | reader确认宽度；当前登记消费者未读取，语义未知 |

callback `0x14116E140` 使用 `xmmword_141F5E000` 低qword的 bridge slot136。
`0x140314FB0` 创建该 bridge，ctor `0x140435530` 装入 vtable `0x1414C69C0`，
slot136地址 `0x1414C6A48` 指向消费者 `0x140435950`。
消费者取得自身 SelfData，按对象+32查找/插入 SelfData+3768，
按对象+34查询技能资料，按对象+36写入 SelfData+3808。
随后刷新 `SkillMainWnd`、`SkillNormalWnd`、`SkillHeroWnd`、`FunctionMenu` 等窗口。
此包无actor字段，只发给所属角色连接；不能向观察者广播以代替自身登记。

2026-10-17重新读取`140435950`纠正专精旧用法：登记键已经存在时只写等级值，不改变原已学映射。不能用再次S41655把已有基础技能替换为变种；DefinitionId参与查表与UI通知，不等于覆盖已有键的定义绑定。

MCP原始记录：`work/exports/18.0.1.58_21b311448cd9/level-skill-grant-20261011/`，
其中 `skill-notification-a.json` 保存消费者；`work/logs/20261011/level-skill-ida-read*.log`
保存读取日志。以上地址仅适用此哈希，均由规定的MCP读取。

## 2026-10-11：已学技能基础等级批量更新

MCP13336本轮再次核对相同game.bin、SHA-256与ImageBase。
Zone ordinal738 / wire61419，工厂 `0x1410F6590` / RVA `0x10F6590`，
注册调用 `0x14115587A`、ID写入 `0x141155884`、ID全局 `0x141F5EAD8`，
描述器vtable `0x14158CD80` / ctor `0x1410A38B0`。这是与S41655不同的当前注册项。
序列化接口vtable `0x141573B60`，decode thunk `0x14114321C` → `0x141143230`。
reader先读一个u16计数，再逐对读 `u16 learnedKey + u16 rawValue`，分别放入对象+32/+56的两个WORD向量；
客户端按有符号正计数循环，因此服务端限制非空计数不超过32767。线上是交错键/值，不是两个分离数组。

callback `0x14116ECD0` → `xmmword_141F5E000`低qword的bridge slot168，
vtable `0x1414C69C0`、slot地址 `0x1414C6A68` → consumer `0x140439570`。
consumer通过 `0x1403E2310` 取得当前自身资料，匹配SelfData+3808已有键，只更新对应WORD值，
最后发送SkillMainWnd刷新1004；没有S41655中新技能提示/声音调用。
因此新技能先S41655登记，已学技能等级变化只发一包S61419，不向观察者广播。
当前技能面板 `0x140C95C50` 与公式入口 `0x1407E14F0` 均读取这份登记值及独立附加等级。
本轮没有修改附加等级、伤害公式或原始字段语义，也不新增一套战斗等级来源。

原始MCP证据 `work/exports/18.0.1.58_21b311448cd9/skill-base-level-20261011/`。
`skill-values-decode-body.json`、`skill-value-consumer.json`、`skill-values-callbacks.json`
及`identity.json`保存原始输出。部分reader/writer文件名是定位时名称；以本节最终调用链为准。
验证新增2/4/100级基础值、已有技能整批同步、GM降级与施法门槛隔离，
角色4级的已学主武技能与当前公式键均为4，公共功能登记仍为1。
真实TCP二级成长施法验证公式键随角色等级变化，额外修正的WORD/有符号选行算法保持既有测试契约。

## S49406：真正的已学技能替换

Zone811，factory`1410EE720`，注册call`141156829`/ID写回`141156833`，global`141F5EAA0`；reader`14113E408`→`14113E420`顺序读五个WORD：`u16 oldLearnedKey + u16 newLearnedKey + u16 oldDefinitionId + u16 newDefinitionId + u16 rawValue`，body10字节，含ID12字节。

callback`14116E170`→实际`xmmword141F5E000.low`桥`1414C69C0+144`→`140439090`。消费者校验两个定义，移除旧登记、安装新登记/值，并向FunctionWnd发1126（旧/新定义）以更新快捷栏。服务端当前专精按原技能ID/变种ID同时替换两组身份；旧技能资格同步撤销，切回恢复原技能，跨专精分段从旧变种直接替换新变种。raw0只用于明确撤销后保持不可施法，不把零当已习得。

原件`work/exports/weapon-expert-presentation-20261017/true-swap-native.json`、`self-attributes-native.json`、`swap-codec-native.json`及`swap-reader-native.json`。旧记录中“S41655保留原键替换定义”的结论保留在历史，当前实现已改用S49406；最小模型与实机边界见[修复记录](../history/implementation/combat/weapon-expert-presentation-fix-20261017.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/player-skill-registration.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；2026-10-17修复已重新执行MCP读取和故障最小复现，[五服务已部署并Ready](../history/deployments/weapon-expert-presentation-20261017.md)，尚未实机验收。
