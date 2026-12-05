# 圣剑满资源变体110–112：资源发布与取证边界

2026-10-20，保留角色2967（账号5535、圣剑右支60）实际执行110：自然达到资源1000后，以主技能52602的合法正登记88输入，完成满蓄变体51165的一次动作、5笔正结果合计149396及完整Motion End和尾窗。实际释放为epoch43 / AssetVersion304 / Confirmed，owner不存在、lease为0。此处只记录该项释放及审核证据，不据此推定整个效果生命周期通过，实际逐项保存统计见下文。

原e75审核实际退出1，原因是 `actual full reset0 not observed near execution`，未生成其请求的正式review文件。原生S8034在输入前最后值为1000，输入后首值为23（request+503.2998ms），随后才是变体动作（+504.5201ms）；keyup为+569.102ms。两路原件均未观察到本次消费后的中间0，不能把23改写成0，也不能把等待资源期间早先的0当作本次归零。[原始拒绝及原帧摘录](F:/AI/hxsy/work/tmp/selector-preparation-full110-review-001-rejection-20261020.json)保留，SHA-256 `03054dd5ecfad57188d01ecaea49c9f18d45032374b9be90a4a6a3ac3a9fef21`。

新审核保留“实际观察到native0”的原门及其250ms时间界，另增有版本的来源会计分支。它要求同一真实owner/incarnation、当前合法主技能来源和满资源前值、唯一输入与变体cast/action、完整尾窗及Confirmed，并同字节Core重读规范资料。实际公开执行路径先一次消费1000，再在未改变的Scene.Elapsed内记录Started并捕获施放事件；完整Map append随后证明当前保存Road来源50926的投影提交、自然到期End以及子52622的实际Added实例。该子程序仅含一次正3027命令+23，owner、caster、sourceKey504、实例、1t期限及原生Add/Remove逐项对应。+23来自这条实际施放事件End链，不能归给51165的80t根或五次伤害本身。

资源发布读取当前快照值，并不逐个发送内部转换。因此这里证明的是“源绑定一次消费1000、实际恢复23、观察到净降977”，同时明确 **native中间0未观察**。首23至精确子Add之间没有另一条资源发布；串行Refresh先处理资源变化、后发布Combat Buff，使子Add所属快照的最新资源仍为23。只使用“首资源快照不晚于该子Buff快照”的顺序关系，不声称两帧必然来自同一快照。

自然恢复有两条独立约束。消费与Started捕获共享场景锚 `02:01:23.2830884`；实际子52622的期限为 `02:01:23.5960907`，原生remaining1t给出严格快照上界，距消费 **小于313.0023ms**，早于消费后500ms的自然恢复点。当前规范Parameter534=8.4按已部署公共候选策略得到基础步长42，附加通道只允许非负，故首值23又小于任何一次自然恢复的最小增量42。全部当前3027原槽共7个定义均为非负且无额外控制；实际+23预算已精确占满快照值，不能再混入另一有效正增量。潜在+999只保留为来源候选，不能据未见Add宣称它全窗未执行；消费前发生并被清掉的增量不属于本区间。后续观察到的+78及保存Road中的+36贡献原样保留，不升级为官服精确公式或完整装备属性推导。

来源会计能力同时绑定实际产品的16份关键源码、产品source/artifact manifest、原Map实例及完整执行二进制对：Core `615a51a7e3693fe21c9ce69c77e4a8c382e33d46392025e0b1bbddf09296838b`、Map `9a0a6b2861dd132fe7cac38cebb18d0ae7327e28d1c13d3170987d608ab4eeb2`。完整二进制换版必须另核来源会计profile，不能仅凭16份文件未变化沿用场景时钟结论。源码与资料中的本地候选映射、未知或无关程序gap仍按原状态保留。

版本与失败均保留：资源候选001（tag `dfa9f14e…`）尚缺完整binary profile门；002（`105157b8…`）补全二进制门，但owner死亡反证只检查至首资源帧；003将此拒绝区间延长至完整观察结束，并核whole流的显式owner死亡反证。只有最终003能力tag `e53e850cb66e34ac131c78d4483ce85b6c5bd7fe9b3ee7fcd377d4ad496a0849`用于本项新来源会计。旧e75的真实native0能力与旧通过证据继续保留，001/002及其冻结包、正式候选和proof不覆盖、不改写为已满足最终门。

最终003拒绝了31个由实际原件派生的内存边界，涵盖pre-full/超出原250ms界、任意下降或伪0、错误Core/Map、缺失来源与hash、负3027/额外控制、owner/实例/End/lifetime错误、不能排除自然恢复的时钟以及首资源后、子见证前的owner死亡；这些不是31次原生技能复验。另一个隔离冻结worker实际退出0，同Core规范重导出与Catalog逐对象相等、完整原帧重放相等；将3027原字段与typed增量同步篡改并重签Catalog/review摘要的副本，实际worker仍在规范重读处拒绝。原件hash保持不变。

| 证据 | SHA-256 |
| --- | --- |
| [当前规范与实际来源Catalog](F:/AI/hxsy/work/tmp/selector-resource-evidence-proposal-20261020/catalog110-draft002.json) | `a35c1f8e556be2d96107d18704ecc6b6fd51450552260c1819dfb59e7d7d2f3a` |
| [最终003审核](F:/AI/hxsy/work/tmp/selector-resource-evidence-proposal-20261020/death-witness-003/full110-resource-review-003.json) | `e3b5ba611afa92731a818606dba76abdd953ab95f8a094b7be8690ebe18489ad` |
| [31项派生边界与正控制](F:/AI/hxsy/work/tmp/selector-resource-evidence-proposal-20261020/death-witness-003/actual110-boundary-proof-003.json) | `4dc8627d489cca9c292312ff2355447c7bcb4bc29deee4ec6a791fa42a5151f4` |
| [实际冻结正重放与重签伪源拒绝](F:/AI/hxsy/work/tmp/selector-resource-evidence-proposal-20261020/death-witness-003/frozen-worker-resource-proof-003.json) | `83fcb9a3566724a4b753c40c4fc7ca1bf94dd5a8b4cb7568e0e0ba3c7a191571` |
| [003应用字节与完整证据清单](F:/AI/hxsy/work/tmp/selector-resource-evidence-proposal-20261020/death-witness-003/handoff-003.json) | `1a1e191d4d2483776192151369b4117d9212e62dd345e403fe3281058516f314` |

本次补充改变审核工具与证据合同，不修改服务端资源业务或静态技能定义，不回填资源，也不重取110。角色、账号、库存与进度保留；root取得的前后Profile、Inventory、Currencies逐值相同。结论限本次满资源准备、变体释放、实际结果与完整End；80t效果完整寿命、多类增益的全部作用、全职业其它变体及官服公式仍不由此项宣布通过。实际保存与后继位点如下。

## 三项实际保存及验收边界

最终原XLSX185通过、0当前失败、476待验/复验；661纳入、129专项、416来源待核，1222个Key、509来源行、198历史保留。圣剑52纳入、16通过、36待验。195条旧记录逐值不变。实际输入顺序110、111、112；111的工具边界复核晚于112，因此正式保存顺序110、112、111，不重写原始时间。

| 实际批次 | 主技能→变体 | 实际结果 | Confirmed释放 | 该次已保存点 | 冻结证据 |
| --- | --- | --- | --- | --- | --- |
| 110 | 52602→51165 | 5笔正结果/149396，Miss0 | 43/v304 | 183通过/196历史 | `work/tmp/skill-release-holy-right-full-110-51165-saved-immutable-point.json` |
| 111 | 52603→51166 | 5笔正结果/250595，Miss0 | 44/v307 | 185通过/198历史 | `work/tmp/skill-release-holy-right-full-111-51166-saved-immutable-point.json` |
| 112 | 52605→51168 | 0笔正结果/0，Miss1 | 45/v310 | 184通过/197历史 | `work/tmp/skill-release-holy-right-full-112-51168-saved-immutable-point.json` |

111禁断圣裁的e53原审核因ResourceAfter与截断窗口最后资源不一致而拒绝。完整raw最后569在Ended后0.3129ms、ReceiptEnd前，摘要At/Hex与它完全相同；原window内末值491，实际reset0、5笔正结果250595及完整End均保留。新审核将封存原件摘要与原window业务事实分开：全部Frames不得晚于ReceiptEnd，摘要精确匹配完整raw最新资源，消费/动作/结果/End/whole-local仍用原Ended；窗外帧不能救失败的窗内证据，源绑定子Add/Remove也显式限原window。原失败及旧tag保留，未重打111或修改原件。新增受影响边界与规范冻结重放另见111正式review及该版本证明。

该次审核能力版本为`4e6e11fe6a090e3fa5b6348905138a906604b8cd025e0f6f83d7ade35dc5ffba`。只改审核器及批准列表，原三工具字节不变；2个实际正控制与10项针对性派生拒绝、一次真实冻结worker退出0及规范Catalog字节/逐值相等分别留证，没有重跑旧31组或执行新的原生输入。批准与独审见`work/tmp/selector-tail-capability-approval-004-20261020.json`及`work/tmp/selector-preparation-tail004-independent-review-001-20261020.json`。新门仍会拒绝Current与封存Frames本身不相符的未来采集，不接受任意较早摘要。

112誓约破邪之剑（圣能爆发）的实际结果是1个合法Miss、0正伤。通过限真实释放、自动满资源变体、原生清零、完整动作/End及准确释放；命中效果和链接51172的独立地面效果不由父释放自动通过。

工作簿最终SHA-256：`258bba8d16989d6686ae32fc01f5a74f9de507670098f494a463990f74f7fb15`。逐项保留133公式、0错误以及全部Key/状态/类型/来源读回。最新只读源为`work/logs/20261020/retained-holy-after112-inspect-031/inspect.json`，与110前及111/112后完整Profile/Inventory/Currencies相同；104之前的HP准备与材料实耗仍按旧记录保留，不退款。产品源码、二进制及五服务没有重建或启停。

## 继续位点

21职业全技能木桩目标继续进行。110/112/111三项分别正式审核、按项保存原XLSX并冻结，累计185通过、198历史；实际原生执行顺序为110/111/112，111因工具尾摘要审核收口晚于112入账，不改写时间或原件。下次先重新读真实归属/Profile，接续圣剑右60的52606→51169自体满资源变体，再52610→51181、52894→52895、52909→52910，均需各自实际输入及审核，不预标绿。随后补左右/低档及逐职业推进；保留额外24项奥义、62009合法浮空、59940/event14及其它来源缺口。真实账号5535/角色2967最新Confirmed45/v310、owner不存在/lease0，85级右路、左右60/XP0/空加点、原Road及HP1保留；104既有一件材料实耗保留总195，不退款。110前到112后的完整Profile/Inventory/Currencies逐值相同。110资源只观察净1000→23，源绑定实际消费及+23闭合，中间0未观察；111/112实际观察reset0。112为合法Miss，仅释放通过，命中及51172场效果另验。111采样摘要比原End晚0.3129ms且在ReceiptEnd前，新门分别核全raw摘要和原window，不改任何时间窗。不重跑仍有效通过项、不打Boss，不删账号/角色/库存，不清owner或伪造持久回执；21职业全技能尚未完成。
