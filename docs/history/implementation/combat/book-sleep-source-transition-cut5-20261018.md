# 法书图腾睡眠事件与整图诊断（2026-10-18，cut5源码）

修订：CUT5真实五轮补测暴露投影level88挡住原End literal level1免疫、后续sleep重新加入的显示身份碰撞。原失败及本稿当时未验收范围保留；完整原因、同Work交接修复与值层/真实边界见[CUT6后续记录](book-orbit-fixed-emitter-and-sleep-handoff-cut6-20261018.md)。

## 真实失败与当前资料

CUT4完整发布后的 `work/logs/20261018/six-book-emitter-cut4-001/` 已正常Confirmed，但52007仍只有玩家caster本体123722伤害。其Map实例的准确stdout取自 `work/tmp/ten-profession-native004-deployed-fleet.json`：`work/logs/20261017/services/map/acbcdb4c555a42ff8452c12aab7acb78/stdout.log`。03:18:21.844、22.871、23.896三次实际周期范围根拒绝 `51216→1999/51203: effect-event-header-flags-unqualified/raw0x260/unsupported0x40`。原出生51215与已有本体伤害不能替代图腾DOT验收。

当前规范库及样本哈希沿[cut4记录](book-emitter-linked-and-siphon-source-fix004-20261018.md)。本轮从当前SQLite核对C_Enchant原值、原说明和现行消费者，没有新增V15对照。event header原49带0x40共58行，混有事件1/14/15、场景对象、属性及其它命令，不能将0x40直接扩进通用mask。

51203普通Kind2、group203/priority1，2055第一至第三轴全非零；当前说明是睡死、受伤有概率醒、随后一定时间不再沉睡。事件槽为2122(-1)，event3/概率20%，投影Kind1、duration200、group203/priority2、period0、flags0x260。正式End为7002(100,1,1,1,51280,200)；51280是Kind1/group203/priority2/flags608的沉睡无效状态。2122(-1)仍保留既有当前同类说明支持的威胁率宏语义，不因这一行临时改名为“醒来”。

## 公共候选与生命周期

只对完整能力形状赋予 `ReplacesSourceInstance`：原Kind2、event3、真实完整三禁行/攻/技能控制，事件为同一非零冲突组且更高priority、有限期纯属性图，普通与投影图均无gap。其它0x40 payload继续明确 `effect-event-source-replacement-lifecycle-unqualified`。这是一项有当前原值/文字支持的本地状态转换策略，未将原bit语义升级为官方confirmed。

真实受击的原概率/冷却通过后，在同一detached Work先完整应用投影；仅当接纳且未suppressed时，撤销准确ordinary instance并执行其正式End链。拒绝、缺来源或失败不会只提前撤一半控制。普通与事件projection的同ID索引分离，不能用EffectId删除后来状态或同号新来源。正式End创建51280，因此后续沉睡由原冲突/优先级规则拒绝；不伪造免疫常量或直接清控制计数。

当前DOT实际正HP损失也可唤醒这一类已资格来源转换。周期提交后只将它排入incoming source-transition队列：不重算HP，不发outgoing attack/event2、装备proc或一般hurt-count。完整HP共同提案/预约先完成，原队列之后处理转换。普通实际攻击仍走原incoming事件入口。此项真实概率与睡眠撤销尚未在本cut执行。

既有1999对已完整编译根的正常生命周期拒绝，现在与普通子效果一致：重复拒绝、已有更高等级、冲突优先级，以及原概率/after-roll拒绝不再中断独立关联DOT；未知宏、来源、属性、身份或未注册能力仍整提案拒绝。这样当前睡眠保留或免疫不会令其关联120574因一个预期控制拒绝被静默漏掉。

## 整图审计与旧ambient故障

复用现有 `caster-capabilities` 工具，新增可选“实际观察到的effect roots”参数与 `WholeGraphGaps` 路径。遍历声明Once/End/Periodic/事件、普通child/target child/spell-hit、1999及其严格linked、owned summon实际birth；不创建场景/身份，不作为新的运行资料源。静态参考等级88明确输出，仅为当前资源/编译闭包诊断，不能据Gaps0声称目标角色、属性快照、几何或实际HP通过。

本轮只读结果 `work/exports/20261018/six-profession-capabilities-sleep005.json`：51215闭包[]，51203 event3/duration200/ReplacesSourceInstance=true；112836明确输出 `effect:112836/slot:1/effect:112837: slot1: triggered-spell/45926/level1: linked-skill-kind6-unqualified`。六职业技能原53引用复用生产 `TryClassifyLinkedGenerator`，52015明确报告52868/target4/shape11无generator，不再只显示外层root编译成功。

03:18:19.835的三个旧ambient owner分别为：

| actor | 准确incarnation | 原112836 instance |
| --- | --- | --- |
| C000030A | e4bd496e754c47228b62d76117b069ee | dee740d03e1545919339703005b3b837 |
| C000030B | 943d510993dc424e8c81210b4693b9fd | d1b322e8a9c04497a9704ce0b9a28ab4 |
| C000030C | 756776040bdf435086e0945dc43ab3dc | ca65f61b20de479eb7a641f8b59bc209 |

当前唯一birth112836模板为Biology15535；112836 period50→7001(mode1,112837,50)，112837→1999/45926。45926是当前Kind6/target0/shape0/半径5的场景攻击。`GetTriggered`原来即仅接Kind0/2/18，本cut4没有改这道kind门，故不是新原53 linked收紧导致的回归。这里只细化缺资料、缺Formula、kind不支持三种诊断，没有为ambient冒开整个NPC区域攻击分支。故障为各自owner.ClockFault，原日志后续玩家2965继续执行；没有据此宣布整个Map或玩家时钟故障，也没有重启/清除fault。

## 检查、冻结和待真实验收

隔离Map及ClientData工具位于 `work/build/book-harp-staff-sleep005/`，最终各0警告0错误；10个生产修改文件reuse PASS、生产和两个工具文件定向diff check PASS。清单 `work/tmp/book-sleep-source-cut5-files.txt`。早期编译误用SceneHealthChange.CurrentHp，改为实际AfterHp后通过，原失败保留。没有默认build、服务操作、根测试项目/全套测试、DB夹具或账号操作。

源码冻结供cut5；真实图腾source的120574周期HP、睡眠控制/20%受伤醒来/51280免疫、每秒重复发射与到期仍待真实持久角色复测。静态闭包无gap不等于这些行为通过。52015/52868的公共shape11环绕几何仍未实现，已按当前资料另列候选设计，不能用line1或单次圆爆代替。
