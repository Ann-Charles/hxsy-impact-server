# 拳刃满层释放和连续窗口耗尽的最小原生验证方案

## 方案阶段性质

本节记录的方案阶段只读当前规范库、公共源码和001/002/003/008/009原件；没有登录角色、发协议、访问业务PG、构建、修改tests/src或启停服务。真实拳刃仍为原账号5541、角色2973（remi）；不得与正在进行的Boss批次并发取得该身份或打开独占journal。

当前规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，Game/index身份沿用本目标已核当前样本。静态来源C_Spell SHA256为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`，C_Enchant为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。本次精确原行、旧原帧导出和原件哈希在`work/tmp/remaining-knuckle-next-native-plan-evidence.json`。旧批接纳、拒绝、CD和层数没有回填或改写。

## 先区分总次数与请求数

52836当前完整bit42、selector0三变量为`key0=3/key1=60/key2=10`，组key为52205。公共候选将它解释为首发加额外3次，即**总共4次接纳**；60t为6秒连续窗口，10t为1秒短重入。完整CD来源raw100t，经当前角色正常速度/冷却计算后写入运行profile；不能把它硬定为10秒。52834/52835为额外1/2次的同族来源，不得假称它们均给4次。

公共状态只在完整接纳后扣一个次数；SkillPending、Cooldown或其它拒绝不消费。窗口和完整CD都锚首个完整接纳，后续施法不滑动重开6秒。第4次接纳消费最后一个附加次数后，后续使用受到原完整CD剩余值约束。自然窗口到期也会恢复完整CD，但它和次数用尽是两项不同证明。

008确有五请求、四接纳，但第2请求是SkillPending；最后一条只是第4接纳，并没有真正的下一次超量探针。其S3857对52836与52205两别名同步：前三次接纳各10t，第4次为51t，构成窗口转完整CD的实际证据。009约6.659秒后的Cooldown拒绝证明的是窗口到期门，不可移作“6秒内第5次耗尽”。

**原生没有单独的Remaining次数DWORD。** 应按4条实际S40994接纳、源策略和第4次完整CD发布推导“候选计数归零”，不得伪称S8034或S3857有这一字段。精确Map日志中的Cooldown原因仍需独立核对。

## 原生状态字段和输入资格

| 原生帧 | 本场读取用途 |
| --- | --- |
| C59811 | U16技能、U32原始实际敌actor、U16=0；保持原登记和正常资格 |
| S40994，14字节 | 技能U16@2，准备t U32@4，上下文actor U32@8，接纳字节@12；每请求保留独立接纳/拒绝 |
| S16863 | 实际own action与cast identity；只收到接纳不能推定动作结束 |
| S3857，18字节单元素 | 剩余CD U32@6，技能/组key U32@14；同时保留52836和52205别名原帧 |
| S17501 | actor U32@2，effect U32@6，剩余t U32@10，stack U16@15，sourceKey U32@25 |
| S28356 | 同actor/effect，sourceKey U32@15；准确撤源，不用后代同ID冒充 |
| S8941 / S45144 / S53742 | 分开C_Spell结果、C_Enchant结果与权威HP；先前cast后段不可归下一被拒请求 |

在窗口内不需要缺血或GM改HP：52836为合法已登记攻击，无道具/形态前置，使用既有高HP校准目标即可。仍须保留真实角色存活、武器、已学值、距离、目标存活、完整动作/独立cast gate和实际冷却门。原生Miss可证明接纳和次数消费，但不能作为正伤效果通过。

## 最小helper草稿与接入范围

现有runner的`HXSY_REMAINING_REPEAT_WINDOW_PROBE=1`只是跳过自动完整CD等待；每次仍重新定位、选敌并至少观察1000ms。固定`REPEATS=6/OBSERVE_MS=1100`有机会到达真正超量输入，但无法保证它仍在原6秒内，也没有自然恢复的自动证明，不能把诊断批完成当验收。

完整未安装草稿为`work/tmp/remaining-repeat-exhaustion-helper-draft.cs`，接入说明为`work/tmp/remaining-repeat-exhaustion-integration-draft.diff`。拟只增加一个测试partial并在`FiveServiceLiveProtocolTests.SixProfessionBatch.cs`增加独立可选分支；继续使用原`--live-remaining-professions`、readExistingOnly roster、实际2973 admission、现有准备/记录/正常断线/Confirmed/owner检查，不需新增Program/Task或生产代码。

1. 新选项`HXSY_REMAINING_REPEAT_EXHAUSTION_PROBE=1`要求仅拳刃、左分支、一个实际正登记的完整bit42技能、一轮，无其它序列、资源、蓄力或缺血准备探针。
2. 一次合法定位、选敌，整段连续观察。逐击依实际S40994、实际动作帧及当前完整Motion End/LastHit和独立cast gate，另等本击真实S3857短CD。动作等待复用当前Catalog的完整时序，不套用Boss战术门额外500ms；草稿仅加25ms本地调度余量，不改服务器时序。缺失、SkillPending或超时都保留原件并停止，不重试凑足次数。
3. 4次实际接纳后必须观察第4次转为可区分的剩余完整CD。其动作结束后，真正第5次正常输入的发送和实际拒绝接收均须早于首个实际接纳帧后6秒。若预算先到、动作未结束、仅有笼统failure或响应太晚，结果为unproven；不以自然过期补验次数用尽。
4. 按第4次实际S3857剩余值及后继同组发布自然等待，再正常输入；须再次接纳并重新发布短10t。不得使用冷却重置GM、buff注入、改资源、改时间或直接场景入口。
5. 每次发送前独立保存intent（不冒称已发）；实际send前记录真实单调时钟/UTC/hex，保存request、所有response、动作、CD、原结果及完成时间。原5次与自然恢复后输入分别存档，故意拒绝仍保持rejected矩阵行。helper仅报告`NativeSequencePassed`，精确Map Cooldown原因尚须同批原日志独立审核。

草稿未编译或运行；采用前须核对当前相邻源码、正常构建一次测试宿主并冻结测试文件。不应在活跃native批次期间修改测试源码或替换宿主。

拟采用后的配置（目前不可执行为验收，因helper尚未安装）：`PROFESSION=remi`、`BRANCH=0`、`SKILLS=52836`、`REPEATS=1`、`REPEAT_EXHAUSTION_PROBE=1`，以上均加`HXSY_REMAINING_`前缀，证据目录使用正确的`HXSY_REMAINING_PROFESSION_EVIDENCE`。另清除其它序列、repeat-window、road变更和资源准备环境变量，运行原`--live-remaining-professions`。

## 满层释放另立一例

51115为大地气纹/组205、51116为大空气纹/组206，当前原最大叠层均3、常见生产子期限200t。保证一次生产加1与额外35%分支分别保留，不能靠强制随机充满。合法红生产含52204/52206，蓝生产含52202/52207；同技能重复仍受真实CD和全局动作门。

旧003已经实际同时满层：sourceKey481的51116在02:07:37.4940585Z为stack3/198t，51115在02:07:42.5127755Z为stack3/198t，期间未见蓝Remove。它证明该旧批双满状态；随后没有释放键，不能补“满层释放”。001则是红1+蓝3后52203两源准确Remove，002只有红3+蓝1。

最小新例应在同一新连接通过正常生产输入，连续保留两源真实stack，观察到同时红3/蓝3且未过期后，才发实际登记的52203或当前合法替代释放键。可以用既有ordered-only runner规划红/蓝交错生产，例如52204→52206→52202→52207→52204→52202→52203；实际每击完整动作与正常CD优先，不能为了照表在SkillPending时继续依赖。现有ordered runner只守登记，不主动守气纹层数，因此执行前若采用原配置，应以原帧独立审核前置；若不足，保留失败，不能假设按了三次就达到3层。更稳的小helper应增加“当前真实两源各3且未到期”的发送前检查，不写任何资源。

不能硬编码释放子图为51120/51121：001与003实际52203分别新增的是50551/50552；001实际层数1/3、003为1/1。当前50548原宏对组205/206均为1083百分之百、期限200t、本人且消费来源，50551/50552上限均3，与旧实际子图一致；原52203直接根则是51120/51121、100t。原生帧未直接报告内部根50548，不能仅凭两个子效果将该根ID写成独立原生事实。下一批必须依该角色当前Catalog/永久来源中的真实替代映射决定期待根、期限与子效果，再与实际原帧对照，不拿静态基础根否定合法替代，也不沿用旧替代结果推定当前仍然相同。

对满层52203应核输入前两真实来源stack3、释放实际接纳、两准确sourceKey的51115/51116移除、真实替代后的红/蓝收益子源各stack3及各自期限/自然移除。HP全满时不宣布治疗公式；不以随机总伤隔离每层属性增量。若选择52836/52205伤害释放，还要分清主伤与每层产生的51118触发结果、蓝消费及红经51198/1823移除，不能把所有结果扁平合成一次本体伤害。

当前只完成方案与原件复核，没有新增拳刃功能验收。

## 同日测试源码落地

在196原生批次已终止、root确认当前native空闲后，按明确任务将独立探针落入测试宿主：新增`FiveServiceLiveProtocolTests.RemainingRepeatExhaustion.cs`，并在`FiveServiceLiveProtocolTests.SixProfessionBatch.cs`增加原CLI的可选入口。没有生产代码、Program/Task、PG或服务变更。源码清单和哈希在`work/tmp/remaining-repeat-exhaustion-source-stable.json`；原未安装草稿与旧原件保留。

该入口显式为probe-only：不允许普通repeat-window、资源、ordered、尾窗、Road选择/重置、额外目标或缺血准备混入；本探针结束后清空本批普通runnable数组，不继续普通技能矩阵。4条正接纳各须唯一S40994、一个真实动作、完整时序结束及相应CD；任何缺证、SkillPending或原6秒预算不成立都返回unproven。intent不冒称实际发送；实际原包、接收时间、动作/CD/原结果和部分失败均独立保存，再交回原批次的正常断线及准确Confirmed释放路径。

此处只完成源码与修改文件轻量检查，尚未编译或运行新探针；root安排必要的harness199增量编译与后续真实账号验证。`NativeSequencePassed`也不替代同批原Map日志对第5次Cooldown原因的独立复核。
