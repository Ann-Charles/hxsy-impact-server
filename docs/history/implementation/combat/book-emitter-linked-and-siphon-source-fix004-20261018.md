# 法书静止效果图腾及吸魂留根资格修复（2026-10-18）

本记录以第三cut真实失败继续修公共入口。生产源码已隔离编译，未启停/复制服务、操作账号或执行玩法；第四cut发布和真实复测由总批次统一记录。原失败、出生和本体伤害保留，不将出生接纳当作图腾伤害通过。

## 当前依据

使用当前规范SQLite `impact_client_18_0_1_58_idx_f6ca849d0efe.db`，game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、package SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本轮只读重新核对dataset、source/layout/dictionary，并复算source_payloads：C_Ai `1abcdb0240161294c74823b67b230927cec4da09d4086670cb4b022cc1eb6597`，C_Biology `75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06`，C_Enchant `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，均匹配。未新增V15对照或算法。

AI三组primary/vector原15/18、25/28、35/38的C_Spell引用是当前字典confirmed布局；零移动、触发阶段、原53关联的执行策略仍为显式公共本地候选，不因此重命名未知字段或冒称官服算法。原53的当前DWORD/两WORD布局及既有公共linked描述入口保留，未将历史策略重新标为当前confirmed。

## 52007图腾真正失败链

真实原件 `work/logs/20261018/six-book-right60-003/receipts.json`：52007被接纳，约03:01:27.49出生actor3221226319/template38288/owner2965，出生根51215；同一次123722伤害source为玩家2965，只能作为52007本体伤害。观察窗没有图腾source的HP变化或后续根。

当前Map日志 `work/logs/20261017/services/map/6278500bb5864757a2fe9658040fa5f3/stdout.log` 原491/498/500/502报 `owned-summon-current-ai-action-unavailable`；原499/501及约03:01:28.49的范围根报：

`area-child-rejected: effect=51216, target=0xC000034E, biology=47941, reason=effect51216: slot1: triggered-spell/51203: effect-only-self-or-target-branch-unqualified`。

这证明出生周期已实际选中dummy，失败在子技能完整能力门，不是“还没到首tick”或范围没有对象。

| 当前资料 | 含义及修复边界 |
| --- | --- |
| Biology38288，Type4/category6，AI10003，birth51215 | AI不是0；普通movement lookup省略0/0速度不能反推无真实AI。独立stationary lookup已沿第三cut接入 |
| AI10003，原4=0、7=0，三组primary/vector/whiff引用全空 | 没有可制造出来的普通AI技能；保留真实birth/effect工作 |
| Enchant51215：Kind1、period10、7001(4,0,10,51216,0,0) | 每秒敌方范围子效果，保持原精确pet caster |
| Enchant51216：1999(51203,0,1) | 引用C_Spell51203，而非同号Enchant的任意回退 |
| Spell51203：target4/shape0、零攻击/公式系数，原61=30、62空，root51203/40t，原53=`51208$1$0` | 当前零rate使selector不参与额外伤害；原先一概拒绝非零selector误拒纯效果根。其linked引用为C_Spell51208 |
| Spell51208：target4/shape0、零攻击/公式系数，原61=100、62空，root120574/40t | 同一effect-only linked形状；同号Enchant51208是另一寒霜根，不能误接 |
| Enchant120574：Kind2、period10，3001(-50,-50,-1,-1)，原59每秒#B5$50及伤害1% | 与52007当前说明承诺一致；仍须实际观察其来源/周期HP，不只据文本称完成 |

公共修复：`ReadTriggeredEffectOnlySpell`保留原selector值，只在rate非零时继续拒绝未接入额外伤害通道。没有把30/100解释成已确认属性或替换为0。`BuildTriggeredEffectSpell`复用原53关联描述，只接受严格`child$1$0`，父子均target4/shape0、零直接攻击/公式系数及零AttrPlusRate、有真实根、无未接入additionalroot；递归检测循环与8层上限。每次1999先完整接纳其主根，再在同一Work执行一次精确linked command，用子技能自己的root/时长/SpellSource与同一来源资格。未开放多次数/投射物等其它关联形状，没有按51203/51208/38288加例外。

静止分类使用`BirthEffectEmitterOnly`：Type4/category6、当前完整AI零速度、完整profile无gap、实际birth非空、actions/knownskills/whiff为空、三组Battle/Timed为空。只有stationary且无正在施放/强制动作时跳过普通技能调度；原出生根和effect clock正常推进。其它缺动作的actor仍保留原诊断。

## 52011留根时误拒下一普通技能

真实 `six-book-left60-generation36-001` 在52011已合法释放并施于dummy后、根未到期时，52001/52002报 `effect52011: source-spell-modifier-consumer-unavailable`；10秒后恢复。

52011当前Kind2/flags0，1021(15,15)和2085(axis5=-15)，当前说明降低防御15%。1021已由完整decoder编成`CandidateEffectSiphonCommand`；缺口为source spell modifier证明函数未认出其HP语义与后续技能等级/时长无关。`HasFormulaNeutralSceneCommand`新增PeriodicHealth family中精确SourceSlot已编成Siphon的分类；可信phase projection如已消费Once，仍用相同canonical原macro与slot复核。不会重放吸血、把目标当施法者、绕过2085快照或把任意periodic命令称为中性。

## 隔离检查及待真实验收

- 最终隔离Map编译 `work/build/book-harp-staff-transfer005/`：0警告0错误；ClientData工具同隔离目录0/0。早期stationary分类误用Walk属性导致一次CS0117，改为真实WalkSpeed/RunSpeed后通过，原构建失败保留。
- 本cut累计51生产文件reuse PASS、定向diff check PASS；完整路径清单 `work/tmp/damage-transfer2075-cut4-files.txt`。复用2075纯值最小验证，未新增DB夹具/账号/harness或全套测试。
- 既有六职业报告入口只读重导 `work/exports/20261018/six-profession-capabilities-cut4-transfer.json`，OwnedBirth52007为AI10003/attacker qualified/Gaps0/Actions0/Birth51215 Gaps0。该报告只证明资料与compiler，不证明实际子技能或DOT。
- 真实复测必须分别记录玩家52007本体伤害与精确pet source，观察51215每秒范围、51216/51203睡眠及linked120574的实际HP/根；睡眠醒来/免疫与DOT并存、图腾到期/owner离场撤销分别记录。未观测对应pet的周期HP前不能称“图腾攻击通过”。
- 52011须经真实合法队尾释放，留根期连续52001/52002接纳及伤害，再对照过期；不得假注册队列或单靠静态source qualification收口。
