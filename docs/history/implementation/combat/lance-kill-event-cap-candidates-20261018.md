# 魔枪实际ClockFault修复与道路cap本地候选（2026-10-18）

本轮由真实CUT3/004故障触发，新增两个公共类别：当前事件12的真实击杀出口、2107的伤害加成上限候选。原生实测仍是修前的[两混色与004记录](../../validation/lance-mixed-release-cut3-20261018.md)；本轮只有源码、必要隔离编译、只读Catalog和纯值属性算法检查，没有新场景、PG账号、协议执行、服务操作或IDA依赖。

## 事件12：原值、语义与真正消费者

规范C_Enchant SHA=`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。52929为3024(5,5)，End两个7002分别生成52928/50tenths、52931/50tenths；52931原事件slot1、原43=12、概率50、投影时长1tenths、Kind1、flags4128，完整事件子7002→52942/1tenths，后者1999→53102。53102当前selector10生产1个冻雷刻印。原47=`E10746`原样保留，仍匿名unknown；不能只凭E前缀称它是场景Event脚本，也没有将其命名为已确认字段。

当前同族152030、156173明确“每杀死1只生物”获自身状态，对应相同原43=12；52972当前正式文字写“击杀目标时有50%概率获得1个冻雷刻印”，与上述概率/子链吻合。这足以支持本地公共“击杀生物后自身事件”映射，不宣称当前客户端裁定或官服完整算法。

修前不是Runtime丢失caster：共享decoder根本不支持12，52929到期时后继才遇这个固定拒绝。现在仅新增有实际消费者的12，所有其它header数值域、flags及全部后代资格仍检查，未吞掉旧ClockFault或只放宽trigger列表。

公共`CommitHealth`只在真正正HP→0产生biology死亡事件时捕获准确当前存活玩家killer incarnation；不使用奖励归属者，不把宠物击杀自动转给主人，不由入场、每tick或普通非致死命中产生击杀。真实验收须由合法技能自然击杀，GM造成的死亡不计本次验收证据。捕获当时永久来源或准确正式实例、原caster、原等级；应用沿用NonAttackEffects的概率、冷却、完整图与公共HP/Buff提交。新同名实例不能替代旧instance，已过期或移除的来源不能继续触发。

HP共同提交期间只入队，不在`CommitHealth`内申请第二个提交。推进遇`ActorReserved`、Runtime owner或原caster的短期lease时重排，待原reservation释放后才执行；不丢kill、不宽放reservation、不在重试时重复产生真实死亡。此时序与2075负责人核对，未改其双HP提案算法。derived真实击杀可排入下一轮有界队列，不在当前递归执行同一事件。

## 2107与未知0x10000：明确本地候选

|层级|事实或候选|
|---|---|
|当前原值|node11完整根50431+120654；node54为50434+120660。两cap根P=`(10,0,0,0,0,0)`，event1/概率100/50tenths/Kind1/flags65568=`0x10020`、原47=`E60023`；原60“时间内，提高造成伤害上限10%”|
|当前同类|167626 P1=1写上限+1%；71770事件2107 P1=10写上限+10%；72391普通2107 P1=20写上限+20%。不据此推断绝对HP伤害上限或相乘算法|
|既有公共轴|`combat.damage.rate-limit`已由当前Parameter439实值300供给2033/2305的outgoing rate封顶，并由`CandidatePlayerOutgoingDamage`作用于普攻及技能总伤害/暴击之后。2033/2305提供的是damage rate，本身不改上限|
|本地候选|2107单独贡献`combat.damage.rate-limit-addition`，最终cap=`base439 + ΣP1`百分点，再取`min(outgoing rate, cap)`。P1当前只接受正整数且在signed-WORD域，P2..6须全零；缺当前基准、聚合越界明确拒绝。不使用Parameter1193/1194，不新增猜测绝对伤害常数，不凭cap自己制造伤害加成|
|生命周期候选|未知flags集恰为0x10000时，只有完整、有限期、无周期的属性事件载体才能获得`FiniteAttributeEventLifecycle`能力。真实owner/实例、stack、冲突、刷新、期限及结束撤回复用公共生命周期；Runtime再拒direct、永久或不完整图。原mask没有增加0x10000，原flags和匿名字段未改confirmed|

该属性能力域包括已编译元素/普通属性，显式拒绝条件后继、Once/End命令、HP、护盾/转伤/保命、控制、移动、召唤、区域/世界/技能子图与隐藏攻击marker状态。不是按2107或技能ID放行。当前event header带0x10000的11行也含永久属性86321、降速范围、控制/伤害等不同族，本轮不宣称这些都已支持；例如52353的完整有限普通属性图可进入同一候选域，未知永久/区域等仍拒。

候选把“上限10%”解释为既有rate cap增加10百分点，且选择既有outgoing阶段；这两点都不是已证官服算法。真实角色rate低于300时，cap310不会令一次伤害提高10%，必须保留这个验收边界。

## 必要检查与纯值边界

12个相关生产文件`server:reuse:check`通过，限定diff无错误；`work/tmp/lance-event12-2107-reuse.log`保存原输出。Map隔离构建`work/build/shield-lance-event12/`与ClientData/Game隔离构建`work/build/shield-lance-event12-tools/`均0警告0错误。Core SHA=`d783a5ee9550443ca445affda6db2ec7393c5fae4bcc489be93e273688d014d9`。未触默认构建目录或编译全量测试。

只读报告`work/exports/20261018/six-profession-after-event12-2107-20261018.json`：魔枪左右60及57/57节点的完整中心路径均通过，node11/54 reason为空。旧拒绝报告保留，不用新文件回填。

临时纯值检查只读规范Catalog、构造属性ledger，没有场景/Runtime owner/业务账号：`ClientEquipmentEventCatalog.Get(52931)`现在给出trigger12、probability50、完整子图无Gap；原120654给出current439=300。实际调用同一个`ReadOutgoingDamage`和outgoing算法，输入rate350/leading1000时基准cap300得4000，当前2107生效cap310得4100（普攻/技能均核），属性5秒到期后回4000；rate250时仍3500。它证明公共cap消费者和属性期限撤回，不能证明真实事件触发、效果时钟或伤害实机。

原件`work/tmp/lance-event12-2107-value-audit.json`，SHA=`f66ca26685c68ee77f0a45595f6808450b62d8adc5f65c4083be6e34204b98fe`。`...-run002.log`为PASS；此前临时检查器用了不同Evidence聚合规则而被正确拒绝，失败原件`...-run.log`保留；`dotnet run`自定义输出路径启动失败日志也保留。没有因此修改生产聚合门或扩大测试。

## 后续真实最小验证入口建议

1. 先在既有2966右60取得真实3蓝，当前controller52974临时choice52972；源刻印S28356须准确sourceKey并归零。记录52929恢复、End正式52931/50tenths、52928周期恢复及正常退出，之后继续一次合法技能，检查无52931 ClockFault。破盾返3红是另一2069后继52930，不与击杀返1蓝混算；文字50%减伤与原2069的25差异仍保留。
2. 击杀专项可用当前map3/S003自然40024“猫眼咒术师”，等级19、模板HP1833。原场景placement45/sourceRow1226坐标(511.979,618.505)，附近46/47/54也有同模板；只读Catalog的当前combat profile、interaction type5/offensive和body radius0.835597均资格可用。替代40013“翠林山螺”HP1110、40001“果子鼠”HP613，完整位置在纯值原件。它们是正常地图模板与布点，不改怪物HP，不需GM伤害；真实场景仍须从S36124实际spawn找actor，确认当次alive/实际HP/移动/授予与目标门。
3. 在施放3蓝前正常移动到候选旁、备好准确target与已冷却主技能。52972行动/End就绪且52931准确实例尚在时，用合法技能自然杀死一个低HP目标；不能等固定6秒观察后才杀。核真实死亡、killer、50%事件抽签、52942→53102、准确source蓝1。一次没抽中不是故障；每次都保留输入/死亡/来源窗口，不要求伪造100%命中，不由新同名来源替换旧instance。多次轮次必须自然冷却、补真实3蓝和另一个存活自然目标。
4. 左60新分支最小第一组建议52888、52967、52962（实际替换/正授予）与真实controller52965，分别核红刻印、目标HP/范围及120125黑焰与红buff额外5秒。不能照抄右controller52974。第二组52954/52955/52956组成3蓝，实际choice应为基础52960；两混色中左分支1红2蓝是52959，仍需一次真实消费/伤害，不能用已过的右52973替代。其它choices以当次native来源+controller向量为准，不手造52975等内部登记。
5. 新道路优先node6（50435连击/HP阈值）、11/54（攻击触发有限cap）、35/53/74（刻印/盾/爆发事件）各按完整连接路径学习，分别保留真实source/属性或HP。属性cap精确倍率需rate达到原300上限并有可比输入；普通低rate战斗只能验证触发、面板/来源撤回，不能宣布伤害cap数值已孤立验收。

## 只读after-cap道路规划

`work/exports/20261018/six-profession-road-batch-parameters-after-cap.ps1/.json`保留原18个profession/config数据项，仅lance Config3从原14节点合并6/11/54三条正资格最短路径，变成19点：

```text
40,31,39,22,38,13,37,14,46,15,55,24,64,33,5,6,12,11,54
```

三套魔枪26/26/19点联合57/57，missing/unknown均空，不需Config4。原三套联合54，除11/54还缺本轮先前已修的6，因此一起纳入。其他profession/config（含lance1/2）文本未改；文件仅数据，不设置env、不进行原生学习或改账号。旧计划、矩阵、拒绝及原`parameters.ps1`不覆盖。

## 后补独立Config4完整路径规划

根后续要求保留原三套并覆盖剑盾/圣剑剩余节点，故新增只读 `work/exports/20261018/six-profession-road-batch-parameters-after-cap-complete.ps1/.json`，不覆盖原文件。旧所有Config1/2/3（包括上面的lance3）文本保持一致，仅附加：

- shield Config4 共18点：`40,31,22,13,4,5,30,29,28,27,41,42,43,44,49,58,67,76`，补原联合缺5/27/28/30/44/76，四套联合58/58。
- holy Config4 共10点：`40,39,38,47,56,41,42,43,52,61`，补56/61，四套联合57/57。

新PS SHA `0efc4970417610e7d4b86b4e071d74ae7ae954715e1e5dcaadae141588b22115`；对应JSON保留旧参数/规范能力报告SHA及每条完整可达路径。它仍仅为规划，不设置env、原生学习或持久账号；root实际批次另记。lance3后续被入场前marker聚合规则冲突安全阻止属于新的真实失败，旧纯值路径资格没有被伪装成入场/学习成功；marker公共修复由root负责。
