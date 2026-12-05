# 任务、NPC与奖励

后续研究和接入遵守[V15参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)。本页保留既有实现的历史来源；仅有V15依据的数值与流程仍为待复核候选。

## 角色事实与场景事实

Game拥有接取/目标/交付/奖励、追踪偏好与长期角色事件进度；Map拥有NPC/目标可见性、生命周期、距离和自然死亡/事件事实。NPC服务器菜单和任务窗口保存可信上下文，客户端索引不能绕过原窗口、目标或任务资格。

普通任务复用当前Catalog、条件/能力、公共库存/经验/货币/快捷栏及固定奖励计划。奖励绑定实际领取角色与原自然来源，不在每个任务另写扣物/SQL或用任务ID白名单放行。复杂脚本、源神奖励、跨图及场景图分支按真实能力保留边界。

功能奖励通过通用FeatureRewards接入原结算：当前资料RewardItem为type119宝玉时，和物品同批授予持久weapon-gems功能，不改客户端原脚本、不加任务ID特例。已交付角色从内存Completed历史补功能，既有奖励保留；当前3242结算、防重与历史补齐最小组通过，部署/保存/实机分别见[宝玉接入记录](../history/implementation/combat/weapon-jade-integration-20261017.md)。

放弃任务接入当前C59378操作5，不要求NPC或原任务卡窗口。Game按当前资料规划Active/Ready清理，经原共同完成后发布库存通知、目标清零和任务状态0；保护已交付记录/奖励、其它任务和共用道具/Buff。可归属场景来源转终态，退休凭据与异步保存前缀一起保留，允许放弃后立即重新接取而不恢复旧回调。禁止标记、资料缺失和未完成传送有可见拒绝反馈。工具/药剂/采集及场景来源、开发PG保存重载最小组通过；用户授权后**五服务已更新**，准确运行文件/身份/端口/健康已核，真实列表/追踪消失、Map效果和连续重接仍待实机。详见[放弃任务公共生命周期](../history/implementation/quests/quest-abandon-public-lifecycle-20261016.md)。

## 当前公共流程

接取/交付在Game角色turn重新核前置、NPC/窗口、物品/经验预算与奖励容量；涉及Map时准备真实实体/场景结果，共同完成后发布窗口、状态与奖励。Archive异步保存任务状态、消费、所得和后继事件同一前缀；严格来源沿持久根，不因ACK丢失重复奖励。

交付同时处理目标必需扣物和独立回收列表。当前C_Mission原列23按物品／数量对映射为服务端回收候选，既有完成生命周期曾参考V15，保留为待复核候选；C表不当准确S端定义，原SQL列与字典仍保留unverified。回收取本人主包实际持有量与资料上限的较小值，缺量不阻断交付；先扣目标、再回收、后发奖励，腾位并保护本次同模板奖励。所有结果共用原角色资产提案和保存前缀，重复交付不再结算。未知物品或坏参数保留诊断。

已交付任务遗留道具仅允许显式选定角色／任务补收，要求Completed且不与当前活动任务引用冲突，复用独占资产owner和公共消费；不重放奖励、不在登录时扫描历史任务删物。当前客户端资料919个非空回收列表中914个通过列表校验，不代表914条完整任务验收；5条资料缺口和额外仓库范围仍待处理。最小组包含实际3235和开发PG保存重载，发布与实机边界见[回收记录](../history/implementation/quests/quest-completion-item-cleanup-20261016.md)。

击杀、物品持有、NPC交谈/转交、穿戴及采集等已映射目标使用当前PMS键，不拿脚本slot或数据库自增id充网络目标。主包持有量不混入装备/仓库；未知目标家族返回诊断。完整PMS宽度、窗口与枚举见[任务协议](../protocols/quests.18.0.1.58.md)。

打开NPC后，唯一符合条件的ItemGiven/ItemGot步骤直接执行原公共转交提案并进入完整任务对白；多个候选以任务名选择，保留普通菜单，避免误交。原DialogueId放S19722 header交由客户端解析富文本，不能用完整对白充菜单标题。消费/创建、目标和通知继续共用原资产提案，已完成步骤恢复普通商店/任务入口。3240三人送物、1079收物及真实同NPC多任务、满包/防重最小组通过；用户授权后**五服务已更新**，196个完整文件/身份/端口/健康已核，镜头/分段/翻页待实机。详见[NPC直入任务对白](../history/implementation/quests/quest-npc-auto-dialogue-20261016.md)。

## 初始化、追踪与工具

无参数NPCTalk是接取后回报目标：既有实现以历史V15接取生成器为来源派生计数1，该业务映射仍待当前依据复核，纯回报任务立即Ready，混合任务仍检查其它目标。当前客户端状态3不绘制独立NPCTalk行，状态4才显示交付NPC回报行；不能只补PMS包冒充目标已显示。已有活动任务缺失/0的派生计数经原内存刷新修复，入场资格turn在构建追踪帧之前执行，重复刷新不重放奖励或推进版本。3227/3241及混合目标最小组、增量编译和4文件reuse通过；用户授权后**五服务已更新**，完整文件/身份/端口/健康已核，真实回报行和寻路待实机。当前消费者／历史V15调用链及边界见[回报目标追踪修复](../history/implementation/quests/quest-npc-report-trace-20261016.md)。

入场用S18443安装历史、进度、禁用及追踪，再完成MigrationDone并在UI可用时通知S13039；日常只发准确增量，不反复以全量F覆盖十槽。C63028追踪偏好由Game异步保存，显式清空与旧档缺省区分，交付/禁用清理任务。发物先于任务状态通知，快捷道具按钮按真实主包数量呈现。

追踪栏的物品行绑定客户端背包持有量，不能用任务列表PMS更新代替。公共库存发布补主包S52719绝对数量通知和S8831旧模板删除通知，覆盖新增、叠加、替换、扣物；S17962安装格子后再通知仍持有物品，完整删除先保留旧模板身份。当前客户端消费者已核清，修复前最小模型能复现“背包正确、追踪0”，修复后通过；五服务已更新，单角色原生链路收到准确羚羊血槽位的S52719数量1、2及PMS1、2。通知收包与真实追踪UI分别验收，当前画面仍待用户稍后确认；源码/发布/实机状态见[追踪物品通知记录](../history/implementation/quests/quest-trace-item-notifications-20261016.md)。

目标工具与自身道具复用纯准备技能壳；开始不提前扣物、移除目标或记完成，到期复核位置/HP/控制/原实例及准确actor incarnation后共同结算。移动/受伤/死亡/目标失效会取消；S63186清准备。15个合格定义的最小规划通过不能扩为整类Map时钟/真实UI验收。

采集复用原准备/时钟/打断及公共死亡、生成器链。五服务补齐type2加模板bit18类别的自然来源登记，按精确完成者发送TaskOnly事件；Game不再强制查询普通怪物奖励，任务掉落、内存目标刷新和库存追踪通知继续共用原资产入口。实际Map入口36点乘两种技能72例及其中10例当前任务入包/Ready/通知/防重最小验证通过，普通怪物奖励缺口仍严格拒绝。用户授权后**五服务已更新**，最终身份/端口/健康及完整依赖已核；首次Map冷启动10秒超时经正常退休并调整本机启动预算后恢复，原失败保留。跨进程采集玩法及真实动作/进度条/连续采集待验，满包转地面后的手动拾取目标刷新另待补齐。详见[采集自然来源修复](../history/implementation/quests/quest-gather-natural-admission-20261016.md)。

## 场景图、传送与缺口

任务传送准入按规范落点相交区域核对所需控制器，实际跨区继续走原资格。生成器人口与完整生命周期分开；未知钩子保留来源，严格Qualify继续拒绝未闭合图。群体/生成器Buff、脚本清怪、指定生物仇恨、援军攻击/技能、出生效果、视听通知和固定跟随物清理复用公共场景与效果生命周期，原批依据见[副本公共事件](../history/implementation/quests/quest-dungeon-public-events-20261017.md)。

最新[正常击杀闭环修正](../history/implementation/quests/quest-dungeon-normal-chain-20261017.md)撤销原28/29为NPC交互钩子的错误映射：1001/203按出生动作列表/模式的服务端候选处理，合格单动作模式1经当前模型动作和S25361呈现，未知模式保留诊断；不触发同号对白或事件。7022护血到阈值后在原HP提案内撤销本实例，执行公共End及资料子效果，取消不生效、重复提交不重复推进；该算法属于当前资料驱动的本地候选，未宣称官服算法。

当前S622的80个根可编译、17个人口控制器成立。三组直接相关最小复现通过：真实正常普攻击杀且保留死亡归属，原201及效果生产256沿38个Map有序步骤执行群体效果/清理/跟随出生/同图落点；实际出口gateway2/root101条件成立后，经公共角色传送规划返回，真实NPC身份下3243领奖、重复交付拒绝、3244接取与原后继事件出箱。另验81%→41%→1%→致死、29%子效果、防重/Abort、多玩家与传送准入。实际S622只授予1%护血，没有伪造81%/41%生产来源。组件驱动替代了RPC与物理行走，未验真实客户端播放、连续寻路、跨进程共同完成与重登恢复；不算完整通关或全任务接通率。用户随后授权[五服务完整更新](../history/deployments/quest-dungeon-five-service-deploy-20261017.md)，196个完整文件/hash一致，五服务Ready、端口及HTTP健康已核；无DDL或角色数据补丁，真实玩法待验。原失败与前批[传送准入](../history/implementation/quests/quest-mission-transfer-admission-20261017.md)记录保留。

实际任务接取后续发现[传送原时间丢失](../history/implementation/quests/quest-transfer-capture-time-20261017.md)：任务事实→内存效果上下文未传Map捕获时间，PlanMemory重新采时使严格准备被拒。公共接取/交付效果现沿用原OperationId/CapturedUtcMs，Map校验保持；新增真实Map输入→3243规划→参与者准备最小复现修前失败修后通过，时间+1ms/实例/落点变更仍拒绝。五服务已再次完整更新、196文件/hash及认证Ready/端口通过；实际客户端进入及后续仍待实机，不用旧组件通过代替准备通过。

S622首领41165奎达的[体型与护血施法资格修复](../history/implementation/quests/quest-boss-scale-guard-20261018.md)已完成源码：模型后缀按成对候选保留，`M071010$150`映射相对倍率1.5；113181等7022效果有真实生命周期归属时允许通过技能等级/时长资格，原伤害锁血保留。必要生产增量编译0/0、8选定文件reuse通过；未运行旧夹具，真实角色画面/施法待验。正常更新被旧Map的Buff显示故障/退出未完成阻断，Map RecoveryRequired、Gateway/Login/Game排空；用户选择“先保留现状”，源码修复尚未上线，旧进程保留且新准入暂停。

角色事件进度由Game固定，Map执行真实图步骤与动态对象变化；credit、FIFO/hash、防重与共同完成统一接线。传送复用旧场景退休、新票据/固定目的地/到达确认，不把延时根排队当所有效果完成。未知条件不得删除后当无条件任务运行。

普通奖励、死亡掉落和经验增长复用公共来源与资产入口；拾取的地面claim属于Map，Game入包和保存确认分别记录。复杂图、异常中断、重登/跨图追踪、连续交付及客户端动作观感按最新记录待验，不能因首任务曾通过宣布全任务可玩。

## GM任务重测

GM角色详情提供通用重测预览与执行：选择重新接取的起始任务，可指定必须已经交付的保留前置。按当前Catalog的If_FMS依赖递归包含后续（含OR及open条件），清理已有任务进度、目标、相关追踪、禁用分支、任务/道具来源场景图、可归属事件回执、Buff和冷却；主包任务道具经公共消费入口回收。未来未开始的任务不写入伪造状态，不重放接取或奖励。

执行要求角色离线并完成保存。Game经typed Archive操作，在同一PG事务重算预览指纹、锁定角色资产版本并推进owner epoch，固定操作单号保留提交回执；过期预览和同单改参数拒绝。共用道具/Buff的其它活动任务、未归属来源、未完成传送或任务道具与保留奖励模板重叠会阻断并显示原因。奖励、经验、等级、货币、源神和位置保留；此入口不是完整角色回滚，也不推断任意脚本隐藏依赖。

通用依赖与开发PG最小组已验证，五服务/GM已更新，角色191已实际重置到3234已交付、3235未接取并清理已有后续3236；重登后的游戏接取、动作及连续交付仍待实机。操作证据及其它待集中测试范围见[重测记录](../history/implementation/quests/gm-quest-retest-20261016.md)。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [five-service-game-quest-chat-gm-business-20261015](../history/implementation/services/five-service-game-quest-chat-gm-business-20261015.md)
- [five-service-cross-map-event-integration-20261015](../history/implementation/services/five-service-cross-map-event-integration-20261015.md)
- [quest-reentry-initialization-20261015](../history/implementation/quests/quest-reentry-initialization-20261015.md)
- [quest-reward-owner-binding-20261015](../history/implementation/quests/quest-reward-owner-binding-20261015.md)
- [quest-tracker-live-refresh-20261015](../history/implementation/quests/quest-tracker-live-refresh-20261015.md)
- [quest-tracking-preferences-and-quick-items-20261016](../history/implementation/quests/quest-tracking-preferences-and-quick-items-20261016.md)
- [quest-target-tool-preparation-20261016](../history/implementation/quests/quest-target-tool-preparation-20261016.md)
- [quest-completion-item-cleanup-20261016](../history/implementation/quests/quest-completion-item-cleanup-20261016.md)
- [gm-quest-retest-20261016](../history/implementation/quests/gm-quest-retest-20261016.md)
- [quest-trace-item-notifications-20261016](../history/implementation/quests/quest-trace-item-notifications-20261016.md)
- [quest-gather-natural-admission-20261016](../history/implementation/quests/quest-gather-natural-admission-20261016.md)
- [quest-abandon-public-lifecycle-20261016](../history/implementation/quests/quest-abandon-public-lifecycle-20261016.md)
