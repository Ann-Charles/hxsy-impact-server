# D队205–208：四场有限击杀与右专精提交拒绝边界

2026-10-19，保留真实角色2975太刀、2976手里剑、2977撼魂弦、2978幻龙偶；Core190/Map实例59551046731844f29712a9ce4537e5b2、harness199。四场均独立CLI、内部Round1，实际exit0，记录支持四场Boss门内有限击杀。**205/206有真实公共效果提交拒绝，不能通过整体装备/专精稳定验收；207/208本场未见该拒绝也不能替代205/206。**本报告不把后续220产品修复、221受控恢复或新批结果回填旧原件。

| 批次/Boss/外部重复 | 本场Boss actor | 外层开始—结束 | 原生HP | 实际用药份数 | 固定Map诊断条数 |
| --- | --- | --- | --- | --- | --- |
| 205 /43680/repeat1 | `0xC0000371` | 2026-10-19T17:38:12.5797045+08:00—2026-10-19T17:39:27.6359293+08:00 | 1342088→0 | 3 | 3 |
| 206 /43680/repeat2 | `0xC0000377` | 2026-10-19T17:39:29.3908517+08:00—2026-10-19T17:40:39.9811608+08:00 | 1342088→0 | 4 | 2 |
| 207 /43460/repeat1 | `0xC000037D` | 2026-10-19T17:40:41.4607343+08:00—2026-10-19T17:41:55.8905859+08:00 | 1037156→0 | 2 | 1 |
| 208 /43460/repeat2 | `0xC0000383` | 2026-10-19T17:41:57.3937997+08:00—2026-10-19T17:43:28.2994516+08:00 | 1037156→0 | 3 | 0 |

所有样本继续使用当前Impact客户端/资源索引完整哈希，当前来源C_Spell/C_Enchant经既有Catalog，不引入V15补据。实际配装/饰品及原Owned来自164–166准备与本次前置身份，完整pin和原生源在派生中逐场保留；这四场不是每一装备/饰品属性、所有职业/专精/冒险之路或全部源神技能验收。EXPOSE4/HOLD1保持碰撞、真实Move、预警躲避、双正伤、生命、预算和贡献门；近身承伤不是安全距离验收，未覆盖零方向精确重合故障。

205两条、206一条`equipment-event/51000`拒绝的实际来源是**2976手里剑右专精51000**。当前C_WeaponExpert 28右第三格`50998$29;50999$59;51000$89`，实际右专精60授予51000；equipment-event是公共入口名，不能因此写成饰品授予。52748固定emitter资格缺口导致canCommit=false/mayCommitHealth=false，未提交的护盾追击不能记为通过。本项目最初串行筛查漏看该类diagnostic的事实保留，补充门不会改写当时原胜利。

205的52929 admission拒绝保持未知具体原因；206的52403/cast62 selftarget取消原文为`skill-cancellation-cause-unclassified`，不得直接归为目标死亡或正常Move。207的52929/cast70原文明确目标已死，可归准确已知取消；208本场固定范围无所列诊断。后续公共typed原因/护盾资格修复需独立新批，旧诊断不删除。四场无所列shared clock/observer/native identity fault不等于所有业务已稳定。

## 批205：43680独立repeat1

原件`work/logs/20261019/cde-boss-D-43680-repeat1-205/`。Boss实际独立actor、原宠和owner代次均另列，不借前一场证据。原生Boss自己流16条HP变化闭合到0，准确S63709/dead存在；出生Max1342088，真实过线为90% 1231121→1207257，At34936836840。两阶段独立proof均在本场边界后；43680的定时动作按原Pacing门核准，43460定时项不适用。未GM改Boss HP或删除后回填死亡。

AoE逐cast：58040/cast105：2名本人正伤/负HP；58040/cast106：3名本人正伤/负HP；58046/cast107：4名本人正伤/负HP。每名计入受体只用本人S8941准确Boss来源正值和本人负HP，保留实际cast/命中cut及前后同技能动作界限；同技能至少一cast两名正伤的门不等于每阶段、每cast均多人命中，0名的后续动作不升级双正伤。S8941自身没有castId，时序相关仍保留本地归因边界，不称官服公式或随机独立性。

20条原生源神控制分别保留defense→阶段后attack/普通操作真实mode1开关的请求帧、slot和当前操作映射，未使用mode2。原Owned slot0源神本次出生、80级/1星、准确owner匹配；每只至少一技能正来源与主人的Boss负HP同窗，未以移动/出生替代贡献。

| 主人/partner | 本场原宠actor | 准确来源与本人Boss负HP | 其余技能有限边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC000036D` | 54432正值104130；54433正值254664 | 54434：action-and-candidate-friendly-effect-window |
| 2976/7 | `0xC000036E` | 41253正值162336 | 41254：action-only；41255：not-observed-in-encounter |
| 2977/103 | `0xC000036F` | 54055正值51354 | 54056：not-observed-in-encounter；54057：not-observed-in-encounter |
| 2978/106 | `0xC0000370` | 54019正值40598；54020正值81931 | 54021：not-observed-in-encounter |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 202450 /7 | 53462 /53462 | 200→200 | epoch14/v229 |
| 2976 手里剑 | 86589 /2 | 28937 /28937 | 200→199 | epoch16/v251 |
| 2977 撼魂弦 | 13457 /2 | 52444 /60233 | 200→199 | epoch12/v255 |
| 2978 幻龙偶 | 23254 /1 | 30106 /30106 | 200→199 | epoch13/v210 |

接纳输入含真实普通攻击，与职业技能条数分账；伤害记录逐本人S219或S8941原身份/值/flags核对，并有自己Boss负HP，不把共享HP全归单人。撼魂弦本场贡献含普通攻击，`paused-friendly-positive-hp-with-source-attribution-boundary`只证明候选恢复窗存在本人正HP；该项无独立来源证明，不升级52914治疗量或全部弦技能伤害。太刀变身/状态、幻龙偶取消、源神动作/Buff-only均保持原分类。

各角色完整捕获本人HP流重建始终正、无本人dead位；表中快照后恢复另列尾HP。所有真实药物份数/slot消费与保留数量及准确Confirmed闭合，本场各药观察Error为空；消费与职业治疗来源仍分账。释放保留准确owner absent/lease0，没有删除角色、库存、装备、Owned或进度，没有替换原宠或补量。

本场固定全Map范围 **[257625,292984)**、35359字节，原行1722–1952，SHA-256 `c1f8f1934083241d159f0fa821d82ae059494d09bfa20604770aa53de438bf05`；wrapper、raw、whole append和原Map该slice字节一致，stderr0。本场诊断如下，不能用exit0覆盖：

- 原行1755：`[2026-10-19T17:38:57.4840272+08:00] local combat effect commit rejected: sequence=20, owners=[0x00000BA0/0a526d7cdb7e4c2e97a038365f13d6ed,0x00000BA0/0a526d7cdb7e4c2e97a038365f13d6ed], reason=equipment-event/51000: times-shield-follow-up-unavailable/52748: slot1: fixed-emitter-template-level-model-body-or-lifetime-unqualified; proposedRevision=0, runtimeRevision=3090, canCommit=False, reservationBlocked=False, mayCommitHealth=False`
- 原行1772：`[2026-10-19T17:39:04.5578151+08:00] local combat effect commit rejected: sequence=21, owners=[0x00000BA0/0a526d7cdb7e4c2e97a038365f13d6ed,0x00000BA0/0a526d7cdb7e4c2e97a038365f13d6ed], reason=equipment-event/51000: times-shield-follow-up-unavailable/52748: slot1: fixed-emitter-template-level-model-body-or-lifetime-unqualified; proposedRevision=0, runtimeRevision=3131, canCommit=False, reservationBlocked=False, mayCommitHealth=False`
- 原行1897：`targeted skill refused: skill=52929, target=0xC0000371, field24=0, reason=map-fixed-skill-admission-rejected`

主派生`work/tmp/cde-boss-D-43680-repeat1-205-derived.json` SHA-256 `3b5ee4c0e3118aac84869c46f8ad4e1713463565c9d08056ec6ee78e2c78418d`；逐本人完整HP/来源补充`work/tmp/cde-boss-D-43680-repeat1-205-own-hp-source-supplement.json` SHA-256 `0a9885986498d17a456ce8c99837174f8788f0b1e8a6f58ffe5107fc108cb858`。原件SHA、准确阈值/phase证明、cast双受体原帧、实际出生/控制和来源窗、最终消费/释放及固定Map诊断均在其中。

## 批206：43680独立repeat2

原件`work/logs/20261019/cde-boss-D-43680-repeat2-206/`。Boss实际独立actor、原宠和owner代次均另列，不借前一场证据。原生Boss自己流19条HP变化闭合到0，准确S63709/dead存在；出生Max1342088，真实过线为90% 1231121→1207257，At35664907649。两阶段独立proof均在本场边界后；43680的定时动作按原Pacing门核准，43460定时项不适用。未GM改Boss HP或删除后回填死亡。

AoE逐cast：58040/cast118：3名本人正伤/负HP；58040/cast119：4名本人正伤/负HP；58046/cast120：3名本人正伤/负HP。每名计入受体只用本人S8941准确Boss来源正值和本人负HP，保留实际cast/命中cut及前后同技能动作界限；同技能至少一cast两名正伤的门不等于每阶段、每cast均多人命中，0名的后续动作不升级双正伤。S8941自身没有castId，时序相关仍保留本地归因边界，不称官服公式或随机独立性。

20条原生源神控制分别保留defense→阶段后attack/普通操作真实mode1开关的请求帧、slot和当前操作映射，未使用mode2。原Owned slot0源神本次出生、80级/1星、准确owner匹配；每只至少一技能正来源与主人的Boss负HP同窗，未以移动/出生替代贡献。

| 主人/partner | 本场原宠actor | 准确来源与本人Boss负HP | 其余技能有限边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC0000373` | 54432正值82538；54433正值250548 | 54434：action-and-candidate-friendly-effect-window |
| 2976/7 | `0xC0000374` | 41253正值171894 | 41254：action-only；41255：not-observed-in-encounter |
| 2977/103 | `0xC0000375` | 54055正值71395 | 54056：not-observed-in-encounter；54057：not-observed-in-encounter |
| 2978/106 | `0xC0000376` | 54019正值37687；54020正值72524 | 54021：action-and-candidate-friendly-effect-window |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 201900 /7 | 46062 /46062 | 200→199 | epoch15/v240 |
| 2976 手里剑 | 94170 /2 | 32098 /38758 | 199→198 | epoch17/v260 |
| 2977 撼魂弦 | 13457 /2 | 53365 /53365 | 199→198 | epoch13/v264 |
| 2978 幻龙偶 | 82613 /2 | 29502 /29502 | 199→198 | epoch14/v219 |

接纳输入含真实普通攻击，与职业技能条数分账；伤害记录逐本人S219或S8941原身份/值/flags核对，并有自己Boss负HP，不把共享HP全归单人。撼魂弦本场贡献含普通攻击，`paused-friendly-positive-hp-with-source-attribution-boundary`只证明候选恢复窗存在本人正HP；该项无独立来源证明，不升级52914治疗量或全部弦技能伤害。太刀变身/状态、幻龙偶取消、源神动作/Buff-only均保持原分类。

各角色完整捕获本人HP流重建始终正、无本人dead位；表中快照后恢复另列尾HP。所有真实药物份数/slot消费与保留数量及准确Confirmed闭合，本场各药观察Error为空；消费与职业治疗来源仍分账。释放保留准确owner absent/lease0，没有删除角色、库存、装备、Owned或进度，没有替换原宠或补量。

本场固定全Map范围 **[292984,330119)**、37135字节，原行1953–2177，SHA-256 `a8200c159a556d739aa7228ccb763afd92298a7e429bbfff94714416b87406a6`；wrapper、raw、whole append和原Map该slice字节一致，stderr0。本场诊断如下，不能用exit0覆盖：

- 原行1998：`[2026-10-19T17:40:22.4571486+08:00] local combat effect commit rejected: sequence=22, owners=[0x00000BA0/0e1607d693214172b5b2a181b0e29346,0x00000BA0/0e1607d693214172b5b2a181b0e29346], reason=equipment-event/51000: times-shield-follow-up-unavailable/52748: slot1: fixed-emitter-template-level-model-body-or-lifetime-unqualified; proposedRevision=0, runtimeRevision=3416, canCommit=False, reservationBlocked=False, mayCommitHealth=False`
- 原行2141：`[2026-10-19T17:40:30.8055732+08:00] local targeted skill aborted: skill=52403, cast=62, source=0x00000B9F, target=0x00000B9F, reason=skill-cancellation-cause-unclassified`

主派生`work/tmp/cde-boss-D-43680-repeat2-206-derived.json` SHA-256 `a9ee4c046578d107b75552badda775276de592fd489d8b27e661e265168402ea`；逐本人完整HP/来源补充`work/tmp/cde-boss-D-43680-repeat2-206-own-hp-source-supplement.json` SHA-256 `540b7cac2a286f0fd10ec306c0e7db226cddef476f9e49254bb6da25a91dfac9`。原件SHA、准确阈值/phase证明、cast双受体原帧、实际出生/控制和来源窗、最终消费/释放及固定Map诊断均在其中。

## 批207：43460独立repeat1

原件`work/logs/20261019/cde-boss-D-43460-repeat1-207/`。Boss实际独立actor、原宠和owner代次均另列，不借前一场证据。原生Boss自己流12条HP变化闭合到0，准确S63709/dead存在；出生Max1037156，真实过线为95% 1009770→982384，At36417197871。两阶段独立proof均在本场边界后；43680的定时动作按原Pacing门核准，43460定时项不适用。未GM改Boss HP或删除后回填死亡。

AoE逐cast：56176/cast134：2名本人正伤/负HP；56176/cast135：0名本人正伤/负HP。每名计入受体只用本人S8941准确Boss来源正值和本人负HP，保留实际cast/命中cut及前后同技能动作界限；同技能至少一cast两名正伤的门不等于每阶段、每cast均多人命中，0名的后续动作不升级双正伤。S8941自身没有castId，时序相关仍保留本地归因边界，不称官服公式或随机独立性。

20条原生源神控制分别保留defense→阶段后attack/普通操作真实mode1开关的请求帧、slot和当前操作映射，未使用mode2。原Owned slot0源神本次出生、80级/1星、准确owner匹配；每只至少一技能正来源与主人的Boss负HP同窗，未以移动/出生替代贡献。

| 主人/partner | 本场原宠actor | 准确来源与本人Boss负HP | 其余技能有限边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC0000379` | 54432正值71470；54433正值264168 | 54434：action-and-candidate-friendly-effect-window |
| 2976/7 | `0xC000037A` | 41253正值176319 | 41254：action-only；41255：not-observed-in-encounter |
| 2977/103 | `0xC000037B` | 54055正值62009 | 54056：not-observed-in-encounter；54057：not-observed-in-encounter |
| 2978/106 | `0xC000037C` | 54019正值50908 | 54020：not-observed-in-encounter；54021：not-observed-in-encounter |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 145949 /3 | 63350 /63350 | 199→199 | epoch16/v246 |
| 2976 手里剑 | 142965 /2 | 39185 /39185 | 198→198 | epoch18/v265 |
| 2977 撼魂弦 | 15443 /2 | 57337 /57337 | 198→197 | epoch14/v273 |
| 2978 幻龙偶 | 26687 /1 | 41073 /41073 | 198→197 | epoch15/v228 |

接纳输入含真实普通攻击，与职业技能条数分账；伤害记录逐本人S219或S8941原身份/值/flags核对，并有自己Boss负HP，不把共享HP全归单人。撼魂弦本场贡献含普通攻击，`paused-friendly-positive-hp-with-source-attribution-boundary`只证明候选恢复窗存在本人正HP；该项无独立来源证明，不升级52914治疗量或全部弦技能伤害。太刀变身/状态、幻龙偶取消、源神动作/Buff-only均保持原分类。

各角色完整捕获本人HP流重建始终正、无本人dead位；表中快照后恢复另列尾HP。所有真实药物份数/slot消费与保留数量及准确Confirmed闭合，本场各药观察Error为空；消费与职业治疗来源仍分账。释放保留准确owner absent/lease0，没有删除角色、库存、装备、Owned或进度，没有替换原宠或补量。

本场固定全Map范围 **[330119,358832)**、28713字节，原行2178–2350，SHA-256 `bc5d94222a3a1a87b62375398b073b123e7c3bc7d6b36e9e1fd6b3b73674bdc0`；wrapper、raw、whole append和原Map该slice字节一致，stderr0。本场诊断如下，不能用exit0覆盖：

- 原行2281：`[2026-10-19T17:41:44.5392788+08:00] local targeted skill aborted: skill=52929, cast=70, source=0x00000BA2, target=0xC000037D, reason=skill-target-no-longer-alive`

主派生`work/tmp/cde-boss-D-43460-repeat1-207-derived.json` SHA-256 `463faa87243ff581f45dc7f18a0dfa66acb5bbfb527b40cff0878d7419a076b4`；逐本人完整HP/来源补充`work/tmp/cde-boss-D-43460-repeat1-207-own-hp-source-supplement.json` SHA-256 `4c97074588e65c0e71a1b3da306c786dd47841ddc2630f4dccea712652cf64a0`。原件SHA、准确阈值/phase证明、cast双受体原帧、实际出生/控制和来源窗、最终消费/释放及固定Map诊断均在其中。

## 批208：43460独立repeat2

原件`work/logs/20261019/cde-boss-D-43460-repeat2-208/`。Boss实际独立actor、原宠和owner代次均另列，不借前一场证据。原生Boss自己流16条HP变化闭合到0，准确S63709/dead存在；出生Max1037156，真实过线为95% 1009770→982384，At37171407281。两阶段独立proof均在本场边界后；43680的定时动作按原Pacing门核准，43460定时项不适用。未GM改Boss HP或删除后回填死亡。

AoE逐cast：56176/cast147：2名本人正伤/负HP；56176/cast148：0名本人正伤/负HP；56176/cast155：0名本人正伤/负HP；56176/cast159：0名本人正伤/负HP。每名计入受体只用本人S8941准确Boss来源正值和本人负HP，保留实际cast/命中cut及前后同技能动作界限；同技能至少一cast两名正伤的门不等于每阶段、每cast均多人命中，0名的后续动作不升级双正伤。S8941自身没有castId，时序相关仍保留本地归因边界，不称官服公式或随机独立性。

20条原生源神控制分别保留defense→阶段后attack/普通操作真实mode1开关的请求帧、slot和当前操作映射，未使用mode2。原Owned slot0源神本次出生、80级/1星、准确owner匹配；每只至少一技能正来源与主人的Boss负HP同窗，未以移动/出生替代贡献。

| 主人/partner | 本场原宠actor | 准确来源与本人Boss负HP | 其余技能有限边界 |
| --- | --- | --- | --- |
| 2975/6 | `0xC000037F` | 54432正值117565；54433正值146208 | 54434：action-and-candidate-friendly-effect-window |
| 2976/7 | `0xC0000380` | 41253正值127374；41254正值89817 | 41255：action-and-candidate-friendly-effect-window |
| 2977/103 | `0xC0000381` | 54056正值77299 | 54055：action-and-results-no-positive-damage-proof；54057：not-observed-in-encounter |
| 2978/106 | `0xC0000382` | 54019正值39887；54020正值60078 | 54021：not-observed-in-encounter |

| 角色 | 已记录本人来源伤害 /接纳输入 | encounter末HP /全捕获尾HP | 14320前→关闭后 | 准确释放 |
| --- | --- | --- | --- | --- |
| 2975 太刀 | 145787 /4 | 69215 /69215 | 199→198 | epoch17/v257 |
| 2976 手里剑 | 112732 /2 | 39185 /39185 | 198→198 | epoch19/v269 |
| 2977 撼魂弦 | 15443 /2 | 56144 /56144 | 197→196 | epoch15/v282 |
| 2978 幻龙偶 | 104024 /2 | 39684 /39684 | 197→196 | epoch16/v237 |

接纳输入含真实普通攻击，与职业技能条数分账；伤害记录逐本人S219或S8941原身份/值/flags核对，并有自己Boss负HP，不把共享HP全归单人。撼魂弦本场贡献含普通攻击，`paused-friendly-positive-hp-with-source-attribution-boundary`只证明候选恢复窗存在本人正HP；该项无独立来源证明，不升级52914治疗量或全部弦技能伤害。太刀变身/状态、幻龙偶取消、源神动作/Buff-only均保持原分类。

各角色完整捕获本人HP流重建始终正、无本人dead位；表中快照后恢复另列尾HP。所有真实药物份数/slot消费与保留数量及准确Confirmed闭合，本场各药观察Error为空；消费与职业治疗来源仍分账。释放保留准确owner absent/lease0，没有删除角色、库存、装备、Owned或进度，没有替换原宠或补量。

本场固定全Map范围 **[358832,390438)**、31606字节，原行2351–2547，SHA-256 `c7cc57e1e2cd97758b3b898fe7209246c274537d2efb774971b6f46d3d5ce0a2`；wrapper、raw、whole append和原Map该slice字节一致，stderr0。本场诊断如下，不能用exit0覆盖：

固定全Map本场未检出所列诊断标记。

主派生`work/tmp/cde-boss-D-43460-repeat2-208-derived.json` SHA-256 `00755a974a74a6b06aaaa99844ac4cd3cc445e4449270e53f457f3c09e3bd21e`；逐本人完整HP/来源补充`work/tmp/cde-boss-D-43460-repeat2-208-own-hp-source-supplement.json` SHA-256 `fd5a88b98d716a34575897b1e9711ac4b9cd257dc345ea0b23f187204df71e4d`。原件SHA、准确阈值/phase证明、cast双受体原帧、实际出生/控制和来源窗、最终消费/释放及固定Map诊断均在其中。

## 验收和保留边界

205–208均保留原有限胜利，但只有207/208同时满足本次已列driver/诊断门；这不是完整职业或整体稳定性标章。C六场加D四场为10/18 driver有限胜，205/206诊断未清，按新增driver+diagnostic门为8/18；旧计数和失败版本保持可追溯。D45903的209随后真实失败、2978死亡，210未执行，见[209失败及自然恢复](cde-boss-D-45903-death-209-20261019.md)。不能把209死亡隐藏到四场成功中，不能拿原宠Buff-only当独立治疗或全部技能伤害。

上述原件、派生和审阅只读保留，无新增native/PG/journal/构建/服务动作；相关受控治疗tests源码修复另列来源/构建/新场验证，不由此报告宣称运行通过。真实持久角色、库存、业务数据均保留。
