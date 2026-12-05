# 当前2115属性技能增伤转移：原值类别与公共实现建议

2026-10-19。前半为只读研究初稿，当时没有修改server/test或运行环境；后续按root明确安排完成下文11文件源码节点，仍未构建、测试、部署、原生输入、业务PG或服务启停。ordinary/event命名空间有效改动保留，没有新增V15参考或IDA分析。

## 037实际边界

node034的`remaining-source-cannon-mode-left-037`中，角色2981实际输入52347，登记88，但无Action且拒绝。Map `work/logs/20261019/services/map/0b7d8fdcf59f4a149550b66c94141cd9/stdout.log:83`为`effect participant graph refused ... effect-friendly-participant-source/120751: slot2: command-2115-consumer-unavailable`；上层仅报告`self-skill-effect-graph-unavailable`。这是完整参与者图静态资格失败，不能用当次60级未选择120751为由删除条件兄弟图。

正确有序输入已规划父52347后临时52341/52342/52343，父拒绝后停止依赖，没有实际授予证明或子输入。角色Confirmed、epoch7/AssetVersion160、OwnerPresent=false、Retained=true。2115只是该批已暴露缺口；父图另有−3 duration/父寿命映射由root独立处理，修好2115不能预先宣布模式和临时授予通过。

## 当前来源和完整类别

使用只读`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；先核source_tables、source_layouts、field_dictionary，再按原始client_key读取。C_Enchant为来源42/V.3/63列，SHA256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；C_Spell为107/V.16/87列，SHA256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。中文T_Enchant_cn为140/V.3/6列，SHA256 `24a608d6edfc000c0db238602b92dfeafb21c59a195cc3aeb999e74d7bdb32ee`；名称/说明字典已confirmed，但宏业务语义不因此升级为confirmed。

全库2115为**48行、48槽**，全部kind1、period空、event slots空，P5/P6空。实际业务6条均为`3103(专精marker)`加`2115`；其余42条名为`2115測試物理/暴風/火焰/雷電/冰雪/聖光/黑闇`，最大层数100。

| 当前业务族 | 3103条件 | 完整2115参数 | 当前中文说明 |
| --- | --- | --- | --- |
| 冰雷领域3档 | 120748/120749/120750 | `(2,33/66/100,3,1,0,0)` | 扣除自身最多33/66/100%的“火焰属性的技能伤害提高”，扣除值加入“雷电” |
| 风火极境3档 | 120772/120773/120774 | `(4,33/66/100,1,1,0,0)` | 扣除自身最多33/66/100%的“冰雪属性的技能伤害提高”，扣除值加入“暴风” |

0物理、1暴风、2火焰、3雷电、4冰雪、5圣光、6黑暗的原值与测试行名称、相邻2142实际说明一致。P1为源属性、P3为目标属性、P4=1选择技能增伤，六条业务文案和原值相互支持。P2是待明确映射的转移限额，不是触发概率。42条测试矩阵的P1/P3遍历0..6，P2取10/50/100/150/300/500/999，P4取1/2/3/4；没有文本说明P4=2/3/4分别是哪种属性池，不能用枚举邻位猜成已确认的暴击、爆伤或受伤。

整库宏参数精确匹配这48个ID，仅六业务条有incoming：左120723的7020包含120751..753，120725清理包含同组；右120757包含120775..777，120759清理包含同组。C_Spell没有任何直接2115条目为根。42个测试行在这两类边检查中没有incoming；不据此声称其在所有静态类别、GM或未知入口绝对不可达。

业务图沿用现有原件`work/exports/18.0.1.58_21b311448cd9/remaining-ordered-inputs-20261019/current-mode-sources.json`。本次完整48行及字典/来源/入边导出在`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/element-bonus-transfer-2115-current.json`，SHA256 `beeff0ff6ea6993d4d5ac8cb4954c9d09b7fba38a421a3150af2bc8387cf104d`；仅研究证据，不作为平行运行Catalog。

## 能力划分与显式候选

2115应建模为**同一角色的既有元素技能增伤池转移**。它不改变原生伤害公式分类，不提供2162/2163属性身份，不做2164替换或2165感知，不产生另一段攻击、不扣HP/资源。现有2142的`CombatModifierAttributeChannels.ElementId(SelfSpellRate, element)`已经汇合装备、被动和Buff的对应增伤；2115宜复用该最终槽，避免另起只供源核炮使用的伤害入口。

建议typed `ElementBonusTransfer(SourceElement, MaximumPoints, DestinationElement, Channel)`，保留原effect/slot/instance/source和原始六参数。当前有说明的公共能力为`P1/P3=0..6、P2非负整数、P4=1、P5/P6=0`；它覆盖全部六条真实条件子及相同完整形状，不按任何ID授予。P4=2/3/4暂回`element-bonus-transfer-channel-selector-unqualified/<raw>`，原值完整保留；未来若采用这三种模式，须另列当前依据或明确新的本地候选，不借1类成功宣布全48类语义完成。

建议限额算法为`m=min(max(0,rawSourceBonus),MaximumPoints)`。把P2解释为**百分比点上限**，例如原源增伤10、上限33时转移10，而不是10×33%=3.3。依据是业务文案“最多”且测试限额含150/300/500/999；这仍是本地候选，当前文字没有直接证明官服的截断、上限单位或取样阶段。

建议在`PlayerAttributeFactory.Compile`的每个实际/未来到期frame中纯派生：先从未转换贡献得到raw池，按已有source顺序和slot处理有效transfer，各source只能消耗其raw donor剩余预算；转换所得credit不能在同frame再成为其它转移的donor。最终`effective=raw−debits+credits`，各属性总和守恒、负源不反向转移、不会循环放大。多来源争用的排序明确为本地策略，不冒称官服次序。cap可按现有Buff叠层规则来自该实例已缩放的metadata贡献，不再次乘层数。

将metadata与派生的正/负贡献都绑定原Source/SourceSlot/EffectId/Instance，并保留可定位的转移量、原池和目标池。factory按有效来源及到期边界重算；换装、被动变化、叠层、到期、驱散、死亡或来源撤销不靠反向扣值回填，也不恢复旧快照覆盖当前状态。同一proposal预览和最终发布必须使用同一编译器，不新增运行可变字典或PG存储。

持续动态重算是候选选择；文案也不足以排除“施放时冻结转移量”。选择动态方案有利于复用当前时间线及来源变化，验收时应明确验证换装/源Buff变化的实际选定行为，不能将选择标为confirmed。

## 必要接线和消费面

建议新增独立`CombatElementBonusTransfers`纯值模块，负责完整参数资格、metadata定义、派生及诊断；`ClientEffectCommandFactory`将2115注册为属性能力，`PlayerAttributeMacroFactory`投影metadata，`PlayerAttributeFactory`在各frame聚合后调用派生。定义仍走现有已资格属性体系，输出复用SelfSpellRate的native1101+element与伤害消费者，原生通知不用新增包。

`CurrentSkillEffectCatalog`与参与者整图需证明完整2115已被公共属性编译器消费；不能只增加decoder编号或忽略子图。自体/有限事件/纯修饰器能力若接纳2115，须调用其完整typed形状判定并保留其余条件、命令和subject门；特别是120751..753/120775..777的3103条件不能被当作普通属性行剥掉。60级实际只应由对应高档marker使一条转移生效，但其它档图仍应完整可资格。

现有消费者边界：普通玩家技能、linked/1999技能、拥有者召唤技能和生物技能走`CombatDamageCalculator.PrepareSpell/ReadRole`，能读取同一有效SelfSpellRate槽；2163产生多属性身份时按现有属性集合匹配，不重复同一贡献。物理技能0也有现有SelfSpellRate路径。普通平A不套“技能增伤”合理且应明示。

**研究时的DOT缺口**：node034的`ResolvePeriodic`不把普通技能/元素增伤用于B5组合结果，只消费相应暴击和独立后阶段；单纯完成属性池转移不会使DOT获得SelfSpellRate收益。源核炮临时52343为冰雪DOT，不能把本体/其它技能成功当作该通道已验。下文新节点已接公共周期候选，仍未构建或实测，不能回填node034结果。回复、固定HP与无技能来源周期损伤不自动继承技能转移收益。

## 集中验证建议

先用同一保留角色分别真实左/右模式，保留全部前置和临时登记原帧。按空源池、低于33、恰等上限、超过上限核两边元素槽、有效转移量和实际技能伤害；零转移也应有完整来源资格，不能当作未实现。通过现有公共loadout/合法技能准备源增伤，禁止伪造永久登记或直接写战斗结果。

再核三档marker互斥、负源、两个转移争用同donor、相反转移无放大、真实叠层、刷新、来源到期/撤销、模式结束原技能恢复与临时技能撤销。按当前公共动作、准确C_Spell结果、HP delta及各派生/周期来源分别验收；现有037失败和−3寿命边界保留。DOT、换装动态行为、P4未知模式分别记录，不能由字段登记、静态图qualified或编译通过替代。

## 本批源码实现：待构建与集中验证

新增`CombatElementBonusTransfers`：完整解码2115、模式1 metadata、原生SelfSpellRate槽的守恒派生。Factory每个有效/未来到期frame从原始来源重算，沿现有source发表顺序、同source按slot与原行次序分配raw预算；不会消费本frame新增credit。派生正/负行保留同一Source/SourceSlot/EffectId/MacroKind/ExpiresAt；Buff Source的实例GUID继续是当前来源身份，原值仍在原定义/程序。metadata cap0与转移量0也保留可核来源，不把空源池误报不支持。

`PlayerAttributeMacroFactory`投影metadata，`ClientEffectCommandFactory/Handlers`注册并完整核准；纯属性、自体SpellHit与有限/纯修饰事件能力明确核准2115完整shape，保留原3103、subject、兄弟图及其它能力门。没有改Runtime.cs、Lifecycle、Protocol通知或丢弃未知P4。原生元素槽1101+element沿同一Factory快照发表，不新增包、PG状态或角色数据。

新增`CombatDamageCalculator.ElementBonusTransfers`及周期调用：仅EffectKind2、真实Spell来源的属性技能公式、存在合法非零SelfSpellRate通道时，复用公共身份集合和signed-WORD选择，给B5/攻击基数/暴击后的同一负结果应用一次`max(0,100+rate)/100`，再走既有受体DOT与其它独立阶段。使用原有Round，不增加RNG或HP次数；结果携带`CombatPeriodicElementSkillBonus`，记录选定点数、阶段前/后伤害、攻击身份集、来源属性frame及候选版本。平A、HOT、吸血恢复、TopLevelSpellRecovery、按最大HP、字面FixedDamage/FixedHealth和已知自体HP操作不套这项技能公式。存在待消费元素技能通道但缺真实Spell来源的普通伤害公式返回`periodic-element-skill-spell-origin-unavailable`，不套用其它技能身份。

该周期门按公共合法技能通道划分，**不限定2115或源核炮ID**。因此带现有2142等合法元素技能增伤、且有真实Spell来源的DOT也将使用新候选；这类旧批伤害数字不能作为新节点通过结果直接复用，生命期、原始来源与旧HP证据仍保留。没有元素技能通道或最终匹配值0时沿用原结果；固定HP等独立能力也不借父Spell被扩大。52343尚未真实输入，不宣称模式或DOT验收。

清单`work/tmp/remaining-element-transfer-2115-files.json`，11个源码文件；selected diff-check exit0、`server:reuse:check`11文件通过，semantic fields checked=False。尚未执行构建、测试、部署、原生输入或业务PG。后续须分别核本批Catalog能力、真实父模式接纳/临时登记、原生元素槽、准确技能/周期HP、结束回滚及未知shape拒绝。
