# 任务传送准入与生成器资格分层（2026-10-17）

## 现场与根因

用户报告任务卡住，怀疑传送。当前运行Game日志13:25:54前后的共同操作 `1f3b70b9795748b6a553a0c5ecff2c82`、角色2807，在MapPrepare拒绝：`Map destination mission generator lifecycle is unqualified: map=622,gateway=1`。此前原任务3243的AcceptTPA622/21也有同类故障记录；这次以当前日志与源码定位，不将历史已编译阶段当运行修复。

实际阻断有两层：

1. MapRuntime.QualifySceneTransport及旧薄会话的PrepareSceneTransfer遍历目标图**全部**自动区域，强制编译各区域后续整条事件；与本次落点无关的倒数区域303、承伤区域251也会阻断初次入场。
2. SceneDefinitionFactory只安装完整生命周期资格通过的生成器。当前622首领placement1因为201死亡图的KillMonster、205战斗图的生成器Buff等尚未支持而整个被排除；剧情NPC placement3因为原列28/29的非零交互事件元数据被排除。即使基本数量/位置/激活/巡逻/死亡清理可用，entry1的控制目标1/3仍不存在。

当前C表仅是客户端资源，不冒充完整S端定义。规范库来源S622.ini SHA256 `5a4b01b90216720dfc71557ba0c51b33509cbd52b87871ebc3820b5cf350726b`；game.bin固定SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本轮未新增IDA分析，依据当前规范资源、既有布局和现行运行调用链；未给原列28/29补“confirmed”语义。

原始运行文件路径由 `work/logs/20261017/quest-transfer-before-inspect.json` 固定，Game实例3bc974a55e8f4cad9439c306156afde0，Map实例1ec5f23b99d945cab0b0c8924c5ef76d。日志另有装备快照变化拒绝与S002 event28 Event_PlayEventCutScene缺口，分别保留，不能归为此次传送包错误。

## 公共改动

- ClientQuestSceneEventCatalog.QualifyMissionEntry按本次规范落点选择相交的自动区域，核对其整条图与控制、动作、计数和状态所需的实际生成器。区域自身仍在真正跨入时经原Warm/Capture/注册链资格，不给未知事件伪成功。现代Map与旧薄会话复用同一入口；地图、区域、落点、实例身份和原捕获时间检查保留。
- CandidateSceneGeneratorLifecycle新增明确的QualifyPopulation，只给独立出生资格完整的对象安装控制器；原Qualify仍要求全部钩子完整且依赖闭合，其他效果/工具/覆盖统计消费者不会因这次分层把部分支持算完成。
- 人数、重生、激活、期限、合法坐标、原生布局、巡逻点和死亡清理继续严格核对。未知人口资格/日历等原列仍拒绝；当前placement9和13的非零资格参数没有被放行。局部巡逻/死亡程序仍要求实际依赖闭合。
- 已知事件引用的未支持钩子进入DeferredHooks，保留map、placement、原列号、event与精确诊断；NPC原列28/29只保留交互元数据，不冒充出生事件。SceneDefinitionFactory明确使用population计划，不把整个对象抹去。
- 对实际触发的未支持出生/战斗/返回/死亡钩子，SharedSceneGeneratorProducers保留准确actor/incarnation/列/事件故障，限2048条、同一实例同一钩子去重；不抛掉本来可独立结算的死亡、不给未知动作执行成功。加载日志额外区分pendingHooks数量。这些是尚未实现来源的诊断，**不是该脚本已执行，也不是完整生命周期验收**。

没有按任务3243、地图622、怪41165加成功分支/白名单。没有新增业务数据库访问、定时查库、强制Flush或绕过共同完成。地图范围本轮未进行全量普查。

## 最小复现

实际故障相关单组 `Mission transfer destination generator lifecycle reproduction` 修前重现1/3控制器缺失及同图无关区域未支持。修后通过，最新 `work/logs/20261017/quest-transfer-accepted-source.log/.json`：

- 调用真实现代MapRuntime.PrepareTransferDestination，622/21、角色私有实例191；规范落点89.1448/88.1115，本点并不位于自动区域内，所以无关区域不会成为入场前置。
- 在entry1中心单独核对实际控制器1/3/5；该实例生成器从7增至9，9/13未知出生资格仍被拒绝。
- 真正Resume首领生成器后，规范首领演员实际出生；重复Resume不复制actor，191/192两个私有世界隔离。
- 缺少控制器1的entry1仍拒绝，坏normal_area仍拒绝；303/251仍保持原诊断，没有被标成功。
- 通过公共场景伤害令真实生成的首领死亡，未知201回调保留准确来源和KillMonster诊断，重复查询不重放；不拿“出生成功”掩盖“死亡脚本未实现”。

此组只用规范只读资料和内存Map，不调用资产/PG端口。没有完整五服务网络换图、真人入场、击杀目标和全副本通关验收。

旧QuestTravelRewardTests的拒绝夹具改为**目标地图确实不可用**，保留任务/落点/待传送记录未改变的原子性断言；该历史整组未重跑，待集中测试。其它历史地图全量计数及跨区/同图传送/回报交互组合也待集中验证。

必要生产/测试编译0警告0错误，12个修改服务端文件reuse通过。首次完整构建因旧MSBuild进程使用系统TEMP响应文件而权限失败，后使用进程级work/tmp、MSBUILDTEMPPATH及禁用node reuse完成必要重试；原失败保留，未改全局环境。最终完整构建在work/build，日志quest-transfer-host-build-final.log，未运行全量回归。

## 剩余与运行状态

用户明确选择**暂不更新**。本批只改源码/测试/文档，未停服、未复制运行文件、未执行迁移。当前客户端仍连接原运行构建，因而当前实机传送阻断尚不会自动消失。

目标地图后续战斗/演出仍有真实缺口：201 KillMonster清怪与其群体效果链、205生成器永久Buff/群体Buff与战斗NPC链、NPC交互事件203，以及303 ShowMessage、251效果6024等。原资源还出现7022生命下限、1078、2072、当前待映射宏及事件卡信/音效。这里列为后续能力边界，不把DeferredHooks当完成、不宣布3243可完整通关。当前已完成范围是**传送准入、独立生成器控制/出生及未支持钩子的准确诊断**。

后续若获运行更新授权，复用本次完整构建，按正常五服务停服/完整复制/启动/身份端口健康核对执行；没有本次数据库结构升级。完整剧情战斗须继续按宏/目标/生产者类别接入并定向验收，不能在奖励或死亡时删掉不认识的事件装作通关。
