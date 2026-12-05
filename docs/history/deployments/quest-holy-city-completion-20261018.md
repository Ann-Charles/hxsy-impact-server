# 新手村至圣城公共链运行更新

2026-10-18，本批仍在进行完整协议旅程；本文只记录实际运行切换。源神注魂、区域进入、定向对白、Mall任务奖励、临时技能2301/2006与延时循环事件的源码/候选/验证范围见[研究记录](../research/impact/quest-holy-city-completion-20261018.md)和[循环事件记录](../implementation/quests/scene-event-delayed-cycles-20261018.md)。

## 第一批切换

当前开发环境按默认部署授权执行；本号旅程另获用户无人值守测试及必要重启授权。账号5537、角色2969在切换前正常Close，Archive Confirmed；保留3243 Active、Map622首战前位置。御神兔2807重测节点和已有奖励未重置。

必要生产依赖图构建0警告0错误。前两次NuGet临时锁故障、工作区doctor、恢复构建原日志全部保留；构建脚本改为工作区内独立临时目录并避免MSBuild节点复用。62个选定生产源文件及规范库语义字段复用检查通过，不运行全量测试。

旧五服务首次正常排空，全部forced=false、unresolved=0；GM随后使用已准备的完整构建恢复。静态库只执行本次需要的C_Level原80语义迁移，实际改名1列为`weapon_infusion_slot_expert_level_requirement_raw`；字典、原生证据、导入和消费者同步，原始字节/ID未变。本批无新增PG结构迁移、业务数据探针或全库备份。

完整构建及依赖已经复制，认证build pins同步。修复启动问题后的运行状态：

| 服务 | PID | 实际状态 |
| --- | --- | --- |
| Archive | 39800 | authenticated / Ready |
| Login | 27560 | authenticated / Ready |
| Game | 43064 | authenticated / Ready |
| Map | 6052 | authenticated / Ready |
| Gateway | 1792 | authenticated / Ready |

196个运行文件逐项与选定完整构建SHA-256一致，Gateway6545–6548均由该Gateway监听；内部认证及健康由管理器核实。相关状态、源/运行文件比较与原始控制结果保留于`work/logs/20261018/quest-holy-city-completion/`。运行恢复不等于任务全程或GUI验收，旅程继续同号3243。

## 第二批切换与区域确认选择迁移

第二批复用已完成的定向组件记录，仅做必要完整生产依赖图增量构建；`production-build6.log`为0警告0错误，`reuse-batch2.log`记录77个选定生产源复用检查通过（本批未再查语义字段）。第一批启动取消缺口的公共修复、C22457原生区域确认及固定分支选择持久化均已包含在本次完整构建。

C22457将实际几何、原root/selectedNode/activationKind及唯一满足角色条件的根分支固定到同一场景源，重放与每turn继续核原选择；带选择来源不经过会丢字段的compact queue。3255 Active、3255已完成但3256未完成、3258 Active是同一入口的不同分支，不能按整图唯一目的地处理。相关最小组为`native-gateway-replay2.log`，仅组件，不等于真实过门。

角色正常Close、Archive Confirmed后，旧五服务正常排空；随后只执行本次专用`upgrade-quest-gateway-selection`结构升级。`gateway-selection-migration.log`记录选定业务schema的`character_scene_event_progress.native_gateway_selection`单列及必要约束/comment安装成功，已有场景来源保留；没有重复执行全库资产升级。迁移成功是实际DDL证据，选择的真实提交、重登录恢复与11074正常战斗仍需对应旅程证据。

具体停服节点是角色2969首领正常击杀后的3243 Ready、已Confirmed释放；旧五服务全部forced=false/unresolved=0。未再次运行前次C_Level迁移。部分启动取消的公共源码随本批更新：独立startup token只取消尚未完成的启动等待，真实starting仍必须settle后才能Drain；Game/Map长期业务lifetime及运行配置重载不使用可取消的启动等待token。实际Map配置RPC永不ready、启动观察超时、正常down、未结束的原startup cleanup不能宣称Drained，以及真实Map/RPC资源退休和Active不取消最小组通过。原失败记录继续保留。

2026-10-18 17:54，完整构建和依赖复制并启动后的运行身份如下；`deployed-status2.json`中五服务均authenticated / Ready、Active，未决归属为0。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 31576 | a5dc708e-3065-49d7-9b2e-f32dfaad82fc |
| Login | 10884 | 6e0c8980-49b2-4e83-bcc7-b58be6bd5575 |
| Game | 37604 | 1a5829f1-4fad-4630-8330-9361372cb78d |
| Map | 28636 | 823b4c71-8039-478b-8d3f-aee8a483d46a |
| Gateway | 18000 | 645b450d-0e47-42c4-8b8b-93b377337d00 |

`deployed-runtime-files2.json`记录196个运行文件SHA-256全部与该完整构建一致；Gateway6545–6548监听及内部认证/健康已核对。原始停服、DDL、配置、复制、启动和状态分别保存在同目录`fleet-stop2.log`、`gateway-selection-migration.log`、`fleet-configure2.log`、`fleet-deploy2.log`、`fleet-start2.log`与两个`deployed-...2.json`。实际Ready和文件一致不代表任务链或原生客户端已验收；Archive当时仍有1项Pending，未将它写成全部业务队列归零。

GM已复用完整构建恢复。该批不含当时尚在实现的S11074 Reborn对白/巡逻/朝向及护血子来源递归准备；未部署的能力不能用上述Ready替代验收。

更新后真实第14轮已从持久3243 Ready走原exit101回Map2、正常NPC领奖；3244实际自动传送到Map2(557.125,231.375)、epoch1，3245至3247正常领奖，源神7实际入队。蓝球只确认stage0出生1次、移除1次及持久阶段0→3，`fourteenth/frames.json`与`feature-events.json`没有蓝球移动帧。旧driver采用瞬移式位置报告，不能证明真实连续步行或蓝球跟随移动；后续driver按原生速度分段推进后另行验证。3280当时等待正常召回/自然脱战后喂食，未放宽战斗门或重复发物；该轮已Confirmed释放。整条30任务旅程继续，尚未完成圣城教皇。

本次证据更正保留原始帧、步骤与失败记录；此前“stage0跟随出生/移动/移除及后续移动通过”的文字误把出生/移除和位置受理扩大为移动验收，现按上述边界更正，不改写原始证据。

## 保留的第一批启动失败与恢复

第一次新服务启动时，本批两条RMI注释错误使用了不兼容的JSON键和枚举，Game在严格`RmiCatalog.Load`校验被拒，Gateway未开放。已修正为既有implementation/unknown字段结构，实际版本绑定RMI Catalog单组复现通过；没有降低加载校验。

该错误同时暴露Map部分启动等待的旧取消缺口：Game组合已失败，Map启动观察超时，但实际等待Game配置的任务未终止；正常down依旧等真实starting，120秒后保留RecoveryRequired。原错误、启动/排空根和完整日志保留，未改成正常停服。

根据本轮无人值守且可必要重启的授权，核对尚未开放Gateway、测试角色预先Confirmed、Map原实例`e0082f44-f1d5-421c-b2cc-f1590060551a`、PID34568、原启动ticks、命令行和RecoveryRequired后，仅终止该失败Map。管理器将其原始状态登记crash-retired（safelyStopped=false）；其它peer随后正常排空。没有清除角色owner、伪造Committed/Confirmed或修改进度。修正注释后用原完整构建重新启动成功。

对应受控恢复记录为`startup-map-recovery.json`、`startup-map-crash-retirement.log`和`startup-peer-normal-stop.log`。部分启动的独立取消及真实清理公共修复另补源码和最小复现，未因此声称上述旧二进制能够正常结束失败启动。

## 第三批演员生命周期更新

第16轮同号已正常Close、Archive Confirmed后更新；3280和3248正常交付，3249处于活动状态，已有任务、库存及御神兔重测节点保留。`production-build7.log`完整生产依赖增量构建零警告零错误，94个选定源文件复用检查通过。首次轻静态入口遇本机uv全局缓存权限失败的原日志保留；使用既有工作区缓存重试后通过，不降低检查或删除全局缓存。

旧五服务按正常顺序排空，全部forced=false、UnresolvedOperations=0。没有新增或重复执行任何DDL；刷新build pins后复制完整构建及依赖。18:19第三批五服务均authenticated / Ready，身份如下：

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 13340 | 4f7659a6-9b35-416e-977f-7351321674a4 |
| Login | 19968 | 917b4164-b3ba-4546-8ab7-925fbc463085 |
| Game | 40916 | 017589f8-e8ae-434b-a455-5ec6a08276d7 |
| Map | 41896 | bc8312f4-c237-4a5f-9cdc-516ba00fc598 |
| Gateway | 32028 | 5cf9cd67-5b44-4540-bf88-59ebdaf9da09 |

`deployed-status3.json`与`deployed-runtime-files3.json`核实196个运行文件逐项与完整构建SHA-256一致，Gateway6545–6548全部由本实例监听；GM复用已准备构建恢复。操作原文为同目录`fleet-stop3.log`、`fleet-configure3.log`、`fleet-deploy3.log`、`fleet-start3.log`及GM日志。

本批包含S11074三种演员宏、脚本非战斗人口及护血效果子图递归准备，依据和组件边界见[演员生命周期](../implementation/quests/scene-script-actor-lifecycle-20261018.md)。未因此宣布真实11074自然战斗、301出口或GUI已经验收。随后第17轮完成3249并取得坐骑，但装备时被公共属性类别拒绝；坐骑属性类别和Map609后段演出正在继续补齐，不包含于本批运行文件。

## 第四批坐骑类别与对白发布更新

角色2969在第17轮正常Closed、Archive Confirmed的实际奖励 checkpoint保持离线。只执行新增坐骑Owned重建和演员发布两个直接相关最小组，均通过；正常依赖测试构建`mount-publication-tests-build1.log`和必要完整生产增量`production-build8.log`均零警告零错误，不重复已通过旧组。4个修改生产文件轻静态复用通过，uv临时目录权限原失败及工作区目录重试均保留。

五服务再次正常排空，全部forced=false、UnresolvedOperations=0；本批没有DDL或任务数据补丁。完整构建及依赖复制并启动后，`deployed-status4.json`确认全部authenticated / Ready，`deployed-runtime-files4.json`确认196文件SHA-256一致和Gateway6545–6548监听。实际身份如下：

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 38684 | 1d98f81f-eac7-482d-844e-c47436c82918 |
| Login | 38780 | 492aaaeb-eed0-423c-8be6-0fde485e02ae |
| Game | 31092 | 3ac82158-a77f-4ab9-a13d-2e69e996933e |
| Map | 14880 | f33347fc-961b-4c0c-815d-f7a6fbc8a891 |
| Gateway | 43028 | adb862b8-be79-41f9-a5ad-eb70df37f61d |

GM复用本批完整构建恢复。`fleet-stop4.log`、`fleet-configure4.log`、`fleet-deploy4.log`、`fleet-start4.log`和GM原文均保留。本批含坐骑独立属性类别、同刷新出生后对白发布、精确Viewer及已完成的Audience13准入/动作小批；不包含仍在实现的Map609完整电影回传、变量和世界特效链。新号继续真实装卸/骑乘和后续任务；分离组件与运行Ready不当作这些入口已经通过。

## 第18轮真实战斗故障保留

更新后原角色正常C54095装备已有11149、C29313上/下骑，原生模型1010→0和移速8→10.4→8均成功；3250三处实际AreaTravel和正常交付完成。3251正常战斗已产生4个40329死亡及相关入包，随后10:36:39.7038435Z对真实新目标`0xC00001B2`的C31053在Map普通攻击Finalize计算抛出`combat-attribute-snapshot-unavailable-or-expired`。本次不是坐骑装卸拒绝或模拟器猜目标。

原栈是`MapRuntime.Costs.cs:315`无需Game耐久扣除的纯Map分支。reservation.Install及原trigger已进入安装后，完整伤害计算尚未完成；该路径无现成可证明安全的重放install委托，不能改成Abort或虚假Confirm。随后原连接presentation-lost，正常角色释放等待超时；第18轮原生frames/features已保存，未生成或伪造Confirmed after。此前已经持久的任务/奖励、当前未知攻击和未保存实时HP分别处理。

`combat-fault-status4.json`记录受影响Map/Gateway各1个未决、Degraded，其它三服务Ready且0未决；原实例/PID仍为上表，故障未以Ready覆盖。暂不重跑或接管该角色、不清owner、不把未知操作当成功。公共时点修复及真实checkpoint/fence恢复正在处理；正常停服若被该未知根阻断，必须保留RecoveryRequired并按实际崩溃恢复，不能冒称正常排空。

## 第五批电影回报、609后段和战斗时点更新

第18轮故障后的正常down确被原Map未决根阻断，`fleet-stop5-fault.log`及管理器原失败保存RecoveryRequired。核对第四批原PID、实例、启动ticks、命令行、运行DLL哈希和真实失败状态后，按本轮无人值守必要重启授权，仅终止旧Map14880、Game31092、Gateway43028；`combat-retirement-before.json`与`combat-retirement-exited.json`记录原身份及实际退出。管理器分别以crash-retired保留safelyStopped=false，未把未知操作改为成功或正常排空；Login及Archive均正常停止。没有直接修改角色owner、epoch、租约或回执。

必要完整生产增量`production-build10.log`零警告零错误，49.63秒。build9完成后补入的恢复单槽防重及RMI严格加载修正使旧构建不足以发布，因此本批只复用最终相关最小组，不重跑旧组。构建脚本将编译工作线程默认限制为2并恢复进程环境，降低共享电脑的编译瞬时负载；该设置不施加到运行服务。单独执行`upgrade-quest-client-trigger`成功，只增加`character_asset_state.pending_client_trigger`及JSON对象约束/comment；未重复前两批DDL。

本批包含普通攻击属性快照统一到已提交Map时点、609变量/世界FX/脚本人口、原始离开区域边沿、S8155→S37838→C30079电影回报和持久未完成影片恢复。对应clock复现、609 state6、gateway-boundary2、client-trigger-replay3已通过其各自定向范围；最终3个修改gateway源轻静态通过。具体原证据保留，不以完整构建替代真实玩法。

19:07至19:09窗口，刷新pins、复制完整构建及依赖后全部authenticated / Ready；`deployed-status5.json`及`deployed-runtime-files5.json`核对196个文件SHA-256一致，Gateway6545–6548监听，GM6580恢复。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 36732 | 92f41164-3208-440c-902d-4b8803370130 |
| Login | 30604 | b1c43125-7ce8-4a78-8cda-63e1c6b187f0 |
| Game | 29648 | d3b79c74-085f-470e-97cd-05c14185fab2 |
| Map | 42876 | 9e26d936-238c-4529-bf86-699b3e78c4af |
| Gateway | 4480 | b69d684a-fb42-44d4-bb56-5a8a503a9ca1 |

角色2969经独立恢复入口核对旧Game/Map确已退出和原租约自然到期，只用正常Archive加载接管epoch20→21，初始assetVersion389不变。实际原生S12767准入后没有Ready或玩法输入，立即正常Close，最终owner清空、saved/confirmed均3，ReleaseOwner实际Confirmed。`work/logs/20261018/newbie-quest-recovery/first`保留准入帧与before/claimed/after；旧未知Map根仍为crash-lost，未伪造旧根完成。之后才允许普通旅程复用该身份。

CPU峰值发生时没有进程采样，不能归因于某服务。五服务停止时实际整机约7%；第五批启动/恢复窗口8个约2秒进程累计时间样本中，五服务合计平均7.24%、最高13.11%（按12逻辑处理器折算整机百分比）。该窗口含启动/恢复活动，不能当稳定空闲值，亦不能据此排除未捕获尖峰。后续稳定空闲和实际战斗样本另留原件。

恢复角色正常Confirmed离线后，稳定空闲8个约2秒样本合计平均2.62%、最高3.63%；Map平均0.05%、Game1.21%、Archive1.34%。原件`fleet-cpu-idle5.json`记录每样本实际经过时长、服务PID/角色及前8个占用进程。Game启动窗口的GameConfigurationRead身份拒绝日志最后写于11:08:26Z，进入11:11Z正常玩法后未继续增长；不能把这段启动记录当作持续运行重试风暴。

第19轮3251实际普攻/敌方回击期间12个约2秒样本，五服务CPU合计平均3.40%、最高5.91%，原件`fleet-cpu-journey5.json`；这是正常单角色现有旅程采样，没有并发压测。仍未复现用户所述整机100%瞬时峰值，不能证明过去峰值必为编译、也不能把短样本写成无性能风险。构建限并发、五服务运行以及PG/GM/浏览器等其它进程分别看待。

第19轮原角色在本批实际完成3251、真实C58517/Teaching26注魂教学3252及对白3253，Completed增至23/30；原生C22457实际到Map11074后，driver发现其旧有“唯一Death producer”假设不足，未做玩法输入便正常Close并取得Archive Confirmed。这是driver推导待补，不是服务端交互拒绝；没有发10957、改HP或强制终结战斗。完整11074/609和最终圣城仍待继续，Map stderr保持0字节。

## 第六批运营发布与公式资格更新，按指令暂停

第20轮原角色在Map11074正常攻击55720，实际HP116910→109127。113298的3秒2055控制正常禁止施法；1076已有生产者且屏效已收到，但公式中性资格遗漏SceneEvent家族，原拒绝诊断为source-spell-modifier-consumer-unavailable。本批按准确槽位及typed命令补1076/1077/1078资格，保留NoMagic控制。driver也补真实Buff控制边沿等待；后加版本完成编译，未再次登录或继续任务。

用户报告dotnet持续高下载后，12秒TCP实际字节证实远程PG→Archive约1,147,382B/s、Archive→Game约1,466,415B/s。源头是商城2秒周期先取整表再比revision。本批移除共用运营快照周期发现，复用Archive host缓存和真实提交后显式发布，补GM/CLI及Map活动文件明确reload；并发通知按pending合并，不以新定时器兜底。详细实现及真实写入未验边界见[运营发布](../implementation/services/operating-snapshot-publication-20261018.md)。

共享私有构建48及50零警告零错误；operating-snapshot-proposal1和scene-event-formula3两个新最小组通过，其余已过组未重跑。46/47编译失败与formula1/2测试装配失败保留，未放宽生产约束来通过。16个运营相关server源及1个公式资格源轻检通过。最终必要完整生产`production-build11.log`零警告零错误，54.99秒，包含Gm与Compatibility修改入口；没有因部署再次编译测试项目。本批无业务DDL或任务数据改动。

角色第20轮已正常Close/Archive Confirmed后，本批按正常排空→完整复制→启动更新，旧五服务全部forced=false、UnresolvedOperations=0，无异常恢复。`fleet-deploy6.log`保留步骤，`deployed-status6.json`与`deployed-runtime-files6.json`核196文件SHA-256一致、原生6545–6548监听。实际身份如下，GM6580已恢复：

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 8484 | ff1d4538-7548-4799-8937-b324b1b55d8c |
| Login | 29800 | e169fd3c-ea9c-4314-b030-c990f02f1978 |
| Game | 5884 | 39a4be02-7839-4ac0-be7e-d52dda95e7cb |
| Map | 3084 | 64f8e6f0-17b3-47ba-b6f8-9c65079682b1 |
| Gateway | 37536 | aa0547c1-0187-4302-8ea4-bf6dafcaf4f4 |

修后同口径12秒空闲`tcp-estats6.json`中两条现存PG连接收/发均0；Game合计收240.55B/s、Archive合计收80.24B/s，为剩余控制观察等小流量，不再有商城持续MB级目录传输。`final-status6.json`再次核五服务authenticated/Ready且未决0。该结果针对空闲周期问题，不表示真实商品编辑、跨服务丢回执或全部客户端玩法已验。

按用户“做完手头这批先暂停”，旅程保持5537/2969、第20轮已Confirmed的23/30 Completed、3258 Active、Map11074。没有启动第21轮；3258正常通关、609电影回传/战斗、后续飞行与Map613/10451及1440仍待继续。原御神兔节点不变；已关闭的driver不在后台继续，保留服务正常运行。暂停不等于完整新手链完成。

修后另取8个约2秒空闲CPU样本，五服务进程合计平均0.02%、最高0.06%（12逻辑处理器归一化），原件`fleet-cpu-idle6.json`；这是本批无周期大读后的空闲窗口，不能替代战斗/并发，也不能据此追认之前未捕获的100%峰值原因。

## 第七批死亡重登入场与地图玩家效果公共链

用户恢复推进后，第21轮仍为同一5537/2969双刀号，3258自然战斗死亡；第22轮在S12767之前被复活点错误关联阻断，正常Close/Archive Confirmed保留HP0与11074。修复按当前规范资料的revive_area逻辑键及REVIVE种类几何接公共解析，另从Node原43接玩家地图效果完整潜在闭包，共同Admission Prepare/Apply/Finalize/Release及退休不持久化。同步补怪物圆/线范围技能对initializing/retiring的公共受击门；已经发布但被正常Map预约持有的目标保留原切片，释放后续做，不丢伤害切片。[复活记录](../implementation/scene/scene-revive-area-resolution-20261018.md)与[Node记录](../implementation/scene/map-node-player-effect-source-20261018.md)保留原值、候选策略和未证旗标边界。

私有52首次缺少Protocol using、54首次新组nullable证据输出编译错误，原件均保留；52b/53/54b是对应必要修复重编。Node1的Dispose覆盖原错，Node2显出新owner测试误从sequence2起，修正测试从1起而不放宽生产连续序约束；Node3实际通过。Revive1实际4张规范地图及13负例通过，MonsterInitializingVictim1实际圆/线派发、入场排除、固定cast不扩员、预约切片续做及Ready后真实HP损失通过。都属于本故障最小组，未重跑既有已过组、未做全量回归，未修改持久角色HP/任务。完整生产构建12零警告零错误，49.72秒；按2核构建约束串行完成，没有因部署重复编译测试项目。本批无PG结构或任务数据补丁。运行部署及真实第23轮结果在后文追加，当前组件通过不等于真实副本通关。

第七批正常排空的五服务全部forced=false、UnresolvedOperations=0，完整复制/更新build pins后全部authenticated/Ready。`fleet-deploy7.log`保留原始操作，`deployed-status7.json`和`deployed-runtime-files7.json`确认196个运行文件SHA-256逐项与完整构建一致、Gateway6545–6548监听。GM复用完整构建恢复6580，`gm-start7.log`保留Ready。实际运行身份如下：

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 20604 | cc9d13f9-2cfa-47c2-94e5-c2eac59b2211 |
| Login | 19732 | 74fa9b68-7b54-4f2b-826b-9c998cfd664e |
| Game | 44140 | b4e12fcb-c737-45de-986c-58578f0fc714 |
| Map | 39916 | 3a91bd98-a494-4026-972c-b67bbedb524a |
| Gateway | 36076 | 5746451d-cd21-471f-91f1-0d5608f758b6 |

启动后第23轮正常重登已获得11074 Ready，经过原公共离线入场复活恢复存活，再沿canonical gateway3/root101正常返回Map2赴商店。此时尚未宣称3258击杀或后续任务完成。该冷入场窗口12个约2秒样本的五服务CPU合计平均5.03%、最高12.15%（12逻辑处理器归一化），原件`fleet-cpu-journey7.json`；不是持续战斗或整机占用口径，未复现整机100%峰值。

第23轮最终正常Close/Archive Confirmed，仍23/30、3258 Active。真实普通商店10535先购2瓶（金币10000506→10000496）并两次施用，实际HP1513/1690→1690/1690；后续同一标准商店购61瓶（金币→10000191），无GM或离线HP/库存更改。重入11074只看到基础6个NPC，等待55720超时，未进入战斗。首次201对白确有一帧，后续113297 Add来自持久Buff恢复，不能把它当201重放证据；副本跨图离开时未完成脚本与场景事件状态的退休/重入问题保留，未用重启掩盖。用户提出可正常放弃重接，尚未执行就转入真实客户端登录断开现场排查，原号无第24轮或在途driver。

21:06/21:09真实客户端分别进入角色15和2970后，在C22457的网关资格解析触发InvalidDataException并上抛到Map连接。五服务仍authenticated/Ready、未决0。退役日志的prefix25/30是OutputSequence，不能与输入66/72比较先后；默认presentation-lost分类也包含普通InvalidData异常。当前同哈希旧MCP导出已证自动区域回调会发送selectedNode=0，不能只按手动选点拒绝或认定用户点击传送。当前独立客户端error.log在21:09:20完成ZoneIn/MigrationDone、21:09:23记录ZoneServer Connection lost，未证明原生崩溃。真实正文未留存，自动区域的准确root/kind尚待诊断，不将已知异常写成唯一根因。该故障成为当前优先修复，后续私有55/生产13尚未构建。

## 第八批自动区域来源与真实登录断线修复

当前Impact远程MCP本批预检与完整game.bin SHA/base一致，`work/exports/gateway-auto-kind-20261018/`保留四次只读查询与结论。1404FA390把gateway槽lowDWORD kind（原4/6）写入自动区域对象+16，root来自record+12（原8），enter/leave回调传0/1，14053F650原样发C22457(root,selected0,rawKind)。原实现却把所有C22457只交给手动选择Node入口，普通资格异常在共同准入之前就越过Map输入边界，造成实际连接终止。

公共修复将完整帧结构与业务资格分开：严格宽度/截断/尾字节规则保留；手动选点仍核真实owner、几何、kind、规范目的地及共同选择分支。已证自动node0/kind0/1只观察原Map边界或相同owner/incarnation的已确认来源，不创造第二个事件根，也不生成NativeGatewaySelection；原自动producer独占实际排图及提交后occupancy。未知业务资格专用typed拒绝带UTC/角色/map/prefix/root/node/kind/位置诊断，无成功、传送或奖励；归属错误和共同提交之后的未知错误不被转成普通拒绝。Catalog同时复用当前signed32 slot reader处理缺省第二事件，不再只允许手动家族使用-1。199条同布局、179条还满足root一致是资料统计，不是全类玩法通过数。

用户新角色2970为双手斧、等级1。当前3227只有AcceptSetRevive 2/11，装备分支3261的奖励113197→S002/26只有Event_SpellOn，两者均无传送；当前任务表无Teaching22。首登默认position11落在gateway4/root103附近，103只显示地名，实际C22457正文仍未取得，故仅为来源候选，不能把它指定为本次实际root或认为用户点了传送。协议旅程显式普通接取3227也不能证明GUI首次自动接任务已实现。

4个生产源轻检通过。唯一私有55零警告零错误、48.96秒，新`native-gateway-refusal-proposal1`实际通过loading FIFO继续Ready、预准入拒绝不隔离、canonical手动请求到Game（组件明确pre-admission拒绝）、自动回报重复不新根、两类坏结构仍拒绝及正常退休；它没有PG写入或真实登录。Map2未知生成器530..547、14857诊断独立保留，不计为本组已支持。必要完整生产构建13零警告零错误、33.55秒，2核串行；没有为部署重跑其它旧组或全量检查。本批无DDL或角色修补。

首次`fleet-deploy8.log`的原始Drain中Gateway/Login/Game/Map均Drained、Pending与Unresolved=0，Game确认全部World会话、角色owners及Map演员完成退休；Map在随后Quiesce退出清理抛AggregateException，保留RecoveryRequired。生命周期诊断缩成类型名，不能精确指认具体cleanup inner；现有源码表明旧原生异常可隔离调度owner并在scheduler.Stop被拒绝，是明确候选，未伪称已取得内部栈。原件为`failed-down-status8.json`和`service-manager/failure-1337515400987-96fb651c89524fcfb7111129b2787281.json`。

按本任务用户此前允许必要时随时重启的授权，先核旧Map实际DLL路径、PID、完整实例身份及.NET进程创建ticks，再仅终止已排空的旧Map39916。CIM时间精度少2ticks的第一道检查曾拒绝执行；改用与宿主相同的.NET Process.StartTime精确值后才操作，没有放宽身份匹配。`map-before-crash-retirement8.json`及`map-crash-retirement8.log`保留原实例3a91bd98-a494-4026-972c-b67bbedb524a、safelyStopped=false的异常退休，未将RecoveryRequired冒称正常停服、未改PG owner或制造保存回执。其余服务仍沿正常退出；`fleet-deploy8-recovery.log`保留接续、原故障归档、完整复制和启动。

`deployed-status8.json`/`deployed-runtime-files8.json`核五服务authenticated/Ready、196运行文件SHA一致与Gateway6545–6548监听，实际身份如下。更新后用户明确反馈“可以正常进图并保持连接”，登录断开具备实际客户端确认；实际C22457字段、具体自动图和真实传送仍保留边界。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 5668 | fff5fafe-e754-4641-be3a-8f15233050b8 |
| Login | 27188 | b572d6c3-dd85-4d07-a5d0-7ee60e7cc01c |
| Game | 9824 | caeec7df-8b29-4243-b7b8-f8361bd09185 |
| Map | 33444 | 53f12d5b-291a-4f9e-9160-9375f6c9c147 |
| Gateway | 33352 | 238e089e-c3b6-4c3d-ba5c-e9dff929eb0a |

本批随后取得真实请求字段：新Map stdout:28，`2026-10-18T13:51:09.6022657Z`，character2970、map2、inputPrefix60、gateway4/root103、selectedNode0/kind0、位置466.198/437.207、`already-committed`，原sourceId为`2ef35d11-207a-4778-ba8c-5642516384bf`、sequence1。对应出生地名ScreenMessage，没有TPA；已确认来源观察具备实际当前请求证据，不再只是首登位置推测，但仍不能反推旧版断线时未留存的原正文或宣称重复confirmed重放测试。stdout:53又记录13:52:49Z，character2970/input101、gateway1/root101/node0/kind0、484.49393/394.5303的`pending-original-boundary`观察，是另一个当前边界，未新造native根。真实客户端继续普通World购物及移动，用户确认保持连接；GM也已按`gm-start8.log`恢复6580。原5537/2969保留第23轮Confirmed检查点；后续旅程另用private56补公共脚本传送预期后继续，不混用用户角色。

私有56只有协议驱动的公共脚本传送预期及显式普通放弃入口，零警告零错误、28.13秒；服务源码及已部署构建13不变，无新部署。第24轮仅原5537/2969：真实C59378 state5→S13039 status0放弃3258，沿普通出口到NPC重接，再经canonical root107/selected11074/kind0实际入本。55720已正常出生，51801/2/3实际扣血后继续，未重置201/205或世界。61瓶10535仍为普通商店所得，实际多轮168恢复tick和本人1690上限已核；此处战斗尚在进行，不提前写正常击杀、交付或完整旅程完成。该战斗12个约2秒CPU样本合计平均0.74%、最高1.42%（fleet-cpu-fight8.json），口径仍为12逻辑处理器归一化的五服务，不是整机或并发性能基准。

第24轮最终正常技能97次、普通10535使用10次，55720实际HP116910→0，角色1417/1690存活。击杀原相关号d682afa0-c783-4e92-82ef-5c1b2a15dd73；最后实际原生帧为22:04:32.2141047的S17501 effect10957/duration-2，随后ChannelClosed，没有后续S13039 Ready或传送帧。不能把该断线解释为已完成的正常出本。driver正常Close并取得Archive ConfirmedRelease；角色仍23/30 Completed、3258 Active，未交付、未到圣城。原件保留在`newbie-quest-journey/twentyfourth/death-chain-boundary.json`及同轮frames/after，未GM补进度。

同窗旧Map出现MapGameLocalCompletionRequest.Validate泛合同拒绝，after-journey24状态Game未决2/Map未决1，后续只读inspect为Game2/Map2。日志中的root是RPC RequestId，不能据此推成业务根数或关联具体角色。只读确认2969 epoch34已真实ReleaseOwner Confirmed，而2970 epoch4仍在线持有owner；Archive释放不代替全部Map/route退休。现有管理接口无法导出这份原固定body，也没有将其原地改体或重新执行业务的合法恢复入口。

## 第九批来源水位候选与精确诊断（尚未部署）

修复新准入的纯Game结果使用原Map捕获水位，保留原合同、真实结果水位、来源hash及投影版本；仅existing共同plan不存在时绑定，不修改旧固定完成请求。拆分合同诊断并按每原Action一次记录真实业务根和三个水位，后续能够区分来源、参与者与投影失败。8→10→11交错为当前源码可复现的公共缺陷；由于旧body未留存，第24轮实际失败项仍是候选归约，未写成已证明根因。见[公共来源水位记录](../implementation/services/game-local-source-watermark-20261018.md)。

private57首次被并行新增背包扩展代码的四处ushort/short模式常量编译错误阻断，原日志保留；本处理者仅显式转换相同32767上限为ushort，不改变范围或业务。private57b零警告零错误22.98秒；新增唯一故障相关`game-local-source-watermark-proposal1`实际通过Native/Recovery两个来源、真实分离Coordinator/Journal terminal凭据、canonical JSON、Map投影及严格负例，未连PG、未登录、未恢复旧根。生产完整构建14零警告零错误12.23秒；修改文件reuse与diff-check通过，无全量回归、无DDL或角色补值。

当前仍运行批8完整构建13。因本轮用户贴入约定要求正常排空，而实时工作区另有2026-10-18直接开发重启新约定，已经向用户提出一次明确恢复范围问题；得到答复前不结束在线2970或旧未决服务，不因新构建通过宣称实际故障恢复或完成第25轮。

用户随后明确“允许直接重启并更新”，并要求开发期简化谨慎流程。实际来源资格顺序另做一次必要收紧：Map记录合同失败前先核实际Game认证身份，避免错误来源占用原Action的一次诊断标记；因此必要完整生产构建15零警告零错误10.51秒。原proposal1水位/终态组件结果未失效，没有为此重跑旧组；诊断身份顺序留集中测试。

实际公共dev-stop首轮结束准确旧Gateway后，在WaitForExit之后立即取得运行锁发生HRESULT32；第二轮保存Gateway/Login准确crash-retired后，旧Map退出同样发生共享冲突。两个原失败与intent均保留（fleet-deploy9.log、fleet-deploy9-retry.log及service-manager对应failure），未伪称排空成功。管理器仅在真实进程已经退出之后对32/33增加单调5秒内50ms异步有界等待，预检、身份核对、锁资格保持原样；唯一manager增量编译零警告零错误1.21秒。该等待不是玩法或数据库轮询，不绕过运行锁。

`fleet-deploy9-recovery.log`随后沿同一公共入口完成准确原实例退出/租约释放/crash-retired、完整复制与启动。原实例均safelyStopped=false；保留旧未知记录，不把直接退出写成Committed/Confirmed，不改PG归属。无DDL或任务补值，未碰客户端、IDA或无关GM。`deployed-status9.json`/`deployed-runtime-files9.json`确认五服务authenticated/Ready、未决均0、196文件SHA一致及6545–6548监听；这是新实例健康，不等于旧普通内存未知结果已恢复或第25轮通关。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 19784 | 7ae47c12-77d5-4149-b3ea-1965cb8c3eb8 |
| Login | 31476 | 32302ca4-245b-4052-a641-cd8b98670067 |
| Game | 5388 | adb25f63-7dcc-45da-907a-82a95e6ae4b6 |
| Map | 18788 | 40799531-b563-42a1-b36d-70bd62fb5c6e |
| Gateway | 43684 | 3cd84d6e-ea76-4bb9-ace6-f80ec1adad15 |

## 第十批物品标志完整位宽与入场容器依赖

private58首次ConcurrentDictionary目标new二义失败原件保留；明确JourneyBuffSource类型后private58b零警告零错误11.48秒。新增通用CheckBuff恢复驱动按本次Zone真实效果/来源/层数/期限/移除事实及规范比较器处理，跨过View.Start原恢复帧边界后才判断缺失；已有目标通过正常NPC刷新并等待实际Ready，不本地改状态。旧retake参数不会复用；只确认纯正向Buff目标全缺失的Active任务才正常放弃重接。

第25轮实际未进入Zone：World角色列表装备预览因原11 static_flags_raw被缩为32位溢出。当前原69无负数，先前signed猜测已排除。原11既有当前QWORD依据及规范原值显示C_Item5709条/C_ItemMall1383条超u32；公共ItemDefinition及Catalog统一保留u64，严格非法值诊断，职业掩码不改。[物品记录](../implementation/items/bag-expansion-20261018.md#公共物品标志宽度修复)保留源SHA、原值与消费者。private59零警告零错误17.46秒。生产16首次仅被在途管理器32804文件锁阻断，进程自然退出后16b完整增量编译零警告零错误2.07秒；没有终止该管理器。发布前观察到另一路已经更新实例，先核新身份及16处运行差异、无在途管理器，再执行fleet-deploy10。deployed-status10/runtime-files10核五服务Ready、未决0、196文件SHA一致；不将并行更新冒称本批操作。

第26轮已实际通过旧列表故障，但Zone初始化前被Archive SessionInitialize拒绝，未收到S12767，未发任务或重接操作；最后正常Close/Archive Confirmed。准确业务操作71317bc5-ab40-497b-92c3-5d1d546408bd为Rejected/PostgresDatabaseException，Diagnostic未留存，入场RPC e95e1b49...不是它的业务ID。只读确认新增id5/kind5的初始化声明与缺失容器，会进入公共INSERT，而PG inventory_containers_kind_check仍仅0/1/2。[初始化记录](../implementation/services/session-initialize-container-schema-20261018.md)保留定向回执/约束原件，bool→long封装已排除。

只构建必要PostgresSetup工具（零警告零错误1.37秒），沿公共dev-stop结束第10批准确旧组，执行唯一尚未应用的upgrade-bag-expansion原子扩约束到0/1/2/5，无角色/库存补值、不重做或删除旧Rejected。随后复用完整16b原snapshot启动，无新服务编译/复制。bag-schema-stop10/upgrade1/start10及deployed-status10b保留运行操作；五服务新实例Ready/未决0/6545–6548正常。第27轮尚待真实验证，不把新健康当入场或任务通过。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 28028 | c39bd7ea-58af-4528-b43a-a861068c913c |
| Login | 16232 | be6d8535-a828-4a08-a94d-ac3dc88ca62c |
| Game | 32592 | 4e41c7f3-0127-4ba7-88c2-59b5089887aa |
| Map | 26300 | 2706a335-f600-43f2-b595-9d1a856069ad |
| Gateway | 35476 | 824a617c-2349-43d8-82a8-ece1071c9788 |

第10批24秒窗口12个样本CPU合计平均1.02%、最高4.8%（fleet-cpu-journey10.json）；包含冷入场尝试，仍是12逻辑处理器归一化的五服务口径，未复现此前整机100%峰值，不代替持续战斗/并发验收。

第27轮private59原号实际S12767/Ready11074通过，故第26轮容器依赖已具真实初始化恢复证据。跨过正常位置报告/ACK后仍只见113181/113297、10957缺失，未把第24轮未保存效果补回；依原授权通过普通state5放弃、正常出本到NPC重接3258，正常商店补10瓶10535至61、花费50金币并恢复实际HP1690/1690。此处重入及战斗尚待后续结果，不提前写完成或“旧未决结果已恢复”。

## 第十一批入口演出run与本次暂停

第27轮最终未进入战斗：第一次11074入场确实收到201开场动作和对白，正常放弃、出本、NPC重接后再次跨入201几何，没有新的开场、巡逻或55720出生。全轮没有电影注册/回报帧，不能靠伪造电影完成解锁。正常Close及Archive Confirmed，原号仍23/30 Completed、3258 Active。`twentyseventh/reentry-native-presentation.json`、frames及after保留原失败。

公共修复按当前实际接受的MissionCheck传送分支、任务CheckBuff目的图与合格自动演出闭包选择独立run，完整隔离事件状态、演员、巡逻及死亡子源；同来源固定、不同来源隔离，保留609其它分支的连续共享成果。无人实例在准确退休且无未决后停worker，设置明确容量，不加周期扫描或数据库轮询。这是当前资料的显式本地候选，不把未知字段升级为官方solo/Once语义。范围、原断言失败及剩余边界见[实现记录](../implementation/quests/quest-script-run-lifetime-20261018.md)。

private60为0警告/0错误46.94秒，proposal1原失败保留；测试少推进一个实际world turn，补齐后private60b为0/0、13.26秒，唯一proposal2通过来源、巡逻出生、死亡生产与冷worker边界。直接HP切口只证明组件生产者，不算普通技能击杀。八个生产源reuse检查通过；production17完整构建0/0、13.77秒，fleet-deploy11完成更新与启动。随后其它开发操作再次替换了五服务，因此不能把本批完整构建的文件一致性当作后续运行组事实。

`observed-status11b.json`对应的当时运行组已只读核对PE/IL，包含来源实例选择、绑定、容量及冷停关键调用；该组Core SHA-256为`8e56946759f49655a7ee986ce2468e5d74cf329d6ea924750e8ad5b11e43e595`，Map为`591be899afafe2439e98b031a413c0230731936a403e2ba1f25512d97c273105`，Game为`4b96afbbdb3fba051ec839894e7c54f518c09fb1df01dd535772b588fcbb78cf`。这是当时合并运行快照的证据，不是全196文件与production17相同，也不是现时身份。

依赖继续变化后，必要private61构建0/0、19.09秒。第28轮尝试取得管理窗口时，选定的五服务身份均已变化，脚本在登录前拒绝，原件`work/logs/20261018/newbie-journey-twentyeighth.log`。未启动driver、未发协议、未建立该轮玩法目录，部分管理锁已由finally释放；不重复选择新身份追跑。

用户随后要求手头这批后暂停，重新规划测试、明天继续。本任务停止新实现、构建、部署和协议轮，未为暂停停止共享五服务。最后真实保存断点仍为第27轮；入口run修复的正常重入/击杀/领奖验收待明天，圣城目标未完成。下一轮按[分段测试方案](../../findings/quest-journey-test-plan-20261019.md)固定版本、先3258、再609连续舞台和圣城，每段分别保留保存与CPU证据。

