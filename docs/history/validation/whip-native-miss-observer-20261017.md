# 御神鞭原生观察器的真实Miss与子结果边界

2026-10-17，四职业协议模拟集中测试中的观察器修复。仅修改`FiveServiceLiveProtocolTests.Whip.cs`、专属纯checker与其显式Program入口；不修改生产、静态库、根代理临时runner、业务数据库或运行服务，没有新增live执行。

## 实际失败与保留行为

`work/logs/20261017/whip-native-120321/`的首个FILL请求52551已经接纳，S8941 value0/flags8为准确本体Miss，同时真实血能0→1；旧观察器因没有伤害而提前失败。根负责人已将FILL改为允许准确本体全Miss、真实血增长且无失败/取消继续，本批保留该业务边界，只收紧其结果筛选为准确source及S8941本体通道。

此前主动攻击断言把parent/linked结果混在一起作为本体证据；required child只检查S8941，遗漏公共1999追加攻击的S45144。它也没有统一守CD。合法单目标Miss可能反复误报，同时子伤害可能掩盖本体空结果。

## 当前观察规则

- 每次Probe在发送前调用公共`WaitNativeProbeCooldown`，按当前资料原75冷却组及原38冷却值等待，资源前后值在实际发送窗口读取。
- 严格主动正例必须有本体准确source、请求skill、选中target的S8941正伤害及该准确target的权威负HP。子伤害不能替代本体，HP同时统计S53742与S45144。
- 只有接纳、无拒绝、无失败、无取消，且准确本体S8941结果全部为value0、带Miss位、不带治疗位时，才有普通本体Miss重发资格；总计最多三次。空结果、子技Miss、其它来源/目标、S8941未标Miss零值、矛盾正值、取消均不触发本体Miss重发。若存在必需子技且该完整图消费资源/效果或依赖状态条件，则即使本体全Miss也不自动重发，避免品牌在观察/CD间已过期。
- 每次普通重发前重新检查实际血能/形态及当前C定义的required-form、血魂、burst基本前提，不能为了通过注入资源。子技单独Miss仅在已有真实本体正伤害、全部尚未满足的必需子结果均有明确Miss、且完整观察图没有消费或状态前提时允许有限重发。图从当前有效根及完整属性计划的同组2215根开始，沿`TriggeredSpell.Resolve`的真实普通/附加根及公共Once/End子链递归；移除命令（包括已编译1823）、消耗血魂/血能/分组标记、状态条件或未完整资格都标记`SinglePreparationOnly`。没有按52993–52998加白名单。
- 必需child门继续存在。S8941与S45144均记录准确source、target、skill/Field40及通道。S45144使用当前[B16缓存转换证据](../implementation/combat/ordinary-attack-result-cache-b16-20261009.md#flags-转换与消费时机)：其raw flags不能直接当S8941 masks；低位按当前producer重建，只有准确HP属性、单项RawValue=0且rawFlags.bit0未置时规范化为Miss0x8。复用公共`MeleeAttributeResultPackets.IsSingleZeroMiss`，同时保留`RawFlags`及完整原始帧。raw0/flags1是`non-hit`；非HP、未知属性或多项正负抵消到0不能据此成为damage Miss。只有HP属性负RawValues证明子伤害。每个声明/观察子技均保留`hit/miss/non-hit/missing`，有包Miss与缺包各自可见。
- `attempt-<logical-index>-<skill>-<attempt>.json`在每次判断前立即写入完整原帧、血能/形态及逐Actor HP，新增`ChildEvidencePolicy`记录所遍历效果/触发技能及限制原因。最终receipt保留全部`PriorMissAttempts`作为诊断，但`SinglePreparationOnly`图的必需子结果只检查当前尝试，不能跨尝试拼齐；最终准确父技、每条必需子技和对应HP门保持不变。遇到此类明确Miss，由根负责人有限重做完整合法准备连招，当前没有自动重做combo入口。首attempt父/两子全hit的旧合法证据不受影响。

## 精确checker与边界

新增`--whip-native-miss-observer-repro`：纯内存编码/读取本体Miss、子技/其它source/其它target、未标Miss零值、治疗、矛盾值、混合正伤害、拒绝/失败/取消；验证本体正例不能借子伤害或缺HP通过；验证S45144准确child/source/target/HP及Miss、raw0/flags1非命中、缺失各状态。S45144旧raw0/flags0预期的更正及最终统一验证见下一节。

初版隔离增量构建0警告0错误，日志`work/tmp/whip-native-miss-observer-build.log`；初版checker PASS，日志`work/tmp/whip-native-miss-observer.log`，仅保留其当时范围。当前完整消费图及B16转换checker已由根负责人统一构建并执行，准确调用产物为：

```powershell
dotnet F:/AI/hxsy/work/build/four-profession-final-miss-wire/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll --whip-native-miss-observer-repro
```

本观察器修改的`git diff --check`通过，没有生产源码修改，未运行server复用审计或全量测试。最终源码已纳入统一测试构建；纯checker和后续定向原生运行分别计证，不自动推定全部13行设计矩阵、概率组合或图形客户端已通过。

## 消费图及当前S45144转换补正

上述原checker曾将S45144 raw0/flags0误标为`non-hit`，该旧预期已依当前B16原证据更正，原编译/日志保留其当时范围。新增checker直接使用当前121011/121080、121083/121084、121087/121088，验证1999进入真实子根、显式移除与品牌条件导致单次准备范围；121106→End→121111验证End递归，独立无命令标记作非消费对照。准确子技“先前hit、当前Miss”在单次准备范围内只能得到当前`miss`，不能被先前结果补齐。另补HP raw0/flags0、flags1、非HP、混合正负和为0及raw低位9的反例。

当前中档真实子根121085/121086未带1823，不假称其已按说明消费品牌；它们仍由父根3103的状态条件保守限制在同一合法准备尝试内。观察器不据文本补生产规则，也不因原值差异放宽准确父/两子/HP正例。

本批仅改`FiveServiceLiveProtocolTests.Whip.cs`与`WhipNativeMissObserverTests.cs`，生产1999真实Miss出口由其负责人独立处理。中间态隔离编译的9项checker整型Contains推断错误已修正，原失败日志保留于`work/logs/20261017/whip-consumptive-observer-build.log`。随后双方冻结再统一编译；此前`whip-fixture-supplies`产物不含本节观察器更新，不能当作本节最终DLL。消费型图未满足必需child时保留明确Miss失败，若需重试则有限重做完整合法准备连招，不能单独重放终招或跨准备复用Prior子证据。

根负责人后续统一构建`work/build/four-profession-final-miss-wire/`为0警告0错误，`work/tmp/four-profession-child-miss-test-build.log`及`four-profession-whip-consumptive-observer.log`记录完整body/child解析与新增消费图/转换checker全部通过，包含真实1999移除根、三档当前专精图、End遍历与禁止跨准备拼子证据。旧中间失败和旧产物保留。

修复后的原生左1/60、右30/60完整行及左30唯一52982三请求分别在`whip-native-130443/`、`130609/`、`130732/`、`130900/`、`131035/`通过；终招首尝试必需52563、52999、52995/52996、52997/52998均为准确正命中，未借Prior拼接。右1合法前缀`123525`与备料修复后的尾部`124504`分别复用，原整轮失败保留。每个fixture均真实释放并准确清理。此批原生子结果没有随机Miss，不能把纯checker与公共机制中的强制Miss/致死改称为原生随机Miss重现。详细回执范围见[御神鞭专项](../implementation/combat/whip-protocol-observation-repair-20261017.md#本轮最终原生范围)，跨职业范围见[四职业矩阵](four-profession-party-protocol-20261017.md)；UI、画面与官服算法仍无新增验收。

血能突破道路五变种的当前严格补测[132156回执](../../../work/logs/20261017/whip-native-132156/receipts.json)另通过5个准确本体正例及5个撤旧键拒绝。52989同一保持尝试首段Miss、后续本体正伤和reason10完整，未靠重新拼接通过。旧52551拒绝窗有此前121006持续伤害导致HP-6064，但零52551本体/动作且血6→6；观察器按准确技能归因，不把旧DOT算成拒绝技能伤害，也不声称共享HP必须为0。旧104001五变种原件继续保留旧observer范围；本次exit0与真实释放清理见[驱动结果](../../../work/tmp/four-profession-whip-road-energy-results.json)。
