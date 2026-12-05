# V15角色基础成长与等级选行还原（B04）

日期：2026-10-08。本批接续[B03动态属性getter](v15-dynamic-attribute-reconstruction.md)，
追查六项基础成长的实际写入者。**普通角色从等级表复制基础值，初始化和升级使用同一选行规则；
武器贡献在后续动态属性计算中加入。** 本轮只研究和文档，未修改源码、数据库、IDB或运行服务。

## 样本与证据范围

- ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：ZoneServer，ELF64，base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  本文VA、RVA、虚槽及对象偏移均属于此样本。
- 开始先执行`uv run --frozen task ida:check -- --port 13338`，
  再经项目`ida:read -- <job> --port 13338`保存`input-identity.json`的模块及完整哈希。
  会话出现过握手超时，停止新查询，经根节点复检后按短批顺序读取；未切换其他访问方式。
- raw目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-04/growth/`。
  下文短文件名相对此目录；已有B03证据另写引用目录。
- `GainExp@0xA05970`反编译在`0xA05A15`失败，保留错误结果`gain-exp-000.json`，
  后续用同一MCP汇编补证。未改类型、函数或指令以绕过失败。
- `evidence-index.json`索引本批17份MCP结果及复用来源。GainExp汇编读取offset
  0/100/200/300各100条，覆盖前400/698条指令，再补缺定义及边界定向窗口；
  不声称全函数覆盖。Level Deserialize读取offset0/130/260，共390/1080行，
  包含前九源字段的完整顺序；后半字段和异常清理仍未读。
  本批无`_meta.ida_mcp.output_truncated`；有游标下一页的反编译属于明确小页读取。

当前规范库先只读查询`work/runtime/sqlite/impact_client_18_0_1_58.db`的dataset、
source_tables/source_layouts和field_dictionary，结果在`current-metadata.json`。
当前game SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
packageindex SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 来源 | 布局 / 行数 | 原文SHA-256 |
| --- | --- | --- |
| 旧S_Level.ini | V.25 / 73列 / 150行 | 468285a04b40c70eb8d3f5fa170b8eeaaacd74b616a4be48243021b5e1087a3e |
| 当前C_Level.ini / data_level | V.34 / 97列 / 150行 | ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5 |
| 旧S_Parameter.ini | V.1 / 3列 / 1084行 | 1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086 |
| 当前C_Parameter.ini / data_parameter | V.1 / 3列 / 976行 | d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831 |
| 当前C_Class.ini / data_class | V.2 / 54列 / 15行 | e6632baa2b22ce9a208249bc87d443e72c4b860f0f31818ab0fc00da4ee26fad |

旧表直接从上述ZIP读取，不执行参考程序；`growth-table-comparison.json`保留源路径、
source_row、原字段数组和按client_key对齐的统计。ZIP没有`S_Class.ini`，不能借此补出职业成长定义。
本库中也没有名为`C_WeaponLevelUp.ini`的来源；查询缺项不等于相关玩法没有其他定义来源。
当前C_Level/C_Parameter/C_Class仍只有source_key等结构证据，非键语义不在本批修改字典。

## 已确认的成长写入者

| 函数 / 实际调用点 | VA / RVA | 证据 |
| --- | --- | --- |
| CCharacter::Init分配独立成长对象 | 0xA0D3DC–0xA0D414 / 0x60D3DC–0x60D414 | B03 base-growth-windows-full.json |
| CLevelData构造器 | 0xBF71E0 / 0x7F71E0 | level-constructor.json |
| CCharacter(CExecutionerData*) | 0xA11930 / 0x611930 | level-assignment-callers.json；character-first-growth-window.json |
| 初始QueryLevel / operator= | 0xA143A5 / 0x6143A5；0xA143C1 / 0x6143C1 | character-first-growth-window.json |
| CCharacter::GainExp | 0xA05970 / 0x605970 | gain-exp-asm-*.json |
| 升级QueryLevel / operator= | 0xA05BB2 / 0x605BB2；0xA05BD7 / 0x605BD7 | gain-exp-asm-100.json |
| CLevelData::operator= | 0xA258F0 / 0x6258F0 | level-assignment-000.json，127行完整 |
| CGameData::QueryLevel / CBaseQuery::Query | 0xC243D0 / 0x8243D0；0xC30F80 / 0x830F80 | B03 game-data-attribute-slots.json；本批level-query.json |
| CLevelQuery::Deserialize | 0xBF72E0 / 0x7F72E0 | level-deserialize-000/130/260.json |

`Init`分配0x208字节，调用CLevelData构造器并保存owner+0x6A8。
构造器初始化容器，并未在已读函数中生成六项成长曲线；实际标量来自随后复制的资料行。

初始化读取CExecutionerData保存的word等级（data+0x78），写owner+0xB28；
`0xA142E4`把该等级低byte放进参数esi，经GameData实际虚槽0x268调用QueryLevel。
存在定义时把整行复制到owner+0x6A8，再把原定义指针保存在owner+0x698。
等级选择只有一个byte键，本调用没有职业、主武或副武参数。

`operator=`按原类型直接复制标量及容器。六项基础int32从定义+0x14..+0x28复制到
独立成长对象相同位置：Attack、Critical、Recover、MaxHP、Defence、Dodge，
赋值地址为`0xA25917/1D/23/29/2F/39`。此处没有浮点、百分比、取整或插值运算。
六项消费者和名称由B03实际getter及B02效果贡献位置对应确认。

QueryLevel按unsigned byte精确查map；命中返回节点+0x28的定义指针。
未命中返回query对象+0x40的默认指针（`0xC30FB0`），不能只凭Query函数假定其一定为空。
实际调用者均另判返回指针是否为0。

### 原字段的读入与精度

`Deserialize`按流顺序消费原字段，第一字段strtol后存byte并同时输出map键。
随后消费字段2到对象+0x08、字段3到int32+0x10，再读六项基础值：

| 旧S_Level原fieldOrdinal | V15位置 / 写入VA | 已确认语义 | 当前同ordinal对照 |
| --- | --- | --- | --- |
| 4 | +0x14 / 0xBF737B | Attack基础值 | 当前field_004，150/150相等 |
| 5 | +0x18 / 0xBF73A4 | Critical基础值 | 当前field_005，150/150相等 |
| 6 | +0x1C / 0xBF73CD | Recover基础值 | 当前field_006，150/150相等 |
| 7 | +0x20 / 0xBF73F6 | MaxHP基础值 | 当前field_007，150/150相等 |
| 8 | +0x24 / 0xBF7405–0xBF7432条件表达式区间 | Defence基础值 | 当前field_008，150/150相等 |
| 9 | +0x28 / 0xBF7450 | Dodge基础值 | 当前field_009，150/150相等 |

以上“已确认语义”限定V15，当前列仍为候选对照。
基础值使用`strtol(text,0,10)`后存32位；复制链无float32或百分比，无按等级插值，
每级直接选资料行。原生读入不在此处检查endptr、字段数值范围或钳制负数；
流字段不够时抛underflow_error（`0xBF84F3–0xBF851B`），不是缺列补0。
字段2的operator>>重载和字段3具体业务用途本批未追，不据它们推导经验曲线。

普通选行可写成以下业务算法；原生偏移不进入当前结构：

```text
definition = query_level(unsigned_byte(character.level))
if definition exists:
    character.level_definition = definition
    character.base_growth = copy(definition)
    // six base int32 values are copied unchanged
```

V15键仅byte，输入word等级取低8位；本批资料等级1..150在此范围内。
当前C#应按当前库合法client_key校验，不复制超过范围时的byte回绕。

## 升级后的刷新顺序

已读普通升级段在`0xA05B5E–0xA05C24`依次执行：

1. 等级+1并写owner+0xB28，调用RecalculatePP。
2. QueryLevel(等级低byte)，保存owner+0x698并复制整行到owner+0x6A8。
3. owner+0x475为0时调用CheckAndUpdateGrowEquip；本批不展开成长装备处理。
4. RefreshAPAttr(false)，再RefreshEQsAttr。
5. 调owner虚槽0x248（GetMaxHP）并写当前HP owner+0x140；调虚槽0x228（GetMaxMP）
   并写当前MP owner+0x148，即普通升级补满，虚槽已在`growth-missing-and-slots.json`验证。
6. 创建ClientLevelUp命令发给本人，随后把升级及生命更新广播给可见对象。

上述刷新不是将六项基础值直接写入网络面板。最终值继续消费装备、效果、称号、点数及武器，
具体算法见B01–B03。普通链的资料行本身不包含已装备物品的贡献。

升级后减去本次阈值，owner等级达到+0xBAC上限时余经验清0。
否则按新等级查下一阈值；余经验已达到下一阈值时钳制为`next_threshold - 1`，
而非在同一次GainExp内再升一级。`0xA0660B–0xA06614`和`0xA064DB–0xA064F1`
两种阈值向量分支都已补窗口。新等级达到向量尾部时余经验清0（`0xA064B1`）。
随后UpdateCurrentLevelTime、RecordPlayedTime，调用SavePlayerCharacter保存等级、经验和生命等字段，
再FlushAll，具体调用在`0xA05D7F–0xA05DC3`。

因此普通已接受输入的算法是：

```text
final_exp = ExpFinal(character, incoming_exp, exp_type)  // this helper is not expanded here
accumulated = character.exp + final_exp
if accumulated < current_threshold:
    save_and_notify_exp(accumulated)
else:
    character.level += 1
    RecalculatePP()
    select_and_copy_level_definition()
    refresh_titles_and_equipment()
    character.hp = GetMaxHP()
    character.mp = GetMaxMP()
    notify_level_and_hp()
    remainder = accumulated - current_threshold
    character.exp = cap_or_clamp_to_below_next_threshold(remainder)
    save_level_exp_hp_mp_and_flush()
```

上例限定正经验且资料有效的普通路径，不把尚未展开的ExpFinal或PP分配公式省略成固定倍率。
升级前还检查owner+0x102 bit0、owner+0xB38==1、FunctionSwitch.Get(1)返回的等级上限和
两个阈值向量长度；当前代码只能确认这些拒绝条件，相关标志业务名字仍待查。
接近`trunc(float(P@0xE4C))-1`等级且owner+0x1888 bit4未开时，额外阻止升级并将经验
夹到当前阈值−1（`0xA05B44–0xA05B58`、`0xA0608B–0xA060D5`），此特殊阈值的当前映射待补。

### SetLevel与缺定义边界

B03已完整读取SetLevel `0xA066E0`的192条汇编。它逐次调用GainExp并传exp_type=-1，
完成多级设定；降低等级时先重置等级/经验和PP，再通过同一路径重建，最后恢复/调整已分配点数。
不能据此给普通GainExp实现一次任意多级循环。SetLevel尾部虚槽0x2F8已核对为CalcAttackSpeed。

缺定义路径有原生异常行为，C#不应直接照搬：

- GainExp先写新等级，再查询；返回空指针时在`0xA065A5–0xA065EB`日志后返回，
  不恢复已经改变的等级/经验/PP，也不进入本次正常复制和刷新。
- 初始化返回空指针时在`0xA166A2–0xA166E8`日志后继续跳到`0xA143B7`复制，
  没有安全拒绝；operator=首段会解引用源指针。本批未证明默认指针是否保证非空。

当前适配应在提交前验证等级定义及阈值，缺失则保留旧状态并明确拒绝；
这是一项当前实现建议，不声称V15具备原子回滚。

## 当前资料对齐与接入边界

旧S_Level和当前C_Level的150个client_key全部对应，完整行因新增字段并不相同。
原ordinal4–9的六列各自在同位置逐等级数值全相等；Critical/Recover两列彼此也全相等，
所以值匹配本身无法区分这两个字段的语义。当前consumer仍需完成映射后再入运行算法。

level1/source_row0前九字段两版相同：`1|0|1|58|4|4|351|25|8`。
现有本地profile的Attack58、MaxHP351与该基础候选值吻合；Defence49不能直接拿来覆盖
基础25，装备等贡献需通过完整重算再决定。这是资料对照，尚未把旧偏移当作当前线字段。

当前C_Class只有15行，与当前21种武器职业数量不同。普通初始化/升级的已读选行与复制链没有
QueryClass调用或职业列选择，不应先给每个武器复制一份相同成长表。
职业/武器学习条件、武器选取和属性倍率仍按当前资料及B03独立消费链处理。

旧/当前Parameter共有628个key，另有456旧端独有、348当前独有。
ordinal2数值文本559项相同、69项不同；ordinal3旧注释/当前空字段全部不同，
所以完整行0相等不代表628项数值全变。旧key1–4注释称伤害/暴击/速度/HP潜力参数，
两版值同为0.35/0.25/0.3/0.58（各source_row0..3）。这支持参数语义核对，
不把旧注释登记为当前confirmed，也不把旧全表替换当前运行定义。
AllFormulaParas索引转换与实际参数消费仍需查当前消费者；B03的字节偏移不直接等于当前client_id。

当前实现可保留资料库只读接口、角色保存结构、当前入场/HUD/属性消息编码和现有HP提交。
`src/server/Impact.Server/Domain/CharacterInitialProfile.cs:36`的固定派生值与`:52`的
一级双手斧创建策略尚未按等级选行、重建贡献和动态重算；普通经验/升级的统一处理器仍待接入。
可新增按client_key唯一取等级定义的业务接口，再让初始化、升级、装备与buff共用同一重算服务，
继续使用当前Impact已确认的消息结构发送结果。

## 待验证

- 当前C_Level非键语义与C_Parameter索引/数值映射，本批值相同只支持候选对照；
  V15参数加载入口可追InitWorld的`0x61C152`传AllFormulaParas地址以及CLevelDBO加载函数。
- CLevelQuery后690行及字段2/3业务语义未读；参考ZIP旧S_Level为73列，
  其余旧字段未全量恢复。当前C_Level的97列语义另需13336当前消费者，不以旧读取器代替。
- RecalculatePP实际分配公式、GetLevelPP与阈值/点数加载器，具体入口由`growth-functions.json`
  和B03 SetLevel汇编索引；ExpFinal、等级特殊开关及负经验分支未展开。
- CheckAndUpdateGrowEquip、职业/AP/源神/关联生物贡献不在本批复制链展开；
  RefreshAPAttr实际称号消费已归档B03，不能把它误写成职业成长刷新。
- 当前HP上限变化时的裁剪、完整升级通知及经验持久化按当前协议另行适配。
  普通六项复制及后续贡献合成已可作为候选实现，未读支路不会推成全部成长系统已恢复。
