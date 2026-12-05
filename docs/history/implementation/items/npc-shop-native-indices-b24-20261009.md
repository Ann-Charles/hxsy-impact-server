# 当前 NPC 商店商品索引修复 B24

> 2026-10-09 文档校正：商品与可买店统计只对应本批资格快照，后续范围见[B23购买](npc-shop-purchase-adaptation-b23-20261009.md)、[B27耐久](../../research/impact/client-entry-durability-crash-b27-20261009.md)及[P0扩展](npc-shop-priorities-p0-20261009.md)。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。

已确认：NPC biology10210 打开的 store514 并非商品索引未知。原实现遇到任一非零物品原69掩码就将整店标记 `UnresolvedIndices`，遗漏了当前客户端的静态过滤集合生产链。现已依据同版客户端及规范资料库重建过滤后的原生索引；没有把装备商品标成普通白装，也没有删除实例创建资格保护。

## 样本与来源

- Impact `game.bin` 18.0.1.58，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 本轮先执行 `uv run --frozen task ida:check`，随后经端口13336 IDA MCP读取，每个新查询核对实际模块与输入哈希。
- 规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。只读分析前后数据库 SHA-256 均为 `badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1`。
- `C_WeaponSkill.ini`：source121，V.6，45列，21行，表 SHA-256 `c223fa182b073cda37f437454981a7bad335c973a216673cb0bbc87a658aa122`；`C_Store.ini` store514 为 source111/source_row509。
- 本轮原件目录：`work/exports/18.0.1.58_21b311448cd9/npc-shop-index-b24-20261009/`。规范行和来源/字段字典保存在 `canonical-availability-scope.json`，供证据复核，不参与运行资料读取。

## 当前链与字段

`0x1411D81E0` 初始化 holder 时，`0x1411D8301` 调用 `0x14122CCD0` 加载 `C_WeaponSkill.ini`，`0x1411D8304` 随即调用 `0x14122CDA0` 建立索引，之后才加载 Store。文件名字由初始化函数中的 XOR 字面和 `onSkill.ini` 尾部经 MCP读取闭合，原件 `current-availability-source-xrefs.json`。

`0x14122BFF0` parser 先读17个DWORD、8个WORD、2个float，随后两个WORD：原28→`+120`，原29→`+122`。原2为DWORD `+4`。`0x14122CDA0` 按已加载行树遍历，将原2值在且仅在原29的WORD等于1时插入子 holder `+120`，即全局 holder `+312` 的集合；不是角色当前职业。该 producer、parser 与初始化完整反编译分别见 `current-availability-producer.json` 和 `current-availability-parser.json`。

`0x1411D7FD0` / 实体 `0x14122D110` 查询该集合，vslot728接入；vslot736 `0x1411C7470` 遍历位0..20：

```text
mask == 0 => 不过滤
type == 68 => 任一有效mask位在集合中即过滤
其他type => 所有有效mask位均在集合中才过滤
```

有效位循环只到 `0x100000`。保留该原生边界，包括非零且仅含更高位的mask在普通类型分支会被过滤。集合极性按“原生排除集合”描述，不再将它称为角色可用职业集合。规范库复算集合为 `2048、32768、262144`；运行代码仍直接读取规范表，不硬编码这三个值。

`0x14123FA00` Store parser 先跳过 itemId或数量为0的三列组，查当前共用 item holder，再调用以上过滤；仅将保留的组追加到商品 vector。购买传来的Index是该vector位置。现有B22原件 `buy-current-store-row-reader.json`、`buy-current-store-resource-filter.json` 和 `buy-current-store-item-filter-argument.json` 保留不变。

角色职业/等级购买提示是另外的 UI 链 `0x14055AFB0` → PlayerData `+1960/+1964`、`0x140D8B640` → DropDlg606，不能据此删掉其它职业商品改变 Index。`current-availability-finalize-and-accessors.json` 记录相邻虚表访问器及初始化尾处理的只读复核；没有把全局任意函数均已审计作为结论。

## store514 实际索引

20个非零源槽中，原槽11的110188和原槽19的110195被集合过滤；原槽15本来为空。实际18个Index：

| Native Index | 原槽 | Item ID |
| --- | --- | --- |
| 0 | 0 | 110183 |
| 1 | 1 | 110177 |
| 2 | 2 | 110178 |
| 3 | 3 | 110179 |
| 4 | 4 | 110180 |
| 5 | 5 | 110181 |
| 6 | 6 | 110184 |
| 7 | 7 | 110182 |
| 8 | 8 | 110185 |
| 9 | 9 | 110186 |
| 10 | 10 | 110187 |
| 11 | 12 | 110189 |
| 12 | 13 | 110190 |
| 13 | 14 | 110191 |
| 14 | 16 | 110192 |
| 15 | 17 | 110193 |
| 16 | 18 | 110194 |
| 17 | 20 | 110196 |

110178斧对应Index2。原69掩码不再造成 `UnresolvedIndices`。装备仍保持 `PlainInstance=false`，由独立 `NpcShopEquipmentCreationPolicy` 表达本轮已映射的创建算法；索引正常不代表任意装备、币种或附加标志都自动开通。完整事务与回包说明见 [B24 装备商店链](npc-equipment-shop-adaptation-b24-20261009.md)。

## 当前品质资料与组合池

新增 `ClientItemQualityCatalog` 直接读取规范库 `C_ItemCombo.ini`，source72、V.5、26列、6638行、SHA-256 `11951d792f2def95aa7a5843cea40c9075722016d581a93a26937338de1f5569`。当前 loader `0x141213780` → parser `0x141212B20`、token helper `0x141213850` 已经13336 MCP核对模块/hash。原件 `current-quality-loader.json`、`current-quality-parser.json`、`current-quality-group-parser.json`、`current-quality-holder-accessors.json`。

| 原始列 | 当前 record 位置 | 本轮消费 |
| --- | --- | --- |
| 1 | DWORD `+0` | uint32 客户端引用ID |
| 4 | uint16 vector `+72` | `#` 终止的物品类型集合，重复token去重，尾部未终止token忽略 |
| 5 | BYTE `+96` | 组合类别 |
| 6、7 | BYTE `+97/+98` | 模板最低等级的候选上下限 |
| 8 | WORD `+100` | 原生组合去重key |
| 9 | DWORD `+104` | signed weight |
| 23 | DWORD `+176` | locale/RD 输入，本轮仅零输入子集 |
| 24 | DWORD `+180` | combo group |

原4是物品类型，不能用 item 原32的combo group与原4token匹配；否则斧type9/group3会误选token `3#6#`的防具词条。早先 `canonical-quality-scope.json` 只记录了token数值关联，将其标作group的诊断解释已被新原件 `canonical-correct-quality-pools.json` 取代，历史原件未覆盖。运行资料始终来自规范SQLite。

V15业务参考样本为 ZoneServer，base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。本轮先执行 `uv run --frozen task ida:check -- --port 13338`，再经该独立端点核实际模块/hash读取 `GetAllItemCombo 0x8A9750` 完整410条汇编、`ItemTypeToken 0xBF23E0`。原件在 `work/exports/v15-server_ff7e039fe330/npc-shop-purchase-b23-20261009/store514-v15-combo-pool-producer-full-asm.json` 和 `store514-v15-combo-token-and-pool-locate.json`；业务来源与当前字段映射分别保留。

V15 producer 将原4token作为实际type写key byte1，按原6..7覆盖模板最低等级写key WORD2，原24 source `+0x6C` → runtime `+0x3C` 写group WORD4。原5类别→runtime `+0x2C`、原8去重key→`+0x32`、原9weight→`+0x34`。原23 `source+0x68` 是 `IsLocateLimit 0xBF23B0` / `IsRdLimit 0xBF23D0` 的输入。当前本轮全部18项type/minlevel关联行均原23为0；非零上下文保留真实未映射资格，不静默删掉对应行。

消费者 `RandItemCombo 0x4C8B58..0x4C8B8A` 的lower_bound只比较firstDWORD `(type<<8)|(templateMinLevel<<16)`，取这个key的最小group节点；`0x4C907C` 检查 requestedGroup≥foundGroup 后使用该节点。它不做精确group查找，也不合并所有低group。先从类别≤2的所有外树节点选择最小group（包括weight≤0），之后才筛指定类别与positive weight，不能各类别分别寻找更高group。

`GetAllItemCombo 0x8A9ADE` 另外为每个支持类别/type加入level0节点，不受该行原6..7等级区间限制。公共catalog的level0输入沿用此节点规则；locale/RD非零资格仍必须映射，level0不构成绕过上下文的豁免。当前514的18项都是MinLevel1，该公共边界补充不改变当前购买池。

store514全部18项模板最低等级1，当前类型7..27的实际池均是group0：类别0为 `2165..2171`、key8；类别1为 `376..381` 和 `751..756`、key2/3，weight全部10。类别0请求1次、类别1请求3次，全局key去重后最多3个非零词条加1个零槽。重复key耗掉抽中候选但不消耗成功次数；原累积weight和total不因候选删除重算。类别1比例110..119（上界120不含）；六项品质比例各自独立110..120（上界含）。完整随机创建参考见 [实例适配证据](npc-equipment-shop-instance-adaptation-20261009.md)。缺type/level池或最小group高于请求时，原生创建继续入包，不能用空池假拒绝。

## 创建资格边界

本轮政策限定 quality4、当前ordinary weapon type7..27、rawStack0、静态flags仅位3/8/49族、原56..68全部zero/empty。未映射静态位、非零额外创建输入仍需对应业务策略，不将它们冒称已闭合期限或绑定字段。当前所有保留514商品都满足该边界。

V15 static bit8 经 `SetItemFlag 0x8A2300` → runtime368 bit7（signed negative）才触发组合生成；没有该位也可正常创建，组合池为空。quality4自身不代表必有组合。当前 bit49 在 `0x140C66300` case `0x8F` 参与菜单资格，没有在已读分支写绑定/期限；本轮按已核514 flag族保留，具体菜单动作名与完整绑定/期限业务仍待映射。本批原候选`BindFlags=0 / Field58=0 / durability=100`中的Field58=0已被[B27耐久消费者与崩溃修复](../../research/impact/client-entry-durability-crash-b27-20261009.md)否定。
当前耐久实例的Field58应由`ItemDurability.InitialMaximum`取得模板最大耐久；durability=100只适用于本批模板原54=100，不能推广为所有装备固定值。绑定/期限的全部分支仍未完成。

旧V15普通枚举的25..27不能直接当作当前type25..27的算法证据；本轮依据当前 `0x1404B5330` / `0x1404B9170` 普通类型1..27、攻击类型7..27与quality4上限120，将新增当前枚举适配到已读普通品质算法。更高grade、其它装备家族和额外业务输入仍保留范围。

## 实现与短检

`ClientNpcShopCatalog` 以同一 hash-checked canonical snapshot 建立线程安全 Lazy store缓存及全局排除集合。只读取实际需要的原始 Item type/stack等字段；去掉对每个商品重复调用 `ClientItemCatalog.GetItem` 导致的翻译视图 joins及全商城初始化。购买事务仍负责取得权威物品定义、验证实例创建和扣款入包。

`ClientNpcShopCatalogTests.Run()` 检查普通类型与type68不同过滤极性、高位循环边界、store514准确18项和原槽/原生Index区别、store151零mask顺序、重复GetStore引用相同快照。独立 runner编译0警告0错误，短检通过。一次本机诊断：store514冷读取约777ms，1000次缓存查找合计0.070ms；这些是本机读目录耗时，不能当作在线购买响应或实机成功。

`ClientItemQualityCatalogTests.Run()` 检查斧的实际type/minlevel/group最低节点及准确引用ID/weights/去重key、staticbit8 gate、未知staticflag拒绝原因、原56..68非零输入边界、当前新增普通武器枚举与缺池行为，以及18项商品持有真实policy。最终独立runner两组短检通过，编译0警告0错误；最终一次冷读取约790ms，1000次缓存读取0.046ms。规范库分析前后hash保持不变。真实游戏点击结果与父任务统一check尚由父任务报告，不在此预写实机通过。

level0公共边界补充后额外跑同一catalog短检，包含缺type的level0空池、当前斧的level0池或明确locale/RD未映射资格，编译0警告0错误且通过。没有重复扩大整链测试。

未启动/停止服务、登录器或游戏，未修改真实账号/库存/金币。最终整链购买短检、集成与运行副本部署由父任务完成。
