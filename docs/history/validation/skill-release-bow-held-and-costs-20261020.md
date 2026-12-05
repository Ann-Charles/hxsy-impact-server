# 木桩释放验收：战弓蓄力、保持与耗材边界

## 范围与阶段结果

接续[拳刃批次](skill-release-fist-public-fixes-20261020.md)，继续“先完成21职业全技能”的逐项木桩验收。战弓复用原保留角色2974、mask512、原选择键`remj`，等级85、左右专精60及原Road进度保留，只打木桩47941。未创建或删除夹具，未强授技能、资源或冷却，未清owner或伪造Committed/Confirmed。

静态来源仍为当前Impact `18.0.1.58`规范库，game SHA256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA256为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。资料原值、公共服务端候选、原生观察与工具资格分开记录，不新增V15依据。

本批完成范围截至050：左右普通各9项，另有各自的跳跃、二段跳、源神召收六专项，以及右分支真实关联触发52860，共25项分别取得独审并逐项保存。接续原83项后为108项；044只登记独立成本合并review一次。实际记录与后续新增结果，以[唯一账本入口](../../modules/combat-skill-release-acceptance.json)为准，[可读表](../../modules/combat-skill-release-acceptance.md)和工作簿均为派生视图。

这25项不等于战弓全技能通过。62009追击、低档位、Road Kind3和隐藏/间接来源继续保留独立边界，不能从分母消去后宣布21职业完成。52860单独核父来源与完整寿命/尾窗，仅计自动条件触发，不冒充直接输入。

## 原件、正结果与准确释放

原件目录为`work/logs/20261020/skill-release-<Run>/`，独审为`work/tmp/skill-release-<Run>-<Skill>-review.json`。保留来源/登记快照、真实输入和keyup/Stop、原始帧、完整观察、准确释放及Map stdout/stderr完整追加段。下表本体正结果由准确S8941技能、本人source、正数及非Miss/治疗flags重读核对，不把HP总变化或附带子技合入本体数值。

| Run | 分支 | 技能 | 本体正结果/合计 | 本次释放与效果边界 |
| --- | --- | --- | ---: | --- |
| bow-left-normal-039 | 左 | 52301 三重矢 | 3 / 255210 | 满蓄后释放，完整动作窗 |
| 同上 | 左 | 52302 冰棱箭 | 1 / 244155 | 满蓄及实际keyup，完整动作窗 |
| 同上 | 左 | 52303 次元魔矢 | 1 / 231841 | 满蓄后释放，完整动作窗 |
| 同上 | 左 | 52304 风灵祝福 | 0 | 真实动作及自身51150、52304/source496；增益完整语义另验 |
| 同上 | 左 | 52305 蚀毒箭 | 2 / 281648 | 满蓄后释放；全部持续效果另验 |
| 同上 | 左 | 52306 光翼强射 | 1 / 448393 | 满蓄及实际keyup，完整动作窗 |
| 同上 | 左 | 52307 箭雨风暴 | 1 / 339411 | 满蓄后释放，完整动作窗 |
| bow-left-cost-040 | 左 | 52308 精准灵气 | 0 | 真实动作及新52357/source498；不声称治疗或准确扣物数量 |
| bow-left-keeping-041 | 左 | 52309 魔翼速射 | 18 / 563197 | 真实StopKeeping、同cast最后周期完整End及reason10终态 |
| bow-right-normal-042 | 右 | 52301 三重矢 | 3 / 260015 | 满蓄后释放，完整动作窗 |
| 同上 | 右 | 52304 风灵祝福 | 0 | 真实动作及自身51150、52352/source502；增益完整语义另验 |
| 同上 | 右 | 52305 蚀毒箭 | 2 / 259835 | 满蓄后释放；全部持续效果另验 |
| 同上 | 右 | 52306 光翼强射 | 1 / 347182 | 满蓄及实际keyup，完整动作窗 |
| 同上 | 右 | 52307 箭雨风暴 | 1 / 318716 | 满蓄后释放，完整动作窗 |
| 同上 | 右 | 52839 次元魔矢 | 1 / 237537 | 当前右60实际替换52303，满蓄及实际keyup |
| 同上 | 右 | 52842 冰棱箭 | 1 / 273708 | 当前右60实际替换52302，满蓄后释放 |
| bow-right-linked-043 | 右 | 52310 虹晶贯射 | 1 / 280533 | 本行核父技能完整释放；52860独立条件触发及有限寿命另记，完整轨道语义另验 |
| bow-right-cost-044 | 右 | 52308 精准灵气 | 0 | 真实动作及本人增益；13394实际扣1，原生帧和Confirmed库存独审闭合，无治疗声称 |
| bow-right-ground-045／bow-left-ground-048 | 各自 | 62005 跳跃 | — | 各自真实原生输入、运动/结果及计算飞行结束窗通过 |
| bow-right-air-046／bow-left-air-049 | 各自 | 62006 二段跳 | — | 实际第一跳产生合法正高度后再二段跳；准备输入不重复计数 |
| bow-right-eidolon-047／bow-left-eidolon-050 | 各自 | 62029 召唤/收起源神 | — | 各自原有编队伙伴真实出生、owner/状态、正常冷却后准确收回 |

043的52860另取得独立review：当前原始link为`52860$1$0`，实际父技能52310正登记/满蓄输入、source504新根及独立child cast67/原生S47988与同cast准确Map接触闭合，六次S8941正结果合计29886。子技自身观察4050.436ms，覆盖当前本地2秒轨道候选寿命和1.5秒余量；父source撤除后另观察1529.6298ms、最后子结果后2535.1833ms。S8941本身不带cast，由唯一父输入、唯一子投射cast和准确Map接触身份/数量共同关联。未声称完整几何、精确field-retired标记、官服公式或图形表现；52310原始HP总变化还包含其它通道，不能写成父技能伤害公式。

独审为`work/tmp/skill-release-bow-right-linked-043-linked-orbit-52860-review.json`，SHA256 `59e5e341b8504674748e4285a47a2223a08a7d5aba5a9975178dc3842b799316`。没有直接52860请求或其正登记，仅新增右分支条件触发一项。账本现按来源种类区分既有event-carrier和当前明确linked-orbit；后者验证真实RawLink及有序root→child路径，不伪造CarrierEffectId。未知种类、错link/路径/child及伪carrier拒绝；连同补充审计哈希/前缀保护共35项纯检查通过，未新增原生请求。

| 已完成Run | 正常释放epoch / assetVersion | 持久与归属 |
| --- | --- | --- |
| 039 | 24 / 302 | Confirmed=true、Retained=true、OwnerPresent=false、LeaseUntilUtcMs=0 |
| 040 | 25 / 307 | 同上 |
| 041 | 26 / 310 | 同上 |
| 042 | 27 / 315 | 同上 |
| 043 | 28 / 319 | 同上 |
| 044 | 29 / 323 | 同上，另有准确成本后库存读 |
| 045 | 30 / 325 | 同上 |
| 046 | 31 / 327 | 同上 |
| 047 | 32 / 330 | 同上 |
| 048 | 33 / 333 | 同上 |
| 049 | 34 / 335 | 同上 |
| 050 | 35 / 338 | 同上 |

十二场wrapper均真实exit0，角色均正常Confirmed且保留。各独审核Map stdout/stderr追加段字节数及hash、完整观察、准确本人/技能和释放；最终交付证明另核运行原文件的准确追加区间。退出0和角色Confirmed分别记录，不能单独代替技能通过。

## 蓄力工具的原拒绝与满蓄门修复

039最初普通独审中，52302、52304、52306各exit0并生成review；52301、52303、52305、52307各exit1，没有旧review产物。原调用错误来自本轮工具调用历史，未另存stderr文件，原断言为：

```text
scripts/dev/review_native_skill_release.py，main旧line161
assert all(f["At"] >= ups[0]["At"] for f, raw in actions)
AssertionError
```

这是旧工具要求所有action晚于keyup的拒绝，不是产品失败、未定义变量或NameError。四项原生运行本身已有真实接纳、动作、本体正结果和正常角色释放。原调用失败保留，没有捏造stderr文件或旧review，也没有重跑四次原生输入来替代旧证据。

修复针对全部当前蓄力输入：从同次原始S40994核定技能、实际准备tenths、target/context及接纳/播放准备位；核当前原始87列定义、真实登记rank、输入与保存帧一致。以实际QPC频率10000000计算向上取整的`FullPreparationGateAt`，真实action或资格化actionless新根及真实keyup均不得早于该门。仍要求一次准确原始输入、唯一cast、完整最后Motion End及观察余量、无丢帧/非预期取消/运行错误。

| 039技能 | 接纳至action毫秒 | 接纳至keyup毫秒 | 实际先后 |
| --- | ---: | ---: | --- |
| 52301 | 1626.2660 | 1750.0196 | 先满1500ms，再action，后keyup |
| 52303 | 1628.1751 | 1750.3040 | 同上 |
| 52305 | 1549.7552 | 1750.0049 | 同上 |
| 52307 | 1631.9143 | 1750.0048 | 同上 |

准确原件观察为“满蓄后、keyup前释放”。冻结公共调度源码能够解释满蓄先推进的资格，但**没有当场准确Map held-release cause日志**；新review明确保存`ServerTimingCause=not-recorded-by-this-audit`，不伪造服务端因果或把源码推断写成日志事实。后续042也按同一门核定，兼容keyup前/后合法顺序，没有职业或单技能成功例外。

工具修复后的30项内存/脚本窄验证全部符合预期，包含七份真实原件路径、满蓄前一tick拒绝/恰到满蓄允许、keyup早于门/缺失/错误/晚于窗、原始准备值与上下文错误、rank错误、多个cast、完整End少一tick、丢帧、真实取消/运行错误及actionless新根前后边界。此过程不发新原生请求，不编译或部署产品，不改账本和既有review。

证明为`work/tmp/bow-039-held-full-gate-narrow-proof.json`，SHA256 `77ca0a4a5be65bd2be341d05906646449f8da47899076a924163b1d0bab5e3d9`；当时reviewer源码SHA256 `2ea3b012a8206ecdc8c397a5911aeb21dce3032242f0030a47af77c5deb419df`。旧三份review与039全部原件的保留hash均重新匹配。`work/tmp/bow-held-reviewer-fix039040-handoff-20261020.json`记录四份首次成功新review与040资格化结果；没有覆盖旧review。

## keeping与耗材的有限结论

041魔翼速射准确cast50，三个动作周期0/1/2，真实`A8CE` StopKeeping后同cast/cycle2记录`reason=release`。Map最后周期`endAt=1907.1944164`，实际完成`elapsed=1907.1975032`，终态发送QPC `132510337665`，原生reason10终态接收`132510346983`；完整观察到`132536965317`。本次只证明主动停止与最后完整End，不扩大为耗尽、最大持续、死亡或其它终止原因均通过。

040旧工具将精准灵气误按Recovery启发分类，运行前实际HP=1只是该旧准备行为。原件可见一次动作及新52357/source498、1层、18000tenths，没有伤害、治疗或HP增量；HP1不成为治疗证据。旧工具没有保留足以独审准确库存数量的前后证据，因此040仅通过释放及当次增益，不声称消耗多少件、库存提交数量或治疗量。

本批共同工具已补当前实际耗材来源和准确前后数量证据：离线before复用原Rebuild的同一次InventoryStore读取；只有真实成本输入才在本epoch正常Confirmed后增加一次after读取，并再核owner/version。按实际内部ContainerId=0标记可扣资格，所有同材料非0容器仍保留，不能把所有Bag/group都当作可扣。持续保留4480、8383、17962、52719、8831五种原生库存帧；预期扣物及expectedHex仅由公共纯planner/serializer生成，不发送、不当作实际原件，也不依据receipt.Accepted推断扣物成功。旧Recovery启发本批未改；两场HP准备不构成治疗证据。

044独立审计直接解实际S8383、S17962和S52719：13394为type57/stack100，容器0/group0/slot0的实例1208931从97减至96，slot1实例1208932保持100，可扣总数197→196；DataItem除count两字节外相同。两个更新均处于唯一真实C41097/52308输入窗，当前正登记88、原36/index35明确13394。库存捕获与整场原始帧逐Hex相同，未见补发或退款；成本后真实InventoryStore读取前后owner均为正常Confirmed的epoch29/version323且无owner。非0容器行在本例为空，非0占料、耗尽移除及拒绝不扣物未由本例实测。

成本独审`work/tmp/skill-release-bow-right-cost-044-13394-independent-audit-20261020.json`，SHA256 `a3524c98c387c1f26e40273b939ea1fe7e48cfc414a54b59165693c69a128683`；31文件哈希均重新匹配。只登记新`skill-release-bow-right-cost-044-52308-cost-composite-review.json`（SHA256 `95f2d926b22d037a093a6cf4380b5c9770f0b18d380fa8e16a46056e90acf56f`），它补入原正常释放review与真实成本证据，原normal review不覆盖，不重复计数。040继续保留原有限范围，不回填未观察的库存数量。

## Buff来源读取修正与旧证据重证

复核043子技时发现普通独审工具把S17501整帧offset24读为u16；该位置混入Field60高字节，只含source最低字节，既会误判已有来源为新来源，也会错误关联召唤物。当前`BuffPackets`及协议正文已明确：Add的source为整帧offset25的完整u32，Remove为offset15的完整u32；它是来源区分键，不能当作施法者或cast。公共工具已改为准确长度/optional尾字段检查及完整键读取，授予来源按实际Add/Remove、出生/撤除回放，actionless新根必须不在准确Before中。30项纯检查包含截帧、同低字节碰撞、Field60干扰、已有来源、错源撤除及真实026授予；原review与原生记录未覆盖。

只读扫描覆盖修复前117条账本前缀，其中110条历史通过、107项当前通过；早期聚合、普通动作、24专项及10自动子技分别核用途，不凭缺少同名字段断言未受影响。实际有四项依赖该门：

| 上下文 | 正确来源及重新资格 |
| --- | --- |
| 火炮左52107／018 | 51130、51393/source505调用前均不存在，合法新self-child成立 |
| 火炮右52882／019 | 51130、51217、52882/source508调用前均不存在，无动作释放仍由准确新根闭合 |
| 火炮右51205／026 | 授予51398及自有召唤物51194、51269均为source523，调用时准确来源仍活 |
| 拳刃右52210／031 | 51116/source480调用前已存在，剔除这条刷新；52210/source480本体新根调用前不存在，可独立支撑 |

四项均用修正后的公共工具另写新review并实际exit0，不新发输入、伪造native批次或重写原记录。普通有动作项即便旧review另列QualifiedEffects数字，这些旧偏移数值同样不能作为正确来源语义证据；其通过门由独立真实动作成立，不表示旧数字正确。原失败、旧错值及原review哈希均保留，补充审计按原上下文及旧/新review哈希绑定，独立于新增043子项。顶层VerificationAudits只追加审计路径及SHA256，不改变记录或计数，并拒绝旧审计前缀删除/替换/重排。

不可变补充审计为`work/tmp/native-buff-source-ledger-117-impact-audit-20261020.json`，SHA256 `f5edcd8b356c276b1dc5ccac47c72b364afbbf8ae58086108f70e8c7b9f8cde2`，已绑定至账本。四份新review分别为`work/tmp/sourcekey-u32-replay-{cannon-left-018-52107,cannon-right-019-52882,cannon-right-conditional-026-51205,fist-right-031-52210}-review-20261020.json`，准确旧/新哈希、原ordinal及before/生命周期均见审计包；需保留历史错值时读原件，当前资格读补充审计。当前118条历史/108项通过包含后来新增的043子项，不将它假写进此前117条审计范围。

## 产品冻结、账本工具与待验边界

039～043固定使用已发布fix005产品，Core SHA256 `763B139E5E4FE1241050B5166826919798EDD6003B252F0C4FDC096299082166`；共用已核对的fix006工具DLL `2CA256BE00511915B889FE89C928759CA80C731325203CA4A6386E9639325E67`。本批未修改、重编译或重启产品；脚本独审门修复与后续工具构建单独记录，不冒称新的产品部署。

044～050使用cost007工具：46份冻结来源，工具仅一次必要增量编译，26.61秒、0警告/错误，`BuildProjectReferences=false`；DLL为`A8D2D1A6EE7712187B91007373F4005BB39C62C7D1EDE5330805EF94D17691E5`。190产品来源和196工件均复核未变，Core仍为同一763B构建，无产品构建、服务操作、迁移或旧窄测试重跑。三份test源码先经Roslyn纯语法解析零诊断，再由实际工具编译和044成本原生验证证明各自范围。构建证明为`work/tmp/skill-release-bow-cost007-harness-build-proof-20261020.json`。

`server:reuse:check`仅接受server产品源码，本批test-only调用不适用：首次默认uv缓存权限拒绝，设进程缓存后明确返回`Not a server source`，原调用与`work/tmp/skill-release-bow-cost007-reuse-20261020.log`保留。没有拿无关产品文件代刷成功；产品未改，复用此前有效产品检查。不能把该入口的拒绝写成通过，工具语法/编译与实际验证分别记录。

本批另完成[验收账本Schema2分片](../implementation/tools/skill-release-ledger-shards-20261020.md)：迁移时原canonical404240字节、93条历史/83项当前通过，原顺序、记录、元数据及EvidenceHashes/Review逐项相同并再核原件，原失败保留。精确Schema1副本只放work/tmp，未创建数据库备份；canonical入口不变，四片均不超过128KiB，manifest由2795字节起步。34项纯文件窄检查通过；Windows普通symlink特权不足的原结果保留，另用真实junction验证解析后别名拒绝通过。分片hash、末片滚动、写锁和原子索引测试只证明工具存储边界，不新增技能通过项。具体证明为`work/tmp/skill-release-ledger-shards-{file-validation,junction-validation,migration-proof}-20261020.json`。

战弓范围只读计划`work/tmp/skill-release-next-bow-plan-20261020.json`继续有效：52837/52840与52838/52841是已知低档替换，不能降级现有60级角色或强授凑覆盖；52311/52318仅有条件替换原值，来源与完整门仍未资格化；52319、52321～52332等不擅自改称被动或不适用。26个Kind6/7/9间接来源不等同26个手动按钮。Road Kind3混合职业53070/53071/53072仍缺当前公共定义/登记准入，不能因静态Road投影有授予ID就宣布可以施放。

62009当前客户端自身C41097输入链已有依据，但准确选中目标incarnation及实际受击浮空高度轨迹的公共执行仍未实现/验收；不能用施法者跳跃补验。当前只读方案`work/tmp/pursuit-public-trajectory-next-batch-plan-20261020.md`核对mode4零初速、正activation消费依据，并提出同一静止支撑锚点的显式本地候选；未知/不同框架仍拒绝，不拿相对rise冒充mode7绝对Z。它仍是待实施方案，不计通过。六专项各自有分支原件；跳跃没有落地ACK/图形物理证明，源神召收不替代成长、自动技能、跟随或完整战斗效果。

044～050及043子项各自原件、准确Confirmed、独审和逐项保存均已完成；每次保存后读取实际ZIP/XML核当前全部状态、来源键、计数标记及133个公式缓存，均零错误单元格。最终watcher与完整导出均实际exit0；六张当次预览（进度、技能、联动来源、当前职业、专项、条件）已逐张目视，表头、状态、换行与计数可读。最终工作簿SHA256 `ecb48553e5883a6f85cd69adc3025b18b7d18c34dc4063513ba07ad9f0edeb25`，派生view SHA256 `a611a8caff4171edde77a053f835a8f164b91848f682184535655b07a46507a7`；21职业/1208上下文/509间接来源，汇总为467纳入、108通过、359待验、144专项、532来源待核，133公式/零错误。

只读注册原件复核为`work/tmp/skill-release-registration-replay-bow-050-20261020.json`，108个已通过上下文均有准确本人或触发父的实际正登记，覆盖46组原始frames，不代表子技存在直接登记。最终`work/tmp/skill-release-bow-final-originals-proof-20261020.json`（SHA256 `5dd336f7f8255b77bbc8ceedc02cb132b1743a2c44f680aa3017156de97851a4`）重核118条历史的所有现存证据、补充审计哈希、十二场wrapper真实exit0及Map stdout/stderr每段原始起止字节与不可变副本完全相同；角色2974最终epoch35/asset338，正常Confirmed、owner不存在/lease0且Retained。没有新建数据库探针、全库巡检、备份、迁移、Boss或后续原生批次；所有账号、角色和业务数据继续保留。
