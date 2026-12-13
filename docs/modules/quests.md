# 任务、NPC与奖励

2026-12-14 [地图寻路传送石](../findings/social-travel-followup-20261214.md)：补当前C44970的地图NPC/怪物mode2，客户端XY只选原生物布置；沿既有实际Buff免费资格、传送石消费、同图位置重置/跨图到达，保留地图等级限制。右键传送石显示用法，不消耗或打开传送阵。必要检查及完整五服务更新完成，实际任务/地图寻路和重登待验；mode3/4等未核目标继续明确拒绝。

2026-12-13 [任务传送与到达交互修复](../findings/quest-navigation-key-combine-20261213.md)：接入新手优待Buff和实际传送石消费、NPC／怪物／ItemCollect规范落点及跨图共同出箱；SDK补偿同图追踪文字到达后单次对话／采集。已编译、轻检并更新五服务，实机与跨图后自动交互边界见记录；未推送GitHub。

## 剧情专用技能栏

2026-12-13 按V18剧情案例补入当前资源2139的公共消费者：保留六个槽位和空位，随实际效果实例授予/撤回临时施法资格，专用栏与普通快捷栏分离。当前S3648数组读器经MCP确认；原栏变化从提交后的场景状态发布，冲突来源整份拒绝。当前资料最小检查覆盖顺序、授予、移除、到期及空栏线格式；不将此项扩大为骑龙、变身和四色机关完整任务验收。见[本批记录](../findings/v18-source-adoption-20261213.md)。

## 骑乘时使用任务道具

2026-12-11 针对 Lv2.偷懒的伐木工人（3235）惩戒槌（30297）的骑乘使用反馈，Map 在目标工具／自身事件道具的目标捕获与共同操作预约之前，复用骑乘效果移除和场景发布入口解除坐骑。解除失败时拒绝本次使用并保留道具。已编译并部署，用户对本批整体反馈基本正常；未逐项记录每种道具和任务的验收。

同批修复已有道具先于任务视图加载时的追踪数量。重新入场在 MigrationDone 和任务初始化之后，为物品目标补发主包绝对数量；业务刷新在任务行更新之后通知相关物品，即使接取任务时库存没有变化也能刷新。补正非零背包组／槽位的通知地址顺序（Kind, Group, Slot），定向复现使用组4槽7验证；计数合并主包持有量，排除装备和仓库，不补发道具或重放奖励。当前 Data 定向回归覆盖数量和入场顺序。

后续研究和接入遵守[V15参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)。本页保留既有实现的历史来源；仅有V15依据的数值与流程仍为待复核候选。

## 角色事实与场景事实

Game拥有接取/目标/交付/奖励、追踪偏好与长期角色事件进度；Map拥有NPC/目标可见性、生命周期、距离和自然死亡/事件事实。NPC服务器菜单和任务窗口保存可信上下文，客户端索引不能绕过原窗口、目标或任务资格。

[原生区域确认拒绝边界](../history/implementation/quests/native-gateway-refusal-boundary-20261018.md)修复C22457完整但未合格请求导致登录连接中断：结构读取与业务资格分开，自动node0的已证kind0/1只观察原Map边界来源，重复回报不创建新根，负哨兵槽位按当前signed32门统一。private55编译及新增内存Map组件组通过，覆盖loading FIFO继续ready、规范手动来源到Game后明确pre-admission拒绝、自动重复和严格坏结构。第八批production13已部署，五服务Ready且196文件一致，用户已确认正常进图并保持连接；真实2970出生点回报gateway4/root103/node0/kind0，精确观察到原已确认sourceSequence1。root103仅地名提示而无任务传送；这不替代重复已确认来源回放、真实传送或GUI视觉验收。S002生成器530等未知诊断独立保留，旧Map退出清理故障和恢复原证据见部署记录。

普通任务复用当前Catalog、条件/能力、公共库存/经验/货币/快捷栏及固定奖励计划。奖励绑定实际领取角色与原自然来源，不在每个任务另写扣物/SQL或用任务ID白名单放行。复杂脚本、源神奖励、跨图及场景图分支按真实能力保留边界。

功能奖励通过通用FeatureRewards接入原结算：当前资料RewardItem为type119宝玉时，和物品同批授予持久weapon-gems功能，不改客户端原脚本、不加任务ID特例。已交付角色从内存Completed历史补功能，既有奖励保留；当前3242结算、防重与历史补齐最小组通过，部署/保存/实机分别见[宝玉接入记录](../history/implementation/combat/weapon-jade-integration-20261017.md)。

放弃任务接入当前C59378操作5，不要求NPC或原任务卡窗口。Game按当前资料规划Active/Ready清理，经原共同完成后发布库存通知、目标清零和任务状态0；保护已交付记录/奖励、其它任务和共用道具/Buff。可归属场景来源转终态，退休凭据与异步保存前缀一起保留，允许放弃后立即重新接取而不恢复旧回调。禁止标记、资料缺失和未完成传送有可见拒绝反馈。工具/药剂/采集及场景来源、开发PG保存重载最小组通过；用户授权后**五服务已更新**，准确运行文件/身份/端口/健康已核，真实列表/追踪消失、Map效果和连续重接仍待实机。详见[放弃任务公共生命周期](../history/implementation/quests/quest-abandon-public-lifecycle-20261016.md)。

## 当前公共流程

[圣城前公共链与真实新号旅程](../history/research/impact/quest-holy-city-completion-20261018.md)补双参数指定NPC对白、AreaTravel区域事实、Mall共享奖励与效果来源临时技能。定向组件重放覆盖198条双参数对白任务、116个区域目标和347个完整2301图；40983可创建，45400仍有未映射实例参数。未知演出图保留诊断，区域进入信用独立于演出可执行性。源神注魂的真实提交/持久槽位/教学26、施放来源和次数型技能2006均已接公共入口；次数由真实Start消费，资源拒绝、准备取消或事务重放不重复扣。已耗尽的技能由Map准确快照撤回，不能由仍存在的Buff重新生成。实际账号拥有列表为空时拒绝注魂正例，不能虚构源神来源。

[正延时演出循环](../history/implementation/quests/scene-event-delayed-cycles-20261018.md)允许不扩张的有延时闭环，逐轮重检原条件，复用共同图步骤、期限及正常场景退休；零延时、扩散或不足以界定生命周期的循环保留诊断。原值传送54采用明确的服务端本地路由候选，原地图/区域/落点资格和位置出口保持。上述公共链已随[完整服务端更新](../history/deployments/quest-holy-city-completion-20261018.md)发布，不代表完整任务或GUI验收。真实新角色2969已正常交付11条任务并接取3243，继续本职业30条链至Map613教皇10451；不借用御神兔的奖励和任务状态。

[原始前奏审计](../history/research/impact/quest-eudemon-preface-audit-20261018.md)保留当时3243→3244→3245→3246→3247→3280→3248的缺口和真实角色状态。当前阶段跟随、奖励/教学与运行回退已由下节“新手功能开放与永久奖励”及其实现/发布记录替代；原第三坐标6.5301仍不写入S64633的epoch，落地GUI另验。

最新实机故障为接取3244传送后不能移动：[S44113位置标识冲突](../history/implementation/quests/quest-transport-motion-epoch-clobber-20261018.md)确认前版Stop零尾覆盖S64633的新标识，形成旧移动拒绝/重同步循环。已统一修复同图/原生NPC传送、观察器自身停止/重同步、死亡/复活及world-effect强制动作的标识生产；六文件reuse、必要编译与御神兔真实历史的原生包消费/实际ZoneSceneRuntime最小模拟通过，五服务再次完整更新，196文件/九端口及健康已核。当前任务保留，重登移动和动作后继续移动仍待实机；前版只验证世界输入的离线结果不作为完整移动链通过。

当前实机边界：用户最新确认3244应在**接取后自动传送**，追踪点击走路符合此需求。抓包目标378.25/499.75是路径中间点，上一版按NPC终点匹配的本地策略已撤回，失败、部署与取证保留在[旧记录](../history/implementation/quests/quest-scripted-navigation-20261018.md)。角色原event33已完成，不自动重放根、奖励或更改实际任务历史。

[接取任务传送](../history/implementation/quests/quest-accept-position-reset-20261018.md)修公共同图ScenePlayerTransport出口：原接取MC延迟事件照常派发，共同位置提交后发当前Impact S64633自身控制器重置与Stop，替换不足以重置控制器的S65238位置确认。Map位置重置标识随准确演员事实进入Game规划/共同校验，阻止传送前遗留C46982把落点覆盖回旧位置；普通移动仍留Map，无新增逐包PG访问或轮询。SourceMode只保留原值，53官服语义未确认；每次重置标识递增为显式本地防旧包策略，非官服算法确认。编译、最小验证、部署及实机边界见该记录。

[免费任务NPC传送](../history/implementation/quests/quest-npc-free-transport-20261018.md)接当前共用C44970的NPC类别0：核本人Active/Ready和当前任务关联NPC，按Parameter1201低于50级免费、不扣券；落点来自同图友好NPC原布置，经原Game/Map共同位置变更及异步Location保存。无任务ID例外；跨图、其他导航目标与收费模式仍拒绝。真实御神兔3244只读提案/负例、必要编译和6文件reuse通过，五服务完整更新并认证Ready；专用入口实机待验，追踪文字仍走普通寻路。原静态券引用缺失不作为已确认客户端故障，客户端与规范库未改。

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

2026-10-18用户实机反馈采集成功后仍显示红色“技能 采集 取消”。现代Map与兼容Zone出口此前在成功路径也发送S63186 reason0；当前协议代码已记录该原因触发TextIndex155取消通知。两处现仅在中断时清准备，成功由既有S16863终止动作释放原生准备状态；任务结算与公共死亡/奖励链不变。Map/Game必要增量编译通过；未部署，本次客户端正常结束、动作释放及连续采集待集中验证。旧成功包序记录保留历史，不作为当前行为。

## 场景图、传送与缺口

场景[演员公共生命周期](../history/implementation/quests/scene-script-actor-lifecycle-20261018.md)新增RebornDialog、RebornPatrol、RebornFaceDir：固定演员与人口控制依赖分开，仅场景有明确Reborn控制引用的合格友好演员接人口；引用出生点再解路线，真实到达才生产后继；独立当前S50128转向不伪造移动。动作沿实际出生身份、Map预约和共同完成；待出生等待，缺失演员诊断，明确清理后的空人口记录原来源。效果事件准备递归覆盖Once/End/周期child与护血子来源；113297→113298→11074/410真实存在，但410不触发失败308。新增最小组/部署与GUI边界见记录，不由宏注册推断完整通关。

[任务入口演出run](../history/implementation/quests/quest-script-run-lifetime-20261018.md)按真实已接受传送分支、当前任务CheckBuff目标与同图合格自动演出入口选择独立来源实例；同来源固定、普通新入场新namespace，完整隔离状态/演员/巡逻/死亡子源，保留共享地图连续成果。该策略是当前资料的显式本地候选，入口仍需实际行走跨入几何；无人实例在准确退休和无未决后停止计时推进，缓存有明确容量。必要构建与唯一两轮SharedScene来源/巡逻/死亡生产/冷worker组件已通过，原少一world turn的测试失败保留；尚非真实重入通关验收，正常中途断线的未完成玩家图续跑另保留边界。

113298持有者的[施法公式资格公共缺口](../history/implementation/combat/scene-event-spell-formula-qualification-20261018.md)按1076/1077/1078真实typed消费者整类补齐；资格不重新排队场景根，合法3秒NoMagic继续拒绝且不消费资源，到期才恢复起手。当前规范代表/负例及保存副本最小复现已通过；发布与真实后续战斗另记。

[Map609场景公共状态和世界演出](../history/implementation/quests/scene609-state-and-world-effects-20261018.md)补变量比较/加减/随机的共同释放、规范位置FX的S18972原生创建/删除及场景期限、selector16效果移除候选、显式非战斗type4脚本人群和无源速度Patrol拒绝。电影回报先准备完整callback闭包，不提前执行；实际原生单槽来源与运行部署另记。双死亡702计数及世界FX实际Refresh最小组通过，完整电影/正常战斗至NPC恢复仍按旅程核验。

任务传送准入按规范落点相交区域核对所需控制器，实际跨区继续走原资格。生成器人口与完整生命周期分开；未知钩子保留来源，严格Qualify继续拒绝未闭合图。群体/生成器Buff、脚本清怪、指定生物仇恨、援军攻击/技能、出生效果、视听通知和固定跟随物清理复用公共场景与效果生命周期，原批依据见[副本公共事件](../history/implementation/quests/quest-dungeon-public-events-20261017.md)。

最新[正常击杀闭环修正](../history/implementation/quests/quest-dungeon-normal-chain-20261017.md)撤销原28/29为NPC交互钩子的错误映射：1001/203按出生动作列表/模式的服务端候选处理，合格单动作模式1经当前模型动作和S25361呈现，未知模式保留诊断；不触发同号对白或事件。7022护血到阈值后在原HP提案内撤销本实例，执行公共End及资料子效果，取消不生效、重复提交不重复推进；该算法属于当前资料驱动的本地候选，未宣称官服算法。

当前S622的80个根可编译、17个人口控制器成立。三组直接相关最小复现通过：真实正常普攻击杀且保留死亡归属，原201及效果生产256沿38个Map有序步骤执行群体效果/清理/跟随出生/同图落点；实际出口gateway2/root101条件成立后，经公共角色传送规划返回，真实NPC身份下3243领奖、重复交付拒绝、3244接取与原后继事件出箱。另验81%→41%→1%→致死、29%子效果、防重/Abort、多玩家与传送准入。实际S622只授予1%护血，没有伪造81%/41%生产来源。组件驱动替代了RPC与物理行走，未验真实客户端播放、连续寻路、跨进程共同完成与重登恢复；不算完整通关或全任务接通率。用户随后授权[五服务完整更新](../history/deployments/quest-dungeon-five-service-deploy-20261017.md)，196个完整文件/hash一致，五服务Ready、端口及HTTP健康已核；无DDL或角色数据补丁，真实玩法待验。原失败与前批[传送准入](../history/implementation/quests/quest-mission-transfer-admission-20261017.md)记录保留。

实际任务接取后续发现[传送原时间丢失](../history/implementation/quests/quest-transfer-capture-time-20261017.md)：任务事实→内存效果上下文未传Map捕获时间，PlanMemory重新采时使严格准备被拒。公共接取/交付效果现沿用原OperationId/CapturedUtcMs，Map校验保持；新增真实Map输入→3243规划→参与者准备最小复现修前失败修后通过，时间+1ms/实例/落点变更仍拒绝。五服务已再次完整更新、196文件/hash及认证Ready/端口通过；实际客户端进入及后续仍待实机，不用旧组件通过代替准备通过。

S622首领41165的[体型/护血资格前批修复](../history/implementation/quests/quest-boss-scale-guard-20261018.md)原故障保留。最新[御神兔真实协议闭环](../history/implementation/quests/quest-existing-role-protocol-20261018.md)已用角色2807原持久身份，经真实五服务完成普通位移/六种技能伤害、正常击杀、死亡事件/出口、NPC3243交付及3244接取，正常释放后确认3243 Completed、3244 Ready。公共碰撞候选仅按相同NIF/尺寸、完整同源主辅图选择，原动态阻挡保留；宝玉加入共同完整装备范围，修复抽中耐久时的技能误拒，真实库存未提交提案通过。无新夹具、任务重置或GM击杀。体型原1.5发包已确认，用户仍反馈偏小，画面问题未解决；中段冷恢复检查点待补。第二次更新的Game/Map启动超时及正常排空失败记录保留；用户明确授权后恢复五服务，认证Ready、196个运行文件/hash、端口和HTTP健康已核。御神兔实际重登收包及持久状态均确认3243 Completed、3244 Ready，正常断线后Archive Confirmed释放；本次未重复领奖或推进后续。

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


## 新手功能开放与永久奖励

当前[前奏公共能力](../history/implementation/quests/quest-preface-capabilities-20261018.md)接RewardEudemonLevel阶段/最低等级、RewardAddElf直接伙伴键候选、MC get_spell永久技能、阶段0跟随演员，以及实际喂食6/强化升级27的TeachingComplete生产。教学回执C49721本身不授予完成；注魂26没有生产者，整任务继续返回诊断。旧完成历史只补永久功能/来源，不重发普通物品、经验、货币或事件。

当前原值与消费者确认：3249破碎的石碑奖励11149鸵鸟比比斯，5个type41任务奖励定义共享公共入包和骑乘Catalog；Parameter1354=3252完成开放副本入口（主城/野外），全局200开启初始命运轮回塔。入口显示不等于对应副本/塔玩法完成。到圣城3259/教皇10451的区域、多段对白、40983资料和2301临时技能仍有缺口，详见记录。

本批正常完整发布五服务，196文件/健康匹配，御神兔按授权回退为3242完成、3243未接并清理原3243..3246来源，等级17/经验/货币/库存完全保留；[发布与回退证据](../history/deployments/quest-preface-capabilities-20261018.md)。源码、分离规划器/Map最小组与GUI分别记录，未把18宏家族审计或Ready当完整通关。任务同图S64633后改用当前S44113 mode110地面/模型重定位，epoch不变；实际落地仍待GUI。

[新角色传送规则跟进](../findings/newbie-guild-travel-20261214.md)：本地1–49级创建起授予实际新手优待Buff，50级移除；收费入口仍核实际Buff或扣石。SDK显示原生勾选选项并按用户要求优先发送近距离目标传送请求，服务端仍核实际任务/目的地/状态与收费；窗口3确认仅关闭已打开的信息窗。新手Buff已实机确认，传送与确认窗待验。
