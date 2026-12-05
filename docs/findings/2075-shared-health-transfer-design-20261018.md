# 2075公共双HP转移设计（2026-10-18，只读草案）

生产源码继续冻结，未实现、编译、部署或操作账号／服务。本稿仅供第三cut复制完毕后的下一修复安排；不得把这里的候选称为已支持。核对范围为当前规范SQLite、现行共享HP提案与该类别三个当前参数形状，未扩大历史全审计或新增V15依据。

后续修订：第三cut发布后已按授权落实公共提案源码，原草案状态保留；实现、隔离检查及真实待验边界见[后续实现记录](../history/implementation/combat/damage-transfer2075-common-health-20261018.md)。

## 当前依据

来源沿用六职业报告登记的当前game/package/C_Enchant/C_Spell身份。当前C_Enchant SHA为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。

| 原client_id | 当前原值及说明 | 边界 |
| --- | --- | --- |
| 51410“戰神守護” | Kind1，2075(35,1,0,0,0,0)，原59为队友伤害35%转给“状态来源者”；另1084(100,51443,60,1,0,0)，冲突组11410 | 关系来源为实际active instance.Caster，不能用受益者、最近玩家或当前同号重连替代 |
| 51443“戰神守護” | Kind1，2069(9999,35,0,0,0,0)，冲突组11443 | 当前1084 decoder的AtCaster=true使child双方均为原caster，ForceZeroLevel；这是来源者自身盾，不是每名被保护队友各有一张盾 |
| 53120“破釜沉舟” | Kind1，2075(6,1,0,0,0,0)，说明受伤6%转给状态来源者；53116的7002(100,3,1,10,53120,200)为当前上游 | 同一公共转移类别；实际原生上游和受方选择仍需验证 |
| 61987测试行 | Kind1，2075(90,1,0,0,0,0)，另2034(-8,-8)，说明降低自身受伤8%、转移90% | 作为同类原值补证，不给真实角色假注册测试技能 |
| 99826其它形状 | 2075(100,0,...)且不同flags | P2=0没有本次关系映射依据；继续明确拒绝，不因宏号相同放行 |

P1映射伤害份额，P2只确认当前三条共同原值1；不将其命名为已确认的官方模式或目标数量。首类只接受Kind1、P1整数1..100、P2=1、P3..P6全0。未知形状拒绝完整根，不能空成功或只保留51443。

## 现有公共链及真正缺口

`SharedSceneShields.PrepareCombatDamage`两个重载已经汇入`CandidateCombatEffectExecution.ResolveHealthChange`或`CandidateEffectBatchProposal.ResolveHealthChange`。运行核心位于`CandidateCombatEffectRuntime.DeathProtection.ResolveHealthChange`：负值依次次数盾→HP底线→死亡保护，所有修改先写同一Work.PreparedHealth和detached效果图。`CreateProposal`的参与者已包含PreparedHealth.Keys、变化owner与WorldActions双方；`ForkPrepared`会保留PreparedHealth。

| 生产者 | 当前进入点 |
| --- | --- |
| NPC普通攻击 | `SharedSceneOrdinaryAttack.TryCommitOrdinaryDamage`→ref proposal重载；缓存ShieldProposal／ShieldDamage |
| NPC技能 | `SharedSceneMonsterSkills`普通路径→ref proposal；ordered路径→execution重载 |
| 玩家普通／目标技能／ordered技能 | `SharedScenePlayerOrdinaryCombat`、`SharedScenePlayerTargetSkill`、`SharedScenePlayerOrderedEffects` |
| 联动、鞭／形态、宠物、脚本NPC | `SharedScenePlayerLinkedSkills`、`SharedScenePlayerFury`、`SharedSceneOwnedSummons`、`SharedSceneScriptedNpcMelee`及`SharedSceneInstance.TryDamage`均调用PrepareCombatDamage |
| DamageOnce、3001／周期HP | `SharedScenePeriodicHealth.PreparePeriodicHealth`直接对同proposal.ResolveHealthChange，包含正恢复和负HP花费，不能将一切负数都改成转移 |
| 触发技能、多段及攻击宏内已算HP | `CandidateCombatEffectRuntime.TriggeredSkills/MultiStroke/AttackMacros`在Work上ResolveHealthChange后发出已冻结HP动作；必须在原解析阶段转移一次，场景落地阶段不得重复 |

`SharedScenePeriodicHealth`与`TryCommitCombatEffects`已有共同提交出口：先完整准备变化图、校验source/target baseline与死亡奖励预留，再在同一runtime提交回调中依次验证全部玩家HP→leading HP→附加HP动作。现代Map玩家为MemoryOwnedHealth，这允许两玩家在场景单turn内共同提交；不通过新PG连接或两个独立资产提交实现假原子性。

**需保留最终After值。** NPC普通／部分技能缓存只有ShieldDamage，再用原HP减该值。对于死亡保护恢复HP等非单纯扣血结果，这不是完整HealthResolution；2075接入时应共同改为缓存准确Before/After/实际损益，最终安装After，不用净Damage反推HP。其它已经使用HealthAmount.CurrentHp的入口保留现行语义。该项是双HP与死亡保护验收的必要交叉检查，不应被“转移数值已算”掩盖。

## 建议的最小公共接口

1. `CandidateCombatEffectProgram`新增typed `DamageTransfers`，命令只保存slot／份额／原P2。`ClientEffectCommandFactory`新增2075 family/decoder，完整参数检查；不把它编成属性、免伤盾或普通Once负HP。
2. 由实际active instance推导`DamageTransferSnapshot`（instanceID/effect/slot/caster/受益者/期限/份额），无需另建会漂移的关系表。KnownEnchants仅ID/stack不足以恢复原caster。`SceneKnownEnchantState`增加RuntimeDamageTransferEffects，`CurrentSkillEffectCatalog`仿照shield/floor/protection验证真实runtime能力；只有外部marker则明确`damage-transfer-original-caster-unavailable`。
3. 新增typed incoming damage context，至少包括原实际攻击者、伤害来源类别／effect、是否为转移后续。将“真实受伤”与“HP花费／直接赋值／恢复”分开；建议独立`ResolveIncomingDamage`，内部复用既有`ResolveHealthChangeCore`。未提供真实伤害来源的旧负HP入口继续按原HP变化，不自动获得2075资格。
4. 同一Work内生成不可伪造的transfer receipt和已解析的来源者HP动作：包含原关系instance、保护双方精确实体、原攻击者、原入伤／分流份额、双方前后HP、来源者盾／死亡保护结果及NoChain。场景只接纳本proposal自身产生并保留的receipt，不泛放友方负HP。
5. source转伤调用同一盾／底线／死亡保护核心，明确`AllowTransfer=false`。自身施放收到的2075关系属于合法自指但不转移，仍照常处理其自身51443盾；A↔B或多关系也不能形成递归、重复减伤或无界链。

所有窄图能力门同步登记新typed字段：`CandidateEffectEventCapabilities`的纯属性事件／kind0载体、`PlayerSkillCasterEffectHook`、Adapter各self/附加根／SelfSpellHits严格谓词都不得因新增字段被忽略而错误认可“纯属性图”。51410本人／队友Buff走实际SelfEffects图和真实友方接纳入口，不按该技能ID例外。

## 显式本地阶段候选

当前文字不足以裁定所有顺序；建议首实现采用以下一致公共策略并单独验收：

- 原攻击者、主目标防御／元素／一般承伤公式先照常算出本次入伤D。2075在最后HP提案内、受方次数盾／底线／死亡保护前，分出`T=floor(D×P1/100)`；主目标后续入伤`D−T`。
- 来源者对T再走其真实次数盾→HP底线→死亡保护。不能重跑一次攻击／目标防御或再次触发2075；51443由此自然消费一发及其35%吸收。主目标也对自己的D−T走原保护链。
- 当前35%例的来源者51443完整存在时，仅为解释阶段：无其它保护的主目标承受65%入伤，来源者先分到35%再由自身盾吸收35%；具体整数结果按每个阶段截断，不直接硬编码22.75%。
- 分流依据入伤D而非先按主目标剩余HP裁掉的损失，过量伤害也按此分份；来源者死亡保护可改变实际HP损益，但不改变原主目标份额。此为本地候选，需致死／过量实测。
- 真实施法者已死亡、离场、换代、退役，关系停止分流，主目标照常承担完整D；绝不将原份额丢弃或转给同号新actor。仍活着但缺runtime/source基线属于能力缺口，应整次提案拒绝或等待，不默默忽略关系。
- 多个有效关系建议只取最强份额、同份额按稳定instance时序／原caster／slot决定；不叠加到100%以上。没有当前多关系裁定证据，此条必须标为候选并记录被选／未选关系。来源者在同Work早先已死亡时，后续cut不继续分流。
- 不新增持续距离／实时同队限制：状态保留其接纳时的准确caster关系直到撤销／到期，符合已有HOT保留原caster的策略。若改为离队即时失效，必须另有当前来源并在同生命周期入口实施，不能在扣HP时临时找队。
- 主目标原本免伤／GM无敌不产生可转移入伤。来源者自身保护照常吸收其份额；其无敌／位移保护的明确处理应走同一伤害接纳能力，记录零来源者损失，不假装实际扣血。

## 归属、玩家/NPC及共同预留

关系精确实体统一使用`Token ?? Incarnation`；caster与受方均必须为原实例，不混OwnerEpoch、属性Revision或持久角色ID。转伤保留原实际攻击者作为击杀／奖励／仇恨来源，不把施盾者或受保护者伪装为攻击者。转伤是接收一次实际伤害，不再产生攻击event2、吸血或攻击连锁；来源者实际掉血可进入现有受击event4，完整shield吸收则按既有受击定义记录。

首落地可支持所有已有完整场景HP拥有者：玩家须现代MemoryOwnedHealth，biology须精确实例与完整template/core及既有死亡出口。禁止仅因NPC类型就忽略2075，也不凭模板ID替它补公式；无完整HP/来源能力在接纳前诊断。传统跨库持久HP回调不能把多玩家独立写入称为共同提交，应明确`damage-transfer-combined-memory-owner-required`，不故障回本地PG。

当前实际攻击提案出现额外来源者后，不可只预留原攻击者和原目标：

1. 在RNG／盾计数／费用提交前，按实际目标当前active关系发现精确protector（最多单选，且不是扫描全场所有队友）。原范围攻击对每个实际受方取闭包并去重。
2. 检查双方MapActorReservation、targetHealthReservation、PlayerResourcesPending、退役与runtime owner占用；已占用返回typed deferred并等待原实际root，不取消成无分类，也不先扣一方。预留在同turn重读关系并比较参与者集合，变更则重新发现。
3. Work.PreparedHealth与WorldActions已经使runtime storage reservation包含protector；需将typed receipt也纳入相同参与者集合，并在场景落地前核对两方HP／MaxHP和完整属性baseline。跨runtime真实非空owner不能偷换或另开提案拼接。
4. 若完整图里的盾／死亡保护后代又产生HP动作，先穷尽PreparePeriodicHealth，再冻结最终参与者与奖励死亡集合。使用现有ReserveStorage/Rebase保留原随机选择和实例，不以宽松revision重播；后续新增参与者超出原Map预留必须在提交前拒绝／重新发现。
5. 验证所有玩家HP owner与保护状态后，同一提交回调安装双方HP、保护计数／到期后代、死亡与S53742／现有效果HP事件；发送失败不重做HP或费用。任何一方未完成、拒绝、身份改变或未决业务都不能变成另一方单独成功。

## 实施顺序和文件

| 顺序 | 拟修改功能区 |
| --- | --- |
| 1 | `CandidateCombatEffectProgram.cs`；`ClientEffectCommandFactory.cs`及新decoder partial：typed2075＋完整形状；`CurrentSkillEffectDefinition.cs`／runtime Combine／`CurrentSkillEffectCatalog.cs`：真实instance能力证明 |
| 2 | 新`CandidateCombatEffectRuntime.DamageTransfers.cs`与`DeathProtection.cs`的负HP核心拆分；`CandidateCombatEffectExecution.cs`、`CandidateEffectBatchProposal.cs`及`Runtime.CreateProposal/ForkPrepared`保留typed上下文、receipt、参与者和稳定已算HP |
| 3 | 新`SharedSceneDamageTransfers.cs`封装准确actor／HP能力及参与者发现；`SharedSceneShields.cs`两个Prepare／Preview一并复用新入口。Preview只读，不消耗盾／保护、不额外RNG，并必须与真正提案顺序相同 |
| 4 | 上表所有真实伤害生产者传原攻击者和伤害来源；普通／monster技能holder缓存After。`SharedScenePeriodicHealth.cs`真实damage与HP cost分流，接入typed transfer action，绕过仅对该证明成立的友方负HP门；frozen动作不再转移 |
| 5 | `SharedSceneBuffAttributes.cs`、`SharedSceneMapCombatAdmission.cs`及相应clock提交：双方预留／完整死亡奖励／所有memory owner预检／原出口发布；严格能力谓词同步字段 |
| 6 | 仅必要隔离编译和修改文件reuse；不跑全套或新夹具。真实验证由root复用本轮持久角色，记录下述边界 |

## 最小真实验证

由root选择本轮已有剑盾左支授予51410的真实角色及一名真实队友，保留身份／装备／源神／业务进度。使用真实Boss原生攻击，稳定保持双方存活和同场；不假注册61987、不生成queue或用脚本夹具模拟受伤。

1. 实际51410接纳：受保护者51410原caster正确；51443只在来源者，原9999 hits/35%、60十分秒。本人也收到关系时不自循环。
2. 一次Boss普通、一种Boss技能、一次效果DamageOnce、一次实际周期负HP：同时记录两方受击前后HP、原入伤D、选中关系／T、双方盾计数及最终receipt。每类都必须观察真正双HP变化，不能以图接纳替代；若缺合适实际入口标未测。
3. 35%来源者盾的计数与减伤共同生效；盾破／撤源、双方低HP致死、准确致死的死亡保护／HP底线各按真实可取得能力验证。对照原目标另有盾时的顺序，记录候选结果，不能只看两HP总和。
4. 6%53120须通过其53116真实上游产生后再测；未知上游只标未测。HP花费、治疗、无敌零入伤不转移；无攻击event2／吸血重复。
5. 原caster离场／死亡／换代、到期／驱散、多个保护来源、其中一方已有真实资源操作预留：无丢份额、无串新actor、无半提交；双方正常Committed/Confirmed释放及事后未决0由总批次核对。未实际制造的故障条件只登记待测，不主动故障注入或重启。

每次至少保留伤害来源种类、原caster/target完整实体、root instance/slot、双方Before/After、Raw/Transferred/Absorbed、保护消耗／死亡、取消或deferred原因、实际封包时间和正常保存释放结果。候选算法、来源资格、部署、真实验收分别记载。
