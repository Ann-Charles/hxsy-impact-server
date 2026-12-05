# C15 Boss 原生普通输入与场地隔离修订

日期：2026-10-18。本记录仅梳理指定C15原件、当前测试源码和冻结清单，不改变旧结果，不代替逐项原帧审计。本轮只维护此文档，没有修改生产/测试/central/status，没有构建、实跑、启停服务或写PG。001、002的真实拒绝、003的混场死亡、004的预算失败及005的B死亡均保留，不能以新源码回填通过。005的A四胜已有独立原帧审计；021已编译，B006正在由总负责人独占执行，尚无该批通过结论。

生产保持C15：Core SHA256 `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`，Game `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`。本次普通输入、准备圈协调、测试收尾与隔离资格属于测试战术/证据生产修复，不修改Boss AI、数值、HP、概率或服务器准入。

## 001：成员贡献普通输入没有经过移动门

原件目录 `work/logs/20261018/boss-ab43460-45903-cut15-001/`，使用wire015。首A场43460/C000034F，双手斧2961在成员串行贡献阶段实际发送 `4D794F0300C000`，At753398879479；1.8117ms后收到明确S1978 `BA074D79000000000000`，没有该请求的结果或Boss负HP。原 `EncounterCount=0`、无Boss胜利；这是真拒绝，不是Miss、未完整动作或可以自动重发的超时。

[001独审](../../validation/boss-cut15-001-ordinary-rejection-audit-20261018.md)及 `work/tmp/boss-cut15-001-ordinary-rejection-audit-20261018.json` 保留完整原件SHA。该JSON SHA256为 `8298F65912E68C067CC98779A2BC41FD4756C588782588E686C19844E97C53E0`。斧原生ordinary clock20t、没有前一Started；但最近本人位置已处于真实躲圈点，与最近Boss来源位置相距约8.42m，普通请求时仍有约848.5ms警告窗口。正常近身点位于该R6+body圆内，策略为保持安全没有把角色重新移回原普通范围。这里有明确测试时序/几何协调缺口；S1978本身未导出精确server拒绝枚举，不能伪称已有权威range原因字段。

wire016仅对**成员贡献**增加 `SendOrdinaryContribution`：等当前已证明的warn结束，在movement gate内实际近身并重验无危险，再发送原输入；首cut之前后台策略暂停移动，原owner停攻后释放。beforeHP/sent改为真实发送回调捕获，gate前已有独立治疗观察先完成，避免与gate内暂停恢复双入。没有发送则记本地门诊断/Attempt0，不写伪Engagement；发送后拒绝仍失败、不重试。wire016测试SHA `738A853E67C1FF361A20544E574DE4543A727EB2320486EB785CB9F71A72801A`，准确清单 `work/tmp/ten-profession-cut15-wire016-checkpoint.json`。

001五人均正常释放、ownerfalse/lease0：2962 epoch34/v307、2965 epoch22/v227、2963 epoch34/v253、2961 epoch20/v94、2958 epoch23/v128。原失败不变，不把Ready或部署健康当玩法通过。

## 002：阶段pulse仍绕过成员专用移动门

原件目录 `work/logs/20261018/boss-ab43460-45903-cut15-002/`，使用wire016。首次拉怪24420和第一阶段pulse25641均有准确结果与等值Boss负HP，Boss1037156→987095；之后阶段Pacing的2962普通请求收到S1978，At756251078697，原包同为 `BA074D79000000000000`。该路径未走成员专用gate，所以成员修复不足以覆盖整类普通输入。

[002独审](../../validation/boss-cut15-002-phase-ordinary-rejection-audit-20261018.md)及 `work/tmp/boss-cut15-002-phase-ordinary-rejection-audit-20261018.json` 保留SHA，JSON SHA256 `C139498F8713A6D27D0DAC806C147E1880D83EB4E4CEDD6CBCDB01BEB6E6247D`。此次ordinary readiness等待688.1844ms，期间新的真实Move ACK先于ready约179ms、先于拒绝约180.7ms；最近本人/Boss来源坐标距离约12.35m，warn仍活。失败请求在异常前尚未append其Engagement，因此**准确failed-send时间没有保存**；不得将ReadyAt冒充send时间。没有完成场次、贡献阶段或Boss胜利。

002同代下一代释放全部确认：2962 epoch35/v310、2965 epoch23/v230、2963 epoch35/v256、2961 epoch21/v97、2958 epoch24/v131，ownerfalse/lease0。它证明第二个遗漏入口，不证明C15普通业务或职业实现故障。

## wire017：三个普通输入入口统一

`SendOrdinaryInput` / `EndOrdinaryInput`覆盖主入口首次pull、阶段Pacing pulse、成员串行贡献三处C31053/mode0。使用同一个movement gate，wait当前已证明warn→实际Move/ACK重整近身→再核无当前hazard→设置当前ordinary owner→仅发送原请求。等其首个真实结果期间暂停后台策略移动；先正常停止原owner，再清该保护。没有更改宠物输入、拒绝解释或自动重试策略。

- 主入口保留原全局encounter起点，另以真实发送回调的`realPullSentAt`关联首次结果/receipt；gate等待不伪造已发或续预算。
- 成员贡献在gate之前等待真实ordinary clock及已有独立治疗观察结束；beforeHP/sent只在实际send捕获。先停该owner并释放普通保护，再完成独立治疗观察与原全队stop。原20秒首结果期限、同source结果/HP和五人五原宠门不变。
- 阶段pulse的current/beforeHP/sent及`pulses++`只在真正send分支赋值。其原10秒首结果期限及同一整场300秒不续。finally先正常StopAll，再finally `EndOrdinaryInput`，包括真实拒绝路径。
- 等ordinary ready、warn、恢复或真实重整期间，既有DOT可能使Boss实际进入expected phase。公共局部`RecordPhaseCrossing`同时服务真实pulse和等待跨阈值：必须有leader本人流准确负HP、相同非零Max、before严格高于threshold、after非零且≤threshold，并且after恰好为expected phase。新证明下界仍为`max(最后负HP帧时间, 已观察到below-threshold快照时间)+1`，不能用发送时间/静态阈值或旧准备代替。
- 若等待中严格跨入expected，则不发pulse、不计次数，记录`native-hp-*-wait-crossing-phase-boundary`，继续只等待该新边界之后的unique/timed/stage实际证据。若跳过expected、没有负HP、Max变化或前置快照不足，仍失败。匿名HP不独占归因于某个输入；已有DOT不删除。
- 躲圈候选优先靠该Boss本场真实起始坐标`encounterAnchor`，再按当前距离排序，避免每次对称tie都往+X拖场。所有位置仍需当前Collision、真实Move/ACK、原hazard绝对deadline和整场余量；不是改AI或直接安装坐标。

wire017统一必要编译为0警告/0错误、6.80秒，日志 `work/tmp/ten-profession-native015-harness017-build.log`。冻结 `work/build/ten-profession-cut15-wire017`，测试DLL SHA256 `C7A5289A8C8991A8F4CEF3AFD312B51ABFBB1CBA64E114F7FA1299DD0949C692`，清单 `work/tmp/ten-profession-cut15-wire017-checkpoint.json`。

| wire017测试源码 | SHA256 |
| --- | --- |
| TwoBossTeams.cs | 0CDAA3BF4DFB3BA0E8E89A8EE4AFFA68AD46167990A18C18F644FDE8218E637A |
| TwoBossTeams.Pacing.cs | 79AE75133630E890C2DFCC95EDE321E65D610E394CF65FB190BB8472CD5A81B2 |
| TwoBossTeams.Contributions.cs | B7043673A8399AB4D078D1BD8B1203B32EBB8A3EE0B197E95E71C9E199842545 |
| TwoBossTeams.Formation.cs | 5A03233725B1CCAC4DD58D763D03F0EF1E33A406D5CB0FF756B595CF1A5169A1 |
| TwoBossTeams.Formation.Avoidance.cs | 7AE43A28E25B6FD72ABB31B591F9F7164926E56F24194DA444C6164E0399F01C |

## 003：旧Boss混场与真实死亡分账

原件实际目录为 **`work/logs/20261018/boss-ab45903-43460-cut15-003/`**，顺序改为45903先行，使用wire017。不能把它写为前两个目录相同的Boss顺序。独立只读审计 `work/tmp/boss-cut15-003-death-source-audit-20261018.json` SHA256 `59CB25B97C78FA63C76ED62D6BD5B0A470E6E84187F7530B48FDBC56725FA333`，保留全部原件和固定Map双日志。

实际场地583.107/307.633已有原43460/C000034F，本次新目标45903/C000035A也在该处出生。两者均为原生实际活体来源，不以UI名字或期望目标合并。琴2963于07:34:49.315真实HP0/Dead1；其四次直接正伤结果均准确指向**旧43460的56176**，新45903在此捕获中没有对琴的直接正伤结果。末次显示11956而实际HP仅9209→0，是合法实际HP夹至0，不是结果/HP算错。

琴本人账为 `51690 + 28777正恢复 - 43243旧Boss实际直接损失 - 37224匿名周期损失 = 0`。24项各1551周期损失与其Max51690的3%、真实56176/source487期限和节奏一致，但S53742匿名，不能说HP包导出了唯一effect/caster。四条本人正HP有自己流source0恢复S219；相邻有队友目标51703和正式效果，只能保留匿名/聚合边界，不能全归为某次独占自疗。

最初两次被取消恢复准备前有本人实际躲圈Move ACK，随后原生63186且没有动作/结果；reason0仍为通用原因，不伪造具体Move枚举。最后一次取消紧随致死HP，不混成同一个移动取消。宠物C0000357随主人死亡生命周期一并退场，不补造替换宠或成功贡献。

新45903只证明初始59114准备/动作与初始阶段；没有90/70后续phase、59115/59119、86584吸血实际commit、完整5+5贡献或Boss死亡。静态吸血计划可用不等于本场已测，不将本次混场死亡归为生产Siphon失败。原scope故障列表为空，也不能用此消除真实死亡。全部原身份正常释放：2962 epoch36/v313、2965 epoch24/v233、2963 epoch36/v259、2961 epoch22/v100、2958 epoch25/v134，ownerfalse/lease0；原失败保留。

## wire018：收尾释放与实际原生场地资格，已编译未实跑

本节初版按计划记录；总负责人随后完成一次必要测试编译，`work/tmp/ten-profession-native015-harness018-build.log`为**0警告/0错误、6.94秒**，冻结在 `work/build/ten-profession-cut15-wire018`。本版仍**未实跑，不宣布玩法或稳定性通过**。准确来源是 `work/tmp/ten-profession-cut15-wire018-checkpoint.json`，不是后续可变源码。

003异常在`RunPreparedAreaAvoidance`传播至`DisposeAsync`时出现。018把普通保护释放放入finally；保留后台任务故障和原死亡，并保证原角色逐个正常Close、WaitReleased及release捕获的收尾路径。原实际死亡及首个异常不能被成功释放覆盖，也不能因清理异常而跳过其它角色收尾。禁止强清owner、伪Confirmed或靠关服务完成该门；异常路径正常释放是否完整仍待新原件验证。

018按完整当前canonical local Boss候选类别检查**实际native已观察的其它活Boss**，保留准确actor/template、HP/Dead/Remove状态和真实位置/距离；不只看本次期望template，也不因旧Boss不在新目标列表就忽略它。检查位于新出生前、实际接近后、真正普通send前及后台战术每50ms轮询中；真实迁场和配置坐标本身不构成隔离通过。该预检不声称可检测全图所有未发布实体，也不把“没见到结果”当不存在或已清场；不能GM删除、击杀、改HP/AI、随机概率或延长战斗预算来构造隔离。

018测试DLL SHA256为 `719E1049344EF8B960D332638A37D9C27BFCED0CB9DEFD12985FB6B07E758A21`；Core/Game保持本报告开头的C15值，生产未变化。

| wire018测试源码 | SHA256 |
| --- | --- |
| TwoBossTeams.cs | 27EE075D1F78573970553653E9B3F1D6079A606BCDB9AD00AA09278B65B67902 |
| TwoBossTeams.Pacing.cs | 79AE75133630E890C2DFCC95EDE321E65D610E394CF65FB190BB8472CD5A81B2 |
| TwoBossTeams.Contributions.cs | B81C02E502AD1393B35F2D7F4A52D8C170C037725DEE0C572281A4E926FE78EE |
| TwoBossTeams.Formation.cs | AE52F365A70B135B628A7B93396C3DE04E809341CF7E390F9D162ECE738F74AD |
| TwoBossTeams.Formation.Avoidance.cs | 7200FADB53A9E381018E35A20DBF0CFFB7D2053C1EACF7FB4E885B90838919CB |

## wire019：已离开AOI来源的在途干扰，已编译未实跑

018的“当前原生其它活Boss”资格还有明确边界：旧Boss可能已从当前AOI移除，但此前开始的技能或正式效果仍可能产出准确source-labelled结果。019补充这类已知外Boss来源的在途干扰检查，独立 `TwoBossTeams.Isolation.cs` 解码当前完整原生形状，主入口负责准确分类、对象和场次资格：

- 在当前场次起点之后以cursor逐帧推进，来源必须是已实际观察过的其它canonical Boss actor，目标必须是本队准确原角色或原绑定宠物；保留原frame/actor/template/skill/kind，不从匿名HP推导攻击来源。
- S50740准备、S47988动作、S219普通Started/cut与S8941结果（包括真Miss）均是来源活动证据；它们不自动等于正伤害或HP效果。Healing展示排除，未知/不完整形状不编造字段。
- 已知外Boss即使本人的native缓存已标AOI Remove，仍保留其actor→template身份用于识别在途来源。新的已知外Boss活动加入 `SceneInterference` 并拒绝该单Boss场；旧角色/宠物、错目标或匿名HP不能补为外Boss来源。
- 除出生前、接近后、后台战术及实际输入门，还在最终encounter acceptance前再次检查；外Boss实际来源加入双Map日志fault scope。场地当前活体资格和在途活动资格分别保留，不宣称全图未发布实体不存在。

总负责人必要测试编译 `work/tmp/ten-profession-native015-harness019-build.log` 为**0警告/0错误、7.26秒**，冻结 `work/build/ten-profession-cut15-wire019`，清单 `work/tmp/ten-profession-cut15-wire019-checkpoint.json`。测试DLL SHA256 `BC2279A55BAF9E456CAC03DB47A0DCADDC33AE67C8BF31DC271CE83CE9502520`；Core/Game保持C15不变。018未实跑，019也不由构建宣布真实验收通过；这类能力不回填为018已包含。

| wire019测试源码 | SHA256 |
| --- | --- |
| TwoBossTeams.cs | E104FDD8037EFDC576C76FE3AB33AAD721207EAA44585F08042F577D0E01E3F8 |
| TwoBossTeams.Pacing.cs | 79AE75133630E890C2DFCC95EDE321E65D610E394CF65FB190BB8472CD5A81B2 |
| TwoBossTeams.Contributions.cs | B81C02E502AD1393B35F2D7F4A52D8C170C037725DEE0C572281A4E926FE78EE |
| TwoBossTeams.Formation.cs | AE52F365A70B135B628A7B93396C3DE04E809341CF7E390F9D162ECE738F74AD |
| TwoBossTeams.Formation.Avoidance.cs | 7200FADB53A9E381018E35A20DBF0CFFB7D2053C1EACF7FB4E885B90838919CB |
| TwoBossTeams.Isolation.cs | 1CD4BFB7C864E6450B6ECFFCACC60CB849952B68BD628F9085A529102CC5161E |

## 004：三阶段及吸血正例，整场预算失败

总负责人计划用019在配置场地 **563.107/527.633** 经真实Move/ACK后，执行两队各45903→43460、每Boss两轮，共最多8个独立场次；不复用003混场结果，也不预写胜利。固定运行前原件前缀 `work/tmp/boss-ab45903-43460-cut15-004-pre-*` 已完成核验：五服务均running/Ready/authenticated、47项依赖hash全部Match、6545..6548四端口实际监听；总负责人记录preVerifier exit0。该检查只证明当时运行依赖和入口条件，不证明场地隔离、实际机制、角色存活或战斗完成。

004随后实际终态exit1，原件为 `work/logs/20261018/boss-ab45903-43460-cut15-004/`。首A45903已经取得本场全部三个阶段及实际Siphon正例，但阶段过程消耗257.615秒，仅余42.385秒进行贡献。`ContributionPacing`保留8条调度记录，**不是8名成员/宠物通过**；等待原宠完整时序期间达到原300秒上限，保留 `Serial member/pet contribution establishment exhausted the same real encounter budget` 原失败。没有新Boss胜利、完整5+5或两队稳定性；B尚未admit，不把计划8场计为执行或失败8场。

该批 `SceneInterference=[]`、`ScopedMapFaults=[]`，保存stderr0字节，不能再沿用003混场死亡解释它。它证明此捕获范围内未记录这些干扰/故障，不替代所有真实结果的逐项审计。阶段和Siphon的精确来源、HP及后继验收另由指定独立文档 `docs/history/validation/boss-cut15-004-siphon-budget-audit-20261018.md` 维护；本文不重复或代写该audit，也不把吸血正例扩为整场胜利。

A五人均正常Confirmed：2962 epoch37/v316、2965 epoch25/v236、2963 epoch37/v262、2961 epoch23/v103、2958 epoch26/v137，ownerfalse/lease0，原账号、角色和业务数据保留。`work/tmp/boss-ab45903-43460-cut15-004-post-*`已完成总负责人postVerifier exit0及Ready/47依赖/四端口核对；该环境健康不抵消原预算失败。

## wire020：单一source安全近身与普通准入，冻结及后续005实跑

004中“等所有已证明警戒完全清空后再近身发送”的策略耗时过长。020改为**搜索本次普通source自己的合法近身点**，不是删除警告或提前跳阶段：

- 以真实离线库存读取/版本边界及本次原生入场等级限定捕获的武器，再与default取保守公共基础距离，加双方体型和原公共范围项，保留磨损至零的保守边界；这不是当前远端Map武器快照或官方公式证明。
- 原始圈资格不变：只对先前已有同cast双本人真实HP证据的完整当前圆形图使用真实S50740/aim、半径和期限。无需所有圈都消失，但候选点必须同时满足当前全部已证明危险圈的外侧资格、合法Collision和本source的保守普通近身范围。
- 只移动该普通source，真实Move/ACK后再读本人位置、最新Boss位置与仍活的实际圈，重验安全/范围和场地干扰，合格才发送原请求；当前保护窗口仍由Stop后End释放，不编造坐标、路径或准入成功。
- beforeHP/sent/次数仍只在真实send回调捕获；原10秒/20秒首结果、原300秒、严格HP跨阶段下界、unique/timed/stage与双本人结果/HP、5+5、死亡/拒绝/干扰门全部保留。没有延长预算、改变数值/AI/RNG/HP或让明确拒绝自动重试。

总负责人必要测试编译 `work/tmp/ten-profession-native015-harness020-build.log` 为**0警告/0错误、20.34秒**，冻结 `work/build/ten-profession-cut15-wire020`，清单 `work/tmp/ten-profession-cut15-wire020-checkpoint.json`。测试DLL SHA256 `6FD07EE0BAC33864BB18690A9140A08F2FBA33A7F0EFCC7285A3D428FF3B86F1`；生产Core/Game仍保持C15值。019场地/在途来源门及其原预算、结果和机制门保留。此时020**已编译待实跑**，不使用可变源码SHA冒充冻结基准，不预写战术有效或新胜利。

| wire020测试源码 | SHA256 |
| --- | --- |
| TwoBossTeams.cs | 4796A7CA4747DCEDC3320B4B3ECE8859BE6DB4C7E6FB7DFA3669123803BDFD9F |
| TwoBossTeams.Pacing.cs | 79AE75133630E890C2DFCC95EDE321E65D610E394CF65FB190BB8472CD5A81B2 |
| TwoBossTeams.Contributions.cs | B81C02E502AD1393B35F2D7F4A52D8C170C037725DEE0C572281A4E926FE78EE |
| TwoBossTeams.Formation.cs | 15C4BE25E56A80E77D5CE7F24CBC3858604A52E21718437427A6D8F053CE6FB8 |
| TwoBossTeams.Formation.Avoidance.cs | B6A254A716735F9E5205E866F920A3C620175BE4F78184CB7EFC5F87F262ACE0 |
| TwoBossTeams.Isolation.cs | 1CD4BFB7C864E6450B6ECFFCACC60CB849952B68BD628F9085A529102CC5161E |
| TwoBossTeams.OrdinaryGeometry.cs | EACEDCD5D309E3A11614F3150C3AB30A83D235D3204E77239F2AB4DD2D3118BD |

005计划用020在同一B点563.107/527.633执行两队45903→43460、各两轮，继续复用原持久身份。原场现存45903自然保留；若当前原生视图只有唯一合法活目标，可按既有入口选择，不GM重置、补血、清仇恨或删Boss。目标被保留或可选不等于实际HP/初始phase、后续机制或胜利自动满足。运行环境沿用已完成的004 postVerifier Ready/47匹配/四端口记录，生产没有变化；005开始也不在此预写通过，实际终态由新原件独立裁定。

以上是020冻结时的计划和待验状态。005随后终态及021新策略分列如下；既有九次自然胜利和所有旧失败不因编译、局部正例或执行计划而改写。

## 005：A四次自然胜利，B真实死亡使整批失败

005使用固定wire020，原件为 `work/logs/20261018/boss-ab45903-43460-cut15-005/`，实际终态exit1。A队完成45903／43460各两轮自然胜利，随后B队首45903真实成员死亡；不能把A四胜写为两队八场或整批稳定通过。

[A四胜独审](../../validation/boss-cut15-005-a-four-wins-audit-20261018.md)重解41843帧，12份A固定原件／console／runner前后SHA不变。派生JSON `work/tmp/boss-cut15-005-a-four-wins-audit-20261018.json` SHA256为 `88519F6767181983F91D92C84809B21676291622DF9E7BFE75FE81C57889126D`。每场保留本场实际阶段／定时动作、所有必验AoE技能的同cast两名victim-own结果及本人负HP、五成员准确来源贡献、五只原pet实际动作／正伤／owner流Boss负HP、Boss实际HP0及S63709 death。五只原actor C0000361..C0000365四场不替换，不能靠A的其它场补某场缺失贡献。

| A轮次／Boss | 实际actor | 本人流Boss实际HP账 | pull发送→death秒 |
| --- | --- | --- | ---: |
| 1／45903 | C0000360 | 1769626＋951−1770577＝0 | 128.0126643 |
| 1／43460 | C0000366 | 1037156−1037156＝0 | 80.7392264 |
| 2／45903 | C0000367 | 1769626＋1175−1770801＝0 | 126.5022027 |
| 2／43460 | C0000368 | 1037156−1037156＝0 | 65.3958623 |

这些秒数不是补造未导出的内部BeginCombat时间；更早的本场记录起点至death也均小于原300秒。两场45903分别有4／5条实际59119→86584吸收committed记录，typed incarnation／cast／slice及floor5%预算与准确本人结果／HP逐切成立，实回951／1175与本人流Boss正HP一致。R2 43460的After.Max933440是死后＋103716尚未发布时取得的真实快照，后续原key6恢复至1037156；不把捕获末尾Max回填先前快照，也不混入伤害账。

A五人正常Close／本代Confirmed，最终盾38/v328、书26/v241、琴38/v265、斧24/v108、鞭27/v140，均ownerfalse／lease0、release.Failure=null。A scoped Map fault0、SceneInterference0、stderr0，但仍保留227条本地恢复／时序调度诊断，不冒称所有诊断为0。A原件及双Map捕获只到A释放，为批次累计的A前缀，不是005全批final。

[B死亡独审](../../validation/boss-cut15-005-b-death-source-audit-20261018.md)负责B的准确致死与恢复分账；JSON `work/tmp/boss-cut15-005-b-death-source-audit-20261018.json` SHA256为 `B8DB702C95969CD423A5343A618A2ACAD07F8FA87C74D47497BDF63CC271B9DF`。该场真实front镰刀2960／Max81634，在阶段与Siphon完成后41.3554439秒进入贡献步骤，当时HP40703，低于串行`RecoverWhileStopped`的65%门53062.1。其后15.3469048秒停打等待仍未回到门限，原宠输入尚未放行；NPC真实普通、59115／59119及匿名周期／合并损失没有随停打停止。该段连续账为40703＋5460−46163＝0，56.7023487秒由当前C000036E／59119真实致死。

三次51604均实际接纳、动作、正式HOT及本人正HP，无治疗取消；原生最终CD228t／22.8秒，第三输入晚于实际CD约103ms。杖与front约7.018m且在实际R25内，不能把死亡写成没治疗、距离不足、按base30秒误判冷却或某次治疗必然能救。原普通S1978为0，Map scope／stderr及来源干扰为0；本批未发现生产fault。恢复真实有效但不足抵消实际伤害，加上低65%等待阻止后续贡献输入，是新测试策略要处理的具体边界，不是修改职业、Boss数值或降低验收门的依据。

B累计`Encounters`里的四项是A已保存场次，不当作B胜利。B尚未取得本场5+5，原宠0实际动作／正伤，不由A结果拼接；B五人与A五人均正常释放、ownerfalse／lease0，B release.Failure保留真实死亡异常，账号、角色、库存及进度继续保留。

## wire021：并行贡献与唯一恢复协调，已编译；B006进行中

021保持C15生产和020的source安全接近／场地／在途来源门不变，将贡献阶段从串行等待血量回65%改为 `EstablishBossContributionsConcurrently`，五个原owner各自推进本场贡献。它是测试战术改动，不是服务端无敌、强制治疗、Boss停手或改HP／概率：

- 每owner至多3次独立普通输入及3次原pet选择；已存在的本场准确source正伤与本人流Boss负HP可复用，不借其它场。普通保留真实S8825时钟和原20秒首次准确结果门；主pull及phase原10秒门未变。明确拒绝或unknown立即保留失败，不自动重发。
- 每次pet输入仍要求当前原绑定actor活体、新准确source S47988 castID、当前实际skill及hit±500ms／End＋500ms有界结果，后同skill动作截断；每个新selection前等待原cast完整 `max(CD,End,lastHit)＋500ms`，第三次首Miss后也不丢后续原cast真实cut。真实Miss／utility不升级为正伤贡献。
- 普通及pet selection都只经逐source的真实近身Move／ACK、最新Boss点／已证明圈重核。pet callback只发原selection，不发C31053，也不冒充ordinary accepted。没有调用串行Enter／Leave造成全队Refresh；已发owner观察不会被另一owner的贡献移动或全队停攻打断。
- 治疗保护从该owner准备输入时登记；Formation移动保护改为多owner集合，在真正send门登记，发送前实际接近由同一movementGate协调。首准确outcome后仅给自己发selection0／ordinary mode2并完成停止，再清各自保护。Formation集合非空时后台战术移动暂停；独立普通时钟／pet冷却等待不持有该保护，允许其owner成为合法治疗者。
- 一个Semaphore协调新owner准备与唯一`activeHealing`。治疗在gate内用当前protected快照启动，排除所有正在观察的owner；有pending healer时新owner先等其完整原观察窗，再登记保护。已经protected的原观察继续，不在五个任务中各自另开治疗。无ready healer时继续合法输入，不等待固定血线。
- guard等待只做本方法内有界短等待、存活／故障／原预算检查，绝不调用会全队Refresh／StopAll的main暂停恢复。实际Send／Select callback在原Move／ACK返回后再次核停止标志，另一owner失败后不放行尚未发出的新请求。beforeHP／sent／attempt只在实际发送分支记录；本地未发不记实际attempt或accepted。
- 任一任务失败即停止新增输入；已发任务仍按原有界观察停自己并完整await。最后先drain所有owner任务及同一个healer，再最终StopAll，正常角色释放前不遗留后台Task继续发输入。仅入口开始／最终收尾使用全队stop，不在某个owner的first-outcome分支停其它owner。
- 原同一整场300秒、所有成员存活、`formation.ThrowIfAvoidanceFaulted`／场地干扰、完整unique／timed／phase、每必验技能双本人HP、五人五原pet、实际Siphon、自然HP0／death及双Map fault门均保持。Boss提前死而缺人／原pet仍失败；单条贡献步骤不能充当Boss胜利或完整职业／源神验收。

总负责人一次必要测试编译 `work/tmp/ten-profession-native015-harness021-build.log` 为**0警告／0错误、21.53秒**，冻结在 `work/build/ten-profession-cut15-wire021`，清单 `work/tmp/ten-profession-cut15-wire021-checkpoint.json`。测试DLL SHA256 `4290C8B5D6657AC20976F715CFF44D55D7CD11D7B0B95828CA13E3659A5BF996`；Core／Game保持本文开头C15值。下列9份源码SHA取自冻结manifest，不以可变文件冒充运行基准。

| wire021测试源码 | SHA256 |
| --- | --- |
| TwoBossTeams.cs | B1F41904A639BE4D38E33AE3295C56DB4841ECEDDAA38FFC23D6C28E7CF8A0D8 |
| TwoBossTeams.Pacing.cs | 79AE75133630E890C2DFCC95EDE321E65D610E394CF65FB190BB8472CD5A81B2 |
| TwoBossTeams.Contributions.cs | B81C02E502AD1393B35F2D7F4A52D8C170C037725DEE0C572281A4E926FE78EE |
| TwoBossTeams.Formation.cs | 15C4BE25E56A80E77D5CE7F24CBC3858604A52E21718437427A6D8F053CE6FB8 |
| TwoBossTeams.Formation.Avoidance.cs | A7F31B27B1F95651242EA050967B5F2D1F2EA38C47D1F82041E1516A5F2C8152 |
| TwoBossTeams.Isolation.cs | 1CD4BFB7C864E6450B6ECFFCACC60CB849952B68BD628F9085A529102CC5161E |
| TwoBossTeams.OrdinaryGeometry.cs | EACEDCD5D309E3A11614F3150C3AB30A83D235D3204E77239F2AB4DD2D3118BD |
| TwoBossTeams.Contributions.Parallel.cs | 92B4A3BA77F5F6B0C3725E917F3E8C572E28A766B34C5FBAB0B5AC944BD81F6F |
| ShieldThreatFormation.cs | F50C5ABECAC7774A5391146BB0289767013D8FBA661D7E67C945E2F6A88A0390 |

021还包含ShieldThreatFormation的证据fence修正：旧阵Remove本来就可能早于新阵Add，换阵移除观察改以真实replacement输入时刻为下界；重门carrier的跨观察者发布也不能只以本人的ShieldAdd作为起点，琴本人HarpAdd可能更早。carrier／投影资格改以该次实际输入时刻建立有界下界，保留各自原观察流、准确source及Remove／Add事实，不改变正式效果持续时间、触发、扣物或10%数值。Heavy001原`Passed=false`及原件全部保留，独审另案进行；编译或fence修复不能写成重门已通过，也不能把旧失败回填成功。

截至本次文档维护，B006／session86509正由总负责人使用021独占执行，仅复用B五个真实账号、原装备和原源神，计划45903／43460各两轮。A005四场已取得原门实证，不因本次贡献调度改变而重跑；B005真实死亡独审与A四胜原件分别保留。**B006进行中，尚不写通过、自然死亡、5+5齐全或稳定性结论。** 后续只能据该批终态原件、逐项实际效果和本代正常释放继续验收；021编译不是玩法证明。
