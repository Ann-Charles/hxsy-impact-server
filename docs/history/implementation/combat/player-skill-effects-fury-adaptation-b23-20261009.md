# 玩家技能效果与怒气档位业务适配（B23）

> 2026-10-09 文档校正：本页当时“待主链集成”“未接范围技能”等交接已部分由[B23](four-request-chain-b23-20261009.md)与[B28](combat-live-fixes-b28-20261009.md)推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见[全模式巡逻](../scene/scene-patrol-all-modes-adaptation-20261009.md)。

日期：2026-10-09。本轮将已经读清的 V15 施法、效果和怒气流程作为 C# 候选业务，
从当前 Impact 规范资料库适配效果 ID、原列、模型和通知。这里记录玩家效果代理的
核心、资料与短检；完整 C59811 接收、持久化适配和 transport 收口由主链报告负责。
没有用固定伤害替代公式，也没有把合法的空效果路径改成统一拒绝。

## 样本与来源

| 样本 | 完整 SHA-256 | 基址 / MCP |
| --- | --- | --- |
| 当前 Impact `game.bin` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` | `0x140000000` / 13336 |
| 当前 package index | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` | 当前资源索引 |
| V15 `ZoneServer` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `0x400000` / 13338 |
| 已授权 V15 ZIP | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` | 业务参考包 |

分析阶段先执行对应端口 `ida:check`，每个 MCP 查询再次断言实际模块与输入哈希。
未绕过 MCP、未直读 IDA 数据库。所有下文 V15 地址为该样本 VA，RVA=VA−`0x400000`；
旧端结构只用于解释消费者，不作为当前布局或 wire ID。

当前运行资料仍只从 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 hash-checked
`ClientResourceCatalog` 读取，查询按真实 `client_id`。本轮未新增并行运行 JSON 资料源。
当前 `C_Enchant.ini` V.3/63 列 SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；
`C_Spell.ini` V.16/87 列 SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；
`C_SpellFormula.ini` V.4/22 列 SHA-256
`8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。

## 狂斩没有烙印的完整空效果路径

当前 `C_Enchant` 的 51501 只有 1082，实际指向 51547；后者包含 3103，
要求目标已有 51545 的指定 stack。`CurrentSkillEffectCatalog` 保存完整子宏，
读取实际条件 min/max，零值按已读 initializer 归一为1。

V15 `8BEB29 → 8D2647 → AFCA80 → B4D30D → AF4D79` 的对应流程为：
构造 NextEffect → 尝试 child Add → 先执行开始条件 → 条件失败不注册 child，
不执行其 once/periodic 宏，不发布其图标。技能本身的命中、伤害、HP和冷却仍继续。
这是成功的空效果分支，不能按“没有实现全部子宏”统一拒绝正常狂斩。

`SceneKnownEnchantState` 必须是 incarnation-bound 完整状态。
已知没有 51545 时整个 child 在 Add 前失败；未知状态不当作空状态；
满足真实 stack 条件时，需要完整 child consumer，不能只跳过未接入宏。
51502 的 child 同样可以解析，但横扫斩完整朝向/范围主链尚未完成，本轮不将它计为成功单体技能。

## 怒气状态与四档实际效果

怒气使用 V15 已确认的 `GetFury/FuryTime` 状态机：成功施法加入当前 key0 的 signed delta，
上限100；首次调度为 actualNow+1秒；到期先按衰减前数值选档，再减怒气，
下一次为实际执行时间+1秒，迟到不循环补跑。V15 参数384=6是集中且标来源的候选输入；
当前官服值变化与6一致，未把旧参数键384补写为当前已确认字段。
当前技能 key0=20/25及 S8034 消费见[怒气字段与状态](skill-fury-chain-20261009.md)。

`ClientCurrentFuryCatalog` 从完整宏族、同冲突组和档序解析四行，不用旧 tier ID 作为 runtime 查找键。
当前实际解析的51241..51244又由同版官服 buff独立确认。

| 当前效果 | 2085 攻击百分比 p1 | 2034 p1 / p2 | 周期 / 冲突组 / 原始优先级 / stack |
| --- | --- | --- | --- |
| 51241 | 1 | −1 / −1 | 10 tenths / 11241 / 0 / 原0→1 |
| 51242 | 2 | −2 / −2 | 同上 |
| 51243 | 3 | −3 / −3 | 同上 |
| 51244 | 5 | −4 / −4 | 同上 |

四档 7001 的 mode6 自身周期 child为51529..51532，保留其全部宏。
其 3103 开始条件要求50370 stack1；本轮由完整自身效果 owner证明已知没有50370，
周期尝试于是先失败，后续包括当前新增7004的所有 child行为均不执行。
不能省略条件后直接执行 child，也不能把未知的自身效果集合当作“没有50370”。

同组/优先级/等级的替档按 V15 `B52290` 替代旧实例，先删旧后加新；
当前官服亦观察 S28356→S17501。该图标永久 duration signed−2，
**定义原38=10是周期10 tenths，不是图标 duration10秒**。
当前原生图标 metadata及 parser映射见[技能通知与怒气 buff](skill-native-transport-and-fury-buffs-20261009.md)。

## 第四档属于 OnAttack，而非 OnHit

当前51244原42=3表示第三宏移入 event map，原43=1是事件类型，原44=100是概率。
V15 `8D4E46 → 8D4E96` 将 type1放入 CommandsAttack（effect+128）；
`CEnchant.OnAttack@B48260` 使用该数组。`OnHit@B483D0` 的数组为+152，不能混用。
`AttackTrigger@573340` 可在 Damage=0时执行，所以本轮攻击即使随后 miss也允许该事件。

真实时序不同：

```text
普通攻击准备：
  57C990 OnTriggerBefore → 57C9B6 TargetTrigger → 57C9EB AttackTrigger(Damage=0)
  → 双方存活复查 → 57CA8D Character.Attack → 内部武器耐久/总伤害计算
  → 延迟切片及实际 HP 提交

目标技能首次实际 impact：
  NotifyHitToOthers(first=true) → Source.OnTriggerBefore
  → AA34EF AttackTrigger(Damage=0) → 双方存活复查
  → AA359A HitMagicSkill → first-hit 武器耐久 → 基础命中/伤害计算
  → 该 hit 的 HP/结果
```

不得将第四档钩子放到每个 HP cut 后，也不得在 C59811接收时预先计算完整基础技能伤害。
普通 `57C9F0/57C9F9` 和技能 `AA350E..AA3517` 都在 trigger 后检查死亡：
额外效果若先杀死主目标，基础攻击/技能停止，技能尚未执行 HitMagicSkill，不扣其 first-hit wear。

`CEnchantMgr.OnAttack@B50E70` 用+1192阻止同来源递归，成功 type1/18加入+1120已触发集合。
`OnTriggerBefore@A36620 → ClearAttactToSelfOnce@B4AE60` 清除集合；
`NotifyHitToOthers@AB9BD7/AB9E04` 只在 first=true清来源集合。
本轮 planner用一个 action token覆盖同次动作所有切片，在完整 AoE callback内保持递归 guard。
数据库忙的重试不能清 token、重复已提交 AoE，也不能将未运行的钩子标记为已运行。

当前 transition CD来自原55（DWORD+416），空值为0。
V15 reader `C99518` 的旧原55→DWORD+224，经 loader→effect+756和`A33630/A38540`消费。
当前原54是 `L%02d` 模型字符串，原46为DWORD+376，都不能充作 CD。

## 7001范围与51245实际伤害

第四档实际 event宏为7001(4,0,6,51245,1,0)。
V15 `AF6C14/AF6C18 → AF6D29/AF6D3C` 的**物理寄存器**数据流证明搜索中心为自身来源，
不是原 attackee；IDA显示的寄存器别名会误导该判断。p6=false最终caster也是自身。
mode4/friend0调用 `Effect2Targets`：正常生命对象、非NPC、关系 IsMyEnemy、
`CloseEnough@A2DD70` 使用 float32 XY距离平方 ≤ radius²，包含等距，不加模型半径或普攻 padding。
选定之后 `AF7262` 再排除模板 bit15和运行 AI+313移动无敌。

本地只授权同场景、普通无主人野外敌对biology/type5、normal AI、存活及已知空目标效果。
`CandidateFuryAreaTargetPolicy` 将当前 QWORD TemplateFlags bit15作 V15候选保护门槛；
当前 C_Ai original9/Field9==0仅限定已实现普通AI子集。
**Field9是 keep-distance概率字段，绝不等于 V15 AI+313移动无敌状态**。
共享 Entry 的独立 `MovingInvulnerable` 初始 false，因为当前普通 AI没有该状态生产者；未来效果必须更新它。
当前普通范围子集不声明已经实现PvP、宠物、特殊阵营或和平地图的完整关系矩阵。

当前51245只有1003(50,50,10,0,0,1)。
`CEC_Damage.Execute@AE8C10..AE9220` 直接调用 `CalculateMagicSkillDamage@AE8D34`，
随后算暴击；它没有第二个独立命中 roll。p5=0时 `AE9017` 取caster.GetValidLevel，
再查询该实际 Formula key，不是 learned rank。当前 valid level1→OnceDamage36。
最终完整计算由 `CandidatePlayerTargetSkillDamage.ResolveEffectDamage` 复用，保留
float32、波动、防御、等级修正、属性0/武器分支取整、最低伤害及暴击顺序；不硬编码伤害。

V15 loader `8C50FD` 从Spell实际effect key建立反向关联，`8C5C23` 写effect+308的SSpellData。
本轮重新完整审计当前18135个Spell行、16957个effect token（含2个多effect行），
原63分号列表没有51245，因此该 child 的无关联SSpellData分支明确：
独立 skill revision/AttrPlus为身份输入，GetMagicDamage在nullSpell分支取主武器攻击，
不是把同ID的Spell51245当作关联，也不是主副攻击相加。
首次只按scalar读取原63的审计不足，旧原件保留，由
`current-fury-damage-spell-effect-vector-audit.json` 取代；runtime已同步完整列表解析。

当前 DefinitionFlags=36864/0x9000保留，不能要求flags==0。
已读1003执行器只取生成effect definition bit14供 GetHurt参数，0x9000该位为0；
未给其bit12/15发明独立伤害乘数。它与当前实际 S45144 flags0是不同层字段。
本轮严格限于 canonical owner实际定义对象及该完整宏族；输出51245/key0/flags0有8条同版官服支持。
S45144本身更新客户端HP，发布时不得再重复同量 S53742；
见[第四档原生结果与共享HP基线](fury-on-hit-native-notification-20261009.md)。

## 2034减伤消费与武器耐久

`ILifeEntity.OnEnhanceDamage@A34BB0` 完整控制流在已算基础伤害/暴击之后、最终HP扣减之前执行。2026-10-10补读纠正具体调用边界：普通生物`GetHurt@9441F0`内`945009`和人物`GetHurt@9C8E80`内`9C9439`直接调用这一共同函数，并非所有路径都在调用GetHurt之前增强；DOT公式也有独立调用点。详见[统一战斗的受击研究](unified-combat-attributes-20261010.md#受击方属性与共同承伤链研究2026-10-10)。
HurtType选择顺序为bit1→channel0、bit2→1、bit4→2、bit8→3、bit16→4。
2034 p1写mask3即channel0/1；p2写mask8即channel3，存原signed short百分比，不乘10。
普通怪近战 HurtType1只使用p1一次，不能叠乘p1/p2。

`CandidateFuryReceivedDamage.ApplyOrdinaryMobCut` 只接显式 ordinary/Fury-only资格：
其他 outgoing/fixed/element/final受伤和minimum-extension通道已知为空。
该分支 clamp下界−75，然后 float32 damage×(100+p1)/100，最后一次 lroundf并负夹0；
不重算暴击、不重新最低伤害随机。当前四档p1为−1/−2/−3/−4。
全效引擎仍需 independently输入其他通道，不能把本函数作为任意效果的通用简化。

首次技能 wear位于 `HitMagicSkill@A9A0F5` 的 first-hit flagbit8分支，
正常角色→非玩家且原Spell特殊flag未置位时调用 `A9A3AD DecreaseWeaponDurability(skill=true)`。
若该特殊flag存在，另有rand100≤19前置，不由通用skill bool替代。
`CheckDecWeaponDurability@981AF0` 实际忽略传入skill bool，普通/技能共享同P20比较；
当前P20缺失时采用已标来源的V15候选3，由武器资源模块集中处理。
本轮先trigger、再first-hit原子wear、重组真实post-receipt attacker，再算基础技能结果。
51245直接1003不走HitMagicSkill，不再次扣该技能wear。
wear耗尽强化装备可能改变MaxHP，普通核心 receipt现使用CommittedProfile实际CurrentHp/MaxHp，
并在同gate提交共享health，避免SQLite已经成功后用旧MaxHP校验抛异常。

## 代码与必要短检

- `Domain/CurrentFuryDefinition.cs`、`CandidatePlayerFuryResources.cs`：typed宏、来源完整性、计时/互斥、OnAttack/action去重。
- `Persistence/ClientData/ClientCurrentFuryCatalog.cs`：hash-checked四档宏族、真实Formula key、完整反向effect-list审计。
- `Domain/CandidateFuryAreaTargetPolicy.cs`、`CandidateFuryReceivedDamage.cs`：范围资格/float32距离和明确减伤通道。
- `CurrentSkillEffectDefinition.cs` / `CurrentSkillEffectCatalog.cs`：完整child开始条件，已知空路径。
- `CandidatePlayerTargetSkillDamage.cs`：正常目标技能与独立1003计算分支；SharedScene主链消费真实HP、威胁、死亡和journals。

focused runner `work/tmp/player-melee-parser/parser.csproj` build退出0、0警告/0错误，执行退出0；
六组：`SharedScenePlayerOrdinaryCombatTests`、`CandidatePlayerTargetSkillDamageTests`、
`CurrentSkillEffectTests`、`CandidatePlayerFuryResourcesTests`、`CurrentFuryCatalogTests`、
`SharedSceneFuryIntegrationTests`。记录 `work/logs/20261009/player-skill-effects-fury-b23-focused.log`。

整合短检用真实当前四档定义与合成已资格来源/地图：同一次来源中心R6命中多个目标；
边界6允许、6.01不加padding；NPC/noAI/protected/moving-invulnerable/unknown effects排除；
51245实际HP journal、exactlease威胁、剩1HP死亡一次；主victim先死后没有wear/basecut；
Fury SQLite5重试不暴露未commit tier/profile/cache；pending firstimpact等待；
wear SQLite5重试不重复已提交AoE，仅继续基础cut。
这些检查验证本地事务与调度一致性，不计作官服算法完全相同或实机验收。

未启停服务、未写真实账号数据库或规范库、未提交。当前无51545/50370、普通装备/目标资格下
的狂斩与Fury已具备完整候选核心。复杂child满足条件、PvP/特殊关系、其他属性/效果通道、
横扫斩完整范围及实机结果仍保持明确范围，不随这条链计为全家族完成。

## 原始证据索引

根目录 `work/exports/v15-server_ff7e039fe330/player-axe-skill-chain-b20-20261009/`。
本报告采用的文件与每件 SHA-256见 `player-skill-effects-fury-b23-evidence-index.json`。

| 原件 | 覆盖 |
| --- | --- |
| `v15-axe-macro1082-and3103-complete-bodies-and-consumers.json`、`v15-axe-enchant-add-start-condition-order.json` | 完整条件/注册顺序；旧 Hex-Rays None/截断输出不单独作结论 |
| `v15-fury-effect-trigger-type-load.json`、`v15-fury-enchant-period-conflict-stack-source-assign.json` | type1生成、period/group/替档 |
| `v15-fury-trigger-and-rate-consumers.json`、`v15-fury-clear-and-magic-damage.json` | OnTriggerBefore/清集合、normal Enemy、nullSpell主武选择 |
| `v15-fury-life-notify-first-marker.json`、`v15-fury-skill-notify-trigger-lifecycle.json` | 来源first marker与集合生命周期 |
| `v15-fury-attack-trigger-callers.json`、`v15-fury-finish-routing.json` | ordinary/skill调用点及trigger后死亡退出；分段汇编，不宣称整文件为完整所有函数 |
| `v15-fury-effect2other-source-victim-register-proof.json`、`v15-fury-mode4-qualifiers.json` | decoded物理寄存器、mode4/friend0范围 |
| `v15-fury-damage-execute-ae8c10-ae8e00.json`、`v15-fury-damage-ae8e00.json`、`v15-fury-damage-ae9008.json` | 1003完整执行器由连续分段组成，包括GetValidLevel、无第二命中roll与GetHurt flags |
| `v15-fury-spell-bind-key.json`、`current-fury-damage-spell-effect-vector-audit.json` | native反向关联实际key、当前完整effect向量审计 |
| `v15-fury-received-onenhance-damage-full.json` | A34BB0完整cpp与主要汇编；最后24bytes汇编未单独展开，完整cpp保留 |
| `v15-fury-skill-hit-durability-preconditions.json`、`v15-fury-skill-durability-call.json` | first-hit marker与真实调用，非名称猜测 |
| `current-fury-tier-effect-rows.json`、`current-fury-child-effect-rows.json` | 只读当前源、字段字典和原列；原始体积较大，不作runtime读取源 |

当前 `14121AFC0` 完整Enchant parser与同版capture在
`work/exports/18.0.1.58_21b311448cd9/targeted-skill-transport-20261009/` 等对应批次，
具体文件/哈希见上述当前通知报告；本报告不把旧端解析偏移复制到当前字典。
