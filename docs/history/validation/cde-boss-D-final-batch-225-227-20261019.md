# D队225–227收口：真实恢复、三次有限击杀和226公共缺口

用户要求完成手头批次后记录位点、下次继续。串行调度父进程已由主执行精确停止以阻止228及以后，原progress没有伪写terminal；已启动227允许正常完成。本报告只审225/226/227自己的external、complete、释放及固定Map原件，三CLI实际均exit0，不能把父级orchestrator被停止的exit−1记到227。**225/227有限门内通过；226实际击杀但有新source-spell-modifier-consumer-unavailable，仍未通过硬诊断门。**228–230没有本次原生执行，D45903新策略仍未验证，E零场。

来源为node220/Core SHA-256 `48F056BBD140E2B9616ADB67880E3CBB54127CE4EDD17361BF06EC4BAAE7D1E2`、h221 SHA-256 `BAC7A423E0A62B8BC88C1BB1028A1A38E7C2FBD51C2F6A205AB2244CED70049D`，当前Impact客户端/资源索引完整哈希保持来源Catalog一致。受控治疗修改及只读资格见[完整分类](../../findings/remaining-controlled-friendly-recovery-209-20261019.md)。没有为新场改装备/原宠、放宽技能/阶段/双正伤/生命/预算/贡献门；药物库存从原值续扣。

## 真实队友恢复的有限结论

225首实际52914请求为2977→2978，原hex `A3E9B2CEA20B00000000`，本人的S16863/cast14确认目标/技能；音符原`[]→[3]`。受体自己在请求后1.2318342秒HP+9453，紧随同额generic S219，随后120497同caster nativeSourceKey Buff；本窗没有当场药物36166活区间，Before33377、窗内−537三次/+9453后After41219。226首cast24另有2977→2978本人+10967及同额source0 S219、对应120497；其它cast混有药物/合并净HP，226cast26存在5个正HP点无等值S219，未将它们全归单次治疗。227有14次真实52914，其中13次指向队友、1次self，分别保留，未把self扩称队友治疗。

这已超过“只准入/动作”的边界：有准确实际队友请求、资源产音、受体本人正HP和匹配恢复展示；仍不伪造wire施法者来源，原driver SourceQualifiedRecovery=false、source0和并发恢复边界不变。不是公式、全部增益属性或每个恢复窗的独占归因，也不证明该策略足够通过尚未复测的D45903。旧[209死亡](cde-boss-D-45903-death-209-20261019.md)不回填。

## 批225：43680独立repeat1

实际外层2026-10-19T18:10:25.2091853+08:00—2026-10-19T18:11:49.3454445+08:00，自己的external ExitCode=0；原件`work/logs/20261019/cde-boss-D-43680-repeat1-225/`。Boss为`0xC0000352`，本场18条原生HP变化从1342088闭合到0，准确死亡位存在，未用GM改HP/删除补造。真实阈值过线90% 1222768→1183393 /At54331930501，本场100%及后续阶段各有新独有动作，43680定时门按原Pacing核，43460该项不适用。

逐cast AoE为58040/cast2：2本人正伤/负HP；58040/cast3：3本人正伤/负HP；58040/cast4：4本人正伤/负HP；58046/cast5：4本人正伤/负HP。每个计入受体都由自己的准确Boss来源S8941正值和自己的负HP核准，保留原动作cast/hit cut与同技能前后动作边界；非每阶段/每cast均多人正伤，0名的动作仍只作动作，时序相关不升级官方公式或独立随机证明。EXPOSE4/HOLD1不改变碰撞、移动、预警躲避、生命、原预算或贡献门。

本场四只原Owned slot0、80级/1星源神均准确出生/owner，20条defense→attack及普通mode1开关原请求按当前操作映射核对；各至少一项准确source/skill/target正结果与主人的Boss负HP同窗，未用另生NPC替代原宠。

| 主人/partner | 本场原宠 | 正来源/本人Boss负HP | 其余技能原边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC000034E` | 54432正值78072；54433正值216060 | 54434 action-and-candidate-friendly-effect-window |
| 2976/7 | `0xC000034F` | 41253正值128310 | 41254 action-only；41255 not-observed-in-encounter |
| 2977/103 | `0xC0000350` | 54055正值52787 | 54056 not-observed-in-encounter；54057 not-observed-in-encounter |
| 2978/106 | `0xC0000351` | 54019正值36287 | 54020 action-and-results-no-positive-damage-proof；54021 action-and-candidate-friendly-effect-window |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320原库存前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 228784 /7 | 47722 /47722 | 197→196 | epoch19/v280 |
| 2976 手里剑 | 110309 /2 | 29490 /29490 | 195→194 | epoch21/v300 |
| 2977 撼魂弦 | 13457 /3 | 41753 /50633 | 193→192 | epoch17/v312 |
| 2978 幻龙偶 | 35811 /1 | 42691 /42691 | 193→192 | epoch18/v269 |

逐本人S4038和完整保存HP流重建始终正、无自己dead位；实际普通/技能来源逐S219/S8941原帧核准并有自己的Boss负HP。每角色本场真实1药，全部实际扣量/slot变化/保留最终库存及准确Confirmed闭合；原生恢复窗Error为空。全部owner absent/lease0，真实身份/装备/Owned/库存/进度保留，快照后恢复另列尾HP，不覆盖原快照。

52914真实请求/动作2次，实际target如下；资源列为本人S51698原音符，不伪造产音/扣能。**正HP窗包含同窗其它恢复/HP净额，不将表中总数全归52914。**“药Buff重叠”由受体本人36166 Add/Remove真实区间核对，不能用请求+名义10秒裁掉晚到tick；未等值展示条数记录HP与generic S219不等额的真实合并点。

| 52914实际cast | 实际源→受体 | 本人正HP窗合计 | 药Buff重叠区间 | 无等值S219的HP点 | 产音原前→后 |
| --- | --- | --- | --- | --- | --- |
| 14 | 2977→2978（队友） | 9453 | 0 | 0 | []→[3] |
| 20 | 2977→2978（队友） | 20134 | 1 | 0 | [3]→[3, 3] |

各实际发送输入保持当前正值登记88、CanSend及资源前置、真实冷却/行动门，原S16863的目标与请求目标/技能一致；每个目标自己的HP完整闭合Before→After。120497同窗Buff及nativeSourceKey与施法者原marker相关另列，HP和S219没有skill/cast/施法者字段、S219 source仍0，原driver SourceQualifiedRecovery=false保持不变。3条beforeSend本地资格否决原样保留：统一消息为目标死/满/离开范围的组合门，未发送请求；本人完整生命流无dead位，不据组合文本推断确切是哪一条件，不称整场零local failure。

固定全Map **[14064,50737)**、36673字节、原行124–359、SHA-256 `75678fe6185c61cbad7b25f065fa33ba34d7ff00e5518394f780dc996a909c81`；whole/raw/wrapper与原Map该slice逐字节一致、stderr0。本次补扫包含所有targeted skill refused及unavailable等公共诊断，保存先前窄扫描attempt1，不能因ScopedMapFaults空跳过其它业务拒绝：

- 原行285：`[2026-10-19T18:11:37.9188802+08:00] local targeted skill aborted: skill=52929, cast=22, source=0x00000BA2, target=0xC0000352, reason=skill-target-no-longer-alive`

本场未实际出生52748替身，有限击杀不能核准该能力修复。 目标已死的明确取消按原文保留，不等同共享故障；未知/消费者缺口不会据击杀自动归成正常。

主派生SHA-256 `2f0965bd34e37bdf8ffddd2711783ca7f7300eaa7d00e2c5d64cd290d0252714`，本人HP/来源补充 `d7d45c0adf7117dca56254107516b27826d449b2d0d34b2aa150de7148916f7a`，独立治疗补充 `fda53bf37e14dcb5b46d8c0821db2046e3744f329be9db99a996f10af7cb7884`；三个文件均在`work/tmp/cde-boss-D-43680-repeat1-225-{derived,own-hp-source-supplement,friendly-recovery-independent}.json`，保留所有原帧与原件hash。

## 批226：43680独立repeat2

实际外层2026-10-19T18:11:51.7265202+08:00—2026-10-19T18:13:08.5517893+08:00，自己的external ExitCode=0；原件`work/logs/20261019/cde-boss-D-43680-repeat2-226/`。Boss为`0xC0000358`，本场19条原生HP变化从1342088闭合到0，准确死亡位存在，未用GM改HP/删除补造。真实阈值过线90% 1222768→1198904 /At55157507673，本场100%及后续阶段各有新独有动作，43680定时门按原Pacing核，43460该项不适用。

逐cast AoE为58040/cast17：3本人正伤/负HP；58040/cast18：3本人正伤/负HP；58046/cast19：4本人正伤/负HP；58040/cast20：0本人正伤/负HP。每个计入受体都由自己的准确Boss来源S8941正值和自己的负HP核准，保留原动作cast/hit cut与同技能前后动作边界；非每阶段/每cast均多人正伤，0名的动作仍只作动作，时序相关不升级官方公式或独立随机证明。EXPOSE4/HOLD1不改变碰撞、移动、预警躲避、生命、原预算或贡献门。

本场四只原Owned slot0、80级/1星源神均准确出生/owner，20条defense→attack及普通mode1开关原请求按当前操作映射核对；各至少一项准确source/skill/target正结果与主人的Boss负HP同窗，未用另生NPC替代原宠。

| 主人/partner | 本场原宠 | 正来源/本人Boss负HP | 其余技能原边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC0000354` | 54432正值80290；54433正值242632 | 54434 action-and-candidate-friendly-effect-window |
| 2976/7 | `0xC0000355` | 41253正值163440；41254正值149886 | 41255 action-and-candidate-friendly-effect-window |
| 2977/103 | `0xC0000356` | 54055正值57309 | 54056 not-observed-in-encounter；54057 not-observed-in-encounter |
| 2978/106 | `0xC0000357` | 54019正值36885；54020正值79490 | 54021 action-and-candidate-friendly-effect-window |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320原库存前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 208683 /8 | 66963 /66963 | 196→195 | epoch20/v289 |
| 2976 手里剑 | 96206 /2 | 39185 /39185 | 194→193 | epoch22/v310 |
| 2977 撼魂弦 | 13457 /4 | 50789 /60233 | 192→191 | epoch18/v320 |
| 2978 幻龙偶 | 100104 /2 | 42293 /42293 | 192→191 | epoch19/v278 |

逐本人S4038和完整保存HP流重建始终正、无自己dead位；实际普通/技能来源逐S219/S8941原帧核准并有自己的Boss负HP。每角色本场真实1药，全部实际扣量/slot变化/保留最终库存及准确Confirmed闭合；原生恢复窗Error为空。全部owner absent/lease0，真实身份/装备/Owned/库存/进度保留，快照后恢复另列尾HP，不覆盖原快照。

52914真实请求/动作3次，实际target如下；资源列为本人S51698原音符，不伪造产音/扣能。**正HP窗包含同窗其它恢复/HP净额，不将表中总数全归52914。**“药Buff重叠”由受体本人36166 Add/Remove真实区间核对，不能用请求+名义10秒裁掉晚到tick；未等值展示条数记录HP与generic S219不等额的真实合并点。

| 52914实际cast | 实际源→受体 | 本人正HP窗合计 | 药Buff重叠区间 | 无等值S219的HP点 | 产音原前→后 |
| --- | --- | --- | --- | --- | --- |
| 24 | 2977→2978（队友） | 10967 | 0 | 0 | []→[3] |
| 26 | 2977→2976（队友） | 37210 | 1 | 5 | [3]→[3, 3] |
| 32 | 2977→2975（队友） | 22354 | 1 | 0 | [3, 3]→[3, 3, 3] |

各实际发送输入保持当前正值登记88、CanSend及资源前置、真实冷却/行动门，原S16863的目标与请求目标/技能一致；每个目标自己的HP完整闭合Before→After。120497同窗Buff及nativeSourceKey与施法者原marker相关另列，HP和S219没有skill/cast/施法者字段、S219 source仍0，原driver SourceQualifiedRecovery=false保持不变。0条beforeSend本地资格否决原样保留：统一消息为目标死/满/离开范围的组合门，未发送请求；本人完整生命流无dead位，不据组合文本推断确切是哪一条件，不称整场零local failure。

固定全Map **[50737,99042)**、48305字节、原行360–652、SHA-256 `7032629a6bb3ba7cf8d7e8d186f61464d2fcdce9f03d7c8be46810b3c7e95ed0`；whole/raw/wrapper与原Map该slice逐字节一致、stderr0。本次补扫包含所有targeted skill refused及unavailable等公共诊断，保存先前窄扫描attempt1，不能因ScopedMapFaults空跳过其它业务拒绝：

- 原行516：`targeted skill refused: skill=52701, target=0xC0000358, field24=0, reason=effect52748: source-spell-modifier-consumer-unavailable`
- 原行578：`[2026-10-19T18:12:58.0955844+08:00] local targeted skill aborted: skill=52930, cast=38, source=0x00000BA2, target=0xC0000358, reason=skill-target-no-longer-alive`

本场52748实际替身出生/退休另由技术报告审阅，但原行516的52701请求因effect52748 source-spell-modifier-consumer-unavailable真实拒绝，**新公共消费者缺口未修，不通过本场硬诊断门**；击杀及其它伤害不能掩盖它。 目标已死的明确取消按原文保留，不等同共享故障；未知/消费者缺口不会据击杀自动归成正常。

主派生SHA-256 `29dbe8bc592d32dcff5836e1d5b57ba8aaa252d02d7292839e182df854515bcc`，本人HP/来源补充 `ebc6108cfee9dad3ca9b10b868d63aa5c4bd49ab9bda26477fae7082fde82b1e`，独立治疗补充 `1ea42327271da3a5c4c4f19d5375c7b7fce891922d183b7a3475518f027c4195`；三个文件均在`work/tmp/cde-boss-D-43680-repeat2-226-{derived,own-hp-source-supplement,friendly-recovery-independent}.json`，保留所有原帧与原件hash。

## 批227：43460独立repeat1

实际外层2026-10-19T18:13:10.6861541+08:00—2026-10-19T18:14:59.018105+08:00，自己的external ExitCode=0；原件`work/logs/20261019/cde-boss-D-43460-repeat1-227/`。Boss为`0xC000035E`，本场15条原生HP变化从1037156闭合到0，准确死亡位存在，未用GM改HP/删除补造。真实阈值过线95% 1009770→955543 /At55917016514，本场100%及后续阶段各有新独有动作，43680定时门按原Pacing核，43460该项不适用。

逐cast AoE为56176/cast33：4本人正伤/负HP；56176/cast34：0本人正伤/负HP；56176/cast38：0本人正伤/负HP；56176/cast45：0本人正伤/负HP；56176/cast48：0本人正伤/负HP。每个计入受体都由自己的准确Boss来源S8941正值和自己的负HP核准，保留原动作cast/hit cut与同技能前后动作边界；非每阶段/每cast均多人正伤，0名的动作仍只作动作，时序相关不升级官方公式或独立随机证明。EXPOSE4/HOLD1不改变碰撞、移动、预警躲避、生命、原预算或贡献门。

本场四只原Owned slot0、80级/1星源神均准确出生/owner，20条defense→attack及普通mode1开关原请求按当前操作映射核对；各至少一项准确source/skill/target正结果与主人的Boss负HP同窗，未用另生NPC替代原宠。

| 主人/partner | 本场原宠 | 正来源/本人Boss负HP | 其余技能原边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC000035A` | 54432正值79792；54433正值154920 | 54434 action-and-results-no-positive-damage-proof |
| 2976/7 | `0xC000035B` | 41253正值163914；41254正值104460 | 41255 action-only |
| 2977/103 | `0xC000035C` | 54055正值51242 | 54056 not-observed-in-encounter；54057 not-observed-in-encounter |
| 2978/106 | `0xC000035D` | 54019正值38329；54020正值50544 | 54021 not-observed-in-encounter |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320原库存前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 157036 /3 | 75081 /75081 | 195→194 | epoch21/v301 |
| 2976 手里剑 | 100067 /2 | 39185 /39185 | 193→192 | epoch23/v319 |
| 2977 撼魂弦 | 16988 /15 | 60233 /60233 | 191→190 | epoch19/v332 |
| 2978 幻龙偶 | 95552 /2 | 42293 /42293 | 191→190 | epoch20/v288 |

逐本人S4038和完整保存HP流重建始终正、无自己dead位；实际普通/技能来源逐S219/S8941原帧核准并有自己的Boss负HP。每角色本场真实1药，全部实际扣量/slot变化/保留最终库存及准确Confirmed闭合；原生恢复窗Error为空。全部owner absent/lease0，真实身份/装备/Owned/库存/进度保留，快照后恢复另列尾HP，不覆盖原快照。

52914真实请求/动作14次，实际target如下；资源列为本人S51698原音符，不伪造产音/扣能。**正HP窗包含同窗其它恢复/HP净额，不将表中总数全归52914。**“药Buff重叠”由受体本人36166 Add/Remove真实区间核对，不能用请求+名义10秒裁掉晚到tick；未等值展示条数记录HP与generic S219不等额的真实合并点。

| 52914实际cast | 实际源→受体 | 本人正HP窗合计 | 药Buff重叠区间 | 无等值S219的HP点 | 产音原前→后 |
| --- | --- | --- | --- | --- | --- |
| 40 | 2977→2975（队友） | 5298 | 0 | 0 | []→[3] |
| 42 | 2977→2975（队友） | 11620 | 0 | 0 | [3]→[3, 3] |
| 44 | 2977→2975（队友） | 7036 | 0 | 0 | [3, 3]→[3, 3, 3] |
| 46 | 2977→2977（self） | 17762 | 1 | 2 | [3, 3, 3]→[3, 3, 3] |
| 48 | 2977→2978（队友） | 8506 | 1 | 0 | [3, 3, 3]→[3, 3, 3] |
| 50 | 2977→2978（队友） | 1770 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 52 | 2977→2975（队友） | 6922 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 54 | 2977→2975（队友） | 7134 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 56 | 2977→2975（队友） | 5866 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 58 | 2977→2975（队友） | 4493 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 60 | 2977→2975（队友） | 5720 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 62 | 2977→2975（队友） | 1170 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 64 | 2977→2975（队友） | 4554 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |
| 70 | 2977→2975（队友） | 1170 | 0 | 0 | [3, 3, 3]→[3, 3, 3] |

各实际发送输入保持当前正值登记88、CanSend及资源前置、真实冷却/行动门，原S16863的目标与请求目标/技能一致；每个目标自己的HP完整闭合Before→After。120497同窗Buff及nativeSourceKey与施法者原marker相关另列，HP和S219没有skill/cast/施法者字段、S219 source仍0，原driver SourceQualifiedRecovery=false保持不变。1条beforeSend本地资格否决原样保留：统一消息为目标死/满/离开范围的组合门，未发送请求；本人完整生命流无dead位，不据组合文本推断确切是哪一条件，不称整场零local failure。

固定全Map **[99042,149128)**、50086字节、原行653–965、SHA-256 `f800023516454163d59bc3433f8686ffcc3b89be7e35f3f8d474ea2d9a121080`；whole/raw/wrapper与原Map该slice逐字节一致、stderr0。本次补扫包含所有targeted skill refused及unavailable等公共诊断，保存先前窄扫描attempt1，不能因ScopedMapFaults空跳过其它业务拒绝：

固定全Map范围无所列拒绝/故障/未知标记。

本场固定Map无所列诊断；不将它扩大为所有装备/技能/生命周期稳定验收。 目标已死的明确取消按原文保留，不等同共享故障；未知/消费者缺口不会据击杀自动归成正常。

主派生SHA-256 `284a79ae81e0332a40dc687597fa70e8be94740011b540143be701a4330a916d`，本人HP/来源补充 `e5f0d7ec40391f7e49996f1733cd2df18e4e7e861bf7e272230ffa078177a002`，独立治疗补充 `354f715be970420b47e0c9e78a238454386ab487bc788c670b73f309f70ee838`；三个文件均在`work/tmp/cde-boss-D-43460-repeat1-227-{derived,own-hp-source-supplement,friendly-recovery-independent}.json`，保留所有原帧与原件hash。

## 停止位点与剩余范围

按目标格去重，重复225–227不凑成13/18：原C6和D旧4仍为10/18 driver有限格；硬诊断门为9/18，包含新225替代原205缺口格及D43460有效重复，226对应的第二格仍有消费者缺口。此数字不是稳定性验收。C204原未知取消、D205/206/209原51000拒绝及209死亡、201失败均保留，后续新原因/新成功不改旧原文。

当前可从226 `effect52748: source-spell-modifier-consumer-unavailable`公共完整图消费者缺口接续；任何以后修复须另做必要检查/构建/发布及独立新批，不在本次暂停后继续。D43680第二次诊断门、D45903两次新策略与E全部六场、全职业/源神技能和整体稳定性仍未完成；不以重复43680击杀抵扣其它Boss或E。原生测试已由主执行确认空闲，本报告不另启动进程/请求/PG/共享journal或服务动作。


Confirmed的实际证据不是release-team-D.json里不存在的字段。三份原team-D.json的`NaturalSupport[Id=2975/2976/2977/2978].DurablePotionInventory.ActualConfirmed`与`NativeAndRetainedPotionQuantitiesMatched`共12项逐一为true，且原`release-team-D.json`另证准确owner absent/lease0。冻结h221的TwoBossTeams.cs正常finally先`role.Close()`与`WaitReleased`，再把`HasConfirmedArchiveRelease`实际结果交给ReadFinalInventory；FiveServiceLiveProtocolTests.cs的HasConfirmedArchiveRelease检查对应account/character和当前owner epoch的cold/ReleaseOwner持久status=Confirmed与confirmed_utc_ms，WaitReleased未满足会超时失败。本报告只读复核已保存true出口与该冻结门，未fresh查询PG、没给owner absent伪加独立Confirmed，也不造原生Confirmed帧。

最终四角色保留在227自己的准确Confirmed：2975 epoch21/v301、2976 epoch23/v319、2977 epoch19/v332、2978 epoch20/v288，owner absent/lease0；本次末14320依次194、192、190、190。全部原件、失败及业务数据保留。
