# 当前 Impact 属性目录与来源工厂

日期：2026-10-10。范围：当前客户端属性登记、条件模型、来源台账与限定宏生产者；完整伤害公式和所有效果宏的战斗接线分别验收。

后续按用户“提供一个完整出口”要求，已增加不可变战斗快照与场景公共读取入口，详见下文“统一战斗快照出口”。出口结构完整不代表所有307个定义的生产者和公式均已接通。

## 当前结论

已从当前客户端高级面板与S57191桥接梳理出266个面板逻辑项和298个自身浮点缓存槽位。工厂登记266个面板定义、14个既有基础/核心消费者通道及27个语义待映射的浮点通道，共307个逻辑定义。显示项、缓存槽位和业务通道存在重合，**307不是307种已经生效的战斗属性，也不是客户端所有对象字段的总数**。

名称从规范库`T_TextIndex_cn.ini`按原始`client_id`读取；完整列表、条件、缓存键、资格和效果宏计数见[工具生成目录](player-attribute-inventory-current-20261010.md)。目录文件只用于审阅，不作为运行时定义来源。

| 分组 | 项数 | 内容 |
| --- | --- | --- |
| 通用攻击表现，UI10 | 47 | 主/副武器、全体/头目/精英/敌对玩家、目标元素、技能元素、特殊技能类别、穿透、上限、治疗值 |
| 武器攻击表现，UI11 | 126 | 21类自身武器×伤害/暴击率/暴伤，以及21类目标武器×相同三项 |
| 通用承伤表现，UI20 | 30 | 全体/头目/精英/玩家承伤、治疗/被治疗、吸血/反伤、经验/掉宝、元素承伤、特殊技能承伤、连击与PVP韧性 |
| 武器承伤表现，UI21 | 63 | 21类攻击方武器×伤害/暴击率/暴伤 |
| 既有基础/核心通道 | 14 | 六轴整数贡献、六轴百分比贡献、限定暴伤与命中 |
| 未完成语义映射的缓存通道 | 27 | 保留1059..1071与1343..1356原始编号、偏移；条件/单位/消费者待验证 |

当前21类武器名称来自客户端翻译：双刀、剑盾、双手斧、双手杖、双枪、火炮、法书、小竖琴、拳刃、战弓、太刀、镰刀、圣剑、手里剑、魔枪、撼魂弦、幻龙偶、御神鞭、升龙棍、星天球、源核炮。原始Item类型7..27的当前映射沿用[既有武器契约](all-profession-main-weapon-combat-contracts-20261009.md)。登记选择条件不授予尚未确认的战斗公式。

## 当前客户端证据

- 模块`game.bin`，版本18.0.1.58，基址`0x140000000`。
- SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 开始前执行`uv run --frozen task ida:check`，13336端点通过；每个MCP作业断言模块、基址和完整输入哈希。没有使用其他IDA端点或绕过MCP读取数据库。
- `0x1406CB270`：高级面板分组10/11/20/21分别初始化0..46、47..172、0..29、30..92。
- `0x1406CD270`：当前面板更新；通用文本数组`0x1414DE400`，武器文本数组`0x1414DE4C0`，通用承伤数组`0x1414DE6C0`；武器承伤更新使用`0x1414DE6C8[index30..92]`。
- **武器区域从+696开始**：`0x1406CECA5 lea rdi,[r14+2B8h]`，`0x1406CED2E movss xmm0,[rdi]`，循环递增4。因此UI11的126项对应缓存键1118..1243，不能按UI行号47推导为1119..1244。
- UI10最后的治疗值走单独显示分支，不赋予未经确认的S57191浮点入口；目录保留这条诊断。主武器暴击/暴伤、穿透等也可能结合其他字段或getter显示，缓存入口不等于最终显示/伤害值。
- `0x140415A50`：S57191自身actor匹配后写PlayerData。1059..1071偏移`4*key-2664`；1072..1336偏移`4*key-3776`；1337..1356偏移`4*key-3724`。1115收到缓存另乘0.01。六轴百分比入口沿用[当前面板协议](../../snapshots/20261016/protocols/player-panel-attribute-rates.18.0.1.58.md)。

MCP原始结果在`work/exports/impact58_21b311448cd9/attribute-factory-20261010/`。高级面板长结果截断时，仅从工具提供的同一MCP服务`/output`下载完整结果，保存`advanced-pane-complete.json`；完整反编译1727行。汇编核对保存`panel-native-float-loads.json`。

这是原生常量/显示布局的确认，不是新增C_Enchant原始数据库列的语义确认；本次没有资料库DDL、字段改名或资料写入。原始资料继续由已有Catalog读取。

## 工厂接口与规则

实现位置：

- `ClientPlayerAttributeCatalog`：严格限定当前游戏/资源索引哈希；从现有只读资料Catalog取名称，注册完整面板和浮点入口，诊断缺失/重名翻译及特殊显示入口。
- `PlayerAttributeFactory`：按actor隔离，贡献身份为来源种类/实例、效果ID、原始宏槽位及属性ID，保存贡献值、条件、阶段、规则证据及截止时间。
- `PlayerAttributeMacroFactory`：复用既有装备限定宏资格；2085产生六轴百分比，2043只接受mode0及其余参数为0，2091只接受已限定参数形式。事件宏、未知宏、非数值参数或未限定模式保留原文并返回缺口。

一次`ReplaceSource`完整验证后替换该来源；重复刷新不会重复累加，其他装备/Buff实例保持。`RemoveSource`撤销该来源，`Expire`移除截止贡献；`Snapshot`即使尚未清理，也在截止时刻排除它。返回的容器不可修改，其他actor的贡献不能交叉写入。

规则由有证据的调用方明确传入，支持相加、取最大、最新来源覆盖及数值上下限；同一通道存在冲突规则时拒绝替换。覆盖顺序使用单调序号，不能依赖Dictionary删除后的枚举顺序。移除覆盖者会恢复前一来源。

六轴整数贡献保留signed32精度；百分比及原生浮点通道保留float32输入和相加顺序，不把99999999的整数HP先转float32。工厂只汇总通道，不代替最终公式的乘法阶段、取整、短整数窄化或持久化事务。

选择维度分别为技能元素、独立目标属性、攻击方武器、目标武器、目标类别、攻击方类别和主/副武器。没有当前条件值时不匹配，不用目标普通攻击元素替代目标属性。未知条件定义只保留在无上下文的审阅快照，进入有上下文查询时排除。火焰技能伤害、对火焰目标伤害、双手斧伤害、法杖伤害保持不同ID和条件，不能合成一个总增伤。

层数、互斥组、覆盖准入和生效阶段仍由既有Buff/效果生命周期负责人决定，调用方交付已经准入的实例贡献；工厂不从中文名称或数值推测这些策略。不同Buff实例未必允许叠加，规则证据和生命周期准入都不可省略。

## 生产者接入与覆盖缺口

现有装备重建`ClientStrengtheningAttributeCatalog.SumPercent`已复用工厂的2085六轴解码入口，保持原有float32汇总顺序及资格范围；当前六轴重建与持久化链没有被新目录绕过。

工厂解码是按宏类型的整类能力，不按物品/技能ID加成功例外。`ReplaceCompleteSource`拒绝带缺口的投影，保留旧来源，避免部分解码被当成完整效果。一次装备包含多个效果时，效果ID区分相同槽位，避免误判重复贡献。

规范库C_Enchant共68061行、332种有效数值宏类型。源`86164`的sourceRow35476有原文`10/2`，完整定义无法解析；宏输入保留原文并定位到slot2，不能将它按SQL整数CAST当作宏10。宏目录包括事件、控制、表现和子效果，**332不是属性种类数**。

原有2142/2050元素效果运行时、命中/暴伤消费者及Buff实例账本继续按原有资格工作；本次没有把全部宏搬迁到新工厂，也没有宣布所有元素/武器/目标条件已进入伤害公式。新目录的面板定义默认`ConsumerQualified=false`，新的接线必须补宏映射、单位、层数策略、阶段和取整证据后逐类开放。

现有算法候选来源仍是既有V15研究，见[属性存储与汇总](attribute-storage-and-composition-current-20261010.md)、[装备显式基线](../items/equipment-baseline-strengthening-consumption-20261010.md)与[V15属性伤害](../../research/v15/v15-attribute-damage-reconstruction.md)。本次没有新增V15取证，也不将其地址作为当前Impact算法证据。

## 生成与验证

```powershell
uv run --frozen task client:attributes:audit -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9 docs/findings/player-attribute-inventory-current-20261010.md
```

工具从规范Catalog重新生成307逻辑定义、298浮点入口、332种宏及异常行诊断；不修改规范库，不创建运行时CSV/JSON资料副本。

新增`PlayerAttributeFactoryTests`并自行登记公共Program；仅执行该组、装备完整属性重建和显式基线三组，最终全部通过。覆盖条件隔离、缺少选择字段、替换/移除/到期、刷新不叠加、上限、最大/覆盖、完整替换回滚、跨actor拒绝、未知宏原文、事件/模式拒绝、多个效果身份、整数精度及总值溢出前拒绝替换。独立编译0警告/0错误，5个指定服务端文件的复用检查通过，16个修改文件的限定pre-commit与diff检查通过。日志在`work/logs/20261010/attribute-factory-*.log`。

本次没有运行全量检查、修改角色数据库结构、更新运行副本或代其他模块宣布实机验收。工厂和目录已交付；尚未确认的通道与消费者保留明确缺口。

## 统一战斗快照出口

实现为`PlayerBattleAttributeSnapshot`，工厂入口为`PlayerAttributeFactory.ReadSnapshot(now)`，场景入口为`SharedSceneInstance.ReadPlayerAttributes(lease)`。统一快照包含：

- actor身份、生产者`Generation`、该生产者内单调`Revision`、`ValidFrom`及半开区间截止`ValidUntil`。
- `Core`最终基础值：等级、最大HP、主/副武器攻击、暴击、速度、防御、闪避、暴伤、命中、治疗、攻击时钟；复用既有`PlayerOffensiveCacheSnapshot`与`PlayerCombatCacheSnapshot`资格及数值，不重新推导公式。当前HP继续属于战斗状态。
- `Definitions`全部注册定义、`Channels`各通道已汇总值、`Stages`各阶段索引、来源/效果ID/槽位/期限/规则证据明细。
- `PendingDefinitions`全部未确认定义；`Diagnostics`当前生效的未确认贡献、未映射宏原文、缺少核心资格等诊断。未接通不等于0。

`ReplaceSource`、`RemoveSource`、`Expire`和`CompileCombatCore`在发布前一次性编译当前与所有到期边界的状态；每个状态先完成通道汇总、规则/溢出验证及核心计算，再原子发布完整不可变时间线。任何当前或未来状态失败都保留旧台账与出口，防止一个负贡献结束后才暴露溢出。旧快照不会被后续修改。`ReadSnapshot`只对预编译边界二分选择，不加锁、不枚举来源、不调用核心计算器；`Snapshot`兼容接口改为选择预汇总结果。`Expire`是台账清理，读取正确性不依赖及时清理。

最终核心的生产者使用`CompileCombatCore(totals => ...)`注册纯计算器，捕获不可变、已确认的基线和装备资料，复用现有已确认计算链；必须依据传入的该状态通道值计算，不能读取可变状态或系统时间。注册和属性变更时计算器运行，战斗读取时不运行。基础/百分比通道是来源审阅结果，已经纳入`Core`的贡献不得在战斗中再次叠加。这个接口没有另建一套装备或等级算法。

条件增伤继续按通道和阶段保留。`TryRead(id, context, out value, out diagnostic)`读取一个已确认通道；已确认而无贡献/条件明确不符时返回0。ID未知、单位/消费者未确认、所需目标/技能/武器事实缺失时返回诊断。`Select(stage, context)`只选择该阶段匹配的已汇总通道，不重新汇总来源或把多个阶段压成总增伤；调用者仍须先确认所需条件事实。

`CanCalculateCombat`表示核心已确认且当前生效来源没有缺口，**不表示整个目录所有定义已接通**。`ReplaceProjectedSource`允许保留部分投影及未解码原文，但其快照无法获得完整战斗资格；原`ReplaceCompleteSource`继续拒绝部分投影。来源缺口同样可指定截止时间，并随来源移除/到期消除。

## 场景接入与提交边界

入场、已提交角色属性变化及最大HP变化自动发布同一类型的最终核心快照；仅当前HP变化保留原快照。普通攻击、目标技能、怪物自动攻击与Fury入口已改为读取`Actor.Attributes`中的攻防核心，保留原有独立攻防revision及持久化资源事务。尚未绑定来源工厂的场景只发布已确认核心，不伪造完整来源账本，也不把未发布的条件通道标作已知0。

完整目录工厂由`ClientPlayerAttributeCatalog.CreateFactory(actorId)`创建，注册计算器并提交来源后，可通过`BindPlayerAttributeFactory(lease, factory)`绑定场景；两者使用场景`TimeProvider.GetUtcNow()`同一时间域。场景只读取工厂已编译结果。绑定核对lease/actor和已提交核心；来源/期限切换更新场景快照并使旧攻防计划失效。工厂核心与已提交角色状态暂时不一致或当前来源出现缺口时，场景撤销其可用攻防核心并给出诊断；待角色提交与工厂结果一致后恢复。新lease不继承旧工厂。

现有所有装备/Buff/元素生产者尚未统一搬迁到完整来源工厂，本次提供明确的绑定接口并接入既有核心读取链。不能仅创建空工厂、固定返回旧profile后宣称来源已接通；生产者必须提交真实来源并使最终核心随通道变化。剩余面板/宏资格缺口沿用上文记录。本轮无新增IDA取证或数据库字段语义变更，无运行部署。

新增`PlayerBattleAttributeSnapshotTests`覆盖并发读取同一对象且不调用计算器、边界切换、条件/缺失事实、已知0/未知区别、当前和未来失败原子回滚、原文诊断、旧快照不可变、场景绑定/计划revision、HP与最大HP、未提交核心阻断和stale lease。定向联测范围为新出口、已有工厂、攻防缓存、普通攻击、怪物自动攻击、目标技能与Fury；验证日志在`work/logs/20261010/attribute-exit-*.log`，仅对修改文件执行格式与复用检查。

最终独立编译0警告/0错误，上述8组定向全部通过，8个指定服务端文件复用检查及12个指定文件pre-commit全部通过。没有启动全量服务端测试、全量check或全量历史审计。

## 统一贡献输入与批量发布

按用户后续要求，贡献统一入口为`IPlayerAttributeContributionSink.ApplyBatch(IEnumerable<PlayerAttributeSourceUpdate>)`，由`PlayerAttributeFactory`实现。Buff、装备、等级、被动与基础来源共用此接口；原单来源`ReplaceSource`和`RemoveSource`均转交同一入口，不另起汇总实现。

每个`PlayerAttributeSourceUpdate`包含稳定的来源种类/实例标识、该来源的完整当前贡献及当前诊断；空贡献且空诊断撤销整个来源。Buff准入、层数、互斥、内容及生命周期由Buff负责人决定，在已准入变化后主动推送完整状态；到期/移除主动提交撤销。来源期限仍进入预编译时间线，使出口不依赖撤销通知及时抵达。这里提供的是公共接入能力，尚未将所有现有Buff/装备/等级生产者搬迁成主动推送。

同一次操作涉及多个来源时，先准备各来源最终状态，再一次`ApplyBatch`提交；同一来源不能在一批中重复，生产者应先合并成其最终状态。工厂复制输入容器，验证actor、来源、贡献身份和诊断，再基于**整批最终状态**校验规则/溢出/核心，成功后只原子发布一次时间线。任一成员或未来到期状态失败，整批不生效。输入顺序决定同批已变化来源的Latest优先顺序，生命周期策略不由工厂猜测。

重复通知的贡献内容、顺序、期限和诊断原文都相同，则保留旧快照、版本和覆盖顺序，不重复累加或发布；若内容/期限变化则视为有效刷新。空批和撤销已不存在的来源也不发布。`PlayerAttributeBatchResult`提供actor、Generation、本次发布的首帧`PublicationRevision`及真实变化来源数，`Published`标示是否发生发布；按时点读取的具体帧Revision可能因预编译到期边界而更高。

```csharp
IPlayerAttributeContributionSink input = factory;
input.ApplyBatch(new PlayerAttributeSourceUpdate[]
{
    new(buffSource, completeBuffContributions),
    new(equipmentSource, completeEquipmentContributions),
    PlayerAttributeSourceUpdate.Remove(expiredBuffSource)
});
var combatSnapshot = factory.ReadSnapshot(now);
```

宏生产者可先通过`PlayerAttributeMacroFactory.CreateSourceUpdate(source, projection, expiresAt)`准备含原文诊断的更新，再加入同批提交；部分投影仍使该状态失去完整战斗资格。不要在生产者中通过“加值/减值”维护另一份总属性，也不要为了批量效果逐个调用会发布的单来源包装方法。

新增`PlayerAttributeContributionSinkTests`验证四类来源同批只计算/发布一次、输入复制、同内容重试不改变版本或Latest顺序、完整替换与撤销同批、空批/重复撤销、跨actor与重复来源整批拒绝、整批规则切换、诊断原文复制与重试、宏投影缺口及到期资格。属性相关仅执行该组与既有工厂/快照两组；日志前缀为`work/logs/20261010/attribute-input-`。本轮不涉及IDA、数据库语义变更或部署。

必要跨模块编译修复：`ClientItemBrowseCatalog.ReadEffect`的两个引用与现有效果契约不一致，原`lookup.Issue`改为`Reason`，`ItemBrowseMacro.Id`读取数值`macro.Kind`而非`CurrentEnchantMacro`对象。仅修正这两处引用并补物品浏览一组定向联测，最终独立编译0警告/0错误、共4组定向通过；不替物品浏览模块宣布其他功能验收。没有全量检查。

## Buff 生产者接入（2026-10-10）

已将现有技能效果、Fury与物品恢复接到同一 ApplyBatch；来源版本/角色实例校验、整批预检、死亡清除、重登恢复、孤儿贡献对账和活动状态工厂迁移见[Buff 属性贡献接入](buff-attribute-contributions-20261010.md)。本批新增38个内部已资格化渠道定义，Catalog共345项，原298槽/266个面板文本不变。最终基础核心仍由已提交Profile或属性模块的纯 compiler 提供，不重复叠加Fury；统一伤害公式尚未调整。

## 战斗条件通道接入（2026-10-10 后续）

已将现有生产战斗消费者统一到`CombatDamageCalculator.Resolve`，读取快照最终核心和预汇总条件通道。定义的`CombatRole`指定已取得证据的公式槽位；`SkillWeaponMask`按技能原始武器掩码匹配，独立于装备`WeaponType`。技能元素、不可变目标模板属性、运行时覆写后的同元素匹配及目标Boss/精英类别分别供给，未知事实或尚未映射的公式保留缺口诊断。

范围技能使用同一工厂的内部`PreviewBatch`预编译暂存来源状态，效果步骤成功后更新事务内快照，伤害时不重扫装备/宏/来源，也不提前发布真实台账。实际计算输入记录Generation/Revision并拒绝同一来源通道重复选择。详细当前客户端字段证据、V15候选边界及16组验证见[统一战斗与条件快照接入](unified-combat-attributes-20261010.md)。本次为源码接入，未更新运行服。
