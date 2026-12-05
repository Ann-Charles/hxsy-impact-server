# 御神鞭协议观测与合法授予准备修正（2026-10-17）

本批是四职业组队协议测试中的御神鞭准备、观测与公共血能退款修正。总负责人已完成基础技能、普通/豪饮2–5魂、两专精当前1/30/60档位、血能突破道路五变种，以及自体2215附加121034准确新增/End清理的定向原生协议验证；下文逐轮原失败保留，最终有效范围见“本轮最终原生范围”。专项作者未启停、部署或自行运行live；源码、离线机制、实际协议结果与图形客户端验收分别记录。整批协作结果见[四职业集中验证](../../validation/four-profession-party-protocol-20261017.md)，此前原始失败及回包见[47941测试记录](../../validation/whip-native-47941-20261017.md)。

## 本轮最终原生范围

本节直接核对对应`setup.json`、`expert-native-registrations.json`、`receipts.json`及控制台释放/清理原件，职业均为131072、85级、武器23621、47941单木桩。基础52551–52559的有效原件分布于下述完整行及先前分段记录；辅助以准确当前来源Buff验收，不能把同窗口迟到的地带伤害当作辅助技能本体伤害。

| 正常专精来源 | 真实原件（`work/logs/20261017/`） | 本次有效范围 |
| --- | --- | --- |
| 左1 | `whip-native-130443/`，角色2932 | 12个逻辑请求：10接纳、2明确拒绝；52560首尝试本体及必需52563正伤/HP通过，当前替换52981本体及关联52984通过 |
| 左60 | `whip-native-130609/`，角色2933 | 12个逻辑请求：10接纳、2明确拒绝；52992首尝试本体及必需52999正伤/HP通过，当前替换52983本体及关联52986通过 |
| 左30唯一变种 | `whip-native-131035/`，角色2936 | 最小三请求：52982接纳、血0→2，准确本体六结果合37405、关联52985五结果合32614，目标HP合计减少70019；52981/52983均明确拒绝，血2→2、零动作/伤害/消费 |
| 右1 | `whip-native-123525/`合法前缀与`whip-native-124504/`尾部 | 原生授予52561后，同目标52552/52557品牌与终招本体、52993/52994均通过；前一整轮因追加52559缺耗材失败。修正通用备料后最小52558→52559尾部严格通过，保持4秒观察，原失败不回填为整轮成功 |
| 右30 | `whip-native-130732/`，角色2934 | 13个逻辑请求：10接纳、3明确拒绝；终招52884首尝试准确本体、必需52995/52996与HP通过；其余实际登记基础技能及互斥未授予负例通过 |
| 右60 | `whip-native-130900/`，角色2935 | 13个逻辑请求：10接纳、3明确拒绝；终招52885首尝试本体62280+62281、S45144子52997为145876、52998为204294，合计与目标HP减少474731一致；其余实际登记基础技能及互斥未授予负例通过 |

四个完整行的必需子结果均在终招首尝试命中，未借先前尝试拼齐；右30/60的`ChildEvidencePolicy.SinglePreparationOnly=true`，分别保留真实状态条件和移除根诊断。基础攻击出现准确本体Miss后的有限守CD重试保留原帧，这不把消费型终招升级为可单独重放。左30只补唯一未覆盖变种，不冒称该角色重新跑过全部基础招。释放清理原件为`work/tmp/four-profession-whip-remaining-experts-driver.log`、`four-profession-whip-left30-unique-driver.log`及`four-profession-whip-cost-tail.log`；上述fixture均`released=True`，各准确清理1账号/1角色。右1首次前缀及旧整轮清理另见`four-profession-whip-right1-final-driver.log`。

### 血能突破正常授予五变种

当前C_AdventureRoad的position78整节点为50486与113920。先由既有公共`ClientAdventureRoadEffectCatalog.RequireLearnable/Project`只读调用确认路径40/41/42/51/60/69/78完整资格与五项2304替换；后续角色2937真实原生学习41/42/51/60/69/78并等待完整授予屏障，取得[原生登记向量](../../../../work/logs/20261017/whip-native-132156/road-native-registrations.json)。52987/52988/52989/52990/52991替换52551/52552/52555/52556/52557，是购买来源后的永久登记，五变种当前required-form均0，不以先施放52554或临时Form8登记为前置。

`whip-native-132156/`的[十请求回执](../../../../work/logs/20261017/whip-native-132156/receipts.json)记录五个首尝试正例：每项均接纳、单动作、准确本人/技能/木桩的本体正伤及负HP，血能依次0→1→2→3→4→6，零失败/取消；52989保持仅起手一次并有一次reason10正常收尾，首段准确Miss保留，后续21个本体正伤不被误判为整招失败。五个旧键随后均收到明确拒绝，零本技动作/本体结果，血能各为6→6。旧52551观测窗仍有此前121006的S45144持续伤害，目标HP减少6064；该旧DOT不能算作52551本体成功，也不能把这一窗口写成“没有任何HP变化”。其余四个撤旧键负例窗口HP为0。

[结构化驱动结果](../../../../work/tmp/four-profession-whip-road-energy-results.json)为exit0，`four-profession-whip-road-energy-driver.log`记录10请求、5接纳/5拒绝、`released=True`及准确前缀rg8d83738c3f18清理1账号/1角色。该最小补测只验证五变种及其撤旧键，未重复全部基础技能。旧`whip-native-104001/`已有五变种接纳/正HP及登记原件，继续保留其旧observer边界，不改称此前从未测过；本轮132156补的是当前严格本体/来源/失败取消与撤旧键断言。132156全窗Form8均为0；爆发分支的原132745缺失与修复后144214证据见下文，113920其它条件/到期与图形表现仍不由五变种正例推定通过。

### 爆发保持分支与自体2215缺口

[132745两请求原件](../../../../work/logs/20261017/whip-native-132745/receipts.json)确认角色2938真实学习50486整节点后，以5血施放52554，再在真实爆发内施放52989并跨自然耗尽。52554血5→3、Forms0→128，仅新增本人121018/121028；52989血3→0、Forms128→0，准确本体27条合332792、121040三条合91399、121061四条合109838，目标HP共减少534029。保持只有1动作、1次reason10，无失败/取消；121018/121028于52989窗口2863.4ms移除，End121103同刻新增并于3417.7ms移除，之后仍有准确本体。该最小原生分支exit0且真实释放清理，见[驱动结果](../../../../work/tmp/four-profession-whip-road-burst-keeping-results.json)。

该132745批两窗口及完整原帧均没有121034。当前50486准确slot1为`2215(52554,121034,-2)`，其说明与纯属性宏要求随真实爆发生效，故不能把132745当作该附加已验收。[自体2215公共修复](self-spell-hit-attribute-source-20261017.md)已补准确来源、同一提交和本次根最终存活资格；0/1血耗尽、切换关闭、同批清理、普通攻击不重放和活跃爆发等时钟对照均经定向机制通过，统一必要生产/测试构建0警告0错误、定向reuse及五服务更新已完成。原Added.Before误读及测试夹具遗漏Whip hook的失败另行保留，不能据最终通过改写这些时点。

修复后[144214原生回执](../../../../work/logs/20261017/whip-native-144214/receipts.json)确认角色2942的52554单动作、血5→3、Forms0→128，约1403ms本人121018/121028/121034全部新增且SourceKey449；两请求间自然周期扣至2血，52989实际血2→0、Forms128→0，不沿用132745的3→0。52989只有一动作、一次正常reason10，准确本体及两种子结果合452922与目标HP减少一致；三根于52989后约3004.60ms按同449移除，End121103于3004.62ms新增、3418.87ms到期移除。主请求均无Rejected/Failure/Cancellation，五次正常52987准备0→5也全部通过；[驱动结果](../../../../work/tmp/four-profession-final-self-native-fixed-results.json)exit0，真实owner释放且准确清理1账号/1角色。完整分项、原帧与[独立核对](../../../../work/tmp/four-profession-final-self-native-audit.json)见[自体修复验收](self-spell-hit-attribute-source-20261017.md#修复后原生新增与清理)；[模拟器冷却修复](../../validation/four-profession-native-cooldown-20261017.md)保留另一原批次的Cooldown拒绝与接收时钟更正。上述不改写既有121040/121061成功或把纯场景反例扩成全部原生组合，也不冒称图形或官服算法确认。

### 普通与豪饮2–5魂

普通与豪饮2–5魂均已取得严格原生结果，实际正HP与S219本人恢复一致，准确分支Buff保留于各行回执：

| 血魂档 | 普通52553：血能、恢复、原件目录后缀 | 原生豪饮53000：血能、恢复、原件目录后缀 |
| --- | --- | --- |
| 2 | 4→0，1542，`122205` | 4→2，2076，`125203` |
| 3 | 6→0，2313，`122256` | 6→3，3114，`125241` |
| 4 | 8→0，3084，`122336` | 8→4，4152，`125326` |
| 5 | 10→0，3856，`122422` | 10→0，5190，`125413` |

上述后缀均为`work/logs/20261017/whip-native-<后缀>/`。普通四行均明确拒绝未授予53000且无消费；豪饮经原生学习41/42/43/52/53实际撤销52553、授予53000，先对旧52553明确拒绝且保留初始血能，再施放当前53000。普通准确强化121095–121098、豪饮2–4魂121100–121102/121070–121072，以及5魂121074–121077/121073均有真实来源Buff。豪饮本次2–4魂观察到N退款，5魂观察到归零，不由单次结果推定全部概率分支已遍历。八个fixture均释放并准确清理，见`four-profession-whip-normal2-final-driver.log`、`normal345-final-driver.log`及`drinking-final-driver.log`。

消费图/S45144观察器已纳入`F:\AI\hxsy\work\build\four-profession-final-miss-wire\Impact.Server.Tests\bin\Debug\net8.0\Impact.Server.Tests.dll`，`work/tmp/four-profession-child-miss-test-build.log`为0警告0错误，`four-profession-whip-consumptive-observer.log`记录新增图遍历、准确Miss/零值/缺包区分与禁止跨准备拼证据checker全部通过，详见[观察器报告](../../validation/whip-native-miss-observer-20261017.md)。本次原生终招子技均为正命中，强制子Miss/致死和不拼证据属于离线机制/checker范围，不能改称本轮原生随机Miss已复现。图形客户端UI/特效、官服算法、同角色两分支切换、其它体型/PvP及未列出的概率/异常组合仍须各自证据。

## 当前源码与资料核对

开始时工作树已经含三项生产修复：宏2002注册到属性命令并投影至公共HP百分比通道；直线和锥形零方向允许身体重合目标；关联地带跳过缺少伤害资料的单位，并按地带/目标incarnation保留诊断。这些是本批保留的既有在途修改，没有再创建技能ID成功分支。具体候选算法及其测试仍按其生产作者记录。

当前规范库使用game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、资源索引 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。只读查询了source_tables/source_layouts/field_dictionary及已有规范表，没有新增并行数据源或V15研究。

| 当前来源 | 核对结果 |
| --- | --- |
| C_AdventureRoad.ini / client_id159 / 网格列8 / position53（源列11） | 御神鞭节点定义50487；表SHA `24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af` |
| C_Enchant.ini / 50487 | 豪饮，2304参数52553→53000；表SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` |
| C_Spell.ini / 53000 | 根效果121062，当前说明含1–5颗血魂分支；表SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` |

原值和布局可由当前资料复核；服务端数值公式仍有候选边界。豪饮说明的额外回血与当前1004原值存在既有差异，不能为通过测试修改规范原值。

## 观测修正

S41655实际为12字节：公共Register编码为消息U16、技能键U16、定义键U16、原值U16和未知U32。初期将12误改为14，随后由双刀51810真实授予包`B7A262CA62CA3C0000000000`和同一公共编码复核纠正；原始包保留在`dual-blade-grants-114200/lifecycle-2888-51810.json`。S61419原值向量和S26144全量技能集观测继续保留，先前Whip授予屏障已有这些实际正值证据。冒险之路继续通过原C_AdventureRoad学习请求，按正常Catalog投影等待所有授予/替换原生包完成，再写入road-native-registrations.json；不直接向运行内存登记53000。

动作数只计本次技能的S16863/S42606，子波只计本角色作为source的S47988，减少同场其它战斗污染。Buff加包读取剩余时间前校验实际最小14字节；显式探测距离现在允许0，便于复测天命轮回零距离。仍完整保存原始frames，不把收到Start等同于伤害/Buff成功。

`WhipMechanismRepairTests`补充121030完整效果程序编译、零方向直线/锥形身体重合及非重合排除、50487实际2304授予/替换映射断言。既有HP-rate额外控制拒绝和被动根生命周期断言保留。

## 当前运行鞭策结果

总负责人本轮记录`work/logs/20261017/whip-native-105618/`：角色2864、当前武器23621、85级、未选专精，52559成功接纳，只有1个动作，约2003.8894ms实际收到自身121030，剩余17998个十分秒，血能0→0。本批已直接核对其setup.json和receipts.json。旧报告的2002拒绝是此前运行失败，不能继续称当前鞭策未通过。本轮是单人自身Buff正例，不代表四名队员均受益或所有属性数值/生命周期验收。

## 严格基础首次失败是HP准备观测误判

总负责人运行`work/logs/20261017/whip-native-110440/`、角色2866；日志`work/tmp/four-profession-whip-base-strict-preupdate.log`。52555单动作/三木桩伤害/血能/正常收尾，52560未授予明确拒绝，52551/52552正常；52553接纳，血能3→1，随后旧严格断言称缺回血。所有者已正常释放并按精确前缀rgbbf0a5ada958清理，保留完整失败证据。

直接核对52553 receipts：前置GM hppct50的本人S53742 `-12479`在技能观测开窗后18.4887ms才送达；技能474.3807ms实际提交S53742 `+771`，474.3850ms发送S219恢复771，121003/121013/121027/121094精确Buff齐全。净HP统计把准备损失算入技能窗口，得`-11708`并误报。GM完成聊天不是其异步HP发布的屏障。

当前Map实例`13b61174-796c-48d1-b620-9f34f1e19b4d` stdout第463–470行在19:05:19–21（Asia/Shanghai）记录同角色四个Buff增加及自然移除，无该技能执行失败；与实际回包一致。本问题不需要生产HP/效果逻辑修复。

测试已改为HP准备等待真实本人HP负差再开技能观测窗；先恢复满血，保证50%准备有可观测损失。保留原SelfHpDelta净值，另记PositiveSelfHpDelta与S219恢复数值；血魂断言同时要求正HP提交、本人恢复表现和准确分支Buff，单有恢复数字不能过关。`WhipMechanismRepairTests`增加此实际`-12479/+771/恢复771`包序列的观测最小复现及其它actor隔离、仅表现无HP的负例；新增复现仍待总负责人统一编译执行。未修改或部署生产文件。

## 1点血能爆发是首笔耗尽边界

下轮`work/logs/20261017/whip-native-110946/`、角色2867，52553已严格通过：正HP771、S219恢复771、血3→1和准确分支Buff。随后52554接纳，血1→0、单动作，约1504ms加入121103解除爆发、约2006ms移除；没有Form8发布。夹具已正常释放清理，失败日志`work/tmp/four-profession-whip-base-strict-fenced.log`保留。

当前121004原值同时包含Form8和3032(-1)，后者是Once首笔与后续周期消费；结束7002指向121103/5个十分秒。公共运行时先执行Once，再登记Forms，`CandidateCombatEffectRuntime.Apply`在首笔使血能为0时明确Cleanup并返回`blood-energy-exhausted-before-registration`，不会登记Form8。它不是已经进入持续形态却漏采；Map快照没有一个已注册的128位可发布。Map stdout第526–528行与原生121103增加/移除一致，没有该技能执行故障。

严格正例自动准备现在按当前Once负增量算“首笔费用+1”，当前即2血，确保消费后仍有可观察的持续形态；之后必须收到S57191/key13的128位。显式`PROBE_SKILLS=52554,AUTO_PREPARE=0,FILL_TO=1`保留首笔耗尽正例，要求接纳、准确End清理子图和归零，不强求不会注册的Form8；`FILL_TO=0`仍要求明确资格拒绝。机制用例补充当前121004的Form8/-1原值及血1/血2的观测边界判定。生产未改动，新断言仍由总负责人统一编译与复测。

## 当前主武中心替换必须进入测试期望

分段`work/logs/20261017/whip-native-111404/`、角色2868，2血52554已严格观察到形态，52556/52557/52558本技伤害和HP均通过。52559正常接纳，约2009.8369ms收到自身121030、17999个十分秒，血5→5；旧严格断言只遍历C_Spell原根121009，未包含当前主武中心替换，因而误报辅助缺Buff。失败及释放清理日志`work/tmp/four-profession-whip-base-remainder.log`保留。

当前规范C_AdventureRoad client_id158的网格列4为中心position40，定义含50488；其宏2210分别把技能组52554替换为121028、技能组52559替换为121030。C_Spell52559原根仍为121009、组键原列75为52559。服务端`MapRuntime.Gameplay.TryApplyPassiveSkillEffects`先套专精来源技能，再读当前属性快照`Skills.EffectReplacements`覆盖完整EffectIds；这与运行实际121030一致。原根与来源不改写，也不把C表当作准确S端定义。

测试已按完整当前装备/进度输入执行strengthening.Rebuild，使用AttributeBuildPlan的技能快照；选定专精和新学冒险之路节点分别在原生回执后更新期望输入。解析顺序与当前公共入口一致：请求技能→专精实际来源行→原列75组键→有效根替换。资源前置、效果图与严格Buff断言均使用有效根，仍要求准确actor/effect回包，没有降低为任意自身Buff即可。

每条receipt新增ExpectedEffects，保留RequestedSkill、SourceSkill、Group、RawRoots、SourceRoots、EffectiveRoots、SourceSpellSha256与ReplacementSources；整组expected-root-projection.json保留完整替换贡献的来源/宏/槽/原effect及选中值。机制用例增加当前85级御神鞭、23621、center40完整属性构建，核对52559原121009→有效121030、52554原121004→有效121028及相同首笔费用边界。此前110946按121004解释的是C_Spell原根；当前主武实际121028具有相同Form8/-1/清理链。生产未修改，新增断言待总负责人统一构建复测。

## 当前严格前置与断言

`HXSY_WHIP_STRICT=1`启用逐次强断言。默认等待实际S57191/key13证明Form8自然退场，再按当前根程序识别3033/3034血魂与Form8爆发前置；缺血能只用已正常授予的回天鞭/其当前替换生成，血魂技能至少准备2点、持续爆发正例准备当前Once首笔费用+1（当前2点）。血魂正例先用既有GM公共HP入口调至50%并等待实际HP发布，使恢复必须产生真实正HP差值。`HXSY_WHIP_AUTO_PREPARE=0`关闭这些自动准备，供资源边界对照使用。

`HXSY_WHIP_ALL_REGISTERED=1`在当前角色原生学习集上追加所有已授予的御神鞭主动/关联入口；不会用初始授予的flag过滤器错误漏掉bit37专精替换技能。原请求列表里未授予或已撤销的旧技能继续作为负例，必须有精确opcode的S1978或失败Start，不能只以静默超时判拒绝。

攻击必须同时有动作、本技能或当前明确关联字段/1999子技的正伤害结果与目标HP负差；辅助必须有当前根/子图的准确自身Buff。血魂技能额外按当前血魂档位选择3033/3034实际分支，要求该分支Buff、真实正HP提交及本人S219恢复表现，并根据该分支3032退款节点核对最终血能允许值；奇数血能保留。保持技能要求单次原生动作及一次reason10正常收尾，实际取消按actor+skill独立识别。全部结果保留精确source、skill、actor、effect、sourceKey和原始包；共享HP仍不冒充单包source归因。

可用`HXSY_WHIP_EXPECT_SELF_EFFECTS`、`HXSY_WHIP_EXPECT_TARGET_EFFECTS`追加准确Buff清单；目标清单要求每只选定木桩收到该效果。`HXSY_WHIP_REQUIRE_LINKED=1`要求当前字段53所指子技本身产生正伤害，避免血舞鞭本体伤害掩盖地带中断；连招使用`REQUIRE_LINKED_SKILLS=52560,52992`只限定相应父技。`EXPECT_RESULTS=52561:52993,52994`要求指定父技窗口内每只选定木桩都有两个准确子技的非miss、非治疗正伤害；多父技以分号分隔。`EXPECT_SELF_EFFECTS_BY_SKILL`和`EXPECT_TARGET_EFFECTS_BY_SKILL`同样使用`父技:效果1,效果2;父技:效果`格式，防止后招要求污染合法前置。未授予负例先完成拒绝断言，不套用正例Buff清单。

原生专精选择完成后，新增完整授予屏障：当前Catalog的GrantedSkills必须原值>0，SwappedSkills旧键必须不存在或原值0。不能仅凭属性1049回执就开始施法。`expert-native-registrations.json`保留当前C_WeaponExpert来源、路线行/档位效果、完整授予/替换与实际原生向量；道路使用相同屏障，旧键明确为0不再误认为仍激活。`OBSERVE_MS=4000`可用于15秒印记的短连招；bit36保持无论此值均至少观察6500ms，不截掉自然完成。

## 定向矩阵设计与阶段执行

总负责人已执行`--whip-mechanism-repro`及后续严格矩阵。下表保留本轮设计与独立边界，不表示每个排列均已执行；实际已过行以本文最终原生范围为准。统一构建使用同一DLL的`--live-whip-dummy`，完整带构建入口仍为Taskfile中的`server:whip:wire`。各行使用独立进程环境，未列出的HXSY_WHIP_*不从上一行继承，避免上一用例的准确Buff清单污染下一行。正例均设`HXSY_WHIP_STRICT=1`、`HXSY_WHIP_NO_REPEAT=1`。

| 最小用例 | 额外环境 | 要证明的边界 |
| --- | --- | --- |
| 基础角色完整当前授予集 | `ALL_REGISTERED=1`、`PROBE_MAP=3` | 同一角色完成当前已授予技能及未授予52560/52561/53000明确拒绝；资源前置由正常生成技准备 |
| 左专精完整当前授予集 | 上行加`EXPERT_BRANCH=0`、`EXPERT_LEVEL=1`；另测60 | 1–59级合法52560，60级后为52992；不能把60级52560拒绝当缺陷或声称已覆盖基础52560 |
| 右专精完整当前授予集 | 上行改`EXPERT_BRANCH=1`、`EXPERT_LEVEL=1`；另测30、60 | 1–29级52561、30–59级52884、60级后52885；各专精独立角色，不冒充同角色双分支切换验收 |
| 豪饮授予与撤旧 | `ROAD_EFFECTS=50487`、`PROBE_SKILLS=52553,53000`、`PROBE_MAP=3` | 同一角色原生学习后52553明确拒绝、53000正常准备与释放；保留road-native-registrations.json |
| 53000一至五魂 | `ROAD_EFFECTS=50487`、`PROBE_SKILLS=53000`、`FILL_TO=2/4/6/8/10`、`PROBE_MAP=3`，每档一次 | 合法授予、所选分支Buff、50%缺血后的恢复、消费与当前50%退款允许结果 |
| 53000奇数保留 | 上行`FILL_TO=3/5/7/9`，每档一次 | 完整血魂消费且多余1血能保留；退款按当前实际分支 |
| 53000资源拒绝 | 上行`AUTO_PREPARE=0`、`FILL_TO=0/1`，每档一次 | 已授予但没有完整血魂时明确拒绝，无动作/伤害/消费 |
| 血能解放最低边界 | `PROBE_SKILLS=52554`、`AUTO_PREPARE=0`、`FILL_TO=0/1/2`，每档一次 | 0血明确拒绝；1血首笔归零及End清理；2血实际Form8登记、后续耗尽退出 |
| 天命零距离 | `PROBE_SKILLS=52557`、`PROBE_MAP=3`、`PROBE_DISTANCE=0`、`EXPECT_TARGET_EFFECTS=121007` | 重合身体目标仍有伤害与目标Buff；3米对照只改距离 |
| S002混合范围地带 | `PROBE_SKILLS=52558`、`PROBE_MAP=2`、`TARGET_COUNT=3`、`REQUIRE_LINKED=1` | 明确52562子技结果及HP，检查缺资料邻居诊断；S003结果不能代替 |
| 鞭策准确自身效果 | `PROBE_SKILLS=52559`、`EXPECT_SELF_EFFECTS=121030` | 复用已通过的单人运行结果；队友受益交由四职业组队用例 |

表内缩写全部加`HXSY_WHIP_`前缀。基础及专精默认请求顺序保持乱舞→横扫、再各技能；已授予攻击的自动前置不会把血魂消耗后的血能不足当生产缺陷，爆发后也等待实际形态退出再测后招。单角色两专精切换、血魂增强事件的后续攻击触发、全部强化档位及异常打断仍需独立场景，不由该最小矩阵自动证明。

初期修改文件空白检查和统一增量编译通过时，运行基线已取得52551–52559各基础技能正例；`whip-native-111925/`严格通过52559有效根121030，以及未授予52561/53000明确拒绝无消费。`whip-native-112045/`经原生学习41/42/43/52/53完成53000授予和52553移除，以正常攻击准备2血、真实缺血屏障后53000接纳，血2→0、分支Buff齐，HP+853与S219恢复853一致，1魂严格通过。两fixture当时即释放清理，未启停或部署。该阶段的2–5魂及专精待办已由本文最终原生范围中的后续原件分别闭合，体型及图形表现不随之扩证。

### 本轮分档最小协议矩阵原方案

2–5颗血魂对应4/6/8/10点血能。普通52553的准确档位自身强化分别为121095/121096/121097/121098；53000为121100、121101、121102和五魂拆出的121074–121077，增强2–4魂同时要求121070/121071/121072事件包装，五魂要求121073穿透。上述是当前图的准确节点，恢复仍要求实际正HP和S219，退款仍严格为残余0或N，不容许重复2N。

左系C_WeaponExpert原行35的首道档位为`121041$59;121091$99`，当前2301分别授予52560/52992。右系原行36为`121048$29;121092$59;121093$99`，当前2301分别授予52561/52884/52885。左系先52555留下121005，再要求52560→52563或52992→52999实际子伤害；右系先52552/52557分别为当前同目标附加121078/121079，再要求终招同时触发两个条件子技。默认6500ms逐招会把第一印记拖近15秒到期，故右系矩阵改4000ms窗口，前置和末招仍逐项强断言。

下面函数仅供根负责人串行live使用，本专项未执行这些命令。每次清掉本探针环境再设置共同值，避免上一档位的Buff清单或道路选择串入下一档；默认单木桩隔离合法连招，多目标范围仍另按上表执行。已通过的基础技能记录可复用，不为本次退款更新重跑。

```powershell
function Invoke-WhipCase([hashtable] $whipCase) {
    Get-ChildItem Env: | Where-Object Name -Like 'HXSY_WHIP_*' | ForEach-Object { Remove-Item -LiteralPath ('Env:' + $_.Name) }
    $whipEnv = @{ STRICT='1'; NO_REPEAT='1'; PROBE_MAP='3'; TARGET_COUNT='1'; KEEP_TARGETS='1'; OBSERVE_MS='4000' }
    foreach ($whipKey in $whipCase.Keys) { $whipEnv[$whipKey] = $whipCase[$whipKey] }
    foreach ($whipKey in $whipEnv.Keys) { [Environment]::SetEnvironmentVariable('HXSY_WHIP_' + $whipKey, $whipEnv[$whipKey], 'Process') }
    dotnet F:/AI/hxsy/work/build/four-profession-final-miss-wire/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll --live-whip-dummy
    if ($LASTEXITCODE -ne 0) { throw 'Whip case failed; inspect its exact receipts before continuing.' }
}
# 普通鲜血渴望2–5魂；末尾53000为未授予明确拒绝。
Invoke-WhipCase @{ PROBE_SKILLS='52553,53000'; FILL_TO='4'; EXPECT_SELF_EFFECTS_BY_SKILL='52553:121095' }
Invoke-WhipCase @{ PROBE_SKILLS='52553,53000'; FILL_TO='6'; EXPECT_SELF_EFFECTS_BY_SKILL='52553:121096' }
Invoke-WhipCase @{ PROBE_SKILLS='52553,53000'; FILL_TO='8'; EXPECT_SELF_EFFECTS_BY_SKILL='52553:121097' }
Invoke-WhipCase @{ PROBE_SKILLS='52553,53000'; FILL_TO='10'; EXPECT_SELF_EFFECTS_BY_SKILL='52553:121098' }
# 原生豪饮授予后，先验证已撤旧52553，再释放当前53000。
Invoke-WhipCase @{ ROAD_EFFECTS='50487'; PROBE_SKILLS='52553,53000'; FILL_TO='4'; EXPECT_SELF_EFFECTS_BY_SKILL='53000:121100,121070' }
Invoke-WhipCase @{ ROAD_EFFECTS='50487'; PROBE_SKILLS='52553,53000'; FILL_TO='6'; EXPECT_SELF_EFFECTS_BY_SKILL='53000:121101,121071' }
Invoke-WhipCase @{ ROAD_EFFECTS='50487'; PROBE_SKILLS='52553,53000'; FILL_TO='8'; EXPECT_SELF_EFFECTS_BY_SKILL='53000:121102,121072' }
Invoke-WhipCase @{ ROAD_EFFECTS='50487'; PROBE_SKILLS='52553,53000'; FILL_TO='10'; EXPECT_SELF_EFFECTS_BY_SKILL='53000:121074,121075,121076,121077,121073' }
# 左系基础与进阶：前置乱舞保留完整6500ms；后两招验证其它档/另一系无授予。
Invoke-WhipCase @{ EXPERT_BRANCH='0'; EXPERT_LEVEL='1'; PROBE_SKILLS='52555,52560,52992,52561'; REQUIRE_LINKED_SKILLS='52560'; EXPECT_RESULTS='52560:52563'; EXPECT_TARGET_EFFECTS_BY_SKILL='52555:121005' }
Invoke-WhipCase @{ EXPERT_BRANCH='0'; EXPERT_LEVEL='60'; PROBE_SKILLS='52555,52992,52560,52561'; REQUIRE_LINKED_SKILLS='52992'; EXPECT_RESULTS='52992:52999'; EXPECT_TARGET_EFFECTS_BY_SKILL='52555:121005' }
# 右系三档：同一目标两印记，终招两条真实子伤害；后两招为其它档/另一系拒绝。
Invoke-WhipCase @{ EXPERT_BRANCH='1'; EXPERT_LEVEL='1'; PROBE_SKILLS='52552,52557,52561,52884,52560'; EXPECT_RESULTS='52561:52993,52994'; EXPECT_TARGET_EFFECTS_BY_SKILL='52552:121078;52557:121079' }
Invoke-WhipCase @{ EXPERT_BRANCH='1'; EXPERT_LEVEL='30'; PROBE_SKILLS='52552,52557,52884,52561,52885,52560'; EXPECT_RESULTS='52884:52995,52996'; EXPECT_TARGET_EFFECTS_BY_SKILL='52552:121078;52557:121079' }
Invoke-WhipCase @{ EXPERT_BRANCH='1'; EXPERT_LEVEL='60'; PROBE_SKILLS='52552,52557,52885,52561,52884,52560'; EXPECT_RESULTS='52885:52997,52998'; EXPECT_TARGET_EFFECTS_BY_SKILL='52552:121078;52557:121079' }
```

五个专精连招行只覆盖其合法授予、当前印记/子伤害和互斥负例。需要逐角色所有当前可授予入口时，在相应行加`ALL_REGISTERED='1'`，探针按原生正值集追加其余入口并依当前resource/form准备；不能由仅连招行宣布其它专精替换招式全部验收。右系本次未加入同角色切换两分支或额外印记耗尽变体；2–4魂事件的后续攻击与概率命中/未命中仍须对应运行证据。

19:40完成本批测试增强。独立构建`whip-grants-build-final.log`为0警告0错误；`whip-grants-repro.log`通过左1/59/60和右1/29/30/59/60八个当前授予边界、旧键0/旧键仍激活/新键0三种原生屏障、按父技隔离的子技清单，以及全部退款/长周期/爆发负扣机制对照。所改Whip测试与报告空白检查通过。没有运行本节live命令；当前已通过的旧运行记录保持各自边界。

## 53000退款短包装重复提交修复

当前增强恢复121106–121110的50%子命令分别选择121111–121115，原duration1；五个退款节点的当前3032原增量为1–5、period1。3032编译保留Once与相同Periodic副本，场景Clock在最终100ms调度先执行周期后清理，原实现因此在同一退款包装中两次提交资源。当前53000说明的“归还消耗血能的一半”与原增量N一致：消费2N后应退N，重复变成2N不符合此当前说明；这不是测试血能采样误判。

离线最小复现使用真实ClientCombatEffectProgramCatalog、SharedScene选定的普通Runtime、完整主武属性构建与公共效果提交，不连接五服务、不写PG。`whip-refund-before.log`记录121111–121115各档Once=1/2/3/4/5、100ms=2/4/6/8/10，全部包装已过期且fault=0。原始定义/宏/周期及失败证据保留，未新增V15依据。

公共修复在`CandidateSkillCasterResources`复用能力判定：完整、无其它控制/属性/子链/事件的单一正向3032包装，且Periodic仅为同一命令副本，实际寿命不超过一个周期时，Once结算后不在唯一最终周期再次授予。`CandidateCombatEffectRuntime.EmitPeriodic`按此能力跳过重复执行，仍保持原Once、根寿命、Clock、Buff注册/到期和资源上限/爆发跳过规则。长寿命正向周期生产、负向周期费用及带其它能力的效果保持原公共执行。这是本地服务端生命周期候选，不把未知C位号或官服算法升级为confirmed，无技能/效果ID成功例外。

`WhipMechanismRepairTests`逐档要求Once=N且100ms后仍N、包装清理与fault=0；对照当前121111但duration3/period1仍按1→4执行，当前121028爆发10→9、1499ms仍9、1500ms变8/Form128。修复后的`whip-refund-after.log`全部通过；独立`HxsyBuildRoot=work/build/whip-refund-repro/`构建0警告0错误，两个生产文件的`server:reuse:check`及所改文件空白检查通过。构建日志`whip-refund-build-after.log`，完成时间2026-10-17 19:34:24+08。根负责人随后统一构建/运行更新；本专项没有live或部署，修复完成当时的2–5魂待办已由本文最终原生范围所列后续原件闭合，未遍历的概率结果仍待各自证据。live严格退款断言未放宽。

19:51按真实Map较长帧间隔补`WhipRefundLateDispatchTests`，仅在独立工程执行所需十例：每个121111–121115从相同0血初态、原duration1/period1安装，分别一步推进500ms和1000ms。所有Once=N、原ExpiresAt-AppliedAt=100ms，迟到后仍N且已退场；再推进1000ms仍无重放/fault。最终dispatch在EmitPeriodic前不重排实例ExpiresAt，随后Final直接清理，因此本次迟到没有把原短寿命延长到判定外，无需生产改动。证据`whip-refund-late-repro.log`及0警告0错误的`whip-refund-late-build.log`；用例也登记到现有whip机制入口，未重跑无关全组。

## ALL_REGISTERED追加技能遗漏耗材的夹具修复

真实失败保留于`work/logs/20261017/whip-native-123525/`及`work/tmp/four-profession-whip-right-1.log`。角色2906右专精1级，前三招52552→52557→52561的准确父伤害、两品牌及52993/52994子HP已通过；其后追加到52559时明确失败Start=0、血4→4、无本技能动作/取消，Map只记录`map-fixed-skill-admission-rejected`。该窗口52562仍有伤害，不能冒充52559接纳。

当前C_Spell中52559的`required_cast_item_id_raw=22060`。原始setup只指定52552、52557、52561、52884、52560，五招该原值均空；旧初始备料只遍历这组定义，131072的StarterInventory背包也为空，随后才按原生正值集追加52559，因而遗漏了它的真实耗材。复核数据见`work/logs/20261017/whip-fixture-supplies-audit.json`，明确标为源码与本次fixture输入的重建：原`initial.hex`只有104字节S4480装备/技能向量，不含背包，旧探针没有保存S8383，不能将该原包冒充缺少耗材的背包实证。旧owner已释放清理，没有回读被清理PG或伪造旧快照。

公共代码路径为`MapRuntime.Costs.ExecuteQualifiedSkillAsync`完成场景preflight后，按实际required item进入Game固定CastItem提案；`GameMapBridge.Assets.PlanCost`复用`PlayerWeaponResourceStore.PlanFixedSnapshotSkill`，再由`InventoryConsumptionStore.PlanByTemplate`按本人背包真实数量规划，数量不足返回`Not enough eligible inventory items.`。旧日志未输出该成本内因，不能称该文本已被现场日志捕获；原fixture输入与公共规划足以复建此确定失败。成本拒绝返回false才被外层包装成上述generic诊断。Map现有reservation/preflight/requalification拒绝日志均未出现在该次失败，亦吻合此成本路径。

52558当前原施放间隔13十分秒，实际本体结果在约0.574–1.577秒完成；本次S16863冷却62十分秒是52558自身冷却，不是52559的跨技能恢复门。关联52562地带于20:36:30.197创建、寿命3秒，20:36:33.555移除；它不把施法者整段寿命持为Map共同操作预约。无LinkedSkill的52559也不会被`CanAcceptLinkedPlayerSkill`的关联场预算门挡住。因此没有把4000ms固定观察延长来掩盖缺料，也没有修改生产准入或成功门。

修复仅在`FiveServiceLiveProtocolTests.Whip.cs`：开启ALL_REGISTERED时，在Inventory准备前按当前职业kind2/18、target<=4的定义统一收集非零耗材，再逐种备10份；关闭时仍只按显式选择定义。它与镰刀既有备料做法一致，没有按22060或52559加白名单。后续真实登记仍决定追加施法集，未授予的明确拒绝和准确父/子结果断言均保持原样。新`inventory-preparation.json`保存完整成本来源、所备类型及实际已创建Inventory快照，并在入场前验证所需数量；新`initial-inventory.hex`单独保存真实S8383背包原包，旧`initial.hex`继续保存装备/技能向量。

本批独立构建`HxsyBuildRoot=F:/AI/hxsy/work/build/whip-fixture-supplies/`为0警告0错误，日志`work/logs/20261017/whip-fixture-supplies-build.log`。该阶段Tests DLL为`F:\AI\hxsy\work\build\whip-fixture-supplies\Impact.Server.Tests\bin\Debug\net8.0\Impact.Server.Tests.dll`，时间2026-10-17T20:40:35.6292238+08:00、SHA256=`f090c4082d0ce5c14d5f5f74e7eebcd19b66e76cbb55e27ed113bc1a557104dc`；源码与产物清单为`work/logs/20261017/whip-fixture-supplies-build-manifest.json`。未改rootwire产物、生产源码或服务状态，未自行运行live。后续`whip-native-124504/`按原4秒观察取得52558→52559尾部严格正例，`initial-inventory.hex`和`inventory-preparation.json`证明真实备料22060×10；右30/60完整行进一步通过ALL_REGISTERED追加成本路径。因此右1已过前三招和最小尾部共同覆盖其本次技能组，不因备料错误重打已过整套，也不将原123525失败改写为整轮成功。

通用CastItem拒绝的具体诊断可在下一必要生产批补充至`MapRuntime.Costs.cs`的成本拒绝分支，带skill/item与`result.Diagnostic`；此为待办，不为日志单独更新运行。其它专精组合的消费型子Miss/重做前置边界仍按准确原帧与公共子技正常拒绝修复核验，不将本次备料修复当作该边界已验收。
