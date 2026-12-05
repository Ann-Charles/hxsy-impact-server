# 双刀选择器修复与四职业测试接线

2026-10-17，按用户“四职业同队、47941、原生协议战斗并逐项修复”的专项安排。本文记录双刀及公共2202/2217源码、测试和证据边界，末节已只读核对根负责人部署后的原生结果：51801–51806有效前缀与51807–51811 exit0补跑共同覆盖十一项，保留中间失败。本专项作者未启停、复制或更新服务、未执行live入口，未修改规范SQLite或进行IDA/V15研究。

## 当前资料与本地候选

只读规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。本批重新查询source_tables/source_layouts/field_dictionary及原始client_key记录；库内登记C_Enchant SHA256为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，C_Spell为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。这些是本次读取的登记身份，本批未重新散列所有payload。游戏与索引身份在测试中继续由ClientResourceIdentity/ClientResourceCatalog核对。

原75的`spell_group_key_raw`布局/既有证据保留，宏参数与未知C字段未更名或升级为confirmed。下列是按当前原值、同组关系及说明采用的服务端候选，不是准确S表或官服算法确认。

| 来源 | 当前原值 | 公共策略与限制 |
| --- | --- | --- |
| 51185槽3、120515槽2，2217 | `51807,51810,51811,51813,51812,2` | 现有组键优先；否则用唯一当前技能的原75解析。51813真实存在，原75=51807，因此归入51807；不再把整槽和optional child拒绝。 |
| 51847槽3，2217 | 同一选择向量，P6=1 | 使用同一公共解析；不做技能ID白名单。 |
| 2217同槽别名碰撞 | 原51807及51813同时列出 | 不把适用同一组的两个不同原键加成重复计数；每组采用其原键最大显式重复次数。相同原键真实列两次仍按两次累计。 |
| 52561槽2/3，2202 | `52501,52052,52504,52506,52507,15`及`52510,0,0,0,0,15` | 保留全部合法ushort原键。52052当前既无C_Spell行也无原75组消费者，保持其原键为当前不可匹配候选；不猜成52502，不阻断其余真实组。Program.MacroDiagnostics保留`candidate-raw-spell-group-keys-without-current-consumer/52052`及原参数/效果/槽。 |

2217没有当前组、也不能由唯一当前技能取得有效原75的选择器仍整槽拒绝，不发布合法前半段。2202原键保留策略限定该宏，不扩大其它宏的未知键处理。2202运行属性投影和装备/专精/冒险之路/时装仍走同一PlayerAttributeMacroFactory；2217解析已接这些来源与Buff解码。原始参数没有写回静态资料。

51541本次当前定义实际为2034与2039(-20,-20)，不属于2202；其受治疗分桶由斧/镰刀负责人补公共消费者并单独登记。

## 定向用例

`DualBladePublicChainTests.Run()`无参入口读取当前ClientResourceIdentity，可由总测试器独立登记，不需要经过EffectCommandFactory所有前置组。已有Run(resources)继续复用。新增断言覆盖三项真实2217子定义编译、51813当前技能/组解析、别名合并、原始重复保留、未知2217整槽拒绝、52561原值保留/诊断/六组投影，并明确不得创造52502。

`FiveServiceLiveProtocolTests.DualBladeWireProbe()`仍由显式`--live-dual-blade-dummy`调用，选择子集仍用`HXSY_DUAL_BLADE_PROBE_SKILLS`。它沿真实账号/角色/当前starter武器/level60、C64683专精选择、出生可见/移动、原生目标/技能协议，现增加：

- 当前合法授予的51801–51811正例必须收到接纳；有攻击系数的技能仅在准确本体技能真实Miss、已接纳且无失败/取消时最多三次遵守实际CD取得正主技能伤害及准确目标权威负HP变化。S53742与携带HP变化的S45144共同统计，保留所有原始结果；空结果或取消立即失败。
- 两专精先验证未授予拒绝，实际选择分支并收到S57191/key1049及完整原生登记视图中的正值后正例，再选择另一真实分支并验证原技能被撤销拒绝；复用初始化/12字节S41655/S61419/S49406/learned-set的共同视图，不依赖一条特定增量帧。不离线伪造技能登记。
- 蝶舞刃必须先经真实十字斩取得本角色51850，再降低HP施放，验证正HP变化及51813追加回执；本体S8941与准确子技S45144分通道保留。原生本轮子技为正命中，强制child Miss及其零值原生编码见独立纯场景控制。
- 血影绝杀必须经已选分支的真实斩切命中取得120521，再验证120523暴伤Buff发布及51814追加回执。
- 散华雪遵守六秒CD复打，最多四次补层尝试验证120538封技发布；未把发布等同于敌方实际施法被拒绝。
- 每收包窗口记录目标及自身权威HP增量；清理仍只操作准确出生Actor，并等待真实owner释放后清理fixture。

以上断言的实际通过范围见末节；四人同队共享目标、重连/队伍生命周期由四职业总报告登记。协议回执与图形客户端动画、位移、图标/飘字像素属于不同验证层级。

## 本批检查

八个生产修改文件的`server:reuse:check --files`已PASS，未确认新静态语义，无数据库迁移。增量编译和集中执行由总负责人统一进行；本批没有另行构建测试项目或扩大回归。

为使相关既有定向组能读取当前规范库，UnifiedModifierDamageTests资源入口同时改为ClientResourceIdentity，移除旧路径配新索引hash造成的身份不一致；公式未改，末尾过时2034断言的定向适配见下。

## 定向执行暴露的旧夹具前提

总负责人首次独立执行`--dual-blade-mechanism-repro`在LinkedMovementAndGas的ApplyMovement遇到`world-effect-scene-owner-unavailable`。旧夹具直接创建运行时/注册owner，从未提交到真实SharedScene；位移的公共世界能力门正确地拒绝无scene运行时，并非2217本身新增的失败。补真实scene绑定后，再次执行在预期51850处遇到KeyNotFound：旧synthetic marker只提供type211，最终51850仍要求exact50368，fixture没有真实主武被动来源。两次失败均是未运行旧夹具漏掉生产能力前提，不将其写为通过。

夹具现改为真实SharedScene、两个准确lease、当前职业profile及合成开放碰撞图，通过公共TryEnsureCombatEffectOwners绑定；真实ClientAdventureRoadEffectCatalog中心完整投影→qualified frame→UpdatePassiveMarkers提供50368来源，50368当前type211同时满足上游type门，删除synthetic marker。保留原“位移与产气同提案且未提前发布”断言，再增加scene最终共同提交后位移和气息同时落地；缺失气息仍明确失败。没有放宽生产世界能力门或跳过真实50368条件。

后续复测曾在“真实50368来源”复合断言失败，日志`work/tmp/four-profession-dual-blade-final.log`保留。50368当前有2043/2086/2114/2210多项非零贡献；实际遗漏是class1/level40初始profile没有合格成长基线，FromProfile不能生成qualified core，UpdatePassiveMarkers按能力门清掉谓词。最终改用当前ClientStrengtheningAttributeCatalog.Rebuild生成level40正常成长候选/完整AttributeBuildPlan，scene与frame共用该profile；CenterGrantSources同类夹具一起修复。总负责人随后独立执行`--dual-blade-mechanism-repro`已PASS，日志`work/tmp/four-profession-dual-blade-qualified.log`。该结果仅为只读当前数据与内存场景机制验证，不代表live/部署或图形客户端通过；首次世界owner与51850失败记录仍保留。

相关shared modifier定向组在三个来源的skill198/other-element150/other-group132/periodic-150已执行后，被末尾旧2034未资格化断言挡住。现有生产与PlayerConditionalAttributeFamilyTests已把mask8接入周期附加攻击基值，原“必须仍有Diagnostic”的断言失效。末尾定向适配为完整投影、无旧诊断、普通伤害基值1000不变、周期附加攻击基值1000→900、最终DOT基值1000不变；本批未改2034生产算法，也未进行旧参考新研究。以上修复后结果仍由总负责人统一编译执行登记。

## 51807真实触发来源资格与探针修复

总负责人live失败证据保留于`work/logs/20261017/dual-blade-matrix-113758/`：51807三个已接纳cast均被Map中止，原因为`triggered-spell-source-modifiers-unqualified`，S63186/reason0已到；第一次、第二次气息51850仍未过期，所以不能归因准备超时。原观察器没有禁止无Miss/有取消重试，现明确取消立即失败，只有准确本体Miss且无失败/取消才允许守CD补一次合法尝试。气息准备改为实时自身Buff视图，CD等待后与实际HP=1准备栅栏前后均要求51850仍有效。

1999公共命令现保留`SourceQualificationDiagnostic`，失败带具体child和原Catalog reason。离线最小复现得到`skill51813: effect50368: source-basic-attribute-snapshot-unavailable`；消除只认Buff的来源限制后又显示`effect50368: source-spell-modifier-consumer-unavailable`。根因是PredicateState包含真实50368被动marker，而旧资格把该完整被动当成实时Buff重编；当前50368的2114技能等级和2210根替换由属性工厂完整消费，实时Buff命令Catalog没有这些宏。

公共资格现仅对`CanCalculateCombat`不可变帧中真实Passive贡献的`EffectId + SourceSlot + MacroKind`逐槽证明已消费属性，资格投影移除这些槽，余宏继续原公共命令编译/资格。只有marker、缺帧或没有同槽同kind贡献不能证明消费；1823等生命周期命令不会因marker被跳过。已注册父技能的参考等级继续传给子链，不重放被动或额外重复加等级。

`DualBladeButterflyReproTests`加入既有`--dual-blade-mechanism-repro`，使用当前level60/class1/中心40完整属性计划、当前starter武器与真实47941场景，先真实51802授予51850，再公共HP入口降至1，真实51807须同时有本体准确伤害、caster恢复、准确51813权威HP动作及气息消耗；另验证缺帧/marker-only不能冒充完整被动来源。最终独立编译0警告0错误，日志`work/tmp/dual-butterfly-final-build.log`；整个双刀pure与新闭环均PASS，日志`work/tmp/dual-butterfly-final.log`。修改8个生产文件`server:reuse:check --files`通过，未修改静态库。修复后的live与部署由总负责人继续执行，不将离线通过扩大为live通过。

专精51810另有独立测试误报：`dual-blade-grants-114200/lifecycle-2888-51810.json`实际S41655为12字节，S61419也已有51810正值63；旧14字节判断错误。当前SelectDualBladeExpert复用完整原生授予视图，保留所有登记原帧及选择回执；SkillCast.Start本身仍为14字节，不混淆两个协议。

## 十一技能的最终原生覆盖

根负责人完整批次`work/tmp/four-profession-final-20261017-123735-dual-all.log`中，2907–2912的51801–51806逐项通过；该run随后在2913/51807真实取消，仍保留整run失败，未改写为通过。原因与公共1999修复、纯强制Miss/致死控制、后续部署证据见[子root处理报告](dual-blade-child-root-miss-20261017.md)。

修复部署后仅补51807–51811：`work/tmp/four-profession-final-20261017-125618-dual-tail.log`、driver`four-profession-child-miss-dual-tail-driver.log`，结果JSON明确exit0。2919–2923及准确木桩全部释放清理，5账号/5角色；没有为该修复重复51801–51806有效前缀。以下数值是对应当前角色/窗口的实际回执，不作为资料常量或算法基准。

| 技能 | 当前原生证据 |
| --- | --- |
| 51801 | 2907本体18415，目标HP-18415；51801/120508目标根。 |
| 51802 | 2908本体17593，目标HP-29897另含51354周期；自身51850/120509、目标51354准确发布。 |
| 51803 | 2909本体16579，守CD第二次本体18031并发布120538；未据此宣称敌方施法拒绝。 |
| 51804 | 2910接纳、无取消，自身51127/51804/120512，辅助无伤害符合定义。 |
| 51805 | 2911先51804准备，再六段本体18758与目标HP-18758。 |
| 51806 | 2912先51804准备，本体44091，51355三次1365，合计HP-48186；准确有效根51355。 |
| 51807 | 2919实时51850与HP1屏障后，本体20050、自身恢复1490及S219同值、51813准确S45144-13124；无取消，51850真实移除。窗口旧51354共12304另计。 |
| 51808 | 2920接纳、无取消，准确自身有效根51853。 |
| 51809 | 2921接纳、无取消，自身51809/51262。 |
| 51810 | 2922原生branch0正值63登记；真实51801生成120521后，本体62655与子51814的37155合计HP-99810，自身120523发布。 |
| 51811 | 2923原生branch1正值60登记；六段本体18798与目标HP-18798一致，准确目标51811根。 |

51810/51811另分别通过选择前未授予拒绝，以及选择另一真实分支后的撤销来源拒绝；负例无动作、伤害或HP变化。完整12字节S41655、S61419/已学视图与S57191/key1049回执见最新`grant-51810.json`、`grant-51811.json`和各角色lifecycle；准确原文件仍在默认`work/tmp/five-service-concentrated-tests-20261015/`，聚合wire随最新批次更新，旧失败以独立原帧/控制台保留。

当前十一项覆盖是两个批次有效部分的组合，不是单个十一项整run exit0。原生正命中通过不替代强制child Miss/致死的纯场景边界；全部复杂概率/数值、同角色所有组合及真实客户端画面仍单独待验。
