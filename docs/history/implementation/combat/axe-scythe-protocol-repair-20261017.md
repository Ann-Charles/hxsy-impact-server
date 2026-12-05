# 双手斧、镰刀原生协议缺口的公共链修复

2026-10-17，承接四职业组队攻击47941的定向测试任务，对此前真实协议打桩留下的拒绝原因逐项修复。本记录包含源码、轻量静态检查与已执行的纯场景专项；运行更新和更新后原生协议结果由总集成记录另行给出，不把纯场景通过当成运行或实机验收。

## 当前资料与依据

使用同一只读规范库`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，先核对`source_tables`、`source_layouts`、`field_dictionary`和原始列。游戏SHA256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引SHA256为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_Spell为87列，SHA256为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；C_Enchant为63列，SHA256为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。本批未连接IDA，未新增V15研究或以V15补齐算法。

上述原值及布局属于当前客户端C资料。以下服务端规则按当前原值、同类说明及现有公共机制落为本地候选；不升级未知字段，也不宣布官服算法或原生视觉已确认。

## 已接入源码

| 原拒绝或缺口 | 当前原值/说明 | 公共处理 |
| --- | --- | --- |
| 51506/51511 `invalid-current-skill-action` | 原4空、target1/shape0、element1、四项直接伤害系数为零，原63存在自身根 | 增加“无动作自身效果”能力分类，保留原element1；公共时序只安排一次即时根，发送S40994和公共S3857冷却，不伪造action0或借别的技能动作。根的动作/周期由效果图继续负责 |
| 狂斩追加51514误落入paired-charge资格 | target4/shape0，伤害系数105/105，无原63效果根 | 1999只对无伤害且无root的定义进入成对标记资格；有伤害无root复用原有公共触发伤害/护盾/HP提案 |
| 旋风周期子图51107/51520不可编译 | 当前kind0、target0/shape0、radius5、有伤害系数；51107无root，51520另有原63根51585 | 仅内部GetTriggered接纳该类定义，1999按施法者位置筛选当前可攻击生物、保留准确incarnation及预备属性/HP，并逐目标执行原有root；公开玩家技能入口仍不授予kind0。周期次数与结束沿原root生命周期 |
| 52873/52874/52875关联52876被发生器拒绝 | 子定义target4/shape9、action=-1、半径2，有伤害；父compound分别`52876$2$0`、`52876$3$0`、`52876$4$0` | 接入现有LinkedSkill按命中位置产生圆形伤害的公共路径，继承准确注册公式，不新增职业ID分支 |
| 51541槽2 `2039(-20,-20)`被拒绝 | 说明分别降低造成治疗与被治疗，第二参数不是第二个造成治疗值 | 2039统一投影`core.healing-rate`与`core.received-healing-rate`；后者在公共周期/即时治疗结算中按受益者当前属性作用，保留独立过期回滚 |
| 亡灵51339槽2缺3201 | 当前3201 selector1，说明持续攻击施加者；同类113359/113360说明持续攻击源神 | 增加公共Taunt命令，随准确root instance拥有生效/移除/到期。共同效果提交后将source威胁抬至当前最大，AI优先最新有效source；source死亡、退场、换incarnation或根消失均失效。静态木桩没有AI仍可承载效果，不能因此拒绝整次伤害；selector0继续留诊断 |
| 亡灵51338/51340 `monster-target-mode0-unqualified`及只执行首项battle技能 | 当前target0/shape0、radius8、有自身动作及伤害；AI资料同时提供timed技能 | 仅拥有者召唤物接入自身中心圆技能，沿现有生物伤害/根/护盾/HP提交执行逐目标切片；同一cast缓存准确受益者与每目标结果。复用已有MonsterSkillSchedule消费timed队列，选择结果跨追近缓存，冷却内不反复取走队列 |

2202的技能键→组键投影及未知原值保留由同批双刀负责人补入共享工厂；52561原`52501;52052;52504;52506;52507;15`中的52052没有被猜改成52502。

## 已知边界

52876暂沿既有LinkedSkill的“最大命中中心数”候选语义。只命中一个主目标时生成一个中心，不把compound的2/3/4宣称为已验证的连续爆炸次数；其原47/48/49的调度语义尚无本次运行证据。新增shape9准入也不证明该专精的全部算法已经完成。

3201的威胁抬升、最新来源优先及结束后保留既有威胁属于本地候选策略。生命周期绑定准确效果实例，没有独立到期计时器。selector0未因selector1接入而默认处理。

召唤物自身范围切片通过已有每目标公共提交执行。队列、距离、死亡、控制、角色离场、换选择及两个召唤物竞争同一目标的行为需要统一协议场景进一步验证。完整六选三、两种死亡保护、队伍增益互斥与副武重置已有既有专项，不能用本批静态断言替代其现场结果。

## 验证与集成

新增`tests/Impact.Server.Tests/AxeScytheMechanismTests.cs`的`Run(resources)`，覆盖无动作自身根的原值保留、即时公共时序与S40994/S3857、伤害型无root1999、公开入口不授予kind0、51339的公共Taunt以及2039独立双桶。总集成首次执行捕获51520仍被拒绝：它与51107不同，另带原63根51585。本批已按真实差异修复area root和准确上下文恢复，保留该失败；随后`--axe-scythe-mechanism-repro`的上述原值/时序部分通过，总集成日志为`work/tmp/four-profession-axe-scythe-mechanism.log`。

随后新增`AxeScytheMechanismTests.Scene.cs`并接同一专项入口，增加真实场景AI的3201 refresh/到期/移除/旧incarnation退出、生产Self适配下51506/51511实际周期HP/51585/新生目标/结束，以及实际52503选择与出生后51338/51340自身范围与timed调度。初稿时该部分尚未执行，没有沿用原值专项的PASS；后续实际失败、追加最小故障授权、独立必要构建与最终结果见下节。本负责人未运行Live五服务测试，也未启停/部署服务。

总集成在保持当前运行版本不更新的条件下，再次通过原生协议重现51506被拒绝且没有伤害/HP变化：`work/logs/20261017/axe-dummy-105710/`，控制台`work/tmp/four-profession-baseline-axe.log`。该批owner已释放并清理、五服务Ready。它是更新前基线，不能用源码专项通过覆盖此实际失败；运行更新当时尚待用户答复。

限定22个涉及生产文件执行`server:reuse:check`通过，`semantic fields checked=False`，没有确认新的物理语义列。最初uv默认cache/Temp权限失败，改用过程级`UV_CACHE_DIR=work/cache/uv`、`TEMP/TMP=work/tmp`后成功；未更改全局环境。

本批还定位统一EffectCommandFactory测试初次失败：测试入口仍传旧资料库和旧index SHA，触发`ClientBiologyAttributeCatalog.IsCurrentSample`而拒绝Production adapter。已通知总集成改用ClientResourceIdentity规范路径和哈希；此问题与无动作自身分类无关。

## 追加纯场景失败与最小修复

总集成执行新增Scene后，原值/时序与3201真实AI的准确source、同实例refresh、更高普通威胁、到期、移除和替换lease均通过。随后51506遇到控制中断与到期断言失败，原日志`work/tmp/four-profession-axe-scythe-scene.log`保留。

首先补齐夹具遗漏的`CandidatePlayerSkillControlClassification.Resolve`，该资格在生产MapRuntime本就存在。独立复现仍显示`skill-interrupted-by-control-effect`：51506的自身根合法安装NoMagic，控制发布在同一原子cut内把正在完成的self技能误判为被外来控制打断。公共修复仅标记当前`PendingPlayerTargetSkill`对象，在这一个self效果提交中保留其正常完成；其余技能、其它施法者的控制及后续施法禁门照常生效，不按51506/51511添加例外。

到期失败的准确诊断为：虚拟时钟一次跳7秒后，目标仍持续扣血，根51506的ExpiresAt被现有周期时钟策略推进至10.42秒；没有clock fault。当前`CandidateCombatEffectClock`按剩余周期预算、实际dispatch时刻重新排队，既有`CombatEffectLifecycleTests.PeriodicClock`明确断言此延迟策略。本批未偷偷修改整个周期时钟。新增正常到期测试保持相同7秒时长，按真实100ms场景帧推进，仍严格要求根消失且停伤；严重迟到造成的生命周期延长单列为未验收边界，不用正常帧通过掩盖。

独立最小构建根为`work/build/axe-scythe-scene-repro/`，只构建测试工程必要引用并执行`--axe-scythe-mechanism-repro`。上述诊断日志另存`work/tmp/axe-scythe-scene-repro-failed-late-frame.log`。最小self-cut修复限定两生产文件reuse通过；后续完整场景结果另补。本批仍未启停、部署或运行Live。

最终独立增量构建0警告/0错误，`--axe-scythe-mechanism-repro`全部通过，构建日志`work/tmp/axe-scythe-scene-build.log`，执行日志`work/tmp/axe-scythe-scene-repro.log`。通过范围为：

- 3201真实AI准确来源、同实例刷新、更高普通威胁下保持强制目标、到期、移除与新lease不继承旧来源。
- 51506与51511经生产Self适配实际提交原根，周期命中两个近目标、排除远目标；51511在当前50778来源下保留逐目标51585。施法后新出生目标被公共周期参与者发现，根按正常100ms帧结束后不再扣血，没有自控制假中断或效果时钟故障。
- 实际52503与当前前三项选择经公共ZoneSceneDefinition出生38807/38808/38809，51339有实际切片，timed51338/51340各自的自身中心技能至少命中两个近目标；远目标HP保持不变。

专项过程中还严格发现并修正两项夹具问题，没有放宽生产资格：50778要求完整属性来源计划，原手造Core被拒绝，改由ClientStrengtheningAttributeCatalog.Rebuild产生当前完整AttributeBuildPlan；50秒虚拟召唤场景中的目标已合法死亡退休，改从同一准确Actor ID的Actors/RetiredBiology读取终态，保留真实死亡而不伪造目标仍在线。原失败分别留在`work/tmp/axe-scythe-scene-repro-failed-source-plan.log`和`work/tmp/axe-scythe-scene-repro-failed-retired-observation.log`。

上述PASS是纯场景公共机制结果，未经过Gateway加密TCP入包，不覆盖实际技能授予、组队包、人物模型动作、官服数值或更新后真实协议结果。严重迟到场景的周期预算延长边界仍按上节保留；此次没有修改既有全局时钟策略。

## 更新后旋风零伤害与完整转移链

更新后的原生协议证据`work/logs/20261017/axe-dummy-112656/receipts.json`和`frames.json`显示：51501..51505均有本体伤害，51506被接纳、51124及51506准确自身Buff出现，但没有51107结果，目标HP增量为0。Map日志`work/logs/20261017/services/map/0e2848c5044c4f13a5237d2ed5a02a26/stdout.log`在19:28:09发布根，19:28:12正常移除，不能解释为全局时钟停止。

根因是`MapRuntime.InitializeActorGameplay`原先只为四种带专用资源的职业登记`Runtime.ProfessionMask`；mask4等普通职业未登记，而纯场景夹具显式登记4，因此掩盖了生产差异。1999自身中心伤害以非零职业身份区分玩家执行器，实测旋风错误进入非玩家DamageOnce分支，并将继承目标留在自身；该角色开有GM无敌，因此没有可见自伤。修复为每个实际接纳的职业统一登记主/副职业身份，未添加职业白名单。新增`MapRuntimeProductionRetirementTests.Professions.cs`通过真实Map common admission、初始化、retirement逐个验证1/4/2048/131072的实际身份，未启停宿主或访问业务PG。

同次日志的`child120711 ... command-2001-consumer-unavailable`并未被忽略。当前C_Enchant40404/40459/111564分别明确将2001的1346/626/6389描述为HP上限平值；2002则是百分比。2001复用`basic.flat.hp`、普通层数、实例刷新、完整属性计划与到期HP封顶，保留签名整数及多余参数诊断。纯场景实际验证40404最大HP+1346、不治疗当前HP、同实例刷新不翻倍、到期回落并封顶。

接通2001后继续发现120712的1999(51515)被既有资格拒绝。51515当前target4/shape14、半径2、原48=10、原49=30，属于已有linked field支持的持续场类别。新增通用1999 ground-field世界动作：在同一效果提案中验证准确source/target与64场容量，提交后加入既有linked field列表；伤害、根、护盾、HP、表现、源lease退出及到期仍由原执行器负责。原48/49的周期/存活时长继续沿已有shape14显式本地候选，未知列不升级命名或官服确认。两类生产者共用Catalog的场参数与资源资格，避免各读一套字段。

新增场景按真实50778条件验证120711没有资格时被抑制，有资格后最大HP+1；真实post-hit事件产生120712并创建51515场，两个近目标受伤、远目标不受伤、下一周期继续伤害、3秒生命周期结束后停伤。编译0警告/0错误，以上场景及原有taunt/旋风/召唤均通过；日志仍为`work/tmp/axe-scythe-scene-build.log`和`work/tmp/axe-scythe-scene-repro.log`。最后追加的专精授予矩阵另发现50894/1823被误送属性解析，其原失败完整保留，交同批负责人按公共被动来源机制修复；该项闭合前不宣布整个新矩阵PASS。

限定本轮12个新增涉及的生产文件执行reuse通过，`semantic fields checked=False`。本负责人未运行原生协议或部署；更新后旋风、完整事件链与持续场的协议验收仍由总集成运行。

## 16条斧与19条镰刀定义的合法来源

下表描述当前Catalog和资源来源；“可施放”仍要求真实已授予的注册值、装备与各项控制/资源门，不能把所有定义逐条直接发包当正例。专精等级段来自当前C_WeaponExpert上界29/59/89，候选选择器与现有Catalog一致；角色须先打开专精并选择对应支路。源未选择、低于对应等级或已被替换撤销时仍应拒绝。

| 职业/分类 | 定义 | 当前合法来源与测试方式 |
| --- | --- | --- |
| 斧基础8条 | 51501狂斩、51502横扫斩、51503翔空斩、51504回影飞斧、51505焰叱斩、51506旋风斩、51507震地波、51508大地之力 | 主职业等级1/1/4/8/13/18/24/30；正常技能注册后直接施放。51507是mode0伤害，不按自身Buff验收 |
| 斧专精直接授予2条 | 51509怒爆连斩、51510狂力重斩 | 支路1源50768从专精1级授予51509；支路0源50775从1级授予51510；kind18也须真实授予 |
| 斧专精替换4条 | 52873、52874、52875焰叱斩；51511旋风斩 | 支路0源50769/50770/50771在1..29/30..59/60..89分别替换51505为52873/52874/52875。支路1源50781在60..89替换51506为51511；源50778提供强化旋风条件 |
| 斧内部2条 | 51514狂斩、51515狂野风暴 | 51547的1999触发51514；120711事件→120712的1999触发51515。没有直接授予来源，应测试父技能/事件，直接请求保持NotRegistered |
| 镰刀基础9条 | 52501魔魂弹、52502黑火袭、52503亡灵契约、52504极冰地狱、52505邪骨盾、52506魔狱蝙蝠、52507凶灵降世、52508狂魔之力、52509亡灵攻击 | 主职业等级1/1/4/8/13/18/24/30/4；52503还须完成六选三，52509是当前合法基础命令，不因没有本体系数误判为普通伤害技能 |
| 镰刀专精直接授予2条 | 52510怨魂侵袭、52511嗜血咒法 | 支路0的50894从专精1级授予52510；支路1的50901从1级授予52511。两源的1823(52503,52512,51336)是实际生命周期命令，不能当属性忽略；本轮已追加最小复现并修复跟踪 |
| 镰刀冒险路替换1条 | 52512亡灵契约 | 冒险路当前50727以2304将52503替换为52512；须购买合法连接的节点并由注册出口替换，不能用专精/等级伪造授予 |
| 镰刀专精替换4条 | 52845、52846、52847凶灵降世；52513邪骨盾 | 支路0源50895/50896/50897在1..29/30..59/60..89替换52507为52845/52846/52847；支路1源50904在60..89替换52505为52513 |
| 镰刀内部3条 | 52848、52849、52850黑暗地带 | 分别只由52845/52846/52847的原53 compound链接触发；不作为独立直接施法正例 |

上述16+19条均找到当前基础、专精、冒险路或显式父链来源，没有把其中某条因缺直接授予而编造来源。源不存在/未选择情况下仍保留拒绝；内部技能在缺父链时拒绝。axe支路0/1的1/30/60/89实际`ClientWeaponExpertEffectCatalog.Project`已输出上述授予/替换；scythe矩阵首先在50894/1823精确失败，修复后的实际投影结果另补，不能仅凭表静态来源声称运行已授予。

51212→51201资格拒绝另作范围审计：51201当前冰属性、原61=100，现有未映射AttrPlus门保留；未为了消除其它测试错误把该列设零。已知当前生产来源51211→7001→51212，只在birth effect51211的biology group38001下出现；该组的直接召唤根51904、52823..52825属weaponMask16。当前四职业主动定义及本批实际父链没有该依赖，51212不是本轮四职业已见故障的修复前置。该结论不覆盖所有装备/事件可能授予的全资源组合。

测试时窗继续保留8.5秒完整观察旋风根/移除、DOT和短场；同技能或原75共享组重发前复用`WaitNativeProbeCooldown`，首次观察不再等待整个长CD。Axe strict对mode0和mode4的直接伤害都要求准确本技能结果与目标HP，不能只看Start；场景纯测试和协议验收范围仍分别记录。

旋风1999的既有公共HP出口是`S45144`，其Field40保留51107/51520，不能把该执行器误当作主动技能S8941。Axe strict已改为必须存在本人source、准确目标、准确Field40、HP属性及负delta的S45144，并要求总HP下降；receipt另存`EffectResults`。此更正未放宽到宠物或任意效果伤害，原51506的HP=0仍是生产缺陷，不能用通道纠正解释掉。

1823公共被动来源修复集成后，使用同一独立构建根再次构建0警告/0错误并执行同一`--axe-scythe-mechanism-repro`，全部通过。新增严格矩阵实际覆盖mask4/2048、两支路、专精等级1/29/30/59/60/89，逐项断言准确grants/swaps；结果与上表一致。基础等级85投影分别为斧51501..51508、镰52501..52509（另有共同技能），未把内部定义加入注册。2001/51515还通过源退出后替换lease不能继承旧场；旋风纯场景另经公共包编码断言S45144的准确周期ID与目标。最终日志`work/tmp/axe-scythe-scene-repro.log`，初始50894/1823失败保留在`work/tmp/axe-scythe-scene-repro-failed-scythe-expert1823.log`。

## 自动出手事件、专精完整来源与子场强验

总集成已报告更新后51506原生STRICT通过，证据`work/logs/20261017/axe-dummy-115427/`：准确本人/木桩的S45144、Field40=51107与HP变化-123589。该结果只覆盖当次基础旋风；不能据此替代51511的完整专精链。

当前50778说明明确指出旋风攻击周围目标时产生狂野风暴。120711当前EventKind=2、事件槽2为1082(100,120712,30)，同类42620的当前说明也将EventKind2描述为攻击触发；它不是受击事件3。120712随后1999(51515)，因此无需、也不应在旋风NoMagic/NoAttack窗中强塞普通攻击。完整当前来源还要求51124的50370主武器中心条件、120711的50778条件与真实50781替换51506→51511。

实际公共缺口为玩家1999已通过计算器、护盾/死亡保护和HP提交，却未将该命中送入既有`attackMacroHits`队列。修复给准备好的HP动作冻结原技/实际内部技能、公式引用、准确双方incarnation、命中结果及出手派生层级；只在真实HP提交后入队。派生事件的层级随timed实例、End与shape14场保留，场伤害只抑制再次生成出手派生，接收方受击事件、反射、受击消耗及护盾原链继续执行。原53主动技能链接仍保持正常depth0契约，没有按515xx添加例外。

带真实50370+50778+50781、level85与当前10002主武器的新增场景首先准确报`effect50781: source-spell-modifier-consumer-unavailable`。50781前三槽已由被动属性生产者消费，第四槽2304已合法产生注册替换；1999完整来源资格却再次拒绝后者。现在Expert与AdventureRoad共用`ClientPassiveSkillGrants.AccumulateProjected`，仅在原授予解析器成功后将准确SourceSlot/MacroKind登记到既有effect.marker贡献。资格检查需真实不可变Passive帧中的该槽证明，并再次验证当前技能引用；没有属性帧、普通marker-only或活动Buff携2301/2304仍拒绝。不会执行或重放该授予命令。

随后完整周期偶发报`effect120711: source-basic-attribute-snapshot-unavailable`。同刻待dispatch实例按GUID排序，Runtime尚含120711，但属性预览已按当前绝对时间过滤其贡献，造成状态/属性不一致。既有clock明确先执行最终periodic、后Cleanup；修复只让显式staged实例的事务Preview保留贡献直到该图移除它，提交后的贡献和普通Read仍按原ExpiresAt处理。确定性对照将40404的deadline设为预览当前时刻：图内实例仍提供HP+1346，明确空图则没有该贡献；没有更改全局迟到时钟候选。

原生测试也补强：镰刀52845/52846/52847按当前原53保留52848/52849/52850链接，STRICT要求准确本人、准确木桩、准确子技能S8941的正伤与至少两个tick以及对应子根，不把宠物HP或S45144当替代。斧51511要求准确51520及目标51585；真实50370+50778来源存在时，还要求自动120712/51515目标根和本人准确51515多tick。Scythe重试复用公共原生Miss解析器，逐attempt准确本体全Miss且accepted/noStart0/noFailure/no真实取消才重发；保存边界与原帧。同技能/共享组等待统一CD，观察仍保留9秒、召唤21秒。

这一批生产修改限定18个文件执行reuse通过，`semantic fields checked=False`；未增加物理列语义确认。新自动链最小场景与最终构建结果以本节后续执行记录为准，未用部署或TCP现象替代纯场景结果。本负责人没有运行原生Live或部署。

最终独立Tests必要增量构建0警告/0错误，`--axe-scythe-mechanism-repro`完整通过，日志`work/tmp/axe-scythe-scene-build.log`、`work/tmp/axe-scythe-scene-repro.log`。自动链实际提交20个51520伤害结果、12个51515子场切片，峰值2个风暴场，准确原技51511/公式85/depth1、完整到期停止均通过。普通51501对照保持depth0出手并生成depth1场；在其普通切片已全部结束后才首次安装当前35463受击源，后续只有depth1场仍成功激活盾，100点伤害实际扣65且消耗一次护盾，保留其原始60秒事件冷却。真实Passive授予/替换的正例、marker-only/缺帧/活动Buff负例以及deadline恰等于当前时刻的staged对照均通过。失败摘录保留`work/tmp/axe-scythe-automatic-storm-failure-excerpts-20261017.log`（明确为摘录），未重写为成功；Scythe原生子场强验尚由总集成后续运行。

考虑先前同刻GUID顺序曾导致偶发失败，复用这次相同已构建程序集再执行一次相同专项，exit0，自动链计数仍为20/12/2，完整专项再次通过；日志`work/tmp/axe-scythe-scene-repro-repeat.log`。没有为此次复跑重复构建或扩大检查范围。

## Road50727合法来源、公共事件与支付恢复收口

本批起因是原生角色2931在施法前学习Road节点65失败：`adventure-road-node-effects-unavailable/65/effect50727:slot0:macro0:adventure-road-event-program-unavailable`。原件为`work/tmp/four-profession-final-20261017-130011-scythe-1-60.log`、`work/logs/20261017/scythe-dummy-130331/`；角色已由总集成释放。此失败发生在真实授予前，不能将原生52512列为正例。本批未运行原生、未部署或启停服务。

当前C_Enchant原值：50727事件槽1/2为6024(0,0,0,0,0,30)与7004(100,8,1,80,50730,1)，EventKind3、概率100、事件持续/周期均1；普通槽3为2304(52503,52512,0,0,0,0)。50730为3024(-50,-50)及7004(mode7,50731,1)，原38=1；50731为3024(10,10)，原38=1、flags1052672，包含既有MultipleSources位。说明称主人低于30%并受击时，亡灵损失50%HP，按触发时亡灵数量每只恢复主人10%HP。3024沿既有最大HP百分比量纲扩展同号负值；严格小于、按最大HP扣费/恢复、短wrapper首跳时序与致死支付后仍保留本次恢复均为显式本地服务端候选，未声明当前官服算法或原生时序已确认。

公共事件编译现在单独完整检查事件phase及所有后代，普通2304仍由原注册投影严格消费；不因整行混合两类消费者而拒绝。事件、grant及swap贡献共用来源marker聚合规则，槽号/宏种类证明分别保留。Road完整节点成功后输出真实事件，Strengthening将其收入不可变BuildPlan；Expert同样输出真实事件。旧Runtime确实已经扫描PassiveMarkers中的EventProgram，故缺BuildPlan.Events不等于旧代码绝不会触发。为避免新旧双投递，准确plan已接管的被动事件只交场景公共事件队列，Runtime仍执行其其它攻击宏和真实Buff实例事件；源撤销同步清除此归属。受击队列补冻结的提交后HP，后续技能上下文仍按原入口丰富，保持原派生层级、受击与护盾链。

6024 P6接受0..100的整数百分比，使用ulong交叉相乘，0HP与失效incarnation不匹配；未知selector、其它未映射控件及越界百分比继续诊断。mode8只取准确owner的存活召唤宠物；mode7以受影响宠物的准确incarnation为发射者回到其真实主人，使50731多来源不会合并成一次。负3024仍走公共计算器、护盾/死亡保护、HP准备和提交，实际伤害取当时HP夹取，不禁止正常宠物死亡。

专项进一步发现：仅将mode7子根装入同Work仍不足以保证HP原子性，50730/50731会分别等待不同owner时钟。最终公共本地规则限定为非持久/非恢复、Kind1、正持续期不长于一周期、纯3024最大HP、无属性/控制/End等额外行为、Once为空或只有mode7的短wrapper：初次接纳执行唯一HP首跳，时钟只负责到期；父成本动作先发射，关系子恢复同一提案执行。长时持续与Kind2 DOT保留原周期。相同3024在period0的Kind1定义走普通Once，仍检查符号、范围和全部额外参数；本批实际链使用原38=1。mode7新增接纳要求准确双方和主人仍活；Cleanup/End沿旧延后路径，未增加后续死来源豁免。

真实三宠出生还暴露两种不同问题：SceneFixture原先未传当前移动基线，51317失败是夹具遗漏，已只补公共RegisterPlayer参数；51319事件头flags=1048576被旧mask错误排除，是已有MultipleSources能力遗漏，按整类放行该已实现位，未知位继续拒绝。场景保留所有fault严格检查，没有过滤这些真实子链。满血准备使用当前45324的100%最大HP恢复，经原资源/Runtime/HP入口提交，未直接赋宠物HP或改最大值。真实出生51318会提高主人HP，测试先以当前属性投影寻找可精确表达30%的等级，再要求实际宠物出生后的HP上限与预测一致。

最终隔离构建`work/build/axe-scythe-scene-repro/`，0警告/0错误；`HXSY_AXE_SCYTHE_ROAD_ONLY=1`配合`--axe-scythe-mechanism-repro`实际exit0。构建/运行日志分别为`work/tmp/scythe-road-event-build.log`、`work/tmp/scythe-road-event-repro.log`。通过边界：

- 四职业×两支路×专精1/30/60共24组，使用当前真实主武器和完整Strengthening.Rebuild，准确grants、直接event在BuildPlan恰一次与撤销通过；其中斧左60实际直接事件51521/51522/51523/51524，因此该分支的新路由仍需总集成后续原生单项确认。
- 合法Road连接路径40→39→38→47→56→65，通过RequireLearnable、真实重建及GameWeaponExpertBusiness.PrepareSkills，验证52503撤回/52512授予与反向恢复。为精确整数边界选用level90，基础最大HP33533，真实宠物HP光环后34930。
- 受击后HP10480及恰等于10479（30%）时均不扣宠HP、不回血；10478时满宠成本分别304118/322275/290501，主人准确50731各回血3493；同行另一主人三宠保持原HP。
- 自然残血三宠各181563，最大HP高于其当前HP；成本夹取各181563，三宠正常死亡，但本次主人仍各恢复3493。反转玩家注册及召唤出生顺序，满宠和致死两种情况结果相同。
- 源撤销后主人低至1HP仍不触发；每组额外推进1.5秒均无再次扣费或回血，严格无场景fault。0HP、旧incarnation、uint.MaxValue乘积以及未知selector/控件/百分比checker均通过。
- 直接提案证据严格要求WorldActions恰为50730(owner→pet)成本、50731(pet→owner)恢复，不能只存在两个新时钟或AreaChild。提交前双方HP不变；一次公共commit发布相同At=0.6s的成本181563及恢复3493，宠物死亡、主人HP从1到3494。后子定义缺失无部分提交；另行准备的死宠payload与主人离场后旧lease均拒绝。

失败原件另存`scythe-road-event-failed-marker.log`、`-failed-missing-source.log`、`-failed-pet-support.log`、`-failed-observation.log`、`-failed-unsettled-pet.log`、`-failed-fixture-aura-hp.log`、`-failed-lethal-pet-recovery.log`，均位于`work/tmp/`。早期单次PASS不证明原子性，不替代上述最终精确提案与顺序反置结果。

本批修改生产文件18个，均在`src/server/Shared/Impact.Gameplay.Core/`：

- Domain：CandidateCombatEffectProgram.cs、CandidateCombatEffectRuntime.cs、CandidateCombatEffectRuntime.Profession.cs、CandidateCombatEffectRuntime.AttackMacros.cs、SharedSceneScriptActions.cs、SharedSceneSpellParticipants.cs、SharedScenePeriodicHealth.cs、SharedSceneEquipmentEffects.cs。
- Persistence/ClientData：ClientEffectScriptHandlers.cs、CurrentSkillEffectCatalog.cs、ClientEffectPeriodicGroupHandlers.cs、ClientEffectCommandFactory.Extended.cs、ClientEquipmentEventCatalog.cs、ClientAdventureRoadEffectCatalog.cs、ClientWeaponExpertEffectCatalog.cs、ClientPassiveSkillGrants.cs、ClientPassiveSourceMarkers.cs（新增）、ClientStrengtheningAttributeCatalog.cs。

专项文件为`AxeScytheMechanismTests.ScytheRoad.cs`（新增，来源测试由同批Whip负责人初稿后交接）、主Run及SceneFixture；未改Program或Taskfile。上述18个生产文件限定`server:reuse:check -- --files ...`实际PASS、semantic fields checked=False，日志`work/tmp/scythe-road-event-reuse.log`；无物理字段语义重命名。生产和测试源码均冻结交总集成；52512及斧左60新事件路由的加密TCP协议结果另由总集成记录。
