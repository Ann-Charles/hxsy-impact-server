# 自体技能2215属性附加与同批终态绑定（2026-10-17）

本批由御神鞭血能突破的真实协议缺口触发：正常开启爆发、保持攻击及条件子伤害已成功，但道路50486声明的121034未随52554出现。首轮修复已部署，角色2942的原生复测确认本人121034新增、同来源移除与自然End清理。随后进阶组队51804暴露能力分类回归：事件子根不应先被纯属性入口编译并拒绝父技能。本次已改为按当前原始能力先分类，真实双刀右60自体根/后续本体、64定义八自体的helper隔离及原御神鞭全部相关场景通过；必要生产/测试构建均0警告0错误、六文件reuse通过。此轮新构建尚未部署、新原生复测待进行，不把此前Whip原生通过扩大为本次进阶组队全部完成。

## 当前资料与实际缺口

本批只读当前规范库，样本game SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，package index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_Enchant V.3/63列SHA-256为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。本次八条准确原键和来源身份保存在[只读资料核对](../../../../work/logs/20261017/whip-self2215-current-resource-audit.json)，没有修改规范库或新增字段语义确认。

| 原始来源 | 原值及用途边界 |
| --- | --- |
| 50486 slot1 | `2215(52554,121034,-2)`，准确技能组附加；slot2/3的五项2304替换仍由原授予/替换路径拥有 |
| 121034 | kind1，只有slot1 `2043(10)`、slot2 `2096(5)`、slot3 `2180(100)`；原59说明为“「血能爆發」狀態下，爆擊傷害提高 10%，爆擊傷害上限提高 5%，穿透值提高 100 點。” |
| 121028 | 主武中心对52554的有效根；2136开启form8，3032初次/周期扣血能，1082附加121018；End7002创建121103 |
| 121018 / 121061 | 前者按指定技能组2215附加121040；后者有3107要求121018及1031伤害，不能脱离真实爆发状态当成无条件额外伤害 |
| 121103 | 1823清理121018、121034、121105，保留原End及短寿命，不由本次修复另建清理计时器 |

以上确认当前原值和说明。自体附加接到同一提交点，以及按本次根终态限制受体，是本地公共业务映射；C资料不冒充准确S表或官服算法，新实现不以V15为依据。

修复前[132745原生回执](../../../../work/logs/20261017/whip-native-132745/receipts.json)与[原帧](../../../../work/logs/20261017/whip-native-132745/frames.json)确认角色2938、SourceKey507、木桩3221226329。52554接纳、单动作，血5→3、Forms0→128，约1506.8ms新增本人121018/121028，完整窗口没有121034。随后52989接纳且仅一次动作、一次reason10、零失败/取消：准确S8941本体27条合332792，S45144子121040三条合91399、121061四条合109838，三者合计目标HP减少534029。血3→0、Forms128→0；121018/121028于52989窗口约2863.4ms移除，121103同刻新增并于3417.7ms移除；后续仍有准确本体。全帧没有121034新增或移除，因此不能将该次爆发整体成功推定为121034已生效。驱动[结构化结果](../../../../work/tmp/four-profession-whip-road-burst-keeping-results.json)为exit0，真实owner已释放并清理；原成功范围和缺失事实均保留。

## 公共入口与事务边界

`PlayerSkillExecutionAdapter.TryAttachSelf`在准备及实际效果点，读取不推进场景的当前不可变属性帧和真实活动Buff程序，只收集准确`SpellGroup`的2215来源。先通过只读`GetDefinition`按原始Kind、周期、事件槽及宏能力选择本入口拥有的纯属性候选，不提前编译另一能力的子根。仅对选中的纯属性集合要求可计算帧、当前参考等级与完整子程序资格；重复相同来源/时长去重，冲突时长明确诊断，不猜测优先级。另一能力的时长、参考等级或编译缺口不会附带成为纯属性门；未知/缺失子定义、未知纯属性宏、真正纯属性编译缺失或Gap仍返回定位诊断，非法来源帧不能当成功。

纯属性能力仅允许targetMode1自身技能附加kind1、无周期、含真实基础属性且不带条件、命令、伤害、资源、位移、形态、控制、护盾、事件或再次2215等执行能力的完整程序。已知事件、执行命令及其它能力由其对应入口负责，不冒充纯属性；真正纯属性程序不满足自受体资格仍拒绝。`BasicAttributes`集合也包含行为marker，故按宏能力排除2031/2037/2144/2149执行标记、3036职业资源时钟及独立覆盖/元素生命周期能力，不因Once/EventProgram为空就冒充纯属性。来源携带的准确时长保留，包括本例-2。普通目标攻击仍走原命中附加链，公共self入口不重放其2215、伤害或资源；纯事件的合法安装另见[事件来源能力](self-spell-hit-event-source-20261017.md)。

主根与属性附加共用同一个detached effect proposal。原自体根图先执行；随后仅在本次输入根接纳且未抑制、准确自身owner本次确实Added/Refreshed、该实例仍存在于同一staged图时，才执行纯属性附加。Added把新实例存放在`Before`，Refreshed把终态放在`After`；绑定先限定这两种变化，再使用`After ?? Before`及准确InstanceId存活门。仅曾出现Added并不足以资格化：空血抑制、1血首扣耗尽、切换关闭或同一batch根被后续命令清理，均不重新挂回属性。失败仍由原提案拒绝/回滚，不把尚未提交的效果发布给场景。

星天球35/36的原资源提交继续位于同一`PrepareBatchCore`回调，新增可选附加集合不另行扣费、不重施根。其它HP费用、自体预检、施法效果点、普通CD与事务发布顺序保持原职责；本批没有修改HP/3024/TargetChild核心。

## 源码与最小用例

首轮Whip生产修改为四个文件，本次分类另在现有Catalog增加只读原定义查询：

- [自体适配入口](../../../../src/server/Shared/Impact.Gameplay.Core/Scenes/Skills/PlayerSkillExecutionAdapter.cs)：准确来源资格、效果点解析和同一提案接线。
- [自体2215能力投影](../../../../src/server/Shared/Impact.Gameplay.Core/Scenes/Skills/PlayerSkillExecutionAdapter.SelfSpellHits.cs)：准确组/时长/纯属性程序资格，不含技能ID成功门。
- [公共提案](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.cs)：仅`PrepareBatchCore`附近增加同批最终存活根绑定。
- [资源回调签名](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.Destiny.cs)：原星曜资源提交携带同一可选附加集合。
- [效果程序Catalog](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientCombatEffectProgramCatalog.cs)：复用现有原定义缓存，在编译前识别本入口拥有的能力。

[SelfSpellHitSourceTests](../../../../tests/Impact.Server.Tests/SelfSpellHitSourceTests.cs)使用85级/23621、正常完整Road路径40/41/42/51/60/69/78及不含道路的对照，调用真实属性Rebuild、来源资格、根替换、Timing、TryAttachSelf及场景施法切片，已在[WhipMechanism Run](../../../../tests/Impact.Server.Tests/WhipMechanismRepairTests.cs)登记：

- 无道路/有道路的5血开启对照：效果点前不发布；效果点只有一次费用回调、血5→4、Forms128，准确121034来源与2043/2096/2180槽贡献；重复dispatch不重施。
- 0血、1血首扣耗尽、已开启后切换关闭，以及同batch同根先Added后移除：最终无121034或属性残留。直接effect proposal反例只验证原子效果图，不宣称跳过原生CD合法。
- 自然血能耗尽：真实End121103出现，根、附加及属性共同清理；真实普通目标52987保留准确伤害、一次发生器5→6及一次资源回调，绝不重放self2215或爆发根。
- 执行型属性负例：从当前122505/51404/53375/53371/53351取真实2031/2037/2144/2149/3036宏，局部隔离为无其它命令、事件、周期的BasicAttributes程序，确认拒绝来自能力分类。局部形状探针不注册为运行资料；真实121034多属性程序仍通过资格。
- 活跃爆发普通攻击：两份相同完整来源fixture均经真实52554效果点开启，一份实际施放52987，另一份仅推进相同时间轴。攻击有准确本体伤害、一次回调；逐10ms核对3秒内血能均4→2、Form8存续，121028和121034的InstanceId/AppliedAt/ExpiresAt均不刷新。该对照允许原每1.5秒周期费用，并保留爆发内正常发生器抑制，不能把合法周期扣除误报为重放首扣。

## 修复期间的失败与更正

[首次self绑定失败日志](../../../../work/tmp/four-profession-final-road-self-initial-binding-failed.log)记录21:40的真实结果：无道路对照通过，有道路开启后只有113920/121018/121028，121034缺失。初稿只读取变化的After，漏掉Added实际放在Before的新实例。修正仅Added/Refreshed取`After ?? Before`，仍保留本次原输入根准确身份与staged终态存活门，没有把Removed/Expired重新当新增。

[绑定修正后的第一次执行](../../../../work/tmp/four-profession-final-road-self-binding-fixed-repro.log)记录22:16的结果：有/无来源、0/1血、toggle与同batch移除均通过，随后普通攻击发生器断言失败。夹具当时只有Timing→TryAttach，遗漏正常Map技能路线的Whip profession profile接线，`BloodEnergySpell`为空；不能据此认定生产发生器错误。夹具现按相同公共`PlayerSkillWhipHook.Read`读取selector29，并传入ProfessionRuntime、血能/血魂及原required-form资格，保留真实伤害、一次正常发生器及无rider断言，同时补充失败时cuts/伤害/资源/roots/faults定位信息。最终相同对照通过，未为夹具改生产资源算法。

## 双刀分类回归与本次定向结果

[144535组队原回执](../../../../work/logs/20261017/four-profession-party-144535/receipts.json)保留角色2946的51804拒绝，Map诊断为`self-spell-hit-effect51845: effect-event-header-owner-unavailable`。该角色的真实右60来源50750 slot2为`2215(51804,51845,300)`，51845只有事件槽的1999(51812)，不是纯属性；原纯属性入口先编译全部2215子根，因另一能力缺口拒绝原合法51804。修复采用公共能力分类，没有按51804/51845例外。51845不能因纯属性入口跳过就算功能完成，其合法事件根安装、未来命中1999与原冷却/到期能力由[独立事件修复](self-spell-hit-event-source-20261017.md)负责。[原驱动](../../../../work/tmp/four-profession-final-party-right-driver.log)准确记录仅12次前缀、`complete=False`，四个角色真实释放并清理；该未完成批次不改写为成功。

新增[能力边界与真实来源用例](../../../../tests/Impact.Server.Tests/SelfSpellHitSourceTests.Capabilities.cs)使用当前Catalog及完整Rebuild帧，不伪造仅有HitEffects的生产属性帧：

- 事件子根不进入纯属性编译的spy反例；事件自身多时长不污染合法纯属性候选。缺失原定义、未知纯属性宏、纯属性编译缺失/Gap、纯属性时长冲突及缺帧/参考等级仍准确拒绝。
- 四职业64个当前主动定义在各自完整右60帧下验证新增helper不造成无关拒绝，其中targetMode1仅八键：51506/51511、51804、52503/52512、52553/53000、52554。定义集合含互斥未授予键，此项不是同一profile同时授予64键，也不是64次实际施法或未选装备来源全量实装证明。
- 双刀真实85级右60帧保留50750 slot2/2215/51845来源；经实际自体切点确认51804及其1081子根120512、51127均在本人owner且caster准确，type11804存在、回调一次；随后51806本体实际伤害与一次回调通过。父根的Added/Refreshed及staged最终实例存活绑定不因此放宽，也不扩张到所有瞬时自体2215生命周期。
- 原Whip真实来源正反、121034属性、0/1血、toggle/同批移除、自然End、普通52987发生器与爆发内普通攻击/等时钟对照全部重跑通过。

首个[测试构建失败](../../../../work/tmp/four-profession-final-self-event-test-build.log)保留CS0411：`TypeStacks.GetValueOrDefault(11804)`的键未标为uint；改为`11804u`后测试构建通过。随后[第一次定向失败](../../../../work/tmp/four-profession-final-self-capability-repro.log)在分类边界及64定义隔离已通过后，于51804切点报`combat-buff-player-movement-baseline-unavailable`。夹具RegisterPlayer漏传Map正常入口提供的BaseMovementSpeed，而51804自身子根含2051移动属性，公共门正确拒绝提交。夹具现逐字复用Map的`CandidatePlayerMovement.Speed(profile.DerivedField64 * .01f, 0)`，从完整真实profile提供基线，不硬编码速度、不修改生产门。事件用例复用同一Fixture；原失败及完整来源帧均保留。

[最新定向日志](../../../../work/tmp/four-profession-final-self-capability-baseline-fixed-repro.log)为`--whip-mechanism-repro`实际exit0，确认上述隔离、真实双刀根图/后续本体及全部Whip约束通过；这是本次基础能力与Whip定向结果，不代替独立事件入口或新原生验收。

## 修复后原生新增与清理

首轮修复后[144214原生回执](../../../../work/logs/20261017/whip-native-144214/receipts.json)和[完整原始帧](../../../../work/logs/20261017/whip-native-144214/frames.json)对应角色2942、等级85、地图3、木桩3221226291、本人SourceKey449。正常道路50486授予后，[五次52987准备](../../../../work/logs/20261017/whip-native-144214/blood-preparation.json)均准确接纳、无拒绝/失败/取消，血能0→1→2→3→4→5；本轮已使用[公共冷却接收时钟修复](../../validation/four-profession-native-cooldown-20261017.md)，不把原角色2939的Cooldown拒绝抹成成功。

52554准确接纳、单动作，窗口血能5→3、Forms0→128，无本体伪伤害。本人121018/121028分别于请求后1402.9847/1402.9899ms新增，缺失的121034于1403.0055ms准确新增，三者SourceKey均449、时长均-2。两请求之间仍有合法自然周期费用，故下一次52989实际起点为2血，不能把这一批改写成旧批的3→0。

52989准确接纳、只有一次动作和一次正常reason10，零Rejected/Failure/Cancellation，血能2→0、Forms128→0。S8941本体22条合261400，S45144的121040三条合96815、121061三条合94707，三者合计452922与本次目标HP减少一致。以52989请求为时间零，121018/121028/121034分别于3004.5795/3004.5839/3004.6016ms准确移除，SourceKey仍均449；End121103在3004.6156ms新增、3418.8723ms移除，同样来源449。准确子链和既有本体分别计证，不能以总HP或动作替代121034来源验收。

[驱动结果](../../../../work/tmp/four-profession-final-self-native-fixed-results.json)记录exit0、NO_REPEAT=1及严格预期根；[控制台](../../../../work/tmp/four-profession-final-self-native-fixed-driver.log)记录两个主请求均接纳、`released=True`，准确前缀rg56ad9de4c647清理1账号/1角色。[独立原帧核对](../../../../work/tmp/four-profession-final-self-native-audit.json)保留相同角色、非零来源、起止及伤害分项。该结果限本次正常授予/开启/保持跨耗尽协议场景；0/1血、toggle及同批移除仍是前述纯场景证据，未冒称这些组合全部原生实跑。

## 检查与剩余边界

21:39:11+08:00的[首版源码清单](../../../../work/logs/20261017/whip-self2215-source-manifest.json)保留当时六文件身份及未执行状态，不能代替后续版本。首版四生产文件reuse通过；终态绑定修正的[单文件reuse](../../../../work/tmp/four-profession-final-self-binding-reuse.log)通过，22:19能力收紧的SelfSpellHits生产文件reuse也通过1/1。该轮相关文件严格UTF-8、冲突标记、尾空白及`git diff --check`通过；未确认新字段，未运行全库`--database`检查。该轮终态Runtime文件SHA256为`edf6e6ca962ecafb53c14d7ddab4a625d712d884bc71dfa9c7e6192b84c3fcb6`；22:19冻结的SelfSpellHits为`e8b50dfc3730d517b485c84a8e334767a9686dc9c3cf46b847ab81883be81bfb`，SelfSpellHitSourceTests为`9ee161440e475c6ac6946487109ea08f8aae111fa32742a579425e6573686d9c`，均作为历史身份保留。

首轮[生产构建](../../../../work/tmp/four-profession-final-self-qualified-production-build.log)及[测试构建](../../../../work/tmp/four-profession-final-self-qualified-test-build.log)均为0警告0错误。[该轮定向执行日志](../../../../work/tmp/four-profession-final-self-qualified-repro.log)确认`--whip-mechanism-repro`中能力负例、真实来源正反对照、0/1血、toggle/同批移除、自然End、普通发生器和活跃爆发同时间轴对照全部通过；同次已有退款等直接相关场景保留原结果，未运行全量测试。

后续能力分类与事件能力整合的[生产构建](../../../../work/tmp/four-profession-final-self-event-production-build.log)及[补基线后测试构建](../../../../work/tmp/four-profession-final-self-event-test-build-baseline-fixed.log)均0警告0错误，[六生产文件reuse](../../../../work/tmp/four-profession-final-self-event-reuse.log)通过。基础能力及Whip的实际exit0以本节上方baseline-fixed日志为准，原CS0411编译失败及移动基线夹具失败日志继续保留。

本轮分类/事件与公共退休修复已统一部署，[发布后快照](../../../../work/tmp/four-profession-final-self-event-deployed-fleet.json)、[依赖哈希](../../../../work/tmp/four-profession-final-self-event-deployed-dependency-hashes.json)、[端口](../../../../work/tmp/four-profession-final-self-event-deployed-ports.json)及[核对日志](../../../../work/tmp/four-profession-final-self-event-deployed-verify.log)确认新五服务Ready、鉴权/主DLL及可比依赖哈希/实际端口正常、未决为0；[最新测试增量构建](../../../../work/tmp/four-profession-final-retirement-test-build.log)0警告0错误。此项来源分类源码未变，既有有效focused结果直接复用。

增强批次[准确自体事件回执](../../../../work/logs/20261017/four-profession-party-152057/dual-self-event-chain.json)已确认双刀2951的51804无拒绝/失败/取消，准确本人51804/120512/51127与51845四根均SourceKey458、剩余296tenths，约1302.65ms新增；同活期内fresh51802接纳并产生本人到原目标3221226303的准确51812 S8941正29344与S45144负HP，Outcome=hit。此项同时证明原分类回归解除与独立事件能力实际执行，不能用旧DOT或只有主根计数替代。后续[整轮驱动](../../../../work/tmp/four-profession-final-self-event-party-right-driver.log)在51811停止，仅17次前缀、complete=False/released=True，不能据这条链已通过宣布完整进阶组队验收。此前144214的121034正例保持独立有效，不因本次部署重复施跑。

此前self修复经[正常五服务部署](../../../../work/tmp/four-profession-final-road-deploy.log)完成排空停服、完整构建/依赖复制及启动。[22:23运行快照](../../../../work/tmp/four-profession-final-road-fleet.json)确认当时Archive/Login/Game/Map/Gateway PID分别17948/32072/39696/17400/44600，均Ready、认证健康、UnresolvedOperations=0且主DLL与构建相同；[依赖核对](../../../../work/tmp/four-profession-final-road-dependency-hashes.json)分别11/6/13/10/7项全部相同，6545–6548端口由Gateway持有。该快照保留该次发布身份，不把旧PID代称后续统一更新后的当前进程。

首轮修复后原生121034新增及同来源耗尽/End移除已由144214独立闭合，修复前132745及后续144535分类回归继续作为各自失败证据保留。图形客户端属性面板/图标、官服数值算法、其它自体执行型2215及未列出的状态组合仍须各自证据。
