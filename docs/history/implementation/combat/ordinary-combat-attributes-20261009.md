# 普通生物战斗属性当前输入（B13）

日期：2026-10-09。当前Impact生物资料原17/18/19/20/22/25/26的读取宽度、
原列序号和保存位置已独立确认，可接入有溯源的V15候选业务输入。
当前原24是另一个DWORD，语义未知，不能沿旧版原24直接命名暴击伤害。
本批只确认玩家DerivedField36/40复制链；后续防御/闪躲标签已在[B15玩家属性](../character/player-combat-attributes-b15-20261009.md)闭合。
完整当前战斗公式仍不能由复制链或V15候选直接认定。

本期先作只读研究，随后按root授权扩展三个数据层文件和专用测试。
没有修改规范库、协议语义、共享AI、战斗执行器或旧归档；没有重启服务或游戏。

## 样本、规范资料与复用范围

当前模块`game.bin`，Impact `18.0.1.58`，基址`0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
开始前读取README、布局约定、server-reference-policy及B12报告，执行
`uv run --frozen task ida:check`，13336握手成功、退出0。
本期`identity-actual-player-constructor-vptr.json`再次通过MCP核对真实模块、基址和完整输入哈希。
后续代码仅经`task ida:read`读取，未打开或切换IDA数据库。

当前规范库为`work/runtime/sqlite/impact_client_18_0_1_58.db`，schema5；
资源索引SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本期只读metadata查询与独立canonical验证前后DB字节SHA均为
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。

| 当前来源 | source_id / version / 原列 / 行数 | 原文SHA-256 |
| --- | --- | --- |
| C_Biology.ini | 17 / V.11 / 71 / 27,006 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Level.ini | 75 / V.34 / 97 / 150 | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| S002.ini | 193 / V8 scene / 分section布局 / 1,580 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |

先查`source_tables`、`field_dictionary`；本期选列的语义字典仍是`unverified`，没有改库。
复用[B12当前攻击、防御输入](../scene/biology-attack-defence-inputs-20261009.md)的完整读器、
实际CRT整数解析和全库聚合，不重复提取27,006条资料或建立运行JSON来源。
本期`current-prefix-scope.json`仅保存选定布局、来源记录及已有聚合的证据索引。
运行读取仍直接使用hash-checked `ClientResourceCatalog` / `ClientSceneCatalog`。

## 当前布局与旧版候选语义分别确认

当前读器`0x14120F780`完整1001行在已有
`patrol-runtime-20261009/biology-parser-complete.json`。
已有B12 `identity-and-biology-17-33-layout.json`有精确汇编窗口；
本期按完整token读取序号复核相邻列，没有因数值相似改列号。

| 当前原列 | 实际存储 | 当前解析调用VA | V15候选原列 / 用途 | 本期接入 |
| --- | --- | --- | --- | --- |
| 17 | word +260 | `0x14120FECF` | 17 / 攻击间隔原值 | 既有AttackIntervalRaw |
| 18 | DWORD +264 | `0x14120FEDE` | 18 / Attack | 既有AttackBaseRaw |
| 19 | DWORD +268 | `0x14120FEED` | 19 / Critical | CriticalRaw |
| 20 | DWORD +272 | `0x14120FEFC` | 20 / Recover | RecoverRaw |
| 21 | DWORD +244 | `0x14120FF0B` | 21 / MaxHP | 独立已确认HP输入，未改 |
| 22 | DWORD +276 | `0x14120FF1A` | 22 / Defence | 既有DefenceBaseRaw |
| 23 | DWORD +280 | `0x14120FF29` | 23 / Dodge | 未接入 |
| 24 | DWORD +284 | `0x14120FF38` | 未对齐，未知 | 保留RawFields |
| 25 | word +288 | `0x14120FF47` | 旧24 / CriticalDamage | CriticalDamageRaw |
| 26 | word +290 | `0x14120FF56` | 旧25 / HitRate | HitRaw |
| 27 | word +292 | `0x14120FF65` | 旧26 / 属性类型候选 | 未接入 |

word读器`0x1411E5620`、DWORD读器`0x1411E5680`和CRT完整消费行为复用B12。
精确空token的原生读取为0；非空CRT可接受数字前缀、小数截断及signed32饱和，
不能将“存入DWORD”描述为native无符号完整文本解析。
本地source策略严格接受完整十进制u16/u32，保留空0及各`WasEmpty`标记，
非法文本、小数、符号、空白、负数与超存储宽度发问题诊断。
制造fixture接受uint最大值仅验证本地存储策略；业务signed算术合法性仍须由公式模块判断。

V15独立参考样本为ZoneServer，基址`0x400000`，完整SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
旧代码由另一个代理按13338预检、真实身份核对后读取，本报告引用原件，不以旧偏移证明当前布局。

旧`CBiologyData::Deserialize@0xBD1A80`与模板加载`0x882F60`已确认：
原19 i32→Data+172→Template+64（`0x883269`）→GetTemplateCritical `0x94AC80`；
原20 i32→Data+176→Template+68（`0x883272`）→GetTemplateRecover `0x94AC90`；
原23 i32→Data+184→Template+80→GetTemplateDodge `0x94ACA0`。
旧原24 u16→Data+188→Template+152(float)→GetTemplateCriticalDamage `0x94ACC0`；
旧原25 u16→Data+190→Template+172(float)→GetTemplateHitRate `0x94ACD0`。
两端prefix顺序独立读清后，旧24/25与当前25/26形成候选对齐；当前24 DWORD仍未知。

旧critical/recover公式`0x9805D0/0x980260`、critical damage公式`0x981870`、
hit公式`0x9813E0`及旧普通战斗最小适配方案见
[V15普通战斗候选提案](ordinary-combat-adaptation-plan-20261009.md)。
CriticalDamage/Hit原值0涉及旧参数默认路径，不能直接称零暴击伤害或零命中率。
同key当前参数资料的存在及值相同也不能单独证明Impact算法完全相同。

## 全库域与S002普通生物

以下是当前source聚合，计数来自已归档B12同DB hash原件；没有用候选名称修改字段字典。

| 当前原列 | 正数 | 明确0 | 空 | 非严格整数 | 严格整数范围 |
| --- | ---: | ---: | ---: | ---: | --- |
| 19 DWORD | 26,411 | 45 | 545 | 5 | 0–999,999 |
| 20 DWORD | 26,387 | 50 | 546 | 23 | 0–999,999 |
| 23 DWORD（未接入） | 26,247 | 209 | 519 | 31 | 0–9,999,999 |
| 24 DWORD（未知） | 939 | 14 | 26,053 | 0 | 0–657,500 |
| 25 word | 4,717 | 21,225 | 1,064 | 0 | 0–24,113 |
| 26 word | 8,345 | 17,941 | 720 | 0 | 0–7,000 |

19/20的非严格整数为小数文本；整数部分没有u32溢出或超signed32。
25/26没有负数、小数、SQL NULL或u16溢出。
原17/18/22的域与异常策略仍见B12，其中原22有31条小数。
新增严格输入可能使全库另外一些模板缺少combat profile，这些问题仅影响候选战斗输入。
本批不凭原24非空或原25较大的值断言特殊公式/单位，也不扩大原27属性解析。

S002有53处type5源布置、22个唯一定义；全部19/20为正合法整数5–1528。
25/26按定义为21个0/0与48365的50/100；按布置为52处0/0、1处50/100。
原24全部精确空；不会从相邻原24取值。

| 当前模板 | 原17/18/22 | 原19/20 | 原24未知 | 原25/26 |
| --- | --- | --- | --- | --- |
| 40323 跳跳兔 | 35 / 11 / 146 | 20 / 20 | 空 | 0 / 0 |
| 48365 | 20 / 1813 / 11456 | 1528 / 1528 | 空 | 50 / 100 |

这是源布置覆盖，不等于所有布置有ordinary AI运行资格或当前开始攻击。
普通模板63499/63500的初始化分支仍独立：资料可保留，`SupportsOrdinaryTemplate=false`。

## 当前最终间隔和玩家目标属性的边界

当前普通模板查询/实际初始化复用B07：`0x14045E080`经GameData虚槽+1520查询当前定义，
存入actor+928；普通原9 byte+212实际写actor.data+12等级。
B12确认的原17+260、18+264、22+276本期没有新增已闭合的当前最终属性getter。
旧攻击间隔公式包含RecoverRate、effect及最小间隔，最终deadline以0.1秒单位执行；
`AttackIntervalRaw * 0.1`只是候选基准，不能称完整当前实际攻击间隔。
旧RecoverRate等级≤100路径不消费C_Level尾字段；高等级分支的当前C_Level分母映射仍是缺口。

本期MCP通过实际玩家构造`0x1403B9140`的
`0x1403B9168/0x1403B916F`再次确认vptr为`0x1414C27D0`。
S8825派生数据复制`0x1404D08C0`的已有完整原件确认：
消息Field36在`0x1404D08ED`写PlayerData+36，Field40在`0x1404D08F3`写+40。
已有同hash `0x1403E2310`完整21行返回选中context actor或self的+24数据指针。
这些仅证明运行布局，不能根据初始58/49命名攻击或防御。

有界核对actual player vptr 0..768、小函数标量位移及MainCharacterPane函数区间
`0x140794D80..0x1407B7490`的actual self/data getter调用者，未取得数据+36/+40
与Attack/Defence文本或命中/伤害计算一一连接的证据。
`0x1401E6750`静态路径初始化和`0x1407A29C0`构造中的AttackTitle/DefTitle只确认UI标签，
`0x1407ACC20/0x1407A0FC0/0x1407A1EE0`读到的主要是装备、描述替换等职责，不能升级玩家属性。
`main-character-pane-update-dispatcher.json`为500/530行窗口，不称完整函数已读。
初始宽泛vptr query stdout被MCP截断，保留原件；后续小范围query完整且JSON可解析。
首次绑定窗检索未命中记录保留，不以空列表证明没有属性消费者。

最小可接范围是当前独立typed生物7输入、既有当前等级/HP/几何/AI输入，
结合已读V15普通公式和状态流程作为候选模块。目标玩家HP及当前HP更新链已有确认；
目标防御、闪避、恢复/暴击原值的当前业务输入仍待确切getter或显示/公式消费者。
若本地先使用明确的配置策略，应标本地policy，不能把DerivedField36/40擅自作为已确认当前字段。
这些是本轮读取范围内的缺口，不是“不存在”或“不兼容”的证明。

## 数据层变更与定向验证

授权后只修改：`CandidateBiologyCombatDefinition.cs`、
`ClientSceneCatalog.cs`的`ReadCandidateCombatInputs`、`ClientBiologyCombatCatalogTests.cs`。
record尾随兼容追加四项及各WasEmpty；原始client_id/client_key、source row/table/version/SHA、
resource hash和RawFields继续保留。字典、当前原24、独立HP/等级/生成/AI行为未改。
任一新字段非法只省略combat profile，每条关联布置发`InvalidTemplateCombatInputs`。
root同期在Catalog独立位置增加的模型motion读取段保留；本代理没有接入攻击/扣血执行器。

专用测试新增四列的精确空/明确0/正常值/u16与u32最大值、溢出/负数/小数/符号/空白/坏文本，
验证原24未知文本不影响本批profile、原列不移位、原键/内部row ID隔离、重复布置问题隔离，
并保留既有独立HP/等级/AI输入及readonly数据库hash。

隔离驱动`work/tmp/ordinary-combat-attributes-validation/`只运行
`ClientBiologyCombatCatalogTests.Run`这一已注册组，PASS；随后独立canonical断言PASS：
53处type5/22定义/53有效7输入profile，兔及48365字段和布置频次准确、DB SHA不变。
canonical PASS单独打印，不计为第二个注册测试组。
隔离restore/build/test退出均0，build为0警告/0错误；仅三个文件format与verify退出0。
未执行全suite/check，root统一验收。新raw、复用证据和验证命令hash见本批`manifest.json`。
