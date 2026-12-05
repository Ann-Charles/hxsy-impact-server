# 法书剩余项目公共修复与真实木桩验收（2026-10-21）

本批继续法书剩余五项：左专精52015、左右专精52009、左专精来源触发技能52868及右专精52005当前档位分类。使用保留账号5533、角色2965（组测法书），实际85级、左右专精均60级、经验均0、分配均为空；全程使用真实木桩，不打Boss，不降低等级，不回填虚假登记、资源、输入或效果。

法书本批四项独立通过、一项当前档位待验分类已沿公共集合保存；法书27通过/28已纳入，待验/复验1、专项2、来源待核23。全表477正式通过，661条历史。 四项逐场实测与五份single独审原件保持；公共集合统一提交时逐项验证、逐项保留原Review，共享一次最终保存/工作簿导出，不称五次独立导出。最终冻结点、View/账本/工作簿及只读ZIP独审同SHA绑定，旧656条历史前缀和其余20职业保持。

## 公共机制修复

### 固定发射体零时命令载体的准入

旧左52015实测确有原生取消，Map原件记录 `owned-summon-final-source-retired`。根因是原始零持续时间命令载体在同一提案中到达结束点，被普通依附召唤物的父源期限门一并拒绝；固定发射体本身已有独立、明确的有限召唤时长。原失败、原输入及正常释放原件保留于 `work/logs/20261021/skill-release-map3-five-book-left-suffix-002/`。

修复位于 `src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.OwnedSummonControlPhases.cs`，按完整资料形态处理非所属、仅承载出生效果的有限固定发射体：要求同runtime、同owner、准确效果与实例、完整无缺口发射体资料、正有限召唤时长、实例仍存在于最终提案图、`AppliedAt == ExpiresAt == proposal.Now`，并且本提案有该owner和实例的真实Added/Refreshed转换。普通依附宠物、旧过期源、已移除源、不完整发射体资料仍保留原拒绝门；没有按52015或模板ID放行。

`SharedScenePlayerOrbitSkills.cs` 同批增加准确轨道来源、QPC和退休原因诊断，帮助区分自然到期、来源消失、死亡、退休及cache变化；该诊断不改变轨道寿命判定。当前C表原值和现有服务端本地映射分别记录，不将C表冒充当前S表，也不把本地候选当官服公式。

证据：[修复范围与原失败绑定](../../../work/tmp/book-fixed-emitter-zero-carrier-repair-001-20261021.json)，SHA `df6ac492f300179cccafcf09e203ab60e4806146f7e2e48b10748955b62adb02`。其中早期“10000ms”是准备建议，已经由后述真实窗口失败和单独更正回执纠正，不能作为验收事实。

### 52009真实队列控制入口

旧52009的 `Inputs=[]`，异常 `invalid-current-skill-action` 出现在原生输入前，不能记为服务端拒绝。当前完整87列资料确认该控制键selector3、无动作、无root；它用于解析真实S37227队尾。服务端Targeted/Timing Catalog及“必须为当前生成队尾”的资源门保持原约束，没有将空动作泛化为零时长成功。

公共验收输入按 `BookVoid.ReleaseControls` 资料分类进入 `RemainingBookQueueController`：核本次连接真实S61419正登记和实际85/60/60档位；空队列时只发送当前正登记selector2普通技能自然增益，每次保留真实请求、结果、完整动作窗口和新S37227；随后以最新实际队尾定义、当前KFM/Motion和控制键实际rank取得本次临时资格，发送一个真实子技能包，最后核新序列且队列恰好去掉一个尾项。没有发送52009普通技能包，没有GM设置虚空资源，也没有将生成子项加入持久技能。

新typed独审单独回放来源、登记、资源队列、逐个准备请求、实际子输入、完整End、原生全流对应及准确Confirmed。旧canonical普通技能审核器保持原证据和原判定；控制键通过不等于所有生成成员、全部伤害/恢复、召唤AI或图形表现通过。

当前六个逻辑生成族来自当前C_Spell原值；52018..52022除原身份外字段一致，按original75分组并使用最小ID52018作本地代表。逻辑族等权抽取及代表选择是显式本地候选，官服权重、所有成员适用条件和图形行为未因此确认。未知字段仍保持未知，不新增V15参考。

证据：[新输入源码交接](../../../work/tmp/book-queue-controller-source-handoff-20261021.json)、[当前资料只读核对](../../../work/tmp/book-void-current-controller-source-20261021.json)。最终通过使用五项集合中绑定的独立review及其冻结审核工具；早期review版本、失败尝试与冷回放证据保留。

## 五项逐项结论

| 项目 | 本次真实输入与实际效果 | 独立结论和边界 |
| --- | --- | --- |
| 左52015 | `book-repair-left-52015-001`，普通原生输入，1个直接正结果，合计130819；准确接纳、动作和完整窗口，正常Confirmed | 本体释放通过。固定发射体、轨道子技能及各效果分别审核，不用父通过替代子通过。 |
| 左52009 | `book-repair-left-52009-001`，2次自然准备，实际队尾52018；控制键实际正登记、真实子输入、完整End及准确单尾消费 | 控制路径通过；未直发52009，未添加持久子技能。自主召唤AI问题单列保留。 |
| 左52868 | `book-repair-left-52015-002`，13秒普通父输入观察，唯一父/子cast与来源incarnation关联；7个子正结果，合计977513，直接HP闭合；自然退休后实际保留5698.8739ms | 来源触发释放通过，未直发52868、子项原生登记为0；固定发射体/effect HP单列，不混入轨道子结果。官方轨道几何和图形表现仍未验。 |
| 右52009 | `book-repair-right-52009-001`，2次自然准备，实际队尾52011；真实rank临时资格、子输入及准确单尾消费 | 控制路径通过；不把本次随机尾项代表为全生成技能通过。 |
| 右52005 | 真实角色85、右专精60，epoch60/v378正常Confirmed；当前source及6张原始S61419核准：C_Enchant原50834第三槽宏2304按52005→52017合法替换，52017正登记88，原项无正登记，整场未直发52005 | 保留Counted=true待验；属于当前合法替换分类，不能改写为玩法故障或释放通过，也不借52017的通过授予52005。1–59档仍缺真实合法档位/登记/输入证据；90–99档同ID候选须按其实际档位与当前公共Catalog另行核准。 |

五项准确独审原件：

- 左52015：[原canonical review](../../../work/tmp/book-repair-left-52015-001-review-20261021.json)，SHA `ad117bc045dcfd823f8813d3607bcffb98766669335c2a8d6e337e0a95d7f6cf`。
- 左52009：[最终typed review004](../../../work/tmp/book-queue-control-left-004-review-20261021.json)，SHA `da058a4163189579320479eb2f7007ca722380c36d6503def3979c7d21ed191e`。
- 左52868：[第二场独立review](../../../work/tmp/book-repair-left-52868-002-review-20261021.json)，SHA `8df19a90e737c5871800396670f7f60c833f6a434194c872015c03f0bcb7a90c`。
- 右52009：[最终typed review002](../../../work/tmp/book-queue-control-right-002-review-20261021.json)，SHA `f5d30eca04d2a5ba207a06a49613f2cd01cbcc5045f0fa1b9935998b84ea4340`。
- 右52005：[当前档位待验分类](../../../work/tmp/book-right-52005-current-tier-classification-002-20261021-nonpass-review.json)，SHA `048599cfd2a76f7e601730c56b091e7bcd3993d21c379d4d005ee9c785871681`。

交付集合只搬运上述五份独立记录，不产生新释放判定：[五项审核集合](../../../work/tmp/book-remaining-repair001-reviewed-collection-20261021.json)。最终保存结果由下述不可变稳定点及只读ZIP独审核准，本报告只读取冻结View/账本和已完成的工作簿独审，不读取活动工作簿。

## 52868第一次不足尾窗及重测

第一场 `book-repair-left-52015-001` 的木桩确实触发了轨道：8个子正结果和实际Map切片存在。但轨道在请求后约4秒才出生，原观察在自然退休后只剩423.6799ms，最后子结果后只剩739.275ms，未满足独立1500ms尾窗门。第一份子review保留 `Records=[]`、`Status=unproven`、ExitCode1；本体52015独立通过不改变这个失败。

标准重合双木桩仍可满足当前候选轨道的接触判定，几何可触发与窗口完整是不同的验收条件。先前“10秒足够”的静态建议已明确更正，不将名义观察时长当成实际完整寿命。第二场使用13秒观察并单独核准真实来源、轨道生命周期及5698.8739ms退休后尾窗后通过；未延长第一场原件、补造帧或放宽1500ms门。

保留：[第一次子审核失败](../../../work/tmp/book-repair-left-52868-001-review-failure-20261021.json)、[静态建议更正回执](../../../work/tmp/book-orbit-static-window-advice-correction-001-20261021.json)（SHA `3af6b77317e7d08126f9f9425b44bd6a91c2093ce6916cfc5b685435e20b28cd`）、第二场原始目录 `work/logs/20261021/skill-release-book-repair-left-52015-002/` 及上述独立review。

## 召唤物自主AI仍待处理

左52009场原Map记录召唤物actor3221226317、template39200在 `2026-10-21T16:20:40.4283892+08:00` 至 `16:20:43.3208683+08:00` 出现4次 `owned-summon-current-ai-action-unavailable`。首次早于实际队尾输入，不能归为本次控制键或实际队尾的接纳失败。该自主AI问题已经写入左控制键最终review的Issue，继续作为独立待修效果问题。

两侧控制键的准确登记、自然准备、实际队尾输入、End及消费均有独立证据；保留自主AI问题不撤销这些已通过的控制路径，也不宣称召唤物AI已经通过。没有通过过滤原日志或删除问题取得通过。

## 六段真实会话与业务数据保留

| 会话顺序 | 运行 | 正常Confirmed后epoch/version | 实际业务变化 |
| --- | --- | --- | --- |
| 起点 | `retained-book-remaining-repair001-before` | 55 / 352 | 左专精0，HP1，装备耐久94。 |
| 1 | `book-repair-left-52015-001` | 56 / 357 | 同一装备耐久94→93。 |
| 2 | `book-repair-left-52009-001` | 57 / 364 | 同一装备耐久93→92。 |
| 3 | `book-repair-left-52015-002` | 58 / 370 | 完整Profile/Inventory/Currencies无变化。 |
| 4 | `book-repair-right-select-001` | 59 / 374 | 一次公开C64683切右；只改变SelectedBranch及公共切支冷却。 |
| 5 | `book-repair-right-52009-001` | 60 / 378 | HP1→10573，实际本人HP增量合计10572；不归因于未经单独证明的某个技能。 |
| 6 | `book-repair-restore-left-001` | 61 / 383 | 一次公开C64683恢复左；只改变SelectedBranch及公共切支冷却。 |

最终owner不存在、lease为0，准确正常Confirmed；角色恢复左专精0、85级、左右60/60、经验0、空分配。六段epoch连续55→61，未清owner、伪造回执或删除账号/角色/业务数据。

完整净差只有：

- 持久HP 1→10573；MaxHP仍46115。各场S53742增量、S45144属性向量和S57191绝对HP单独保留，绝对值不加进增量；在线捕获窗与持久inspect窗分别记录，未凭差额补造治疗或晚到帧。本批没有GM HP准备。
- 公开两次切支后 `WeaponExpert.ChangeReadyUtcMs` 从1792566217109变为1792571541439；最终SelectedBranch回到0。真实C64683、准确post-input属性1049、完整S59414和实际授予/替换均核准，冷却按当前公共now+10000ms范围核对。
- 装备instance1119798/template17392耐久94→92，两场各磨损1；重复相同绝对通知不重复算磨损，未退款或回写。

其余完整Profile、12件物品的身份/位置/属性、6个容器、所有材料数量、道路、点数、等级/经验、专精分配、金币9974000及全部货币行保持。材料数量净变化0；没有用资源准备耗材之外的新增数据替换旧物品，也没有自动清理保留身份。

证据：[最终六段业务独审](../../../work/tmp/book-repair-final-retained-business-independent-audit-001-20261021.json)，SHA `aca62f8181512d03677e559f65abb2d6132e4928bfb369d9005a639a520c2f4b`。该独审重核109个绑定原件，四场逐场冷回放已冻结业务helper004，两场选支逐字核完整snapshot、Archive连续提交和准确Confirmed前缀；只读文件，不执行native、PG探针或工作簿/账本操作。首场原业务helper003及其输出、后续004及各场输出全部保留。

## 构建、验证和验收边界

- **源码与资料**：公共固定发射体准入和轨道诊断、真实队列控制输入及typed审核分别有来源和冻结工具。当前样本game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、资源索引SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Spell V.16/87列SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。未知字段和服务端候选公式没有被本批升级为confirmed。
- **必要构建与运行发布**：[生产构建证明](../../../work/tmp/book-remaining-repair001-product-build-proof-20261021.json)记录一次必要增量生产构建成功；其 `Deployed=false` 只描述构建当时，实际部署另见[本批五服务运行证据](../../../work/tmp/book-remaining-repair001-published-20261021-fleet.json)、ports及dependency hashes。最终harness使用[002构建证明](../../../work/tmp/book-remaining-repair001-harness002-harness-build-proof-20261021.json)，构建与真实原生验收分开。
- **相关集中验证**：仅引用本批公共固定发射体准入/期限专项及队列纯契约复现的既有执行原件，不重跑。第一次纯测试因合成模板900503超ushort范围发生Overflow，失败日志保留；仅把测试模板改为60001后进行必要harness002构建，生产实现未因此改动。见[测试输入域修正记录](../../../work/tmp/book-fixed-emitter-test-template-domain-correction-002-20261021.json)、`book-remaining-repair001-fixed-emitter-admission-lifetime-002-20261021.log` 和 `book-remaining-repair001-remaining-book-queue-controller-repro-20261021.log`；两项原始CommandExecution均exit0，见[集中执行原始回执](../../../work/tmp/book-remaining-repair001-focused-execution-receipts-20261021.json)；原空日志与准确退出事件一并保留，未重跑。未进行全量测试或全职业回归。
- **真实原生**：本批四个战斗会话均为保留真实角色的木桩输入，两次额外会话只做公开选支和恢复。接纳、动作、完整End、准确资源消费、来源触发、HP及正常Confirmed由对应原件分别证明；端口健康或进程ExitCode不能替代这些事实。
- **公式与效果**：本批未证明官服伤害/治疗公式、虚空权重、全部生成成员、全部专精/冒险之路效果及召唤AI完整行为。固定发射体/effect HP与52868直接子结果明确分层。
- **图形与Boss**：未做游戏图形客户端表现验收，未打Boss，也不据此宣布21职业全技能通过。
- **保存边界**：此前左52015单项保存的record阶段失败原件继续保留于 `work/tmp/book-repair-left-52015-001-20261021-saved-stage-failure.json`。首次record因旧历史证据绑定的RemainingInputs.cs已随当前修复改变而拒绝，并非本次技能释放失败；当时无新record提交。从原冻结副本恢复RemainingInputs.cs及RemainingReleaseAcceptance.cs的准确旧SHA字节，按内容地址归档；公共只读skill_release_evidence.resolve_saved_evidence仅对完整旧row在准确656历史点的成员证明启用该旧源码，仍核旧Path/期望SHA/manifest/旧row与EvidenceHash索引；不换当前SHA、不改旧记录，不放宽日志/原生/review门。见[准确旧源码恢复独审](../../../work/tmp/saved-source-evidence-recovery-prefix656-audit-001-20261021.json)和[只读解析正负检查](../../../work/tmp/saved-source-evidence-resolver-positive-negative-proof-001-20261021.json)。新五项集合通过公共入口逐single核准并统一保存；旧失败和全部旧review继续保留。

## 最终保存与不可变证据

法书本批四项独立通过、一项当前档位待验分类已沿公共集合保存；法书27通过/28已纳入，待验/复验1、专项2、来源待核23。全表477正式通过，661条历史。

| 稳定证据 | SHA-256 |
| --- | --- |
| `work/tmp/book-remaining-repair001-collection-20261021-saved-immutable-point.json` | 1249bc7d2955ef2ec6a6e907db0488f901598a86de2860ae3bfa85b3eb7926cd |
| `work/tmp/book-remaining-repair001-final-independent-savedzip-audit-20261021.json` | 635a1a60e1177bdddab9e58ac371acc3f4fbab2f458175d69670074beb0a562c |
| `work/tmp/book-remaining-repair001-final-visual-qa-20261021.json` | 7f3728181d91ada0a02a92a2b534c60700e364c8af851b65ba17413c2a7fa220 |
| `work/tmp/skill-release-point-snapshots/b314e0dd7f753e0e45fa56bdb88256e0b075e5f9ed66ebfa281cd41a709d98e5/职业技能释放验收.xlsx` | b314e0dd7f753e0e45fa56bdb88256e0b075e5f9ed66ebfa281cd41a709d98e5 |
| `work/tmp/skill-release-point-snapshots/84c4bc2c3ca75b0c1cad5e97e9326b08087255c172418d9010932ae58e436215/export-view.json` | 84c4bc2c3ca75b0c1cad5e97e9326b08087255c172418d9010932ae58e436215 |
| `work/tmp/skill-release-point-snapshots/7f3055e9868df480c8e6850c1f7f83448228285a76d206c529a72581e55294cf/combat-skill-release-acceptance.json` | 7f3055e9868df480c8e6850c1f7f83448228285a76d206c529a72581e55294cf |
| `work/tmp/book-repair-final-retained-business-independent-audit-001-20261021.json` | aca62f8181512d03677e559f65abb2d6132e4928bfb369d9005a639a520c2f4b |
| `work/tmp/book-remaining-repair001-focused-execution-receipts-20261021.json` | 47f85448d52387e216253eeeeaab4d37c54ee4e8cc53612df347338b576d6e1e |
| `work/tmp/saved-source-evidence-recovery-prefix656-audit-001-20261021.json` | 8b11d64c631c6119b59527579378dc6ffeac6e05033e4f49dc58a14898c9c24d |
| `work/tmp/saved-source-evidence-resolver-positive-negative-proof-001-20261021.json` | 2dbd95e4bda1ed8601f78f5688083f7ec90a6137d3c4f6c5e04b40666e340787 |
| `work/tmp/book-remaining-repair001-reviewed-collection-20261021.json` | 2c08956ded9c194d97d1b873cb0aed3a030115ac2663284920150c15790a8000 |

首次ZIP独审工具把待验52005的Facts误设为必须空对象而保护拒绝；真实single原件为各Facts明确false。失败回执[原件](../../../work/tmp/book-remaining-repair001-savedzip-audit-first-failure-20261021.json)保留；新002助手只要求Facts与独立single整行的原allfalse逐字一致，未改账本、工作簿或任何验收判定，随后对同一保存点完成只读ZIP独审。

工作簿265公式、1222Key、509来源及原M:R观察值/类型保持，全部正式显示与冻结View一致。本报告只宣布本批四项通过和一项待验分类的已保存结果；不宣布所有21职业、全部效果或图形表现完成。
