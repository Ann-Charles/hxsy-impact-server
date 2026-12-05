# C队43460批195：队形通过，首阶段双受击门未满足

2026-10-19，Core190、harness194、Map实例`59551046731844f29712a9ce4537e5b2`，C队2971–2974对43460的独立外部repeat1、内部Round1，外层17:14:25.964—17:16:01.746实际exit1。**本场保持失败，不计胜场**：细角度合法队形和真实pull/AI成立，但固定原观察窗内四次56176各只有一名受体正伤、另一名实际Miss，没有同一cast的两名正伤受体及本人负HP。没有完成初始阶段、95%阶段、原宠贡献或Boss自然死亡；不能据此宣布189的零方向技能已验。

原件目录`work/logs/20261019/cde-boss-C-43460-repeat1-195/`，2460份保存观察帧。独审只读固定原件，无fresh PG/journal、原生输入、构建或服务操作。

## 队形、拉怪与原阶段窗

Boss为[192](cde-boss-C-43460-formation-failure-192-20261019.md)保留满血的`C0000345`（3221226309），本次四份准确出生视图均显示HP/Max1037156，坐标(460.33026123046875,643.6427612304688)。没有删怪或GM改Boss HP。原八方向找不到完整站位后，h194仅细化局部方向搜索，保留near/safe距离、全部成员碰撞和wire范围门；本次新增试95个方向、0.5°步长后选到direction=(0.66913056,0.74314487)。这个选择本身不算战斗或实际到达。

四人随后正常Move和原生到达证明分别到(462.00308,645.5006)、(461.47974,655.4869)、(463.34134,646.9869)、(462.52643,635.51434)。实际队形结束At20533816698，早于pull At20533907414；不是在原Boss位置伪造移动或取消碰撞。真实2973普通终切S219正27438与Boss负HP相符，1037156→1009718。新DPS随后停止，原phase0记录At20559519809、固定初始窗口45000ms；未借新cast/Miss重置这个期限。

当前phase0所需56174及定时56176动作都发生，但RequiredAreaSkills只有56176，它要求同cast多人实际正伤/本人负HP；不能把四次不同cast的各一个受体合并成同次多人命中。

| 56176本次cast | 2973自己观察的结果 | 2972自己观察的结果 | 独立判定 |
| --- | --- | --- | --- |
| 1 | 9695、flags1、附近本人负HP | 0、flags8 | 单正伤，双受击门未过 |
| 4 | 0、flags8 | 8948、flags1、附近本人负HP | 单正伤，双受击门未过 |
| 7 | 0、flags8 | 10091、flags257、附近本人负HP | 单正伤，双受击门未过 |
| 9 | 0、flags8 | 7990、flags1、附近本人负HP | 单正伤，双受击门未过 |

四个cast都有本次Boss完整S47988动作、两个受体各自S8941；正伤受体均有自己的负HP，另一结果是实际flags8，而不是未知、缺包或取消。按当前hit700ms±500ms及相邻动作边界关联，全部结果保留原Hex/At；S8941没有castId，关联仍是显式本地时序策略。flags257不误算为Miss。原生流没有S1978拒绝或S63186取消。

56174为当前单目标门：cast2/8对2973是实际flags8；cast3/5/6/10分别正5398/5333/5691/5232，均有2973本人附近负HP。cast3混有回复，显示5398而净负3178，只证明正来源伤害和真实受击，不称独占数值相等；cast5/6/10各与自身−5333/−5691/−5232闭合。没有声称56174双人正伤。

固定窗到期后`Paused Boss phase action/Buff or two-victim HP proof remained incomplete within the fixed sourced timing window`按原门拒绝，`Pacing`只有初始暂停记录，没有phase0完成证明，`ContributionPacing`与`Encounters`均空。合法Miss失败可保留后另开独立批次；本场没有强迫概率成功、延长窗口或放松双正伤门。

## 原宠、生存、实际药耗和释放

四个本次原Owned/slot0出生并仅发送C41931/op2防御，共4控制。没有进入phase后attack/自动operation配置，没有本次原宠战斗动作或伤害；本批不覆盖189源神54010/cast65的产品复测，也不能由无deferred日志声称零方向问题已验。

| 角色 | 本人原生末HP | 14320原数量→关闭后 | 本次准确释放 |
| --- | --- | --- | --- |
| 2971 双枪 | 48688 | 200→200、0份 | epoch20/v237 |
| 2972 火炮 | 45465 | 192→189、3份 | epoch23/v323 |
| 2973 拳刃 | 59375 | 195→193、2份 | epoch17/v274 |
| 2974 战弓 | 40143 | 199→199、0份 | epoch16/v225 |

四人本人基线和HP账到各自连接尾窗仍正，无自己的dead位；这不是完成一场胜利后的生存门。五次药品真实使用均ActualNativeConsumption=true、Error空，未补满原库存。准确当前epoch正常Confirmed后原生最终数量与保留库存一致，四项ActualConfirmed和NativeAndRetainedPotionQuantitiesMatched均true，owner absent/lease0。release.Failure仍保留战斗异常，保留真实账号、角色、原装备、Owned、剩余库存与进度，没有删除或伪回执。

Boss未死。Map在17:15:52.1514667记录准确同actor自然Roam，**1009718→1037156**、actualHealing27438、returns1；前后差恰本次唯一pull伤害。没有GM加Boss HP或删除重建；未建立自然胜利、奖励或完成文件。

## 固定全Map与独审产物

Map stdout固定 **[10484,25027)**、14543字节、原行111–208，SHA-256 `160e0300c90a96e9189817d98a53c2f50e5fc84679704987f312e4d648c41901`；wrapper、team raw、原Map该slice逐字节一致。固定全追加无fault/unknown/Degraded/unresolved/rejected/exception/aborted或skill deferred，stderr0，ScopedMapFaults空；原行197自然Roam恢复另列。该有界窗不能证明所有场景或源神线技稳定。

h194必要构建记录24项测试源、exit0，Core SHA `aa805b2b45ff18c96c5eec3af96b9bd1cd6bca232fc94eb8dae4b036b41f731f`，测试DLL `7542429f88ca1295e4cc6321a94a1e5a2fc7c5059d6551792aa178f97a7916ef`。派生`work/tmp/cde-boss-C-43460-repeat1-195-derived.json`与只读脚本`work/tmp/audit-cde-boss-C-43460-initial-phase-failure-195.py`保存8份原件SHA、逐受体原帧/本人HP、四次AoE各一正一Miss、单目标56174、实际队形/到达、消耗/准确释放和固定Map范围。早期派生沿用了192边界句，修正前副本保存在`work/tmp/cde-boss-C-43460-repeat1-195-derived-before-boundary-correction.json`；原始日志和JSON均未改写。两份独立192历史原文都保留，本报告引用含完整出生/库存/释放证据的那份，不合并或删除另一原版。
