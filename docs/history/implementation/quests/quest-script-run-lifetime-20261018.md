# 任务入口演出的来源生命周期（2026-10-18）

## 实际故障与资料边界

第27轮原号5537/2969在11074第一次入场收到201开场动作与对白；22:56:07.4392054对白后，22:56:07.5124274正常放弃任务。普通出本、NPC重接与补给后，22:57:53.3584508再次入场，真实进入201几何仍无开场、巡逻或55720出生，最终正常Close/Archive Confirmed。原件见`work/logs/20261018/newbie-quest-journey/twentyseventh/reentry-native-presentation.json`及同目录frames/features。全轮S8155、S37838、C30079均为0，不能以补电影回报解释或绕过。

规范库当前Impact .58：game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。3258接受脚本为空，目标`CheckBuff 1 10957 1 28198 11074 0 0 1`；入口来自S002/107实际MissionCheck26/3258分支的11074/21传送，以及S11074自动gateway1→201。201→202→203指定placement3巡逻，真实到达生产204→延时1秒205，205关闭/清理3并开启Boss placement1；Boss死亡原hook10→301。201/205的显式状态5→6与演员/生成器均由同一个SharedSceneInstance持有。

任务接受的新Quest SourceIdentity不覆盖这个自动入口。Map每个实际ActorEntry/lease的真实gateway边界分配新SourceId；Game RuntimeOrigin与RunId按该SourceId防重，未按(map,event)旧终态复用。真正挡住第二轮的是地图共享的eventStates、生成器与演员人口。只重置任务历史或给eventStates加玩家overlay，会遗漏已被205清理的演员及其巡逻后继。

原scene_event第2/3列仍unverified；Node category3只确认当前数值类别，未证明官方solo/Once枚举。本批不改这些字段的证据状态，也不使用V15新增依据。

## 公共映射与职责

本批采用显式本地候选：只有**已经接受的跨图传送分支**同时具有MissionCheck26的当前Active/Ready任务、该任务八参数CheckBuff目标node等于实际目的图、当前Node category3，并有合格自动入口闭包的状态修改、生成器控制及巡逻动作，才选择独立任务演出run实例。不会扫描同event其它分支来借用资格；S002/107另外两个609分支和609后续3256连续舞台保持原共享实例。

实际共同传送operation、角色、目的map/area及关联任务固定生成正long实例值，保留第52位为namespace标识，整体小于2^53以兼容现有JSON/JS工具。实例值只作紧凑键；Map/Registry同时保留完整角色与原Guid来源。不同owner或不同来源碰到同一紧凑键明确拒绝；已保存checkpoint没有待抵达outbox时允许恢复该owner，但后续新传送不能冒领未知旧来源。同一source重放继续受SceneTransferStore原固定destination/location/instance合同约束，不新建房间、不重做已提交业务。

完整SharedSceneInstance隔离使eventStates、变量、生成器、演员、巡逻子事件及死亡生产者自然共享同一run namespace。新来源不清理共享instance0或其它独立world成果。分类与实例仅进入原共同提案；Prepare不重置已有world，真正角色使用仍须原共同完成与Admission发布。

正常重登继续按已保存InstanceId选择当前world，不因新lease自动执行传送分类或新建room。现有Game退休仍会把当前地图未完成的角色图标SceneRetired；因此本批不宣称任意中途断线演出已恢复续跑，尤其不能把已取消的待调度玩家图当作执行完成。实际新来源重入与同来源当前world恢复是不同边界。

## 无人实例与容量

当前LocalSceneRegistry没有完整成功world逐出机制。本批对新namespace提供明确512个总容量门（组件可用小容量参数）；满载时新来源定位拒绝并保持原请求待处理，既有当前room和共享world仍可访问。此上限同时计入完整来源绑定，准备失败也不会形成无界旁路；不冒称已实现冷world完整清退。

Map仅在准确actor已移除、自然事件源已空、同scene共同动作均Released/Aborted且无其它prepared/active actor后，调用新增单scene StopAsync撤销计时器。Stop等待正在执行的callback结束，不Abort其工作；重新Activate同实例显式请求启动，旧callback与新worker不能重叠。故障worker保留隔离状态，不静默重启。暂停Task由Map持有并在正常Dispose等待。没有新增轮询、TTL扫描或数据库读取。

## 源码与定向验证

生产范围八文件：`ClientQuestSceneEventCatalog.RunAdmission.cs`、`GameSceneEventBusiness.cs`、`LocalSceneRegistry.cs`、`SceneTickScheduler.cs`、`MapNaturalEventSource.cs`、`MapRuntime.QuestRuns.cs`、`MapRuntime.cs`、`MapRuntime.GameSceneEvents.cs`。使用原InstanceId/传送/checkpoint存储，无新增PG结构升级。

2026-10-18八个生产源的`server:reuse:check --files`通过。测试登记`--quest-scene-run-lifetime-proposal`，证据目录变量`HXSY_EXISTING_QUEST_EVIDENCE`，输出`quest-scene-run-lifetime.json`。该组使用规范资料与真实SharedSceneInstance分离状态，覆盖当前入口分类、同源/异源/异owner、其它分支/Completed/错误目的图、碰撞拒绝、两轮actor lease与状态、实际巡逻→204→205出生、HP切口→301准确owner/incarnation、共享world不变、小容量边界、固定传送重放与单scene冷停/重启不重叠。无PG写入、角色登录、协议战斗或GUI验收。

2026-10-18统一private60必要构建0警告/0错误（46.94秒）。唯一proposal1在出生/清理组合断言失败，原日志`work/logs/20261018/quest-holy-city-completion/quest-scene-run-lifetime-proposal1.log`保留。定位为组件少推进一个真实world turn：`AdvanceGenerators`先于事件callback，205仅在callback阶段Resume placement1，下一turn的生成器阶段才产生演员；生产未改，也未放宽三个强断言。仅测试补该真实turn与前后快照后，private60b必要增量0警告/0错误（13.26秒）。

唯一proposal2实际PASS：BossBorn、OldActorCleared、PreviousActorPreserved均true；两源实例不同、同源重放稳定、完整来源/owner及小容量拒绝均通过。实际Typed巡逻→204→205产生55720后，分离状态直接HP切口→0生产301，owner为准确组件lease、producer为该Boss真实incarnation；这是SharedScene生产者组件验收，**不等于自然技能实战击杀**。单scene停/启组件ColdWorkerCount=0、TickCount=2、Overlap=0。原件：`quest-scene-run-lifetime-proposal2.log`及同名目录下`quest-scene-run-lifetime.json`、`quest-scene-run-opening-snapshots.json`，均位于上述completion目录。

生产17完整构建0警告/0错误13.77秒，已由总负责人统一更新五服务；后续共享开发又替换实例，当时合并运行快照的关键调用有只读PE/IL核对，不能冒称整套文件仍与production17一致。private61必要依赖重编0/0、19.09秒后，第28轮管理窗口在登录前发现五服务身份变化并拒绝，没有协议驱动、玩法输入或新进度。用户要求本批后暂停，今晚不重试；正常重入后的自然战斗与GUI留明天按[分段方案](../../../findings/quest-journey-test-plan-20261019.md)执行，不由组件PASS升级。

原号2969最后真实检查点为第27轮正常Close/Archive Confirmed、3258 Active及23/30 Completed。旧第23/24/27轮及未决失败证据保留；未完成演出跨lease续跑、冷world完整逐出及609连续舞台的跨角色/恢复边界仍未交付。
