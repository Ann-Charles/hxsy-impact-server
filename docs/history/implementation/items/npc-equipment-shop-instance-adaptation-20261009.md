# NPC10210／store514 装备实例创建适配

> 2026-10-09 文档校正：商品与可买店统计只对应本批资格快照，后续范围见[B23购买](npc-shop-purchase-adaptation-b23-20261009.md)、[B27耐久](../../research/impact/client-entry-durability-crash-b27-20261009.md)及[P0扩展](npc-shop-priorities-p0-20261009.md)。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。

日期：2026-10-09。状态：只读资料核对与 V15 业务还原，供本轮购买实现使用；本报告不宣称购买、重登或装备战斗已实机通过。它补充此前 [普通商店购买范围](npc-shop-purchase-adaptation-b23-20261009.md)，不改写历史检查结果。

## 结论与实现边界

当前规范库的 store514 有 **20 件装备模板**，原商店槽为 0..14、16..20，15 为空。全部来自 C_Item，原18为品质码4，原28为空即耐久实例，原54初始耐久100。它们不能按“白装、固定100%品质、空随机词条”整体创建。V15 非堆叠购买始终执行基础品质随机，再按实际资料池生成组合词条；普通购买的默认参数不关闭这两个步骤。

可直接复用的 V15 业务是：读取模板品质→生成六项品质比例→尝试组合词条→Clone→写入实例扩展→入包→扣款与同步。当前 Impact 的品质、组合词条消息字段已经有对应布局。缺组合池是 V15 允许的成功路径，保留四个零槽；它不是拒绝购买的理由。静态模板的效果、模型、强化引用仍由模板 ID 查询，不能作为随机字段重新拼入实例。

17 件模板 type7..24 落在 V15 已读基础品质范围内。另三件 type25/26/27：V15 原函数不认识这三个普通武器枚举，返回0；当前 Impact 品质消费者已将普通范围扩为1..27、武器攻击范围扩为7..27。因此本地可采用“当前枚举映射后复用 V15 品质4随机规则”的候选适配，须明确这是当前枚举适配，不能声称旧端对这三个数字直接生成110..120。

本轮创建实例不要求先实现全部新武器战斗。购买与持久化成功后，穿戴条件、武器动作和效果消费者按相应业务单独适配；未知装备效果不能随购买完成而被标成已支持。

## 样本与只读来源

| 来源 | 身份 |
| --- | --- |
| 当前客户端 | Impact 18.0.1.58，`game.bin`，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| V15参考 | `ZoneServer`，base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，以 SQLite `mode=ro` 查询，无运行账号写入 |

本次 IDA 分析先执行13336、13338的 `ida:check`，MCP查询内核对实际模块、base和输入哈希。新原件分别位于两个样本的 `npc-shop-purchase-b23-20261009/`；无直接 IDB 访问、UI 绕过或服务启停。

| 规范来源 | source_id / 版本 / 记录 | SHA-256 |
| --- | --- | --- |
| C_Store.ini | 111 / V.3 / 515；store514 source_row509 | `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38` |
| C_Item.ini | 71 / V.10 / 26785；本组 source_row25399..25418 | `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e` |
| C_ItemCombo.ini | 72 / V.5 / 6638，26列 | `11951d792f2def95aa7a5843cea40c9075722016d581a93a26937338de1f5569` |

资料原列从 `field_dictionary.source_column/sql_column` 复原，按原始 `client_id`／`client_key` 查询；不把 SQL 自增主键当模板或词条 ID，不另建平行 JSON 商品库。

## 当前商品与模板字段

| 原商店槽 | 模板 | 原9 type | 原32组合组 | 职业mask | 基础攻击 | V15基础比例适配 |
| --- | --- | --- | --- | --- | --- | --- |
| 0 | 110183 | 7 | 1 | 1 | 102 | 已读范围 |
| 1 | 110177 | 8 | 2 | 2 | 113 | 已读范围 |
| 2 | 110178 | 9 | 3 | 4 | 142 | 已读范围 |
| 3 | 110179 | 10 | 4 | 8 | 119 | 已读范围 |
| 4 | 110180 | 11 | 5 | 16 | 91 | 已读范围 |
| 5 | 110181 | 12 | 6 | 32 | 130 | 已读范围 |
| 6 | 110184 | 13 | 7 | 64 | 96 | 已读范围 |
| 7 | 110182 | 14 | 8 | 128 | 85 | 已读范围 |
| 8 | 110185 | 15 | 65 | 256 | 108 | 已读范围 |
| 9 | 110186 | 16 | 66 | 512 | 117 | 已读范围 |
| 10 | 110187 | 17 | 67 | 1024 | 125 | 已读范围 |
| 11 | 110188 | 18 | 68 | 2048 | 116 | 已读范围 |
| 12 | 110189 | 19 | 78 | 4096 | 136 | 已读范围 |
| 13 | 110190 | 20 | 79 | 8192 | 122 | 已读范围 |
| 14 | 110191 | 21 | 101 | 16384 | 131 | 已读范围 |
| 16 | 110192 | 23 | 103 | 65536 | 139 | 已读范围 |
| 17 | 110193 | 26 | 106 | 524288 | 137 | 当前枚举扩展候选 |
| 18 | 110194 | 24 | 104 | 131072 | 127 | 已读范围 |
| 19 | 110195 | 25 | 105 | 262144 | 125 | 当前枚举扩展候选 |
| 20 | 110196 | 27 | 107 | 1048576 | 136 | 当前枚举扩展候选 |

20件共同：原10部位9，原14需求等级1，原18品质4，原29价格类型1，原30价格1，原28空，原54耐久100。基础六属性中原41攻击非零，其余原42..46为空；品质比例仍按六槽保存，零基础属性不会因此凭空变为非零。原20=1是既有冷却单位字段，不能误称品质。原32是组合组，不是单个 C_ItemCombo client_id。

19件原11 flags=`562949953421576`（`0x2000000000108`，bit3/8/49）；110195多bit38，值=`563224831328520`（`0x2004000000108`）。仅凭这些宽位不能叫白装。V15 `SetItemFlag 0x8A2300` 的静态bit8映射到运行物品+368的signed-byte bit7，从而进入组合词条分支；该映射是 V15 业务证据，当前完整 flags 消费仍按当前定义适配，不覆盖成flags0/8模板。

| 静态位 | 本次已确认消费 | 创建策略边界 |
| --- | --- | --- |
| bit3 | V15 `0x8A2375`→运行物品+368 bit3 | 不是已确认的强制绑定初始化；保留模板限制 |
| bit8 | V15 `0x8A23E4`→运行物品+368 bit7 | 本族组合生成资格，不能与bit49混用 |
| bit38 | V15 `0x8A25C2`→运行物品+371 bit0 | 当前110195额外位；本次仍按商店过滤资格处理 |
| bit49 | 当前 `0x140C66300` case0x8F，`0x140C676AD`附近读模板+392，使该菜单动作不可用 | 动作业务名待识别；该分支无绑定/期限初始化，不能称此位无效或确定新增功能 |

当前bit49的有限定位还找到Actor flag投影函数`0x140614200/0x140620000`，其数据源不是ItemData，不用作本族装备证据。旧SetItemFlag不读bit49，这也不能证明当前无此消费。本轮限定上述514模板flag集合、普通品质4/耐久定义，并采用V15默认扩展对应的`BindFlags0/Field580/dur100`候选。已读取的原56..67额外输入均空、原68为0，未生成未知期限或绑定字段；完整绑定/期限规则仍待当前映射与实机，不能提前宣称这些静态位都无业务影响。

当前 C_Item parser `0x1411E6360`：原18→DWORD+416（写入`0x1411E669C`）；原32→DWORD+528（`0x1411E6918`）。当前品质消费者 `0x1404B9170` 读取模板+416并使用实例品质+128；它是品质预览/转换消费者，证明当前字段与枚举范围，不证明当前服务端随机采样分布。

## V15完整创建流程

`CNE_BuyItem::Execute 0x730960 → CItemFactory::BuyItems 0x4D7820 → SetItemPlusParam 0x48CF40 → GetItemQualityCombo 0x4CE830/0x4CE730 → RandItemCombo 0x4C8A50 → PutIntoContainer 0x4AF6D0 → CItem::Clone 0xA8AD30 → UpdateCloneItemAddAttr → PutIn`。

非堆叠分支 `0x4D889B` 把选择的品质写入 `SAddItemExtend+0x3C`，`0x4D88A6`始终调用六项品质生成。品质<=6且运行物品有组合资格时 `0x4D8AAB`尝试组合；默认购买实参未指定自定义比例上下界，既不强制100，也不绕过调用。

`PutIntoContainer 0x4AF931`复制品质比例qword，`0x4AF924`复制非零品质码，`0x4AFE52`复制组合向量。Clone自身只初始化实例并复制模板初始字段，没有隐藏的“商店物品统一品质100”覆盖。默认耐久参数-1采用模板耐久，store514即100。

默认扩展中绑定控制字节+0x48/+0x78为0；`PutIntoContainer`只在这些实际控制字节非零的对应分支设置绑定位，普通参数不主动加绑定。**这证明默认购买无额外绑定操作，不等于证明当前 mandatory byte 全部语义只有绑定。** 当前第二个mandatory u16（本地Field58）另行保留；本批曾使用普通耐久实例候选值0，该候选后来被B27否定：当前Field58必须初始化为模板最大耐久，
不能继续以0创建耐久实例，也不能用品质码4替代最大耐久。证据与修复见[B27耐久崩溃](../../research/impact/client-entry-durability-crash-b27-20261009.md)。

### 六项基础品质

`SetItemPlusParam 0x48CF40..0x48D03F`循环六个 AttrIndex，分别写入扩展+0x40..+0x45。实参按寄存器追踪：DI是requestedQuality，SI是templateType，DX是AttrIndex；IDA某些类型注释把SI误称quality，不能照抄。

`RandPlusParameter 0x485AA0..0x485D92`品质4在`0x485CE8`选择lower110/upper120；`0x485B3D..0x485B5A`执行：

```text
attributeRatio[i] = lower + Random() % (upper - lower + 1)
// quality4，六项独立，包含110与120；不是六项共用一次roll。
```

旧样本普通type1..24可直接复用；type25..27在`0x485B89..0x485BA0`返回0。当前 `0x1404B5330`及`0x1404B9170`读取的普通范围为1..27，武器攻击为7..27，品质4上界仍120。扩展这三个类型属于当前Impact枚举适配候选，必须和旧样本已确认分支分别记录。

### 组合候选、去重和倍率

`GetItemQualityCombo.part 0x4CE730`从模板取原32组合组，并从运行物品虚表+0x18取得模板type。`0x4CE7AB`传入的是运行模板自带的 CItemLimit；`SetItemData 0x8A78C2`由ItemData+246写该limit+12，旧parser`0xBFF4BA`对应原14需求等级。因此筛选用模板需求等级1，不能用角色等级或品质码4替代。

普通type7..27、quality4的`FillItemComboTimes.part 0x485270`给出类别0目标1、类别1目标3、类别2目标0；lower110/upper120。这三个目标计数按品质与模板类型分支选取。

同轮当前MCP已独立确认 `C_ItemCombo loader 0x141213780 → parser 0x141212B20`：原1 client ref→DWORD+0；原4**物品类型列表**→vector+72；原5类别byte+96；原6/7需求等级范围byte+97/+98；原8去重key WORD+100；原9权重DWORD+104；原23LocateLimit→DWORD+176；原24**组合组**→DWORD+180。原4helper `0x141213850`以`#`终结token，去重类型值，末尾无终结符的token不加入。原4不是组合组列表；C_Item原32映射C_ItemCombo原24，而不是拿原32匹配原4的token。

V15 `GetAllItemCombo 0x8A9750`完整410条汇编闭合建池：先按 `IsLocateLimit(CGlobalInfo::Locate)` 与 `RDLimit/IsRdLimit`筛源行，普通外层池纳入类别<=2的源行，**此时不按weight>0预筛**；原4的ushort类型token写入key+1 byte，原6..7的每个等级（含上下界）写入key+2 WORD；原24 source+0x6C→runtime+0x3C，再写入key+4 WORD。普通池key的首DWORD是`(type & 0xFF)<<8 | level<<16`，第二比较项是组合组。建池还为每个类型加入等级0的键；消费者从物品自身limit取得实际等级查相应首DWORD，并没有在当前已读普通分支上自行改成等级0回退。

`RandItemCombo 0x4C8B58..0x4C8B8A/0x4C907C`的查询**不是精确group匹配**：按首DWORD找到同type/level的最小组合组，要求请求组合组>=找到的组合组才使用这一池。它不合并所有小于请求组的池，也不是寻找最大不超过请求组的池。因此必须先按type和模板需求等级定位，再执行该最小组规则；仅按原4token或精确原24筛选都会得到错误结果。候选记录运行+0x2C类别必须<=2，+0x34有符号weight必须>0。运行+0x32的u16是去重/排序key，不能只按词条ID去重。旧 `CItemComboQuery::Deserialize 0xBF2700`原5/6/7分别byte+48/+49/+50，原8WORD+52，原9DWORD+56；当前字段使用上述独立parser映射，不复制旧偏移。

当前斧110178的查池输入是type9、模板需求等级1、请求组合组3。规范库存在该type/level的最小组0，3>=0，实际采用通用武器池：类别0 client refs2165..2171共同去重key8，类别1 refs376..381及751..756只含去重key2/3。因此本池按native去重实际最多生成三个非零槽，第四槽保留零，不为目标计数1+3硬补第四个词条。**仅精确查group3得到empty，不能据此发四个零槽；原4的`3#6#`防具类型池也不能当成斧的组合组。** 真正没有该type/level的可接受池时，仍按下面的native空池路径成功入包。

先取得上述完整资格的池，再按原候选顺序建立每类别的累计weight有序map；总weight只在进入该类别时读取一次。随后循环：

```text
firstKey = (template.Type & 0xFF) << 8 | template.RequiredLevel << 16
firstPool = first native collected key with FirstDword >= firstKey
if firstPool is absent or firstPool.FirstDword != firstKey:
    return four zero slots
// 同FirstDword按group升序；取最小group，不作精确group筛选。
if template.ComboGroup < firstPool.ComboGroup:
    return four zero slots
initialCandidates = firstPool.Candidates
// 选定最小组后才按各类别筛weight>0，不能先删零weight池改变组选择。

for category in 0..2:
    originalTotal = sum(initial candidate weights)
    remainingCount = desired[category]
    while remainingCount > 0 and cumulativeMap is not empty:
        roll = Random() % originalTotal
        candidate = first remaining node with cumulativeKey > roll
        if candidate == end:
            continue              // 4C8FBD→4C8E60，同类别重抽
        if candidate.DedupKey is not in selected:
            selected.add(candidate.DedupKey, candidate)
            remainingCount--      // 4C9031
        remove candidate node     // 4C9014，重复key也删除
        // 不更新originalTotal，不重建累计key。
output = selected ordered by DedupKey descending, up to four slots
fill absent slots with (ReferenceId=0, Ratio=0)
for selected category1 slot:
    Ratio = lower + Random() % (upper - lower)
// 品质4组合倍率为110..119，**不包含120**；其他类别ratio保持0。
```

这与按剩余weight重新归一化的抽样不同。删除最后累计key后，落到末尾空区间会重抽；池空才转下一个类别。旧端无固定重试次数。若实现采用等价去除末尾拒绝区间的采样优化，需单独记录RNG调用次数变化，不能顺带重算累计键。

无池、无键或池耗尽时`RandItemCombo`为void直接返回；`GetItemQualityCombo.part 0x4CE7C0`仍返回1；购买继续入包。目标1+3不承诺最终必有四个非零词条。当前新职业组合组缺池可保留零槽并完成真实装备购买，不能编造词条或以缺池伪造失败。

## 当前实例与线格式

当前 `DataItem reader 0x14031F470`读取七字节LSB位图，按bit递增消费独立字段；四组合不是带count的wire向量。`runtime copy 0x140482900`将四对拷入4个8-byte运行槽，将品质码与比例复制到+128/+136。

| optional bit | wire类型 | DataItem内存 | 本地建议实例字段 |
| --- | --- | --- | --- |
| 18 / 19 | u32 / u8 | +68 / +72 | Slot0.ReferenceId / Ratio |
| 20 / 21 | u32 / u8 | +76 / +80 | Slot1.ReferenceId / Ratio |
| 22 / 23 | u32 / u8 | +84 / +88 | Slot2.ReferenceId / Ratio |
| 24 / 25 | u32 / u8 | +92 / +96 | Slot3.ReferenceId / Ratio |
| 26 | u16 | +100 | QualityCode=4 |
| 27 | u64 | +104 | 六个byte比例+两高位byte |

六byte顺序为Attack、Critical、Speed、MaxHp、Defence、Dodge；在wire的little-endian u64中占最低六byte，已知六项结构的最高两byte保留0。`0x14031FA82`读品质码、`0x14031FAC9`读品质qword；`0x140482992/0x14048299D`复制到运行+128/+136。四词条复制位于`0x140482A8A..0x140482AC3`。缺optional字段native置0。

现有编码器两次U32(QualityPercent)不等于六项相同byte，不能用于实际六项随机品质。本次实例模型需持久化独立品质码、六项比例、四个组合对；初始化、单格更新、移动、重登和强化必须保留同一组已生成结果，不重复roll，不把实际比例重置到local100。购买每件装备独立生成；数据库事务回滚不留下扣款或孤立实例。

强化已有 `StrengthLevel/StrengthPotential/StrengthMultiplier`与品质独立，购买初始strength为0。基础模板效果、实例组合与强化加成进入战斗时必须各自有真实消费者，当前无法消费的效果保留UnappliedEffects；这里的入包结论不授予全部商品战斗资格。

## 证据原件与待验证

V15原件前缀 `work/exports/v15-server_ff7e039fe330/`：

- `npc-shop-purchase-b22-20261009/buy-v15-factory.json`、`buy-v15-execute.json`、`buy-v15-set-runtime-item-data.json`、`buy-v15-set-runtime-item-flags.json`、`buy-v15-item-row-reader-prefix.json`。
- `npc-shop-purchase-b23-20261009/v15-add-item-extend-defaults.json`、`v15-clone-runtime.json`、`v15-clone-constructor-full-asm.json`、`v15-put-into-container-full-asm.json`、`v15-item-plus-param-asm.json`。
- 同目录 `store514-v15-rand-plus-parameter-full-asm.json`（177条，完整）、`store514-v15-quality-combo-full-asm.json`（61条，完整）、`store514-v15-rand-item-combo-full-asm.json`（361条，完整）、`store514-v15-fill-item-combo-times.json`、`store514-v15-combo-source-and-record-full.json`、`store514-v15-combo-pool-producer-full-asm.json`（`GetAllItemCombo 0x8A9750`，410条，完整）。

Impact原件前缀 `work/exports/18.0.1.58_21b311448cd9/`：

- `npc-shop-purchase-b22-20261009/buy-current-item-parser-prefix.json`及同组middle/tail。
- `npc-shop-purchase-b23-20261009/store514-current-quality-consumers-full.json`（`0x1404B5330`50行、`0x1404B9170`520行，完整）与identity。
- `inventory-protocol-item-reader-0x14031F470.json`、`inventory-protocol-function-0x140482900.json`。
- 同轮 `npc-shop-index-b24-20261009/current-quality-loader.json`、`current-quality-parser.json`（`functions['0x141212b20']`）、`current-quality-group-parser.json`（文件名沿用，但原4已确认为类型token）、`current-quality-holder-accessors.json`，提供当前C_ItemCombo原列与读取布局；候选池建模与最终catalog集成由该资料适配任务继续记录。
- `npc-shop-purchase-b23-20261009/store514-current-flag49-refs.json`、`store514-current-flag49-contexts.json`、`store514-current-item-flag49-menu-contexts.json`为有限bit49定位与实际分支上下文。`store514-current-flag49-consumers-full.json`的MCP stdout截断，不把该文件当完整函数依据；补读上下文文件保留总行数与完整目标分支。

本报告只新增结论文件；未修改规范库、真实账号库或源码，未运行部署。最终购买链的资料catalog、随机创建、SQLite迁移/事务、库存回包检查由同轮集成任务记录。待实机核对：NPC10210索引与过滤、实际装备名称/比例/词条、金币单次扣除、重登保持、装备后属性消费；不能提前记成已验收。
