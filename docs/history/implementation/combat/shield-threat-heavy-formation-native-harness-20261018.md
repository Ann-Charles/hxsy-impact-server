# 剑盾嘲讽与重门阵受击原生专项准备（2026-10-18）

本记录区分当前资料、已有原生结果和新专项的待验范围。此次只新增 test partial，没有修改生产数值、AI、概率、协议或角色数据，没有自行编译、登录、部署或启停服务。新专项尚未执行，不能记为玩法通过。

## 现有证据与缺口

`six-shield-taunt-right60-002` 已记录51407接纳、动作、实际伤害及47941目标负HP82688；`six-shield-road4-native-cut8-001` 又有准确88509伤害与HP。47941诊断木桩没有主动AI，这些原件不证明强制转目标。旧报告中2124/1122未注册是当时状态，现已由公共解码器和真实效果提案接线，不能继续当现行源码缺口。

现有 `GrantedFormations()` 的成功终态明确为 `CoreFormationsOnly=true`。C9-002实证包含五次真实扣号角、三阵同源互斥、双方本人流增删、R10范围、实际MaxHP/HP夹限及正常Close撤销；该入口没有Boss或受击过程，不能验收重门阵event4。详见[三阵C9-002独审](../../validation/granted-formations-cut9-002-independent-audit-20261018.md)。

## 当前资料与公共消费

规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。本次直接按原始 `client_id` 查询现行资料、中文文本及来源，不使用旧版资料、网络或IDA。

| 来源 | 版本/列 | SHA-256 |
|---|---|---|
| C_Spell.ini | V.16/87 | `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` |
| C_Enchant.ini | V.3/63 | `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` |
| C_Biology.ini | V.11/71 | `75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06` |
| C_Ai.ini | V.3/48 | `1abcdb0240161294c74823b67b230927cec4da09d4086670cb4b022cc1eb6597` |

当前Game SHA为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA为 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。运行入口仍调用公共 `Resources()` 核对当次身份，不能用此记录替代部署时的实际Core/Map哈希。

| 项目 | 当前原值/说明 | 公共业务及期限 |
|---|---|---|
| 51407破胆怒吼 | Kind2、target0、shape0、R15、CD120t、root51407/40t；中文说明持续吸引周围敌人仇视 | 以原生centered输入覆盖准确活体敌人；目标嘲讽期限4秒，不能延长为完整动作观察窗 |
| 51407/slot1 | 2124，P1..6全零，Kind2 | `CandidateEffectTauntCommand` 由正式目标root的runtime+instance登记 `ForcedTargets` |
| 51407/slot2 | 1122，P1=500，其余零 | 对该准确biology/source一次固定仇恨+500的显式本地候选，与持续强制目标独立 |
| 51407/slot3 | 1081(100,51114,60) | caster本人51114/60t；其2122(100)为另一个6秒仇恨倍率来源，不能当嘲讽时长 |
| 51407/slot4 | 1082(100,51449,40) | 51449的3107(50369)条件与2051(-20)减速；是否实际成立单列，不由嘲讽目标变化反推 |
| 剑盾左60额外根 | 50757的2215(51407,53123,空)；53123含1807及两槽2217(...,15) | 拉近/受剑盾技能加伤单独记录，不以位移当AI强制转目标；额外根实际TTL以当次native为准 |
| 52358重门阵 | Kind18、mask0、target3、R10、CD400t、item11110、root120865/18000t | 仅实际左60 source50754→2301授予后可使用；真实一次11110扣物。1800秒正向阵法不能在本专项300秒内冒称完整自然到期 |
| 120865普通部分 | Kind1、flags原值0x800040；2002(15)、2096(10) | 当前公共MaxHP及暴伤上限来源；其实际数值已有聚合影响，不能直接以两次HP比值宣称隔离15%公式 |
| 120865事件部分 | event slots=[3]；trigger4、probability100、duration100t、event kind2/flags0；仅2034(10,10,0,0,0,0) | 实际受击后向准确攻击者施加10秒承伤投影，原正向阵法的2002/2096不会并入负向投影。10%作用轴为现有公共候选，非官服算法结论 |

### 目标、免控与触发边界

`SharedSceneWorldEffects` 只允许 taunt 的准确活体biology目标、不同caster/target，以及可追踪的正式source instance。`SharedSceneInstance.SelectEnemy` 每次检查真实目标lease/incarnation、活体、retiring状态、runtime owner和准确instance尚未过期；过期、来源离场/替换/死亡不另建独立倒计时。已有普通仇恨继续保留，不能因根移除就假设一定返回原受害者。

普通Kind2应用仍受 `CandidateCombatEffectRuntime` 的 `NoDebuff` 控制计数门；本专项不绕过该门。当前未有通用“所有Boss免嘲讽”规则，也未确认61103模板每个bit代表免疫，不能把所有主动NPC统一标为免疫或可嘲讽。正式root拒绝、suppressed、未观察与实际生效分别保留。左系拉近1807和减速51449是独立能力，不由其成功/失败代替2124结论。

重门阵event4来自实际共同HP提交后的incoming队列。`PrepareAttackMacros` 要求可受伤、正向ResolvedDamage、非Miss且HpAfter非零；0伤、免伤、致死受击不充当成功样本。已安装实例保留原 `instance.Caster`，event4的目的地为实际 `attack.Caster`，所以Harp受益者被Boss打中时，NPC上的投影来源仍应是原阵法caster。原生sourceKey可对照同一轮caster来源，但不是服务端GUID；不伪造未导出的incarnation/instance字段。

## 拟选自然Boss

采用当前完整canonical61103：等级47、模板HP13643906、AI2266，保留自然普通攻击和20%线技能58046。58046当前shape1、extent2、root58046/80t。其普通攻击作为嘲讽主要目标证据；线技能可能有多个实际受害者，不能把AoE命中名单当唯一AI目标。

该Boss的模板flags原值 `283684225695745`、原58 `1073741824` 保留。字典只确认原12为uint64模板flags，个别未知bit没有升级为免疫语义。入口必须完整编译当前Boss图且Gaps0后才进入；模板HP只核最早原生S36124出生字段，之后实际key6更新属于后续快照，不能回填出生HP。

两段默认分别新生一个Boss；第二段不得复用已经嘲讽/承伤/有仇恨账的第一段目标。组合执行先用真实Move/ACK迁至另一明确集合点，要求两点相距超过100米，并看到第一Boss对双方的原生SRemove后才出生第二Boss。旧Boss和所有业务数据保留，不GM杀死、不清理。

## 最小入口与结果门

新增 `FiveServiceLiveProtocolTests.ShieldThreatFormation.cs`，方法 `ShieldThreatFormation()`。root已登记 `--live-shield-threat-formation` / `server:shield:threat:formation:wire`。本作者不改Program/Task，不自行build/live。

入口复用真实2962剑盾、2963小竖琴、`six-profession-party-experts60` journal；正常入场准确下一代owner、实际左60授予、原生技能登记、公共sameTeam业务和真实移动。Harp必须已实际登记51703。角色自然存活，不激活源神；最多一次初始gm heal只在任何新Boss出生前，战斗中只有真实友方职业恢复。原Road保持，账号/角色/库存/进度保留。

### 嘲讽三阶段

1. Harp三次有原生S8825时钟资格的普通输入；每次等本人首个真实结果后正常mode2停余切。等待Boss新的普通Started/cut与Harp本人准确负HP基线。
2. 剑盾仅一次51407，使用当前model/motion/Hit/End/cast-gate的完整观察；收到目标正式51407/40t后立即允许Harp最多三次合法普通竞争输入，不先浪费4秒等待剑盾整个动作。每次都重验真实普通时钟；到期前不足以发出就不发送，不续Buff、不强迫概率。
3. 等准确effect/sourceKey原生Remove后，再取新的Boss普通Started/cut及受害者本人HP。施法前已锁定的普通动作、AoE多受害者、源不明HP不算三阶段主证据。

另重建同代已观察普通实际伤害和唯一51407伤害的本地仇恨候选：公共永久属性计划、原生历史2121/2122/2123来源、实际51114，现有 `Round(float damage × max(0,1+rate/100))+flat`、饱和累加、嘲讽抬至max和+500，均显式记录。原生Buff出版与共同HP提交有顺序差，边界250ms内的竞争结果保留为歧义；额外技能/效果伤害或可能隐藏仇恨的后代事件会使账不完整，而不是猜零。

严格 `ForcedIsolationPassed` 要求完整候选账中Harp实际竞争hate高于剑盾的保守1.3权重边界，之后4秒正式根内**新的**Boss普通动作仍打剑盾并有本人准确HP；根Remove后新的普通动作实际回Harp。普通目标变化、来源已观测、强制隔离、到期回转分列。竞争输入不足或不够高只记录 `BehaviorObserved` 等事实并以 `observation-incomplete` 收尾，不宣称生产必坏/免疫，也不假PASS。

离线公共属性重组不是远端Map仇恨表快照；wire没有forced标志和runtime GUID。即便通过也仅是当前显式本地算法下的本样本行为验收，不冒称官服算法或所有Boss均可嘲讽。

### 重门阵受击

先记录新Boss无120865的自然incoming和Harp本人负HP，然后真实52358一次扣11110。双方本人流必须有准确同源正向120865；Harp或剑盾真实受击后，Boss必须出现同caster sourceKey的120865、正剩余TTL≤100t。保存原受击S219或源明确S8941与实际victim本人HP，容许同一共同提交中Buff先于结果通道发布，不重抽随机。

通过已有实际授予52359合法换阵，再次真实扣11110，要求双方正向120865同源Remove；不直接删除Buff。所有在途捕获受击所产生的合法迟到刷新仍保留，从最后一次真实Add等NPC负向120865自然Remove。之后再有新的自然受击且不再产生该投影，才作“换阵停止＋自然期限”正例。

事件来源/实际HP与10秒投影生命周期可验收；精确10%承伤倍率另列 `not-isolated-no-exact-ratio-claim`。普通攻击本身有自然浮动，不能拿两次随机伤害比当1.1公式。1800秒正向载体自然到期也明确未测，实际用合法换阵撤销后再验证10秒负向投影到期。

## 参数、证据与冻结

| 参数 | 约束 |
|---|---|
| `HXSY_SHIELD_THREAT_FORMATION_MAP_LOG` | 必需，实际当前Map stdout绝对路径；不得猜端点或替换代 |
| `HXSY_SHIELD_THREAT_FORMATION_MODE` | `taunt`、`formation`、`both`；默认both |
| `HXSY_SHIELD_THREAT_FORMATION_EVIDENCE` | 可选，独立新原件目录 |
| `HXSY_SHIELD_THREAT_ASSEMBLY_X/Y` | 一对有限坐标；经真实Move/ACK确认 |
| `HXSY_HEAVY_FORMATION_ASSEMBLY_X/Y` | 一对有限坐标；both时两组都必需且相距>100m |

formation模式预检真实背包至少两个11110，本入口不自行补物；如不足可另沿已验证GM item公共入口正常补足并保留库存。接受的付费cast即更新本次内存扣物计划，匹配本人原生库存变化；最终库存精确核对在正常Close和权威Confirmed之后，不能要求异步在线PG即时前缀一致。

输出 `sources.json`、`evidence.json`、`map-append.raw.log`及Map原始bytes的SHA、全部原帧/请求回执、出生和移动、两段独立结果、普通伤害/HP/候选hate账、原生库存变化、真实恢复和错误。`release.json`记录两角色同代Confirmed、Road和最终库存；任何失败保留自然死亡、未命中、未观察、拒绝和原件，不删账号/角色/库存，不清owner，不造回执。

两段共用首次Boss出生后的300秒总界限；自然未观察或4秒竞争不足不强迫重放。实际scope owner ClockFault/faulted门停止后续依赖；一般 `participants-deferred` 准入诊断不自动冒充ClockFault。

首次冻结SHA256：`4B374CE684ACE4E8436D8DC2BECD5EA60905A59DCD979DF29B73623B755B4D8A`。**尚无此入口的编译或live结果**；由root统一进行必要构建及真实持久身份执行。图形、客户端peer外观、UI和其它NPC/多Boss/多来源组合仍在本专项范围之外。

### 出生观测门修订

root的另一个Reflection C12-001真实原件显示：Spawn已返回actor但本人出生包尚未消费时，不能把`PartyTargetAlive=false`当死亡。本入口相同风险已按最小测试修复处理，未修改Reflection或生产，也不回填该旧批原件。

现明确区分 `BeforeBirth`、`AwaitingBirth`、`Active`、`MovingBetweenEncounters`。出生等待15秒内仍核角色活体、原300秒总预算与实际owner故障，但不要求尚未观察到的Boss已经存在。只有双方本人S36124、各自目标活体/dict和准确canonical原始出生HP通过之后，才进入Active并检查当前Boss生死/可见。组合迁场在移动前切换为Moving并清除当前目标引用，旧Boss真实SRemove不会再被当成当前Boss死亡。首次Spawn请求前的原总预算起点只赋值一次，出生确认及第二Boss都不续期。

修订后冻结SHA256：`866630DFF765A07A452770D2563A95F2245656B5CFB0DBC3792A1756D67C84C6`。只做该单文件文本检查，未自行编译或live；实际执行仍由root统一安排。

### C12真实observer故障后的必要监测

Reflection C12-002在实际Map stderr发生51370普通实例与事件投影的同native source碰撞，随后06:35:54出现2962的`local scene observer failed`，调用栈为`BuffDisplayLifecycle.Prepare:88`。这属于真实发布故障，不能再当作出生观测竞态或单纯HP未变化。公共生产修复由其他负责人处理；本次只改Reflection/ThreatFormation两个专项的故障监测，不改变玩法裁定。

两者现绑定所指定Map stdout**同目录的准确`stderr.log`**，启动时要求二者均存在。可选`HXSY_SHIELD_REFLECTION_MAP_STDERR`或`HXSY_SHIELD_THREAT_FORMATION_MAP_STDERR`必须仍指向这个同目录文件，不能悄悄换服务/代。sources和evidence记录双绝对路径；每次读取先固定End，再读取`[Start,End)`，分别记录起止、长度和SHA-256，保留`map-append.raw.log`及`map-stderr-append.raw.log`全部原bytes。按角色、实际见到的源神/召唤物和出生Boss身份保留相关observer-failed、ClockFault/faulted、发布异常及native collision的完整多行块和原调用栈，不只过滤stdout单行。一般准入defer不自动升级为Fault。

两个入口的Check还读取真实Native接收循环Task与本地取消状态，以及现有accept=false观察通道的真实终止任务。该空通道在连接/观察器异常时保留原异常，不抢原生包、不另起接收循环。未请求正常Close前出现终止就停止依赖观测；不以TcpClient旧Connected值或冻结HP当存活。正常finally Close之后这些任务结束是合法收尾，证据中明确与战斗期间的检查区分。

仅以真实旧stderr做只读分块核查：2355bytes，SHA-256 `a9d2c1a973555a29807ebfc278b0be0b8420aaeeda64ece4521c5dd4b7b64fdc`，匹配2962两条instance collision、一条identity collision和一条带完整Prepare88栈的observer failure，共4块。这不是新C#编译或live复测，也不回填C12-002原件。

监测修订冻结SHA256：Reflection `9931004FFE7A688173CDC8F1380303C4713FCAF6C5CA64A522D8BD66C3CEE31B`；ThreatFormation `40BD3C9CBDDF3FBA8BAB97C45A7C60FE5CAD7DF241C4BC47258FCCBC940864D2`。本作者未build/live/操作服务或当前会话，由root统一后续C13必要构建与执行。
