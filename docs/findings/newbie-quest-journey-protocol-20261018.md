# 新持久角色的新手主线原生协议旅程

2026-10-18。当前 Impact 18.0.1.58；仅使用现行规范 SQLite、原生协议及五服务运行状态，没有新增 V15 参考。

## 范围与身份

入口为测试工具 `--newbie-quest-journey`，默认私有日志 `work/runtime/newbie-quest-journey.local.json` 保存重试身份和凭据，不进入 Git。真实账号 5537、角色 2969「新村旅程083943」，职业 mask1；通过正常账号注册及原生 World 名称检查、创建、外观确认产生。复跑复用同一身份，保留库存、奖励和任务进度。没有夹具创建、清理、离线补经验/物品、GM 技能、强制击杀或任务完成。

以当前 3259 教皇回报的 If_FMS 祖先关系确定主线，包含非单调 ID 的 3280、3277。共 50 条定义，其中 21 条为互斥职业开局；本职业实际应经过 30 条。另核对 S002 静态 NPC 关联的 128 条任务，49 条属于此祖先集合；其余 79 条中 61 条明确等级 999 禁用，剩余为高等级、回访或捕鱼链，未找到当前角色可领取的额外新手支线。该范围不是全服任务接通率；未能定位静态 NPC 的动态分支仍是范围边界。

原始范围证据：`work/logs/20261018/newbie-quest-journey/canonical-scope.json`；各轮 `required-chain.json` 保留同源定义。圣城终点按当前实际 Node613/S613「教廷谒见厅」与 NPC10451，不使用旧口头 Map13。

## 已发生的正常玩法

- 第九轮：真实兔类战斗完成3234，30297目标锤完成3235，真实30300施用完成3237，3238羚羊血自动入包和40334采集，信件/果酱 NPC 交收、3239至3241正常领奖；3242的40326/40327均正常击杀并保存。
- 第十轮：3242正常领奖；任务奖励130101通过C58458实际装入宝玉槽，收到S7263。正常商店用任务所得金币购买10534治疗药剂；没有发药或改HP。3243正常接取并进入622。
- 第十三轮：本号实际已学51801、51802、51803通过正常原生施法，30轮将真实41165 HP23462降到0，玩家仍425HP；精确本人的任务PMS计数确认3243目标。原死亡链实际发布113299、113287、113288、113289、113290，以及本人拥有的62004跟随演员。没有脚本强杀替代自然死亡。

第十三轮末正常关闭并取得 Archive Confirmed；3243 Ready，尚未回报。`thirteenth/after.json` 是持久结果，`thirteenth/frames.json` 是双向原生帧；不能把任务 Ready 当作已领奖、stage0球已开启或后续教学已经验证。

- 第十四轮：3243 使用原出口返回 S002 后正常回报；3244 接取后实际收到原事件的延迟同图传送（557.125/231.375、epoch1），然后3244至3247正常交付。stage0源神球有原生出生/移除、阶段0至3及真实源神7奖励帧；这一轮未见球的移动帧，不能据此宣布跟随移动验收。3280首次喂食被真实战斗状态拒绝，进度保留。
- 第十六轮：实际World S63789功能200/170均为1；正常C57211喂食130012后，源神7的S2962等级从1至3、经验4300，并收到S1109及3280 Ready，再正常交付3280。3248正常信件交付；3249第一份30301入包、精确family2计数1。随后工具在死亡/移除发布间隙重选了旧采集对象，第二次采集被拒绝，正常关闭并取得Archive Confirmed，3249仍Active。此处是驱动生命周期差异，未记为服务端采集故障。
- 第十七轮：正常补齐3249另两份采集并交付，坐骑11149实际入包。正常脱战后，C54095从背包移至equipment group0/slot16被S45251 success0拒绝；Game原始诊断为“This rebuild supports mapped normal armor, accessories and current type7..27 weapons.”，发生在通用装备属性重建，坐骑type41错误进入仅支持战斗装备的分类。此为真实服务端公共阻断，交由父级修复整类属性入口；本轮正常Close/Archive Confirmed、3249 Completed和奖励保留，尚未上骑。驱动已补本机验收记录和断点恢复，修复后先用已有奖励实际装入/骑乘/下骑，不重新领取任务。
- 第十八轮：父级build8部署后，本号原11149成功装备slot16，实际C29313上骑收到model1010及速度8→10.4，下骑model0且速度回8（effect35143）；没有重领3249奖励。3250三处AreaTravel251/252/253均收到精确family7计数21/22/23并正常交付。3251正常普攻取得四份40329目标掉落；随后10:36:39.7038435Z对新actor0xC00001B2的C31053触发Map `combat-attribute-snapshot-unavailable-or-expired`。本轮frames/features/steps已落盘；WaitReleased超时，未取得Archive Confirmed，不能把这次普通断开写成安全退出，也不能把未取得的3251后续算通过。
- 第十九轮：父级build10部署及独立归属恢复后，复用原号正常补第5只40329和5只40330，真实普攻、死亡和任务物品入包均完成，10534正常施用产生实际回血；正常交付3251。随后真实C58517(slot0/tier0/本人owned7)收到精确S34466来源状态、Teaching26 Ready并正常交付3252，3253正常对白交付。完成3252这一当前Parameter1354任务门已具真实完成态；GUI按钮可见性不作声明。3258接取后，几何内原生C22457(root107/selected11074/kind0)正常进入11074。驱动只搜索旧DeathProgram字段，漏掉现代Hooks[10]整图来源，动作前退出；这是工具来源选择差异，不是服务端拒绝。正常Close/Archive Confirmed，3258仍Active，累计23/30交付。
- 第二十轮：私有build45为0警告/0错误，使用现代Hooks[10]进入11074真实55720战斗。51801/51802/51803/51805前七轮正常技能将HP116910降至109127，随后113297原7022的51%本人血量阈值真实转入113298（三秒2055控制与1076场景事件）。第八轮施放51805恰逢控制切换被拒绝，Map诊断被`source-spell-modifier-consumer-unavailable`遮蔽；实际S17802屏效49/1/3、113298的Add/Remove均收到。该期间NoMove/NoAttack/NoMagic/NoItem本应生效，不能修成受控时成功施法。工具正常Close/Confirmed，累计仍23/30；新增driver按实际Buff及规范Controls等真实状态边沿，容纳新Buff在发包后500ms内到达的有界控制竞态，原拒绝不改写为成功。生产整类SceneEvent公式中性资格由父级另补，控制门保留。
- 第二十一轮（用户恢复后）：直接复用私有build50，正常等待实际113298控制后继续51805等施法，真实55720 HP从116910降至59618。旧驱动只在AcceptTPA+MonsterKilled前备12瓶且人为限1级，CheckBuff场景没有共同补给；普通10534耗尽后本人87→0，Boss正常重置116910。没有GM回血、给药、强杀或任务完成，角色仍23/30、3258 Active，正常Close/Archive Confirmed。原件`work/logs/20261018/newbie-quest-journey/twentyfirst/`，日志`newbie-journey-twentyfirst.log`。
- 第二十二轮：私有build51合并通用补给策略及原生电影单槽驱动，必要增量编译0警告/0错误（35.38秒），未替换生产构建。补给按S4038/S9190实际等级、完整恢复图、职业、恢复速率、实际金币/容量/堆叠与10分钟战斗窗口选购，MonsterKilled与CheckBuff共享；无店仅允许规范双向邻图商店路线。电影自然结束无需注册，只有实际S37838才arm，播放中等自然结束、已结束或无播放则下一update echo实际token；未进行这两个新策略的玩法成功声明。实际登录在S12767前EOF，Game入场拒绝位于`ClientPlayerReviveCatalog.Resolve`第24行：11074的`revive_area=1,11,4`指向实际REVIVE几何4（138.055,93.7764），而position分节为空，旧恢复仅查position节点11，无法解析死亡后的正常入场。尚未发复活/补给请求，保留原错误，finally正常Close/Archive Confirmed，无owner清理。原件`work/logs/20261018/newbie-quest-journey/twentysecond/`及`newbie-journey-build51.log`；公共复活几何接线待处理。

原生帧、功能帧和持久结果分别留在各轮`frames.json`、`feature-events.json`和`after.json`。第十六轮是首次按本号原生移速与真实经过时长分段推进位置；此前整段坐标输入仅证明位置输入与epoch被接受，不能作为正常步行或球跟随移动的证据。

## 驱动差异及修正

1. 客户端导航曾直接使用服务端保守碰撞图，将 S622 的 dynamic_block10/11/12 全部视为关闭。实际三个关联21904对象尚未出生；S609主/辅硬碰撞存在可达入口的路线。规划器按同源 placement 与实际出生/移除选择动态 patch，始终保留主图及辅图硬阻挡。第十二/十三轮真实入口触发与原生挡板出生后 active10 的变化分别保留，不据此放宽服务端移动/技能资格。
2. 同图传送后 S64633 和本人S44113带 movement epoch1。旧通用测试移动一直回送0，因此遭正常旧包防护拒绝。旅程驱动已消费真实 epoch 并回送 C46982 Field28；第十三轮正常首战证明该驱动修正生效。没有降服务端校验。
3. 驱动曾额外强等20518出生，造成自然死亡后超时。当前S622 event202初始状态6，虽由201延迟触发，仍应跳过；未见该NPC并非漏人口。已移除这一非必要等待；新鲜自然击杀仍等实际113290及任务计数，再走原exit101。已持久Ready重登直接使用原出口，不制造死亡事件或回执。
4. 采集奖励先于资源死亡/移除发布。第十六轮18:13:35.308收到30301×1和3249计数1，35.310收到旧对象dead flag，35.812收到旧对象移除和新对象出生；工具过早选旧对象并于35.818再次发C59811，S40994拒绝。驱动现在消费无HP采集对象的原生dead bit，并等真实死亡/移除后再选下一资源，不修改业务计数或成功条件。
5. 正常移动改为使用本人S57191 key2给出的实际速度，每至多200ms按真实经过时长推进一段，保留原有碰撞、epoch和位置确认；不再将整条路线终点同时作为当前位置瞬时发送。第十六轮起的`timed-native-route`证据保留距离、耗时和原生位置报告数。早期输入证据不改写。
6. 现代生成器死亡闭包保存在Hooks[10]，旧DeathProgram仅为兼容patrol/death-only回退。第十九轮3258被工具只搜旧字段阻断；已改为优先消费同源Hooks[10]整图，不改业务死亡事件、Buff或任务计数。待下一次必要私有构建后继续原号当前11074。

上述中间失败是工具差异，不统计为服务端任务故障。原证据不改写。`route622.py/json` 保留主图、辅图、全动态保守图之间的只读比较。

## 第十八轮战斗时点故障与恢复边界

Map原栈为CombatDamageCalculator.ValidateFrame→ResolveMelee→SharedScenePlayerOrdinaryCombat→MapRuntime.Costs315。在纯Map无Game扣耐久分支，reservation.Install已标installed，CommitMapOrdinaryTrigger已执行，再因属性时点不一致抛错；没有登记到可重放的actions字典。该旧根不能改为AbortBeforeCommit或虚报Confirm。原Map/Gateway未决现场和原账号保留，由父级按真实checkpoint/fence处理已崩溃实例的恢复。

生产修复统一SharedSceneInstance/SharedSceneBuffAttributes的工厂取帧、属性预览至`epochUtc+elapsed`这一Map实际提交时点；普通攻击在保留参与者内的准入和资源完成后刷新完整工厂帧。CombatDamageCalculator继续严格检查ValidFrom/ValidUntil，并在失败中携带actor、generation、revision和at/from/until。没有扩大有效期或移除校验。build44为0/0、4文件reuse通过；最小纯域两场景及过期帧负例已通过，见[时点修复记录](../history/implementation/combat/map-attribute-phase-clock-20261018.md)。不创建账号/角色/PG数据；中间输入错误和在途共享编译失败保留在原日志，未改写成功。

显式恢复入口`--newbie-expired-owner-recovery-prepare`只在root提供的旧Game/Map实际退出证据、PID消失和旧Game UUID匹配后，读取一次本人现有PG owner，生成不可覆盖的私有retirement记录；不登录、不写PG。prepare已实际完成（旧epoch20、version389、saved/confirmed28），自然lease截止10:56:10.844Z。执行入口`--newbie-expired-owner-recovery`再次核对精确owner/token/epoch/lease且自然过期，正常原生登录到S12767入场proof即关闭，不发43672、Ready或玩法。必须实际观察新epoch增长和同epoch真实cold ReleaseOwner Confirm后，原普通旅程的Confirmed门才会通过。旧未知Map根仍记crash-lost，不改其决定。

父级build10更新并Ready后，恢复已实际执行成功：同号2969原生S12767入场，新owner epoch20→21，立即正常Close取得当前epoch真实Archive cold ReleaseOwner Confirm。没有Ready/玩法/GM输入，原任务进度与奖励保留。`work/logs/20261018/newbie-quest-recovery/first/`保留before/claimed/frames/after；原未知Map根未伪报Abort/Complete。后续普通旅程将继续复用原有Confirmed门。

## 接续与验收边界

驱动后段已准备原生教学6喂食、26注魂、27强化、family7 AreaTravel、按真实临时授予技能进行起跳/翔天/急降、正常C22457确认门、原始任务事件传送等待及跨图NPC路线。3258使用真实场景生成器死亡生产CheckBuff，不调用任务完成ACK、执行脚本根或直接给Buff。它们尚须本号实际走到后逐项验证；新增公共源码、运行部署、此旅程工具编译和真实玩法证据分别记录。

609电影驱动消费规范`ClientCutsceneTimingCatalog`：实际收到S8155 mode1 NewCutScene后，以规范资源TimeLength及真实经过时长等待自然结束；只有收到实际S37838的opaque u16 token，才回同token的C30079。没有把613/661事件号写进请求，也没有在电影开始时回报完成。StartTime/RepeatStartTime非零仍显式诊断；原始资源和样本hash由规范入库链保留。等待期间暂停移动、交互和任务操作，电影经过时间不计入后续步行距离；离场取消后台等待。public已将S002/S609/S11074/S613扫描得到的14资源/14引用/3字段真实入规范库；609原时长48/46秒。私有build45编译已通过，实际尚未走到609，不据此宣布电影GUI可见或回调通过。

NativeGatewaySelection显式列迁移与统一更新已由父级完成；旅程没有对缺列读事实返回空进度或修改角色任务。五服务启停由父级统一安排，旅程工具不管理服务。

最终仍需本号注魂和副本入口、隐藏洞/后续对话、临时飞行教学，以及613/10451交付后继可领取；stage0球跟随移动仍未取得原生移动帧。坐骑装入/骑乘/下骑已在第十八轮取得真实帧，3243原出口/领奖、3244真实接取传送、源神奖励与实际喂食经验已分别取得证据。完成前不宣布整条新手链通过。

私有工具构建根 `work/build/newbie-journey/` 避免覆盖其他在跑验证DLL。仅必要工具编译；`server:reuse:check`拒绝测试工具路径（不属于src/server），未记为检查通过；没有启动全量回归。

## 本批收口后暂停（2026-10-18）

用户明确要求手头这批完成后暂停。当前第20轮已正常Close/Archive Confirmed，账号5537/角色2969保留23/30 Completed、3258 Active、Map11074；没有第21轮登录。副本SceneEvent公式中性资格、合法控制等待和运营无轮询发布已完成源码及必要编译，相关最小组通过；第六批五服务已正常更新并Ready、196文件一致。driverControls包含于最终私有build50，但尚未继续实际战斗；下次恢复复用该最新DLL，无需仅为恢复再次编译。后续仍需11074正常通关、609电影/战斗、飞行及613/10451交付和1440可接，不能宣布整条新手链完成。

## 用户恢复后的当前节点（2026-10-18）

第21轮原件只读续航复核见`twentyfirst/sustainability-readonly.json`：实际52次技能输入，中位间隔3.512秒，185.54秒内Boss负HP58615，死亡时正常重置同值；按这一实际输出外推约370秒低于10分钟战斗预算。本人初始800、全部S219实际恢复90×50=4500、结尾0，与毛损失5300相符；负净HP包5150、正净HP包4350不能直接各自冒称毛伤害/治疗，同一发布合并了150回血。没有据此发现恢复tick丢失。本人实际武器110183、原生耐久94→92，未为分析改装。10535为同类完整3002、等级10/职业0、168×10tick、原始CD6秒；以驱动10.25秒以上重用策略、75%阈值及61/62瓶预算推导有持续余量（≤310金币、一格999堆叠），不计113182未知flags的免伤。只是已有战斗与规范资料的策略推导，10535真正购买、恢复与正常胜利仍需后续原号协议实测；没有协议输入、PG循环或资产准备。

后续用户已明确恢复原号协议旅程；以上暂停是既往节点，不能继续作为当前暂停指令。第21轮真实控制等待已通过，正常战斗因普通药剂耗尽而死亡；第22轮正常重新入场被当前复活Catalog的几何来源缺口拒绝。两轮均已正常Close/Archive Confirmed，保留23/30、3258 Active；不执行离线改HP/位置或给任务Buff。私有51已0/0；新增电影零token不回报、严格mode1/New门及未知模式停止ACK的小边界随后与公共Revive/Node源码同编。52原构建因新EntryPlayerEffects文件缺`Impact.Server.Protocol` using失败，保留原日志；补一个using后52b为0警告/0错误（44.82秒），DLL SHA256为`913E4770FC04DAAD43DDB7DDE5C9726A8BDAEA48D7399912E9AE4D99A3192766`，日志`newbie-journey-build52b.log`，该生产修改文件reuse通过。未因工具构建再登录，尚未把编译当新策略实跑通过。接续先公共复活修复与服务更新，再原生复活、实际世界商店补给并重试自然战斗；后续609、飞行和圣城目标保持不变。

## 私有56与普通重接（2026-10-18）

第23轮已实际完成正常出本、世界商店购买10535共63瓶并正常施用2瓶，保留61瓶，最终正常Close/Archive Confirmed，3258仍Active。该轮首次入11074有201对白28269，后两次重入没有对应对白；113297入场恢复不能作为201再次执行的证据。Boss未出生，未强开201或清理共享世界状态。原件保留于`twentythird/`，该失败不改写。

在父级完成当前登录拒绝边界更新、用户实机确认连接恢复后，本批只改协议驱动：任务操作前使用规范`GetQuestRoot`同时收集MC、RewardBuff和AcceptTime，经过完整效果闭包资格检查，再从Once与无随机、100%子效果派生自动场景事件和传送目的地。受击、条件、结束、周期及技能命中回调只记录可能来源，不因其存在假定立即传送。驱动不执行事件根，不制造电影注册token；真实跨图仍等World选人/Zone入场，同图仍等实际位置帧。

显式`HXSY_NEWBIE_JOURNEY_RETAKE_MISSION`仅允许已观察Active/Ready且属于规范链的任务，发送普通C59378 state5并等实际S13039 status0；消费该原生状态后移除驱动本地任务及目标，再由原NPC资格正常重接。没有GM、PG进度或HP修改，不操作当前用户账号5538/角色2970及角色15。私有56增量构建0警告/0错误、28.13秒，DLL SHA256 `9FD07631E452C111E0190A2204542926EA5FE9BD59919C5259D8E681C2E18F1A`，原日志`newbie-journey-build56.log`；不触发新服务构建/部署或旧组重跑。

第24轮复用原5537/2969，已通过普通放弃3258、原gateway3/root101出11074、原NPC接取、原gateway11/root107确认进入11074。真实55720已出生，普通51801/51802/51803/51805持续产生实际HP下降，普通10535已收到真实168回血tick及恢复至1690的原生状态。此处仅记录正在进行的实际链；尚未据此宣布3258交付、后段电影/临时飞行或圣城目标通过。完成或故障后须保留本轮`frames.json`、`feature-events.json`及真实Close/Archive Confirmed结果。
