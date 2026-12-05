# 当前Impact普通生物攻击、防御输入（B12）

日期：2026-10-09。**当前原列17的word、18/22的DWORD装载已独立确认；
攻击间隔、攻击、防御的业务含义采用已闭合的V15消费者作候选。**
原列18是攻击候选，原列22是防御候选；原列23保持未知，不能按数值大小命名。
本批先只读研究，再按授权接入最小typed资料输入；不因此启用攻击、扣血或伤害协议。

## 样本、资料和复用范围

当前模块`game.bin`，18.0.1.58，base`0x140000000`；完整SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
分析前`uv run --frozen task ida:check`成功，随后13336 MCP新identity确认模块、base和完整输入hash。
查询均通过项目`ida:read`，没有切换、关闭或修改数据库。

先以`mode=ro`查询规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`；
dataset的game hash相同，packageindex hash为
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
DB查询前后SHA-256均为`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。

| 来源 | source / 版本 / 列 / 行 | 原文SHA-256 |
| --- | --- | --- |
| `C_Biology.ini` / `data_biology` | 17 / V.11 / 71 / 27,006 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| `S002.ini` / biology | 193 / scene V8 / 470布置 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |

原键唯一、全部Biology记录71列。字段字典17–28仍`unverified`，本批不改DB或字典状态。
当前source metadata、字典、12列聚合值域与S002 type5的22定义/53布置身份保存在
`work/exports/18.0.1.58_21b311448cd9/biology-combat-inputs-20261009/`；
没有另导全量生物行或建立运行JSON数据源，运行实现直接查询规范库。

完整当前读器`14120F780`共1001行复用
`patrol-runtime-20261009/biology-parser-complete.json`，无需重复提取。
[B06 HP](biology-combat-data.md)、[B07等级与属性](biology-attributes-and-level.md)和
[B11当前typed读取](../../research/impact/impact-ai-runtime-fields-20261009.md)分别保留既有证据。
本轮窄汇编窗口重新核对17–33列，wrapper窗口补齐base10实参。

## 当前布局已确认，业务命名仍是候选

`14120F780`顺序消费原文token。`1411E5620`写word，`1411E5680`写DWORD；
两者沿`140201E08`→`140200740`当前CRT整数转换链。

| 原列 / 当前SQL字段 | 当前定义offset | 本轮MCP实际call VA | 解释状态 |
| --- | --- | --- | --- |
| 15 / `field_015` | float+252 | `14120FE17` | 当前float布局已确认；V15攻击范围候选，沿B11 |
| 17 / `field_017` | word+260 / `0x104` | `14120FECF` | V15攻击间隔基准候选；当前单位/最终getter未闭合 |
| 18 / `field_018` | DWORD+264 / `0x108` | `14120FEDE` | V15模板攻击基础值候选 |
| 19 / `field_019` | DWORD+268 / `0x10C` | `14120FEED` | 当前业务含义未知 |
| 20 / `field_020` | DWORD+272 / `0x110` | `14120FEFC` | 当前业务含义未知 |
| 21 / `field_021` | DWORD+244 / `0xF4` | `14120FF0B` | 当前模板出生HP对应已确认，沿B06 |
| 22 / `field_022` | DWORD+276 / `0x114` | `14120FF1A` | V15模板防御基础值候选 |
| 23 / `field_023` | DWORD+280 / `0x118` | `14120FF29` | 未知；不叫防御 |
| 24 / `field_024` | DWORD+284 / `0x11C` | `14120FF38` | 未知 |
| 25 / `field_025` | word+288 / `0x120` | `14120FF47` | 未知 |
| 26 / `field_026` | word+290 / `0x122` | `14120FF56` | 未知 |
| 27 / `field_027` | word+292 / `0x124` | `14120FF65` | 未知 |
| 28 / `field_028` | DWORD+296 / `0x128` | `14120FF74` | 当前AI引用装载/查询见B11 |

原列18/22不是float。当前`140201E5C`明确设置base10，`140201E55`设置解析flag为1；
CRT完整213行已由B11读取。数字循环在`14020090D`遇到digit≥base即退出，
`140200965..973`无数字返回0，`140200A0D`返回已累计值。
因此空token原生得到0，正数小数文本只消费数字前缀，例如`13612.5`得到13612；
这不能把source字段叫float，也不能假称本地严格uint解析逐位复刻CRT。
该flag进入CRT的`v12 & 1`分支，`1402009AB`对正累计结果检查`0x7FFFFFFF`，
超范围走errno34及`1402009F1`的饱和返回；DWORD存储并不证明原生接受完整unsigned32数值。
本地typed输入保留无符号存储宽度及原文；最大uint的合成测试验证本地策略，
不称其等于上述native转换。当前攻击18/防御22的实际全库整数都未超过signed32。

本轮读取当前Biology虚表头及两个组件的有界窗口和小函数，复用既有模板初始化链
`14045E080`→GameData虚槽1520→`1411D9560`→actor+928。
已知模板等级仍从定义+212写actorData+12；HP仍由当前出生消息写运行数据。
这些窗口**没有闭合**定义+260/+264/+276到当前攻击间隔、攻击、防御最终getter。
命中的`14045A930`读取类别+172，`14045FAF0`读取flags+160，不是攻击字段消费者；
两个组件的若干小桥接进入动作/状态对象，亦不是上述静态字段读链。
窄诊断字符串检索仅命中BiologyQuery入口，不证明整个客户端没有这些功能。
本批按root分工停止继续查询，不重复当前技能距离消费者工作。

## V15业务链：为何选17、18、22

以下仅适用于V15 `ZoneServer`，base`0x400000`，完整SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
当前字段的映射来自上表独立Impact布局；旧offset不用于当前结构。

| V15原列 | V15 Deserialize `BD1A80` | V15模板加载 `882F60` | V15实际消费者 |
| --- | --- | --- | --- |
| 17 | u16→Data+164，`BD22DB` | `883215/88321F`→Template+104 | `94AE40`/`981A50`计算并缓存；`94AAF0`返回运行间隔 |
| 18 | i32→Data+168，`BD230B` | `88325A/883260`→Template+60 | `94AC60`→`980CA0` Attack |
| 21 | i32→Data+148，`BD2398` | `883275/88327B`→Template+72 | `94AC50`→`980940` MaxHP |
| 22 | i32→Data+180，`BD23C7` | `88327E/883284`→Template+76 | `94AC70`→`97FE50` Defence |
| 23 | i32→Data+184，`BD23F6` | 本批未闭合业务名称 | 未知 |

旧普通Attack deadline在`A8054B..A805DC`把最终signed-short间隔除10作为秒，余数×100000作为微秒，
故**V15最终间隔单位为0.1秒**。原列17还要经恢复率`986F90`、效果贡献+132及最小5修正；
模板加载本身也有小值分支。`raw17 × 0.1秒`只能描述候选基准，不能称完整实际间隔算法。
攻击、防御比例修正、取整与上下限见[V15属性还原](../../research/v15/v15-biology-attribute-reconstruction.md)；
尚未宣称当前官服沿用这些公式，uint超signed32或word高位的业务处理仍须单列策略。

旧raw复用：`ai-hunt-return-20261009/biology-row-reader-asm-{000,200,400}.json`；
`patrol-runtime-20261009/monster-template-loader.json`及`-tail.json`完整671行；
本批NPC研究的`ordinary-attack-runtime-20261009/template-return-hunt-windows.json`、
`combat-attack-asm-000.json`、`get-attack-speed.json`及间隔计算原件。
所有旧路径均在`work/exports/v15-server_ff7e039fe330/`，逐项hash登记到本批manifest。

## 值域、异常与最小typed输入策略

| 当前全27,006条 | 正数 / 0 / 空 / 非严格整数 | 严格整数范围 |
| --- | --- | --- |
| 原17 word | 17,586 / 0 / 9,420 / 0 | 3–774 |
| 原18 DWORD | 26,956 / 46 / 4 / 0 | 0–9,999,999 |
| 原22 DWORD | 26,481 / 49 / 445 / 31 | 0–2,000,000,000 |

这三列没有负数、SQL NULL、无符号宽度溢出或超signed32整数；原22的31条小数保留原文。
资料原21有1条超uint32，原19/20、23、27另有非整数/异常文本，聚合归档供后续研究，
不会为了本批三输入扩大生产属性映射。strict-domain计数与native-prefix解析行为分别记录。

S002源布置53条type5对应22个唯一模板，三输入全部是正、合法的原始整数：
17范围9–35，18范围9–1813，22范围5–11456；没有空、0、小数或溢出。
17按布置频次为9→9、10→9、20→3、35→32。
这些是源布置统计，不等于运行全部激活；B11运行资格和42处普通AI仍由既有策略负责。

| 当前例子 | 原17候选基准 | 原18候选Attack | 原22候选Defence | 原23未知 |
| --- | --- | --- | --- | --- |
| 40323 跳跳兔 | 35 | 11 | 146 | 10 |
| 41071 跳跳兔老大 | 20 | 20 | 146 | 10 |
| 48365 | 20 | 1813 | 11456 | 764 |

最小接入保留ushort原17、uint原18/22，三个`WasEmpty`及原始字段、client_id/client_key、
source row/table/version/SHA/resource hash。空串严格保留原生0与empty标志；明确0也是有效输入，
不把无攻击/无防御擅自回退1。非空只接受InvariantCulture无符号十进制完整文本，
小数、符号、空白、负数和溢出产生`SceneLoadIssue`并省略该候选profile。
这一严格异常策略是本地选择，与CRT数字前缀解析区别已说明；当前S002三输入无需异常回退。

63499/63500具有已确认的特殊当前模板初始化分支。typed source可以保留，
但明确`SupportsOrdinaryTemplate=false`；本批不把它们接入普通模板战斗。
最大ushort/uint只证明存储可表示，不证明V15 signed消费者或未来当前伤害策略接受这些边缘值。
运行实体HP、巡逻/AI资格、基础生成和协议行为保持既有职责，候选输入不会自动开启攻击。

## 最小接入和定向验证

新增`Domain/CandidateBiologyCombatDefinition.cs`；`SceneBiologyDefinition`追加兼容尾随
`CandidateCombat`，`ClientSceneCatalog`从现有71列资料按原始client_id关联17/18/22。
来源metadata复用hash-checked `ClientResourceCatalog.GetSourceInfo`，实际source版本保真记录，
不额外固定V.11而改变既有合成71列fixture。查到当前规范库时实际版本仍是V.11。
非法值按每条布置发`InvalidTemplateCombatInputs`，profile=null；原始资料和独立HP/等级/AI输入保留。
`SceneAuditReport`追加候选输入及来源诊断，未改变执行器、共享AI或协议编码。

专用`ClientBiologyCombatCatalogTests`已注册一个测试组，验证空/0、u16/u32边界、
小数/负数/符号/空白/溢出、原键前导零与内部row ID隔离、原18/22避免相邻列错位、
重复布置的逐项问题、特殊模板保值但不支持普通模板、hash不匹配拒绝和DB只读不变。
严格u32边界是本地source策略，未来signed公式输入合法性还要由业务层判断。

隔离驱动`work/tmp/biology-combat-inputs-validation/`执行三组定向测试：新增combat输入、
既有AI runtime资料、既有Scene catalog/HP/等级/移动/生成策略；三组均PASS。
另外独立canonical断言实际S00253处type5/22定义、53个有效候选profile、准确当前source SHA，
并核兔的17/18/22=35/11/146及DB字节hash不变，PASS。
该canonical PASS单独打印，不计作额外已注册测试组。

隔离build及资料audit工具build均0警告/0错误；本批6个C#文件format通过。
没有运行全量check、全套server:test、重启服务或游戏；由root统一验收。
首次资料查询漏传SQLite URI开关、首次专用fixture漏传翻译Parse开关均已修复，
失败记录与最终成功日志分别保存，没有把失败打印或shell最后一条命令的exit0当测试通过。
最终MCP结果7/7成功，无stderr/isError；有界窗口仅证明所读窗口，不称全模块算法覆盖。
原始/复用文件及验证命令SHA-256清单见本批`manifest.json`。
