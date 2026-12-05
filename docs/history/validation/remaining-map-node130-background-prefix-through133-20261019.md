# node130 Map完整前缀审计：启动、132/132b/133与背景链

本次只读已运行Map日志和保存的真实native批次文件，没有构建、新native、业务PG、服务查询或启停。目标是区分静态能力缺口、实际运行故障与未取得的正向证明。**本前缀未重现45926背景fault；不能据无日志、空stderr或局部技能通过宣称全场景稳定性通过。**

## 固定读取身份和范围

Map实例为`6869ede3-4825-4e81-8eeb-863262c28c3b`，源目录`work/logs/20261019/services/map/6869ede348254e818eeb863262c28c3b/`。读取开始为`2026-10-19T06:27:21.694960+00:00`，以打开文件时的实际长度读取准确字节前缀，不把继续追加的源文件称为不可变整文件。

| 原文件 | 本次字节范围（右端不含） | 完整行 | 固定前缀SHA-256 |
| --- | --- | ---: | --- |
| stdout.log | [0,59657) | 404 | `f2f6695c50663dfbc132cb68c072eee1d9124c6fad3aa7ad908a31aad337ca16` |
| stderr.log | [0,0) | 0 | `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` |

两份原始前缀分别保存为`work/logs/20261019/remaining-node130-map-background-through133-audit/{stdout,stderr}-prefix.log`；不是覆盖服务日志。`prefix-audit.json`保存源路径、读取UTC、精确长度/hash、完整原行号、分段字节/hash、静态缺口全文及native时间窗/释放原件SHA。无截断半行。文档阶段源stdout已增长至91168字节，后续新增不属于本报告，不能用本结论覆盖后来批次。

| 分段 | 本前缀原行号 | 字节范围 | 本段边界 |
| --- | --- | --- | --- |
| 完整启动/静态装载 | 1–70 | [0,5736) | Map management监听至map2/map3加载；未把监听当Ready |
| 132左 | 71–80 | [5736,7528) | 2971原生帧06:23:20.0415961Z–06:23:24.7158794Z；本段以正常presentation退休结束 |
| 132b右 | 81–133 | [7528,16472) | 2971原生帧06:24:16.278751Z–06:24:28.5668335Z；准确anchor queued/committed及正常退休 |
| 133升龙棍 | 134–328 | [16472,47766) | 2979原生帧06:24:59.3072395Z–06:26:11.5083613Z；正常退休结束 |
| 133之后在途追加 | 329–404 | [47766,59657) | 另一个角色2972已于14:26:36进入，截到14:27:21.2546155；不得混成133内容或全批结论 |

132/132b/133在本次读取时已分别有原complete及实际release：2971 epoch6/v167、epoch7/v171，2979 epoch8/v175，均Confirmed=true、OwnerPresent=false。它们只用于确定实际批次边界；本报告没有fresh PG核查，也不把presentation退休本身替代Archive回执。132左无实际51910输入，不把布位/退场当该技能通过；132b/133具体伤害和资源仍由其独立验收报告裁定。

## 静态能力缺口：25个诊断行、28项gap

启动1–70行有23个非空`monster skills ... gaps=`行、25个gap项；另有132的47941一行，以及133之后的39000一行/两项。它们来自当前Catalog按需读取的生物动作/出生源资格，属于静态或lazy能力诊断，不能偷换成运行时事务未知，也不能因不是异常而从边界清单删除。

| 当前原诊断 | 行号/数量 | 分类与影响 |
| --- | --- | --- |
| 21827..21835、21836..21844的birth46092 `effect-event-header-owner-unavailable` | 12–20、57–65，共18项 | 启动出生event完整owner资格未接；没有本前缀的实际触发/提交失败证明 |
| 12911/13021的birth10092 `unqualified-passive-macro-selector` | 21–22，共2项 | 静态出生根消费者不合格 |
| 48365的birth86094 selector与birth112283 event owner | 23，同一行2项 | 同模板两独立来源缺口，不能只按一行当一项 |
| 46143 AI/level/combat/model能力及birth1 missing/ambiguous | 68，同一行2项 | 静态模板/出生根缺口；未因名字或低等级推成可忽略 |
| 55629的spell43758 kind/damage channel | 69，1项 | 当前动作类别尚不合格 |
| 47941 AI/level/combat/model能力 | 73，1项 | 本批真实GM被动校准目标未具普通主动AI；不阻止其作为实际受击对象，但不能声称木桩AI可执行 |
| 39000/AI10019的52867、52869 `model=m345/action1001 hit/end unavailable` | 390，同一行2项 | 2972后续召唤期间才触发的lazy动作时间轴缺口；actions=3不代表这两技能完整。是新静态诊断，未据此宣称该召唤全部AI通过 |

Catalog仅在有阶段技能/定时技能或gaps时写该行；日志不是所有模板的全量能力清单，25行不能当全图坏模板总量。第24行map2记placements300/actors432/generators252/pendingHooks48/deferred68，第70行map3为569/812/469/44/120。`pendingHooks`和`deferred`是静态场景内容待展开计数，不等于跨服务UnresolvedOperations；它们的逐项完成也未被本报告证明。

## 实际运行诊断与合法停止

逐行排除上述静态gap后，完整404行内未见effect-clock-admission、fault/faulted、unknown、Degraded、unresolved、Exception、failed/failure/refused、rejected/blocked、abort、timeout、invalid、unavailable或conflict等运行诊断。stderr准确前缀为空。这只证明当前日志范围没有这些已发布诊断；没有读取内部faulted owner集合、待提交根或当前服务健康，不能从文本零计数推断它们在任意时刻全部为零。

正常活动中有132b第86–87行typed目标anchor queued→committed，133第285/291行ActionBoundary两次真实跳转。第308行`no-qualified-next-target, visited=3, limit=5`是依实际敌方资格停止查找的合法分支，不当成unknown或运行故障。第80/133/328行`presentation-lost`与各批正常断开、Confirmed释放相符，不能仅凭该词判连接崩溃。三批公共dummy cleanup的biology kill capture也不冒充玩家战斗胜利。

## 45926/112837背景链的准确结论

本完整启动至上述截止的前缀中，45926、112836、112837以及旧C000030A/B/C引用均为0；没有旧`linked-skill-kind6-unqualified`或对应`effect-clock-admission`重现。旧node023/040/047失败原件和旧准确owner隔离事实继续保留，不因新instance无诊断而改写。

当前公共实现会先核typed NPC真实来源、完整1999父/根/属性图，再获取实际敌方玩家收件人；无合格收件人可合法空推进。空集合分支没有成功日志或怪物结果，因此当前沉默与合法空周期相容。另一方面，本前缀也没有三NPC准确出生/incarnation、每个周期nextAt/重排计数、实际收件人或45926命中日志；不能证明它们都已实际经历多次成功周期，更不能据此宣布marker、伤害、根10881及活动控制全部通过。

旧资料中该出生Buff是永久源的周期到点，不是有限Buff到期。旧`faulted=True/reserved=True`亦不能改写成持久预约泄漏；当前日志无该诊断不表示已清除或重做旧owner。当前source若空圈正常推进，不需要为了“看到攻击”制造marker、玩家输入kind6或扩大范围。

## 进入C/D/E前可复用的边界

可复用本固定前缀“没有已发布运行fault重现”的有限证据，并保留全部静态缺口。尚不能给全场景稳定性通过；尤其39000两动作不合格和45926正向周期/收件人观测不足不能被局部玩家或五服务Ready覆盖。后续每场Boss需另截本次实际Map新增完整段，既审Boss/角色/原绑定源神scope，也审全段背景诊断，并记录准确截止/hash；本报告不包含此后2972批完整终态或任何CDE战斗。

本文及忽略证据为只读归档；未改server/tests、四份共享模块/目标入口或validation README，未建立新业务身份，也没有清owner、清fault或重跑已提交操作。
