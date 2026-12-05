# 全职业技能与源核炮战斗修复进展（2026-10-10）

本批由“角色技能修复”负责技能定义、注册资格、施法与战斗消费。武器、装备属性和角色成长分别由对应模块负责人维护。本文区分已接入代码、定向验证和待接入效果；不把定义数量当作可执行技能数量。

同日最新：正式普通目标技能已接入共用有序伤害/元素/效果/原生buff链；小兔子52333、52334及连续52333→52334→52333真实TCP定向通过。尚未更新运行服或完成实机验收，候选边界与验证见[本页正式接线记录](#正式通用执行接线2026-10-10)。

2026-10-10用户调整主线：先完整盘点职业技能与字段，按共用执行器/效果宏推进，职业特殊机制用阶段接口扩展。新入口为[全职业技能盘点与复用](../../validation/all-profession-skill-inventory-20261010.md)，含21个资料职业、514条面板定义、1241条职业关联扩展定义和4个公共登记项。当前字段87列全部登记，38列有明确映射结论、49列保留业务缺口；本轮13338 MCP实际确认V15的25个生成器注册键与公共阶段职业钩子，见[字段、工厂与职业接口依据](skill-generic-executor-field-map-20261010.md)。后续复用现有Runtime/SharedScene核心并接正式入口，不将这些盘点数量登记为已修好数量。

## 样本与原件

- 当前模块 `game.bin`，Impact 18.0.1.58，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，MCP `http://127.0.0.1:13336/mcp`。
- 当前 package index SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。规范只读资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`。
- `C_Spell.ini` V.16/87：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
- `C_SpellFormula.ini` V.4/22：`8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。
- `C_Enchant.ini` V.3/63：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
- V15 样本 `ZoneServer`，base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，独立 MCP `http://127.0.0.1:13338/mcp`。本批分析前执行规定 `ida:check`，查询中断言实际模块与完整哈希。仅作候选算法参考。

当前 MCP 原件在 `work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`；V15 原件在 `work/exports/v15-server_ff7e039fe330/skill-general-20261009/`。日期目录延续开始研究时的日期，实际定向验证跨至10日。

## 已接入：注册与定义不再限定战斧

`ClientSkillCatalog` 保存全21职业、514个职业 kind2/18定义与4个公共定义；保留原始 client key、source row、来源 SHA、资源 hash 和87列原件。目标字段解析失败不会丢掉独立的学习定义及来源。

`AssessLearning` 输入服务端已登记值、当前等级和主/副职业席位。分别判定未登记、外职业、未知副手、显式无副手及主/副需求等级；组合职业掩码不作席位匹配。登记值保持原始数值，不解释成技能等级或 Formula key。当前初始化仍只发同版初始范围：职业 kind2、主要求1、排除特殊0x20和隐藏0x2000000000。战斧/common byte1有当前抓包；其余职业 byte1标为候选，不授予全部高等级技能。

Zone 初始化将实际发出的 S4480 注册项保存为本会话施法资格。施法不再每次重新授予技能，也不再用 class4 学习白名单。当前未实现副手的服务端明确传副手0；不得用该值冒充未知状态。初批 Session 与 timing 限制等级1；后续同版 MCP 已纠正普通自身与 Partner 分支并接入登记值选行，见下文。更高角色等级仍需独立成长、装备与职业资源来源资格。

`ClientTargetedSkillCatalog` 改为当前 kind2/18、非零职业定义的通用映射，Formula key由服务端调用者提供。当前样本314个目标mode4定义可映射；另有56个同模式内部变体缺动作/sentinel动作，返回诊断而不制造动作。其他目标模式保留独立学习定义，待对应施法处理器。效果原63的完整分号向量均保留，后续项不能因首项为空而被忽略。

current reader `0x1411EC750` / RVA `0x011EC750` 是字段布局依据；当前伤害辅助 `0x1407B0240` / RVA `0x007B0240` 的实际 mulss 汇编用于复核原56攻击系数与原59 Formula系数。不能依靠丢失浮点输入的 Hex-Rays 伪代码改写运算。

timing取消 flags==0/kind2专用过滤，独立保留已映射的当前控制值、模型与资源资格。52333/52334动作2364/2365，在 g/b/l/s 四体型均命中300ms；51601均600ms；51801均四段100/300/500/700ms；51901的l体型500ms、其余600ms。逐段保留 Motion reaction selector 和首段/后段结果尾字段。51501/51502结果尾字段有当前抓包，其余定义的 Field56=0/首Field57=1及 Motion→reaction 仍明确为候选呈现，不作官服确认。

## 已验证：源核炮普通攻击完整会话

角色 class mask1048576、等级1，真实当前武器110196/type27，隔离测试背包显式放入该定义，不声称官服初始赠送该武器。

依赖装备模块独立实现：当前 C_Level 原4..9候选裸核心、捕获的 baseline 来源 metadata、主武器110196攻击136、装备效果76934/2043。基线仍标 LocalCandidate，不冒充完整官服职业成长。

实际 TCP/ZoneSession 测试完成：

1. 初始化/装备前攻击58、暴伤100，metadata明确候选。
2. 原生移动请求将炮从背包装到主武器；攻击194、暴伤105。
3. 普攻请求发布真实8301动作及原生普通结果；调度后真实怪物HP下降并发增量包。
4. 一次攻击仅一次耐久事务；最大100、当前99，命中分段不重复扣。
5. 重连 S4480 同步当前99/最大100，攻击194/暴伤105不累计，baseline仍在。

“5%”的当前资料原文是爆击伤害提高5%，不是普通伤害加成。V15 2043 decoder `0x8B5C45 → 0x8BB58E` / RVA `0x4B5C45 → 0x4BB58E` 发出 `AttrCriticalDamage p1 0 p2`；literal `0x11090E0` 为 ` 0`。`Init@0xACD770` / RVA `0x6CD770`、`Execute@0xACD190` / RVA `0x6CD190` 证明该实例 mode0 加5个百分点，已交装备属性负责人接入 DerivedField48。见其[消费者报告](../items/equipment-baseline-strengthening-consumption-20261010.md)。

## 已实现候选计算与条件；冰技能尚未接通

`CandidatePlayerSkillElementDamage` 接入完整的显式输入分支：按独立 float32 阶段计算武器匹配、自身技能属性 rate、按上限裁切的对目标属性 rate、目标受该技能属性 rate、两组定值，末次取整。匹配目标属性减伤单独取整“移除量”，再减去；不能合并为对剩余值取整。输入必须由装备/效果 owner提供，缺失输入不自动当0。

算法参考 V15 `CalculateMagicAttributeSkillDamage@0x985E60` / RVA `0x585E60`、`CalculateMagicAttributeDefenceReduce@0x986890` / RVA `0x586890`，完整调用、字段及伪代码见[属性伤害还原](../../research/v15/v15-attribute-damage-reconstruction.md)。候选计算已进入 SharedScene 的显式元素分支，但 Session 仍拒绝未经效果/目标属性 owner资格确认的元素通道。

本批再核 V15 2050 decoder `0x8BEDF4..0x8BEEF9`，冰分支 `0x8C2EFD..0x8C2F3E`：宏p4=3实际生成 `DamageAddAttrRate 4 0 3`。literal `0x1109AFE` 是 ` 0 `，不能把反编译常量254误当业务参数。`Init@0xAEBBD0`、`Execute@0xAEB230` 把第二rate写目标 received-element 槽，当前120675/120676原21=3及文本“受到冰雪属性伤害提高3%”与之对应；当前布局/ID仍从本版规范库取得。

7011不是新版本独有未知宏，也不自带主武器条件：V15 decoder `0x8B6958` 识别 `EffectNextRandID`，`Init@0xAF5450`保留p1..5子ID与p6时长；`Execute@0xAF4270..0xAF43CB` 经随机选择后按原caster/target构造EffectToLife，stack增量1。单候选也保留随机调用；不改成无条件静态引用。具体子条件独立处理。

3103、3104、3107现在有可复用 stack 谓词映射：目标要求存在、目标要求不存在、施法者要求存在。实际 decoder `0x8BE7F6` 及 `0x8B64BA` 分别发出末参数 `0 0` / `1 1`；`EnchantStack.Init@0xAFCCE0`零min/max归一1，`CanExecute@0xAFCA80`通过第二布尔选择 args.target/caster 并按第一布尔反转结果。单目标旧API不能误用施法者谓词；双 owner API只读取正确主体的完整状态。谓词映射不等于效果注册/once/rollback顺序已接入。

源核炮当前初始技能52333/52334仍需：120675→120676→120677等图的2050、7011、3103/3104/3107条件；冰箭120678的1082与2142；极冻120834/120702的添加、升级、冲突及1823移除；当前目标固有元素输入/武器匹配参数。不能跳过这些宏只造成裸伤害后标记技能完成。完整 raw 宏及下一步线索保存在本批原件，待继续实现效果调度与当前消息消费。

## 定向验证与交接

### 通用效果实例与周期调度基础（10日追加）

已新增 `ClientCombatEffectCatalog`、`CurrentCombatEffectDefinition`，从规范库按原始 client_id 读取全部四组宏、
原始参数、事件槽及63列来源。资料字符串参数（如 `E309421`）保留为原文，数值 command 为空；
不能转成零后执行，也不会因此丢弃整个定义。原42按原始1-based slot分离事件宏，51244第3槽7001不进入普通宏枚举。
当前 WORD/BYTE 字段按 reader 实际写入宽度截断，原值另在 RawFields 保留；优先级比较为将当前 BYTE 正扩展的候选策略。

单次只读资料核对：68061行中68060行可表示；86164原17的宏类型为 `10/2`，返回明确未映射输入诊断，
未制造某个数值宏。68060是静态定义读取数量，涵盖物品/怪物等效果，不是68060个技能或效果可执行。
`ReadAll` 用一次规范读取，避免每行单独查询数据库；不是新CSV/JSON运行来源。

`CandidateCombatEffectLifecycle` 已实现实例/施法者 incarnation、同ID按来源复用、叠增/叠减、上限、
等级拒绝、max-one升阶先移除再新建、互斥优先级、刷新来源、有限/永久时长覆盖、1823全来源移除。
刷新前 Condition 失败保留旧实例；进入 Reset 后 Start/Once 资格失败移除旧实例；新注册的互斥移除发生在新Start检查前。
未知状态不执行移除。达到叠层上限产生delta0刷新，仍需执行Once；普通正delta刷新还需Periodic资格，未把所有阶段展平成一组。
重复拒绝flag0x200、日界时间独立诊断；多来源数量达到10后的淘汰尚未接入，明确拒绝该边界而非无上限增加。
同ID多来源层数不同时，聚合谓词状态标未知，保留完整来源实例；不编造层数求和规则。

`CandidateCombatEffectClock` 接受独立已资格的instance周期（-1无周期或正周期），保存剩余预算和下一事件。
duration25/period10调度1.0、2.0、2.5秒，尾段仍先执行周期命令再移除；迟到后从实际now重新排期，不一次性补算漏掉的tick。
永久有周期仍调度，无周期永久不排事件。先分离到期实例再调用外部命令，刷新代际与一次性完成保护阻止旧回调移除新效果。
生命周期的单独 Expire 拒绝未结算周期效果，避免跳过最后命令。codec新增显式有限buff metadata输入，见[buff协议](../../snapshots/20261016/protocols/buffs.md)。

本次13336/13338均按规则握手并核对模块/完整哈希。补读原件位于
`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`；所有V15地址继续绑定上方样本。
关键调用链：`Add@B52290 → CheckSame@B51D20/Reset@B51930 或 Add(instance)@B4D290 → CalculerNextTime@B46B60 → OnExecuteCommands@B51160`。
`B51FBB`直接覆盖已有时长，包括永久转有限；`DurationRefresh@B4C540`保留永久属于另一个API，不能混用。
`B52754`移除互斥发生在`B52890`调用新建Start前；`AFDCB0 → RemoveAllEnchantIDs`确认1823按目标清除所有指定来源。
本轮重新取得完整相关MCP汇编，并以chunk结束标记核验无截断；旧8日完整控制流可复用[Enchant报告](../../research/v15/v15-enchant-runtime-reconstruction.md)。

2142新线索：decoder `8B7137 → 8BFB2B`生成 `AttrResistPlus p1 p2 p3 p4`，输出至stream+2C0；
`Init@ADA740`保留element1..6及三个signed short，`Execute@AD9E10`给目标效果块+0x1AC/+0x226/+0x232分别加值
（十进制428/550/562）。+0x1AC又由`985E60`读取为自身技能元素rate，因此不能仅凭命令名解释成减伤；
当前120679/120680的p1=4,p2=3须按真正受益主体接入。
Execute未按delta乘层，Rollback@ADA100却按旧实例层数撤销，通用移植应保存实际贡献再撤销，不能复制不对称减法造成漂移。
最终phase的stringstream回填、1082受益主体和该宏当前目标语义仍待补证，此线索尚未作为可执行效果接入。

本轮私有build `work/build/skill-effects-lifecycle/` 编译0警告/0错误；
`CombatEffectLifecycleTests`、`CurrentSkillEffectTests`、`CurrentFuryCatalogTests`、`BuffProtocolTests`定向PASS，
日志`work/tmp/skill-effects-lifecycle/build.log`及`verification.log`。没有运行全量check或全量服务端测试。

**这是可复用的效果实例和时钟基础，尚未接入SharedScene/ZoneSession通用效果执行。**
Start贡献台账、宏编译与子效果命令、周期/End执行、人物/怪物统一owner、native消息日志、持久化/断线策略及源核炮实机仍需完成。
药水、怒气现有owner状态尚未合并，不能把这个实例容器的KnownState直接代替全场景已知状态。
本轮未部署、未重启服务；此前普攻会话PASS也不能替代当前小兔子技能实测。

### 宏程序与效果命令执行（10日后续追加）

新增 `ClientCombatEffectProgramCatalog` 与 `CandidateCombatEffectRuntime`，使用上节规范定义编译条件、
Start属性贡献及Once子效果/移除命令。当前实现2050、2142、1082、7011、3103/3104/3107、1823；
事件槽或其他宏保留明确缺口。假条件可以在开始执行前抑制整个子效果，未知条件不能当成缺失；
没有因为某个后续宏未实现而误拒绝已知假条件的合法空分支。

新补齐的V15 phase证据：`DecodeEffectCommand@8B46C0`的共同结束点`8B4ED0`将r13从0循环到16，
按`0x160*r13`读取stringstream，并在`8B5665/8B5669`追加到输出vector[r13]。
由`LoadAllEffectData@8D19D0`分别把输出0/8/10h/18h送入Periodic/Once/Start/End vector。
因此stream+160h对应Once、+2C0h对应Start、+580h对应Condition，不再仅凭输出位置猜阶段。
本轮MCP原件`phase-loop-identity.json`、`phase-copy-body.json`有结束标记；实际模块/完整哈希见`phase-fill-identity.json`。
周期原0→实例-1的候选来源可复用旧`v15-fury-enchant-period-conflict-stack-source-assign.json`，
`8D2264..8D2276`默认FFFF、非0保留；有特定生成command flag时覆盖周期10，该未支持宏族不在本轮执行范围。

1082目标路由现已补证：`8C0587`读取p4；0在`8C2B29`生成EffectNextID，1在`8C2A94`生成EffectNextID2Other，
2是EffectAfterSpellCast，除此以外的非0模式落入同一个交换分支。p5开启时传字面等级0，p4不是该开关。
`AF4D10/AF4D1C → AF4D79`保留目标与施法者；`AF4A00/AF4A0C → AF4A69`交换二者：
新的target=旧caster、新caster=旧target，并非只改变受益方、仍保留原caster。
实际literal11090E0是` 0`，save参数0；传给子效果的delta1与forced-level选择可在调用前复核。
本段初版曾误称definition-level并要求独立resolver；后续完整追入Add/构造器后已修正为字面等级0，
不查询定义/角色等级，不再产生child-definition-level-unavailable。
实际数据流、当前266行使用范围与定向验证见[宏1082子效果等级修正](skill-next-effect-zero-level-20261010.md)。

执行器对每次操作先复制场景内相关owner状态，只有完整成功才发布转换；未知后续命令、
未知caster/target incarnation或未知条件不会留下parent、贡献或通知。
普通child等级/互斥/重复施加拒绝不扩成parent命令失败，符合NextID调用EffectToLife后不转发其返回值的实际汇编。
parent新建/Reset的Once运行期间从真实实例索引分离parent；子条件及1823不能误看到尚未注册的parent。
Start贡献随后写入实例台账，再注册parent和时钟。零delta刷新执行Once、保留已施加Start；
移除/到期按保存的实际贡献清理，避免2142按旧层数反减造成漂移。
2142多层负delta的非线性Start行为仍显式拒绝，未自行编造部分层消耗策略。
即时递归超过128次或子效果重新注册已分离的非多来源parent时返回诊断，不制造无限递归或破坏实例索引。

`CombatEffectRuntimeTests`用规范资料、合成已资格参与者验证：

1. 无52360被动时，120675给monster冰属性received rate+3；7011单候选也调用随机源；刷新不再加一次Start。
2. 明确已存在52360时，120676实际加另一个+3，并注册120834极冻标记；未声称初始化已赋予该被动。
3. 120678的1082 selector1产生target=player/caster=monster的120679，给player自身冰rate+3；
   被动已资格时120680再加3，target侧120681→120702→1823删除120834并保留升级标记。
4. 整图到期后双方实例与上述属性贡献清零；显式移除撤销正确owner贡献。
5. marker子owner故意返回未资格、或caster状态未知时，所有实例、贡献和转换都不提交。

私有`work/build/skill-effects-runtime/`编译0警告/0错误，日志`work/tmp/skill-effects-lifecycle/runtime-build.log`；
Lifecycle（内含新runtime检查）、CurrentSkillEffect、CurrentFuryCatalog、BuffProtocol四个受影响组定向PASS，
日志`runtime-verification.log`。新检查并入本模块已登记的`CombatEffectLifecycleTests.Run`，未修改公共Program入口。
本轮未运行全量检查或全量服务端测试。额外控制fixture验证Once不能读到未注册parent，以及2142实际加6不能在移除时反减9。

这是**已经实际执行当前宏图的独立效果核心**，并非当前ZoneSession已接通：
`qualifyDefinition`由场景adapter提供免疫/受伤最小率/基线等资格，测试使用明确普通fixture；
当前怪物固有元素、装备元素匹配、真实被动赋予、冻结/睡眠控制、source-key呈现、伤害输入组合、
持久化与协议发布仍需接入。ElementState只表示该owner台账的贡献，不冒充含装备/药水/Fury的完整元素属性。
未部署或重启，小兔子冰技能实机仍未验收。

### 整组效果提交与控制宏缺口（10日追加）

`CandidateCombatEffectRuntime.ApplyBatch`现在按原顺序、保留重复ID执行整组root及其子图。
一次未知后续root会撤销同组此前的实例、属性贡献和转换日志；失败结果不返回已暂存的成功outcome，
防止通知消费者误发成功。原生等级/互斥/禁止重复造成的普通拒绝单独写入outcome，
后续已资格root继续执行；batch执行成功不等于每个root均已生效。
该接口只负责效果状态，HP、技能资源、场景锁与协议提交仍由上层承担，不冒充跨SQLite事务。

`UpdateKnownExternal`按完整incarnation更新外部状态并复制字典，供场景接入药水、被动、Fury和装备owner。
部分输入保留`IsComplete=false`；角色ActorId重用或旧incarnation不能更新新owner。
运行时贡献和外部贡献发生同ID冲突仍标为未知，不猜测层数合并。
随机源在失败提案中的调用不会自动回退；需要重试的施法adapter仍须明确随机快照/重放策略。
失败batch中的暂存到期也不发布，场景独立tick继续负责到期清理。

本批补证均先检查MCP，并再次核对实际模块与完整哈希。
V15 ZoneServer SHA-256为`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
Impact game.bin SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
MCP原件在本节同批`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`；
`control-identity.json`绑定13338，`control-impact-identity.json`绑定13336，名称含Impact的结果属于当前客户端，
不能因归档目录相同而误记为V15证据。

**已确认（V15样本）**：对`DecodeEffectCommand@8B46C0`的比较分支逐条核对，2055走
`8B4A60→8B4E30→8B5260→8B5298→8B52A9`，按p1..6分别生成
StateNoMove、StateNoAttack、StateNoUseSkill Magic、StateNoUseBuff Buff、StateNoUseBuff DeBuff、StateNoUseItem。
各项在Start stream+2C0h；并非六个独立布尔状态直接写回。
Move和Attack均非0、且p3非0进入Magic分支时，`8C30B4`判断计数2，`8C30CF`给候选定义加0x200禁止重复位，
还在Start插入AntiStunID子效果（100概率、120 duration）；其后StateNoDodge在该样本Execute@B35140
仅返回true，Rollback@B35150为空。不能把这个空实现解释成当前Impact已完成禁止闪避。
NoMove@B35970还清移动并发原生通知，NoUseSkill有Magic/Kungfu两种独立计数，
Rollback@B369D0按旧层数撤销。真正控制提交必须同时处理动作中断和计数，不能只注册marker。
证据为`control-dispatch-paths.json`、`control-phase-text.json`、`control-state-asm.json`、
`control-counter-body-1/2/5/7.json`；保留反编译失败原件，相关汇编有结束标记。

**已确认（V15样本差异）**：当前120683的2164宏，在此V15解码树走
`8B5075→8B54B0→8B54E8→8B54F9→8B4ED0`，没有生成command。
所以不能因为p1=4或资料文本就将其当作V15的CEC_Sleep。
单独Sleep@B2AD10确实执行LifeEntityDo(3)、AddStateEnchant(3)并SpellBreak，
但本批没有证实当前2164与该函数的映射。
当前13336已核对样本并查相关字符串，未获得2164服务端语义；该宏及2055完整控制链继续显式缺口。
后续须依据当前资料与状态消费者完成映射，不能静默忽略2164后宣布冰冻技能已接通。

私有build仍为`work/build/skill-effects-runtime/`，0警告/0错误；
四个受影响组定向PASS，最终结果`work/tmp/skill-effects-lifecycle/runtime-batch-final-verification.log`。
新增用例覆盖整组回滚、重复root、普通拒绝不短路、到期提案回滚及独立tick、外部被动更新/复制、
未知状态和旧incarnation隔离；仍由已登记Lifecycle入口调用。没有全量检查、部署、重启或实机验收。

### 命中时的效果属性消费与元素暴击（10日追加）

`CandidatePlayerSkillElementModifiers`新增必填的元素暴击率、元素暴伤输入，
`CandidatePlayerTargetSkillDamage`实际消费：只在spell element1..6时加入对应暴击率，再对阈值取整并夹到0..10000；
元素暴伤在cap-before-floor之前加入基础倍率。physical element0跳过这两项，未把其它元素的贡献混进来。
非有限元素输入现在在首次随机抽取之前拒绝，避免执行一半才发现NaN或来源缺失。

**已确认（V15样本）**：本批13338再次check并核对ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
`CalculateMagicCriticalRate@984FA0`在`9851B5/9851BB`读取source效果块+0x226的signed word，
按spell.Attribute-1选择，随后`985120..98513E`对100倍阈值取整和夹限。
`CalculateMagicCriticalDamage@982970`在`982CB1/982CC9/982CCF`读取+0x232，float加算后截为int，
再进入`982A76..982A91`的上限/下限分支。倍率不是在300上限之后再追加。
原件同目录`element-critical-identity.json`、`element-critical-rate.json`（142行完整，无截断）、
`element-critical-damage-windows.json`（有结束标记）。本次反编译damage失败原件保留；相关分支用MCP汇编确认，
不改变IDB。当前宏/ID/参数仍从规范C_Enchant读取，未把旧数组布局当成Impact数据结构。

`CandidateCombatEffectElementComposition`将已资格baseline与真实贡献台账合成输入。
source自身技能rate和暴击按spell element选择，对目标属性rate按独立target element选择，
received rate取真实target owner；合并保留native signed-word的溢出语义。
必须显式确认received最小值/钳制分支可按加算处理，不确认时拒绝，不能把未映射最小率默认为0。
baseline仍负责装备/药水/Fury/其它非本runtime来源及匹配武器/目标参数，台账没有取代完整属性来源。

`ScenePlayerTargetSkillProfile.Elements`接入实际SharedScene首次命中流程：
attack effects和首次武器资源处理之后，按真实目标incarnation、当前source cache、场景时间分别读取每个victim。
所有目标的输入先收集、资格确认，之后才计算随机伤害和HP；任一后续元素owner未知会取消该未结算动作，
不留下部分范围HP或随机抽取。provider受场景事务保护，只能读取其已传入上下文/独立owner，不能重入移动等修改。
每个targetPlan保存自己的已解析Damage输入；后续多段仍分配首次算出的总量和余数，不重复读取或重新计算。
**这不是资源回滚事务**：已发start、施法消耗和命中资源可能先于后来的元素资格失败提交；
上层cast资格/持久化adapter仍须完成前置资格，不能据此称失败技能无消耗。

新增定向用例实际经过SharedScene：

1. 合成伤害/时序fixture在cast开始后施加规范120675与120678图，首次impact实际消费source冰rate+3及target received+3，
   总106分为53/53；移除后后续cut仍使用已解析总量。该fixture不是小兔子真实职业/主武器验收。
2. 两个范围victim分别received0/100，HP分别扣100/200，不共用第一目标输入。
3. 第二victim输入未知时，两个HP均不扣，随机源调用0次；正常两目标仅调用各自hit/critical共4次。
4. 暴击率20的严格边界2000、负率夹限、元素暴伤在300前加算、倍率99以下补100、physical跳过元素暴击、
   source/target元素选择、signed-word溢出、未知received最小率以及NaN前置拒绝。

私有`work/build/skill-effects-runtime/`编译0警告/0错误，受影响的Lifecycle、CurrentSkillEffect、CurrentFuryCatalog、
BuffProtocol、CandidatePlayerTargetSkillDamage、SharedScenePlayerTargetSkill六组定向均PASS；
最终日志`work/tmp/skill-effects-lifecycle/element-impact-final-verification.log`。
没有全量check、全量服务端测试、运行库变更、部署或服务重启。
当前ZoneSession仍未提供完整元素baseline/效果owner及当前通知，不能删除其资格拒绝并宣称实机源核炮技能已完成。
下一步仍需当前怪物元素/武器匹配参数映射、真正施法效果的时序提交、native消息及场景owner生命周期接入。

### 当前怪物属性来源及覆盖选择（10日追加）

**已确认（Impact .58）**：13336重新check并核对game.bin完整SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
`14120FF5B/14120FF65`将C_Biology原始第27列读入WORD+0x124；完整有结束标记的局部汇编
`biology-element-current-field27.json`独立确认位置。全parser导出1001行仅返回前500行，不能当作完整函数。
getter `14045DB40`（22行完整）按actor+0x350的WORD读取覆盖值；不等于FFFF直接返回。
等于FFFF时，actor+0x3A8非空读取另一模板+0x1CC；否则actor+0x3A0非空读取普通模板+0x124。
初始化窗口`14045E7F9..14045E8A4`在没有两类模板时明确取0，并将选中的WORD作为第五实参发送property8。
更新路径`140460E11..140460E61`再次调用同一getter，发送相同property8。

消费链为 `14047B4D0 case8→1403FAB50`，视觉选择器`1403FB112..1403FB19F`
只对0..6设置图标UV。这证实当前属性码来源和覆盖顺序；尚未独立证明各数字的元素名称、另一模板的资源表，
也未证明该视觉属性等同于伤害公式的所有目标属性通道。静态地址`14173EFA0`在IDB中为未初始化数据，
本批读取结果不是可用纹理名称证据。不得把反编译`1407B7490`的工具提示内容误记为战斗算法。
原件在`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`的
`biology-element-current-{getter,ctor-window,getter-call,property-consumer,visual-selector,visual-source}.json`；
其中current前缀均为13336 Impact查询，不是V15查询。

**实现与资格边界**：新增`ClientBiologyAttributeCatalog`复用哈希核对的ClientResourceCatalog和规范C_Biology，
按client_id查询并提供单次ReadAll；保留原始client_key、source_row、V.11、文本SHA与resource_hash。
解析第27列WORD，区分空值与显式0；非法数字/溢出/重复ID不填零。
读取到65535仍保留原始WORD，但不算已支持0..6属性。
`CurrentBiologyAttributeSelection`实际实现上述覆盖优先级；上层必须提供覆盖与模板存在性的已知状态。
高优先级未知时返回缺口，不能借普通模板；选中的高优先级已知时，不要求无关低优先级分支已知。
FFFF只作为actor覆盖哨兵，不适用于模板属性码。该接口尚未代替完整场景owner或ZoneSession元素baseline。

**已确认（当前资料差异）**：规范C_Parameter V.1/3列/976行，文本SHA-256
`d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`，
本批先查source_tables、source_layouts、field_dictionary，再查询client_id100..111，均不存在。
440存在且原始值300，但当前语义仍需消费者映射；不能据旧版本给100..111填值或直接声明440已映射。
原件`work/tmp/skill-effects-lifecycle/element-current-source-probe.jsonl`。
当前C_Biology文本SHA-256
`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`，
resource_hash `ff79b814adfad478`；分布包含少量非法字段，不能将资料读取数量当作全技能支持数量。

**已确认（V15样本，独立候选通道）**：13338核对ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
GetAttrType@93F1C0按实例DWORD+0x870（-1哨兵）及运行模板+0x180的signed WORD选择。
985E60的针对目标属性另读target+0x688→object+0x310→linked definition+0xC0；
986890的同元素减伤则调用GetAttrType，不能把两路都强制改成C_Biology第27列。
另外BD1A80为GameData::CBiologyQuery::Deserialize，其+0x180是另一数据结构的token容器，
与运行模板WORD+0x180同偏移不构成字段映射证据。
原件`biology-element-v15-{identity,getter,layout-windows,equipment-getters}.json`。
后续接入需分别映射目标装备通道、固有/覆盖属性与匹配参数，保留未知诊断。

私有编译`work/build/skill-effects-runtime/`及六组定向验证通过，新增CurrentBiologyAttribute用例经已登记
CurrentSkillEffect入口执行：覆盖优先级、未知状态隔离、FFFF哨兵作用域、0..6范围、重复客户端ID、
非法WORD、原始来源、错误版本/样本哈希及只读数据库不变性。
初次日志`work/tmp/skill-effects-lifecycle/biology-attribute-verification.log`；最终日志
`work/tmp/skill-effects-lifecycle/biology-attribute-final-verification.log`同时记录规范库单次ReadAll：
27006行、26993条可读且码值0..6、13条非法输入；0..6分别为21297/865/918/495/790/509/2119条。
统计仅针对该列的资料资格，不代表完整怪物战斗或技能已支持。
本批没有全量检查、运行库变更、重启或实机验收，ZoneSession未取消元素资格拒绝。

### 命中键上的伤害后效果提交（10日追加）

**已确认（V15样本）**：本批再次执行13338 `ida:check`并在调用查询内核对ZoneServer名称和完整SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
`OnHitLife@AA2350`在`AA2389`保存RCX传入的hitkey bool，在`AA2365`单独保存R8的first bool。
`AA2565`先调用OnHitLfeDamage；`AA256A..AA2574`才检查hitkey；为true时`AA25C7`调用OnHitLfeEffect。
因此首次武器资源/攻击触发和技能效果键不能合并，效果不是普遍在第一段伤害之前施加。
本批主函数反编译失败在AA2E70，原件保留；以上为带结束标记的实际汇编与调用者查询。

`CEventSpellBlastingCut::Execute@D0DF90`本次完整109行反编译与局部汇编确认，精确效果键是
`hit`、`hit_l`、`hit_r`、`fhit`四种。`D0DFB7`使用字符串`_fhit`的+2地址，实际为hit；
`D0E1EA`使用+1地址，实际为fhit。`_fhit`或`_hitN`本身不满足这个精确条件，
但包含hit仍参与已有伤害队列调度。不能仅看反编译refs中的字符串起点推断实际比较值。
本实现只消费有完整当前Motion键的已支持路径；未将原生空键列表/特殊即时分支硬补成一段。

`OnHitLfeEffect@A9A5A0`完整50条汇编确认：先CanCastTarget@A9A603，
结果位与0x201非零后才进入clone@A99B00。clone完整103条汇编还确认模板/目标免疫门槛、
随机百分数严格比较、技能kind2的目标状态位门槛、SpellDuration@982110及save_effect=true，
再调用EffectToLife@45FA60。该函数完整294行包含NoBuff/NoDeBuff、浮空、变身等入口资格；
duration=-1有直接执行命令的独立分支，不能当作普通永久buff。
SpellDuration本次反编译失败原件保留，完整持续时长公式和当前字段适配仍待补。

原件在`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`：
`skill-effect-onhit-{call-trace,phase-windows,helper-asm1,clone-asm1,callers}.json`、
`skill-effect-first-hit-phase.json`、`skill-effect-exact-hit-{event,names-asm}.json`、
`skill-effect-native-admission.json`及各反编译失败原件。以上均为13338 V15；
当前ID、87列Spell、Motion、63列Enchant仍从哈希核对的Impact规范库读取。

**实现**：`ClientPlayerSkillTimingCatalog`现在为每个当前hit-like键保留独立EffectKeys掩码，
由`CandidatePlayerSkillEffectTiming`执行上述四个精确比较；技能预定时复制掩码，调用方之后修改数组不会改变待执行动作。
`ScenePlayerTargetSkillProfile.Effects`作为显式效果adapter，在相应cut上收到所有仍有效、非miss目标的
incarnation、已解析plan、场景时间、HP before及预计HP after。缺失掩码或adapter provenance在资源提交前拒绝。
miss不调用adapter；原生死亡/免疫/概率/等级/持续时长资格由adapter负责，未知不能用空图代替。
预定时也复制完整根ID向量；提交前按每个真实context核对根ID顺序/重复项、caster lease token、target incarnation和stack1。
零ID作为无引用哨兵跳过。adapter不能注入其它技能的根效果或在根层擅自交换参与者；子图1082的已映射交换仍由runtime执行。

`CandidateCombatEffectRuntime.PrepareBatch`先在分离的完整效果图上执行条件、child图、随机和时钟推进，
不发布任何owner。返回的`CandidateEffectBatchProposal`绑定runtime revision，
外部快照、owner重建、tick或其它成功mutation都会使旧proposal失效。
TryCommit在确认仍有效后执行场景的HP提交，然后发布捕获的效果图；提交不再抽取随机、不再调用命令。
proposal一次使用，HP回调执行期间禁止runtime写入重入；回调失败时不发布效果，proposal也不能重放。
这要求scene串行owner与回调在修改HP前完成验证，不提供任意回调的HP回滚，也不是SQLite资源事务。
失败提案可能已消耗效果RNG，后续重试/预资格仍需要随机策略；不能声称未知技能已经无消耗失败。

SharedScene在一个cut上预备所有范围目标的图；任一后续root未知，整段HP和效果都不发布。
此前已完成的辅助段、施法资源和首击资源不回滚。正常提交时先更新该cut全部HP，再发布effects，
只同步本次真实transition影响的、incarnation匹配的owner KnownEnchants，
不会拿整份runtime影子覆盖无关场景owner。SkillEvent保存一次完整batch回执，范围多目标不重复附加回执。
该回执目前是内部journal；ZoneScene transport尚未消费它为通用效果通知。

**范围顺序仍有边界**：当前planner先解析各目标的总伤害，而原生NotifyHitToOthers逐目标交错执行
伤害计算、HP及效果。若前一目标的效果改变施法者、影响后一目标，或伤害/效果共享随机序列，
不能直接使用本批的batch路径。范围profile必须显式提供AreaBatchQualified；生产adapter尚未提供该资格。
本批范围fixture仅以目标自身120675、独立已捕获伤害和固定随机源验证图提交；它不证明通用范围效果顺序等价。
后续仍需实现逐目标的分离状态执行与随机顺序，不能以这个资格字段替代完整实现。

新增验证实际走SharedScene及规范120675图：辅助段只扣HP，第二个精确键收到950→900输入，
随后注册效果并同步目标已知状态；掩码外部修改隔离；miss不施效；未知第二个范围效果使两个目标该段HP不变，
且第一个目标的效果不泄漏。runtime还验证提交不重复RNG、过期清理不提前发布、外部状态/旧incarnation使提案失效、
HP回调失败不发布效果、一次性回执及重入保护；当前横扫四体型掩码为false/false/true。
另验证未资格范围顺序在资源提交前拒绝，以及预定后改根向量、错根ID、错根参与者均不会扣该段HP或施加效果。
新`ReadPlayerTargetSkillFaults`保留有界的序号/施法/技能/source lease/目标/原因诊断；效果或元素资格失败会写
`local targeted skill aborted`日志。未知第二范围目标保留准确的资格原因，正常执行不产生假故障。
此诊断只覆盖本批效果/元素提交路径，并非所有既有取消原因已登记，也不是客户端施法结束通知。
这些场景使用合成伤害/时序资格与真实效果图，不是小兔子完整职业/装备/学习资格或实机验收。

私有`work/build/skill-effects-runtime/`编译0警告/0错误；Lifecycle（含Runtime）、CurrentSkillEffect、
CurrentFuryCatalog、BuffProtocol、CandidatePlayerTargetSkillDamage、SharedScenePlayerTargetSkill六组定向PASS。
最终日志`work/tmp/skill-effects-lifecycle/effect-phase-diagnostic-final-verification.log`。
没有全量check、运行库变更、部署或重启。
**待接入**：ZoneSession仍未提供完整root概率/持续时长/等级/免疫、baseline及owner adapter，
不会因加入该接口而跳过已有拒绝。还需场景tick/实体移除与外部生产者同步、当前通知、保存/重入和完整控制宏。
当前effect回执与原生save_effect=true的持久化不是同一回事，不能把本批当作全部技能已完成。

### 范围技能逐目标效果与随机顺序（10日追加）

**已确认（V15样本）**：13338再次通过`ida:check`，查询内核对ZoneServer与完整SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
`NotifyHitToOthers@AB9BC0`先在目标容器中寻找`this+40`的主目标；
`AB9E91`对主目标调用OnHitLife，再经`AB9EBF/AB9EC6`回到其他目标循环。
循环`AB9D16`跳过主目标，`AB9D49`对其余目标分别调用OnHitLife。
first为true时，主目标`AB9F73`、其他目标`AB9DA3`先调用OnTriggerBefore再返回各自OnHitLife入口，
没有改成预先计算所有目标伤害。此前AA2350链已经确认每个OnHitLife先伤害、后精确hitkey效果。
原件为`ordered-area-native-{primary-calls,branches,first}.json`，均在上述V15导出目录，
带输入断言与结束标记；primary-calls为函数237条中的前95条及全部OnHit调用清单，后两份补充指定分支窗口。
这不是Impact协议或当前对象布局证据。其他目标在V15指针容器中的排列未映射；
本地仍采用主目标优先、其他actor ID稳定顺序，只能作为明确记录的候选。

**实现**：`CandidateCombatEffectRuntime.BeginExecution`创建一次事件的分离状态，
支持逐步ApplyBatch、读取已暂存KnownState/元素贡献、与伤害共用Next随机源，最后Seal为revision绑定提案。
一次事件只推进一次效果时钟，后一个目标可读到前一个目标触发的源/目标效果。
任何未知根/子图、抛错的枚举或命令adapter都会使整个执行不可提交；外部owner更新使提案过期。
Seal之后禁止继续读取/写入执行状态，命令及随机执行期间禁止写入重入或提前Seal，
避免提案捕获一个之后还会变化的图。提交沿用先HP回调后发布效果、一次使用及提交期间禁止runtime写入的契约。

`ScenePlayerTargetSkillProfile.OrderedEffects`与`SharedScenePlayerOrderedEffects`提供独立的逐目标路径。
它固定目标集合与incarnation，在各目标首次实际cut前解析完整显式伤害/元素输入，
立即抽取该目标伤害随机，再执行该cut精确命中键上的根向量和子图，随后处理下一目标。
伤害和效果使用同一个runtime随机流，不借用旧planner的独立combatRandom。
每个目标的总伤害仅计算一次、分段余数留到最后一段；后续cut不因buff移除而重算或重新抽随机。
每步仍核对原始根ID顺序、重复、角色/目标incarnation及stack1，最终一次提交该cut全部HP与暂存效果，
同步实际transition owner并只附加一份完整效果回执。后续目标失败不发布前面目标的当前cut或暂存计划。
原来的批量Effects路径仍需AreaBatchQualified；新OrderedEffects路径无需该标志，
但必须提供完整staged adapter、provenance和当前键掩码，不能与静态元素/旧效果adapter混用。

**定向验证**：使用规范120678→1082交换→120679/2142真实图及显式合成低等级伤害/范围资格。
选择actor ID较大的主目标，验证它先受100总伤害并给施法者增加冰自伤害率3，
下一目标读取暂存贡献而承受103；两段依次为50/50和51/52。
随机bound依次为`10000,10000,100,100,1`再重复下一目标，旧scene随机源被设为抛错且未调用。
首段后移除施法者buff，次段仍沿用捕获总量且没有新伤害随机。
未知第二目标伤害、未知效果资格、错根、运行期间外部owner更新均不扣当前cut HP、不发布任何效果/回执，
保留一条故障诊断；两个效果adapter同时提供时在资源提交前拒绝。
runtime另外验证暂存图只对execution可见、共享随机顺序、未知后根整图失败、过期提案、
抛错枚举及命令中提前Seal的重入拒绝。六组定向验证日志为
`work/tmp/skill-effects-lifecycle/ordered-effects-final-verification.log`；私有build编译0警告/0错误。

**仍待验证/接入**：这只补齐已映射元素/条件/子图宏的逐目标贡献和随机顺序。
native OnTriggerBefore/After、HP变化命令、任意事件回调需要完整虚拟HP/属性状态和对应控制器，
不能因有逐目标执行器就宣称已接入。当前ResolveApplications收到虚拟HP after，但实时scene HP在最终提交前不变。
通用源状态/受击控制、native根概率/持续时长/等级/免疫、正式ZoneSession注册与时钟/移除、
当前客户端通知、SQLite保存/重入仍未完成；即时图预算128也不能当作任意数量范围目标已支持。
失败可能已消耗随机及已提交施法/首击资源，旧cut不回滚。
本批没有全量check、运行库写入、重启或部署，仍不是小兔子实机验收或全部技能完成公告。

### 根效果概率、持续时间与当前列映射（10日追加）

**已确认（当前Impact .58）**：13336通过`ida:check`，每个新查询内核对game.bin及完整SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
规范库C_Spell来源`4de60e7808a82c91`、87列、18135行，SHA仍为
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；
本批先查field_dictionary，原64/65均仍unverified，因此补读同版本parser/消费者。
`1411EC750`在原63分号向量`+536`之后，`1411EE364..1411EE36E`将原64交给`1411E55C0`写BYTE+560，
`1411EE373..1411EE37D`将原65交给`1411E5680`写DWORD+564。原66随后进入另一个+568向量。
不能把原64按word或DWORD解释，也不能丢弃原65的负值位模式。
当前`14079EDF0` tooltip替换token49的分支`1407A0504..1407A0543`，
读取`+564`并乘`xmm6=0.1f`后以`%.1f`显示；常量于`14079FD65`加载自`14144AD64`。
规范T_Spell_cn的52333效果说明使用`#49#`秒，与当前52333原65=50对应5秒。
这确认正值持续时间的十分之一秒单位；当前永久/直接命令的运行语义仍按V15候选，不能由tooltip证明。
当前概率的运行signed比较仍未取得Impact消费者，保留为V15候选；本批确认的是BYTE字段布局和实际值。
52333原64/65=100/50，52334=100/1，52335=100/50。
当前18135行原64实际为0..100或空，原65包括1888行-2；不是用旧表给当前数据补值。

当前原件在`work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`：
`spell-root-{fields,window,consumers}.json`及`spell-duration-{tooltip,unit}.json`。
完整parser反编译为1706行，fields输出是赋值窗口清单，window是指定范围；均带结束标记，未改IDB。
`spell-root-consumers`中1407AF150的+560 DWORD属于另一对象，**未**当作本Spell BYTE概率消费者证据。

**已确认（V15样本）**：13338再次通过检查并核对ZoneServer完整SHA
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
`SpellDuration@982110`完整84条汇编：从spell+0xC4读取base DWORD；caster是player类型7时，
在caster+0x1160的技能ID map中查到则先加该技能DWORD时长修正；随后所有路径调用
GetSpellGroupData(type3, spell+0x136)并再加技能组时长修正。
`9821F9`与`982150`都是32位寄存器加法，无clamp、无-2例外，结果为返回EAX。
map缺项在此样本是加0，但生产owner未登记/不完整不能猜作缺项。
`AA23A3`先把spell+0xC0的BYTE有符号扩展到short；AA2350本批全部arg_88引用未看到另一个赋值。
`A9A5A0`完整50条检查CanCastTarget及result&0x201后进入clone；
`A99B00`完整103条先检查模板/免疫，才Random%100，效果率必须严格大于roll；
通过概率后再检查kind2的player目标状态位，再设置参与者和master level/stack1，调用SpellDuration及EffectToLife。
native level来自this+18指向记录的首WORD，而非角色等级或固定1；
后续已追清该指针为本次选中的SSpellReference，见[选定公式引用](skill-root-selected-reference-20261010.md)。
原件`root-duration-trace.json`、`root-rate-callers.json`、`root-rate-formula-locator.json`在本批V15导出目录。

**实现**：ClientTargetedSkillCatalog从规范库原64/65提供`CurrentSpellRootEffectFields`，
保留原byte/DWORD与当前来源provenance，不另建定义数据副本。
`CandidateSpellRootDuration.Resolve`要求显式完整的per-spell/group修正，空/未知不默认0，
按候选native顺序进行unchecked int加法；保留-2及32位溢出位模式。
`CandidatePlayerSpellEffectRoots.Create`按原根向量顺序和重复项建立不可修改根列表，跳过零引用，
要求非零已资格等级参数及每个根完整eligibility；本批尚未证明其来源。
后续CreateRegistered已依据完整SSpellReference构造链消费当前已资格FormulaKey，不使用角色等级或未注册预览。
admission包含明确的before-roll与after-roll资格和有符号概率，provenance缺失拒绝。
根保留当前base时长及捕获的可空modifier输入；时长公式在概率和后置资格通过后才求值，
未知modifier只在真正施加效果时形成gap，已拒绝效果不因尚未消费的时长owner取消伤害。
当前这些资格仍由adapter供应，未把旧位号复制成当前资格实现。

runtime的批量/逐目标路径都调用ApplyRoot：前置拒绝不抽随机，概率为0仍抽一次100，
边界相等不施效；概率通过后的拒绝已消耗该随机但不执行子图。
原生的正常拒绝保留根outcome并允许伤害继续提交，不作为未知图错误。
只有根附带此概率门槛；1082/7011子图保留自身随机和条件，不继承或重复抽取父技能概率。
该批验证时duration=-1尚返回gap；后续已补独立直接命令分支，见下节，不将其当作永久buff。
SharedScene核对根ID/参与者之外，对带当前RootEffects的定义还核对概率与admission存在性，
以及base时长相等和modifier输入存在；旧adapter不能省略或改写当前根概率/基础时长。
duration调整与其他资格仍需真实完整owner，不由这个检查替代。

**定向验证**：规范52333根50+2+3=55、重复根与零哨兵、masterLevel7和stack1保留；
unknown duration/eligibility明确失败；-2不丢失，int溢出与byte200→sbyte-56按候选位模式保留。
runtime验证概率50遇roll50拒绝、roll49施效，前置拒绝0次随机、后置拒绝1次随机、0/负概率仍抽一次100，
成功后才触发子图随机，并用实际到期5500ms检查调整持续时间；duration=-1不发布实例。
SharedScene范围fixture改为消费规范52334的根字段和根构造器，在每个目标伤害之后增加一次根概率随机，
仍验证主目标100/次目标103；零概率时两个目标各100，伤害照常两段提交，子图随机和buff均不存在且不记假故障。
adapter篡改第二目标概率/基础时长时整cut不扣HP/不施效。
另验证概率0可正常拒绝一个duration owner未知的效果，概率100真正施加时则报准确时长gap。
六组定向PASS，最终日志`work/tmp/skill-effects-lifecycle/root-effects-admission-final.log`，
私有build 0警告/0错误；没有全量check、重启、部署或真实账号库写入。

**待接入**：概率signed规则/特殊时长继续标V15候选；技能/组时长修正的宏生产者、完整免疫/状态资格、
全部master等级来源、正式ZoneSession注册/时钟、通知、保存仍未完成；直接命令后续进展见下节。
field_dictionary两列的当前布局/单位证据已发资料库负责人窄更新请求；其确认64保持语义unverified、
65只确认正值tooltip单位，并自行向总负责人协调备份/写窗口。该窄更新尚未由本模块验成已完成；
概率语义不升级为Impact已确认。
本批不会因加入RootEffects就解除正式入口原有拒绝，也不宣称全部技能或小兔子已实机通过。

### 直接命令与非正有限时长（10日后续追加）

**当前资料**：只读规范库C_Spell原65没有值-1的根行；C_Enchant的1082第3参数有81处-3，
不能把“根没有-1”误当作子图不需要负时长处理。当前122667的两个普通1082槽分别指向122668、122669，
概率100、时长-3；子效果各有3103条件及尚未支持的其他命令。ID、参数、槽位、来源继续来自
Impact .58的C_Enchant V.3/63列/SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
没有增建定义表或硬编码该技能；81是参数出现次数，不是81个技能验收。

**V15已确认 / Impact候选**：本轮按13338检查并核对ZoneServer输入SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
所有下列地址只属于该V15样本，不能当作Impact运行地址或结构布局证据。

- `FactoryEffectToLife@45FA60`的duration=-1分支在`45FD30..45FDC0`只对Start列表执行CanExecute，
  不执行Start。随后分别对Periodic与Once做整组预检查并逐命令CanExecute/Execute。
  不进入AddEnchant/冲突/重复注册/时钟，不执行End/Rollback；命令成功后仍返回空实例指针。
  因此空返回不能被翻译成“整个直接命令图失败”。Periodic执行失败可继续Once；当前已支持宏族没有Periodic命令，
  未实现Periodic族仍是普通宏gap，没有因直接模式忽略它们。
- `DamageAddAttrRate.CanExecute@AEA500`与`AttrResistPlus.CanExecute@AD9CC0`只要求arg类型0及目标非空；
  本模块的已注册精确参与者满足这一已映射检查。条件宏仍读取正确target/caster的完整状态，未知不默认无buff。
- `EffectNextID.Init@AF43D0`保存原始int时长；`Execute@AF4C50`的`AF4D39`与交换执行
  `AF4940`的`AF4A29`把命令+20的时长原样交给FactoryEffectToLife；随机子效果`AF4270`同样不归一时长。
  这些函数没有把-3或0改成定义时长或永久的分支。
- `CEnchantMgr.Add@B52290`在`B5278C`调用`ConvertDurTime@B4AAB0`；后者仅处理日界flags
  0x400/0x2000000，无这些flags时原值返回。本模块日界仍需独立calendar owner，不以这次研究解除gap。
- `CEnchant.Ctor@B49DF0`保存原始Duration；`CalculerNextTime@B46B60`仅把-2视为永久。
  period=-1时其他时长产生now+duration×0.1秒；有周期且duration<period时同样排到该时刻并把剩余预算置0。
  -3因此是已在过去的有限截止时刻，不是另一种永久或默认值；零时长排到当前时刻。
  已有完整`OnExecuteCommands@B51160`汇编亦核对：无周期在`B5130A→B51460`进入终结移除，
  周期执行后剩余budget为0在`B51352→B513D8`终结移除，没有把其他负时长转为永久。

原始MCP输出及job保留在`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`：
`direct-effect-native.json`、`direct-command-qualification.json`、`child-duration-native-{locator,execute,asm}.json`、
`special-duration-{state,resolver-locator,constructor}.json`、`convert-duration-native.json`。
时钟终结对照复用同目录`dispatch-0xB51160-*.json`完整225条/分块结束标记。
NextID执行反编译返回None的原件保留，另有完整172/172/85条汇编及结束标记，未把None当成反编译成功。

**实现**：宏编译器保留全部可表示int时长，由runtime路由-1直接执行、-2永久及其他有限时长。
直接分支先检查条件/普通命令gap，再执行Once子图；不建立父实例，不加Start台账，不改已有同ID的
等级、身份或截止时刻，也不发生父效果冲突移除。子图的普通注册/移除仍产生真实转换。
单独事件宏gap与普通gap分开保存，直接执行不注册事件；普通注册仍拒绝未知事件消费者。
完整免疫/NoBuff/变身等资格继续由显式qualifyDefinition owner提供，不能用这里的命令CanExecute代替。

Clock接受零及-3等有限值，但明确拒绝-1直接命令注册。单独Lifecycle.Apply仍拒绝未结算旧到期实例；
runtime仅在先Advance一次后的内部执行入口允许同一图新增的已到期实例保持可见，直到下一次时钟分派。
没有在第二个根前自行擦除第一个短时效果或跳过属性撤销。整个图仍在fork中运行，未知后续命令撤销本图，
准备和HP回调阶段不提前发布效果；该调度顺序是V15参考下的候选策略，尚待Impact实机比较。

**定向验证**：直接120678只留下交换主体的120679子buff（master level7/stack1/自身冰3），
父不注册；对已有等级7的120679以等级1直接执行不触发刷新或重复Start加值；直接120702移除120834而不自注册。
规范事件单槽10044直接执行不建立事件，普通注册仍返回event gap；未知普通宏120683仍拒绝。
规范122667的两个-3子引用完整编译，明确known-empty条件抑制未实现子命令；这只验已知空分支，不算子命令已实现。
未知条件及后续未知直接图均不发布前面子状态。分别用-3和0验证同图两个有限根保持可见，
下一次Advance准确清理两项并把received冰贡献3撤回0；clock验证有/无周期的-3产生单次final事件。

私有build 0警告/0错误；六组定向PASS（效果生命周期/执行器、当前效果谓词/生物属性、Fury资料、buff协议、
候选玩家伤害、SharedScene目标技能）。日志`work/tmp/skill-effects-lifecycle/direct-duration-{build,focused}.log`。
没有全量检查、部署、重启或真实账号写入。正式Session入口、完整宏/Periodic/End、控制计数、
实际资格与master等级来源、通知/保存以及小兔子实机仍待完成，不宣称全部技能已修复。

### 2055控制计数、玩家战斗消费与独立到期推进（10日后续追加）

**当前映射**：沿用哈希已核对的.58规范C_Enchant读取、普通/事件槽及四组原始数值宏，
不改变当前ID或另建定义来源。规范43713/43719只有2055的NoAttack/NoMagic两个开关；
47285只有NoBuff/NoDebuff；11237为NoMove/NoMagic，p2为空；10017为NoItem。
这些ID是定向样本，不作为按ID分支的实现。编译器按六个非零参数生成业务控制命令，不按参数值或stack delta乘计数。
2055的当前参数消费按V15候选；实际CanExecute和特殊actor类别由显式资格adapter提供，不复制旧对象偏移。

**V15已确认 / Impact候选**：本轮先检查13338，再核对ZoneServer完整SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
`NoAttack.CanExecute@B31C20`、`NoItem.CanExecute@B35E00`、`NoUseSkill.CanExecute@B366B0`均要求arg0、
非空目标且样本目标+258的死亡位未设置；`NoUseBuff.CanExecute@B366F0`还区分native类别7与+259的0x20位。
`NoUseBuff.Init@B37070`区分Buff/DeBuff，`Execute@B368F0`分别加独立WORD计数。
`NoAttack.Execute@B31DA0`、`NoItem.Execute@B35F80`各加1并通知，没有在这个Start里直接中断已有普攻。
`NoUseSkill.Execute@B36BE0`对Magic/Kungfu分别加1，分别用spell flags 0x68/0x4筛选并撤销事件/当前施法，
不能把NoMagic等价成禁用所有技能。原生通知编号、位号未当作当前Impact协议复制。

更正此前AntiStun范围：`8B52E7..8B52FD`在p3=0时直接进入p4判断，跳过`8C30B4`。
因此只有p1/p2/p3都非0才同时插入Start AntiStun子效果及候选repeat flag0x200。
当前AntiStun ID/来源未映射，编译器保留该整个普通宏gap；当前2164仍独立未知。
11237的p2为空，无该特殊分支，可以执行已映射控制图，不硬编码豁免其ID。

新原件在本批V15导出目录：`control-execution-current-turn-{names,code}.json`、
`control-canexecute-buff-current-turn.json`、`control-attack-execute-current-turn.json`。
反编译None均显式记录，相关执行函数保留完整62/182/52条汇编与结束标记。
同批地址B35640实际是NoTrade，未拿它当NoMove/NoItem业务证据；NoMove仍以已绑定的B35970完整汇编为依据。
Start顺序复核`B4D462/ B4D4AB`执行Once，再`B4D34E/ B4D4C8`执行Start，随后注册/排期，符合现有图执行顺序。

**效果实现**：新增`CandidateEffectControlSnapshot`完整性、独立业务enum和原生资格结果；
每个owner有显式外部控制基线及按(instance,slot,channel)记录的实际Start贡献。
外部基线默认Unknown，不从“没有某个marker”猜无控制；执行计数的命令需显式完整基线及CanExecute。
NoMove特殊类别11的跳过计数由adapter明确提供，跳过一个命令不抑制无关控制。
初始stack2仍只加1，正delta再次Start再加1，上限Once刷新不重复加计数；移除/到期撤销保存的实际贡献。
负delta的多层非线性适配、signed-WORD计数溢出仍返回明确gap，不编造反减或静默clamp。
直接duration=-1只预检Start，既不加控制计数，也不为未消费的计数强求外部基线。
NoBuff/NoDebuff对incoming kind1/2为正常施效拒绝，可保留伤害，依据FactoryEffectToLife@45FA60的原生独立门槛。

批量、逐目标执行、独立操作和到期都返回控制变化；proposal只在HP提交之后公开完整计数状态。
所有参与者保持准确incarnation，当前场景中每个实体只绑定一个效果runtime，拒绝另建重叠核心覆盖已有贡献。
场景在HP提交前核对原计数、完整其他通道与最终计数，普通/ordered两条技能路径统一消费；
后续未知宏、旧基线或角色重连替换不会留下部分HP、实例、计数或通知。

**场景战斗消费**：玩家普攻在native请求间隔/范围检查后、资源事务前消费NoAttack。
NoMagic/NoKungfu按`ScenePlayerSkillControlQualification`的显式类别检查新请求并中断已有对应cast，
写`skill-interrupted-by-control-effect`诊断；类别未知不擅自判成Magic/Kungfu。NoAttack本身不假造对已有普攻的强制中断。
正式Session尚未供应完整当前技能类别/控制命令资格，未因此解除原有通用效果/元素拒绝。
NoItem实际物品使用入口、怪物攻击消费者、通用控制计数的当前客户端通知仍需接入；不是“六项控制全已完成”。

**独立时钟生产者**：`SharedSceneCombatControls`在成功普通/ordered/独立提案后登记其runtime；
`SharedSceneInstance.UpdateActors`在elapsed=now后、活动/移动更新前调用`AdvanceCombatEffectRuntimes`。
仅NextAt已到才准备/提交到期图，空tick不增加runtime revision或撤销已准备提案。
技能完成或没有任何施法时，常规Snapshot/tick也会到期清理、同步KnownEnchants和CombatControls。
旧/移除实体先按Token/Incarnation从runtime剔除；图状态不一致则保留原状态、记录带owner身份的
`ReadCombatEffectFaults`并抑制重复刷屏，显式正确提案可恢复该时钟，不把未知状态静默清零。

移动负责人已按模块分工接入`ApplyCommittedMovementControl(owner, controls, executeNoMove)`；
本模块先发布图和计数、再在同场景锁内调用，每图每owner一次。
executeNoMove仅表示本图有实际增加计数的NoMove Start，移除/到期传false；
玩家身份是lease.Token，怪物是Entry.Incarnation。MovePlayer/UpdateActors移动区域、AI/Patrol和移动回包由其维护，
本模块只在约定窗口插入时钟推进，并未接管移动算法或替其宣布所有实机通过。
其NoMove恢复函数在flip前推进受控Patrol、或重置AI lastSeconds到当前时刻，避免重放受控区间。

**定向验证**：规范双控制、多source到期只撤自身、max-one刷新无重复Start、实际贡献与层数不对称清理、
完整/未知基线及CanExecute、独立Buff/DeBuff入场拒绝、直接不注册、特殊NoMove跳过、未知后续图回滚。
Scene验证NoMagic在首cut前中断且不扣新请求资源、恢复时保留原cooldown语义、明确Kungfu不被NoMagic误禁、
普通/ordered错误基线整cut不扣HP、重连拒绝旧提案、Snapshot-only自然到期恢复、非due tick不撤销提案、
异常到期单次诊断/保持控制及显式修复恢复。玩家普攻验证NoAttack无资源扣除且仍保留native间隔预约。
私有build及最终日志记录在`work/tmp/skill-effects-lifecycle/control-counters-final-build.log`、
`control-counters-final-verification.log`：0警告/0错误，七组定向PASS
（效果生命周期/执行器、当前效果/生物属性、Fury资料、buff协议、候选伤害、玩家目标技能、玩家普攻）。
场景绑定后的外部生产者仍须通过Scene提案发布路径更新；runtime原有独立Apply/RemoveIds等API尚未加场景绑定写权限封锁，
直接绕过Scene发布可造成Scene marker/计数不同步，该时点尚待收束；后续修复见下节。无全量检查、部署、重启或真实账号写入。

正式施法入口完整接线、AntiStun/2164、其余宏/Periodic/End、治疗/全部目标、资格/等级真实来源、
通知和保存、小兔子实机验收仍未完成；持续目标不缩为已支持控制样本或现有目录统计。

### 场景绑定写入口与解除控制一致性（10日后续追加）

**已实现、定向验证；未部署／实机未验收。** 首次通过场景提交效果图后，runtime记录唯一发布场景；
普通及ordered技能切片、单独施加和自动到期均通过内部`TryCommitForScene`提交。
同一runtime不能交给另一场景发布；独立未绑定runtime仍保留原有执行API用于候选执行和独立验证。
绑定后的`Apply/ApplyBatch/Advance/RemoveIds/RegisterOwner/RemoveOwner/UpdateKnownExternal/UpdateExternalControls`
直接写入均在修改状态或revision前拒绝。公开proposal `TryCommit`在绑定后返回false，既不调用HP回调，
也不消耗原提案；仅创建`PrepareBatch/BeginExecution/PrepareRemoval`的离线提案仍允许。

显式解除buff使用`PrepareRemoval`捕获实际贡献账，再由`SharedSceneInstance.TryCommitCombatEffectState`
一起更新已知效果、控制计数、移动恢复及施法中断状态；不存在先解除核心计数、后补场景状态的写入窗口。
场景离开／incarnation替换由发布场景内部删除失效owner，撤销旧revision提案，同时保留其他存活owner。
解除最后一个buff不会解除runtime的场景绑定。新物品、被动、Fury等外部生产者在绑定后更新基线仍需
实现对应的场景事务入口，不能重新开放直接`Update*`；正式Session效果owner尚未接线，未宣称该生产者已补齐。

新增定向验证覆盖八个公开直接写入口、公开提案回调不执行／拒绝后可由原场景提交、错误incarnation解除拒绝、
解除图使旧图过期、marker／NoMove／移动恢复一致、解绑最后效果后仍禁止直接提交、重新施加后自然到期、
离开后场景授权清理及其他owner继续发布。ordered分段验证改为通过场景解除源buff，后段继续使用首段捕获伤害。
上一节人为绕过external控制基线来制造异常到期的验证由阻止该绕过的验证替代；单次fault队列机制仍保留。
私有编译及七组验证日志：`work/tmp/skill-effects-lifecycle/scene-authority-build.log`与
`scene-authority-verification.log`。未修改公共检查入口、未执行全量检查，未部署或重启。
另对共享控制入口运行移动负责人已有`SceneMovementControlTests`，覆盖玩家／incarnation、巡逻、重叠控制、
AI暂停原因及移动传输，PASS；日志`scene-authority-movement-{build,verification}.log`。

### 施法控制分类继续追线索：内部伤害标志不是资料flags

**V15已确认、当前kind2已接入候选分类；当前kind18及其余类别仍待适配，未解除原效果／元素／等级资格门槛。**
本轮13336／13338 MCP前置检查通过，每条查询重新核对模块及完整输入SHA-256；
Impact game.bin为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
V15 ZoneServer为`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。

V15 `CSpellFactory.CheckCanCast@5EE350`中`5EE74F..5EE76F`读`SSpellData+FC`：
先检查0x68，命中时`5EEB5E..5EEB68`调用`IsNoUseMagic`；未命中再检查0x4并调用`IsNoUseKungfu`。
`SSpellData.Init@A99520`及`InitHurtType@A99670`说明`+FC`是派生伤害类型，不能将当前原列31的flags直接代入。
`A99670..A9967D`读native `+14`种类，只有2..8查表；native表`CSWTCH.2240@1139090`
依次为8、32、32、64、64、8、8，再将native原flags低位分组移到bit14／bit19，特殊操作码加0x800。
`LoadAllSpellData@8C52B0`将native资料`+160`复制到`SSpellData+20`、`+168`复制到`+24`，
再调用Init。这些是V15样本布局，未用于读取当前资料或当作Impact字段偏移。

当前映射已确认原列29→DWORD+356、原列30→DWORD+360、原列31→QWORD+368；
本轮再次捕获当前`1411EDC9F..1411EDCAF`的+360赋值和+368读取器，来源沿用同版本规范资料库。
当前职业面板种类2／18不自动等于V15派生伤害种类；当前库中原列29=2对应原列30为1..9等，
跳跃62005分别为2／3，继续保留字段区分。通过MCP搜索当前全部段中的V15七项表字节序列未命中，
仅是此搜索模式无匹配，不能断言当前没有同类逻辑。当前+356消费者的候选定位仍包含大量非技能同偏移读取，
未将它们直接当成控制分类证据；尚未取得当前原生派生枚举的消费者证明，kind2候选业务接入见下段。

按当前已映射的原列29种类字段，先接入`CandidatePlayerSkillControlClassification.Resolve`的kind2候选分支：
只有当前definition.Kind=2、87列原始向量的第29列确为字符串2且具有技能表来源SHA时，返回带证据的Magic控制类别；
这是V15 `InitHurtType`种类2→flags8→`CheckCanCast.NoMagic`业务策略，既不使用当前原列30，
也不使用资料flags或技能伤害元素判定，物理伤害技能不会因此被当作魔法伤害。
`ZoneSession.HandleTargetedSkillAsync`将该qualification写入timing生成的profile，继续保留Area与资源提交逻辑。
当前种类18及缺少原始向量的合成definition返回未知，已有Scene控制门槛在存在禁法／禁武技时拒绝未知分类，
没有全都归为Magic／Kungfu或用默认Kind=2掩盖来源缺失。此前“正式分类provider待适配”在本批仅补齐此分支。
canonical52333及实际NoMagic中断、canonical51180种类18未知、缺失原向量未知定向验证通过；普通／ordered目标技能验证重新PASS。
首次构建日志`scene-control-classification-final-build.log`为0警告／0错误；追加canonical51180验证期间，
私有Session测试尚未结束造成一次复制锁重试，待该进程正常结束后重新编译，
最终`scene-control-classification-clean-build.log`为0警告／0错误。
本批目标技能最终日志`scene-control-classification-canonical-final.log`，
正式Session完整模块验证`scene-control-classification-session.log`为PASS，涵盖旧战斧施法／冷却、穿戴与损耗、
多目标、非AI目标及源核炮普攻／重连；仅测试隔离账号库，并校验规范库未改写，不能作为真实小兔子实机验收。

原始输出分别在V15 `skill-effects-20261010/spell-control-classification-{names,init}.json`、
`spell-control-kind-{map,load}.json`及当前`skill-general-20261009/spell-control-flags-parser.json`、
`spell-control-kind-{table-search,consumers,functions}.json`。仅记录本批读取范围，无协议或实机完成声明。

### 参与者登记、外部buff基线与marker发布事务（10日后续追加）

**已实现、定向验证，正式Session非空效果接线及实机仍未完成。** 检查当前入口确认
`ZoneSession.HandleTargetedSkillAsync`仍使用`TryQualifyNoAppliedTargetEffects`并拒绝元素分支，
此前执行器支持不等于正式技能已能施加效果。正式接入需要多个施法者／目标共享场景效果owner，
且物品、被动、Fury等外部状态更新不能覆盖已存在的技能贡献，本批先补齐这些共同事务。

`CandidateCombatEffectRuntime.PrepareOwnerRegistrations`离线创建新owner；新增owner的已知效果／控制基线一起捕获，
整批有重复actor或错误incarnation时不发布任何owner。
`SharedSceneInstance.TryEnsureCombatEffectOwners`从准确场景实体复制初始基线并按同一提交路径注册，
可在runtime场景绑定后加入新施法者／怪物，拒绝将已有实体分配给另一个runtime。
重复确认已绑定参与者仅验证，不提交空图／增加revision，不撤销已准备的技能提案。
该接口共用调用者持有的runtime；正式服务层的场景级runtime实例选择和完整资格provider仍需接入，
不宣称已经建立所有Session的实例工厂。

`PrepareExternalStateUpdate`仅替换外部已知效果和控制贡献，保留runtime技能实例、clock及实际控制账。
控制总数按外部＋技能贡献重新计算；溢出在离线阶段拒绝。
明确记录external owner，即使仅修改marker／IsComplete、计数没变或没有lifecycle transition，
场景也发布完整已知状态与控制状态，调用既有移动控制消费者。
未知输入保留未知，施法门槛拒绝未知控制；后续有明确来源时可恢复完整状态。
旧runtime控制基线为未知但数值与场景一致时，允许通过这一明确的外部资格事务升级，
不要求永远停留未知或重新开放直接`Update*`写入口。

每个proposal现在携带不可变的`BaseKnownStates/BaseControlStates/ProposedKnownStates`，
场景提交前比较原marker完整性、实际key／stack及控制数值，拒绝导入与场景不一致的外部marker。
普通／ordered技能切片、单独状态提交与自动到期统一从所有已提交状态更新场景；
纯外部marker事务不再因无实例transition而漏发布。
原公开绑定写权限封锁继续有效，prepared输入采用离线副本，调用者之后修改字典不改变提案。

新增验证：错误参与者整批拒绝、去重／初次绑定、绑定后加入第二施法者、竞争runtime拒绝、
重复Ensure不撤销旧提案、错误marker基线拒绝、外部数据捕获后不受调用者字典修改影响、
外部NoMove与技能NoMove合计2且解除技能后仍保留外部1、外部解除后同步恢复移动、
溢出无发布、独立caster效果自然到期保留另一效果、未知状态拒绝施法以及后续资格恢复。
43713本身没有native multisource位，初次验证误将同ID刷新当成双实例，
已按当前定义纠正为43713／43719两个可共存效果的独立caster贡献；没有为通过验证改变刷新语义。
私有编译`scene-owner-registration-final-build.log`为0警告／0错误；
`scene-owner-registration-final-verification.log`七组PASS，
`scene-owner-registration-movement-verification.log`移动负责人已有联测PASS。
后续补充旧未知控制基线恢复资格，日志`scene-owner-external-qualification-{build,verification}.log`。
最终补齐marker基线的实际key比较，私有编译`scene-owner-marker-guard-build.log`为0警告／0错误，
受影响目标技能组`scene-owner-marker-guard-verification.log`重新PASS。
本批无新增IDA查询，不以代码状态事务的验证替代未完成的当前效果资格／通知映射。
未改公共测试／Task入口，未执行全量检查、部署、重启或真实账号写入；全技能持续目标仍未完成。

### 本批补齐波动前基础伤害附加，当前列语义仍需闭合

状态：V15调用顺序和宽度已确认，C#候选阶段及场景接口已实现／定向验证；
当前字段语义、正式Session来源适配和实机尚未完成。未据此开放原先拒绝的正式技能。

V15样本为`ZoneServer`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，基址`0x400000`，
查询端点`http://127.0.0.1:13338/mcp`；参考包SHA-256
`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
当前`game.bin`仍为SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址`0x140000000`，
端点`http://127.0.0.1:13336/mcp`。两端预检通过，job各自断言模块与完整哈希。

**已确认的V15链：**`CalculateMagicSkillDamage(0x9878D0)`首先以
`GetMagicDamage(spell)`得到攻击输入，计算`Damage * OnceDamage / 100 + AttackOffset * magic / 100`；
玩家且非空Spell时，`0x988024..0x98805A`处理AttrPlus：selector1复用这个magic输入，
其他selector调用`GetBaseAbility(0x9C6DA0)`，rate在`0x98803D`是`movzx WORD`，不能当signed16。
该helper反编译有局部变量恢复警告，本批改用完整汇编核对：selector1..6对应虚槽
`+0x230/+0x238/+0x240/+0x248/+0x260/+0x268`，0及范围外返回0。
这些是V15虚槽，未复制为当前actor布局或未经确认的属性名称。

随后`GetSpellGroupData(attacker,2,SpellGroup)`在`0x987F10..0x987F36`做固定加法，
日志中的乘法文字与实际指令不符，以指令为准。
Spell属性1..6时，`0x987F55..0x987F8C`从EFBonusAttr取得signed DWORD固定值再加到基础伤害。
三类附加均在波动和防御之前；后防御的元素比率／固定伤害仍属既有独立阶段。
非空Spell限定也保留：`ResolveEffectDamage`的native null-Spell路径拒绝携带这些Spell专用附加。

候选伪代码（每步float32，不合并成整数或一次百分比）：

```text
base = Damage * float(OnceDamage) / 100 + AttackOffset * float(magic) / 100
if AttrPlus != 0:
    ability = magic if AttrPlus == 1 else qualifiedSelectedAbility
    base = AttrPlusRateUnsignedWord * float(ability) / 100 + base
if qualifiedGroup2Flat != 0: base = float(qualifiedGroup2Flat) + base
if spellElement in 1..6 and qualifiedElementFlat != 0: base = base + float(qualifiedElementFlat)
continue existing inaccuracy -> defence -> post-defence stages -> minimum/critical
```

**当前已确认／推测的边界：**规范库`C_Spell.ini`为V.16/87列，SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；来源索引仍为
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前parser `0x1411EC750`确认原56..62七个WORD分别位于`+516/+518/+520/+522/+524/+526/+528`。
当前`0x1407B0240`反编译丢失隐藏参数／float流，本批完整关键汇编复核原56／59系数乘法，
并确认group kind2、group kind0和元素固定值共同进入ATK描述展示。
当前元素展示从actor float缓存转换为int；没有用V15的DWORD偏移替代当前运行来源。

规范库字典原55..62仍标`unverified`。现有Catalog将原57/58候选命名为hit/critical，
原61/62候选命名为AttrPlus/rate；原57/58的selector1..6／百分比组合，和原61常见100的分布，
提示这组候选名称可能错位。此为**推测**，未因值分布或V15布局相似就交换当前列。
本批Catalog仅保留rate的16位原始位形，候选DTO改为unsigned WORD；正式Session旧资格拒绝仍保留。
本批检查的`0x1407AF150`实际是BadgeWnd相关描述，不作为技能消费者证据。
下一步应补齐当前这些WORD的语义映射、完整技能组及角色属性来源，再接正式施法。

**实现：**新增`CandidatePlayerSkillBaseDamageModifiers`用nullable区分未知与明确0，
校验selector匹配、selector2..6所选属性、group及适用的元素固定值与来源；
selector1使用已捕获的实际magic输入，拒绝另一份可能过期的selector1属性副本。
新增独立的qualified-base branch，不能把非空附加塞进empty-effects branch。
`ScenePlayerSkillBaseDamageSource`在第一击、攻击效果／装备资源提交之后逐目标读取，
普通范围技能全部目标资格通过后才消耗伤害RNG；后续切片保存首次总量。
ordered adapter从同一离线execution读取附加，允许前一个目标的效果影响后一个目标；
禁止与普通独立provider混用。普通整批伤害计算异常也取消本次技能并记故障，扣血无部分提交；
计算阶段已消耗的随机数不声称回滚，预置资源／冷却及第一击装备提交亦不声称撤销。

新增定向验证覆盖unsigned rate65535、selector1复用magic、selector2..6独立属性、
selector0跳过rate、负group固定值、波动前计算顺序、未知／不匹配输入在hit RNG前拒绝、
null-Spell隔离、第一击装备提交后的真实输入、场景重入拒绝、逐目标差异、
范围后一个owner未知整批无RNG／HP、计算溢出整批无HP且不重试、
ordered先前buff影响后目标，以及后续切片不重读／重掷。
`skill-base-additions-final-build.log`编译0警告／0错误，
`skill-base-additions-final-verification.log`原七个定向组全部PASS；
`skill-base-additions-fury-verification.log`补核真实Fury的null-Spell效果链。
日志位于`work/tmp/skill-effects-lifecycle/`，私有输出`work/build/skill-effects-runtime/`。
未改公共测试或Task入口，未运行全量检查，未部署／重启或修改真实账号运行库。

原始证据位于`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`的
`skill-base-additions-trace.json`、`skill-base-ability-selector.json`、`skill-base-selector-asm.json`、
`skill-base-field-loader.json`，以及当前`skill-general-20261009/`的
`skill-base-additions-current-parser.json`、`skill-damage-format-arithmetic.json`、
`skill-base-field-consumers.json`、`skill-base-damage-preview.json`。
`skill-damage-format-full.json`全局截断已识别，完整结果通过同一MCP导出URL保存在
`skill-damage-format-full-mcp-output.json`；未将不完整反编译当作无消费的证据。

## 后续已追清：控制宏的系统子效果来源

同版独立 MCP 已确认 V15 的 `AntiStunID` 由启动时 `AddSystemEffectData` 生成，
不来自参数表或 C_Enchant 资源。该样本 ID18、`AttrAntiStunRate 50` 与类型/flags
均仅属于V15；当前身份及真正抗连续控制消费仍缺证据。
`Execute` 返回true、`Rollback`为空，不能据此编造50%减免或删除整个子效果。
当前 `0x1404CC4F0` 在查不到静态模板时仍保存 buff 缓存记录，
已复核辅助WORD和sourceKey的实际保存位置；这未证明任意系统ID的合法当前语义或视觉。
下一步改追系统定义身份、生成规则与缓存字段消费者，
不以向当前规范表补旧ID解决2055。详细地址、伪代码、样本与输出质量见
[系统子效果与当前 buff 缓存](skill-control-system-effects-20261010.md)。
该轮仅研究证据/文档，未修改或部署运行代码；2164与完整冻结链仍未完成。

## 本批纠正并接入：普通自身登记值与公式选行

**当前已确认：**本次研究仍为本文登记的 Impact `.58` / `game.bin` 完整 SHA，
先执行 `ida:check`，全部查询经 `13336` MCP 并核对输入哈希。未使用 V15 地址推定当前布局。
`0x1403C3970` 从 S4480 初始化 ID 向量和原始 BYTE 值，将 BYTE 零扩展后写入
SelfData `+3808` 登记表节点：技能 ID WORD `+26`，登记值 WORD `+28`。
`0x1407E14F0` 普通自身 kind2/18 分支查该节点；有登记时取其 WORD，
再叠加 SelfData DWORD `+2196`、`GetSpellGroupData(owner,14,Spell WORD+616)`
及 `GetSpellKindData(owner,0,Kind)`。`0x1407E2340` 的消费者也使用这组三项修正。
无登记时使用角色等级的路径属于显示预览，服务端实现明确要求已登记且学习资格成立。

实际指令 `0x1407E1845/1848/184B` 为 WORD 加法，
`0x1407E184F..1856` 用 signed16 比较并最低取1。实现先保留低16位，
再转换 signed16 后取最低1；不在加法前饱和，也不将0当作未登记。
最终临时描述记录 WORD `+28` 交 `0x1407E3060` 进入既有 Formula getter。

**纠正此前归属：**`0x1407E0FE0 → 0x1403C7E90 → 0x1404F3B50/0x1404F18A0`
实际读取 Partner 槽。`0x1404F0E60` 构造器明确查询 PartnerData / PartnerGrowData；
`0x1404F1230`、`0x1404F71D0` 分别初始化和修改 Partner 的 WORD `+58` 等级。
这里的 min(roleLevel,partnerLevel) 与缓存 `+204` 不能作为普通自身公式上限。
已修正 B23 报告；未修改源神模块实现。当前客户端展示链作为候选服务端选行依据，
仍不声称已获官服服务端内部实现。

**接入代码：**`CurrentPlayerSkillFormula` 使用服务端学习评估和带来源的三项 nullable 修正；
未知修正拒绝。`ClientTargetedSkillCatalog.GetRegistered` 复核技能 ID、kind 与当前 C_Spell 来源 SHA，
按真实 Formula key 查询；缺行拒绝，无行1/角色等级回退。
Session 正式施法改用该入口，保存本次登记值、修正和选行结果。
当前正式来源仅支持明确无外部/场景 enchant 的已实现普通来源，三项修正按该候选策略取0；
已有 Fury 内建档位走其独立资格，不据此假定未来被动、装备或等级宏也贡献0。
非空/未知来源仍拒绝，完整级别修正提供器和更广效果图待补。

选行时捕获场景 enchant 状态；预留施法时在场景锁内比较完整性、键和值，
不一致则资源提交前拒绝。资源回调独立复核会话外部状态，避免在 health transaction 内重入场景读取。
快照复制调用者字典；后续登记值变化不改写已预留技能的公式。
timing 在明确属性缓存和当前动作均合格时允许角色等级1..99，公式等级保持独立。
这未赋予高等级角色成长/装备资格；等级100的高等级冷却分支、完整职业资源资格仍是缺口。
本批尚未自动把普通Formula key用作根等级；后续完整引用链已支持候选注册入口，
见[根效果选定公式记录](skill-root-selected-reference-20261010.md)，持续时间及概率资格仍独立。

**定向验证：**私有 `registered-formula-build-v3.log` 编译0警告/0错误。
`CurrentPlayerSkillFormulaTests` 覆盖角色等级20/登记值7独立选行、三项修正、
WORD 回绕/signed floor、已登记0、未知来源/缺公式行/外版本/未登记/学习不符拒绝，
以及显式属性来源的低等级 timing 和高等级分支拒绝。
`SharedScenePlayerTargetSkillTests` 新增来源快照复制、来源不符资源前拒绝和不完整来源拒绝，
连同既有逐目标伤害、时序、控制与传输测试通过。
`PlayerTargetSkillSessionTests.Run` 全部本模块场景通过：新增隔离服务端登记值2/角色1级
正式选择 Formula 行2/OnceDamage42，真实 S8941/HP提交、一次武器耐久和 Fury 资源通知，
后续将登记值改3不改变已预留行2；未知/非空外部来源拒绝无消耗。
原狂斩/横扫、多目标、非AI目标、怒气档位、重连和源核炮普攻也通过。
三个日志分别为 `registered-formula-verification-v3.log`、
`registered-formula-scene-verification.log`、`registered-formula-session-verification.log`，
均在 `work/tmp/skill-effects-lifecycle/`。本次会话 Run 前后规范库 hash 相同。
未改公共测试/Task入口，未运行全量检查，未部署/重启或修改真实账号运行库。

原件目录为本文当前 `skill-general-20261009/`：
`skill-master-current-lifecycle.json`、`skill-master-current-lookup.json`、
`skill-master-cap-writes.json`、`skill-master-current-factory.json`、
`skill-master-own-tooltip-callers.json`、`skill-master-own-level-consumers.json`、
`skill-own-formula-selection-asm.json`。ordinary 消费者保存首340/676行明确局部页，
覆盖普通 kind 分支，不声称覆盖特殊 kind7..12；本批文件未发生 MCP 全局截断。

## 本批接入：普通效果批次的 buff 通知

**当前线格式已确认、业务接入为显式候选：**沿用本文当前 Impact `.58` 完整样本 SHA，
新增/移除继续使用 S17501/S28356，有限时长每单位0.1秒、永久 `-2`。
本批没有新的 IDA 查询或 V15 字段推定；两个辅助 WORD 和来源键仍由已资格的提供器显式传入，
未以药水/Fury常数充当通用默认值。协议依据与缓存消费者见
[buff协议](../../snapshots/20261016/protocols/buffs.md#技能效果批次的通知适配2026-10-10)及
[系统效果与字段消费者](skill-control-system-effects-20261010.md)。

新增 `Protocol/CombatEffectBuffNotifications.cs`、`Domain/ScenePlayerSkillBuffSource.cs`：
先校验批准效果提案的全部 transition 与准确 owner/incarnation、实例、真实层数、group0、元数据和 provenance，
再进入 HP/效果提交。新增 lifecycle 使用 Before，刷新使用 After；删除/到期使用 Before。
消息快照保留当次绑定，发送时按场景 elapsed 重算剩余时间；延迟后过期改发移除。
sourceKey 必须由提供器按实际来源映射，不能由 codec 任意选择；同日后续补上显式刷新迁移旧来源的清理。

`SharedScenePlayerTargetSkill` 的普通 Effects 路径挂接该可选提供器，
单段整批通知只附于首个 cut，避免多目标重复发送。
字段缺失、绑定身份不符或回调重入均在该段 HP/效果提交前记录 fault 并终止待执行技能。
这不回滚已经发生的施法资源、冷却、RNG或首击耐久；不能称整次施法全部回滚。
该批次 OrderedEffects 与提供器组合仍在预留前拒绝；同日后续已补上有序整批通知，见本文最后的接入记录。

`ZoneSceneRuntime` 的技能 journal 消费段向准确自身 lease 或已知 biology incarnation 发送通知；
每连接更新计数字节并推进已有 cursor。S8941 仍按原技能来源限制，buff 可由另一已知目标的观察连接接收。
本批仅修改战斗通知区域，未修改移动/AI负责人区域。

**未完成：**正式 Session 仍无通用 root/metadata 提供器；未知效果技能仍拒绝。
独立场景时钟到期和移除尚未接入这个 journal；完整有效状态恢复、晚到/重新可见观察者、其它玩家实体、
有序伤害效果链和所有终止实体边界仍需实现/验证。不能据此宣布所有技能或小兔子的冰技能修好。

**定向验证：**私有 build `buff-notification-transport-build.log` 为0警告/0错误；
`CombatEffectBuffNotificationTests` 通过独立 reader 验证同版 body/字段、绑定快照、层数、TTL舍入/延迟/到期、
永久、移除及错误来源资格拒绝，日志 `buff-notification-codec-verification.log`。
`SharedScenePlayerTargetSkillTests` 覆盖缺绑定/重入时该段无HP和效果提交，
并以规范库120675效果进行本机 TCP 双观察者一次通知及重复刷新无消息验证，
日志 `buff-notification-transport-verification.log`。原有本模块目标/控制/效果/伤害场景同组通过。
受影响的 `PlayerTargetSkillSessionTests.Run` 隔离会话回归也通过，覆盖普攻、登记值公式、
狂斩/横扫、怒气、耐久、非AI目标、源核炮与重连，日志 `buff-notification-session-verification.log`。
日志均在 `work/tmp/skill-effects-lifecycle/`；未运行全量检查、未部署或重启、未改真实账号。

## 后续接入：buff自然到期与当前观察状态

沿用本文登记的当前 `.58` 样本/线格式及已确认 sourceKey 匹配规则，本批未作新的 IDA 查询。
新增 `SharedSceneCombatBuffs.cs`，按准确 owner/incarnation、实例GUID持有已资格绑定。
普通技能、独立效果提交、自然时钟及有序效果提案均在提交前校验账本变化，提交后应用。
独立提交可显式传 `buffBindings`；已有绑定的 Removed/Expired 复用上次来源身份。
未提供元数据的新效果维持未资格状态；已有绑定的 Refreshed 必须显式重新资格，避免默认沿用未知字段。
错误来源删除在提交前拒绝，显式刷新可迁移来源键，由传输先删旧来源再加新来源。
该批次有序效果只补上已跟踪状态删除；同日后续已接入新增/刷新提供器，见本文最后的接入记录。

`SharedSceneSnapshot.CombatBuffs` 从同一 gate复制有效实例、期限、绑定及FrozenSet owner身份。
从当前runtime读取期限，避免延迟periodic tick后仍发送旧deadline。
`ZoneSceneRuntime` 由技能历史发送改为连接的有效状态同步，
自然到期、独立移除均只向仍注册的准确 owner发一次S28356；
迟到或重新出现的目标先Spawn，再恢复仍有效的S17501，使用剩余TTL，不重放旧技能结果或续满初次时间。
不可见/lease替换清本连接缓存；旧owner不向新身份发送旧buff。
这是同一场景实例内的观察恢复，不是角色跨进程持久化，不能把新观察连接测试称为真实重登验收。
两次观察之间已结束的短暂图标不会重放；数字、动作、伤害仍走各自原事件通道。

**定向验证：**`buff-state-lifecycle-build-v2.log` 为0警告/0错误。
`SharedScenePlayerTargetSkillTests` 使用当前规范库120675和本机TCP验证迟到TTL41、
离开/重新可见TTL21、显式刷新TTL20与新的Field60、错误移除来源与缺刷新资格拒绝、
来源迁移旧删后增、自然到期三连接一次删除、到期后新观察者不恢复、
自身永久状态恢复、独立删除以及替换lease不继承，日志 `buff-state-lifecycle-skill-verification-v2.log`。
受影响 `SceneMovementControlTests` 通过，日志 `buff-state-lifecycle-movement-verification.log`。
`PlayerTargetSkillSessionTests.Run` 受影响隔离会话组也通过，日志 `buff-state-lifecycle-session-verification.log`，
覆盖登记值公式、普攻、狂斩/横扫、怒气、耐久、非AI目标、源核炮和重连；Run前后规范库SHA一致。
日志均在 `work/tmp/skill-effects-lifecycle/`。本批未改移动/AI区域、公共测试入口或运行账号，未全量检查/部署/重启。

**该批次仍未完成：**正式Session通用root/metadata提供器、其它玩家实体注册、有序新增/刷新（同日后续已接入）、
更广宏/目标/属性资格、持久化恢复、完整终止实体边界和小兔子实机。
上节的自然时钟和有效状态恢复缺口已在上述资格范围内补上，不代表所有技能已完成。

## 后续溯源：2164属性变更候选与S36517

本批分别完成13336/13338规定check并核对当前game.bin及V15Zone完整SHA。
规范库当前C_Enchant四槽审核2164共8行：120683沉睡参数4，
130321..130327分别命名“測試用目標改物理/風/火/雷/冰/光/闇”，参数0..6，p2..6空。
这补上当前“目标属性变更”候选线索，不能把2164静默接为V15的CEC_Sleep。
120683的2055禁止行动与2164属性变更须独立实现；宏Start/Once、重叠及撤销尚未确认。

当前MCP追出S36517：注册 `1411587F5`、ID写回 `1411587FF`、factory `1410F4DD0`、
reader `14112A4A0→14112A4B0`，body依次actor u32/override WORD共6字节。
secondary桥 `141177510` +1072→ `14042A820`，按现有actor写data WORD+848。
同一槽号的primary路径S1444实际读取字符串，已排除；不能因虚槽相同合并两条消息。
`14045DB40` 当前biology属性优先使用非FFFF覆写，再依次alternate/biology模板；
构造器初始化FFFF。恢复时必须用FFFF，物理0不是取消覆写。

新增 `ActorAttributePackets.SetOverride` 已确认编码及0..6/FFFF边界。
`CurrentBiologyAttributeTests.Run` 增补独立reader、固定8字节、完整actorID、FFFF准确向量及错误值拒绝，
连同既有属性来源/选择测试定向PASS；私有build0警告/0错误。
日志在 `work/tmp/skill-control2164-20261010/attribute-override-{build,verification}.log`。
未实现2164执行、叠加/撤销、属性战斗提供器或发送消费，不把codec作为冻结技能完成。
原件、完整样本、地址和局部输出范围见[当前属性覆写协议](../../snapshots/20261016/protocols/actor-attribute-override.18.0.1.58.md)。
未全量检查、部署、重启或修改真实账号；后续继续闭合2164业务与完整控制图。

## 后续接入：2164候选属性运行时、伤害适配与原生发布

此批继续规定13338 MCP check和V15Zone完整哈希核对。475个已命名CEC类及属性相关名字没有给出2164直接算法；
完整旧 `CBiology::GetAttrType` 0x93F1C0也有运行时覆写槽，但不能搬用其DWORD+2160布局。
搜索原件包含一次全局截断，已通过同端点/output导出完整恢复；详见
[当前属性覆写协议及后续接入](../../snapshots/20261016/protocols/actor-attribute-override.18.0.1.58.md)。

当前规范宏2164已编译为属性命令，130321..130327七个原始定义通过实际执行。
候选本地策略明确为“持续效果施加/刷新时最新应用优先，旧源保留，撤销后恢复下一活源，最后恢复稳定基线”；
官方阶段、重叠算法仍未取得实机证据。属性基线0..6/FFFF与精确实体生命周期的独占槽位资格必须由适配器提供，
无资格、基线变更、非法值、未知策略整图失败，失败/抑制/直接执行不创建基线或覆写。
120683编译出属性4，同时保留完整2055 AntiStun gap，不把整条冻结链改为成功。

属性贡献、先后序号与基线进入runtime Fork，使用已有HP之前准备/之后提交机制；
stale proposal及后继失败没有部分状态。删除、冲突与自然到期清理实例贡献。
有序执行 `AttributeState` 和 `ComposeWithTargetAttribute` 可将暂存覆写用于同属性减伤，
针对目标属性的增伤索引必须另行提供，不能随目标运行时覆写一起切换。
后续复核修正了初版适配把两个独立通道混用的问题：V15 `985E60` 与 `986890` 的输入来源不同。
不同索引的定向测试分别得到100/144，到期恢复模板后得到125；未知独立索引拒绝。
物理0、取消FFFF和模板回退分别处理。其余修正仍必须明确来源。

`SharedSceneCombatAttributes` 捕获同一已提交观察快照，`ZoneSceneRuntime` 发送已确认S36517。
own lease和已原生出生的biology可以观察，重复值去重，晚进入/重新可见/新连接恢复当前值，
删除与到期恢复精确基线。出生包后记录精确incarnation，移除清理，复用actor ID不借用旧原生注册状态。
他人player注册、跨进程持久化、正式Session的基线/槽位资格及统一伤害提供器仍未完成。

定向验证：最终runtime build v5为0警告/0错误；`CurrentBiologyAttributeTests`、`CombatEffectAttributeOverrideTests`、
`CombatEffectRuntimeTests`、`SharedScenePlayerTargetSkillTests` 全部PASS，包含实际TCP首cut HP+属性通知、
两个观察者、覆盖/刷新/隐藏删除/最新到期/最终FFFF、出生后恢复、视野离开重入、own永久/恢复/删除、
旧lease失效、新incarnation隔离及暂存属性伤害数值/提交时序。
原生视野测试初版同一时刻离开后重入未获得新的兴趣刷新，测试已按既有间隔推进两秒后重入，未改移动/兴趣策略。
runtime/属性组最后版本v5通过，原生传输组v3通过；后续严格化Qualified判断和伤害来源校验不改变该组已验证的合法值。
新属性测试已挂入本模块既有 `CombatEffectRuntimeTests.Run`，由现有生命周期测试链调用，无公共Program登记改动。
`PlayerTargetSkillSessionTests.Run` 受影响隔离会话组v3也PASS，覆盖原有普攻/技能/资源与重连；执行前后规范库SHA一致。
日志 `work/tmp/skill-control2164-20261010/attribute-runtime-*-v5.log`、
`attribute-effect-regression-v5.log`、`attribute-skill-transport-verification-v3.log`、`attribute-session-regression-v3.log`。
公共测试入口、其它模块区域、真实账号及运行副本未改；未全量检查、部署或重启。
当前支持的是显式资格候选执行，仍不能宣布小兔子或所有技能完成。

两通道修正后重新定向编译0警告/0错误，属性与效果runtime三组PASS。
日志在 `work/tmp/skill-element-formal-20261010/two-channel-{build,attribute,runtime}-v1.log`；
本次未重新执行之前的原生传输/正式会话组，也未更新运行副本。

## 后续接入：有序多目标效果的整批 buff 通知

`SharedScenePlayerOrderedEffects` 已接入 `ScenePlayerSkillBuffSource`。
逐目标伤害计算、root/child 执行和暂存状态仍按原顺序推进，Seal 后才用完整 transition 向量准备当前通知，
在该段任何 HP/效果提交前校验元数据及场景账本；成功提交后发布绑定，通知只附于首个 cut。
已有绑定的刷新来源迁移、显式删除及自然到期复用同一账本规则。
无提供器时维持原有行为；普通 Effects 和 OrderedEffects 仍互斥，无效果适配器的通知提供器仍拒绝。
内部用于计算的临时 profile 同时清除 OrderedEffects 与 BuffNotifications，避免误拒绝实际已资格的有序提供器。
元数据缺失、错误 owner 或回调重入会记录 `skill-ordered-buff-metadata-unavailable`，
该段没有部分 HP、效果或绑定提交；施法已消耗资源、冷却、RNG及首击耐久不回滚。

**当前证据复核：**13336 MCP check 与实际 game.bin 完整 SHA 核对通过，沿用本文当前 `.58` 样本。
完整 bridge `0x1403EB810`、缓存更新 `0x1404CC4F0` 和插入器 `0x1403B86C0` 证明
wire WORD `+58/+60` 分别进入节点 WORD `+38/+44`。
节点 DWORD `+40` 为 bridge 传入的 `-1`，不能误当 wire flags；wire DWORD `+52` 另由 bridge 消费。
完整 `BuffWnd@0x1407481B0` 直接读取时间、层数和来源，未见两个辅助 WORD 的直接读取。
这是有限消费者证据，仍不足以统一命名为等级/周期/次数，也未产生真实职业的通用字段默认值。
原件位于当前 `skill-general-20261009/`：`formal-buff-current-cache-and-window.json`、
`formal-buff-current-word-cache-and-icon.json`；isError=false、stderr空、无 MCP 全局截断。

**定向验证：**`ordered-buff-build-v3.log` 为0警告/0错误，
`ordered-buff-shared-native-v3.log` 的 `SharedScenePlayerTargetSkillTests` 通过。
规范库120678多目标图覆盖暂存来源更新、顺序、元数据缺失/错误身份/回调重入时无部分提交、
只在首个 cut 附通知，以及显式源效果删除清账本。
当前规范库120675 TCP 生命周期用例同时执行普通与有序路径，验证一次新增、重复观察去重、
迟到与重新可见的剩余 TTL、刷新、新来源先删旧再增新、自然到期、永久恢复和替换 incarnation 隔离。
辅助 WORD/sourceKey 均为明确 fixture，不能把测试通过计作真实技能字段资格或小兔子实机验收。
受影响 `PlayerTargetSkillSessionTests.Run` 通过，日志 `ordered-buff-session-v3.log`，
覆盖既有普攻、登记值公式、狂斩/横扫、怒气、耐久、非AI目标、源核炮及重连；测试前后规范库 SHA 一致。
日志位于 `work/tmp/skill-element-formal-20261010/`；最初 v1 发现临时校验误拒绝，修复后 v2 场景、v3 双路径 TCP 通过。

**仍未完成：**正式 Session 通用 root/metadata 与属性资格提供器、完整宏图/目标模式、
其它玩家实体注册、跨进程持久化和小兔子实机验收。未全量检查、部署、重启或修改真实账号。

## 后续接入：普通 buff 的公式等级与周期元数据

当前 `.58` MCP 已定位真实 `1407499B0` 多来源悬停链。
Field58从缓存进入type5提示并查询C_SpellFormula；Field60为周期显示覆盖，非正signed值回退当前模板。
此前只检查图标与单记录getter的结论是有限窗口，不再把普通group0的这两字段列为无消费者。
完整样本/地址/原件及错误筛选修正见[普通buff悬停字段](skill-buff-hover-metadata-20261010.md)。

新增 `CurrentOrdinaryEffectBuffBindings.Resolve` 从已批准实例生成普通绑定，真实层数、实例公式等级（含0）
及周期不借用固定fixture/药水/Fury参数，来源键仍由独立资格回调提供。
`CandidatePeriodTenths` 与既有runtime共用同一周期转换，没有改变候选调度规则。
有序120678测试改为消费该绑定器；120675及51244验证模板回退、怒气1/10、等级0刷新、来源变更、
完整线字段，以及越界等级/层数/周期、未知来源和空provenance拒绝。

`ordinary-buff-metadata-build-v4b.log` 0警告/0错误，codec、效果runtime及共享技能/TCP三组PASS，
日志 `work/tmp/skill-element-formal-20261010/ordinary-buff-metadata-{codec,runtime,shared-native}-v4b.log`。
本批未重跑上一批已通过的Session组、未全量检查/部署/重启或改真实账号。
正式根效果执行接线、完整宏/属性资格和真实sourceKey提供器仍待完成，不能据此说小兔子已实机修好；
根等级来源后续已闭合为选定SSpellReference，并有当前注册候选入口，见[本批修正](skill-root-selected-reference-20261010.md)。

### 后续接入：根效果选定公式引用

通过V15完整CheckCanCast→Generate→ISpell+0x18构造链，纠正此前“master记录”称谓为
本次选中的SSpellReference，首WORD即根效果等级；当前已资格注册FormulaKey作为对应候选输入。
CreateRegistered校验注册身份/选行/来源，SharedScene普通及有序提交共同核对根等级。
第二目标篡改等级时整批不提交HP、效果与通知。公式定向及含14种失败路径的有序/TCP定向通过，
最终编译0警告/0错误；证据、日志及旧运行构建装备2043拒绝见
[选定公式引用与根等级](skill-root-selected-reference-20261010.md)。正式Session通用根适配器仍未接线，未部署或小兔子实机验收。

### 持续目标验收口径

v8新增按规范来源/策略选取的场景共享效果运行时，包含场景 RNG 接线、并发创建、后续施法者复用、
重连和最后 owner 清理规则；不按角色/技能分割目标账本。当前只读核对显示52333/52334的根与子图已无编译宏缺口，
下一步继续补正式元素/准入/sourceKey提供器与Session接线；其余技能宏缺口继续保留。
范围与定向结果见[场景运行时归属](skill-scene-runtime-selection-20261010.md)。

本批正式入口另接入完整非空来源状态的无等级修正资格，并单独检查物理伤害通道。
当前冰元素效果不改变 physical0 的登记公式/输出，未知事件与未完成 AntiStun 图继续在资源消耗前拒绝。
根类型排除 WORD +0x1A 与 flags +0x14 已明确区分：v8实际虚表证明其比对 GetMonsterType，
纠正v7暂称“根免疫”的描述；完整生产者仍待追踪，不能据初始化0开放全部根效果。
实现、样本、定向验证与边界见[来源状态资格与根类型排除追踪](skill-source-modifier-qualification-20261010.md)。

持续目标仍是补全技能、战斗与buff，直到能证明所有技能已修好。验收至少覆盖：
当前技能族/等级/主副资格、所有实际目标模式、资源与冷却时序、命中/伤害/治疗、完整宏图及可逆状态、
叠层/冲突/周期/触发/移除、HP与死亡、当前通知、重入/保存，以及集成和实机反馈。
现有518学习定义、314 mode4映射和68060效果读取均只作为对应层的统计，不缩小目标、不作为技能完成分母。
尚未走通的技能不因统一返回成功或省略效果而计作完成。

- 私有 build `work/build/skill-learning-general/` 和 `work/build/skill-session-general/`：0 warning、0 error。
- `ClientSkillCatalogTests`：注册快照、主副席位/等级/未知状态、来源独立保留。
- `SharedScenePlayerTargetSkillTests`：当前通用定义、Formula变化、无动作诊断、20个非战斧/炮四体型 timing样本、完整效果向量及 stack predicate边界。
- `CurrentSkillEffectTests`：完整/未知目标、施法者主体和反转谓词。
- `CandidatePlayerTargetSkillDamageTests`：显式元素通道、分段取整、独立移除量取整、SharedScene前置资格。
- `PlayerTargetSkillSessionTests.VerifySourceCannonOrdinaryOnly`及本模块 `Run`：源核炮普攻与旧狂斩/横扫、多目标、非AI目标、拒绝无消耗及重连；全部PASS。Session Run在本批谓词抽取前执行，抽取后重跑受影响effect/SharedScene定向。

日志 `work/tmp/skill-learning-general/general-verification.log` 与 `session-verification.log`。未运行全量check/全量测试，未重启或部署本地服务，未改真实账号运行库。全量收口与统一部署交逆向总负责人；本文完成部分不能作为“小兔子冰技能已修好”的公告。

## 正式通用执行接线（2026-10-10）

本节覆盖上文盘点/早期未接线状态。用户“开始调整”后，正式`ZoneSession.HandleTargetedSkillAsync`已消费`PlayerSkillExecutionAdapter`，复用`SharedScenePlayerOrderedEffects`和场景唯一的`CandidateCombatEffectRuntime`，没有按52333/52334写技能分支。当前定义、登记Formula、动作/命中键、元素与效果树仍来自规范只读Catalog。原有可证明空效果的物理分支保留，包括根duration0但实际条件不通过的战斧路径；带元素或实际效果的普通目标技能走有序执行器。

代码职责：

- `Hosting/PlayerSkillExecutionAdapter.cs`：依次读取每个实际受击者的暂存元素状态、计算伤害、按真实命中键执行当前根效果图，并一次准备原生buff metadata。支持范围由资料、命令处理器及显式来源资格决定，未知命令不吞掉，不以宏编译数量表示已修好。
- `Hosting/PlayerSkillProfessionHooks.cs`：以当前C_Spell原32的selector选择独立资源处理器。selector0/空Variables通过公共路径；selector1/Fury使用独立实现，保留已验证的现有Scene资源事务阶段。V15 A9DE20作为Fury业务参考。selector2/4/5/7/9/29等仍需真实资源/形态/召唤owner及正确OnCast/OnCastDown阶段，尚未实现，不提供空stub冒充接入。
- `Domain/SharedSceneSpellParticipants.cs`：按精确incarnation注册场景内普通参与者。新owner必须有完整空baseline；现存Runtime owner沿用真实效果实例与贡献。只存在效果ID/层数、无法还原贡献/期限的状态不能当零值加入。
- buff来源键采用明确的**本地候选策略**：每场景、每incarnation分配非零DWORD，离场仍保留映射，直到场景销毁，避免重连同actor ID复用。当前客户端1404CC4F0证明该值是来源判别DWORD；未证明应为官方actor ID或角色ID，候选键不作为官方映射结论。范围按普通图标group0/flags0，时长/等级/周期读取实际实例，过期沿用已绑定metadata。

当前数据映射与候选算法边界：

- Impact模块、索引、C_Spell/C_SpellFormula/C_Enchant哈希见本文样本章节。C_Biology原27→WORD属性及当前getter14045DB40来自Impact；当前武器原属性仍由已有装备Catalog提供。
- 当前C_Biology来源SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。普通Scene明确采用无alternate template、无外部属性override、无特殊form/type producer的候选baseline；未知/非法属性code不会被当成中性。原12/0x8000根admission使用当前字段与V15候选业务，零血量根拒绝读取虚拟伤害后HP。
- V15 ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，985E60/986890的伤害阶段作为C#候选。`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy/Data/db/S_Parameter.ini`实读SHA-256 `1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`，100..105=20、106..111=25、440=300。本模块将这三组数作为显式算法候选参数；当前C_Parameter没有相应键映射证据，不称为Impact参数值，不新增并行资料文件。
- 装备当前已消费2043/2085/2091且无unapplied项，才资格化为无独立元素贡献；其它装备producer仍拒绝。外部自身效果owner也必须完整空；Scene效果从Runtime贡献台账逐次读取。独立的against-target selector仍缺映射，只在所有可能against-element贡献均零时证明它对结果无影响；不将C_Biology原27冒充该selector。
- 附加基础伤害AttrPlus/Rate非零、控制宏owner、属性override producer、特殊flags/日历、Period/Event和其它目标模式仍保留缺口。根duration0的新通知分支未接入。上述限界不阻止已映射的普通冰技能先进入正式候选执行链。

实际定向结果：

- 最终必要编译v9i：0警告、0错误，日志`work/tmp/skill-element-formal-20261010/generic-executor-build-v9i.log`。
- `VerifyGenericIceSkillsOnly`两项真实TCP：52333/52334均读取真实当前初始登记Formula1、动作2364/2365、元素4、根120675/120678。首命中提交真实HP、效果树、S17501，生命周期结束发布S28356；一次首命中耐久扣除，请求阶段不扣。52333安装120675减益；52334经1082交换施受者在自身安装120679增益。
- 连续真实TCP：52333→52334→52333沿用同一个Scene Runtime，后续伤害实际读到ReceivedSpellRate(ice)=3与SelfSpellRate(ice)=3，各施法只扣一次耐久；无实例贡献的120675状态在请求阶段拒绝且无资源消耗。以上两项独立TCP及连续场景合并为同一次最终进程，完整exit0，日志`work/tmp/skill-element-formal-20261010/generic-executor-session-v9i.log`。
- 既有Session八项定向：无主武器、狂斩/重连、实际登记Formula选行、末次耐久、真实购买装备、三段横扫、多目标、非AI目标、源核炮普攻等原有场景全部PASS，exit0，日志`work/tmp/skill-element-formal-20261010/generic-executor-existing-session-v9h.log`。共用执行器/效果图原子性及通知等`SharedScenePlayerTargetSkillTests`最终定向PASS，exit0，日志`work/tmp/skill-element-formal-20261010/generic-executor-shared-v9i.log`。

未运行全量check、全量服务端测试或历史审计。没有改真实账号数据库、更新正在运行的DLL或宣称实机恢复。待总负责人将本次正式接线、装备2043消费者一起纳入统一运行更新，再验证小兔子实机。新测试合入本模块`PlayerTargetSkillSessionTests.Run`，不修改公共测试Program入口。

## 统一运行更新与小兔子实机请求（2026-10-10 09:47）

总负责人已完成统一检查并更新运行服，检查记录见[通用执行器集成验收](generic-skill-executor-integration-20261010.md)。本模块没有重复执行全量检查或重启。实际运行PID37736，DLL为`work/runtime/server/88e52910339949119618212064363d13/Impact.Server.dll`，SHA-256 `2dfe70c7a1ac786b02965cdcb40fabf3a0e0f0a8c4fd5d37577da37fd021f654`。

使用该固定DLL的独立只读业务库探针确认角色2、class mask1048576、主武器110196/实例22：装备76934/宏2043正常消费，没有unapplied项；重新登录后保存暴击伤害已为105，重建仍为105。52333和52334的登记、定义映射与武器资格均通过。SQLite连接为`Mode=ReadOnly;Pooling=False`，读事务回滚，不生成或修改角色资料。施法前后记录分别为`work/tmp/skill-live-qualification-20261010/readonly-result.log`及`readonly-after-live-result.log`。

用户回复“释放过了”，已核对`work/logs/20261010/local-server-093535-025.out.log`，角色2此次实机请求记录为：

- 09:42:59、09:43:00、09:43:01向0xC0000031普攻；09:43:04向0xC00000C2普攻。均进入动作8301、cuts1的开始路径。
- 09:43:03寒霜冰弹52333向0xC00000C2，cast1、动作2364；09:43:04寒霜冰箭52334向同目标，cast2、动作2365；09:43:24再向0xC0000031释放52334，cast3。均进入cuts1的开始路径，没有此次施法拒绝记录；stderr为空。
- 09:43:05及09:43:26分别出现目标离开可见集、客户端清空选择；仅由这些记录不能区分死亡移除和其它可见性变化。

**已确认**运行服接受上述实机请求并进入执行链。**待验证**实机伤害数值、HP提交、冰元素贡献及buff通知实际显示。当前运行日志不输出技能CutCommitted、技能fault队列和S17501/S28356发送记录，`work/captures/`只保存未知入站消息，不能据“started”断言实机效果恢复。只读探针所见耐久仍为100；正式耐久扣除是明确的3%候选概率，未下降既不能证明首命中失败，也不能证明首命中成功。已向用户询问掉血/死亡和仍无效果的客户端表现，尚未以释放请求代替客户端验收。

### 用户实机反馈：击杀与debuff已可见

2026-10-10，用户就上述小兔子普攻、52333/52334施法验收明确回复：“有实际死亡，也有debuff”。结合本次运行身份及请求日志，**已确认此次客户端测试中发生实际怪物死亡，并可见debuff**；先前“buff通知实际显示待验证”在此限度内得到用户实机反馈。原始反馈保留在本聊天，不以服务端started日志代替该证据。

用户反馈未逐次区分普攻、52333和52334的击杀归属，也未提供debuff ID、数值或期限。因此尚不能逐项声明三种攻击均独立验收，或声明52334自身增益、精确伤害/元素增幅、buff到期移除、叠层和重连全部实机通过；这些仍按定向测试证据与待实机边界分别记录。此确认不扩大为全部职业、全部技能修复。总负责人集成报告的客户端验证状态由其按上述实际验收范围同步更新。

## 基础暴击伤害150%的战斗定向同步（2026-10-10 10:42）

用户要求由角色属性模块统一将基础暴击伤害纠正为150%。本模块消费该共享基线，
源核炮装备宏2043继续加5个百分点，装备后为155%；不修改战斗百分比基数100、
显式输入100%的合成用例或暴击算法。该数值为本次本地策略调整，不新增Impact逆向证据。

本模块仅修改`tests/Impact.Server.Tests/PlayerTargetSkillSessionTests.cs`中三个依赖默认值的
源核炮断言：裸装150、装备155、重连155。属性默认值及候选装备baseline provider由
角色属性负责人修改。本次没有新增通用宏实现或修改其他负责人源码。

必要编译0警告、0错误，独立定向进程exit0：`VerifySourceCannonOrdinaryOnly`验证实际当前
110196装备、8301普攻、命中HP和结果通知、一次耐久事务及重连无重复暴伤；
`VerifyGenericIceSkillsOnly`验证52333/52334的HP、效果图、原生buff通知、到期移除及一次耐久；
`VerifyContinuousIceSkills`验证同场景52333→52334→52333继续消费实际冰元素贡献。
日志为`work/tmp/skill-critical-baseline-20261010/build.log`与`session.log`，
独立构建在`work/build/skill-critical-baseline-20261010/`，未运行全量检查或公共测试入口。

**已确认**新源码下上述定向验证通过。**待验证**总负责人集中回归、运行更新及新版本实机数值。
上文09:47固定运行DLL及只读探针的100/105为当时历史实测，保留原值；
本次没有更新运行DLL或真实账号数据库，不能将历史105改写为新版本已显示155。

### 后续统一运行更新已完成

总负责人解除本轮源码冻结，统一更新记录见
[基础暴伤150%的集成记录](generic-skill-executor-integration-20261010.md#后续运行更新基础暴击伤害1502026-10-10)。
新运行PID53828，固定DLL为
`work/runtime/server/3d7f7346eaf54566947d509fa3f8442f/Impact.Server.dll`，SHA-256
`1ec699e76b0593491779da73f2b03c684c785dffa091b33ccfecd0e0c2f683d5`。
本模块依据其统一报告登记，没有重复全量检查、运行探针或重启。

总负责人校正注册组计数为115组，由首次111组通过及公共旧100断言修正后4组定向通过组成，
另1条PASS属于canonical场景内部明细，不计独立注册组。
首次失败保留；固定DLL同哈希只读探针确认21种默认Profile均150，
角色2源核炮装备投影155、无未消费效果且当前HP保持。
探针所见旧保存值仍105，正常重登/装备重建会刷新，不能称已批量迁移或实际重登验收。
证据为`work/tmp/critical-damage150-integration-20261010-e0c86453/runtime-projection.log`。

**已确认**统一运行更新及只读投影，**待验证**新运行版客户端面板、伤害数值与普攻动作。
本轮没有包含武器模型绑定修复；此前击杀/debuff用户反馈仍限定09:35旧快照，
不自动成为本次150/155实机验收。普攻异常继续见
[动作复核](../../validation/ordinary-player-action-review-20261010.md)及
[装备绑定取证](../items/weapon-visual-binding-20261010.md)。

## 普通等级成长后的战斗消费与会话发布

成长负责人已交付普通1..100级当前C_Level来源候选，Profile provenance为
`LocalImpact58NormalLevelGrowthV1`，captured baseline policy为`Impact58NormalLevelGrowthV1`，
SourceClientId等于Level，C_Level来源哈希及原4..9列仍严格校验；
来源及XP事务见[角色成长](../character/character-level-growth-current-20261010.md)。
本模块不把候选成长公式升级为官服确认，不扩大已支持技能rank/Formula/目标模式。

核查确认普通攻防cache、普攻执行器及通用技能伤害已接受具备上述资格的成长Profile，
不需要解除其来源检查。修正两处真实1级门槛：`Hosting/ZoneSession.cs`斧职业怒气注册
改为消费已资格化offensive cache；`Domain/SharedScenePlayerFury.cs`允许普通1..100级，
高于1级还要求cache携带class4当前captured成长policy。未知来源或缺失cache不进入怒气。
技能timing保留Level<100分支，未开放100级以上特殊公式或觉醒处理；
普通等级范围并不自动授权尚未支持的技能。

新增`Hosting/PlayerProgressCommit.cs`及
`ZoneSession.CommitPlayerProgressAsync<T>(persist,publish,cancellationToken)`，
用于将独立奖励消费者接入同一会话与场景状态：

1. 取得session operationGate，要求已入场且会话未关闭。
2. 调用现有`TryCommitPlayerWeaponAttributes`，在scene gate内捕获实际Fury百分比，
   核对数据库Before的Level/CurrentHp/MaxHp与live actor一致，再同步执行persist。
3. persist负责业务资格、防重及SQLite事务；须在提交前验证，
   返回`ScenePersistedHealth<T>(result,hp,maxHp,完整CommittedProfile)`。
   它不能重入scene/session或发网络，也不能提交后再抛异常并期待自动回滚。
4. 场景现有commit路径同步Level、攻防cache/revision、Fury profile和HP；
   会话私有profile也消费同一已提交Profile。
5. 释放scene gate后调用publish，operationGate仍持有，保证同会话消息顺序。
   publish可读观察者状态并发通知，不能重入该session的operationGate。
   返回`PlayerProgressCommit<T>(Result,Before,Profile,Health)`；会话不可用返回null，
   persist失败不执行publish，传输失败不能回滚已提交奖励。

任务模块已有`NativeQuestCommit`可直接映射该persist返回值；
任务/XP事务本身不发送网络。本轮提供稳定消费入口，未替任务模块接全套原生任务RMI，
本人XP/等级/派生/HP编码与观察者通知由真实Host消费者构造，不能仅事后发包而不发布live状态。

活动Fury跨升级的缺口交成长负责人处理：其`CharacterExperienceStore`现支持注入现有
活动装备adapter，`ApplyRewardInTransaction`消费明确的`WeaponAttributePercentages`，
`RegisterQuestRewards`可消费同次scene gate内预捕获的immutable来源。
本模块persist把实际float百分比映射为`new(percent,0,0,0,0,0)`；
不令来源provider再次进scene，也不把未消费的活动效果默认为零。

### 定向结果与待集成范围

新增`tests/Impact.Server.Tests/PlayerSkillGrowthSessionTests.cs`，纳入现有本模块
`PlayerTargetSkillSessionTests.Run`，未改公共Program。真实TCP与独立SQLite夹具：

- class4先用实际51501两次建立活动Fury tier，再以543经验升2级；scene与session更新，
  成长后装备投影仍消费同一活动百分比，tier保留、HP按XP策略补满、两缓存revision递增。
- 源核炮class1048576同场景升2级，保持150基础+2043后的155暴伤；
  两职业升级后既有普攻及51501/52333提交真实伤害、结果通知及一次耐久，重连仍能施法，
  class4重连注册高于1级的Fury owner。
- 失败persist回调不发升级包，数据库、live Level/cache保持原值；
  正常提交发本次XP编码的4个本人包，canonical资料库哈希前后相同。
- 既有`SharedSceneFuryIntegrationTests`与`ZoneFuryRuntimeTests`定向PASS。

最终必要编译0警告/0错误、独立定向进程exit0，日志
`work/tmp/skill-growth-combat-20261010/build-r3.log`、`session-r3.log`。
前两次失败日志保留：重连时怪物返程回血使旧净HP断言失败，实际命中/耐久/结果已提交；
改按本次CutCommitted的HP事务断言后通过，没有修改怪物AI或把返程回血当作战斗回归。
本轮未全量检查、未写真实角色库、未重启/更新运行服，也没有客户端2级实机验收。
下一步由成长/任务消费者组装真实Host及总负责人统一集成；武器动作异常仍独立待查。

### 奖励handler的已持锁入口与提交前校验

任务负责人确认未来`HandleCoreAsync`奖励handler已持operationGate，不能再次调用
自行取锁的public wrapper。现已提取本类private `CommitPlayerProgressCoreAsync<T>`，
保持上述同一scene提交与publish顺序；public入口取锁后只调用此core。
新增pure `ValidatePlayerProgressProfile(Profile)`，验证本角色class、普通等级、
HP上下界/正常哨兵及两cache资格，可在奖励事务SQLite commit之前调用。
任务方`ExecuteWithReceipt`的`validateCommittedProfile`可直接消费该方法，
而非在已提交后才发现无法发布live缓存。

最终r5定向同时覆盖斧的外部wrapper和炮的已持实际operationGate调用core；
两个2级升级/战斗/重连场景及两项既有Fury测试均PASS，进程exit0，
日志`work/tmp/skill-growth-combat-20261010/build-r5.log`、`session-r5.log`，
编译0警告/0错误。r3仍为提取core之前的真实通过记录，r4仅编译；
后续没有重复执行全量检查或更新运行副本。

## 统一快照战斗入口（2026-10-10 后续）

生产环境普攻、自动攻击、目标/范围技能、Fury效果伤害及逐段承伤已归入同一`CombatDamageCalculator.Resolve`。来源属性仅从预编译快照选择一次；范围技能暂存Buff通过同一工厂预览新快照，实际计算输入与来源版本写入技能计划。火焰技能、对火焰目标、技能武器掩码、实际装备类型及Boss/精英类别各有独立条件事实；未资格面板宏继续明确报缺口。

对此前尚未完成的against-target模板映射补充证据：V15 `GetAllMonsterTemplate@0x882F60`把同一raw WORD192同时留在template+0x310指向的原记录并复制到template WORD384。因此`0x985E60`的固定目标属性索引与`0x986890/0x93F1C0`的运行时覆写后属性需要分别供给。当前Impact `0x14120F780`和`0x14045DB40`确认C_Biology原始27/WORD292模板属性，规范库同步改名；不能再将两个不同偏移误判为没有模板映射，也不能把覆写后属性用作against-target索引。样本完整哈希、原始MCP及候选分类边界见[统一战斗接入记录](unified-combat-attributes-20261010.md)。

最终编译0警告/0错误，16组对应模块及直接受影响链路验证通过，包含正式TCP连续施法、升级和重连；31个指定服务端文件及规范库字段复用检查通过。撤销通知延迟时仍从预计算快照切掉到期承伤，后续攻击段保留捕获总量；增加该用例后6组直接受影响链路通过。没有全量检查或运行服更新。

## 2026-10-11：源核炮两招多段修复

用户确认52333/52334官服均有多段；当前运行日志cuts=1。已在共用定时Catalog增加按
Field39模式和原42/46参数驱动的V15 CheckMultiEffect候选展开；当前两招均生成4段，
总伤害仍从统一战斗入口计算一次后分配，Buff只在fhit首段、耐久只在首次命中处理。
不按技能ID修复，也没有把原87=3未经确认解释为段数。
当前字段布局、参考地址、完整哈希、候选时间及原件见
[定时适配补充](player-skill-timing-adaptation-b23-20261009.md#2026-10-11源核炮多段与通用预处理)。
3组定向验证通过，正式TCP两招各四个伤害结果且总量守恒，连续施法的元素/快照仍生效；
没有更新运行副本或宣布实机通过。

2026-10-11 01:11用户要求运行更新后，已加载通过验证的多段修复产物，
旧PID36880替换为37420；新运行目录`work/runtime/server/77a375ce27294ce48748c8a03f62537a/`。
具体哈希、备份与启动记录见上述定时适配补充的运行更新段落。视觉节奏仍待客户端重新进入验证。

01:16用户反馈仍单段，日志确认01:14后运行服已从旧公共构建重启为PID33084，
两招cuts=1。已修正启动入口不编译就复制旧DLL的问题，同步公共构建，
01:20通过正常Task启动为PID36992；运行与公共构建哈希一致，四端口正常。
完整部署回退根因、必要跨模块编译修复、定向结果和运行副本精确验证见定时适配补充，
当前仍等待用户实机核对视觉，不宣布验收。

01:34根据用户面板485及每段过低的反馈修正伤害单位：此前将防御后的单次伤害再次除四。
现在按原39/42/46展开的多次命中使用PerImpact，每段完整伤害；普通Motion切片仍分摊
WholeCastTotal。两个提交分支均复用统一分配入口，Buff/耐久仅首次、死亡后取消不变。
公共构建及3组定向验证通过，正式TCP两招分别4×104=416、4×109=436实际扣血，
5文件reuse通过；精确面板取整及客户端实机表现仍待核对。
当前样本、V15参考边界和测试原件见定时适配补充“01:34：四段伤害单位修正”。

01:35按此前运行更新授权通过统一启动入口更新为PID34228，公共/运行DLL哈希一致，
四端口正常且stderr为空；实际运行DLL另行正式TCP定向验证通过。
运行身份、完整哈希和日志见上述补充。用户需重新连接实机核对每段数值及飘字。

## 2026-10-11：火炙神剑无伤害与目标减速接线

**已确认故障**：用户截图“火炙神剑”对应当前CSpell52336（资源名称“火灵神剑”）。
运行服PID29944的`work/logs/20261011/local-server-160412-476.out.log`中，16:23多次施放
在`effect120763: slot1: command-7020-consumer-unavailable`终止，整个效果/伤害事务回滚。
当前资料链为52336→120685→7011随机子效果120763→7020三个条件子效果120764/765/766。
根效果还有2051移速-10%；此前生物不允许该基本宏贡献，带减速状态的目标也误用来源资格检查。

**实现与候选边界**：7020新增通用类型化执行器，按p1..5顺序执行所有非零子引用，由各子效果
自己的条件决定是否生效，p6原样传给期限入口。此为当前资料驱动的本地候选策略，
不宣称已还原官方7020算法，不等同7011随机选择。条件失败不执行该子，后续真实失败仍整批回滚。
120764/765/766用3107检查施法者的120760/761/762层级，再产生受火焰伤害5/7/9通道；
高阶层级本体另含尚未资格的2203/2215，定向条件测试声明已有层级状态，不代表高阶被动全部接通。
没有按52336或效果ID加入生产白名单、伤害常数或失败后跳过未知宏的回退。

生物2051使用现有`BuffAttributeContributionBridge`、`ApplyBatch`和预计算快照；
只开放已资格的移速通道，其他生物基本属性仍需完整输入计划。目标资格检查独立于施法来源。
巡逻/追击/返程消费本身移动基线乘以快照倍率；延迟tick先积分到预计算有效期，切换后再积分余时。
死亡清理带精确生物incarnation进入同一效果撤销入口，减速来源随之撤销。
带已提交减速的怪物也能继续自己的技能，仍保留未知状态、属性覆写和未消费攻击宏的拒绝诊断。

**证据**：本轮Impact MCP13336核对`game.bin`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
V15 MCP13338核对`ZoneServer`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
V15 DecodeEffectCommand@0x8B46C0的700x分发未含7020；
CEC_EffectNextRandID2Other的CanExecute@0xAF40A0、Init@0xAF58A0、Execute@0xAF4110..0xAF4266
确认其随机列表/施法目标交换/继承等级，但不能充当7020映射证据。
Impact@0x140D95090的7020只用于UI文字查询，也不能充当业务语义。
一次MCP内全指令遍历超时，随后重新检查和限定查询成功，没有绕过MCP或移动IDA数据库。
原件在`work/exports/skill-fire-sword-20261011/`，含身份、当前资料行和反编译/汇编查询。

当前CEnchant V3/63列SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；
CSpell V16/87列SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
原始client_id、宏ID和参数均从规范库/Catalog读取，本轮没有新确认字段语义或修改资料库布局。

验证入口`server:conditional-skill:check`限定本模块及直接受影响的10组。
正式TCP用当前炮武器/8级角色连续三次52336，逐次实际扣血及原生S8941、首次耐久各一次；
同一连接继续普攻。独立移动用例检查真实追击距离、跨5秒到期边界和死亡撤销。
三种条件分支、不消耗随机选择、后续子失败整批回滚均单独验证。
运行更新与最终结果记录于后续段；客户端显示、命中概率和7020候选节奏仍待实机核对。

### 本轮定向结果与运行更新

10组模块/直接消费者定向全部PASS，编译0警告/0错误；10个指定生产文件reuse与修改文件
`git diff --check`通过。日志`work/logs/20261011/fire-sword-build8.log`、
`fire-sword-scoped10.log`、`fire-sword-reuse.log`。早期失败现场也保留：直接改测试JSON等级
缺少新等级构建计划、夹具移除巡逻却遗留非零路线键、高阶被动未实现2203/2215，分别改用真实
成长事务、明确无路线资格及已有状态条件路由测试；没有将这些测试修正当作生产高阶技能接通。

16:45按已有更新授权备份业务库，SQLite在线backup
`work/runtime/sqlite/backups/impact-fire-sword-20261011-164500.db`，integrity_check=ok。
通过正常`server:stop/start`刷新公共构建并启动私有副本，PID29944→36068；
目录`work/runtime/server/42903bdc27d544f7aa028a2a909c7a02/`，公共与运行DLL一致：
SHA-256 `BF52DD6FADF856AD5029A87F585B399418786A8351E5A5560A730C5452908D8E`。
6545..6548四个监听均属PID36068，health=ready，stderr空；启动、备份与身份原件为
`fire-sword-start.log`、`fire-sword-backup.log`、`fire-sword-runtime-identity.json`。
实际运行DLL另复制到独立测试目录复核火炙神剑、炮冰技能多段、怪物技能三个核心组，全部PASS，
独立进程exit0，结果记录于`fire-sword-exact-runtime3.log`。
没有全量检查、提交推送或客户端实机验收；用户需要重新连接核对伤害和减速表现。
