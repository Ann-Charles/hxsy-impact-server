# 火炮定时向量173—174：合法选敌、完整排队与End单次结果

node170真实保留2972右侧两批均runner exit0、正常Close并Confirmed：173为epoch14/v221，174为epoch15/v224，均owner absent。073实际装备已由164—166准备；本次不以换装后的伤害去拟合或对比163旧固定数值。原件分别位于`work/logs/20261019/remaining-cannon-timed-vector-right-173/`和`remaining-cannon-timed-vector-targeted-right-174/`，没有改写163原失败。

**174有限通过同一owned载体的两轮完整timed vector，以及两后缀各两次真实Action/单次正伤害。** 173只有自体召唤，没有合法hostile选敌前置，未执行AI攻击，不算队列修复失败。没有把Catalog资格日志当发射，没有宣称召唤物自然期限、撤源后停止、所有phase/缺定义分支、旅行/碰撞、多目标、Boss或稳定性整体通过。

## 173保留未满足前置的原件

173只发送一个52110自体请求，原帧`89A08ECB000000000000`，没有C18447选敌或hostile普通技能输入。receipt Accepted、Action1、Failures0、Cancellations0，实际spawn为UTC07:30:06.940727的39000、actor3221226317/0xC000034D、owner2972；但全部原帧中S47988为0、S8941为0，WireDamage空，目标3221226316/0xC000034C真实HP变化0。

当前公共targeted技能准入会在`SharedScenePlayerTargetSkill`为真实biology目标调用SetPlayerSummonTarget；显式原生C18447也可从公共入口设置。自体52110没有这个目标输入，GM创建了可见目标不等于玩家已经选中它。173没有走测试driver中held后显式选敌分支，因此不能把后续无AI当成时序错误，也没有为它补假AI调用或改业务门。

Map170的100/101行为52867/52869静态资格缓存日志，102行actions5/gaps空，均属于173构造profile；174复用缓存，没有把这些行再次称为174发射证明。

## 174真实来源与向量顺序

174恢复163原合法序列52101→52110，各观察45秒。52101目标普通技能实际准入并有正伤害，沿公共路径建立hostile目标；随后52110自体召唤。新S36124于UTC07:32:45.591258出生，actor3221226319/0xC000034F、biology39000、owner2972，目标为独立GM原返回3221226318/0xC000034E。两个请求均Accepted、Action1、Failures0、Cancellations0。

新载体共10个S47988：先3个52864，再依次`52866→52867→52869→52866→52867→52869→52866`。这证明两个完整向量消费后才重填，且第三轮首项也已实际发动；不只是一项后缀偶然出现。第一轮52866到52867实际动作接收相隔9.5529236秒，已超过原8秒候选间隔，后缀仍未被refill覆盖；旧163持续重排首项的失败没有回填。

| Cast/技能 | S47988 UTC | 唯一正S8941 | 动作至结果接收差 |
| --- | --- | --- | --- |
| 5 / 52867 | 07:33:04.2034751 | 36428，07:33:05.7116672 | 1508.192ms |
| 6 / 52869 | 07:33:05.7116835 | 34208，07:33:07.2187747 | 1507.091ms |
| 8 / 52867 | 07:33:16.7602614 | 38258，07:33:18.2652508 | 1504.989ms |
| 9 / 52869 | 07:33:18.2652536 | 36379，07:33:19.7738214 | 1508.568ms |

四次后缀均准确来源3221226319、目标3221226318、reaction0、Flags257（当前Hit1与HighlightedHit0x100表现组合），每个实际动作区间恰好一个结果；不是把原42=6扩成六击。S8941本身不带castId，这里的配对基于同source、同技能、唯一pending cast动作间隔与原帧先后，不能把推导cast关联说成报文自带字段。m345/action1001原Motion仍只有start0/end1.333328；约1.505—1.509秒为观察端接收墙钟差，不能把它裁定为精确场景End或官服时钟。

## 真实HP分账与新装备来源

| 174窗口 | 实际来源/通道 | 数量与总值 |
| --- | --- | --- |
| 52101 | 主人2972，C_Spell52101/S8941 | 2条，131241 |
| 52101 | 主人2972，Road50608/S45144 | 1条，19686 |
| 52101 | 主人2972，装备42620/S45144 | 15条，30435 |
| 52110 | owned3221226319，52864/S8941 | 42条，1768802 |
| 52110 | owned3221226319，52866/S8941 | 24条，821496 |
| 52110 | owned3221226319，52867/S8941 | 2条，74686 |
| 52110 | owned3221226319，52869/S8941 | 2条，70587 |
| 52110 | 主人2972，装备42620/S45144 | 37条，265026 |

52101窗口真实敌HP−181362，精确等于131241+19686+30435。52110窗口真实敌HP−3000597，精确等于owned四技能2735571+主人装备265026。自体52110的receipt.TargetHpDelta0只看请求本人，不能用它否定敌伤或把整个窗口算作本体技能伤害。HP汇总仅S53742 key0非absolute战斗差量，排除观察前GM设值及观察后的目标清理，不重复计表现值。

已保存的实际CDE2972两件套306（16519、16520）→奖励物37371→C_Enchant42620“貪食狂狼系列”。当前说明/图包含HP2319、造成伤害8%和攻击35%触发的1268周期伤害、最多3层/15秒；本次准确证明S45144原命名空间及主人source2972有实际正周期结果，并与该装备来源分开归账。没有把37条周期结果等同37次独立proc，没有反推35%概率、统计增伤倍率或把这些伤害归给NPC主技能。

原值/字典/当前源及实际prepared成员审计：`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cannon-timed-vector-173-174-source-audit.json`，SHA-256 `73b5fcb93980c4e8cdecc18bc463ac3bf5cc2b274dde03b2d33718a48f5d7ba8`。只读保存的真实装备快照及规范SQLite，没有fresh PG读取，也未修改业务数据。

## 生灭、范围内故障与剩余边界

两批均准确捕获39000出生owner；没有在观察原帧中捕获该pet的S34024。C_Spell52110原根期限−2，召唤根内120874/400t是独立主人增伤Buff，不是有限40秒召唤寿命。174确实在Map299行撤120874、301行延刷，不能由此宣称pet自然退场，或以正常Close替代原生Remove证明。角色本身的准确释放通过，召唤物撤源/死亡后无尾结果仍需独立窗口。

Map instance `ebb6a5034ff7473d884c0839e78154d8`固定两个不同前缀，stdout后续追加不改变这些已复制原件：

| 固定前缀 | 范围/字节 | SHA-256 |
| --- | --- | --- |
| `work/tmp/remaining-node170-map-prefix-cannon173.log` | 155行/19424字节 | `52adf6c01bf3c4623abe10a5ef419fa83af6ef0eca3915ff2edad56accdf6ddb` |
| `work/tmp/remaining-node170-map-prefix-cannon174.log` | 306行/44533字节 | `07613fd8b4124f4e3356c5eaae8e29b44e465a19ed46d5a4586fe468e1e2da69` |

174本次输入scope159—306未出现rejected、faulted=True、aborted或owned summon skill deferred；两批receipt均无失败/取消。这仅覆盖各自实际窗口，不把172另一个retired-DOT问题、未复现的其它NPC图或全场景稳定性混入成功结论。

173派生`work/tmp/remaining-cannon-timed-vector-right-173-derived.json` SHA-256 `ee189cb4842531fcaf973699e454623441968c6e2a0019ee5ff0d3bfa8f8049b`；174派生`work/tmp/remaining-cannon-timed-vector-right-174-derived.json` SHA-256 `e02227eb10946acb9c44b15d42da54846e19ac37144f6d31b00f094c51b0c122`。脚本`work/tmp/derive-cannon-timed-vector-173-174.py`保留23个原文件哈希、动作/结果原帧、逐动作唯一时间区间、全部HP分组、出生/释放和scope日志。当前来源映射与队列候选分别见[End能力](../../findings/remaining-owned-projectile-end-candidate-20261019.md)、[完整向量重填](../../findings/remaining-ai-timed-queue-drain-candidate-20261019.md)。

本次只读保存原件并更新文档，没有产品/测试源码、构建、native、PG/journal或服务操作。两份candidate说明更新前全文保存在`docs/history/snapshots/20261019/remaining-owned-before-native-173-174/`，摘要`work/tmp/remaining-owned-native-173-174-doc-preimages.json`；四个共享模块入口未修改。剩余phase/无phase/缺定义/重复向量/Clear/新incarnation、来源退场、旅行/碰撞、多目标及官方算法边界保持待验，当前真实通过不扩大为所有AI或完整职业验收。
