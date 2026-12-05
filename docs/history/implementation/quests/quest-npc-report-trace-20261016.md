# NPCTalk回报目标与追踪可见性（2026-10-16）

## 实际故障

用户截图中3241「Lv6.紧急集合」已接取，任务日志写明与凯恩交谈／回报对象守备队长凯恩，
右侧追踪仅显示标题和描述，没有可点击目标行。先查当前五服务Game/Map日志与源码；
日志没有本次3241接取的独立解码记录，因此不声称抓到了该操作的线包。
规范库当前3241目标是无参数`NPCTalk`，交付NPC为10221，前置3240 done。
服务端旧规则没有派生接取完成计数，要求先与交付NPC交谈才变Ready。
这与当前客户端原生追踪门及V15接取生成器不一致；此前送果酱对白改动没有改这一规则。

## 当前Impact证据

本轮执行默认`ida:check`，经相同`192.168.1.9:13336/mcp`读取模块、输入SHA256和base：
game.bin，`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，`0x140000000`。
原始MCP结果在`work/exports/18.0.1.58_21b311448cd9/quest-npc-trace-20261016/`。

- `NPCTalk`注册表`1417385B0/1417385B8`指向`141206B60`。解析器按mission+32和交付NPC+432
  生成目标、目标数量1，不从宏参数中猜NPC。
- `14120BBA0`当前GetNPCTalkPMS返回`(mission<<48)|(5<<32)|npc`。
- `QuestTraceWnd 1406A8830`读取活动状态；`1406A8BDF`判断状态4，
  `1406A8D18`把`n4==4`交给`1406BD3F0`。
- `1406BD3F0`依据任务+432的交付NPC，用文本1245构造回报目标；
  `1406BD81D..1406BD921`只在传入Ready为真时显示回报行/图标，否则隐藏。
- `1406BA0B0`的活动目标构建分支没有family5分支。故旧状态3没有独立NPCTalk目标行，
  而回报行又被隐藏，形成截图中的空目标。追加一个PMS5更新包不能替代状态4这一显示门。

当前资料仍来自规范只读SQLite，不修改客户端任务文字、追踪资源或客户端程序：
`work/runtime/sqlite/impact_client_18_0_1_58.db`，资源索引SHA256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；
C_Mission来源SHA256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；
C_Biology `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。
C表及原值布局与服务端候选业务分别记录，不将C表当准确S端定义。

## V15业务参考与根因

本轮执行`ida:check -- --port 13339`，经相同LAN端点核对MissionServer输入：
SHA256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，base `0x400000`。

- `MC_FinishNPCTalk 5549C0`先记录目标1，再调用`CFileDataFactory::GenNPCTalkMission 441280`。
- **441280..4412C4将`PMS <key> + 1`写入Accept.Commands**。
- `FMSCheckReward 4801B0`按目标PMS数量检查完成资格；该接取派生计数使纯回报任务接取后即可回报。

旧实现已读宏解析器，漏掉其调用的接取生成器效果，错误采用NPC交谈事件才加1的候选规则。
本批据此修正无参数、具有当前交付NPC映射的NPCTalk公共类；带对白参数、ItemTalk/交付物目标等
未映射家族继续诊断，不因相似名称当作无条件Ready，也不宣称这是Impact官服算法证明。

## 公共实现

1. `QuestNativeRules`的零参数NPCTalk派生原`InitializeObjective`接取效果，
   以当前mission/source slot初始化1；复用原Game内存/SQL兼容事务和FinalizeAcceptance。
   纯回报目标为Ready，混合任务仍检查全部其它目标，不发放奖励或写Completed。
2. 原`PlanRefreshMemory`按已接Active/Ready、完整能力和Buff资格，修复这一类缺失或0的接取计数，
   同批重算状态并仅推进一次任务revision；完成历史、其它目标/奖励/库存/追踪偏好不改。
   再刷新不重复初始化、加版本或调度保存。SQL兼容RefreshActive同步同一修复，复用调用者事务。
3. Game入场的已有角色qualification turn调用原RefreshActive，在构建S18443/MigrationDone/S13039前
   完成内存修复。Map资产操作后的既有事件刷新也使用相同入口；没有轮询、额外PG探针、定时扫库、
   登录删历史任务或给3241单独改状态。现代角色已Attach，修复进入原Game资产序号与Archive异步保存。
4. Ready只是回报/导航资格。Game仍要求可信的实际NPC、原incarnation/lease/窗口和准确交付对象；
   远程任务卡不能领取奖励，原重复交付及后继任务入口保持有效。

PMS5本轮仅确认当前原生键，没有将它混入InventoryGoal或杜撰物品ID。
追踪可见性通过原kind0状态4和当前交付NPC字段恢复，不伪造客户端自定义目标行。

## 验证、构建与发布边界

只执行新增实际故障最小组`Quest NPC report target acceptance and trace visibility reproduction`，
selected1/passed1，必要增量构建0警告/0错误，修改4个生产文件reuse通过。

- 当前3227与3241完整定义接取：初始化计数1且Ready，接取不奖励，重复接取拒绝。
- 截图3241旧Active缺计数／明确0均修正Ready；3240已交付、3242部分击杀及库存/经验/货币保持。
- 再刷新无变化；S13039原任务状态4，日常不发S18443覆盖追踪；Archive类型序列化和入场组合恢复状态4。
- 远程领取和错NPC不能交付；10221开state2，交付清目标并保留已有3242活动任务窗口，重复领取拒绝。
- 组合夹具NPCTalk+击杀接取仍Active，击杀后Ready，未跳过其它目标。
- 原NativeQuestLifecycleTests和NativeQuestSessionTests的旧断言更新为接取Ready，
  本轮没有运行这两个包含更多子组的兼容回归，也没有运行全量测试。

结果与日志：`work/logs/20261016/quest-npc-trace-{build.log,tests.log,tests.json,reuse.log}`。
这是纯Game规划、当前原生消费者契约及类型传输验证，**不是客户端UI实测，也未执行PG保存重载测试**。

用户随后明确授权「现在更新」，本批**五服务已更新**。复用已通过的最小组，
完成必要宿主增量构建、正常drain/停服、更新构建身份、复制完整依赖及启动，未重复测试、
执行数据库结构升级或临时数据修补，GM未重启。原五服务正常停止，forced=false；
新五服务均authenticated/Ready/AdmitsNewWork且UnresolvedOperations=0。

| 服务 | PID | InstanceId | 核对构建文件数 |
| --- | --- | --- | --- |
| Archive | 34908 | 5fd2b4a5-d741-4bca-aede-bf3c4a1c0c69 | 54 |
| Login | 34784 | 28bf68ad-55c1-46ef-9930-b1d52776ba79 | 15 |
| Game | 14632 | 2710394f-5d70-40cb-9083-2e0ea63da758 | 58 |
| Map | 28712 | b983645e-cc50-4286-bde0-04d02ea9f3c9 | 52 |
| Gateway | 24672 | 081677bd-5d26-4836-b603-ac2e2083aff0 | 17 |

196个完整运行文件逐个与宿主构建一致，Core/Game依赖与本次已验证测试构建相同：
Core SHA256 `af1a65fb3e1064c07470e0bedb1c0c655d24039bfacb3a8e253dbb424e73cfb2`，
Game `c9fa8e69e2e1a8248dc810f43d22cbf150da91a3a61880da7bc78a965aaee95b`，
Map `628b0cf0376793587fb2bbbe44b4293c10b094cec1e93e275c601e3e71d06fb1`。
6545–6548/6601为Gateway，6602–6605分别为Login/Game/Map/Archive预期进程。
发布原件见`work/logs/20261016/quest-npc-report-{host-build.log,fleet-before.json,fleet-down.log,pins.log,fleet-deploy.log,fleet-up.log,fleet-after.json,runtime-verification.json}`。

角色原有3241会在重新入场资格刷新时修复，无需放弃重接；真实回报行显示、点击寻路到凯恩、
雷达/任务标志、跨进程保存重登及其它同类任务仍留作实机／集中验证。本次发布健康不等同这些玩法验收。
改写前正文保留在`docs/history/snapshots/20261016/quest-npc-report-trace/`。
