# 魔枪击杀返蓝与剑盾线阻挡真实专项入口 2026-10-18

本记录接续 `lance-mixed-release-cut3-20261018.md`、`../implementation/combat/lance-kill-event-cap-candidates-20261018.md` 和 `../implementation/combat/shield-linear-block-current-candidate-20261018.md`。本轮模块工作是公共可观察性与 test-only 专项入口；服务启停、构建及真实账号运行由总负责人统一执行。没有创建夹具、删角色、直接删资源或 GM 伤害伪造击杀；原失败不回填。

## 公共死亡/非攻击事件提交记录

CUT5 新增 `SharedSceneNonAttackTrace.cs`，并在既有 `SharedSceneNonAttackEffects`、`SharedSceneEquipmentEffects`、`CandidateCombatEffectRuntime` 的窄区域补诊断。真正 biology 正HP→0时捕获 victim actor/incarnation、biology、death sequence、准确当前存活玩家 killer incarnation；奖励归属不是 killer，GM死亡不计本专项自然击杀。死亡捕获关联用独立 correlation，不替换既有共同提交或防重标识。

`biology kill capture` 仅表示死亡捕获，`nonattack event trace` 的 captured/queued 不是成功。每个事件保留准确 event12 正式源 instance、effect、原 caster/incarnation、stack、等级、AppliedAt/ExpiresAt/SourceKey；已移除、过期、替换、owner/caster不再有效各有独立状态。短期共同预留仅 defer，不能丢事件或宽放 reservation。

沿用原概率调用，在原唯一一次抽签后记录 Roll/Probability/RollObserved，不新增、重抽或改决定。只有原 `TryCommitCombatEffectStateCore` 返回成功后才标 committed/MutationsCommitted=true；拒绝/未提交另记。ProposalTraceId 是只用于诊断的同一提案关联，不冒充现有持久 operation。实际提交 mutations、outcomes、ExecutedSpells 保留来源槽、parent effect/instance；后者只记录真正解析并执行的1999调用，不以资料中存在53102当作执行。wire 与 typed 记录继续分别保存。

总负责人已报告 CUT5 完整构建0警告0错误并发布Ready；这不证明 event12 实际抽中、返蓝或稳定性已通过。本模块没有在冻结后另跑生产构建或 live。

## LanceKillEvent 原生入口与严格边界

入口 `FiveServiceLiveProtocolTests.LanceKill.cs::LanceKillEvent()`。必填 `HXSY_LANCE_KILL_MAP_LOG` 指向当次实际部署 Map stdout；可选 `HXSY_LANCE_KILL_EVIDENCE`、`HXSY_LANCE_KILL_ROUNDS`（1..12，默认12）。Program/Task由总负责人登记。

复用完整六职业 `six-profession-party-experts60` journal，再选真实2966；右60实际controller52974，selector27 choice52972只在真实marker组合及当前control资格下使用，不要求永久授予、也不手工登记。Road通过正常原生重置与学习置为[40]，记录真实金币；没有制造经验或刻印。清理旧红蓝也只能填满真实3层后走当次合法释放，核准确sourceKey移除。

以47941高HP木桩接受当前52954/52955/52963真实生产、原冷却凑3蓝；再由公共 canonical spawn 建立40024自然等级19、模板HP1833的敌人，实际birth HP/max须相符。S36124 WireLevel单独记，不把常规wire1误当战斗等级覆盖。正常移动、无源神，不改HP/level/概率。52972短观察后等当前KFM/motion真实结束，准确52931仍在有限期限内才用已冷却52951自然首击；错过窗口不伪造消费。

严格成功必须同时具有：自然实际死亡及 killer、原52931生存窗口与准确正式实例、原50%抽签命中、同一 committed 提案的52942 mutation、实际53102 invocation和其准确52942 parent instance、蓝marker真实0→1提交与独立原生蓝1。只见技能接纳、蓝层或资料链接不能通过。真实概率 miss 是未抽中；上限12次自然死亡轮，第一次完整证明即停止。所有 miss/错过TTL/未消费保留。旧52931自然到期后继续合法技能，另核无原ClockFault/source guard，不能仅accepted宣布旧问题解决。

## CUT5 第001轮实际失败与修正

原件 `work/logs/20261018/lance-kill-event12-cut5-001/` 完整保留；该轮在任何战斗技能前停止，错误为 `Native reset lacks exact gold debit`。原记录如下：

| 项目 | 原实际值 |
| --- | --- |
| GoldBefore / ResetGold | 9,987,000 / 13,000 |
| 即时在线PG读取 | 9,987,000 |
| 正常释放Confirmed后的PG | 9,974,000 |
| Road | [40]，最终完全一致 |
| owner | 原epoch9/version134 → 释放epoch10/version167，owner=false、lease=0 |
| CleanupFailure | null |

这是测试把旧异步PG前缀当即时Game发布视图导致的误拒绝，未发52972/52951，不计魔枪技能或event12失败，也不计玩法覆盖。修正后即时PG只作观察；原生 coin1 S30580第一个绝对余额核本次准确扣费，后续真实奖励/货币发布纳入同一余额序列，最终Confirmed PG须等于最后实际发布余额，不能猜杀怪奖励为零。最终Road也只在Confirmed权威前缀核对。不重发原重置、不清owner、不伪造回执。

修正后测试源码SHA `4ca1a72449098d09588fc1706a015de68ca3ca234754666b9585aef763b36fae`。原001全部文件字节数/SHA与当前相关源码快照见 `work/tmp/lance-kill-line-test-checkpoint.json`；checkpoint中的当前共享源码可能带后续CUT6 hunk，不能拿它冒充CUT5部署哈希。修正后待总负责人统一必要test-only编译/真实复跑，本模块未运行。

## CUT6 第001轮：未闭合链与合法NoOp修正

原件 `work/logs/20261018/lance-kill-event12-cut6-001/` 保留，不覆盖前轮。正常释放为Confirmed epoch10/version167→epoch11/version171，owner=false、lease=0、CleanupFailure=null。52954/52955/52963三个producer均接纳无cancel；正式controller52974/choice52972当前资料规定First52917、Second52918，实际52918依次为1、2、3层。辅助120098的stack3、120099的短TTL均不能代替这两个正式输入，也不据其判断填充过度。

真实拒绝是04:08:36附近52972的`SkillPending`，不是marker不足。52963 cast35完成本地motion不等于所有chain hops完成：当时hop1仍在推进，04:08:36.737进入hop2，04:08:36.847对新生40024/0xC0000354造成actualDamage1833并真实致死。该死亡来自此前52963、缺52931有效event12窗口，绝不算52951/event12专项成功。原capture correlation `8089b904-0959-4f25-adce-790733de5db2`、victim incarnation `477dcbfe-f9fa-48ab-8bf2-e4f531ba3ebe`、killer2966 incarnation `585c5ed3-dab4-4393-8ccb-3c5d2b0158c5`保留供查。

测试最小修复只保留当前非chain的52954/52955；静态核selector10、与release同一对正式marker及capacity、只增加第二蓝marker、shape0/16且无ground。每次Cast继续等真实motion End与当前cast gate，正式组合满足即停止发下一producer；没有把未知链时长改成固定等待或放宽服务端SkillPending。源52963的链式伤害已经另批覆盖，本专项不必再次调用。

本轮入场前Road已经[40]。当前公共`CharacterAdventureRoadStore.PlanState`只在reset且有效节点数>1时收费；[40]收到原生重置回包但Changed=false、Gold=null是合法NoOp。原GoldBefore/Confirmed均9,974,000，NativeGold为空；前版测试仍要求13,000扣费是测试误拒绝。现在先按当前合法节点区分paid-reset/native-reset-noop，保留真实原生动作及最终节点；paid必须在战斗前收到准确原生coin1扣费，NoOp允许没有S30580且禁止凭空扣费。最终Confirmed仍必须等于末次实际原生余额；若全程无货币发布，则必须保持准确入场余额。真实后续货币变化仍纳入流水，不按猜测奖励常数核算。

本次test-only源码SHA `5af6071a0e2e2b7d5a126966dc837940e46416c189adbc739ab72960571c9a11`，仅静态diff检查，已交根CUT7统一必要tests-only编译；本模块未执行live/启停或生产修改。后续真实运行才能判定新入口、52972准入和event12完整链。

## ShieldLinearBlock 真实线形专项

新增 `FiveServiceLiveProtocolTests.ShieldLine.cs::ShieldLinearBlock()`，复用同journal真实2962剑盾、2963小竖琴。只通过真实native选剑盾左60与实际51406授予；最终正常Close/Confirmed后核左分支持久，不改Program/Task。

必填 `HXSY_SHIELD_LINE_MAP_LOG`；可选 `HXSY_SHIELD_LINE_EVIDENCE`、`HXSY_SHIELD_LINE_BOSS_ID`（默认61103）、`HXSY_SHIELD_LINE_WAIT_SECONDS`（20..120，默认60）、`HXSY_SHIELD_LINE_ROUNDS`（1..5，默认3）。候选Boss保留当前AI的20%战斗选择，不能加成100%、延长51123或刷新源等技能。

先由真实竖琴普通攻击拉怪建立仇恨，停止自动攻击，双方真实move到当前Boss前方期望5/10距离。期望坐标仅用于列阵，不是选取证明；每次实际S47988都记录Boss当前原生起点/aim、双方当时原生位置，并检查真实同线、前后顺序及命中期间未移动。Boss自然移动后在其原生准备/动作外正常重新列阵。维持只允许现有原生友方治疗，保留治疗来源、HP与拒绝；战中不GM回血。

三个阶段分别严格核：

1. 基线：同一实际 source/cast/skill 线形动作，前盾/后琴均有非Miss直接结果，双方各自HP流有等额负变化，负HP总和与直接结果一致。后排没命中不能当基线成功。
2. 生效：真实51406→51123 Add/sourceKey/有限TTL。当前同cast/skill typed记录须含准确owner/caster incarnation、effect51123/slot2、正式instance及后琴excluded；前盾有真实非Miss结果，后琴无结果、负HP或root。51406根还带2048(-100)，所以前盾真实命中0伤害是合法边界，不能强求掉血；若前盾有正伤害，则还核其等额HP。原生sourceKey与typed Guid是不同身份域，仅在本专项隔离的唯一源生命周期内关联，不声称协议直接提供Guid桥。
3. 到期：等待准确51123 S28356/sourceKey实际Remove，不能只看本机TTL推断。相同几何下再次实际线形命中双方并核直接负HP；只有生效无后排结果不足以通过。

S8941没有castId，关联保守限于当前实际Boss/skill、当前模型hit offsets±500ms及下次同skill Started截断；自己的HP与直接结果在250ms内等额，记录此本地关联边界，不冒充协议提供castId。原生位置/移动、每个未通过window、实际cast、所有HP/结果/root、原始Map追加范围与SHA分别保存。

active有限期限可能未抽中20%线形动作，最多自然冷却重试3轮（可配置1..5），每轮都先等真实51123移除，不续Buff。`random-line-not-observed-in-natural-window`、`line-observed-without-required-real-geometry`、`same-line-observed-without-complete-hp-or-source-proof`分开保存；有界耗尽为 observation-incomplete，不能宣布阻挡故障或通过。任何自然角色/Boss死亡保存原件、正常释放，不能GM复活续成成功。

本专项源码SHA `ae211409d6cd3c0b37d43a67edfef105a4a24f62a4348a7e0e386b3cc0ff553e`，本轮仅静态diff检查，未编译/live。真实前盾自身0伤害的修订适用于旧7014文档后续验收条目，原表述“阻挡者必须掉血”不是正确强制条件。

## CUT7线形第001轮：受击本人出口与友方资格原件

原件 `work/logs/20261018/shield-line-cut7-001/` 保留。正常释放盾epoch11/version175→epoch12/version179、琴epoch12/version190→epoch13/version193，均owner=false、lease=0，盾左分支持久为0。61,103实际actor0xC000033A。该轮只到baseline，有9个原生58046 Started、8个已评窗口Geometry全部true；未发51406，不能计7014生效失败或通过。

原baseline被测试自己的observer门误拒：Evaluate只从琴2963的观察流提取S8941，却要求同时有盾2962结果。原件实际恰有9条盾本人target2962结果和9条琴本人target2963结果。cast1琴4341/本人HP-4341，盾3812/本人HP-3812，约在同一Started后1006/1056ms；cast3琴4950、盾4014也各自等额HP。其余有真实Miss，均保留。测试原failed窗口不回填为PASS。

test-only最小修正改为每个受击者只读自己observer的S8941/HP流，保留准确Boss/skill、同一原生cast时窗、模型Hit/End、后继同skill截断、实际位置与等额HP门；原生frame按(observer,At,Hex)去重，不把AOI副本重复计数。源码SHA `8012d3487e28cddca8812152d84eaa8d6529b296865a13d67cb464c70aab61db`，静态diff检查后冻结交根统一必要build；模块未运行live。

相同已确认的出口事实也影响未跑的两队Boss AOE记录：原`ObserveBossAreaCasts(leaderFrames,...)`只有leader本人结果，无法凭该流证明至少两名实际受击者。已向根指出调用/helper应保留单leader S47988作唯一cast时钟，但结果/HP从encounterFrames各victim本人流取一次；仍须准确Boss/skill/Hit/End/后继边界和每target实际负HP，不能通过去掉多目标门解决。

三次51703→2962的真实业务拒绝另记，不归observer错误：

| 输入UTC(+08) | monotonic请求 | caster实际XY | target实际XY | S40994拒绝At |
| --- | --- | --- | --- | --- |
| 04:13:54.2259014 | 639521287844 | (491.0625,651.875) | (486.0625,651.875) | 639521310243 |
| 04:14:10.2841271 | 639681870101 | (498.5625,651.875) | (493.5625,651.875) | 639681892231 |
| 04:14:17.8208226 | 639757237055 | (502.3125,651.875) | (497.3125,651.875) | 639757255418 |

三次均caster2963/target2962、双方活HP、实际原生位置距5；RequestHex=`A3E9F7C9920B00000000`，拒绝S40994=`22A0F7C900000000000000000000`。两人setup各收到`[GM] team 成功：队伍 2962`，对应At639224474154/639225050713；之后本入口没有离队输入。GM回包不替代当刻Map SameTeam/targetVisible内部事实，不能由近距离或同队文本假放行。双方原生位置、完整Ack、队伍回包、原件SHA保留在 `work/exports/20261018/shield-line-cut7-001-heal-observer-audit.json`。

只读定位发现当前`MapRuntime.TargetSkills`对友方peer也调用`ZoneSceneRuntime.IsVisibleAsync`；后者只认sentPositions，该表由LocalSceneState的biology候选填充（`LocalSceneState.Advance`只取Kind.Biology），peer player没有这份已发布membership。self特例故本人恢复可以准入。实际reason合并了visible与FriendlyTarget门；这给出公共peer可见性断口，不能擅自把当前列表解释成队友已发布证明。根负责继续正确源身份/AOI资格；本模块未改生产，也未将拒绝归咎健康问题或宽放友方门。

Map追加范围还包含三个既有biology源0xC000030A/B/C的112837→45926 kind6 ClockFault；它们不是本次Boss/玩家源，已定向交根按多cut已知故障保留，不重研V15，不因此把7014已验收或此轮baseline错判成该故障。

## 无DOT候选只读核对

基于当前规范SQLite、完整Boss actions/birth/stage/timed与全部effect后代，未使用V15或绕过失败IDA：

| Canonical Boss | 当前完整图 | 本次选择结论 |
| --- | --- | --- |
| 43680 豺狼王，Lv74/HP1,342,088 | 58040 shape1，effect58040 Kind2 period10tenths，3001(-20,-20)，duration80tenths；另58046 | 有DOT，不适合2075每cut直接NPC结果/双HP严格配对 |
| 44969 X-486，Lv70/HP10,815,188 | phase100/100% 37533 shape7/extent4，2051(-50)；phase80/100% 37534 shape2/extent8，2055(1,1,1)；无period/child/event/birth/stage/timedHP | 无周期HP伤害，适合公共2075真实16距离隔离；不能把S36124 wire1说成战斗Lv1 |
| 61103 泰塔尼奥，Lv47/HP13,643,906 | phase100/20% 58046 shape1/width2/range30，准备1.5秒、hit0.6秒/CD7.2秒；2039(0,-50)，duration80tenths；无period/birth/stage/timed | 本7014 baseline/active/expiry首选；自然20%观察须保留未抽中边界 |

只读候选计划/脚本保留在 `work/exports/20261018/shield-linear-block-boss-candidate-plan.json`、`work/tmp/shield-linear-boss-candidates.py`、`work/tmp/transfer-boss-periodic-readonly.py`。当前C表原值与说明支持本地业务选择，不把C表当准确S端定义或官服算法；这些静态结论不等于真实Boss运行或7014通过。
