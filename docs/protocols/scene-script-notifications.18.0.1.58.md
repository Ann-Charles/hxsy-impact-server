# 场景脚本文字与生物动作通知（Impact18.0.1.58）

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/quests.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 消息与消费者

任务过场Zone730/S21882 reader `0x14112AC00`读取u32 context、u32 duration、u16 type、u32 count及count组(u32 textId,u32 seconds)；Zone741/S8155 reader `0x141137EB0`读取string16 file、u16 type、u8 flag。本地黑屏候选context0/type0/总时长`2+sum(seconds+2)`，普通过场type1/flag0、事件过场type4/flag0；宽度来自当前客户端，业务参数来自独立V15参考。早期隔离TCP及原失败见[任务事件记录](../history/implementation/quests/quest-scene-event-acceptance-20261010.md)；该历史记录不替当前版本宣布整条任务或画面通过。

game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。当前13336 MCP实际模块/哈希核对后读取factory、vtable reader、handler及UI桥；证据目录 `work/exports/18.0.1.58_21b311448cd9/quest-tool-implementation-20261010/`。下表为消息ID之后的body，little-endian；string16复用当前原生字符串codec。

| 身份 | 当前证据VA | body读取顺序 | 本地发送子集 |
| --- | --- | --- | --- |
| Zone ordinal600 / S25526 | factory `0x1410EABD0`；reader `0x14113BC10`；handler `0x14116FDE0`；桥 `0x140412C50` | u16 object32、string object40、u16 object72、u32 object76；index正值另读参数vector | kind8、当前资料纯文字、field72=0、textIndex=0，无vector；UI桥普通event377 |
| Zone ordinal620 / S25361 | factory `0x1410E61D0`；reader `0x14112A4B0`；handler `0x141170D00`；桥 `0x140410300` | u32 actorId/object32、u16 actionId/object36 | 合格生物actor与当前脚本动作ID；原生桥按生物类型路由动作，201..203另有特殊分支 |
| Zone ordinal419 / S41006 | factory `0x1410EA5B0`；reader `0x14113B9A0`；handler `0x14116C1C0` | u32 actorId/object32、u8 object88、string object40、u32 object120、u32 bufferLength/object72、该长度bytes、u32 textIndex/object92；index正值另读参数vector | actorId、候选type9、纯台词、field120=0、bufferLength=0、textIndex=0 |

已确认当前读取顺序、字段宽度和生物动作桥；object72/object120等未知业务语义保留原偏移名称。2026-10-11续研确认S41006 handler经运行时接口进入`140445250`，含按actor取名的玩家分类0通路，见[普通聊天协议](chat-messages.18.0.1.58.md)；type9仍来自V15 MonsterSay调用的候选语义，不把V15 type或消息编号当当前证据。S25526其他kind、field72非零、索引格式参数、S41006附件buffer及索引文本不在本地发送子集。

`SceneScriptPackets`负责编码；任务工具提交后发送合格ScreenMessage，场景共享生成器journal驱动MonsterAction/MonsterSay，AOI实体注册后按每视图游标发送。当前3235 TCP验证动作828/台词包对应醒来工人的真实actor；画面、动画与屏幕文字实机待验。算法、样本哈希及使用事务见[统一接入记录](../history/implementation/quests/quest-tool-integration-20261010.md)。

## 副本视听与出生呈现

2026-10-17在当前13336 MCP重新核对实际模块与完整game.bin哈希，独立原件在`work/exports/quest-dungeon-events-20261017/`。当前C表不当完整服务端定义，以下布局确认和业务枚举候选分开。

| 身份 | 当前证据VA | body读取/消费 | 本地发送子集 |
| --- | --- | --- | --- |
| Zone736 / S17802 | factory `0x1410EAAB0`；secondary reader thunk `0x1408DA3C8` → `0x1408DA3E0`；handler `0x141173E90`；场景接口+176 → `0x1404256C0` | 3个DWORD写object+32/+36/+40，消费者末项秒数乘1000 | 当前事件原kind/param/seconds；kind的画面含义仍为候选 |
| Zone741 / S8155 | reader `0x141137EB0`，本批handler原件`impact-cutscene-handler.json` | string16、u16、u8 | 当前资源电影名，普通type1/事件type4，flag0；type4业务来自V15 Mission55E060→Zone91F750 |
| S39132 | 沿既有GM呈现同codec；reader `0x141138050`，consumer `0x140412830` | string16、3 DWORD、2 BYTE、DWORD | 文件stem、三个0、loop BYTE、0、原事件token；不挪用GM临时token |
| S18972 | 复用已确认演员附加呈现codec | 原演员ID、效果ID和attachment参数 | 布置原17/18经V15 Zone8234B0..8235C4映射为出生呈现候选，按每次AOI出生发送；不当Buff/人口条件 |

GiveBuff/电影等31选择器由Map展开到当轮实际玩家，13只发准确发起者。ShowMessage17复用S25526 kind8；19用当前S23855普通文字频道候选，未确认完整倒数原生样式。屏幕47、55/56音效循环控制及type4资源实际播放仍待实机，不能由宽度或收到包推定成功。

1077屏幕字kind12及1078演员喊话候选复用公共世界journal。节点世界动作接受后发布，玩家来源的电影/文字在原共同完成后发布；重放Confirm不重复。生物之间的援军普通攻击沿当前S219演员字段发给认识双方的观察者；权威HP仍由原场景同步，不把飘字再算一次伤害。

## 出生动作与1001引用修正

当前S25361桥`0x140410300`按actor身份查目标，读取object+36的u16动作；201..203路由`0x140471280`，其它生物动作路由`0x14045F120`。本批当前消费者原件位于`work/exports/quest-dungeon-chain-20261017/impact-action.json`。这支持动作发送方式，不证明场景字段由客户端读取或官服出生策略。

此前将场景生物原28/29与1001/203当NPC交互钩子的映射已撤销。原值与历史参考的motion vector/mode布局支持出生动作候选，当前模型动作表验证普通动作；201..203使用当前特殊消费者。只接单动作模式1，在每次AOI真实出生后发送；多动作/未知模式保留诊断，不据数字相同借用对白/事件。字段仍保持原序号与未确认状态，无字典/SQL确认升级。组件资格与编码通过不代表真实姿态画面通过，详见[本批正常链记录](../history/implementation/quests/quest-dungeon-normal-chain-20261017.md)。

## 当前电影完成登记与回报

2026-10-18独立当前Impact远程MCP确认了两个消息，适用本页完整样本哈希。Zone851/S37838正文只有u16 opaque token：factory `1410CEAA0`，reader `14108F750`，dispatch `141175D80` 经真实接口+1904进入 `140410610` → `1403BEBC0`，写本人player+1668并armed+1670。Zone307/C30079正文同样只有u16：factory `1410CB770`，sender `1403AFF70`，共享writer `140385354`。`140325810`主更新先推进电影，随后 `1403C2F60` 在mode1不再playing时发送原token并清槽；自然结束、Stop或skip均可能满足，token0不回报。它不是任意客户端事件ID入口。

S8155实际消费者 `140411320`（构造器 `140404360` 的表 `1414C4BD0` +1664）将普通含New的文件送入 `1412A00F0` mode1；`1412A1A30`到原资源TimeLength后Stop。规范S609/601原值先播放Newcutscene_609_01，再登记13/0/613；704第二片登记661。该服务端宏族以当前原值和原生回报作本地映射，sourceMode73保持诊断，不当普通延时递归执行callback，也不把13受众当作从这两个无actor字段的消息读取出的字段。

公共实现先共同完成电影步骤并发布S8155，再共同完成登记步骤、持久保存pending来源并发布S37838。原生回报按准确owner、scene/lease/incarnation、routeGeneration及原登记来源单次消费，不能由裸token创建事件根。重登同Map只恢复未完电影和原token；旧Map退休/真实跨Map撤回，重复Open不会重置已消费来源。线格式、当前48/46秒原资源、候选策略、显式单列DDL及组件/部署/实机边界见[实施与证据](../history/implementation/quests/scene-client-trigger-completion-20261018.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[20261016整理前记录](../history/snapshots/20261016/protocols/scene-script-notifications.18.0.1.58.md)、[本批改写前快照](../history/snapshots/20261017/quest-dungeon-public-events/scene-script-notifications.18.0.1.58.md)。本批当前MCP链路、V15独立业务与失败原件、实际最小复现和未运行更新边界见[副本公共事件记录](../history/implementation/quests/quest-dungeon-public-events-20261017.md)，没有实机画面或完整通关验收。
