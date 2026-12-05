# C队43460批196：首阶段双受击再次失败及195对比

2026-10-19，Core190、同一harness194、Map实例`59551046731844f29712a9ce4537e5b2`，C队2971–2974对43460的独立外部repeat1、内部Round1，外层17:18:07.355—17:19:43.643实际exit1。**本场仍不计胜利**：原初始phase0固定窗内56176没有同一cast两名正伤受体及各本人负HP。两次是不同会话/owner代次的真实输入，但这不证明随机抽样独立；现停止盲目重复，保留实际flags与顺序供公共裁定/提交路径定位。

原件`work/logs/20261019/cde-boss-C-43460-repeat1-196/`、1974份保存观察帧。本报告只读原件，没有改产品、测试或当前四份正文，也没有fresh PG/journal、构建、native或服务操作。[195原失败](cde-boss-C-43460-initial-phase-failure-195-20261019.md)及其原始结果保持不变。

## 同一Boss、合法队形和真实输入

Boss继续为192保留的`C0000345`（3221226309），本次四个准确出生视图仍满HP/Max1037156，坐标(460.33026123046875,643.6427612304688)。没有删除、GM改Boss HP或重置库存。h194的细角度搜索仍保持原near/safe、完整碰撞和wire范围门，本次方向(0.66913056,0.74314487)取得四人实际移动/到达后才拉怪；两批角色front顺序均为 **[2973,2971,2972,2974]**。

唯一真实2973 pull At22746219974，终切S219正17149（flags1）与Boss负HP相符，1037156→1020007。之后停止新DPS；phase0暂停记录At22774128220、固定45000ms窗口，没有因新cast或Miss重置原期限。56174与定时56176的本场动作都存在，但同cast双正伤门始终没有通过；`Pacing`只有初始暂停，`ContributionPacing`、`Encounters`与技能`Casts`均空，没有95%阶段、胜利或奖励。

## 每cast实际flags、本人HP与观察顺序

下表按各原生连接实际观察At先后列两个结果；这保留原观察顺序，**不推断服务器受体遍历、随机调用或提交顺序**。S8941没有castId，均按准确Boss/source/skill、原S47988及hit700ms±500ms/相邻动作边界关联；派生另存每条Hex、At、原JSON帧序号和各受体自己附近的HP帧。

| 批次/cast | 首个实际观察结果 | 第二个实际观察结果 | 同cast双正伤/本人负HP |
| --- | --- | --- | --- |
| 195 /1 | 2973=9695，flags1 | 2972=0，flags8 | 未过 |
| 195 /4 | 2972=8948，flags1 | 2973=0，flags8 | 未过 |
| 195 /7 | 2973=0，flags8 | 2972=10091，flags257 | 未过 |
| 195 /9 | 2973=0，flags8 | 2972=7990，flags1 | 未过 |
| 196 /11 | 2973=0，flags8 | 2972=8623，flags1 | 未过 |
| 196 /14 | 2972=8436，flags1 | 2973=0，flags8 | 未过 |
| 196 /16 | 2973=0，flags8 | 2972=0，flags8 | 未过 |
| 196 /19 | 2973=0，flags8 | 2972=0，flags8 | 未过 |

195四次各一正一Miss；196两次各一正一Miss、两次双方Miss。所有正伤均配该受体自己的负HP；actual flags8是原结果，不把附近已有DOT的负HP转换成这次Miss命中，也不把flags257误判为Miss。两批该原生流均无S1978拒绝或S63186取消；不是缺失动作或未观测结果时强行补值。

196的56174仍是单目标门：cast12/13/17对2973为flags8；cast15/18/20分别正5690/5082/5254并各有2973本人附近负HP。RequiredAreaSkills只有56176，没有为56174虚构双受击要求。单目标正例不能代替56176同cast双受体证据。

Boss演员相同且原动作ID从195的1–10继续到196的11–20；同源actor/target的零值Miss包自然可以有相同Hex。单凭这些包相同既不能证明重放，也不能证明两次抽样独立。当前记录没有核准随机种子、受体排序、命中公式、共同提案的随机消费/回滚或重放相关性，相关公共路径仍需定位。独立会话、新owner代次和“独立RNG试验”严格分开，不用第三次盲跑、强迫随机、延长窗口或放松双正伤门解决未知。

## 原宠、存活、真实药耗和准确释放

四个本次原Owned slot0都实际出生并仅发送C41931/op2防御，共4控制；没有phase后的attack/自动操作配置、原宠战斗动作或贡献。因此仍没有触发189的54010零方向技能复测；无deferred日志不能证明产品修复已验。

| 角色 | 本人原生末HP | 14320前→关闭后 | 本次准确释放 |
| --- | --- | --- | --- |
| 2971 双枪 | 48688 | 200→200、0份 | epoch21/v240 |
| 2972 火炮 | 52790 | 189→187、2份 | epoch24/v339 |
| 2973 拳刃 | 55624 | 193→192、1份 | epoch18/v280 |
| 2974 战弓 | 40143 | 199→199、0份 | epoch17/v228 |

各本人S4038基线和HP流末值正，没有自己的dead位；仅接受该未完成战斗的观察存活，不等于通过胜利后生存门。三次药品真实使用均ActualNativeConsumption=true、Error空，数量连续承接195，不补满或回滚。准确本次epoch正常Confirmed后原生最终数量与保留库存一致，四项ActualConfirmed/NativeAndRetainedPotionQuantitiesMatched=true，owner absent/lease0；release.Failure保留原阶段失败。账号、角色、装备、原Owned及剩余库存/进度全部保留，无删除收尾或伪回执。

Boss没有死亡。Map17:19:33.6188053记录同actor自然Roam，**1020007→1037156**、actualHealing17149、returns2，恰恢复本次唯一pull的伤害。它与195的returns1是同Boss两次自然归巢，不是新生成Boss或GM恢复。

## 固定全Map、产物与边界

Map stdout固定 **[25027,36975)**、11948字节、原行209–289，SHA-256 `7bbfe22bf9ca22584dde4dbf914ae9992fc8e0500a707e4d7bb79afc202d4840`。wrapper、team raw与原Map该slice逐字节一致；ScopedMapFaults空、stderr0，该窗无fault/unknown/Degraded/unresolved/rejected/exception/aborted或skill deferred，原行280为准确自然Roam恢复。这个有限窗口无运行故障不等于全部随机、技能或场景稳定性已验。

独立脚本`work/tmp/audit-cde-boss-C-43460-initial-phase-failure-196.py`、派生`work/tmp/cde-boss-C-43460-repeat1-196-derived.json`保存8份原件SHA、每个原动作/受体结果/本人HP、实际移动/出生、消耗、准确释放及全Map。195/196对比脚本`work/tmp/compare-cde-boss-C-43460-phase-gate-195-196.py`和`work/tmp/cde-boss-C-43460-phase-gate-195-196-comparison.json`逐项保留16份定时受体原Hex/flags/At/原JSON序号、角色front顺序与两批独立派生SHA；不将观察顺序冒充服务端裁定顺序，也不对随机独立性下结论。当前有效胜场仍只有187/188两场有限胜利。
