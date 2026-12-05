# C16 B004：43460一胜与45903吸血真Miss短窗独审（2026-10-18）

本报告仅审计已终态 work/logs/20261018/boss-b43460-45903-cut16-004 及对应console、frozen025、固定Map和保存的post快照。仅新增本报告与[同stem JSON](../../../work/tmp/boss-cut16-004-b-one-win-siphon-miss-audit-20261018.json)，不修改原件、中央、源码、账号或服务，不构建、不查写PG、不运行live。

## 结论

- Round1的43460有一场自然胜利：同场五人、五只原源神实际贡献；100/95阶段、56176定时及两本人受击、HP0/nativeDead与原Map kill capture成立。
- Round1的45903已取得100/90/70真实阶段动作，唯一59119本人结果为0伤/flags8真Miss。其后9200ms有界SiphonWait无精确86584提交与正命中组合，原吸血门失败；不能回填PASS，不能将真Miss本身称为生产故障。
- 本批exit1、Encounters仅一条已完成胜场；45903未死亡，Round2未开始。只新增1次自然胜利，不称两Boss/双轮稳定性通过；FullProfession/FullEidolonSkillAcceptance仍false。
- 五人均真实存活并正常释放；scope/interference/stderr在本批固定范围内为0。末尾Boss+551181明确是UpdateActorsCore/Roam/returns1归巢，非吸血、非战斗胜利。

## 原件、快照与范围

原run明确Boss顺序43460,45903、Rounds2、每场300秒、休整180秒、cast观察4500ms、MaxPulses128；场点563.107/527.633。Map16564 / fe789d09-b870-4d9d-bfae-5f17f51bf7a1；生产C16不变，frozen025测试DLL与Core/Game/Map四项实际SHA均匹配run与检查点。

| 冻结DLL | SHA256 |
| --- | --- |
| `Impact.Server.Tests.dll` | `F71E5F9EF04F7E02F88DA06A68DFC612BDEB0144566903093D3E40621803CACD` |
| `Impact.Gameplay.Core.dll` | `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718` |
| `Impact.Game.dll` | `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A` |
| `Impact.Map.dll` | `2C1A324C50FA0B994739A4CB9BC652AE9F3568FCD3EEEDCFF81A80D44637C6ED` |

14项批次/console/post/run脚本/检查点原文件审计前后SHA未变；原team-B JSON SHA为`736135B353074D34383F6FD4EF30273C53F24DF9EC1FEC1C07429CAFAD4337CC`。完整清单、原Hex、逐观察者HP账见JSON。未新运行部署验证。

## 43460自然死亡与五份HP账

实际Boss为C000035D/3221226333。原ReusedExistingActor=true，五人当前AOI出生包都读到HP=Max1037156；这是既有真实actor的本次完整血量视图，不称新造Boss或新incarnation。S36124的WireLevel1仅按原协议字段照录，不当作当前C_Biology战斗等级1的证明。

首拉真实C31053发送At811103887819，源2960→C000035D；本人S219正cut19054/FFFF，附近自身视图Boss HP准确-19054。原有限Miss重试机制未在这一首拉制造正例。

| 观察者本人流 | 初始HP | S53742/key0净值 | S45144/key0净值 | 正HP | 终末HP |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2960 | 1037156 | -1037156 | 0 | 0 | 0 |
| 2967 | 1037156 | -1037156 | 0 | 0 | 0 |
| 2964 | 1037156 | -1005256 | -31900 | 0 | 0 |
| 2966 | 1037156 | -1037156 | 0 | 0 | 0 |
| 2959 | 1037156 | -1031653 | -5503 | 0 | 0 |

五个流分别独立从1037156归零；不把五份广播求和，也不忽略S45144已实际改HP。每人均收到准确actor的S63709 Dead=1：

| 观察者 | Dead1 At | 原Hex |
| --- | ---: | --- |
| 2959 | 811338454067 | `DDF85D0300C00100000000` |
| 2966 | 811338718934 | `DDF85D0300C00100000000` |
| 2964 | 811339554660 | `DDF85D0300C00100000000` |
| 2967 | 811341288553 | `DDF85D0300C00100000000` |
| 2960 | 811342778616 | `DDF85D0300C00100000000` |

原Map line201 / bytes[453540,453884)，09:00:15.9301275 biology kill capture：Victim C000035D incarnation f02392e5-412b-41f1-9c5e-3d268891a1cf，DeathSequence4；Killer2966 incarnation b8557ec3-2460-4ce9-855a-851bcac2d91a。原生HP0/Dead与该正式死亡捕获共同成立，不是GM clear或Roam。

## 43460阶段、定时与面积

100阶段实际动作包含56174与56176；首56176/cast78的front2960是0/flags8，side2966正伤12229，原Miss保留，不拿它充双受击。cast80才同时取得两本人正结果及各自负HP：

| cast80 / skill56176 | 本人S8941 At / 值 | 本人HP At / delta |
| --- | --- | --- |
| source C000035D→2960 | 811237228193 / 9300 | 811237215932 / -9300 |
| source C000035D→2966 | 811238194830 / 11379 | 811238179648 / -11379 |

同次动作cast80起手At811232200200；结果包不携带castId，按原动作hit/end窗口与每个victim本人的source/skill/负HP有界相关。负HP若合并已有DOT，不宣与单个显示伤害完全相等或排他归因。

95%门的真实HP跨线999048→979994，原HP At811252257185；保守snapshot门为811252377656。此后重新出现S50740/56176 At811262312048，再有当前阶段56176 cast81 At811282399802和56175 cast82 At811307496489。共享56176没有借100阶段旧动作；56174/56175是单体，不被要求同时两受害人。cast81无正受击仍照录：本场56176两受害者由cast80建立，不能冒称每个后续56176/每阶段均重新双正伤。

## 同场五人、五原宠贡献

每个成员均有实际本人source/同Boss的普通正cut及自身Boss视图负HP。各职业的伤害/效果汇总只沿自己的原流；以下首cut是独立重读，不以某一成员替全员：

| 成员 | 首普通正cut At / 数值 | 附近本人的Boss负HP | 原贡献门 |
| --- | --- | --- | --- |
| 2960 | 811106634295 / 19054 | 811106634211 / -19054 | true |
| 2967 | 811311109443 / 43436 | 811311109373 / -65710 | true |
| 2964 | 811314425321 / 23705 | 811314425250 / -74144 | true |
| 2966 | 811313484547 / 22274 | 811313484505 / -117580 | true |
| 2959 | 811313295980 / 28165 | 811313285810 / -117580 | true |

Holy52601该轮记录Accepted=true但Actions0，不能将它说成完整输出动作或技能伤害；其本人普通cut已单独建立成员贡献。九条技能receipt均Accepted、无拒绝/取消，但“接纳”不替代具体动作、伤害或恢复验收。

| owner / 持久partner | 原slot / 实际actor | 真实level / picture / HP | 首实际动作cast/skill | exact source结果与HP |
| --- | --- | --- | --- | --- |
| 2960 / 4 | 0 / C000035E | 80 / 730011 / 131654 | 83 / 54007 | 24207，ownBossHP-129287 |
| 2967 / 112 | 0 / C000035F | 80 / 721011 / 119116 | 84 / 54028 | 23216，ownBossHP-99293 |
| 2964 / 103 | 0 / C0000360 | 80 / 651011 / 119116 | 87 / 54055 | 38332，ownBossHP-38332 |
| 2966 / 109 | 0 / C0000361 | 80 / 711011 / 131654 | 86 / 54064 | 29994，ownBossHP-77417 |
| 2959 / 3 | 0 / C0000362 | 80 / 670011 / 106577 | 85 / 54004 | 33156，ownBossHP-33156 |

五个S36124均独解actualOwner、level80、picture、HP/max，匹配本批slot0持久Owned与原binding lease；实际结果继续来自同一原actor，不以换宠/其他源神替代。Wire不携带partnerID/star，二者按持久请求slot绑定；model路径来自当前Plan，不宣图形渲染。源神后续未观察招式、无伤动作、守护/连携及全三招仍按原FullSkillAcceptance=false保留。

## 场间恢复与45903实际机制

43460结束本人HP快照与原逐流账相同：2960=49909、2967=46768、2964=53273、2966=28146、2959=39144。随后真实休整180秒门在28.6007225秒完成，front恢复74605/81634、Lance52842/52942，其余满HP；原Complete=true，五人均≥90%。这段使用实际51604与持续恢复，没有战斗GM回血、替换宠物或延长下一场300秒。

45903为实际C0000363/3221226339，五份原birth皆1769626满血。原真实HP跨线与新动作如下，阈值本身不是机制通过：

| 阶段 | 原HP跨线/保守门 | 新S47988实际动作 |
| --- | --- | --- |
| 100 | 当前新encounter | 59114 cast94 / At811659249481 |
| 90 | 1604272→1576713，HP At811729536626 | 59115 cast97 / At811759656056 |
| 70 | 1246004→1218445，HP At811945443943 | 59119 cast103 / At811975578076 |

59114/cast94及59115/cast97也分别有两个受害者本人正结果与负HP；JSON保留原action、source、target、窗口及原包。它们不替代59119吸血要求，后者仍须实际正伤及同commit吸收预算/正BossHP。

## 59119真Miss、9200ms短窗与归巢

唯一59119结果只在2960本人流，At811980597929：`ED22EFE6900B0000630300C00000000008000000000000000001`。独解skill59119、sourceC0000363、target2960、amount0、flags8，是真Miss；不存在可用的本招正伤。附近匿名-1151约在结果前503.09ms、-885约在其后501.57ms，不能拿窗口负HP充该Miss命中或吸血budget。

| 观察窗事实 | 数值 |
| --- | --- |
| StartedAt / EndedAt | 811976065053 / 812068116052 |
| 声明 / 实际等待 | 9200ms / 9205.0999ms |
| 59119 action相对窗起 | 提前48.6977ms |
| 59119 Miss结果相对窗起 | +453.2876ms |
| 后续窗内动作 | 59115 cast104 At812010726185；59115 cast105 At812050909608 |
| 原结论 | TimedOut=true、Proofs=[]、MapLog.Commits=[]、缺skill59119/effect86584/slot1正提交及native正hit |

两次后续59115分别正伤6867及Miss0；窗内没有第二次59119。静态名义7.2秒CD不保证AI在穿插其他技能后何时再次选择59119；此批只能证明这次Miss+有限等待不足，不能推定下一次一定命中，也不能宣布吸血生产故障或改RNG。失败发生于贡献建立之前，45903没有该场5+5贡献/自然轮转/死亡结果。

原Map line520 / bytes[500396,500681)，09:01:28.9607308记录actor C0000363/incarnation33aaa59d027a4165b5de98b99b983755：1218445→1769626、actualHealing551181、origin=UpdateActorsCore、phase=Roam、returns1。它是失败后退出期间的归巢；四个仍捕获的旁观流各看到一次+551181，front流退场前未看到该回升。不能把四份重复相加，也不能把归巢正HP当86584吸收。原frame中45903无Dead1，故不是第二场胜利。

## 存活、正常释放、Map与故障范围

| 本人 | 第一胜场终HP | 原捕获末HP / Max | 最终ownerEpoch/assetVersion |
| --- | ---: | --- | --- |
| 2960 | 49909 | 11942 / 81634 | e21/v151 |
| 2967 | 46768 | 46768 / 46768 | e21/v234 |
| 2964 | 53273 | 53273 / 53273 | e20/v210 |
| 2966 | 28146 | 43293 / 52942 | e29/v276 |
| 2959 | 39144 | 39144 / 39144 | e20/v104 |

五本人全流无Dead1，末HP均>0。保存的五份PG ReadOwner终态全部owner=false/lease0；LocalFailures=[]，正常Close/WaitReleased流程完成。原release含本次主要Siphon失败文本，不是五个释放失败；它没有导出每人独立Confirmed receipt ID，本审计不伪造回执、不仅凭owner=false推断。

固定Map stdout [405163,502721)，97558 bytes，SHA `14203AF8D6B78D15B4839497B567FE17243B524B953269244B14133F1A1BC0E0`；saved stderr0 bytes。固定段逐字节匹配当前同部署原日志该区间；无scope clock/observer/native-collision fault、SceneInterference=[]、LocalFailures=[]、原S1978拒绝包0。本结论限保存区间，不用Ready代替效果时钟成功；后续增长日志未并入。

保存post五服务running/Ready/auth及四Gateway端口成功，只引用本批post原件，不再次启动verifier。未添加Boss胜利、HP修正、清理演员或来源资格成功例外。

## 保留原边界

- 原一场Encounter.Passed=true与整批失败同时保留；不把计划双轮当实际双轮。
- 45903三阶段动作与两面积正例不能代替实际59119命中/吸血正commit。
- 同场5+5只对完成的43460成立，不挪用到后继未完成45903。
- DOT合并/匿名HP与S8941缺castId的本地相关边界仍明确；不宣精确每tick公式。
- 原源神模型/等级/owner绑定与首招贡献成立，不表示全30招、守护/连携或完整职业验收。

## 原件指纹

14项审计前后manifest、四项冻结DLL、五份独立BossHP账与逐cut/每宠/面积原包见同stem JSON。

| 核心原件 | bytes | SHA256 |
| --- | ---: | --- |
| `work/logs/20261018/boss-b43460-45903-cut16-004/failure-team-B.json` | 720 | `D3065423F6C78155A5338E741050C48488D33D5DB3A329332527725E8876948A` |
| `work/logs/20261018/boss-b43460-45903-cut16-004/map-append-team-B.raw.log` | 97558 | `14203AF8D6B78D15B4839497B567FE17243B524B953269244B14133F1A1BC0E0` |
| `work/logs/20261018/boss-b43460-45903-cut16-004/release-team-B.json` | 1756 | `C392587E1A2ECD35567269AF828BFE7F0E16C40FDFD0511983F30C06ED25E82B` |
| `work/logs/20261018/boss-b43460-45903-cut16-004/run.json` | 4970 | `F46A3C5F52B703DBCE91D83D4DE5F055119884A583D4973CC2DC65D6FAB864CE` |
| `work/logs/20261018/boss-b43460-45903-cut16-004/team-B.json` | 2288198 | `736135B353074D34383F6FD4EF30273C53F24DF9EC1FEC1C07429CAFAD4337CC` |
| `work/tmp/boss-b43460-45903-cut16-004-console.log` | 18470 | `26108A3AF6BFB904662434722E9E48912CADD454DADEF6B56C79066A55FF7F5E` |
