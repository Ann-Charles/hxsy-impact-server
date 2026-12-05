# 源神与十职业真实持久账号集中验收 2026-10-18

本批公共机制修复、真实持久账号分批验证和两队机制Boss重复复测已完成，实际通过限于本文及逐项验收边界。保留十个真实账号、角色、库存、装备、源神、经验和进度；未以夹具、清owner、伪造提交或战斗内GM回血替代业务链。未覆盖的公式、全部条件及图形表现不计为通过。

六职业的逐类效果、旧拒绝的新批消解和未测项读[验收边界清单](six-profession-acceptance-boundaries-20261018.md)。20套规划均有真实学习及Confirmed持久匹配，覆盖343个职业×节点；有限根实际发布、精确倍率／封顶、持按／事件及图形表现分别记录，不把这些节点全部称为效果已验收。

最新运行基线为[C16正常发布](../deployments/ten-profession-native016-20261018.md)，仅Map普通入口新增[真实参与者在途等待及完整重资格](../implementation/combat/ordinary-admission-pending-cut16-20261018.md)，Core/Game保持C15。B001已有真实pending后本人正结果/Boss负HP，不反推C15 B006旧拒绝原因。最终五服务认证Ready、47依赖、四端口及未决0核对通过；旧ambient故障和Archive Pending1保留，不宣称全Map零故障。

## 本批最终结果与有限稳定性

| 队伍 | 实际配置与重复战斗 | 验收 |
| --- | --- | --- |
| A：剑盾、法书、小竖琴、双手斧、御神鞭 | 复用[C15 A005四场独审](boss-cut15-005-a-four-wins-audit-20261018.md)：45903、43460各两轮 | 每场五人、同五原宠、全部阶段/同cast双本人受伤、所需真实吸血、Boss HP0/原生死亡及范围内双Map故障门成立 |
| B：圣剑、双手杖、魔枪、镰刀、双刀 | [C16 B007四场独审](boss-cut16-007-b-repeat-audit-20261018.md)：45903、43460各两轮，原五宠连续保留 | 四场Passed及原输入收束后全员存活；每场独立重算5+5/阶段/双本人HP/吸血/死亡；正常释放后batch-final故障门通过 |

B007原exit0/EncounterBatchPassed=true；三个合法场间恢复约76.986、23.645、73.794秒，实际最低HP分别90.608%、90.437%、91.236%，原有限180秒与每场300秒均未重置。只在第一场前合法准备初始HP；战斗及休整使用真实技能、实际CD/动作和自然tick。治疗角色在5+5之后保留真实恢复时钟，其他四人继续攻击；不据本批成功反推旧死亡必能救回。`AllMembersAliveAfterEncounterInputs`是实际检查点，非所有DOT自然到期后的普遍生存证明。

连同C10六场、C14三场、C15 A四场和C16 B001一场/B002两场/B004一场/B006一场，指定原件累计**三种Boss（43680、43460、45903）二十二次自然胜利**。旧C10 effect-clock故障、C15/C16死亡、真实Miss、预算/休整不足、场景隔离失败及原聚合结果全部保留，不回填为通过。有限两队重复战斗已经闭合，不等于长时间压力、PVP、所有组合或全Map零故障。

六职业左右60与20套Road配置、343个职业×节点位置的真实学习/Confirmed持久匹配单独成立，不等于343个节点效果通过。源神十种各有准确owner、原演员动作/正伤和Boss负HP；全部30招、独立普攻/手动/连携、守护、完整拥有库及图形表现另列边界。当前C资料、明确本地候选和实际原生证据保持分层，不新增V15依据。

双人补测由[Staff002及原失败独审](paired-stat-utilities-cut16-001-002-audit-20261018.md)、[Holy003完整独审](paired-stat-utilities-cut16-003-holy-audit-20261018.md)、[Book001/Harp001独审](paired-book-harp-utilities-cut16-001-audit-20261018.md)、[Harp左盾002独审](paired-harp-shield-cut16-002-audit-20261018.md)逐项裁定：实际双人属性及来源退场、领域加入/离开/同父重入、命中前相反音符消费和盾根内/自然到期后受击成立。原报告缺失、右配置无左盾grant、正常奖励新实例和退出期HP原帧缺口不改写。最新Harp保留左配置；A005证明其当时右配置，左盾专项不替代该战斗配置证明。

当前机制实现与测试观察修正分别见[C16普通入口](../implementation/combat/ordinary-admission-pending-cut16-20261018.md)、[harness023至027](../implementation/combat/boss-phase-miss-and-paired-utilities-harness023-20261018.md)。027仅测试入口，必要增量构建0警告/0错误，未因此重新部署生产或执行全量回归。以下历史段落保留各自截止阶段和原失败语义；最终效应边界以[六职业清单](six-profession-acceptance-boundaries-20261018.md)为准。

C15阶段运行基线为[第十五发布](../deployments/ten-profession-native015-20261018.md)，补齐跨玩家已提交正恢复的受益者本人HP/恢复展示出口，保留入场S4038与Map seed统一有界HP投影，沿用C13条件纯一次HP展示、C12吸血方向/来源期限安装账与公共HP诊断及原定向机制结果，未重复运行；认证五服务Ready、47依赖、四端口与未决0，Archive Pending1保留。先前同保留源神2在A43680的C10重放已实际恢复54001正伤。A/B各有一场43680自然胜利，随后43460两队各完成两场，累计两种Boss六次自然战斗胜利，逐场五人五原宠贡献、阶段及双受害者本人HP分别有独审。**43460 B2死亡前实际出现owner2960 effect-clock fault，零故障重复稳定性尚未闭合；原BatchPassed与真实胜利不改写。** C11未发布，C12机制保留；[C12反射](shield-reflection-cut12-002-independent-audit-20261018.md)有准确335与BossHP闭合，但observer碰撞使完整专项失败；[C13入场独审](shield-reflection-cut13-001-admission-health-audit-20261018.md)为首S4038的66842/66331且无HP增量，未生成Boss或施放反射，[C14反射三段独审](shield-reflection-cut14-001-independent-audit-20261018.md)已由实际基线/反伤/原根删除后新受击闭合，数值仍未隔离。实际Boss吸收已由C15 004及005 A双轮闭合，两队重复稳定性仍待验；发布健康不替代机制或稳定性验收。三阵法核心五次施放／扣物、魔枪返印完整自然链及左Road3新增真实批次已完成；盾墙7014的三段亦有CUT10原帧闭合。B队C9单cast六Miss及其他旧失败保留。具体通过范围、概率未触发、真实Miss与故障分别见下。

CUT14新增[A队43460两轮独审](boss-a43460-cut14-two-rounds-independent-audit-20261018.md)：两场76.4428526/83.0932018秒，各自五成员及同五原宠贡献、100%/95%新prep→timed、同cast双本人负HP、Boss自然HP0/五死亡包与五人正常释放闭合；即时HpAfter逐人匹配原帧。五观察者各BossHP净-1037156、正HP0，固定stdout/stderr窗口没有scopefault或生物正恢复/校正/advance诊断，不能据此验收吸收。33实际技能接纳/0拒绝/0取消，但10观察随自然死亡中止、86发送前本地恢复窗不足记录保留；两场之间全员已≥90%、没有新增治疗输入。此处只增加A阶段事实，B另审、整批重复稳定性不预写PASS，C10 B2原故障仍保留。

CUT14第二队[B1独审](boss-b43460-cut14-round1-independent-audit-20261018.md)确认33.183168秒自然胜利，五人五原宠贡献、100%/95%新准备、同cast双本人受伤及五死亡包闭合；即时摘要前镰刀/魔枪各有真实HOT+1092，不是旧延迟枚举。连同上方A双轮，当前两种Boss累计九次自然胜利。[本批B2死亡独审](boss-b43460-cut14-001-death-independent-audit-20261018.md)确认2960从73805耗至0，末尾2449/1826两条本人匿名HP与周期时序一致，但不唯一指认effect；最后治疗真实结束后11.05秒无正HP，不能声称末次冷却到期立即施法必能救活。死点Boss仍915065HP，随后Roam/returns1恢复122091至满另计，既非吸血也非胜利。固定双日志无scopefault，十人均正常释放；这场失败与C10的effect-clock故障分别保留，整批稳定性仍未通过。公共测试[治疗等待及后续圆形预警战术](../implementation/combat/boss-native-contribution-recovery-avoidance-cut14-20261018.md)已编译冻结，尚未用新战术实跑，不改变旧原件或胜利判据。

C12最新[剑盾反射002独审](shield-reflection-cut12-002-independent-audit-20261018.md)实际51404接纳且有准确51370反伤335/HP，但同源普通载体与事件投影触发stderr native identity collision，2962观察器失败，三段门未通过、当轮依赖live暂停。双方仍正常Confirmed、Road不变；后续归巢+31036有正式UpdateActorsCore/Roam/returns1诊断，不能当反伤或胜利。公共展示修复与双日志故障门已发布；C13重放只暴露独立入场HP边界，C14修复该出口后的真实反射三段已在新原件通过，旧C12碰撞和C13入场失败继续保留；部署健康没有替代该真实重放。

C15 [真实高HP两代入场独审](shield-admission-health-cut15-001-high-hp-native-audit-20261018.md)已闭合1222帧及七份不变原件：真实51404/51370临时Max74908内，以51703对本人正HP8577、0.0223ms后准确source0/flags0x8200恢复展示各一次形成合法74908HP；正常保存的rawHP74908/永久Max66331，第二代前仍74908，首次原始S4038与最终退休保存均66331。四代次正常Confirmed、Road与全库存独立相等。来源为非持久根随原Map正常退休结束，未见native Remove、ExpiryObserved为0，不称自然离线到期；安静窗口负HP0，固定双日志scope0，三条ambient112837故障另存而不声称全Map无fault。旧[C14呈现缺包失败](shield-admission-health-cut14-001-independent-audit-20261018.md)未构造高HP，仍独立保留。

CUT15前三批Boss未新增胜利：001为成员普通入口真实拒绝，002为阶段普通入口真实拒绝；[003死亡来源独审](boss-cut15-003-death-source-audit-20261018.md)确认旧43460的四次56176直接伤害及致死切，琴全账51690+28777−43243−24×1551=0，匿名周期不升级来源。当前45903尚在首阶段，未到59119/86584及实际吸血；两次准备取消配对本人躲圈ACK，末次为死亡同切取消。七份原件未变、A五人均Confirmed，B未入场。现场安排由处理者修正：保留旧两只活Boss，改远处B563.107/527.633；[019测试策略](../implementation/combat/boss-native-input-scene-isolation-cut15-20261018.md)统一三处普通门、异常finally释放及当前整类原生Boss/已见外Boss在途来源干扰检查，生产C15不变。[004独审](boss-cut15-004-siphon-budget-audit-20261018.md)已取得45903三阶段与首个真实Siphon正例：59119 cast114/slice0/effect86584/slot1，盾实际伤4914、预算245，Boss1230017→1230262，本人准确结果/负HP及Boss正HP同切。阶段耗257.615秒后仅余42.385秒，贡献阶段耗尽原300秒，无新胜；4成员/3原宠已建立，斧宠首cast未建立，鞭尚未轮到，B未入场。A五人Confirmed、Interference0/scope0/stderr0，运行后47依赖/Ready保持；独审原件SHA不变；020安全近身策略已编译20.34秒/0警告0错误并冻结，[005 A四胜独审](boss-cut15-005-a-four-wins-audit-20261018.md)已固定四场自然胜利；[005 B死亡独审](boss-cut15-005-b-death-source-audit-20261018.md)确认B首场镰刀真实死亡，使原整批exit1。B在41.355秒阶段与Siphon已齐、镰刀40703/81634低于65%，旧RecoverWhileStopped未放行宠贡献，56.702秒被当前45903/59119致死；51604三次正常行动、真实22.8秒CD和同源HOT/本人正HP均存在，不归为漏施法或取消。十人原代均Confirmed。并行贡献harness021随后已实际编译冻结并运行B006（`boss-b45903-43460-cut15-006`），不是仍在实现或进行中：Dual2959的C31053在候选距离内被S1978明确拒绝（At786974956229，`BA074D79000000000000`），具体拒绝原因未确认；全部原任务排空并停止来源，五人正常释放，Interference0/scope0/stderr0，零新增胜利。普通攻击合法等待的后续修正仍源码在途、待重验，不能据此认定本次拒绝因果或宣布修复完成。生产C15不变，累计仍为三种Boss十三次自然胜利，B重复稳定性未闭合。

[重门001独立原帧审计](shield-heavy-formation-cut15-001-ordering-audit-20261018.md)保留原 `Passed=false`：两次52358/52359真实接纳及11110总188→186、实际event4受击投影、双人旧120865先Remove再加120866、最后短期敌方投影自然Remove，以及删除后两次真实来击无新投影，均可接受为该有限链的实际证据。旧门以新Shield Add作Remove下界，并以Shield carrier.At截另一观察者，误排合法先删后加及较早Harp Add；修正后的严格入口尚需新批完成，不回填001。双方39/v333、39/v268 Confirmed，受控Boss仍活、不计胜利；精确10%倍率与1800秒父根自然到期未验。

CUT10另已独审[魔枪左三红](lance-left-threered-cut10-001-independent-audit-20261018.md)真实消费／四正式自身增益与属性出口，以及[圣剑右52603四持按形态](holy-charge-cut10-001-independent-audit-20261018.md)原生输入、一次耗能及准确来源HP账；角色均同代Confirmed。它们补齐原优先专项，不替代增益攻防精确数值／自然到期、其他held技能、图形UI或两队Boss验收。

以下第二至四批为阶段追溯，其当时待测点不能作为最新运行状态。第二批更新因处理者漏刷新build pins导致Game/Map认证拒绝，继而暴露Map部分启动失败不能正常Quiesce的收尾缺口；原故障已保留。用户明确“后续全部授权”后，完成准确双进程异常退休、公共收尾修复、刷新pins及完整发布，[恢复结果](../deployments/ten-profession-fix002-start-failure-20261018.md#授权与实际恢复结果)实际五服务Ready/47依赖/四端口/未决0。十角色已Confirmed且数据保留，随后继续真实分批复测，不把健康当成玩法验收。

随后[第三批公共修复](../deployments/ten-profession-native003-20261018.md)已按正常原根排空、刷新pins和完整更新，实际Ready/47依赖/四端口/未决0，正在复测魔枪真实消费/期限及书/杖/琴剩余拒绝。第二批故障和第三批前原失败均保留，不追改历史通过。

[第四批公共修复](../deployments/ten-profession-native004-20261018.md)已正常完整更新并通过认证Ready/47依赖/四端口/Unresolved0核对，包含2075共同HP、事件12、2107上限候选及法书图关联修复。源神/十职业目标继续进行：盾墙7014与图腾后代事件头仍有准确拒绝，真实道路、双HP与双队Boss未由部署验收替代。

## 证据与运行基线

- 当前规范库：`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；game SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；index SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。不新增V15参考，既有候选标签保留。
- 开始时实时认证查询五服务均Ready、UnresolvedOperations均0；旧文档中的RecoveryRequired不作为当前状态。开始查询误传`status status all`失败原件保留，正确调用`services:status -- all`通过。
- 使用当前开发PG真实持久身份；既有四账号/角色仅加载复用，新增六职业各用独立账号。凭据只存在忽略的`work/runtime/*profession*.local.json`。正常断线及实际同代Confirmed释放后才进行离线准备；不删除账号、角色、库存和进度，不清owner，不伪造回执。

## 执行分批与验收口径

| 批次 | 目标 | 当前状态 |
| --- | --- | --- |
| 资料/公共机制 | 源神攻击与生命周期、六职业合法授予来源/资源/效果 | 公共资源、后代、事件、HP/原生展示与源生命周期已多批修复并发布至C15；当前规范资料及显式候选分别记账，剩余玩法/数值边界见六职业清单 |
| 持久身份 | 十账号、十职业，六新增角色左右60经验储备 | prepare003真实完成；账号5526–5535/角色2958–2967保留，源资格失败不激活分支 |
| 六职业原生协议 | 逐角色/实际分支、完整已注册技能输入、资源/子根/HP证据 | 六身份与左右/多套Road已有真实分批及Confirmed；法书36生产轮自然覆盖六族、魔枪四组合消费、琴相反音符/动态MaxHP已有独立原帧核对。接纳不替代每项属性/随机效果验收，后代与原失败项仍补测 |
| 源神原生协议 | 拥有编队、共同出生、实际攻击/技能/HP、死亡/收起/重入 | 源神2单owner真实001的54001/30156与HP等值；十种原绑定源神均已有对应队伍逐场准确动作、正伤及BossHP证据，出战不能继续写成十种全未验收。每宠全部三招、守护/连携/图形及完整生命周期仍按独立边界，80级为明确开发准备 |
| 两支五人队 | 不同套装/饰品/源神、团队效果、多个实际机制Boss | C10六次+C14三次+C15 A四次累计43680/43460/45903三种Boss十三次自然胜利，逐场五人五原宠/阶段/双本人受击/自然死亡分别核对；45903真实Siphon已由004及005 A两轮闭合。005 B首场真实死亡、原整批失败；021已编译并实跑B006，Dual普通输入明确拒绝，正常释放且无新增胜利，B重复稳定性未闭合。C10时钟故障、各真实死亡、普通拒绝/混场/预算失败分别保留；47941不计机制Boss，原件不回填 |
| 稳定性 | 重复战斗、并发、死亡复活/重入、最终Confirmed释放和健康 | C15真实合法74908HP退出→新代首raw/最终保存66331、四次同代Confirmed和Road/库存一致通过；反射/2075/返印等期限与后继已有专项。十三次真实胜利不消除旧失败；005 A四场分别通过、B真实死亡使原整批失败。B006已正常释放但Dual拒绝，后续普通等待修正仍源码在途；B双轮及最终故障/贡献/死亡/正常释放仍待闭合，不预写稳定性PASS |

`damage-and-hp-observed`只表示本次来源技能结果与负HP窗口均存在，旧DOT或最大HP变化后的夹限可能同时改变目标HP；准确根、子技能、资源消费与Buff语义仍须独立核对。`effect-observed-needs-semantic-acceptance`、`action-only`、`accepted-only`、`rejected-or-cancelled`、未注册/输入未映射分别保留。诊断程序完成不等于职业验收。图形客户端表现和官服算法另有边界。

## 已执行与原失败

1. 十职业准备/六职业协议入口使用隔离`work/build/ten-profession-wire/`。首次编译因专精循环int不能传short失败，修为short后必要构建0警告0错误，未执行测试套件。
2. `ten-profession-roster-preparation-001`在真实首个新身份创建后，升85事务因旧`Resources()`引用旧index而拒绝。事务回滚、真实身份与凭据保留；未入场、无owner清理、无战斗或源神成功。原日志及failure.json在`work/tmp/ten-profession-roster-preparation-001.log`和`work/logs/20261018/ten-profession-roster-preparation-001/`。
3. 已将公共live资源入口统一为`ClientResourceIdentity`，不放松AdventureRoad的样本校验。随后必要构建与源神并行编辑相交（新GetCombatAppearance尚未落地），构建未通过；等待源神改动稳定再增量构建，不能把上次构建视为当前通过。
4. 后续构建003、004均0警告0错误；prepare002在圣剑右专精50966→52619的未映射总属性轴门失败，原件保留。准备代码将经验储备与实际激活分开，prepare003完整成功；当时圣剑右SourceQualified=false被保留，后续公共2110修复不回填此历史结果。没有技能或源神施放。
5. `work/logs/20261018/ten-profession-loadouts-001/prepared.json`实际Complete/Retained均true，10角色经公共发物/穿戴，完整属性投影资格通过；当前level80源神经实际钥匙扣除、拥有/编队入口准备，level80为明确开发进度设置，已有更高等级不降低。新物品及替换下的原装备保留。对源神2、3、4、5、6、7、103、106、109、112分别建立真实拥有/槽0，不宣称攻击或天然养成已验收。
6. 首次生产构建`ten-profession-eidolon-production-build-001.log`被系统TEMP下NuGetScratch锁权限阻断，没有停服或部署。只核对并终止本任务`dotnet build Hxsy.ServiceFoundation.slnf`的准确进程36596，未终止任何服务。后续使用工作区TEMP/已有restore做必要增量构建；不删除系统锁文件。
7. 生产Project审计与真实施放准入分开：法书/琴/杖左右60及全部57节点的公开Project资格已经当前源码闭合，但随后全selector审计仍发现杖selector4/琴selector6职业资源门和小琴顶层真实治疗缺口，正在按公共提案修复，首次发布因此延后；不以Project通过冒充可施放。
8. `work/logs/20261018/six-profession-real-admission-001/`实际exit0，六角色2962–2967各经真实launcher HTTP、Login/World/Zone、当前map3完整初始化后正常断线；各自epoch1准确Confirmed、OwnerPresent=false、Lease=0。`complete.json`为Casts0，未发技能/源神请求。此批使用原已运行构建，未更新服务；新公共算法尚不能由该准入结果宣布上线。实际原件包括六份admission/release、release-audit及fleet-after。
9. 此批事后认证五服务实际runtime DLL/health BuildHash一致，Ready/Unresolved0。首个审计误将运行DLL与已改变的可变buildDirectory主DLL比较而拒绝；Archive/Game/Map实际存在尚未发布的新build差异，原件`unpublished-build-drift.json`保留。这不是运行依赖不一致，也不把新build当作已上线；正确运行审计不与可变构建目录混淆。
10. [首批正常更新](../deployments/ten-profession-eidolon-20261018.md)已完成：生产build002为0/0、五服务原根正常down、完整copy/up、认证Ready/47依赖hash/四端口/Unresolved0。pins配置首次旧PowerShell加载cmdlet失败后，仅该Task切pwsh7再成功；没有异常恢复。后续修复若尚在源码中，不冒充本次运行构建。
11. [源神真实001](eidolon-real-combat-20261018.md)已通过上述单owner范围；独立原hex严格核对54001/source3221226288/target3221226287/value30156与S53742/key0=-30156逐点相等。最终角色2958 epoch15、AssetVersion103真实Confirmed释放，数据保留，事后同五实例/47依赖/四端口/未决0通过。
12. 剑盾右60真实001共11次输入、8接纳/3拒绝，程序实际exit0仅代表诊断完成，不是全技能验收。拒绝51407=`skill-generic-element-baseline-unavailable`、51413=`current-skill-resource-selector-unavailable`、52872=`original66..68-recipient-or-stage-unqualified`；正在按公共效果/蓄力/附加根修复。51401/51402/51409/53094/53099有本体结果与负HP，51406/51408/53100有真实辅助根；精确来源/属性语义仍独立核对。角色2962正常同代Confirmed；事后同五服务/47依赖/四端口/未决0通过。
13. 小竖琴右60真实001共9输入、7接纳/2拒绝，其中5个接纳后又取消；51710本体source/target精确246565与HP-246565配对，51708有辅助根但属性语义未验收。51701/02/05/07/11资源Buff已产生，却因资源提交后仍沿用旧计划revision被取消；51703/06真实预备字段被旧零预备门拒绝。角色2963 epoch2/AssetVersion13真实Confirmed，数据保留；事后47依赖、端口与认证健康通过。修复源码见[琴/书/杖第二批](../implementation/combat/book-harp-staff-native-fix002-20261018.md)，尚未由001运行结果证明。
14. 法书右60真实001共11输入、8接纳/3拒绝/1取消；52001/02/03/04和真实队尾52012有伤害与负HP窗口，S37227实队尾52012和52014分别从单元素变空，ExactTailConsumed=true。52006/52014有恢复根但4秒窗口未观察正HP，不宣布周期治疗通过。52007的1080召唤把目标位置锚误作归属，被提案提交门正确取消。装备事件42586的周期恢复先报`periodic-health-source-snapshot-changed`，停住该owner效果时钟，随后过期Buff残留导致52008/52016/52017拒绝；必须修正源/目标live基线与staged预览比较，不能放松源属性资格门。角色2965 epoch2/AssetVersion9真实Confirmed，事后健康通过。
15. 魔枪右60真实001因测试等待器错误要求永久注册临时selector27技能，在入场/真实分支后超时，未发任何技能；原失败保留。等待器改为核对原生selector28控制器及实际标记组合，不注入技能。真实002共14输入：本体52951/52/53/54/55/63有伤害与负HP窗口，实际临时52958/52973已执行；52957因`command-7003-consumer-unavailable`拒绝，52972两次被`ordinary-buff-owner-qualification-unavailable`取消，52971附加根120842拒绝。临时选择/前后标记原件独立保留，尚须逐cut审计消费及归属。角色2966 epoch3/AssetVersion13真实Confirmed，事后健康通过。
16. 圣剑右60真实001共9输入、5接纳/4拒绝；52601/02/05有本体结果与负HP，52603窗口负HP与内部子根仍须独立归因，52606有本人根。52606→51169→51184的每秒MaxHP2%周期恢复于首tick先触发同一预览/基线误比，随后50972十秒属性真实到期，保留runtime与属性帧不一致，52608/52610/52894/52909遂被`source-basic-attribute-snapshot-unavailable`拒绝。50972为条件3103+速度2051+2034，不是2110错误；不填空属性、不放松源资格。角色2967 epoch2/AssetVersion10真实Confirmed，事后健康通过。
17. 原始批次分别保存在`work/logs/20261018/six-{shield,harp,book,holy}-right60-001/`与`six-lance-right60-002/`；各有matrix、receipts、原始frames、实际owner release及独立fleet-after。至此五职业右分支仅完成首轮诊断，不能把程序Completed当作职业、左右专精、全部冒险之路或Boss验收。测试编译007使用上一已发布引用与新增BookVoid API不匹配而失败，原log保留；等待第二批稳定源码完整必要构建，不据此改回API或运行套件。

## 真实身份与装备准备001

后续实际终态及精确HP归因集中记入[六职业真实分批记录](six-profession-native-batch-20261018.md)：双手杖右001的完整事件图缺口、小竖琴002的正恢复与测试等待器失败、003补测的6/6接纳及无取消均分别记录。尚未完成的左右/道路/Boss不由这些诊断升级为验收。

当前新增实际范围：圣剑原失败五项5/5、剑盾四持按与两后续分别通过；第三发布后魔枪四种组合均有准确刻印消费和实际执行，两种混色重现原到期顺序后未被残留源阻挡。双手杖右系10/10无取消、法书原图腾出生/保持循环、小琴左系两替换恢复已经[补测并独立核对](staff-book-harp-native003-audit-20261018.md)。图腾独立攻击、魔枪另一次事件12真实ClockFault、法书吸魂目标存续时拒绝后续输入分别保留，正在公共修复；法书左60有界真实抽样进行中。源神十种友方/范围公共修复已发布，十宠逐成员和两支五人队机制Boss尚未完成。

上述阶段后续已完成法书36轮真实生产/32次自然生成与六族队尾消费，见[独立审计](book-left60-generation36-independent-audit-20261018.md)；琴相反红音符仍存续时2→1、绿音符从已移除到1已有[实际原帧](harp-opposite-notes-cut4-independent-audit-20261018.md)。[第五次正常发布](../deployments/ten-profession-native005-20261018.md)已固定7014、睡眠后代、presence聚合及击杀提交诊断，真实补测按新cut进行。2075已实际观察同一正式实例35%份额、双方准确HP及三条真实到期移除；前两轮因测试时间/字段门、10秒退选倒计时与8秒实际期限冲突及后续自然死亡未完成全部验收，原失败保留。离场改用正常断线/真实Confirmed，不清owner或伪造回执。shape11和固定发射体仍属下一cut，不能由本体伤害或出生宣布通过。

第五批图腾实际重放已接纳4次52007；第四次睡眠转换出现原实例/事件投影同一原生标识碰撞，Map观察者中断，第五次尚未发技能。角色2965仍按准确epoch10/version177 Confirmed释放，五服务Ready/Unresolved0；后续实时批次已暂停到公共修复完成。原件为`six-book-emitter-cut5-001`，不把连接中断写成第五个技能拒绝。另从该原件确认，owned周期效果在既有出口只发布匿名HP，正在补[准确owner来源发布](../implementation/combat/owned-effect-source-publication-20261018.md)；新图腾数值须重新逐点验收，不能把旧窗口净差回填为精确pet伤害。

| 职业 | 账号ID/角色ID | 三组套装ID | 主武ID | 源神ID |
| --- | --- | --- | --- | --- |
| 御神鞭 | 5526/2958 | 304/305/241 | 23673 | 2 |
| 双刀 | 5527/2959 | 306/307/242 | 17386 | 3 |
| 镰刀 | 5528/2960 | 308/309/312 | 17397 | 4 |
| 双手斧 | 5529/2961 | 310/311/313 | 17388 | 5 |
| 剑盾 | 5530/2962 | 369/370/314 | 17387 | 6 |
| 小竖琴 | 5531/2963 | 371/372/315 | 17393 | 7 |
| 双手杖 | 5532/2964 | 280/281/320 | 17389 | 103 |
| 法书 | 5533/2965 | 282/283/321 | 17392 | 106 |
| 魔枪 | 5534/2966 | 284/285/329 | 18747 | 109 |
| 圣剑 | 5535/2967 | 286/287/336 | 17398 | 112 |

套装、主武、源神均由当前Catalog按原始client_id资格化后选取；这些ID只属于本批实际配置，不是生产白名单或数值回退。完整实例、公共发物单号和原始数据身份留在忽略证据目录。此表只证明持久配置，尚不证明全部套装触发、源神伤害或Boss效果。

## 法书环绕 CUT6 的实际范围与出生链缺口

[CUT6 原件独立审计](../implementation/combat/book-orbit-cut6-001-independent-audit-20261018.md)：真实2965左分支一次52015，完整十秒观察、接纳无取消。准确目标上八个52868环绕结果合计1121824，加本体132560，恰等于S53742目标实际HP损失1254384；Map同cast13／准确target incarnation记录orb0的lap0..7均committed，双方相应状态实际达到六层。只证明该内侧orb的真实命中，不把4个orb静态计划当作全部命中，也不从并存50372的伤害浮动宣称隔离增伤比例通过。

同批39762固定发射体实际template150出生，WireLevel1另记；HP686461约六秒后归零并Remove。但其正式绑定后漏入公共出生队列，原窗口没有120558/120569/120570、没有44113或正式retired日志，故本次是有限寿命fallback，**该CUT6批次的拉拽与1092未实际通过**。最小公共出生入队修复已独立编译／复用检查并纳CUT7发布，不由新源码或部署回填CUT6。原八份JSON及SHA全部保留，角色epoch12/v183真实Confirmed、owner/lease已释放。

[CUT7双目标专项独立原件审计](../implementation/combat/book-orbit-pull-cut7-001-independent-audit-20261018.md)随后实际通过：真实角色移动到A与A+5m生成两个原模板47941，仅一次52015、完整十秒；39762准确template150出生并实际发布120558/120569，同source484的120559伴随侧目标五次mode102非零移动，距离center从5m降至0.0625m。primary本体118696+8个环绕1170927=HP1289623，side8正环绕1165197=其实际HP，另一次真Miss独立保留；同一emitter在准确deadline后有正式retired提交日志→HP-686461至0→Remove，补齐本窗口公共1092链。两fresh目标incarnation各唯一，角色epoch13/v186真实Confirmed；root事后五服务Ready/47依赖/四端口/Unresolved0通过，两个目标保留。区域还正常命中既有61103/actorC000033A，另记7正1Miss合计642783，不入双fresh目标2454820账、不当Boss胜利；该额外目标对120557首层4有贡献，不能假设双目标独占区域后推算层数或精确增伤。其它orb、隔离数值／减速、图形和双队机制Boss仍保留验收边界。

## CUT7 技能级发布故障与原共同根恢复

剑盾2962的Road4重置在共同Commit/Finalize/Confirm之后，由Map发布技能级结果组时抛错；原退出未释放，Game/Map/Gateway一度Degraded。实际共同业务root是`fd61c413157e4c13aaf8e36cfdb834f1`；原记录`e97bb671...`只是一次CommonRelease RPC请求root，不能混作新业务操作。[故障与恢复原件独审](shield-common-release-whisper-cut7-001-audit-20261018.md)保留了原堆栈、未保存owner及精确两层root说明。

根保留原五进程，以真实2963向用户自有2962发送3条限频私聊，经既有正常可靠输出路径触发准确2962的presentation退休；原同业务root随后越过Release阻塞。日志能证明输出链实际退休及原共同业务续完，未暴露某条私聊对应的底层socket errno，不把sender的UI回声当恢复或送达依据。没有强杀、owner清理、伪回执或新实例接管：2962仍原epoch13自然v211/ownerfalse/lease0/当前Confirmed，sender2963epoch14/v195正常Confirmed；同五实例Ready/47依赖/四端口/Unresolved0。旧codec故障仍保留，真正修复与发布另记；此恢复不替代Road属性、技能数值或双队Boss验收。

[CUT8剑盾Road4新批独审](shield-road4-native-cut8-001-independent-audit-20261018.md)确认新epoch14实际重置后helper等待／解码S52112为[40]，再学习17节点并解码最终18节点，释放后PG同18节点Matched。原外层frames没有保存52112原hex（实际0条），故明确是helper解码＋持久一致证据，不冒充完整原包重解验收；CUT7失败／恢复仍保留。三个指定输入均接纳0取消：51401四段103663=对应HP、51407单88509=HP；51408只有本人53108 Buff、4.5s窗口HP0，不宣称heal。角色epoch14/v216正常Confirmed，事后C8五服务Ready/47依赖/四端口/Unresolved0。节点数、接纳和健康不替代全部道路被动／精确数值及Boss实效。

## CUT8 法书吸魂根存续期间的后继复测

[52011后继输入独审](book-siphon-continuation-cut8-001-independent-audit-20261018.md)已完成：真实54输入全部接纳0取消，18份自然队尾均准确消费；52011于目标C0000351/source489实际add TTL100t，随后同source准确Remove。严格在add后新发、实际删除前且扣1秒余量的保守TTL内，两次52001实际182558／290728各与HP等值，52002两段121999+121999与合并HP243998准确配对，均source2965／同目标；不计root添加前输入、52011本体或旧DOT。该存续根造成后继整族拒绝的问题在此范围复测通过，不据伤害值宣布隔离属性／概率或全部职业验收。角色epoch14/v196正常Confirmed、数据保留。

首次post默认比对因root已准备C9而把可变build当运行基线，原失败快照及空verify.log保留；C8真实五实例Ready/未决0且runtime与health匹配。另按固定C8发布manifest（B35BCE0...）严格核47依赖／四端口通过，完整`post-fixed`原件单独保留；不把C9未发布build漂移误报为C8运行故障，也不覆盖原失败。

## CUT9 魔枪事件12的实际延后End和返蓝

[C9独立原件审计](lance-kill-event-cut9-001-independent-audit-20261018.md)核14份原件SHA不变、实际Map区间逐字节一致：三只原模板40024/HP1833由2966实际52951击杀，各有HP1833→0和原生死亡/移除；原roll70/83自然未触发，第三roll4 committed。准确原52931 carrier GUID→不同的新投影GUID/1t期限→同GUID实际End→52942子GUID→53102同ParentInstance→本人source493原生蓝0→1完整闭合，未将admission的空ExecutedSpells误判为失败，也未用任意蓝层代替。

三次原carrier均真实Remove后再发52955，均接纳/实际动作/0拒绝0取消，只有第1/3轮分别114646、180565与逐点HP精确配对；第2轮0/Flags8是真实Miss，伤害未建立。22输入全部接纳不等于所有技能/概率验收；旧C7生产碰撞及C8稳定门误判原件保留。额外47941清理kill不计第四次真实击杀或概率样本。角色epoch14/v202 Confirmed，ownerfalse/lease0，post同C9五实例Ready/47依赖/四端口/未决0；本处理者只审计，无测试或生产变更。

## CUT9 首次 A44969 的战前入场范围

[五宠与战前超时独立原帧审计](boss-a44969-cut9-001-admission-pets-independent-audit-20261018.md)核对9份原件SHA不变：角色2962/2965/2963/2961/2958各有真实槽0同步、level80、active1及准确主人 S36124，源神6/106/7/5/2分别为C0000341..345，实际模型Picture与HP/MaxHP均符合保留计划。只证明出战出生/归属，不证明15招、伤害、治疗或图形表现。

本批在全员移动之前先等待都可见Boss，远处2958与Boss实际相距351.7001m而未收到其出生；近处四人收到44969/C0000347的完整10815188HP。实际Casts/Engagements/Formations/Encounters皆空，S219/S8941/S47988各0，无拉怪，故是测试战前前置超时，不能写成Boss战斗失败。五人均原同代Confirmed释放：2962epoch16/v223、2965epoch15/v202、2963epoch16/v201、2961epoch13/v71、2958epoch16/v106，OwnerPresent=false/lease0；post认证Ready/47依赖/四端口/未决0。新等待顺序改为实际Move/ack后再等全员可见；远处主人聚集导致旧宠视图AOI移除的剩余具体风险及首次召唤前聚集建议已独立记入报告，001原件不回填。

## CUT9 A44969 第二批的实际phase0与节奏诊断

[002独立原帧审计](boss-a44969-cut9-002-independent-audit-20261018.md)核对2813帧和9份原件SHA不变：五人各有本人S65238到Boss点，远处2958随后实际可见准确C0000347；本轮已进入实战，001战前超时不回填。2962初始pull22675、首pulse23809各有准确source/target S219及等值Boss负HP，合计46484，Boss仍10768704/10815188（99.570197%）。phase0的37533实际cast1/2/3均有五成员本人结果，每次四人伤害与HP等值，2958三次均Miss0；不只有Boss动作。没有到80%/37534，没有Boss死亡、胜利或完整队伍贡献验收。

下一普通输入的本人S1978明确echo31053/code0，距上一Started1073.9767ms、FFFF切片104.829ms；原clock18t，当前公共准入既有14t=1400ms期限仍未满，mode2不清deadline。code0仍是通用拒绝、原件没有服务端精确错误或第三输入SendAt，不把关联当精确原因日志。旧等待器未识别此拒绝为终态，等首结果后有界断言退出，属于测试节奏/观察处理，不能写成生产故障；之后的clock等待和拒绝即时处理源码不回填本轮。

五宠6/106/7/5/2有真实槽0/level80/active1与准确owner出生，actorC0000350..354；但2958的C0000354在pull前19.2631ms收到本人视图移除、无重出生，五宠来源S219/S8941/S47988均0，故只证明出战绑定，未证明宠物参战贡献。五角色均正常同代Confirmed释放：2962epoch17/v226、2965epoch16/v205、2963epoch17/v204、2961epoch14/v74、2958epoch17/v109，ownerfalse/lease0；同五实例post认证Ready/47依赖/四端口/未决0，ArchivePending1保留，数据保留。后续五宠、全员技能、阶段与自然击杀及稳定性仍待真实验证。

## CUT9 魔枪左Road3与三蓝真实消费

[两批原件进一步独审](lance-left-road3-resource-native-cut9-20261018.md#两批原件独立重解)重解835帧／9输入及31份不变原件：第一批reset/learn的S52112完整hex另存NativeWire，准确19节点与释放后PG一致，第二批不重复学习。source507一红二蓝由52951→52954→52955实际生成，真实52959约27.6ms内准确移除两印记；三蓝source509按52954→52955→52954→52960→52955实际执行，52960约23.7ms准确消费三层，choice结束空印记，最后52955另行再产蓝一层，不能把局部快照当最终仍空。

八个有伤输入的同source/skill/target S8941切片各与对应实际负HP精确配对，多切片可能合并为一条HP；仍不以窗口量宣称隔离body公式。52960无木桩伤害／目标HP0，但本人另有+981HP及source0匿名S219恢复，精确技能源未定。本人52928／52931／52960有限根同source509实际add TTL50/50/49t，随后在下一52955窗准确Remove，接收间隔约5.518／5.016／5.016s；返印与精确5秒边界不由此升级。两批同代epoch15/v227、16/v230真实Confirmed释放，五实例Ready/47依赖/四端口/未决0；数据保留，无Boss胜利或全部道路数值结论。

## CUT9 三阵002核心真实重放

[三阵002原件独审](granted-formations-cut9-002-independent-audit-20261018.md)核928帧／14份不变原件：7输入均接纳、各1真实动作、0拒绝／0取消，其中5次阵法各扣11110一件，真实旧库存193→188（原slot0实例93→88，slot1仍100），Granted0，缺物测试未执行。双方本人120864/65/66根同source511实际互斥，51410普通族在阵法替换时仍活，不能混成同一互斥族或把后来的自然到期当替换。

51703依实际registered88／模型g完整时序观察5167ms，一次cast88自指本人，实际S53742 +6203配source0／8200／FFFF匿名S219，51690→57893，精确技能源仍未定。随后真实蛇阵撤重门，本人MaxHP／HP均57893→51690并有-6203夹限；不是001退出阶段的迟到结果回填。真实16m外旧蛇仍活，下一新阵输入约777.7ms后准确清旧且不加远处新阵；回到4m重新得根，源正常Close约512.3ms后受益者本人准确Remove未到自然期限的根。双方epoch21/v252及v216正常Confirmed、数据保留，post五实例Ready/47依赖/四端口/未决0，ArchivePending1保留。此为CoreFormationsOnly；event4受击易伤、隔离公式、缺物拒绝、原生组队UI／外观与Boss仍未验收，001失败原件保留。

## CUT9 A44969 第三批治疗与旁怪

[A44969第三批治疗与旁怪独审](boss-a44969-cut9-003-healing-independent-audit-20261018.md)确认连续合法普通输入，不再出现本轮S1978。前三次51703各指定队员确有本人正HP发布，但展示来源匿名、净值可能合并同期伤害，不能把healer的`TargetHpDelta=0`解释为队友没恢复，也不能把正发布值当独占治疗量。第四次法书实际余血10097被37533清零，Map明确以`skill-target-no-longer-alive`取消准确cast54；不是治疗距离或目标映射错误。旧场地另有61103，对剑盾产生7881额外普通伤害，独立分账；不能把它的4个58046动作当成已经造成技能伤害或法书致死来源。全员同代Confirmed、数据保留；尚无80%阶段、全员逐宠贡献或Boss胜利，下一批迁到实际观察过的另一场地并分散站位，原失败不回填。

## CUT9 A43680 原失败与 CUT10 本场首胜

[A43680 C9独审](boss-a43680-cut9-001-independent-audit-20261018.md)确认58040/58046各有同cast双受害者本人HP，五成员299506、四宠171013，准确对应Boss1342088→871569。第五源神2仍活、无AOI移除或技能结果，20s未起手；原失败、全部角色与业务数据保留。公共float追踪边界修复及与现场量化格吻合的纯算法诊断见[C10实施记录](../implementation/character/eidolon-owned-approach-cut10-20261018.md)，不能由1/16原帧补造旧权威float。

[A43680 C10首胜独审](boss-a43680-cut10-001-independent-audit-20261018.md)重新解9778帧、9份不变原件：2958同保留源神2的新actorC0000346在相同原生停止编码后实际54001/cast19，22914与BossHP-22914精确闭合；原严格距离/碰撞/身份门保持，本case恢复。五成员/五原宠均在本场先有准确结果和HP，58040/58046分别有真实同cast双人受击，Boss实际1342088→0且五流原生死亡。末次合并HP-84321与52210/38839显示量分开，MaxHP key6 -134209/+134209不计伤害；不凭合并帧猜独占最后killer。五成员存活、同代Confirmed，事后固定C10五实例Ready/47依赖/四端口/未决0。

本场20技能输入19接纳、1个51705 CastGate拒绝、51702因Boss死亡取消均保留，`FullProfessionAcceptance`和`FullEidolonSkillAcceptance`仍false。它是A队43680一场胜利，不回填C9，不等于B队、多类Boss或重复稳定性通过。

## CUT10 B43680 第三批单场胜利

[B003独立原件审计](boss-b43680-cut10-003-independent-audit-20261018.md)重新解6298帧、9份原件SHA保留：复用自然满血的C0000361，镰刀本人25条Boss HP变化合计−1342088恰到0，另外四流分别计入自己的S53742／S45144也各自闭合到0，五流都有准确S63709死位1。phase0 58040/cast60和phase1 58046/cast64均有同cast两名玩家本人正结果与负HP；90%边界由实际1217558→1200954负HP及后置快照确定，不用发送时刻。净HP不强行等于同窗显示伤害，不猜独占最后killer。

五成员均有准确本人贡献，战后镰刀／圣剑／杖／魔枪／双刀HP39819／42337／48605／34616／39144，全部存活。五个本场原绑定宠4／112／103／109／3分别C0000362..366，首个准确Boss伤害21044／22056／29285／32810／39255各与主人视角HP等值。希瓦此次是新54028/cast67真实selection与结果，后续cast82相隔9061.7869ms；未把一个cast六切片冒充三次尝试。Partner4范围技能命中其它四actor另分账，不入本Boss贡献；两次51604本人正HP窗口仍留匿名来源边界。

7技能输入全部接纳0取消，五角色同代Confirmed、ownerfalse/lease0、Failure=null；post同五实例Ready／47依赖／四端口／未决0，Archive Pending1保留。该时间窗Map无ClockFault／collision记录，stderr为空。B001死亡、B002早到HP／15秒截尾原失败及C9真实Miss均保留，修复与005原帧回放另见[观测器独审](boss-b43680-cut10-002-area-replay005-independent-audit-20261018.md)。本场不证明全部职业技能、三十宠技能、共享timed阶段机制、多类Boss或重复稳定性通过。

## CUT10 盾墙7014准确原实例三段

[盾线独立审计](shield-line-cut10-001-independent-audit-20261018.md)重解3222帧、11份不变原件，Map有限追加230945字节与真实实例原区间一致。自然61103的58046/cast45前盾4041、后琴4345各配本人负HP；第二次实际51406后，cast53由准确51123/slot2/instance1d3932d8…、2962同incarnation明确排除2963，前盾1007与HP-1007闭合，后琴本人无结果/负HP/58046新根。同source500的200t源真实S28356删除后，cast56双本人4006/4478再次精确配平。

首轮cast46/47及第二轮cast52自然MISS未达正例门；cast48起手在删除前247.3692ms，实际切片在删除后256.9316/502.9353ms，不误写存续时漏挡。两次51406均本人准入/动作、0拒绝0取消，旧CUT9短窗退出失败保留。盾epoch24/v266、琴epoch24/v225正常Confirmed、ownerfalse/lease0；post固定C10五实例Ready/47依赖/四端口/未决0。本受控Boss仍有13610433HP，不计五人Boss胜利，普通减伤倍率、其他几何与全部职业验收仍有边界。

## CUT10 魔枪左三红正式自身增益

[本批独审](lance-left-threered-cut10-001-independent-audit-20261018.md)核同一52965左控制器真实选择52957，三次52951各有实际来源伤害与目标负HP；正式52917/source503/stack3在选择后51.981ms准确Remove，After无红蓝印记。52957/52966短载体随后真实删除，同源52919/20/21/22各有实际107t剩余与本人属性S8825变化，MaxHP52942→55883、Defence10098→10704；因此应记自身增益已进入公共属性出口，不能继续仅列action-only。这里使用C_Enchant身份，不误串同号琴C_Spell。

四根完整自然到期、减伤8%／武器伤10%／技能伤6%及六属性精确6%仍未隔离，同窗其他临时来源退场必须保留。当前自增益图没有直接目标伤害合理；本批没有增益后攻击或挨打，不从零目标HP推断buff失效或精确数值通过。2966左60、epoch19/v239正常Confirmed，19Road持久匹配，原件及有界Map副本SHA留独立JSON，不删除数据。

## CUT10 圣剑右52603四形态真实持按

[原帧独审](holy-charge-cut10-001-independent-audit-20261018.md)重算四个fresh47941上的当前C59811/control1或0、C44639及实际Move/ACK：direct/short各一次52603动作及一击129075/120172，与准确目标负HP配平；full的51166一次动作五击257859等于目标HP -51571/-206288，1000→0仅一次，晚keyup后无新动作、额外击数或重复0帧。cancel实际移动后S63186，零动作/结果/目标HP，1000保持。通用receipt仅按请求ID统计，full Actions0不否定真实51166；子效果HP为0，不能补造子HP。

Map append原始85674字节SHA逐字节相符、该段无OwnerClockFault；2967右60/registered88、epoch10/v196正常Confirmed、Road不变，四诊断目标保留。该批只验52603→51166，接收时钟不是精确服务端计时器；左分支/其他held技能、精确+100%倍率、眩晕控制、图形持按条/动画与Boss战均另有边界。

## 十只源神的三十招覆盖边界

[当前三招诊断与最小专测清单](eidolon-ten-current-source-skill-coverage-20261018.md)限定十只已拥有源神，核当前规范原值、既有Catalog成功导出与十份C9真实出战计划；没有重新构建或执行Catalog。30招为23纯敌伤、2敌伤附带队伍增益后代、5零伤队伍辅助；十只首招均可敌向伤害，不能因所谓首招辅助放宽逐宠正伤门。C10五宠贡献与全部三招/HOT/次数盾/增益语义分别记录。B C9希瓦六Miss只有一个54028 cast48，公共OwnedCast按cast/目标缓存一次命中Outcome，不是六次独立抽样，也没有可从wire补造的roll。守护/连携/手动与熟练度升级仍不属于此三基础招自动出战入口。

## CUT10 两队43460各双轮：自然胜利与时钟稳定性分账

[A队双轮独审](boss-a43460-cut10-two-rounds-independent-audit-20261018.md)核49096原帧，[B队双轮独审](boss-b43460-cut10-two-rounds-independent-audit-20261018.md)核13116原帧并严格排除混入Encounters的A记录；原件SHA均不变。四场各有本场五名本人普通攻击、同五只原宠准确source正伤与主人视角BossHP、100%/95%独有56174/56175及56176范围双本人受击；共享timed56176还各有95%后新的S50740→动作，不凭HP阈值或旧起手代替阶段。每只Boss原HP1037156实际到0，五流均有准确原生死亡；加上A/B43680已有两场，累计两种Boss六次自然胜利，全部角色/原宠数据保留并同代Confirmed释放。

A两场间0.2733ms，全员已≥90%，没有新增治疗；A1实际盾HP62223，旧摘要54792的懒枚举漂移不回填。B两场间78.6656063秒有法杖51604四次真实接纳/动作，镰刀23962→74390、魔枪48045→52942后全员≥90%才开下一场，无GM战斗回血或换宠；匿名HP/旧HOT限制独占治疗数值归因。B1旧HpAfter读到第二场值，B2魔枪死亡点41266与本人Close前六次正HP后的51906分开；31条A输入全接纳0取消，23条B输入全接纳但三次死亡邻近取消及两项未发输入的caster timing资格缺口保留。56176当前3%MaxHP周期有真实根与兼容HP残差，但匿名、直接伤害/恢复合并和刷新不能改成逐点唯一effect数值已确认。

有界Map原区间[1379140,8277826) SHA E0DDBEFE…4EF5113明确在B2 **06:10:59.2027654** 记录2960/准确incarnation的`periodic-health-biology-effect-sources-unqualified`、faulted=True；早于Boss首死亡1729.175ms，亦早于正常Close，不是死后收尾。随后仍有真实HP/死亡，但源在期限前关闭，后续根到期没有完整观察，不能推零故障稳定性通过。原complete的BatchPassed=true保留，独立稳定门为未闭合；后置五实例Ready/47依赖/四端口/未决0及空stderr不抵消这条stdout故障。C11吸血源码/构建未发布，公共来源资格修复与同序列复测另批推进，45903及十宠三十招/全部职业效果仍未验收。

## CUT12 反射002：一次实际反伤与stderr发布碰撞

[独立原帧/双日志审计](shield-reflection-cut12-002-independent-audit-20261018.md)核775帧、11份不变原件：基线NPC1782与盾本人HP-1782配平；实际51404有40994/16863 cast2，51370/source481/剩余259t正式出生。准确盾2962→C000034B/effect51370 S45144 **-335** 与Boss13613206→13612871闭合，琴本人也见-335，不能记成完全未反射。

随后盾新普通Started2096未收到最终FFFF切片，只保留本人-1677、+3970及source0恢复3970；active严格门false，20%/5%数值及概率未隔离。**06:35:54.0007278** stderr准确2962/incarnation c67f8a10…的51370普通载体26秒与事件投影0.1秒同nativeSource481/MultipleSourcesFalse发生碰撞，BuffDisplayLifecycle抛异常、observer/presentation退出。原根Remove未观察到、后续期限超时保留；不把观察中断改称runtime期限已坏或三段通过。

stdout原[9525,33515) SHA77BB9D1F…8F727D与保存append逐字节一致、scope无clock；stderr固定[0,2355) SHA A9D2C1A9…B64FDC补出真实发布故障，故stdout-only及Ready并不足。随后NPC实际+31036明确originUpdateActorsCore/phaseRoam/returns1，琴原HP也回13643907，单列归巢，Boss仍活、不计五人胜利。双方epoch27/v280及v233正常Confirmed，Road18节点不变、数据保留；post五实例Ready/47依赖/四端口/未决0、Archive Pending1不抵消故障。公共纯一次HP投影策略修复及新Boss同目录双日志/ScopedMapFaults门是后续源码，尚未本轮真实验收。

## CUT14 反射三段真实重放

[独立审计](shield-reflection-cut14-001-independent-audit-20261018.md)核1615帧、12份不变原件和双Map固定区间：首S4038盾HP=Max66331，双方实际满血而未GM heal；61103最早出生13643906与后续Max key6+1分别记录。基线新普通1782配本人HP且无反伤；唯一51404接纳后原51370/source449广告260t，存续窗口四条准确S45144反伤 **2105**，全批六条 **2775**，盾Boss13613206→13610431及琴每条自身视图负HP对应，未重复计算属性帧。原根真实Remove接收间隔26106.5036ms后再等新Started，1677受伤无反伤；三个窗口实际通过，精确20%/5%及概率仍未隔离。

全批51370只有一条正式Add/Remove，纯一次HP包装未另占同native槽；source449不是runtimeGUID。原根退场Max74908→66331、本人的73231经-6900夹限到66331，夹限不计Boss来伤。琴实际C59811/51703目标2962、8m在当前25m内，本人受益者HP53039+21869→74908；展示来源匿名且有上限裁切，不能把21869当未裁切公式或唯一技能源治疗量。两次自身source0/2097恢复也另记。

固定stdout[2310,142541) SHA532B3DD1…811B065、stderr[0,0)与原append一致；本队及Boss无scoped clock/observer/collision，保留三个无关ambient112837故障，不能写全Map零fault。双方epoch29/v286及v238正常Confirmed、Failure=null、Road18节点/分支0不变。受控Boss仍活，退出后+33476有明确Roam/returns1归巢诊断，不计五人Boss胜利。post固定五实例Ready/47依赖/四端口/未决0，Archive Pending1；旧C12真实335但碰撞失败、C13首包HP前置失败均保留，后续AB43460仍按新原件独立验收。

## 可复跑入口

- `uv run --frozen task server:ten-profession:prepare`：仅真实身份/等级/技能耗材/主武准备，保留数据。
- `uv run --frozen task server:six-profession:wire`：仅加载完整既有六身份；`HXSY_SIX_PROFESSION=shield|book|harp|lance|holy|staff`限定角色，`HXSY_SIX_BRANCH=0|1`选择真实分支，`HXSY_SIX_SKILLS`限定本批输入，`HXSY_SIX_ADMISSION_ONLY=1`仅验证真实入场/释放。证据目录由`HXSY_SIX_PROFESSION_EVIDENCE`指定。
- `HXSY_SIX_ROAD_NODES`可指定完整含40的当前合法节点选择，`HXSY_SIX_ROAD_RESET=1`先发真实重置、再真实学习，保留金币扣除/全状态回包和Confirmed释放后的持久节点核对；`HXSY_SIX_OBSERVE_MS=1000..30000`指定实际观察窗口。该入口已有20套配置、343职业×节点真实学习及持久核对；逐项战斗效果、精确数值和完整原包覆盖仍按各独审范围，不能由节点学习全覆盖代替。较早Task仍引用旧隔离输出，重跑前必须核对当前明确冻结的DLL与运行依赖。

最终记录须逐项增加实际终态、修复依据和剩余边界，完稿后完整归档并更新在用正文。本页不提前宣布任何新职业或Boss验收。

