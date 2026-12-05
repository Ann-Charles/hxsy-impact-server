# AzerothCore 属性计算、角色快照与贡献汇总：HXSY 对照

日期：2026-10-14。范围：承接[Buff 生命周期对照](azerothcore-buff-lifecycle-comparison-20261014.md)，研究属性来源、汇总阶段、派生重算、角色/战斗/存档快照及同步出口。本轮只研究/记录，不修改业务或运行测试。

## 1. 证据与总体判断

- 使用最新完整源码 `work/references/azerothcore-wotlk-latest-download/`，固定提交 `aa8a04c82ffc315277e93e937b4e6a0d7a6aba58`。所有外部源码链接锁定此提交。
- HXSY 对照为本轮实际工作区源码；指纹位于 `work/exports/azerothcore-attribute-study-20261014/source-manifest.json`，不是部署 DLL 或容量结果。
- 已确认的是调用链/源码行为；Impact 运算公式中标记 V15 candidate 的部分继续保留候选等级。WoW 的职业系数、数值、加乘顺序和字段布局不能替代当前 Impact 证据。
- 现行部署目标仍是[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，本研究不创建另一份架构选型。

判断：AzerothCore 值得借鉴的是**计算阶段明确、派生依赖显式、批量变更后统一重算、按实际变化同步**。HXSY 已有来源账本、完整来源替换、不可变结果和未来到期帧，继续沿这些结构收口；不用可变 Player 字段或分散 apply/unapply 累加器替换现有快照。

## 2. AzerothCore 属性组织与计算阶段

Unit 的修正按 UnitMod 属性桶和 modifier 类型组织：基础固定值、基础百分比、额外固定值、最终百分比。桶在 Unit 内初始化；装备/Buff 等生产者调用公共修改入口，属性变化再进入 UpdateUnitMod。

基础 stat 的已读组合是：

```text
最终 stat = ((创建基础值 + 基础固定修正) × 基础百分比系数
             + 额外固定修正 + 明确的附加值) × 最终百分比系数
```

这只是 AzerothCore 此 stat 入口的公式，不是所有属性/伤害共用的一条公式。最大 HP 还有耐力派生项，护甲、攻击力、武器伤害等各自使用相应依赖。整数转换、float、上限和免疫也要在具体消费者中核对。

例子只用于说明阶段：创建值100、基础固定20、基础系数1.1、额外固定10、最终系数1.2，得到170.4；把固定项和百分比全部混加会产生另一结果。不能用该例作为 Impact 数值验收。

证据：[Unit modifier 入口](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L11566-L11631)、[GetTotalStatValue](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L11799-L11830)、[UpdateMaxHealth](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/StatSystem.cpp#L313-L324)。

## 3. 来源不是一律求和：修正类型、组规则与条件

AzerothCore 有两类相关路径：

1. 固定修正可以按 apply/unapply 加减到 UnitMod 桶；百分比也有专属入口。
2. 对实际 Aura 列表按类型/条件重汇总，部分同效果 SpellGroup 先选择组内规则允许的最强值，普通组外效果再累加/相乘。

`GetTotalAuraModifier` 与 `GetTotalAuraMultiplier` 不同：前者累加固定量，后者组合百分比系数；同效果组规则在汇总前处理。Aura 百分比移除的相关 handler 还会从剩余有效效果重算系数，避免简单反向操作留下错误。

因此“两个 +10%、+20%”不是足够完整的定义：可能相加、相乘，或同组择强。百分比相加得到1.30，相乘得到1.32；哪一种合法由该游戏/属性/效果规则决定。HXSY 不能直接把 WoW 的 multiplier 或组规则用到当前所有宏。

技能元素、武器、目标类型等条件性修正，有些在 SpellDamageBonusDone/Taken 等具体战斗入口选择；不能认为客户端面板一个总数包含全部战斗语义。

证据：[Aura 固定/倍率汇总](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L5974-L6026)、[百分比 stat handler](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L4225-L4260)、[总百分比 stat handler](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L4334-L4373)。

## 4. 派生依赖与批量重算

已读链：

```text
装备/附魔/Aura 状态变更
  → 公共 modifier 桶
  → UpdateUnitMod
  → UpdateStats / UpdateArmor / UpdateMaxHealth / UpdateAttackPowerAndDamage …
  → 对应最终属性字段及客户端变化标记
```

例如敏捷更新会触发护甲、暴击、闪避和攻击力；耐力更新最大 HP；智力影响法力、法术暴击以及相关护甲/法术修正。具体映射是 WoW 的规则，这里借鉴显式依赖而非职业公式。

批量初始化/重建时 `_ApplyAllStatBonuses` 暂停派生更新，先应用所有 Aura 和装备修正，恢复后执行 UpdateAllStats；移除也有对应批量入口。`CanModifyStats` 只控制派生重算，不是事务回滚、角色 owner 许可或客户端停止读取的证明。

装备 `_ApplyItemMods` 同时处理基础属性、装备技能、依赖 Aura 与附魔；耐久损坏/修复改变资格时也重建修正。来源是否有效是生产者职责，不能只按背包存在统计装备贡献。

证据：[UpdateUnitMod](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L11656-L11716)、[UpdateStats 依赖](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/StatSystem.cpp#L97-L164)、[批量重算](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/StatSystem.cpp#L1004-L1028)、[装备入口](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Player/Player.cpp#L6753-L6787)。

## 5. HXSY 当前贡献来源与防重复结构

[ClientStrengtheningAttributeCatalog](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientStrengtheningAttributeCatalog.cs)生成[PlayerAttributeBuildPlan](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/PlayerAttributeBuildPlan.cs)，统一交[PlayerAttributeFactory](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/PlayerAttributeFactory.cs)。

| 来源 | 当前稳定来源形式 | 重要边界 |
| --- | --- | --- |
| 等级/职业基础 | Progression/character/level | 使用经资格验证的 pre-equipment baseline，不取已经加完装备的最终 Profile 作为基础 |
| 基础政策 | Baseline/character/defaults | 暴伤/命中/治疗/移动/空手时钟等，保留证据与候选标记 |
| 属性点 | Progression/character/stat-points | 伤害/HP 基点与固定量，原有取整阶段不变 |
| 单件装备 | Equipment/equipped/{instanceId} | 实例强化/品质/词条、活动资格和对应宏；无效装备不能继续贡献 |
| 套装档位 | Equipment/set/... | 按当前套装激活结果生成独立档位，移除旧档位，套装 tier 规则仍有候选边界 |
| 冒险之路/武器专精/时装 | Passive/adventure-road/...、weapon-expert/...、fashion/... | 原资格和完整来源状态；时装候选未确认结果不能进入汇总 |
| 在线 Buff/Fury 等 | Buff/{incarnation}/{producer}/{instance} | 来源/生产者版本准确，移除只撤销自己的贡献，不撤别人的同类状态 |

BuildPlan.Owns 限定自己能替换/撤销的来源，不把换装解释成“清掉全部 Buff”。`PlayerEquipmentAttributeBaseline` 校验职业、等级、来源与候选政策，避免累计最终属性再叠装备的双算。

`PlayerAttributeSourceUpdate` 是该来源的完整状态：重复相同状态保持幂等，空状态撤销，缺失的旧来源显式清除；不是每收到一次通知就累加一次。Factory 拒绝重复来源、重复 effect/slot/attribute 行、冲突汇总规则、非有限值/精度越界与未经注册的定义。

`BuffAttributeContributionBridge` 另核 owner incarnation、producer version，旧版本或同版本异内容拒绝；同版本重放仍对实际 sink 核对遗漏来源。这些能力应继续复用到 Game/Map 值契约中。

## 6. HXSY 汇总与最终核心的实际阶段

```text
经资格验证的基础/装备/加点/被动/实时来源
  → 来源整批替换，保留未归当前生产者的贡献
  → 按属性 ID、显式 Merge/Condition/Stage 汇总
  → PlayerAttributeBuildPlan.Compose / CompileCore
  → Offensive、Defensive、MaxHp、Movement、技能输入等核心
  → PlayerBattleAttributeSnapshot
  → 战斗按目标/技能上下文选择；面板按原生字段投影
```

Factory 已支持 Add、Maximum、Minimum、Latest；不同属性是 Flat、PercentagePoints 或 Scalar，并携带 Stage、Condition、ConsumerQualified/ConditionsQualified、CombatRole 和来源证据。未知语义不是零；缺上下文时 TryRead 返回诊断。

原生百分比/标量保留 float32 输入；有 EvaluationOrder 的 Add 行按现有来源类别/生产者顺序累加。整数域、加点、换算、限幅和取整由既有 Compose/消费者处理。不能重排成普通 double.Sum 后最后取整，也不能把所有 rate 都塞进一个总百分比。

Compose 的当前顺序包括基础/固定/武器输入、加点与基本比例、攻击转换 HP/防御/闪避、最终倍率以及最终合法域。该顺序保留已有 Impact 映射/V15 候选边界，不采用 AzerothCore 四桶公式替换。

`SkillComposition` 还明确分开非 Buff 百分比与 active Buff 百分比，保留选中主/副武器基值等技能输入；这说明最终面板攻击值不能作为每种技能重新计算的唯一输入。

已有 Runtime 贡献账本中的元素/控制等量与按定义投影的 BasicAttributes 不是同一种输入。前者已按实际命令/层数记账，后者按当前候选投影规则处理；不能统一再乘一次 Stack、再加一次状态数来“补全汇总”。

## 7. 角色快照需要分清四种用途

| 用途 | 当前 HXSY 对象/状态 | 正确使用方式 |
| --- | --- | --- |
| 角色资产/长期输入 | CharacterInitialProfile、Inventory、Recovery、BuildPlan 与资产协调器状态 | Game 持长期权威；Profile 中保留的 HP/派生投影不能覆盖 Map 的最新 HP/Buff |
| 战斗属性帧 | PlayerBattleAttributeSnapshot / PlayerCombatAttributeCore | 不可变结果，携 ActorId、factory Generation、Revision、ValidFrom/Until、来源/条件/诊断；战斗冻结具体帧 |
| 实时场景/客户端视图 | 场景已提交 actor/效果、面板/协议发布基线 | Map 权威；Gateway 消费准确已发布身份/顺序，不能自行重算或读两个阶段的值拼成同一帧 |
| 存档批次 | 冻结资产 batch、sequence/watermark、Archive receipt | 保存某个前缀；Committed 确认基线，不把旧全量 Profile 回灌最新在线状态 |

这些视图允许存在，但不允许各自拥有一份可写的同一属性/资产真值。Factory Generation 不是角色 OwnerEpoch、actor incarnation、场景 epoch、资产 sequence 或 PG version；版本数字相同不能代替共同身份。

AzerothCore 的已读主链主要更新可变 Unit/Player 修正桶和最终字段，查询活跃 Aura 得到条件性修正；没有在本次路径中找到与我们上述不可变 timeline/固定资产 batch/跨服务共同身份完全等价的整体角色快照。不能把它的网络变化字段称为一份事务一致的角色快照。

HXSY `CombatDamageAttributes` 同时带已捕获 snapshot、上下文和计算时间；公共计算器验证帧时间/资格并记录 read stamp。已经冻结的合法攻击结果、待命中计划和需要重新读取的防御状态要按真实分支处理，不能让重试自动换属性帧或重新随机。

## 8. 到期时间线：我们已经具备的有效读能力

Factory.Compile 会枚举贡献/诊断的到期边界，对每个未来区间预编译总量与核心；连未来去掉负贡献后可能出现的越界也在发布前检查。Publish 用一次 Volatile.Write 替换整条不可变 timeline。

ReadSnapshot 按计算时刻二分选择已编译帧，读路径不重算、不改账本；账本 Expire 清理不是正确有效读的前置。这种能力应保留，而非照搬 Aura 遍历后再逐字段改变。

**与 Buff 生命周期的边界**：属性时间线到期可使该帧不再消费过期行，不等于 Runtime 的 End/控制/护盾/显示绑定都已完成回收。因此上一份 Buff 对照中“到期未清理贡献”的风险，需区分账本尚在、当前有效属性帧及 actor 发布状态，不能据此断言过期属性必定继续参与伤害。

场景 `RefreshPlayerAttributeSnapshot` 核当前核心、更新攻防修订和移动投影；当合法最大 HP 改变时合并最新在线 HP。部分受控构建路径以已资格化 BuildPlan 为输入，不把所有缓存字段永远逐个要求相等；跨服务目标要用真实依赖版本/共同完成证明明确这类边界。

证据：[Factory](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/PlayerAttributeFactory.cs)（292–413）、[战斗帧](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/PlayerBattleAttributeSnapshot.cs)、[场景安装/刷新](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneInstance.cs)（292–385）。

## 9. 最大 HP 与当前 HP：避免借鉴成隐式回血

AzerothCore 重算最大 HP，并在某些 Aura/属性位分支按原生命百分比调整当前 HP；这不是每次属性更新都按比例回血。具体规则属于 WoW。

HXSY 已读通用场景路径使用最新在线 CurrentHp，最大 HP 降低时截到新上限；成长/复活/明确恢复等有各自授权分支。ProjectPlayerCurrentHp 也预览完整新计划，使用 scene 当前 HP，不能取存档中的旧数值。

例子仅说明策略：原 HP400/上限1000，装备把上限升到2000，普通“保当前 HP”仍是400；比例恢复则会是800。采用哪种必须看当前业务契约，不能为借鉴而把一次换装变成回血。

Game/Map 跨域换装应先固定永久输入和资格，再由 Map 在共同完成时安装并按公共 HP 规则合并；纯 HP/Buff 变化不反向覆盖 Game 长期资产或触发在线 HP 定时 SQL。

## 10. 客户端面板与真实战斗

AzerothCore SetUInt32Value/SetFloatValue 仅在字段改变时设置 changesMask 并加入对象更新队列；网络构包再按玩家可见字段汇总。部分面板字段是展示投影，实际伤害还按攻击者/目标/技能读取修正。

HXSY `PlayerPanelAttributePackets` 已从完整属性帧发布条件字段与完整基本 rates，包括移除后的显式零；未知字段不填造值。`PlayerCombatAttributeCore.PanelProfile` 为面板元数据/投影，不是另一条数值权威。

借鉴 dirty/dependency 做法可以减少重复计算/发送，但一次属性共同提交仍发布完整有效帧；客户端展示字段缺少某修正，不应通过临时改面板公式代替真实战斗消费者接线。

证据：[Object 字段变化](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Object/Object.cpp#L648-L659)、[float 变化](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Object/Object.cpp#L735-L748)、[HXSY 面板](../../../../src/server/Shared/Impact.Gameplay.Core/Protocol/PlayerPanelAttributePackets.cs)、[统一计算器](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CombatDamageCalculator.cs)。

## 11. 本轮定位的现有边界与风险

### 11.1 已确认：重绑 Factory 的贡献元数据遗漏

`SharedSceneInstance.BindPlayerAttributeFactory` 调用 `BuffAttributeContributionBridge.TransferTo`。TransferTo 用 next.Create 重建每行，只传 Source/Slot/Attribute/Value/Rule/ExpiresAt/EffectId；Create 默认没有设置原行的 EvaluationOrder、MacroKind，两项元数据不会被复制。

因此该能力不是未使用的预留代码。MacroKind 的来源诊断信息会丢；若输入带 EvaluationOrder，则迁移后显式累加顺序也会丢。是否影响某个真实角色的具体数值，需用真实投影/定向验证确认，不能在未运行时宣布已出现全职业属性错误。

建议第一批修正：重绑/跨服务序列化完整保留必要行元数据，并保留注册定义/规则资格；定向覆盖重绑前后总量、技能条件通道、来源 trace、float32 顺序及旧实例残留。不能以“复制数字相同”认定迁移等价。

证据：[Bridge.TransferTo](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/BuffAttributeContributions.cs)（114–137）、[Factory.Create](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/PlayerAttributeFactory.cs)（99–109）、[实际调用](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneInstance.cs)（292–310）。本轮只记录，未修代码。

### 11.2 已确认：部分场景属性查询推进世界

`ReadCombatAttributes` 与 `TryReadCombatAttributeOverride` 的受控入口仍调用 UpdateActors；Factory.ReadSnapshot 自身则是纯不可变读。这个差异不能被方法名 Read/Snapshot 掩盖。

五服务时 Gateway/GM/面板等查询应读 Map 已发布的 immutable view；需要推进的操作走明确场景命令入口，不能一个属性请求推进 AI/周期/HP 或进入存储/网络等待。

证据：[场景查询](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneBuffAttributes.cs)（280–288）、[覆盖属性查询](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneCombatAttributes.cs)（12–23）。

### 11.3 待测：时间线与消费者版本的成本/一致性

Compile 对每个到期边界重汇总并构造完整 core/多个通道。最坏成本随贡献数和不同到期数增长，不能仅因读路径 O(log deadline) 就宣称总成本很低。多次近同时更新也可能重复预编译。

发布时序还涉及 factory revision、actor 攻防 cache revision、scene commit sequence 和网络基线。已有防重/guard 需保留；五服务组合视图仍需 typed 身份、实际依赖版本和共同完成，不能用两侧 revision 恰好相等充当同一提交点。

这些属于源码可定位成本/待验证时序，没有本轮压测或实际故障结论。

## 12. 具体借鉴与改造顺序

| 优先级 | 建议 | 保留的现有机制 |
| --- | --- | --- |
| 1 | 修正贡献重绑/传输的完整元数据；给来源版本与内容 hash 明确契约 | 完整来源替换、同版异内容拒绝、重复幂等、定义/规则资格 |
| 1 | 分清永久输入、活动贡献、有效战斗帧、实时视图和存档前缀 | pre-equipment baseline、BuildPlan、Factory、CharacterAssetCoordinator |
| 1 | 将场景查询改读已发布视图；推进只走场景写入口 | snapshot 时间有效性、准确 incarnation、共同提交/真实依赖 |
| 2 | 明确属性阶段/单位/条件/合并/限幅/取整的规则契约和来源 trace | 当前编译宏与原始资料证据；不复制 WoW 四桶或加入缺资料数值回退 |
| 2 | 批量变更统一编译/安装，把依赖图显式化 | Factory 整批预检和一次发布；不把 CanModifyStats 布尔当原子提交 |
| 2 | Game 发经资格化永久来源输入，Map 合并活动贡献，共同完成后发布 | Map 最新 HP/Buff/控制；不把已加装备的永久最终值当原始基础再叠 |
| 3 | 测量后缓存稳定中间输入，按实际 dirty 依赖重算，减少时间线重复分配 | 所有未来帧仍需完整资格/越界校验；取整顺序与 read stamp 不变 |
| 3 | 提供可解释的属性明细视图 | 每项总值可追溯来源/原 slot/macro/阶段/汇总规则/期限/证据，不依赖日志猜来源 |

目标数据流：

```text
Game：资格化基础/装备/加点/被动的完整永久输入
  → Map：同版本永久输入 + 当前合法活动贡献
  → 公共编译器：完整最终战斗属性帧与条件通道
  → 与实时状态完成准确安装/HP合并
  → Map 发布一致结果 → Gateway 按原生协议输出
  → Game 冻结需要持久化的长期结果 → Archive 确认保存前缀
```

共享编译库保留算法代码复用；跨进程传值/hash/版本，不传 CompileCore Func、Factory 对象、锁或线程 capability。永久输入可附预检核心，但不能把它和另一份在线最终核心相加。一次打击只选择已有合法帧，不每次去 Game/PG 重汇总装备。

## 13. 待集中验证与本轮边界

待测：同来源重复/旧版/异内容、装备增减/损坏修复与套装档位、Buff 刷新/到期/不同来源保留、float32顺序/取整/限幅、多个未来到期点、贡献元数据重绑、HP上限变更但不隐式回血、条件缺上下文、同一攻击冻结帧和目标变化、读取不推进世界、Game/Map旧帧/断链/重入、面板显式归零、10/50/100人贡献数/到期数与GC成本。

现有属性 Factory/BuildPlan/家族/快照测试只读取相关断言，本轮未执行；不以历史通过记录替本轮验证。本轮新增研究文档/导航和源码指纹，未改业务、编译、测试、IDA、数据库、部署或提交。
