# 十一职业 node011 原生窗口、资源与道路分批记录

当前game/index和只读规范库身份与[首批校准](remaining-professions-native-calibration-20261019.md)相同。本记录只覆盖列出的实际原帧和保存结果，完整目标仍在推进；新修复不回填旧批失败。

## 来源004与合法道路规划

`remaining-profession-source-recheck-004`使用harness013只读完成：22/22路线、264/264通用一级分配、630/630位置取得永久来源投影资格。增加四族lazy Catalog检查后，双枪15行、幻龙偶50行、升龙棍25行无子项异常；撼魂弦26行中52926/52927/52928与60001明确失败，父Catalog读取成功不能掩盖子项。前三条为真实1999来源的kind6三音终端，60001的合法资源来源仍缺证，均不由相邻技能补验。原件`work/logs/20261019/remaining-profession-source-recheck-004/{source-preflight,summary}.json`。

`remaining-road-plan-001`从十一真实角色实际85级及当前Catalog读取预算26，规划34套连通配置，位置并集630。每职业3套，撼魂弦4套；仅规划、不超支、不写业务库，也不表示实际学习或效果通过。

## 实际窗口与蓄力

| 批次 | 准确结果 | 保存/边界 |
| --- | --- | --- |
| `remaining-knuckle-window-008` | 52836五请求中四次接纳，实际请求时间相对首请求为0、1.859、3.080、4.297、5.514秒；第二请求SkillPending，窗内57149伤害属于前一施放的后续结果。另两窗匹配61442/54708及相等负HP。S3857前三次10t，第四次显示剩余51t | 角色2973 epoch5/AssetVersion38、Confirmed、无owner。末次只有动作，短窗未见末击；本批没有“第五次次数耗尽”反例，不能将五请求当五admission |
| `remaining-knuckle-window-expiry-009` | 首击62734且HP−62734；约6.659秒后再请求，无动作/结果/HP，Map准确拒绝Cooldown | epoch6/AssetVersion41、Confirmed、无owner。证明本次窗口到期后仍受剩余完整CD约束，不确认任意六秒滑窗上限或重置条件 |
| `remaining-cannon-held-010` | 52109从原资源门拒绝推进至完整蓄力输入、准确74409伤害及HP−74409；自体54564/54565、52152/52153及有期子根、目标54577/52117等分别保留原来源和移除帧 | 角色2972 epoch2/AssetVersion15、Confirmed、无owner；没有用伤害通过替代半蓄/短按/范围/全部条件公式验收 |
| 同上52107 | 准备门已通过，但自体阶段因CandidateEffectSummonCommand准备失败而中止 | 原失败保留。完整合法idle召唤族修复另随node014部署；水晶出生、owner恢复及退场需新批实测，不能把旧失败改通过 |

证据均位于`work/logs/20261019/<批次>/`，包含逐输入、完整帧、矩阵和正常释放回执。木桩为47941，不能替代机制Boss。

## 升龙棍真实资源序列

`remaining-dragon-staff-resource-012`：51550实际伤害9239，S8034 mask262144变为+5。下一步51553在当前左60分支已被51569替换，实际native登记为0，驱动保留该阻断并停止后续依赖步骤；没有伪造登记或发送隐藏输入。角色2979 epoch1/AssetVersion9正常Confirmed。

`remaining-dragon-staff-resource-014`根据当前原生替换重跑51550→51569→51570→51559：S8034准确序列+5→+10→0→+5；本体四段伤害34931、三段伤害48365分别有原帧；51570产生122027及相关来源效果；51559由实际父51550的正值登记和有限122027前置取得间接输入资格，最终S8941 Value0为未命中，不能声称其隐藏攻击伤害通过。角色2979 epoch2/AssetVersion13正常Confirmed、无owner。资源量、动作、Buff及实打分别验收；此批不证明全部棍技、双向资源、上限反例或共享CD拒绝。

## 道路真实学习与基线修复

`remaining-road-knuckle-011`：三套配置、57个位置的原生学习/必要重置、最终选择、实际金币变化与Archive Confirmed逐配置匹配。`remaining-road-other-ten-013`先完成双枪/火炮六套配置、114个位置；三职业已确认并集171，尚不能声称630实际覆盖。

该扩批在战弓2974首次入场第一套停止：选择/owner epoch/实际Confirmed全部匹配，入场前PG金币0，入场后10000000，重置费0，原校验器据过早基线报GoldMatched=false。公共Game admission会在Attach前按当前配置经幂等初始化一次性发放货币，故这是验证基线错误，不是Road丢保存。旧`class-512-config-01-{before,native,confirmed,release-failure}.json`保留。新驱动改在实际Connect/Ready后、Road输入前读取原S57005/后继S30580 key1金币，保留入场前PG与精确原帧，不固定扣10000000、不忽略差异、不放宽Confirmed门；修后须新批重放并继续其余职业。

道路学习与保存不是事件、条件、治疗、控制、技能替换可用性或伤害效果的验收。角色、库存、货币、已选节点与业务回执全部保留，不自动恢复或删除。

双枪005/007额外校正见[逐来源复核](../../findings/remaining-dual-pistol-native-audit-20261019.md)：51902的实际Miss、51909自中心伤害目标与自身治疗窗分离、52822本体/linked伤害闭合、52828本体/玩家周期/trap周期闭合，以及左陷阱51954条件资格拒绝分别记录。无新三队Boss胜场。
