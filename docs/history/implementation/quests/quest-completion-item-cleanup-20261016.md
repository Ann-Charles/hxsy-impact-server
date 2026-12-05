# 任务交付物品回收列表与遗留工具补收（2026-10-16）

## 实际问题

用户反馈任务完成后“肯恩的惩戒槌(限定)”仍在背包。发布前先核对当前五服务身份、Game／Map日志，再用现有只读Store对角色191／任务3235／资料指定道具做定向读取：任务Completed1、revision3，主包group0槽3仍有实例1053765、30297×1。不是尚未交付，也不是快捷按钮残留。

此前公共交付只执行目标生成的ConsumeItem／Buff回收和奖励脚本，`QuestDefinition.Parse`完全未装入原列23；当前C_Mission任务3235该列为`#:30297 9999:::`，因此交付没有产生此独立回收效果。可重复使用只约束每次施用是否消耗，不代表任务结束后仍应保留。

## 来源、业务映射与候选边界

当前客户端资源只读库`work/runtime/sqlite/impact_client_18_0_1_58.db`，按`client_id`读取，不按自增id。查询source_tables／source_layouts／field_dictionary／source_payloads：C_Mission.ini来源78，V.3／30列，SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；game.bin绑定`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex绑定`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

字典原列23仍为`field_023 / unverified`，已有布局记录为string+304且无直接converter消费。**C表不是准确的当前S端定义；未发现当前客户端使用这栏不否定其服务端用途。** 本次依据当前原值的物品／数量对、同类回收资料和已读V15完成流程接入候选；不把它或官服算法升级为confirmed，不为候选改写原字典与SQL列名，不继续把寻找客户端裁定消费者当接入前置。

本轮重新按规定预检13339、13338并通过MCP核对模块／完整输入哈希：

| V15模块／端点 | SHA-256／基址 | 当前读取证据 |
| --- | --- | --- |
| MissionServer，192.168.1.9:13339 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，0x400000 | RemoveFinishItem 0x4733A0逐项遍历Finish.RecycleItemID，生成`drop_item <item> <count> -f -s`；独立于目标ConsumeItem及奖励 |
| ZoneServer，192.168.1.9:13338 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，0x400000 | TC_DropItem 0x902920：-f传force，-s在容器0不足时追加旧容器4；DropItems 0x49FFA0反编译返回None，改读全部429条汇编，0x4A0480 force允许进入不足数量移除分支，非force转0x4A0680；0x4A0350无物品force静默返回 |

旧容器4没有映射成当前仓库／辅助库存；本次沿当前已支持的主包group0回收，范围有显式边界。没有拷贝V15 ushort ID、signed short截断、跨服务文本队列或非原子奖励机制。原始MCP／汇编及当前静态缺口在`work/exports/quest-tool-reclaim-20261016/`。

## 公共实现

- `QuestDefinition.CompletionItemCleanup`装入原列23的有界物品／数量对；内部转换为RecycleItem指令，原文和空槽保留。`QuestRules`把它纳入共同预检，未知物品、缺字段、非正数量、额外参数和坏header返回可定位诊断，不能静默忽略。
- 新效果`quest.recycle-item-up-to`与严格ConsumeItem区分：回收数量为`min(资料上限, 当前本人主包实际持有量)`，无物品时无操作；9999只是资料值，不是代码中的“全部”特例。复用InventoryConsumptionStore、单一角色资产版本、Archive异步批次及既有库存发布，不另开热路径SQL或新增数据库轮询。
- 交付顺序统一为目标必需扣物→可选回收→奖励。回收先腾空间，且不会误收本次新发的同模板奖励。库存、任务Completed、奖励和后续事件仍为同一提案／保存前缀；中途失败不接纳部分结果，重复交付沿已有一次性守卫拒绝。
- 历史遗留只通过显式选定角色／任务的`PlanCompletedItemCleanupMemory`补收，要求任务已Completed，仅运行其回收列表；不重开任务、不重发奖励、不更改完成revision。若当前活动任务参数引用了同模板则保守拒绝。不在登录时扫描所有已完成任务，避免误删以后新获得、另有用途的物品。
- 管理入口`server:quest:items:repair -- <character> <mission>`复用选定开发PG配置、现有角色资产排队、独占owner租约、Flush／Detach，在线Game持租约时拒绝争抢，不清token、不直接删库存SQL。`inspect-completed-quest-items`是同工具的定向只读分支。

## 最小验证与同类清点

仅运行故障组`server:quest:items:repro`：当前客户端资料3391个任务中919个有非空原列23，其中914个列表通过当前物品／数量校验；这不是914条完整任务已可玩。保留5个缺口：1830／1831／8475／8476有未知物品，8097有缺失物品ID的`9999`单值项。列表原文及字典状态保存在`static-gaps.json`，未补白名单、回退物品或跳过坏项。

最小组覆盖实际3235：两把锤子回收、辅助包同模板保留、已经没有工具仍可交付、原302经验奖励保持、重复交付拒绝及原提案不被修改。合成完整交付覆盖单槽满包腾位与同模板奖励保留；历史补收覆盖幂等、未完成拒绝、活动任务冲突保护。真实选定开发PG夹具创建／清理一账号一角色，保存→Detach→Attach后确认清理保留、其它物品和Completed revision不变。

最终`selected=1 passed=1 failed=0`；初次夹具未提供非堆叠奖励工厂而被合法预检挡住，补用现有QuestStarterEffects工厂后仅重跑本组。测试必要编译、工具及五服务生产图增量编译0警告／错误；8个服务端源文件reuse通过，工具／Task／测试入口另做修改文件检查。没有全量回归、全库巡检、schema复制、结构升级或备份。日志`work/logs/20261016/quest-tool-reclaim-{repro,build,fleet-build,reuse}.log`。

正常新交付的客户端背包／追踪更新、连续同类交付、缺口5条、当前仓库等额外容器、断线／失败重试组合仍待实机／集中测试。SQL兼容宿主消费路径已有同事务实现，本轮未重跑旧宿主联测。

## 定向补收与运行发布

沿用此前任务修复更新授权，于20:01～20:02正常排空五服务，Archive最后退出且PendingOperations／UnresolvedOperations均0，无强杀。停服后仅对已确认的角色191／任务3235执行公共补收入口，移除主包实例1053765的30297×1；再次读取任务仍Completed1／revision3、回收物品列表为空，没有重发奖励。证据为`quest-tool-reclaim-selected-{before,repair,after}.json`。

复用已完成的完整构建，刷新pin、复制五宿主及依赖、启动。五服务认证Ready／AdmitsNewWork=true、无未决操作；Gateway31964监听6545–6548，HTTP健康ready；逐文件比较196个运行文件与完整构建一致，Core／Game与本次最小组实际依赖一致。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 30768 | 4fd1b60b-53c4-4a08-b801-a4bf9efb4270 |
| Login | 26880 | 88a42966-1332-4038-9ba2-d1178b4011b8 |
| Game | 7816 | 64141a2c-90b3-4e96-b64b-aea9dfe6f928 |
| Map | 16104 | 33e42764-faca-4296-9c20-4b0b8a86939d |
| Gateway | 31964 | 97bac470-67b7-4988-bc35-ebe2d4b22b69 |

Core SHA-256 `9ff9369f3611aeaf031c6410c2a706402e0dd86504e7e8f07cf65e7ad2860e25`，Game `d2a795aec4bc46795c3a42da0a41de459449467cd01fb4f32a0c9afd49f2e5c1`。认证身份／复制／端口等证据见同日志目录`quest-tool-reclaim-{fleet-before,fleet-pre-update,fleet-after,runtime-verification,process-identities}.json`及`quest-tool-reclaim-{fleet-down,refresh-pins,fleet-deploy,fleet-up}.log`。未因发布重复跑测试或更新GM进程。

Game stderr仍有GameConfigurationRead来源身份拒绝；前一运行实例已存在相同记录，留作独立管理链问题，不将本次健康写成全日志无错误。其余四个新实例检查时stderr为空。运行健康与定向持久结果不替代真实客户端新交付验收。

在用正文已同步`docs/modules/quests.md`和状态行；改写前完整版本保留在`docs/history/snapshots/20261016/quest-completion-cleanup/`。
