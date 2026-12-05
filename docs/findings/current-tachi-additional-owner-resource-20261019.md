# 太刀附加根的短资源与条件图：040只读定位

2026-10-19，node034/harness035真实040后只读研究。没有新增或修改Tachi源码，没有改已稳定2115/命名空间/Runtime/Lifecycle，没有构建、测试、部署、PG、服务启停或IDA操作；不阻塞root正在冻结的prod040/harness041。

## 实际拒绝与当前原值

保留角色2975、class1024、左专精60。040的52401登记88、实际接纳、3个结果、HP−37189；52421登记88、原37=`1.5`，实际请求后被`additional-root-effect120828: original66..68-recipient-or-stage-unqualified`拒绝，无S40994/Action/伤害；52410登记0而未发送。退出Confirmed epoch4/AssetVersion150，OwnerPresent=false，Retained=true。证据为`work/logs/20261019/remaining-tachi-warning-prefix-left-040/`。原失败不改写。

先核当前规范DB的source_tables/source_layouts/field_dictionary，按client_key读原值；当前C_Enchant 42/V.3/63列、SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；C_Spell107/V.16/87列、SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。原66..68仍为unverified列，现有owner additional映射是服务端能力分类候选，不把整列宣布为已确认官服规则。

| 图节点 | 完整当前宏/寿命 | 名称与意义 |
| --- | --- | --- |
| 52421原66..68 | 120828 /100/1t | 疾龙闪，高级说明为使用技能增加20斩魂 |
| 52410原66..68 | 120827 /100/1t | 低档同技能，增加10斩魂；本批无登记 |
| 120828 | kind1、flags4096、period1t；3025(20,0,0,0,0,0)，1082(100,120816,30,0,0,0) | 疾龙闪补20魂 |
| 120827 | 与上同形，3025为+10 | 疾龙闪补10魂 |
| 120816 | kind1、flags4096、period0；唯一3103(120812,0,0,0,0,0) | 纯播特效用；完整条件叶，无伤害/资源命令 |
| 120812 | 2208(52410,0,0,0,0,8)，7002→120814/1t | 全蓄时范围增加，并在结束后判定额外补魂/爆发 |
| 120814→120815 | 3102(type12403不存在)后1082→120815/1t；120815为3025(+40)，End再给三个600t状态 | 完整的满蓄后不处于爆发时补40魂并进入爆发链，不能删掉子/End冒充全蓄通过 |

同ID120828还出现在C_Spell50689原66..68，duration−2、Kind1/weapon mask0；52466的移除集合也含120827/120828。不能据此把所有120828引用都当作1t短carrier，也不能因本次主动技能证明就让该被动/不定期来源自动通过。

原值及13个3025全族导出：`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/tachi-additional-owner-resource-current.json`，SHA256 `48ccb30d2c927a4433128a586b92a5786ed19fbe2283a20696d32febff14f564`。仅研究证据，不作运行平行Catalog。

## 公共缺口

现有`IsOwnerSelfModifierGraph`只允许无period、无PeriodicCommands、Once仅非交换child的纯修饰图。因此120828虽然3025/1082/3103均已有typed decoder，仍因资源Once、period1、资源Periodic三项整体超出能力；不是漏掉一条条件豁免。`IsFiniteOwnerEndModifierGraph`针对有限End终端，也不是此类资源入口。

Runtime已经有同一incarnation资源所有者：3025执行到`CandidateEffectGrudgeCommand`，强制ProfessionMask含1024、0..100夹限、SkipPositiveInBurst依据实际form3，原条件由实际PredicateState判断。真实角色2975的1024已注册，52401的selector7也使用同一资源。无需另造Tachi字典、PG字段或绕开公共commit。

但**只增加additional资格门会暴露重复加魂**。当前3025 decoder把同一个typed命令同时加入Once和Periodic；120828实际寿命1t恰等period1t，进入时+20，sole final dispatch又可能+20。当前EmitPeriodic仅对纯blood短wrapper已有相应保护，grudge图没有。同形120827、纯+10、带3103的+5、含End的+40都有这个生命周期类别；不能只给120828成功例外。

全库3025共13根：11个正值、2个负值。短1t正族包括纯资源、条件资源、resource+条件child及resource+End；另有period20t、说明“斩魂缓缓恢复”的长期+5，和period2t的爆发负1/负2。不能全局禁用资源周期或改变长期恢复/爆发耗魂来修短carrier。

040原52401帧有S8034 `(mask1024,value10)` 后变20。该根selector增加10，1084又给1t的52454，其原值为条件+5，和Once/final重复结构相符；帧没有分别捕获两个+5，不能把这一吻合改写成已观察到两次独立+5或已完成机制验收。

## 下一节点最小公共方案与冲突范围

建议新增typed短owner资源图能力：有限正寿命不大于其period；3025正增量采用现有完整命令/资源所有者，FirstType/LastType/RemovalMode等完整受限形状；完整无HP、无敌方target、无移动/召唤的owner图。允许非交换的self-child，但必须递归核准全部子图、全部条件和subject，保留周期/来源/slot。120816这种条件叶可以资格，但条件实际不成立只产生真实suppressed，不把它从资格或执行图删除。支持基于能力和实际资源类别，不按技能、效果或mask样本白名单。

同时复用既有短blood去重思路，改为**按精确typed命令**判断：实际carrier寿命≤period，某正资源命令已经作为Once尝试，Periodic中的命令与它完全相同，则只跳过这一次重复周期资源命令。其它Periodic、条件、属性和End照原图执行；不改duration为−1，不丢短实例/Buff，不跳过满蓄+40的End。长期恢复、负资源命令和缺Once的周期资源不属于此去重能力。实际资源在Once因爆发被跳过也不在final自动重试，符合一次施放资源尝试的明确本地候选。

建议把判定放独立`CandidateOwnerResourceCapabilities`或扩现有`CandidateSkillCasterResources`；Adapter新小partial资格递归，`TryQualifyAdditionalRoots`增加一个完整capability分支，并按既有条件owner规则允许suppressed。Runtime只在`EmitPeriodic`资源命令循环调用公共去重判定，保留其它周期和End。共享冲突最小为Adapter资格区与Runtime.EmitPeriodic；root当前冻结，因此**本任务没有落地这些改动**，应在后续节点再接。

现有准备阶段入口已经可复用：`SharedScenePlayerTargetSkill.TryCommitPlayerSkillAdditionalRoots`对Preparation延后；动作阶段在`ChargeReleaseSelfEffects`之后、主命中之前执行additional，并用`AdditionalRootsApplied`防重。full/early release也用该公共链。当前不需另改入包、准备计时、资源PG或协议；真实release后的全蓄120812与条件叶仍须原帧验证，不能据静态顺序宣布成立。

## 后续真实验证

继续复用2975，选实际正登记52421；低52410不借登记。分别合法早放、半蓄、满蓄和取消准备，核S40994、松键、Action、S8034(mask1024)、实际form与准确Buff/HP。没有实际Action不得把准备或资源帧记为完整施放。

短carrier正资源只增加一次；饱和、已有爆发、爆发中结束、满蓄额外+40与随后End激活状态分别核准。当前共享资源0..100及爆发抑制保留。再核同类纯/条件短补魂、长期20t恢复、负2t爆发消耗不受短期修复污染，以及当前source/child/period/End逐项撤销。原37=1.5的现有ASCII整前缀读取边界与旧040失败独立保留，不在本任务臆造新客户端计时规则。
