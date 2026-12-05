# 场景脚本文字与生物动作通知（Impact18.0.1.58）

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/quests.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 消息与消费者

2026-10-10补充任务过场消息：Zone730/S21882 reader `0x14112AC00`读取u32 context、
u32 duration、u16 type、u32 count及count组(u32 textId,u32 seconds)；
Zone741/S8155 reader `0x141137EB0`读取string16 file、u16 type、u8 flag。
本地候选使用context0/type0/黑屏总时长`2+sum(seconds+2)`，过场type1/flag0；
宽度来自当前客户端，业务参数来自独立V15参考。隔离后继链TCP通过，完整3236仍被45132系统子效果挡住，
画面表现未验。工厂/handler、样本及原件见[任务事件记录](../history/implementation/quests/quest-scene-event-acceptance-20261010.md)。

game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。当前13336 MCP实际模块/哈希核对后读取factory、vtable reader、handler及UI桥；证据目录 `work/exports/18.0.1.58_21b311448cd9/quest-tool-implementation-20261010/`。下表为消息ID之后的body，little-endian；string16复用当前原生字符串codec。

| 身份 | 当前证据VA | body读取顺序 | 本地发送子集 |
| --- | --- | --- | --- |
| Zone ordinal600 / S25526 | factory `0x1410EABD0`；reader `0x14113BC10`；handler `0x14116FDE0`；桥 `0x140412C50` | u16 object32、string object40、u16 object72、u32 object76；index正值另读参数vector | kind8、当前资料纯文字、field72=0、textIndex=0，无vector；UI桥普通event377 |
| Zone ordinal620 / S25361 | factory `0x1410E61D0`；reader `0x14112A4B0`；handler `0x141170D00`；桥 `0x140410300` | u32 actorId/object32、u16 actionId/object36 | 合格生物actor与当前脚本动作ID；原生桥按生物类型路由动作，201..203另有特殊分支 |
| Zone ordinal419 / S41006 | factory `0x1410EA5B0`；reader `0x14113B9A0`；handler `0x14116C1C0` | u32 actorId/object32、u8 object88、string object40、u32 object120、u32 bufferLength/object72、该长度bytes、u32 textIndex/object92；index正值另读参数vector | actorId、候选type9、纯台词、field120=0、bufferLength=0、textIndex=0 |

已确认当前读取顺序、字段宽度和生物动作桥；object72/object120等未知业务语义保留原偏移名称。2026-10-11续研确认S41006 handler经运行时接口进入`140445250`，含按actor取名的玩家分类0通路，见[普通聊天协议](chat-messages.18.0.1.58.md)；type9仍来自V15 MonsterSay调用的候选语义，不把V15 type或消息编号当当前证据。S25526其他kind、field72非零、索引格式参数、S41006附件buffer及索引文本不在本地发送子集。

`SceneScriptPackets`负责编码；任务工具提交后发送合格ScreenMessage，场景共享生成器journal驱动MonsterAction/MonsterSay，AOI实体注册后按每视图游标发送。当前3235 TCP验证动作828/台词包对应醒来工人的真实actor；画面、动画与屏幕文字实机待验。算法、样本哈希及使用事务见[统一接入记录](../history/implementation/quests/quest-tool-integration-20261010.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/scene-script-notifications.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
