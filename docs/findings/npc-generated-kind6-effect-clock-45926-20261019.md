# NPC生成kind6与周期时钟拒绝：45926只读审计（2026-10-19）

现有node023与node040 Map日志各保留三个背景生物的同类失败：112836的周期推进申请112837，后者1999生成C_Spell45926时，被`linked-skill-kind6-unqualified`拒绝。它不是当前保留职业角色的技能失败；也没有因当前职业输入成功而获得稳定性豁免。本批只读规范SQLite、现有源码与这两份日志，提出公共类别方案；没有IDA、业务PG、新原生会话、构建、测试、启停或服务端改动，不影响正在集成的046节点。

## 来源与原件

- 规范库：`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，dataset为`18.0.1.58_21b311448cd9_idx_f6ca849d0efe_20261017`。
- game SHA256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex SHA256：`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。
- C_Spell source107、87列、V.16：`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；C_Enchant source42、63列、V.3：`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。
- C_Biology source17、71列、V.11：`75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06`。字段字典及source/layout原记录随派生原件保存，按client_key查询，没有把SQLite自增id用作客户端ID。
- 只读派生原件：`work/tmp/remaining-npc-kind6-45926-readonly-audit.json`；可复核静态读取脚本：`work/tmp/remaining-npc-kind6-readonly-audit.py`。这些是审计输出，不供运行时读取，不构成平行静态来源。
- node023：`work/logs/20261019/services/map/2b4f45f848404b2480143430927e529e/stdout.log`第76–78行；node040：`work/logs/20261019/services/map/d167d7beebf0430ea841d450d2a3f1a5/stdout.log`第74–76行。派生原件保存读取时字节长度/hash、原行号和完整六条诊断；040文件可能继续追加，读取时hash不是此后整文件不变的声明。

## 完整当前链与资格

| 定义 | 当前原值/文本 | 当前公共映射与边界 |
| --- | --- | --- |
| Biology15535 | “劈西瓜参赛者”；level1、interaction5、category1、flags1680、AI3，原30为112836 | 原30–32出生效果候选入口；正常出生以真实incarnation、自体、level1、duration−2申请112836 |
| Enchant112836 | “劈西瓜被动技能buff”；kind1、flags4192；7001`(1,0,0,112837,50,0)`；原38=50 | 现行decoder将7001及正period编到Periodic；每次申请自体112837、duration50。原38的字典语义仍unverified，5秒是当前显式本地周期映射，不升级为官服算法 |
| Enchant112837 | “劈西瓜主动技能buff”；kind1、flags4192；1999`(45926,0,0,0,0,0)` | 完整生成源；本批故障发生在编译/读取此1999目标时，没有新112837成功提交的证明 |
| Spell45926 | “劈西瓜主动”；kind6、selector0、mask0、flags0、target0、shape0、maxrange5、extent5；action1020；warning10、cooldown50、castinterval50；element0、attack系数0、formula系数1、原61=100 | 当前内部生成技能数据，不是玩家可学习/输入技能；没有additional66–68、linked53或special80–83内容 |
| Spell45926的目标根 | root10881、probability100、duration1200；10881“承受参赛者的劈砍”，kind1、flags4192、最大层3，只有3103`(112835,0,0,0,0,0)` | 原生技能根向量与完整前置条件均保留；现行公共3103映射要求目标具备112835、层1。条件属于该效果的申请门，不能因此把它擅自提升为基础伤害/范围选敌门 |
| Enchant112835 | “来劈西瓜，你当西瓜”；2131`(1559010,0,0,0,0,0)`、2051`(-60,0,0,0,0,0)`；说明“从来没想到，原来我也会有…被当西瓜劈的一天” | 与10881条件形成活动语境；本批没有取得真实玩家进入该活动和实际获得此marker的原生证据，不能伪造为已覆盖 |

仅查询15535放置，当前规范S003有626/627/628三行，位置分别为`(595.677,408.044)`、`(604.034,394.778)`、`(620.984,405.285)`，patrol557/558/559。两批日志的故障owner恰好均为C000030A/B/C且incarnation不同；来源链与三放置数量相符，但当前六条日志没有actor↔placement/biology的直接对应字段，故不将其提升为逐actor绑定实证。

诊断中`end=`为空、`due=True`，结合出生−2及原38=50，应写“永久出生Buff的周期到点”，不写“有限Buff已到期”。`faulted=True/reserved=True`也不等于持久事务预约泄漏：`OwnerClockReserved`包含faultedClocks；六条的storage reservation与casterReservation均为全零。现有代码在拒绝后将准确owner时钟隔离，下一次DueClockOwners排除它；不自动删除来源或反复执行失败前缀。这是保留错误的运行事实，尚未修复或重新验收。

## 为什么不能只添加kind6

ClientTargetedSkillCatalog.GetTriggered目前只映射kind0/2/18，故45926在进入Map前就明确拒绝。GetForBiology可以映射kind6，但ClientMonsterSkillCatalog普通AI动作仍只接target4/5；target0不能通过把它冒充普通主目标攻击来执行。现有kind6/selector10职业资源终端是另一个精确能力，不能借用它覆盖全部kind6。

按当前C_Enchant的1999原参扫描，6120个kind6定义中有301个被341处1999引用；其中mask0为297个技能/337处引用，target4/5/0/1分别为203/35/64/35处。仅筛selector0、mask0、target0、shape0、正extent且无additional，就有41个技能/43处，内部仍混有纯效果、element7、不同flags与复杂根。形状一致不是完整可执行资格，不能整批宣布通过。

当前1999通路还存在三层实际消费者边界：

1. Runtime的mode0圆形分支只在`ProfessionMask!=0`时执行，ReadTriggeredAreaTargets也是玩家→生物目标策略。NPC会继续落到原target；本链原target为自身，随后可能准备自体DamageOnce和自体10881，而不是正确范围收件人。直接放宽kind枚举会绕过原拒绝并产生错误方向风险。
2. 原DamageOnce的共享HP预备已有biology→player能力、准确属性/源账本/内存HP及事务门，可复用。它不能代替选敌，也不能只在scene后段追加HP而让前面的目标根无从读取同一cut的存活/Miss结果。应保留一份detached提案里的RNG、伤害/盾/保护、目标根及共同提交顺序。
3. 原DamageOnce载荷没有C_Spell来源；该分支生成的CurrentEffectDamagePresentation也未填SpellSource。若借此执行45926，会丢失C_Spell与C_Enchant命名空间区别。现有ZoneSceneRuntime效果HP发布还以观察者本人/自有召唤来源为门，普通NPC不是这种来源。NPC生成技能须保留准确技能、caster/target incarnation和结果，从正常怪物结果/HP出口发布；不能把45926包装成S45144的Enchant结果，或为了发包删除原AOI/源存在门。

## 最小公共方案（候选，未实施）

Catalog增加typed“生物来源1999生成技能”资格/解析分支，复用当前Spell/Formula/Enchant Catalog。完整证明实际1999原参、父图/slot及源身份；运行时只能由当前准确biology incarnation的原出生/阶段/已接纳效果图消费，公式参考来自实际生物/父实例等级。该资格不返回玩家学习、快捷栏、请求施法或职业权利；玩家输入45926仍走现有拒绝门。

第一类仅处理selector0、mask0、target0、shape0、有限正radius、无secondary/linked/special额外控制、完整已支持flags/伤害通道及完整根图。其它target/shape、element7纯工具、未知flags或未知子图继续明确诊断。圈心采用实际施法者、半径采用原extent，是可记录的本地候选；不能声称已核准当前客户端负责该服务端选敌算法。

场景准备阶段从准确biology中心获取合法玩家收件人，要求存活、可接收当前敌方行为、当前地图/owner/incarnation、完整属性与效果状态、真实HP权威及距离/身体半径资格；不以所有同场玩家、原自体target或默认假玩家替代。空合法集合是合法无收件人推进，周期应正常重排；它不赋予“有玩家但条件未知”的图静默成功。10881的3103留在效果本身的公共前置门，不移到伤害之前。

复用公共生物伤害/HP预备和效果执行提案，新增最小typed NPC生成spell结果源或扩展既有monster结果结构，以准确C_Spell来源进入正常S8941与一次真实HP变化出口；Buff仍由原S17501/28356等准确来源发布。资格、参与者发现、完整HP/根、时钟提交、AOI发布作为一个公共能力收口；不按45926/15535特判，不借玩家Input、不以重启掩盖故障、不清全图Buff或已有faulted owner。

预计功能区为ClientTargetedSkillCatalog/ClientCombatEffectCatalog与1999 factory的typed解析；Runtime新NPC-generated partial及最小dispatch；SharedScene参与者/生成技能伤害与结果发布区。不要在GetTriggered统一加入kind6后继续使用玩家分支；不要给整类kind6注册输入；不需要改PG、静态原值、活动样本、原出生模板或现有职业资源终端。

## 后续最小真实清单与Boss边界

使用保留真实账号，通过正常公开活动/效果入口取得所需marker与原NPC出生源；若活动入口本身尚不可执行，单独记录缺口，不造假marker成功例外。先捕获真实源/目标、radius内外、带/不带marker、两个以上连续周期、玩家进出与准确incarnation变更；逐项对齐S8941结果、一次HP差值、10881实际注册/拒绝和时钟重排。既不能把无marker时效果拒绝算整个技能失败，也不能把action或根学习算HP通过。

再核无收件人持续推进、离开/重登不重播、同场无关owner继续计时、旧三owner不再新增faulted诊断，以及真实请求仍不能取得kind6玩家权利。当前六条故障原件不回填为修复后通过。Boss稳定性报告须明确保留本公共背景故障；当前职业直接战斗结果可单独记实，但不能据此宣称整个场景无故障。
