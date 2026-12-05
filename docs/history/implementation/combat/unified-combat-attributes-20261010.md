# 统一战斗入口与条件属性快照

日期：2026-10-10。负责范围：技能、Buff及战斗计算，包含本任务必要的场景资料、属性出口和字段迁移。

用户后续明确：V15主要作为参考，不要求完整复刻，伤害计算以合理性为主。后续公式设计可统一倍率、上限和随机边界等本地规则，不把V15数值细节当作不可调整约束；当前Impact字段、单位与条件含义仍依据当前资料。本文下面的现行候选公式是本批源码实际行为，尚未因该取舍说明而修改。

## 实现

所有生产环境普攻、怪物自动攻击、目标技能、有序范围技能、Fury效果伤害与逐cut承伤都经 `CombatDamageCalculator.Resolve(request, random)`。五类封闭请求保留各分支输入和结果类型；旧计算策略改为internal，只有定向数值验证可通过friend assembly直接访问。signed32取整、限定RNG读取和伤害切片复用公共实现。复用检查禁止其他生产文件直接调用旧计算策略。

统一入口不改变事务、武器磨损、冷却、命中事件或HP权威。三种已有候选公式的float32运算顺序及命中/暴击等号边界仍分别保留；玩家普攻没有怪物/技能的25%系数下限，技能暴击乘法也不能替换成普攻的64位整数乘法。效果伤害不额外判命中，Fury承伤在每个cut读取当前快照，不重新随机伤害。

最终攻防值继续来自 `ReadPlayerAttributes`/actor的同类型快照。条件通道由贡献生产者在发布时汇总；伤害入口只选择已汇总通道，不读装备词条、宏原文或Buff来源逐项累加。基础六轴及已进入Core的命中/暴伤不再叠加。

属性定义增加 `CombatRole`，明确公式槽位，独立于名称、单位及条件。现有Buff元素通道及Fury两种承伤mask注册到已有V15候选槽位。定义有条件/名称但没有公式槽位时拒绝计算；不能把266个尚未资格的面板项用统一总增伤乘法自动开放。

条件彼此独立：

| 条件 | 输入 | 规则 |
| --- | --- | --- |
| SkillElement | 当前技能/效果属性码 | 火焰技能只选自己的元素通道 |
| TargetAttribute | 当前普通生物不可变模板属性 | 对火焰目标通道不从本次技能推导，也不随运行时覆写切换 |
| SkillWeaponMask | 当前技能原始武器掩码 | 按bit交集选择，区别于实际装备；支持多武器技能 |
| WeaponType | 实际装备原始Item类型 | 泛型技能适配器显式供给，不反推技能武器族 |
| TargetCategory / AttackerCategory | 场景模板类别分类 | Boss、精英及普通生物分开；缺资料保留未知 |
| TargetWeaponType / WeaponSlot | 对应权威生产者提供 | 当前无完整提供器的分支不猜测 |

所需事实缺失、属性快照过期、源诊断未清或公式未映射都在RNG之前失败，诊断包含属性ID、来源、效果ID和宏槽位。已确认且条件不符的通道才为0。角色lease、装备/Core版本仍沿用场景校验，已算好的多cut总量保持捕获值。

技能结果及场景计划保存实际选中的计算输入和来源快照Actor/Generation/Revision；已选过来源通道的输入拒绝再次叠加。仅承伤通道改变而防御核心不变时，统一快照刷新更新已捕获自动攻击计划的目标版本，使剩余cut继续使用原总量，每段读取最新承伤快照；包含预编译到期先于生产者撤销通知的切换。防御核心、工厂Generation或角色lease变化仍使旧计划失效。无活动Fury承伤通道时直接保留原始整数cut，避免float32乘1改动大于2^24的奇数伤害。

## 范围技能暂存快照

`PlayerAttributeFactory.PreviewBatch` 使用与真实工厂相同的定义、来源顺序、校验、到期时间线及Core编译器，准备事务内不可变快照，不修改真实台账或发布版本。来源相同直接读取现有快照。`CandidateCombatEffectExecution` 在暂存Buff变更后更新这些快照，下一目标直接读取；没有按每次伤害重扫宏或贡献。生物元素缓存也改为Start/清除时编译，读取直接返回缓存。

来源的元素率、对目标属性率、暴击率和暴伤只有快照入口消费一次。生物承伤和运行时属性覆写由同一暂存效果生产者供应。后继目标/图/属性编译失败时，暂存来源、效果、HP及Buff通知都不发布。旧数值适配器必须提供来源通道未重复包含的baseline；不能同时从效果ledger和工厂读取同一来源。

## 当前资料与字段：已确认

Impact `game.bin` 18.0.1.58，base `0x140000000`，SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本轮开始分析前检查13336 MCP，py_eval断言模块、base和完整哈希。

规范库先查source_tables、source_layouts及field_dictionary：C_Biology V.11，71列、27006行，文本SHA256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`，resource_hash `ff79b814adfad478`。原始7已登记category_raw；原始27此前还保留匿名列。

当前parser `0x14120F780`，局部汇编 `0x14120FF5B/0x14120FF65` 及反编译的连续reader确认原始27读入WORD292 (`0x124`)。getter `0x14045DB40` 先读actor WORD848，FFFF时依次取alternate WORD460或biology模板WORD292；原始27因此命名 `template_attribute_code_raw`。只确认模板输入名称/布局，不把V15伤害公式记为当前客户端算法。

该字段在语义注册、导入字典和原子DDL迁移同时登记；保留原始序号、原文、client_id/key和来源。专属Catalog读取仍按规范字典还原原始数组，解析器保留非法WORD/重复ID诊断；正式技能适配额外要求准确的当前游戏/索引/表文本哈希。场景加载复用专属Catalog预载模板属性及类别，伤害时不查SQL。

原始MCP：`work/exports/impact58_21b311448cd9/combat-snapshot-20261010/`。初次局部py_eval出现局部作用域NameError，已以固定作业复读并核对stderr为空；失败输出不作为证据。

## V15样本候选与新的调用链证据

独立13338 MCP检查通过，实际模块ZoneServer，base `0x400000`，SHA256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。当前资料映射完成后按项目授权接入候选逻辑，尚未声称官服Impact算法一致。

- `CMonsterTemplate.IsBoss@93E210`：template WORD48为4或11。
- `CMonsterTemplate.IsElite@93E230`：template WORD48为3或10。
- `CBiology.GetMonsterType@94AB60`：actor+0x688指向template，读取WORD48。
- `CBiologyDBO.GetAllMonsterTemplate@882F60`：raw biology query指针v7同时写template+0x310；raw WORD192复制到template WORD384。此前只看到两路偏移不同，本轮补齐同一原始属性输入的复制关系。
- `CalculateMagicAttributeSkillDamage@985E60`：actor+0x688 → template+0x310 → raw WORD192；这是对目标元素率的固定索引。
- `CBiology.GetAttrType@93F1C0`：actor DWORD0x870不是-1时用运行时覆写，否则取template WORD384。`986890`同元素减伤使用此getter。

因此普通biology无alternate模板的候选分支可以从当前模板原始27供给AgainstTarget索引，但同元素匹配须独立经过运行时覆写选择。覆写从火变冰不能把对火目标通道改成对冰目标；0是物理，FFFF只表示取消覆写。对目标元素率的V15分支只应用1..6；物理目标0不套元素率。

原始MCP：`work/exports/v15-server_ff7e039fe330/combat-snapshot-20261010/`，包含具名谓词、template loader选取行、getter及增强伤害函数。另一次对BD1A80的复核未给出可用反编译，不作为源字段映射证据。

## 验证与交付边界

定向入口：`uv run --frozen task server:combat-attributes:check`。范围包含统一入口、既有三种数值公式、Fury、Buff/快照、普通/自动/范围技能、当前条件效果、场景资料、语义DDL及正式技能TCP链；不运行全量check或全量服务端测试。

最终独立编译0警告/0错误，16组定向验证全部通过。首次TCP链发现场景计划还记录未选择通道的baseline，虽然实际伤害已经消费快照，记录与实际输入不一致；修复为保存结果的实际Inputs和快照版本后，原断言未放宽，连续技能、实际来源/目标元素、一次磨损、升级与重连全部通过。新增承伤逐段用例在伤害11切为3/3/5后加入并移除Fury通道，HP依次100→97→95→90，后续cut没有重新随机或被版本切换取消。

日志位于`work/logs/20261010/`：初次16组`combat-attributes-final.log`保留失败记录；修复编译`combat-attributes-repair-build.log`，修复后直接受影响的3组`combat-attributes-repair-scene.log`、9组`combat-attributes-repair-core.log`及正式TCP链`combat-attributes-repair-tcp.log`全部通过。后续把仅承伤通道变更的计划保留移到统一快照刷新处，增加撤销通知延迟时到期切换用例；`combat-attributes-expiry-build.log`编译0警告/0错误，`combat-attributes-expiry-scene.log`6组直接受影响链路通过。未被修复影响的语义DDL、场景资料及当前条件效果3组沿用首次通过结果。逐组对应见`combat-attributes-test-summary.json`。31个指定服务端文件的`server:reuse:check --database`通过；新增5个服务端文件定向空白格式检查通过。

规范库通过`client:fields:rename`原子改名1列。迁移前后27006行的id/client_id/client_key/source_row/raw_text及原始27值有序摘要均为`ae9e7a9e3bc7eef5f5426bc180088e7ba0de1678b00b039072588fc261a28087`，原始source_payloads文本SHA不变。验证文件为`combat-snapshot-biology-before.json`、`combat-snapshot-biology-after.json`，迁移日志`combat-snapshot-field-rename.log`。

尚未资格的武器/类别面板宏、穿透、特殊技能组等继续报告缺口，不能据本轮条件框架宣称所有属性都生效。本轮交付源码和规范资料字段迁移，不更新运行服或重启游戏服务。

## 受击方属性与共同承伤链研究（2026-10-10）

用户要求先核对怪物基础、抗暴、减伤及自身Buff，设计同时消费攻守双方属性的统一受击链。本节为只读研究及后续设计，不表示下列新增承伤能力已经实现。

### 当前资料与已有消费者

规范库只读查询先核对dataset、source_tables/source_layouts/field_dictionary。Impact游戏与索引哈希仍为本文上面的完整值；C_Biology仍为V.11/71列/27006行、文本SHA`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。字典目前命名确认的是6/name_base、7/category_raw、27/template_attribute_code_raw；已读布局和V15候选业务不能自动提升其他匿名列的语义状态。本节没有迁移字段。

当前场景加载和既有候选基础消费者供给：等级原9、攻击18、暴击值19、恢复20、HP21、防御22、闪避23、暴伤25、命中26、模板元素27及AI原28。17为普攻间隔候选。暴击值不等于抗暴；防御换算减伤不等于全部条件承伤；V15默认生物暴伤130%也不是目标的暴伤抵抗。模板基础输入与动态最终属性须分开。

当前C_Enchant V.3/63列/68061行，文本SHA`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；T_Enchant_cn V.3/6列，SHA`757a3c1debe9446e3e436b97df070b439e170594c20ef8ccd685db8300fda6f3`。按原始client_id连接得到以下实际定义样例，属于整类宏研究证据，不能变成按ID放行代码：

| 来源示例 | 当前文本与原始宏 | 可确认范围 |
| --- | --- | --- |
| effect111495，细胞修复 | 被爆机率降低15%；2042参数-150；与152347的60/提高被爆率6%交叉 | 受击方有带符号的被暴击率修正；不是攻击方暴击值 |
| effect62802，索尔的点心叉 | 受到敌对玩家的爆击伤害降低25%；2044参数-25、3 | 存在暴伤承受修正及攻击者条件；第二参数的正式通用选择器仍待接入 |
| effect147183，雷星辉光 | 雷电承伤提高10%、受到爆击伤害提高10%；2059参数3、10及2044参数10 | 元素承伤与暴伤承受是两个通道 |
| effect111494→111495/111496 | 受暴击后20%触发自身细胞修复，叠层后防御提高并清除状态；2148、7011、3103、2085等 | 自身触发、抗暴、叠层、防御与清除属于生命周期链，不能简化为恒定减伤 |
| effect97856，极寒枷锁 | 抵挡伤害次数护盾；2069参数50、100、97857、50、97858、10 | 次数护盾与耗尽后的事件状态存在，不能当作普通百分比减伤 |

这些定义存于所有实体共用的效果表；不据文本或ID范围断言它们都绑定了某个Boss。当前C_Ai是V.3/48列，SHA`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`；出生效果、AI技能及阶段到当前字段的完整映射仍有缺口。本节资料原件、完整字段字典和有界样例在`work/exports/impact58_21b311448cd9/received-combat-20261010/`，只读统计脚本在`work/tmp/received-combat-20261010/`；没有另建运行资料源。

已有场景效果实例支持player/biology身份、图标、层数、元素承伤及覆写。缺口是`TryCommitCombatEffects`目前只把player来源送入属性工厂，怪物防御/闪避仍来自静态候选target profile；因此Boss防御Buff、抗暴和通用减伤尚不能据已有图标宣称进入最终攻守快照。Boss主动自施法还依赖出生/AI/阶段事件链，也不由承伤入口自动产生。

### V15共同承伤处理：已确认

本轮开始前13338握手通过，实际ZoneServer、base0x400000、SHA`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。每个py_eval重复断言身份；通过MCP查询call refs及局部汇编，不使用其他端点或数据库读取替代。

生物`CBiology.GetHurt@0x9441F0`在`0x945009`、人物`CCharacter.GetHurt@0x9C8E80`在`0x9C9439`调用共同的`ILifeEntity.OnEnhanceDamage@0xA34BB0`。调用时this为攻击者，pDefender为受击者，传入同一damage引用及伤害类型；公共函数读取双方效果属性与伤害类型修正，然后回到各自GetHurt的受伤处理。不能将V15描述成只有一个实体专属扣HP函数，也不能把共同增强固定放在GetHurt外部再无条件执行一次。

DOT也有调用：玩家IndexAttcckDOTDamge@0x9889A0中的0x988AA7、怪物版本@0x988BC0中的0x988C2E。本轮仅证明调用点存在，不臆测完整防重复状态协议。自有统一实现必须标记已应用阶段，避免同一伤害在DOT计算和最终受伤时重复减伤。

公共增强含CEnchantMgr回调、攻方伤害类型修正、守方同类及条件承伤修正、下界/上限与最终取整。`CalculateMagicCriticalRate@0x984FA0`读取守方效果浮点+168（参考AttrRate20），并在随机暴击前加入概率修正；暴击抵抗不能等暴击已判定后仅在扣HP处处理。既有`CalculateMagicCriticalDamage@0x982970`证据保留守方倍率修正。本轮生物/人物GetHurt与暴伤函数完整Hex-Rays失败，未将失败输出当作完整控制流；共同增强、暴击率函数、具名调用引用与局部汇编有效。

V15 `CAI.CheckSpellRandomTarget@0xA76120`在没有当前目标的相应分支取owner自己的对象ID，`DetermineAutoSpell@0xA76690`按自身HP比例选阶段并进入CheckUseTimingSpell。结合既有CheckUseSpell的共享施法工厂调用，说明自身目标与阶段技能应复用效果执行器；不据此宣称当前所有Boss已经自动自施Buff。生物还有GetTemplateMaxBloodArmor@0x94ACB0、GetMaxBloodArmor@0x94AF30及次数/吸收相关效果能力；当前对应字段、容量来源与事务消费尚需独立映射。

原始MCP位于`work/exports/v15-server_ff7e039fe330/received-combat-20261010/`。第一份名称查询因py_eval局部作用域失败，fixed作业成功，失败原件保留；原始GetHurt反编译失败后，通过MCP call refs和局部汇编完成共同调用核对，没有绕过MCP。

### 后续统一受击入口的边界

沿用一个战斗计算入口，内部在暴击裁定前同时读攻守双方不可变快照及本次攻击上下文；人物和怪物提供各自基础核心，共用条件通道、Buff完整来源替换、版本与期限机制。怪物无装备时应明确标示无装备，不伪造玩家主副武器缓存。

本地公式可采用：最终暴击概率=攻方基础概率+适用暴击加成-守方抗暴，最后限幅；暴伤倍率独立结合攻方加成与守方暴伤抵抗；防御、元素/武器/实体条件承伤按明确阶段处理。当前文本中的负被暴率贡献须统一规范为抵抗量或signed delta，不能相加后又重复扣一次。V15数组下标及上限顺序不直接充当Impact字段或本地必须复刻的公式。

每个实际命中cut统一接入承伤、护盾/吸收状态及共享HP事务，再发布真实损伤、受击/死亡事件；护盾余额和次数是可消耗状态，不是静态属性数值。已捕获总量保留，暴击不逐段重抽；允许切换的承伤通道在实际cut读取最新快照，明确记录快照版本和已应用阶段。Boss自身Buff应由通用效果生命周期更新同一个怪物快照，添加、叠层、到期、清除及脱战/重生按其定义处理，不能新增Boss ID专例。

本节仅只读资料/源码核对和规定MCP研究、文档纠正；没有修改战斗实现、运行数据库、服务进程或启动全量检查。
