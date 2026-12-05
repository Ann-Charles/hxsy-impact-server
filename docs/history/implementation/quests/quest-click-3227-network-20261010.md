# 任务3227点击无响应：当前网络入口与普通子集接入

日期：2026-10-10，Asia/Shanghai。用户在本聊天提供“Lv1.守备员的第一步”截图并反馈点击无效。本轮修复该任务的服务端入口与普通接取/交付链，实机结果单独登记。

## 实际故障与当前证据

当前线格式及运行资格汇总在[任务协议](../../snapshots/20261016/protocols/quests.18.0.1.58.md)。

在用服务日志 `work/logs/20261010/local-server-105439-970.out.log` 的12:21点击序列包含 `C27827 actor0`、`C59378` 与重复关闭窗口消息。
旧服务把59378归档为未知消息；NPC actor0按真实实体查找失败后回复关闭对白，可能与新任务窗口竞争。原实现仅有业务API，缺少运行请求分派。
`work/captures/20261010/local-server/9/*-zone-59378.bin` 最后四条载荷均为 `F2 E7 09 00 9B 0C 00 00 FF FF FF FF`：正文是 **window9、mission3227、argumentFFFFFFFF**，不是最终接取确认。

当前 `game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；C_Mission SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
先执行默认 `ida:check`，13336 MCP survey重新确认模块game.bin/基址140000000/完整输入哈希，未改数据库。当前请求/回复线格式沿用[原有当前证据](quest-system-clues-20261008.md)，本轮补读 `0x14038CE80`、`0x14040A670` 及请求发送引用；结果cursor.done=true。
原件统一在 `work/exports/18.0.1.58_21b311448cd9/quest-click-fix-20261010/`。

## V15参考与当前资料映射

- 已有Zone样本 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`、基址400000、`DoOperation 0xBA5E40 case9`：设置任务操作1，目标0，并回复任务窗口state1/context0。这里只借用“远程任务卡打开”的控制流，不采用V15旧线格式或16位截断。
- 本轮13339先 `ida:check -- --port 13339`；MCP确认MissionServer输入 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` 及基址400000，见identity原件。
- `MC_IfCheckCreateLevelUp 0x551F00` 解析建角升级标志到Mission+176；`MC_AcceptSetRevive 0x551BA0` 将两个参数变成 `ReviveArea map node` 命令。均完整读到cursor.done=true。评价与当前普通建角资格采用下述明确本地策略，不据此声称当前官服所有分支相同。
- 当前3227条件 `If_CharLevel 1 1`、`If_CheckCreateLevelUp 0`；动作 `AcceptSetRevive 2 11`；目标无参数NPCTalk、交付NPC10219；奖励经验109、coin1金币10。
- 当前规范资料库C_Map解析map2→S002；S002 `position` 原始key11为XY466.198/437.207，`revive_area`原行 `(1,11,13)` 的第二字段引用该节点。验证节点存在且被该图复活区域引用；不将场景key、NPC模板、网络actor身份混用。

## 已实现

`QuestPackets` 严格读取59378的10字节正文，编码14457任务窗口及13039 kind0原始任务key；只有当前已映射kind0范围1..65535，不截断其他ID。窗口9与持久化状态分开。
`QuestSessionServices` 从当前Catalog预建交付NPC关联；Program/LocalServer将它传入ZoneSession。`ZoneSession.Quests.cs` 负责：

1. 任务卡window9检查活角色、已知任务/完整宏后端和接取条件，回复state1/context0并保存服务器窗口能力，不提前接取。
2. 客户端window1仅能消费刚发出的同任务窗口。复用已持operationGate的progress core，在scene gate内捕获实际Fury活动属性，用同一SQLite事务执行接取与复活点保存，再发kind0状态3。
3. 当前合格NPC交互重新验证lease/AOI/type3/HP/距离，生成唯一对话事件；匹配NPCTalk目标进入4，打开NPC任务窗口state2。没有任务候选时保留原NPC对白/商店行为。
4. 客户端window2要求同一窗口及仍有效的附近NPC。完整奖励、任务完成和清理同事务提交；纯Profile校验在提交前执行。完成后发窗口4、任务进度1、实际金币/经验/库存变更，传输异常不重跑奖励。
5. 非零NPC交互撤销旧任务窗口；actor0只是当前客户端任务卡点击链中的结束NPC上下文，不向它发会竞争新窗口的关闭回复，也不制造NPC事实。窗口仍只能由同会话使用。
6. 入场ready后按本角色已有任务发kind0增量恢复状态；没有构造未知S18443集合。

`NativeQuestStore` 增加只读 `PreviewAcceptance/Get/GetAll`，不运行奖励；当前工厂显式使用本地普通创建模式false。低层未提供模式仍预检拒绝；高级/直升建角尚不支持，不能从当前Level猜测曾经的建角方式。
`RegisterRevivePoint` 验证当前图与节点，将 `QuestRevivePoint` 保存于ProfileJSON，同接取事务回滚。成长负责人加入可空类型属性，保证旧Profile默认null及通用重写保留；没有新增共享迁移或客户端猜测property键。**本轮只实现设置复活目标，死亡/复活运行消费不在本批完成口径内。**

## 定向验证与边界

新增 `NativeQuestSessionTests` 在隔离 `quest-session-tests-<GUID>` 业务库和loopback TCP/真实codec上验证当前3227；只读规范任务/物品/成长资料，NPC放置为明确测试夹具，不是假实机。
先验证未开窗接取拒绝，再复现实际window9载荷与前后actor0；打开state1不写任务，确认接取写状态3和复活点2/11。未授权actor不能完成目标；真实近处NPC事件进入4/state2；交付后状态1、经验109、金币10及复活点同时保存。重复确认拒绝，重登恢复已完成状态，再开窗拒绝。
初次夹具缺少完整装备属性基线，被提交前校验拒绝且接取回滚；补齐与真实运行入口相同的合格Profile后通过。该失败没有通过放宽缓存校验绕过。

最终编译0警告/0错误，既有任务组PASS（包含原生生命周期/3234奖励及新TCP链）；日志 `work/logs/20261010/quest-lifecycle/quest-click-build-03.log`、`quest-click-directed-02.log`。
没有运行全量check、全量服务端测试或操作在用角色数据。没有自行部署/重启；运行更新交总负责人统一安排。

**候选/待验证**：13039尾word52使用本地普通已完成任务数，其他两计数家族为0，符合已有普通实例变化方向，但并未恢复通用官服计数语义；word50和窗口field44保留当前普通样例0。kind1目标key、S18443未知集合、选择奖励、分享/放弃、复杂条件/每日循环、3261 close/buff/装备实例发放仍未接入。当前网络交付资格仍是普通固定奖励子集，不能据三条消息登记全体任务可用。
在线升级时scene/session缓存合同已复用，等级/派生/HP和经验消息仅发布本次实际提交；跨观察者等级通知仍待公共消费完善。3227的本次TCP实例没有升级，不以此覆盖所有升级客户端通知。
客户端NPC任务选择排序、接取后窗口关闭、任务卡/追踪刷新、NPC标记以及本地计数差异需实际复测；既有TCPPASS不等于客户端实机验收。

## 运行更新（12:56）

总负责人已联合更新任务/成长/死亡状态快照；本模块只读核对 `work/logs/20261010/task-growth-death-runtime/runtime-ready.json` 与 `verification-final.json`，没有重复构建、检查或重启。
PID51960，DLL `work/runtime/server/9f42123b8c284eb68aca66ae6041bb2a/Impact.Server.dll`，SHA-256 `5254fc6b993af10c3d85167e8da7b81518cbe91b266ef9c0d7f5eb54ddeb2148`；本模块实读哈希一致，6545/6546/6547/6548均由该进程监听，stderr为空。
业务库schema11→12，原有25张表摘要不变，目标/收据表新建且为空，quick_check与foreign_key_check通过；备份信息由总负责人保存于ready记录。任务尚未被代接取，需用户重新登录后正常点击确认。
总负责人此前启动的集中批次已结束：exit0、119登记组通过、0FAIL；新约定改为定向验证，后续不据此重复全量。本模块自身结果仍仅使用上文任务定向组。
冻结已解除，`clientVerified=false`保留启动时事实；新DLL上的实际任务窗口成功反馈尚未取得，不登记实机通过。

## 后续运行登记（2026-10-10 12:55）

本批任务会话组装及点击修复已纳入PID51960的独立运行快照，真实业务库schema11→12，
原25表结构及行摘要保持，两张新任务表为空；四端口和DLL身份核查通过。
一致备份、实际迁移及就绪证据见[运行更新记录](task-growth-death-runtime-integration-20261010.md)。
原先等待运行更新的描述保留交付时点，当前客户端实机仍待复测；源码冻结已解除。
后续问题与交叉冲突按用户要求自行解决并记录，只做模块及受影响链路定向验证，不发送例行聊天交接或运行全量。

## 用户复测与后续职业任务（13:48以后）

用户确认第一个任务已正常交付。`local-server-134145-863.out.log`的13:48:46记录角色2交付3227后状态1、XP109；只读业务库一致。仅首任务交付子集登记ConfirmedSubset，不覆盖全部追踪/计数/UI。
用户随后报告接后面的任务卡住；职业mask1048576对应当前3233。其职业身份、装备赠送、关闭其他分支及瞬时RewardBuff缺口已补齐，另修正3234接取/交付NPC不同的关联，见[后续修复与验证](quest-starter-branches-20261010.md)。本页先前“3261未支持/实机待验”保留历史时点，新支持范围以该记录为准。
