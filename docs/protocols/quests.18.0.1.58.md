# 普通任务窗口与状态增量（Impact 18.0.1.58）

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/quests.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 当前消息

| 消息 | 正文 | 当前接入范围 |
| --- | --- | --- |
| C59378 | u16 windowState、u32 missionId、u32 argument | 当前任务卡9开窗；服务器窗口1接取、2交付；任务日志5放弃，不要求任务卡/NPC窗口；固定奖励/放弃argumentFFFFFFFF |
| S14457 | u16 windowState、u32 missionId、u32 context、u16 field44 | 1打开、2奖励、4收尾；远程卡context0、当前NPC10219；field44普通子集0 |
| S13039 | u8 kind、u64 key、5×u16 | kind0原始任务ID、状态3/4/1及0重置；kind1为下述PMS目标键及数量；未确认尾字保持原始含义 |
| C63028 | u32数量、逐项u32身份/u8类型，最多十项 | 保存追踪选择；类型1已接任务、2可接任务，3/4保留偏好身份 |
| S18443 | 六组有u16长度的集合、3×u16尾字 | A显式状态/C目标/E禁用分支/F追踪选择；B/D空；现代Game仅入图恢复，F空会覆盖追踪槽 |

## 状态、PMS与追踪

windowState4是窗口finish，任务状态1是Completed，枚举不能混用。kind0发送原mission ID，内部uint超过已映射网络范围时拒绝，不截断。
当前任务日志放弃确认`140C99670 → 14038CF20(id,5,FFFFFFFF) → 14035C4E0 → 14107EB40`，操作5独立于NPC对话上下文。S13039消费者`140417390`仅保留3/4在活动映射，0移除活动任务并通知任务日志/追踪；网络重置0不作为服务端持久QuestStatus。公共实现和本批发布边界见[放弃任务记录](../history/implementation/quests/quest-abandon-public-lifecycle-20261016.md)。
kind1已映射PMS键为`(mission<<48)|(family<<32)|target`：1击杀、2怪物物品、3领取NPC物品、4转交NPC物品、10主包物品收集；target按各自当前宽度，物品保留u32，不能继续写“只支持MonsterKilled”。任务/目标计数及集合长度遵守当前reader范围。

S18443的A为u16 ID/u16状态，B为u16 ID/u16附加值，C为u64目标/u16值，D为byte向量，E为u16 ID列表，F为u32/u8追踪记录，末尾3个u16。reader `1411369D0`，consumer `14040FD00 → 1404D1A40/1404D1860`；A可表达已交付，未知D位图映射不伪造。F由C63028保存手动偏好，显式清空与旧档缺省分开。

入场安装历史/进度/追踪后再MigrationDone，随后S13039通知已构造UI；日常接取/交付、目标和自然奖励只发增量，不能反复覆盖十槽。发物通知先于任务状态，快捷道具按钮读取主包真实数量；完成/禁用清理追踪。

追踪栏的物品数量不等同于任务列表PMS数量。当前`QuestTraceWnd 1406B8070`生成物品绑定行（PMS=0、itemID在行+40），读取客户端背包持有量；`1406C1140`处理S13039时只匹配PMS绑定行，不能刷新上述物品行。必须通过[公共库存S52719/S8831通知](inventory.md)触发事件93及`1406B84E0`；S17962只刷新背包窗口。故PMS1/2、2/2抵达连接不能作为追踪栏显示通过的证据，原生通知契约验证与实际UI验收分别记录。

无参数NPCTalk由`141206B60→14120BBA0`解析为`(mission<<48)|(5<<32)|turnInNpc`、目标1。
family5键已确认，本地暂不额外发布该类PMS包。`1406BA0B0`不绘制独立family5进行中行，
`1406A8830→1406BD3F0`依据状态4显示交付NPC（任务原生+432）回报行，状态3隐藏。
服务端按V15派生接取计数并重算Ready，复用原kind0状态消息恢复显示资格，不能伪造物品目标。
当前MCP证据、旧状态修复与实机边界见[NPCTalk回报目标](../history/implementation/quests/quest-npc-report-trace-20261016.md)。

## 五服务执行与工具准备

NPC打开/选择核可信菜单索引、原窗口、实际NPC/距离/lease；actor0只结束NPC菜单上下文，有活动任务窗口时不发送竞争关闭包。Game规划任务、钱物/经验、奖励及事件，Map提供真实场景事实与预约，双方共同完成后按原生顺序发布；Archive后台保存完整相关前缀。不再使用旧operationGate→scene gate→SQLite作为当前事务规则。

原生区域确认C22457（Zone15）正文为u16事件根、u16所选Node、u32 activationKind；当前14038F700生产，TriggerAreaWnd140910CD0保存原事件，14090F660/1409127B0按实际Node选项提交。已接模式0的规范交互门：Map核真实存活owner、所在GATEWAY几何及原root/node，Game用本人任务/Buff事实选择唯一满足条件的直接传送分支。所选分支与Node随origin/每turn固定，条件变化可取消该分支，不能改选另一目的地。重复点击已有未完根不重复排图，同共同事务重放仍核原来源和正文；后续图、传送、战斗和奖励各走原公共链。[资格拒绝边界修复](../history/implementation/quests/native-gateway-refusal-boundary-20261018.md)已补源码：完整但未知的原值交公共资格拒绝，禁止由此直接断开连接；结构截断/尾字节及共同完成故障保留原异常边界。private55编译及新增Map组件最小组实际通过：loading FIFO继续ready、自动node0重复无新native根、规范手动来源到Game后按组件明确pre-admission拒绝。第八批production13已部署，用户确认正常进图并保持连接；真实character2970在Map2出生点已回报gateway4/root103/node0/kind0，精确观察sourceSequence1的already-committed原来源。该图只有地名提示、无TPA；真实传送、GUI视觉及重复已确认来源回放仍未验收。

有符号事件槽按当前LoadGateway1411FD2E0的signed32正ID门读取，负哨兵不成为事件；自动家族和手动家族共用该槽位结果。当前自动区域对象+16明确来自槽kind原4/6，原生回报selectedNode0；已证kind0/1只观察原自动几何producer的资格/已确认来源，重复回报不另造native根。原7正值命中C_TextIndex的家族按显式本地候选要求原生确认，不转为自动几何传送；原7的完整直接消费者尚未确认，保留原序号。其他activationKind、非当前几何、错选Node、多个角色分支同时满足、非直接传送选择保留诊断。选择进入同一角色资产批的场景进度列`native_gateway_selection`；普通自动源仍用原紧凑队列。该列专用DDL及相应完整构建已于第二批实际更新，五服务Ready；运行身份和原始记录集中见[部署记录](../history/deployments/quest-holy-city-completion-20261018.md#第二批切换与区域确认选择迁移)。定义/规划/codec组件通过与真实选择提交、重登恢复及副本战斗的边界仍见[接通记录](../history/research/impact/quest-holy-city-completion-20261018.md)。

目标/自身道具纯准备阶段使用S40994动作/时长/上下文，开始不扣物或记任务；到期复核原实例/目标incarnation与移动/伤害/控制中断，再共同扣物/CD/目标移除/任务增量，S63186清准备。原列37计时仍是既有候选。窗口/奖励/复杂脚本的实际能力按模块说明诊断，不把首任务或15定义规划通过扩大为全部任务实机完成。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/quests.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；最新NPCTalk消费者经当前MCP复核，最小契约组通过，运行发布和真实UI分别验收。
