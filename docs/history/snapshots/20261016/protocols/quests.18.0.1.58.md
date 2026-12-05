# 普通任务窗口与状态增量（Impact 18.0.1.58）

2026-10-16：[目标工具准备链](../../../implementation/quests/quest-target-tool-preparation-20261016.md)。纯准备型任务道具复用S40994的资料时长／原目标上下文／准备动作开关，Map到期后才提交扣物、冷却、目标移除和任务增量；完成／取消发S63186清准备。原列37计时仍为既有道具技能壳候选，不能当最终Impact服务端时长确认。

2026-10-16：[追踪偏好与快捷道具](../../../implementation/quests/quest-tracking-preferences-and-quick-items-20261016.md)。C63028已接Game资产异步保存，入图S18443 F恢复手动选择；显式取消全部与旧档缺省分别处理，完成／禁用任务清理。任务发物通知先于任务状态通知，原生快捷按钮据当前主包数量显示。当前五服务仍以S18443安装历史和追踪，再发MigrationDone，随后用S13039通知已构造界面；日常接取／交付、目标刷新和自然奖励只发增量，不反复覆盖十槽。旧“账号任务记录”解释撤回；UI实际验收仍独立记录。

2026-10-13：[任务卡尾随关闭回包修复](../../../validation/quest-card-native-close-regression-20261013.md)。当前S19722关闭会经NpcTalkWnd UI1002/211清任务上下文；有活动服务端任务窗口时，actor0只清NPC服务器菜单，不发竞争关闭包。无任务窗口时保留原生NPC复位；QuestWnd实际本地关闭已有UI211路径。

采集动作与距离的当前消费链见[采集动作修复](../../../implementation/quests/quest-gather-motion-20261011.md)：
S40994末字节启用准备动作，S16863释放准备状态，S8941承接成功结果；距离按双方模型边距计算。

2026-10-11新增[任务物品转交](../../../implementation/quests/quest-npc-item-transfer-families-20261011.md)：
当前ItemGot `1412064F0/141206641`确认PMS为 `(mission<<48)|(3<<32)|npc`；
ItemGiven `141206720/14120680A`确认为 `(mission<<48)|(4<<32)|npc`。NPC目标u16，物品保留u32。
S13039 kind1与S18443 C发送持久化的一次转交进度0/1；与主包持有量目标分开。
复用C27827开菜单、C58997选择服务器索引，打开菜单不产生ItemGot/ItemGiven进度。
当前成功子集继续使用S19722原有正文，未新增V15消息或直接进度申报请求。

2026-10-11新增[物品目标PMS映射](../../../implementation/quests/quest-gather-inventory-progress-20261011.md)：
当前MonsterTreasureGot `1412061E0/1412062E5`确认key为 `(mission<<48)|(2<<32)|monsterTemplate`；
ItemCollect `1412068F0/141206A1C`确认key为 `(mission<<48)|(10<<32)|itemId`，itemId保留uint32。
S13039 kind1及S18443 C集合均发送当前主包真实持有量（u16上限），任务仍Active时也发送部分数量；
装备/仓库/辅助组不计入已映射主包目标。后文“仅支持MonsterKilled”是前批时点，其他PMS家族仍待独立映射。

样本game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址140000000；字段小端，正文不含消息号。当前发送器/读取器与官服实例见[任务线索](../../../implementation/quests/quest-system-clues-20261008.md)；当前接入、V15参考哈希和实际点击见[3227修复记录](../../../implementation/quests/quest-click-3227-network-20261010.md)。

| 消息 | 正文 | 当前接入范围 |
| --- | --- | --- |
| C59378 | u16 windowState、u32 missionId、u32 argument | 当前任务卡9开窗；服务器窗口1接取、2交付；固定奖励argumentFFFFFFFF |
| S14457 | u16 windowState、u32 missionId、u32 context、u16 field44 | 1打开、2奖励、4收尾；远程卡context0、当前NPC10219；field44普通子集0 |
| S13039 | u8 kind、u64 key、5×u16 | kind0原始任务ID、状态3/4/1；kind1当前MonsterKilled目标key及数量；尾字仍为本地普通计数候选 |
| C63028 | u32数量、逐项u32身份/u8类型，最多十项 | 保存追踪选择；类型1已接任务、2可接任务，3/4保留偏好身份 |
| S18443 | 六组有u16长度的集合、3×u16尾字 | A显式状态/C目标/E禁用分支/F追踪选择；B/D空；现代Game仅入图恢复，F空会覆盖追踪槽 |

窗口4为finish，任务进度1才是Completed，枚举不得混用。kind0仅发当前原始mission ID1..65535；内部业务保留uint，未映射网络范围拒绝，不截断。
kind1仅支持当前MonsterKilled：`key=(mission<<48)|(1<<32)|monster`，任务/怪物原始ID均1..65534，数量u16。依据当前客户端`0x14120BAA0`、`0x14120BA10`反汇编和`0x1406B1340`/`0x1406C1140`计数读取；其他packed目标家族仍待映射，原始脚本slot不用作网络key。

C27827非零目标仍要求同一lease、AOI可见、live type3 NPC、活玩家和候选距离资格；合格对话产生服务端NPCTalk事件。实际任务卡点击链中的actor0仅结束NPC上下文，不计目标；有服务端任务窗口时不回复竞争关闭该窗口的对白消息，无任务窗口时保留原生NPC复位回包。
接取/交付消费同会话保存的同任务/同窗口能力；远程任务卡只开窗，不提前接取。交付重新检查附近实际NPC。选择奖励、分享/放弃、复杂任务/直接升级建角尚未实现，拒绝使用既有S1978。

事务顺序为operationGate→scene gate→SQLite，commit前验证完整Profile，提交后才发布窗口/进度及本次角色/库存奖励；发送失败不重跑奖励。此前重入仅用kind0恢复；本批改用本角色S18443普通子集完整状态并保留kind0/1增量。

3227 TCP链和109经验/10金币通过，12:56已更新运行快照（DLL SHA-256 `5254fc6b993af10c3d85167e8da7b81518cbe91b266ef9c0d7f5eb54ddeb2148`、schema12）；用户随后确认首任务交付正常，13:48日志对应3227完成，仅该子集登记ConfirmedSubset。尾计数字段仍是明确本地候选。

后续已接入[职业任务3233/3261及3234接取修复](../../../implementation/quests/quest-starter-branches-20261010.md)：当前任务列10/17分别用于接取/交付NPC，赠送合格装备、真实穿戴目标刷新、关闭其他未接取分支及瞬时113197快捷栏奖励均已实现。关闭记录仅保存ProfileJSON，不使用未知wire状态5或伪造done；快捷栏复用已有S42299/type6格式，当前无正文PutOnSpell消息仍未映射。本人死亡journal目标达到后发送kind0 Ready；kind1中间数量尚未发送。
随后补齐kind1击杀数量、250毫秒周期消费和重登计数恢复，交付后自动打开同一合格NPC的下一任务window1，仍需C59378窗口1确认；见[延迟与数量修复](../../../implementation/quests/quest-flow-latency-and-kill-progress-20261010.md)。前段“kind1尚未发送”保留此前批次时点。
3233/3261完整TCP链、3234接取/本人击杀目标与防重通过；新增任务的原生窗口、追踪/数量、即时快捷栏刷新、NPC标记及重登UI仍待实机复测，跨观察者升级通知待验。不扩为全体任务可用或官服通用计数协议。

2026-10-10补齐[完整状态与前置审计](../../../implementation/quests/quest-prerequisites-and-diary-sync-20261010.md)：
S18443 reader1411369D0的A=u16ID/u16状态，B=u16ID/u16附加值，C=u64目标/u16值，
D=byte向量，E=u16ID列表（reader写状态5），F=u32/u8附加记录，最后3个u16。
当前consumer14040FD00经1404D1A40将A写入历史表，1404D1860从D置位项写Completed1，
因此普通子集用A表达已交付，D发送0长度，不假设ID对应位图位置。C发送存活任务真实目标计数，
E发送关闭职业分支；B无生产者。F当前经C63028保存和入图恢复，不能用于日常刷新。三尾计数保留本地候选语义。
长度按当前signed short读取限制32767；未知状态、ID冲突、集合溢出拒绝。
定向验证覆盖交付与重入完整历史、禁用20分支、兔子目标计数与交付清理；UI仍待实机。
