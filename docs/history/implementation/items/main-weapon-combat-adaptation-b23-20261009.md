# B23 实际双手斧装备、攻击输入与原子耐久

> 2026-10-09 文档校正：本页当时“待主链集成”“未接范围技能”等交接已部分由[B23](../combat/four-request-chain-b23-20261009.md)与[B28](../combat/combat-live-fixes-b28-20261009.md)推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见[全模式巡逻](../scene/scene-patrol-all-modes-adaptation-20261009.md)。

已接入当前普通装备 group0/slot5 的 type9/part9 双手斧，提供真实武器模板、实例、普通攻击与技能武器资格，以及耐久归零的属性事务。规范资料库中的未强化10002可装备，具有当前固定40003效果；没有通过要求“武器无效果”排除实际初始武器。实机待验。当前最终基础属性仍使用本地已有一级职业4策略；这不是已经恢复全部官服成长／点数／效果转换公式。

## 样本与来源

- Impact `game.bin`，base `140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- V15 `ZoneServer`，base `400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，仅为业务候选参考。
- 当前资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 开始本主题按规定检查13336／13338，并由每份MCP查询断言实际模块、base与完整输入哈希。未移动IDA数据库。
- 运行定义只读查询 `work/runtime/sqlite/impact_client_18_0_1_58.db`；原始资料未另建运行副本。
- 当前原件目录 `work/exports/18.0.1.58_21b311448cd9/player-weapon-chain-b23-20261009/`；V15原件目录 `work/exports/v15-server_ff7e039fe330/player-weapon-chain-b23-20261009/`。

部分早期大批量 `py_eval` stdout 被MCP裁短：`current-family-next.json`、`v15-recover-effects.json`不作为完整函数原件。后续精确函数／窗口查询另存新文件，下述结论仅依赖实际可读部分及精确补读。

## 当前结构和消费者

| 项目 | 当前证据 | 适配 |
| --- | --- | --- |
| 原类型9、部位9 | `1411E6360`解析列9／10→+376／384；`1404ABEF0→140346990`按主副武mask选槽 | `ClientItemCatalog`允许该武器真实group0 slot5，保留最大等级与已有资格条件 |
| 武器职业mask | `1404B64E0` type9→4；`14034AA60`读取PlayerData+1960／1964 | 现一级class4主武mask4，不扩展副职业状态 |
| wave、射程、时钟 | 列38／39／40→definition+584／588／590；`1404822C0`复制到clone+272／268／260，射程乘100 | 当前10002为wave0、range2、interval26；非零wave保持待接入 |
| 模板六项属性 | 列41..46→+592..612；`1404F95C0`按clone及实例倍率累加 | 当前10002攻击142，其他五项为0；新实例贡献接口保留强化扩展点 |
| 主副显示缓存 | `140C8CCA0`把part9武器按主副classmask分入窗口+2380／2384；`140C7FE00`case8／9分别使用该两项；S8825映射见B19 | 主武final→Derived72，副武final→Derived76；本分支实际读取slot5主武 |
| 实际动作family | `1403558D0`读取definition+376→`140356D40`：type9→family3，写manager+440／444；`1414CBCE0[3]=1320` | 有效实际斧动作1320；不能用type−7猜1220 |
| 原生动作切片 | 当前四种身体KFM、Motion资料接口；`TryCreateQualified`独立给actionId与range | 短检查使用真实g.kfm的1320登记与timeline，未发明动画切片 |

初始10002列54的最大耐久100，rawStack列28为0，17962的field56使用耐久。实例quantity必须1，本批当时field58尚未命名，后续[B27](../../research/impact/client-entry-durability-crash-b27-20261009.md)确认耐久实例Field58为最大耐久；随机品质/词条和强化贡献后续分别见[B26](../combat/quality-combo-combat-adaptation-b26-20261009.md)及[强化集成](main-weapon-strengthening-integration-b23-20261009.md)，未供应已证贡献adapter的输入仍资格失败。

当前C_Item SHA-256 `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`，C_ItemMall SHA-256 `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`。读取顺序与现有ItemCatalog一致，先商城同键再普通物品同键。

## 固定效果与强化参数

当前 `C_Enchant.ini`（63列，SHA-256 `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`）保留四组 kind＋六参数。10002的原列23引用40003：原宏2085第二参数3，当前名称“雙手斧特性01”，描述“暴擊值提高3%”。本适配把这个已知固定属性贡献纳入最终critical，其他未知宏不静默忽略。

原列34..37引用40031／40032／40033／40034；当前原名及描述分别为强化+5／+10／+15／+20。保留typed里程碑定义与六项百分比、命中百分比；现成功资格为StrengthLevel0，因此这些参数不激活，不把40031的HP或后续命中奖励当作初始常驻效果。

当前这里没有宣称已经找齐2085通用macrofactory／全部客户端效果执行器。仅已知初始固定critical资源语义参与本分支；通用强化里程碑触发、HP／防御／闪躲／命中缓存贡献与其他效果交给独立适配。V15 `CEC_AttrBase.Init@AC8FF0`／`Execute@AC8A40`解释百分比与固定属性累加，但旧结构和消息不充当当前宏注册证据。

## V15业务候选与本地基础策略

`GetMeleeDamage@A1FF20→MeleeDamage@9822B0`正常玩家明确选slot5，武器clone攻击加EQAttack后调用GetAttack。`MagicDamage@982360`是按技能weapon mask选择实际武器攻击再合EQAttack，不能无条件复用普通伤害；当前只有一个合格主武、没有副武／转换，所以本分支两条计算的结果相同。

本地已有一级class4基线Damage1／2=190、critical=4、speed=4。候选组合实际10002：主190+142=332，副190，critical=Round(4×1.03)=4。其基础部分仍是明确本地策略；尚未映射的成长表／属性点加权／转换／宠物贡献不被声称完整移植。

新`PlayerSkillAttackComposition`保留main／sub／critical／speed在百分比前的当前基础＋实例贡献，以及NativePercentages与ActivePercentages。`ComposeSkillAttacker(cap, extraAttackPercent)`从此基数合并额外R，避免对已取整final重复乘百分比。调用时extra是加在已捕获active百分比上，desired Fury总R可直接通过`TryCreate`／`TryRecalculate`的active overload供给。

当前此局部基础策略采用明确float32顺序 `value * ((100f + percentage) / 100f)`，之后RoundAway；例如332+5%=349、190+5%=199（float32中间值约199.49998）。V15 `Attack@97EF00`更完整的定点累加还包括未映射的成长／点数／转换基数，不能由本地已局部final190倒推，也不以数学预期200强行替换此候选步骤。完整固定点公式适配和实机差异仍需后续合成模块。

V15 `RecoverRate@986F90`低等级Demand=`(level²+30)/20`，速度÷Demand后夹0..50；`AttackSpeed@981970`将主武间隔乘`(100−RecoverRate−effect)/100`并按V15Round／min5。当前speed4、lv1、interval26得到25 tenths，写当前S8825 +60独立时钟，不把面板“速度4”当攻击时间。

`CheckWeapon@A99730`按技能mask先副武再主武、type−7位及signed-word耐久>0，再检查等级。当前51501／51502 mask4需真实有效type9，空武和零耐久不豁免。

`CheckDecWeaponDurability@981AF0`使用signed16(trunc(P20))>Random100；`DecreaseWeaponDurability@57D740`在普通攻击命中随机之前调用。当前C_Parameter缺原key20，构造的默认3是V15已确认候选，显式集中参数，不能把缺值当0。即使本次最终miss，也已经进行该耐久概率处理。

`GetWeaponItem@9CC950`、`GetWeaponItemForAction@9CCD10`明确signed-word耐久≤0返回null。最后一点归零：本次计划保留资源前已选的1320／range／timer，结果使用资源后主190；未来攻击使用无有效武器动作1020、已有本地default clock20及当前P85默认射程。技能武器资格失败。

## 接口与事务

- `Domain/MainWeaponCombat.cs`提供真实definition／instance能力、skill mask资格与`IMainWeaponContributionAdapter`。通用流程不按每个物品ID写攻击代码。
- `ClientMainWeaponCatalog.TryCreate`供应最终普通attacker、独立MagicDamage、SourceCache、ActionId和EffectiveBaseRange。`TryRecalculate`也处理卸下／零耐久，保留当前HP、金币和其他profile字段。
- `PlayerWeaponResourceStore.Recalculate`在新鲜库存／profile事务内保存派生缓存，供root装备成功／登录挂钩使用。
- Catalog与ResourceStore均支持explicit `activeAttributePercentages`，由效果生命周期适配器在同scene gate读取新鲜快照后供应。此接口不意味着Fury效果已自行接入；默认null仅为当前无active属性效果分支。真实Fury适配需每次装备／普攻／技能资源重算和到期都读取效果快照，不能只改一次profile。
- `CommitOrdinary`同一SQLite写事务重验主人、exact instance/slot/template/durability、完整offensive cache与clock，然后服务端Random100判定扣1。库存和零耐久属性一次提交，JSON只patch所需派生字段，未知字段保持。
- 返回receipt包含Before／After库存、Profile、新Attacker／SourceCache能力与变化标志。root负责17962格位、8825属性发布和Shared planner接入；本文不替代最终hosting集成结论。

装备格位移动当前由既有InventoryStore事务执行；重算挂钩另开事务。普通耐久及其属性撤销在同一事务中。若后续要求穿脱本身与全部属性单事务，需要扩展既有MoveResolved提交接口，不能把两个先后事务写作同一事务。

## 验证与剩余范围

`MainWeaponResourceTests.Run`及独立 `work/tmp/main-weapon-b23-check/MainWeapon.Check.csproj`通过：当前规范10002／40003／四参数读取、真实group0 slot5移动、实际1320 KFM/Motion切片、普通／magic332、last durability库存／属性一起归零、零耐久技能资格失败、未来默认动作及射程、未知JSON／金币保留、旧capability拒绝且库存不变。日志在当前原件目录 `main-weapon-short-check.log`。服务端编译零错误／警告。

所有写入仅针对独立合成测试角色和测试数据库；没有给真实账号发武器、修改真实业务数据、重启服务或称实机通过。成功scope仍为当前normal一级class4、plain type9/part9、已知critical固定效果；其他职业、强化实例、副武、非零wave、额外转换和效果仍需各自映射。
