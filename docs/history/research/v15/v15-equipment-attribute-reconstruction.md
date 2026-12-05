# V15装备属性合成算法还原 B01

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

日期：2026-10-08。V15普通装备已经包含通用的单件属性重建、穿脱贡献、指定项强化、
套装阈值及装备效果处理；当前C#实现完成了格位事务和实例强化保存，但尚未接入这些属性消费者。
本轮恢复下面列出的算法，供当前Impact实现参考，不修改服务端或资料库。

## 样本与验证边界

| 项目 | 身份与来源 |
| --- | --- |
| 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip` |
| ZIP SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 参考模块 | `work/database/v15-zoneserver_363784bd6787/ZoneServer` |
| ZoneServer SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| image base | `0x400000`；下文使用该样本VA，RVA为VA减去base |
| MCP | 显式 `http://127.0.0.1:13338/mcp`；`ida:check -- --port 13338`成功 |
| 当前Impact game.bin SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前packageindex SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前资料 | 只读 `work/runtime/sqlite/impact_client_18_0_1_58.db` |

本轮全部IDA读取使用项目`ida:read -- <job> --port 13338`，健康状态、输入SHA和查询原文归档在
`work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/equipment/`，以下称**B01 raw**。
其中`health.json`、`input-sha256.json`绑定实际会话。
未修改IDB、名称、类型或patch，未直接读取IDB文件，未执行参考程序。

反编译的大函数按小页读取：`InitAddAttr`835行、`UpdateCloneItemAddAttr`818行、
`NotifyRefreshAttr`245行、`Defence`224行均已有覆盖全部行的分页；本轮结果无
`_meta.ida_mcp.output_truncated=true`。`RefreshEquipSet`反编译在`0x9E54D9`失败，
其完整汇编已补读。可读`.cpp.txt`/`.asm.txt`是对应MCP结果的派生产物。
`RefreshEQAttr`反编译错将`is_add`当作`this`传给效果函数，
`argument-and-strengthen-windows.json`中的`0x9EA0B4/0x9EA148 mov rdi,this`已纠正这一点。

依据[服务端参考约定](../../snapshots/20261016/project/server-reference-policy.md)，下文算法为**V15已确认 / Impact候选策略**。
协议、属性键、数据ID、枚举和原始布局仍使用当前Impact依据；旧版22项数组和结构偏移用于复核原代码。

## 已确认的普通调用顺序

| 函数VA | 实际职责与关键调用 |
| --- | --- |
| `CItemFactory::Equip 0x49BCB0` | `0x49C973`调用装备变更刷新 |
| `CCharacter::RefreshEquipChange 0x9EBFF0` | 卸下旧贡献；`0x9EC15F`重建新件；`0x9EC171`加入新件贡献；`0x9EC186`重算装备分；`0x9EC1FC`通知属性 |
| `CItemFactory::UpdateCloneItemAddAttr 0x4A9DA0` | 按模板、实例词条、强化和附加参数重建单件属性与效果集合 |
| `CCloneItem::InitAddAttr 0xA89090` | 清空旧单件缓存，复制普通模板或适用成长档属性及效果 |
| `CCharacter::RefreshEQAttr 0x9E9F70` | 判断生效条件，调用属性、效果及套装增减 |
| `CCharacter::RefreshEQBonus 0x9C8560` | 22项整数贡献增减；武器类跳过两项，移除后下限为零 |
| `CCharacter::RefreshEQEffect 0x9E5130` | 通过效果工厂施加/移除装备效果 |
| `CCharacter::RefreshEquipSet 0x9E5400` | 按变更后的件数，增加或移除对应阈值模板 |
| `CCharacter::NotifyRefreshAttr 0x9E7160` | 重新调用属性getter，处理当前/最大HP并下发派生属性及点数 |

入口及装备分调用证据复用`work/exports/v15-server_ff7e039fe330/implementation-audit/items/`
中的`refresh-equip-change.json`、`refresh-equip-change-tail.json`、
`refresh-equip-full-and-item-spell.json`和`equipment-attribute-getter-calls.json`。
本轮新增内容集中于实际数值消费者，而非仅恢复调用名字。

## 单件属性重建与强化

### 基础属性和附加词条

`InitAddAttr`先清空/初始化单件缓存中的22项signed int32和效果集合。
普通模板分支`0xA895A8`支持IsA返回值`0/1/6/12/14`，
将模板`+0x30..+0x87`的88字节复制到缓存`+0x40..+0x97`，并复制效果映射及尾部字段。
这里没有对22项统一乘强化倍率。

模板存在成长定义时，`0xA89327`调用`CGrowEquip::GetItemAttr(0xA8ACC0)`：
有owner使用角色等级；无owner使用模板关联的等级值。找到档位则复制其22项属性与效果后返回；
找不到档位则回退普通模板分支。
成长查询先把等级限制到定义最大等级，再查有序映射的`lower_bound`：
命中或低于首档时取该档，落在两档间时取前一档；`lower_bound==end`返回空，
不能假设任何超出最后键的输入都会自动取最后档。

`UpdateCloneItemAddAttr`的普通重建顺序如下。字段集合的业务名称未完全恢复，
因此按实际引用形态命名，不将旧内存结构用于当前序列化：

1. 调用`InitAddAttr`获得基础22项和基础效果。
2. 遍历4个固定引用槽。引用ID非零且查到定义时，对每项执行
   `A[i] += lroundf(reference[i] * ratio)`；比例字节为零时`ratio=1.0f`，否则`byte/100.0f`。
   每项独立取整，再加到缓存，不先累加浮点值再统一取整。定义另有可加入的效果ID。
3. 添加下面的指定项强化增量。
4. 处理实例参数块中的属性引用/效果，以及两个额外参数块中的比例属性引用；
   原始参数块支持的分支和效果合并代码已归档，具体资料表、槽名尚待匹配。
5. 根据强化等级阈值加入效果ID：新版开关分支最多9档；旧分支4档，阈值由公式参数读取。
6. 调用`SetPlusParamAddAttr`，更新最大耐久，再把实例7个signed int16永久附加量
   加到`A[11],A[0],A[1],A[2],A[3],A[4],A[5]`。
7. 调用`SetEvoLevelAddAttr`。

步骤6/7的两个消费者尚未展开，不能将整个818行函数描述为已恢复所有加工/进化公式。
完整单件重建仍需保留这两个明确的业务扩展入口。

### 经典强化指定项的算法

分类器读取模板type：`7..24`为武器分支；`1..5`以及`71/99`为另一分支。
后者的指定项`A[4]`确实参与角色防御公式，因此下文称防具主防御分支；
这些枚举只对本V15样本成立，当前Impact拥有更多武器类型，不能复制该范围作为当前判断。

前置条件为`GetStrengthenLv()!=0`且作为signed short使用的
`GetStrengthenAdditionRate()>0`。主要计算如下，均是逐次float32运算：

```text
q(P) = P == 0 ? 1.0f : (((float)P - 100.0f) / 100.0f) + 1.0f

武器：
  B = 普通模板 A[0]，或 owner等级对应成长档 A[0]
  extra = lroundf(((float)B * q(instance_byte_0x48) * (float)rate) / 100.0f)
  A[0] += extra

防具主防御分支：
  B = 普通模板 A[4]，或 owner等级对应成长档 A[4]
  extra = lroundf(((float)B * q(instance_byte_0x4C) * (float)rate) / 100.0f)
  A[4] += extra
```

武器运算/写回为`0x4AAAAA–0x4AAB16`；防具为`0x4AAB54–0x4AABC0`。
成长强化且无owner时增量为零。基础值来自模板/成长档，不把已叠加附加词条的缓存总值作为强化基数。
实例两个百分比字节是否应命名品质倍率属于待确认语义，公式本身已由实际指令确认。

`lroundf`对半值向远离零方向取整；C#默认`MathF.Round`的半值取偶不能直接替代。
应保留float32运算顺序和每项取整边界，再进入整数属性模型。
普通整数加减没有额外上限检查，本报告不把原生潜在溢出行为当作C#必须复刻的规则。

`GetStrengthenAdditionRate(0xA87B00)`实际读取实例`+8`的word，
经`shl eax,5; sar ax,6`返回10位有符号子字段；调用者再按signed short判断。
`GetStrengthenLv(0xA87AF0)`读取同一实例头的等级子字段。
这是旧端编码证据，当前`InventoryItem.StrengthMultiplier`与该rate没有等价证明：
既不能把当前完整倍率直接代入`rate/100`，也不能仅凭字段名使用`(multiplier-1)*100`。
当前倍率字段应在当前实例语义映射后，拆为明确的品质/强化增量业务参数。

特种装备分支会读取`GetNewTypeStrengthenLevel`及公式系数，时装分支会按阶数插入效果ID。
两者已归档但未完成对应资料定义，不用于解释普通装备全部属性的倍率。

## 穿脱贡献与所选武器

`RefreshEQAttr`在实例signed short `+0x18>0`或模板IsA为6时走普通路径。
缓存存在且实例`+0x30`的`0x08`位为真，才调用普通属性和效果刷新；
该位及`+0x18`的完整语义本轮不凭偏移猜测。
不满足条件、非强制可见时，加入直接返回，移除仍走普通路径以扣除旧贡献；
强制可见时则只移除该缓存的效果。

以下是已完整恢复的`RefreshEQBonus`算法；`f_param`实参在函数体未使用：

```text
for i in 0..21:
    if V15_template_type in 7..24 and i in {0, 11}: continue
    if is_add:
        Equipped[i] += ItemAttribute[i]
    else:
        Equipped[i] = max(0, Equipped[i] - ItemAttribute[i])
```

汇总数组位于V15 owner`+0x6B0`，只用于地址复核。
`CCharFormula::MeleeDamage(0x9822B0)`的非变身路径证明武器攻击另行消费：

```text
W = GetWeaponItem(owner, equip_loc)
equipmentAttack = Equipped[0] + (W != null ? W.Attribute[0] : 0)
attack = owner.GetAttack(equipmentAttack, bAttr2Atk)
return clamp(attack, 0, 99999999)
```

所以不能既把每把武器`A[0]`加入公共汇总，又在攻击getter加一次所选武器。
`MagicDamge(0x982360)`还按技能武器类型筛选主/副武，包含副武修正和空手分支；
本轮保存完整函数，但不把这些分支简化为任何技能无条件相加两把武器。
`A[11]`为什么同样排除及其完整getter尚未恢复。

防御消费者也已核对：`CCharacter::GetDefence(0xA1FE80)`正常分支调用
`CCharFormula::Defence(0x983610)`；`0x9837A1`读取owner`+0x6C0`，
即公共汇总`Equipped[4]`，并与基础值、其他贡献及效果修正结合。
这证明上述防具强化确实进入防御计算，不能将缓存`A[4]`直接当作最终面板防御。
完整防御还含等级/点数、效果和属性互转，本轮不将它展开为当前Impact最终防御公式。

## 套装与装备效果

### 套装是逐档增减

普通路径只读取模板套装ID向量的**首个ID**，且IsA为6的模板不执行此分支。
`RefreshEQAttr`先更新该套装件数，再调用`RefreshEquipSet`：

```text
n = 变更后的套装件数
加入：n <= 1 时无阈值贡献，否则加入 threshold_templates[n - 2]
移除：n <= 0 时无阈值贡献，否则移除 threshold_templates[n - 1]
```

例：1→2增加第0档；2→3增加第1档；3→2移除第1档；2→1移除第0档。
这是累积阈值增量，不是用最高档替换此前所有套装属性。
函数取阈值的模板ID后，以`template_type=0`调用`RefreshEQBonus`，
并调用`RefreshEQEffect(...,is_add,false)`；因此套装属性不会触发武器两项跳过。
输出引用形参在完整汇编中未被使用，越界实际依赖阈值向量长度，不把日志中的“9”当硬编码规则。

### 效果进入通用效果系统

`InsertEQEffect(0x4A9D10)`对正常正等级使用按effect ID的最大等级合并，
不把同ID的等级简单累加。
`RefreshEQEffect`遍历缓存效果映射：普通加入调用`CEffectFactory::EffectToLife`，
目标和来源均为自身，操作参数含4096、效果等级和原始duration `-2`；
强制可见分支含32，且已有同ID效果时跳过。
普通分支虽调用`FindEnchant`，并没有据此跳过后续施加。
同批[buff运行时](v15-enchant-runtime-reconstruction.md)已经确认最终Enchant实例的duration `-2`
是永久预算哨兵（有周期时仍会tick）。这里是EffectToLife的输入，转换与定义特殊flags
仍需核对，不能把所有装备调用都直接标为普通永久buff。

移除调用`RemoveAllEnchantIDs`；装备变更入口另外记录被移除的效果ID，
处理其他装备共享效果的重新施加。新实现应保存来源/等级，不能仅按effect ID盲目删掉全角色贡献。
`NotifyRefreshAttr`最后调用多个getter并发送属性及点数消息，当前/最大HP还有旧值备份处理；
它不是固定向客户端发送单件数值。完整HP备份合同、各种互转和特殊效果留待专门消费者研究。

## 当前Impact映射与实现差异

已按`dataset/source_tables/source_layouts/field_dictionary`查询当前库，
来源哈希、全部字段字典及初始道具10067/10068/10069的来源行存于B01 raw
`current-resource-mapping.json`。当前已有以下资料，后续继续复用目录接口，无需另建长期CSV/JSON数据源：

| 当前原表 / SQL表 | 布局及记录数 | 映射状态 |
| --- | --- | --- |
| `C_Item.ini / data_item` | 69列，26785行 | ID、类型、等级、效果ID等已有当前证据；22项属性/套装/品质语义未形成业务接口 |
| `C_ItemMall.ini / data_item_mall` | 69列，14509行 | 当前解析器与普通物品共享布局 |
| `C_EquipSet.ini / data_equip_set` | 24列，591行 | 原字段存在，除原键外字典均为unverified |
| `C_GrowEquip.ini / data_grow_equip` | 16列，3116行 | 原字段存在，成长键/档位/属性向量映射未确认 |
| `C_EquipmentLevel.ini / data_equipment_level` | 41列，200行 | 原字段存在，尚不能当作本轮旧端strength rate定义 |
| `C_StrengthEnchant.ini / data_strength_enchant` | 16列，4231行 | 原字段存在，强化效果阈值映射未确认 |
| `C_CustomEquip.ini / data_custom_equip` | 11列，48行 | 特种分支待映射 |

`ClientItemCatalog.cs:40`严格要求当前69字段，`:44`开始解析装备类型，
`:65`读取原列23的效果ID；现有类型/部位、条件和物品定义可以保留。
字段字典尚有落后于当前代码证据的列，不能因为字典标unverified就否定已有MCP记录，
也不能因同名表存在就假定旧22项布局相同。

当前缺口和接入位置：

- `Domain/ItemDefinition.cs:3`缺少属性向量、套装、成长、品质和实例附加定义。
  可新增按当前语义命名的属性定义接口，底层复用`ClientResourceCatalog`并按原`client_id/client_key`关联。
- `Hosting/ZoneSession.cs:293`的`HandleInventoryAsync`只执行格位移动/丢弃、移动确认和格位更新；
  成功装备变化后没有重建角色属性或施加装备效果。
  所有权校验、自动穿脱、事务及当前协议编码可保留，在提交后的装备差异上挂接刷新服务。
- `Persistence/StrengtheningStore.cs:104`保存阶数及实例倍率，`:135`仅将金币写入profile；
  `Protocol/InventoryPackets.cs:133`以当前原生可选字段发送实例状态。
  事务、材料/金币扣减和协议可以保留；额外需要使已装备实例属性变化触发重算。
- `Domain/CharacterInitialProfile.cs:36`仍是观测初始派生值，`:66`初始HP为362/351；
  尚未由装备/buff/强化动态汇总。初始快照与RMI序列化应保留，派生数值来源逐步换成属性服务。

优先接入建议：先以普通非成长装备实现“当前属性定义→单件缓存→装备汇总→现有属性消息”；
将武器主项与公共装备贡献分开，明确品质参数和强化增量率后增加指定项强化；
再增加套装阈值及带来源的装备效果。未知PlusParam/Evo/特种分支保留明确不支持或处理入口。
这几项可做通用处理器，无需逐件物品硬编码。

## 原始证据与剩余缺口

B01 raw关键文件：

- `init-add-attr-{000,140,280,420,560,700}.json`：基础/成长属性与效果复制。
- `update-clone-add-attr-{000,140,280,420,560,700}.json`：单件重建的完整分页。
- `refresh-eq-attr.json`、`refresh-eq-bonus.json`：穿脱门槛及完整22项增减。
- `argument-and-strengthen-windows.json`：传参纠错、强化float32指令及指定项写回。
- `strengthen-rate-asm.json`、`strengthen-level.json`、`insert-eq-effect.json`：实例getter及效果合并。
- `refresh-equip-set-asm-000.json`：完整套装阈值汇编。
- `refresh-eq-effect.json`及`refresh-eq-effect-tail.json`：完整144行，尾页与首页有10行重叠。
- `character-melee-formula.json`、`character-magic-formula.json`、
  `character-defence-formula-{000,140}.json`：装备贡献实际消费。
- `notify-refresh-attr-{000,120}.json`、`grow-equip-get-item-attr.json`：通知及成长档查询。

**已确认**：本报告的普通贡献加减、指定项强化数值/取整、套装增量、效果施加调用与武器分离。
**推测**：两个实例百分比字节的品质命名；部分附加引用槽的玩法名称。
**待验证**：22项完整语义及当前映射、`A[11]`武器特殊消费、套装当前列映射、
PlusParam/Evo消费者、特种强化资料、装备输入duration转换约定、共享效果重施加所有边界、
HP备份合同及最终完整派生公式。未恢复全部加工、buff宏、资源消耗或掉落。
