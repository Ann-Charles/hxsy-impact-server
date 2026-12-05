# 品质词条进入装备与战斗贡献（B26，2026-10-09）

## 本地实现与成功范围

用户实机装备商店品质4斧110178后，普攻与狂斩均被非零组合保护阻断。
已替换为真实组合资料消费：四槽各自查当前 `C_ItemCombo.ini`，独立比例与舍入，
加入单件属性后再加强化增量、六品质。武器的暴击、速度、HP、防御、闪避现进入整套属性，
武器攻击仍单独区分主/副缓存。原模板、Parameter85 Lazy和现有物品缓存保持，
组合及效果定义按真实client ID缓存，不在每次攻击重复查询资料。

本轮代码：`Domain/EquipmentQualityCombination.cs`、`Domain/StrengtheningAttributes.cs`、
`Domain/MainWeaponCombat.cs`、`ClientData/ClientEquipmentQualityComboCatalog.cs`、
`ClientStrengtheningAttributeCatalog.cs`、`ClientMainWeaponStrengtheningAdapter.cs`。
未修改MainWeaponCatalog、共享场景、请求入口、协议、运行库或服务进程。

主负责人只读核对后提供的实际保存字段用于隔离测试：110178、耐久100、Quality4；
六品质117/120/117/118/113/113；2165比例0、753比例110、378比例119、末槽0。
对应词条速度先加3、暴击先加4；六品质后单件攻击166、暴击5、速度4。
当前本地一级双手斧基线最终主攻击356、暴击9、速度8、攻击间隔25个十分之一秒；
这是已有本地基线策略上的当前资料/V15候选组合，不宣称官服完整成长公式。
狂斩资格可消费该FinalMagicDamage356；实际释放与伤害由主负责人TCP及实机链路验收。

NPC514的type9/模板需求等级1/组3原生池：类别0有7项、类别1有12项，19项全部可形成资格。
比例0是1.0，不是删除效果。非零原22效果引用仍加入装备效果集合；2085六项百分比、
2091命中沿既有消费者合成。效果等级均为1，同一效果ID多次引用只施加一次，
效果本身不受槽比例缩放。已用当前2101→40111的攻击2%/速度1%验证重复槽不叠加。

## 当前Impact资料与消费证据

### 2026-10-10 四槽范围复核

“四槽”仅指实例 `QualityCombos` 的四组组合引用及比例，**不是武器总属性条数的上限**。
通过当前13336 MCP重新核对下述同一 .58 样本：`140482900` 在 `140482A19..A7F`
将实例组合容器长度统一为4，在 `140482A83..AC3` 分别从 DataItem +68/+76/+84/+92
复制四个DWORD引用，并从+72/+80/+88/+96复制对应BYTE比例。
`1404BE550@1404BE5F2` 消费循环为 `i=0; i<32; i+=8`，确认为四组。
每组 `C_ItemCombo` 可贡献多个数值属性、效果和元素，不能将一组当成一条显示属性。
模板基础六轴、自带效果、六轴品质、强化及其他实例扩展结构与此容器分别处理；
同函数 `1404BECED..BED44` 还有另一结构内最多三个组合效果引用的循环，
未确认该结构完整语义，不能混入 `QualityCombos` 或宣称已经支持全部装备附加机制。
本轮仅只读复核，不修改协议或运行实例。原件：
`work/exports/18.0.1.58_21b311448cd9/weapon-prefix-element-20261010/identity.json`、
`item-instance-copy.json`、`item-composition.json`。

模块game.bin，18.0.1.58，base0x140000000，SHA256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
经13336 MCP身份核对后读取，原件在`work/exports/quality-combo-combat-20261009/`。
规范库来源C_ItemCombo.ini，26列，SHA256
`11951d792f2def95aa7a5843cea40c9075722016d581a93a26937338de1f5569`。
字段字典仍保留原始未验证标记，本批不写规范库；以下独立消费者映射补充到报告。

| 原列 | 当前parser落点 | 消费含义 |
| --- | --- | --- |
| 11..16 | DWORD+112..132，141212E71..141212F19 | getter1412136E0索引0..5；攻击/暴击/速度/HP/防御/闪避 |
| 17 | WORD+136，141212F3D | getter索引15，额外原生属性 |
| 18/19/20 | WORD+138/+140/+142，141212F62/F87/FAC | getter索引6/7/9，额外原生属性 |
| 21 | WORD+144，141212FD1 | 攻击属性；1404BE6B3..6C0的非零写入实例+344 |
| 22 | vector+152，141212FF1..14121301C | 当前1404BE68A..6AE取首效果，按ID插入等级1 |
| 25/26 | DWORD+184 / WORD+188 | 本投影尚无独立消费证据，非零明确拒绝 |

当前`1404BE550`先在`1404BE5F2..6C0`遍历四槽；比例为0用1.0，
否则`f32(byte *0.01)`；逐槽逐索引 `A[i] += lroundf(f32(source[i] * ratio))`。
强化随后加入模板主属性增量，不能对已加词条的主属性再强化。
六品质在`1404BF0D7→1404BADC0`作用于该缓存，详见此前品质报告。
`1404B6A00`按effect ID存最大等级，所以不能将同一效果多次叠加。
各组合贡献保存实例槽、比例、原定义、数值贡献与来源，元素单独保留。

## 元素规则与主负责人集成接口

原21不是可以丢弃的装饰字段。2165..2170为攻击属性1..6；2165=1。
按当前四槽顺序，最后一个非零原21覆盖单件攻击属性；零不清除前面的非零值。
`StrengthenedItemContribution.AttackAttribute`、`MainWeaponAttributeContribution.AttackAttribute`、
`MainWeaponCombatCapability.AttackAttribute`保存该结果；坏掉的武器能力为0。
`MainWeaponCombatCapability.CandidateOrdinaryAttackType`保留V15的1或0x08000001候选值，
不能未经当前协议映射直接当作任意结果字段写出。

V15本批核对独立13338端点：ZoneServer，base0x400000，SHA256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
`CCloneItem::GetAttackAttr@A87AC0`读取实例WORD+192；
`CPlayerFactory::MeleeAttack@57C370`的`57C969..57C983/57CA17`：
攻击属性1..6时选择0x08000001，否则1。该分支选择表现输入，不能自行加20%普攻伤害。
反编译该factory失败，已从同一MCP补汇编，原件`v15-melee-element-call-asm.json`。

`CalculatePhysicalAttributeDamage@982760`读取的是目标装备/生物攻击属性，
再取攻击方相应增伤/固定通道；既有当前普通生物空效果资格中这些通道为0。
因此仅武器元素1不会改变已支持的普攻数值；有元素增伤/抗性效果的家族需额外输入，不能视为空。
`IsSpellAttributeMatchEquip@985D70`比较主/副武器属性和技能属性；
`CalculateMagicAttributeSkillDamage@985E60`仅在技能属性1..6匹配时进入武器参数增伤。
当前51501原35/36/37=0已由B23映射，技能属性为0；不会由风元素武器引入匹配加成。
本轮只开放上述普通空元素效果和51501子链，元素技能仍需要其实际属性、参数与效果输入。

主负责人负责现有普攻表现字段到当前线格式的接入，以及其独立TCP/实机链路；
本报告与能力字段提供元素输入，不改其协议/场景文件。

## 剩余明确边界与验证

原生额外属性索引6/7/9/15非零时返回具体未映射索引和值；攻击属性>6明确拒绝。
原22未知宏保留UnappliedEffects，不能忽略为0再放行战斗；时效效果仍需生命周期。
非零原25/26明确拒绝。当前514的19项这些通道均为空且无原22效果，成功范围无需跳过任何未知量。

使用work/tmp独立运行器，真实定义及上述保存值转为内存输入，未修改真实实例。
验证记录`work/tmp/quality-combo-combat-build.log`、`work/tmp/quality-combo-combat-short.log`；
覆盖19项原生池、真实110178资格及贡献、元素保留、重复重算、+1独立模板强化基值、
非零百分比效果去重、坏耐久移除及既有强化持久化/Session回归。
最终构建0warning/0error，三个短检组均通过；限定文件格式verify及diff检查通过。
主负责人并行增加schema10下线位置后，强化迁移fixture补删除character_locations再降版本，
该迁移及Session短检已重新通过。未运行全量阶段检查，未替代主负责人的真实TCP/实机验收。
