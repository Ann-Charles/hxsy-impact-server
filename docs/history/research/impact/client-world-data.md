# 客户端任务、地图与源神数据

初次记录：2026-10-07；更新：2026-10-08。范围仅为 Aura Kingdom Impact / 源神启动。

当前资料库为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5，全部 975 个关联场景已入库。
源字段展开为 SQL 列；`id` 是数据库自增键，游戏原始编号使用 `client_key/client_id`。
见[字段化查询结构](../../snapshots/20261016/project/client-data-query-schema.md)及[全量入库后的语义核对](client-reference-full-import.md#全量入库后的语义核对)。
下方初次导出范围及 schema 2 产物信息保留为历史记录，源表哈希、原始编号与字段证据不变。

## 已确认：主表与位置

安装目录 `F:\GAME\hxsy\AuraKingdom_Impact` 的数据仍由 `packageindex` 映射到 NFS 容器。
`data/db/`、`data/scene/` 是虚拟路径，不能在安装目录按同名明文目录寻找。
下表的偏移为资源头在容器内的十进制字节偏移。记录数来自 18.0.1.58 实际解压内容，
中文表已排除首组布局元数据；记录数不等于当前开放的任务、地图或可获得源神数量。

| 内容 | 虚拟文件，位于 data/db/ | 实际容器 | 偏移 | 列数 | 数据记录 |
| --- | --- | --- | ---: | ---: | ---: |
| 任务定义 | `C_Mission.ini` | `nfs/a/ad692324` | 0 | 30 | 3,391 |
| 任务中文 | `T_Mission_cn.ini` | `nfs/e/e5e94495` | 3,024,592 | 4 | 3,336 |
| 任务列表配置 | `C_MissionList.ini` | `nfs/a/ad692324` | 377,104 | 33 | 1 |
| 地图节点定义 | `C_Node.ini` | `nfs/a/aa691efb` | 0 | 89 | 989 |
| 地图中文 | `T_Node_cn.ini` | `nfs/e/e8e949da` | 394,848 | 13 | 1,038 |
| 交通费用矩阵 | `C_Transport.ini` | `nfs/9/9468fb80` | 0 | 17 | 15 |
| 源神定义 | `C_Partner.ini` | `nfs/9/9068f5c7` | 10,976 | 137 | 178 |
| 源神中文 | `T_Partner_cn.ini` | `nfs/d/dae933ca` | 852,560 | 6 | 179 |

任务名为主表第 3 列、中文表第 2 列；地图名为两表第 2 列；源神名称为主表第 5 列、
中文表第 3 列，称号分别为第 4 列和第 2 列。列序号均从 1 开始。
名称按同类别的原始 ID 关联，额外中文记录保留原位，不补造主表定义。
989 条地图和 178 条源神定义均有同 ID 中文记录；149 条任务定义没有同 ID 中文记录，
对应 `name_cn` 保持 NULL，展示时可以使用主表名称。

内容核对样例：

| 类别 | 原始 ID | 中文名称 |
| --- | ---: | --- |
| 任务 | 1030 | Lv12.海盗威胁下的小镇 |
| 地图 | 1 | 纳维亚圣城 |
| 地图 | 2 | 斯坎地渔港 |
| 源神 | 1 | 瓦尔基丽，称号：翼盔英灵 |
| 源神 | 2 | 亚当 |

任务定义含条件、目标、奖励等脚本文本。已保留全部字段，没有把脚本转换成服务端可执行逻辑。
`C_MissionList.ini` 当前实际只有一条 ID 999 配置，内容包含任务 ID 列表；它不是完整任务主表。
`C_Transport.ini` 实际是地图名称及费用矩阵，不能当作传送门出生点表。

## 已确认：地图与场景配置分开

`C_Node.ini` 第 12 列为场景键，例如地图 ID 1 → `S001`、ID 2 → `S002`。
989 条节点记录关联到 975 个不同场景键，全部对应资源都存在于本次 `packageindex`。
节点 ID 与场景键不是同一种身份，多个节点可以使用同一场景。

客户端场景加载器构造 `data/scene/<场景键>.ini`。本次实际解压了三个场景：

| 场景 | 实际容器 | 偏移 | 解压字节数 |
| --- | --- | ---: | ---: |
| `S001.ini` | `nfs/3/321932e0` | 23,224,000 | 430,717 |
| `S002.ini` | `nfs/3/321932e3` | 16,140,256 | 222,686 |
| `S003.ini` | `nfs/3/321932e2` | 17,081,616 | 333,551 |

三份场景均含 `globe_data`、`born_area`、`revive_area`、`gateway_area`、`normal_area`、
`event_area`、`position`、`mob_patrol_mode`、`biology`、`event`、`dynamic_block` 等区段。
例如 S002 的 `born_area` 含“全球版创角出生点”注释，`globe_data` 引用 `S002.fsm`、`S002.smp`。
这是出生区、生物布置和事件数据的位置证据；所有数值列、坐标轴、朝向与刷新条件尚未完整映射。
FSM/SMP 等场景几何、导航资源本次没有解析。

2026-10-08 直接复核 `.58` 已导出的 `S002.ini`：这些不是只有名称的空区段。
`mob_patrol_mode` 有多组坐标形数值，`biology` 有生物编号/模型引用形记录，
`event` 有 `Event_Transport`、`Event_ScreenMessage` 等脚本文本。
原文为 `work/exports/18.0.1.58_21b311448cd9_skills-20261008/client-tables/scenes/S002.ini`，
SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。
区段存在及含非空记录已确认；各列语义、当前客户端消费路径、与官服实时实例的对应仍待核实。
不能据这些区段直接声称已取得完整官服刷怪点、巡逻AI、刷新调度或事件执行规则。

完整映射保存在导出的 `scene-index.json`，含每个地图 ID、场景键、容器、偏移、解压大小。
本节初次导出时，975 是已定位场景资源数，只有上述三个场景原文已导出；
当时 SQLite 的 `maps` 视图仅保存地图节点和场景键。2026-10-08 的 schema 5 已导入全部关联场景分节，
包括出生区、生物、巡逻和事件原文；入库范围不代表其字段及执行规则全部恢复。

## 已确认：地图与生物定义关联（2026-10-08，18.0.1.58）

本轮新增独立部分快照 `work/samples/18.0.1.58_21b311448cd9_scene-roster-20261008-072337-116540/`，
旧快照保持不变。安装目录的game.bin与packageindex哈希均与上述`.58`基线一致，新增容器复制前后重算一致；
选取四张地图/生物及中文表，解压S001/S002/S101/S201。没有更新统一资料库或运行服务。
新表哈希与SQLite来源表一致，名称关联另与本轮重新导出的名称TSV逐项比较一致。

### 当前版本MCP消费链

每阶段先检查13336 MCP并核对game.bin完整SHA。以下地址只属于`.58`、基址`0x140000000`：

- `0x1411FFE90`场景分派在`0x14120063B`调用`0x1411FE550`处理biology/reborn_monsters。
  第一列为场景记录key；第二列在`0x1411FE6D8`读成u32写entry+4，第三列在`0x1411FE6F9`写entry+8。
- `0x1403C5C70`在`0x1403C61E8`将entry+4传给数据管理器virtual+1520，即`0x1411D9560`，查manager+7744的map。
  `0x1411D81E0`在`0x1411D8380`构造当前`C_Biology.ini`路径，并在`0x1411D8396`通过`0x141211240`
  加载manager+7688的表；其中map+56正是manager+7744。记录读取器`0x14120F780`在`0x14120F7DE`
  读定义ID到definition+4，并在`0x14120F7E7`将其输出为map key。
  因此**场景biology第二列可直接关联C_Biology第一列ID**，不是按场景记录ID关联。
- `0x1403C0650`在`0x1403C06E8`用entry+8查询scene+224；`mob_patrol_mode`读取器`0x1411FDDF0`
  正把该区段第一列ID登记到scene+224。因此**第三列关联巡逻记录**；具体移动方式和官服执行规则仍待核实。
- C_Biology第7列由`0x14120F780`在`0x14120FD38`写definition+172。
  当前只闭合部分类别判断，不能直接将全部biology记录称为怪物；类别2/3/4对应普通/精英/首领尚为推测。

原始MCP证据在`work/exports/18.0.1.58_21b311448cd9/scene-roster-*`，
包括`scene-roster-biology-filename-binding.json`、`scene-roster-biology-table-load.json`、
`scene-roster-c-biology-definition-fields.json`、`scene-roster-patrol-consumer.json`和`scene-roster-biology-category-summary.json`。

### 实际数据对照

| 地图ID / 场景 | 当前中文名 | biology布置记录 | 能关联定义的记录 | 不同生物编号 |
| --- | --- | ---: | ---: | ---: |
| 1 / S001 | 纳维亚圣城 | 822 | 811 | 468 |
| 2 / S002 | 斯坎地渔港 | 470 | 459 | 303 |
| 101 / S101 | 白石神殿(装备)(单人) | 37 | 37 | 15 |
| 201 / S201 | 白石神殿(五人模式) | 85 | 85 | 12 |

这里计数的是文件布置记录，不是同时存活的怪物数。生物包括NPC、活动对象、机关及不同阶段的模板。
S201也被地图2210「源神副本1单」引用；不能仅由同一个scene_key推断当前运行模式。

| 场景 | 场景记录ID示例 | 生物定义ID | 中文名称 | 同定义布置条数 |
| --- | ---: | ---: | --- | ---: |
| S002 | 31 | 40325 | 垂耳羚羊 | 5 |
| S002 | 34 | 40328 | 森林步行鸟 | 5 |
| S002 | 201 | 41072 | 不死鸟 / 步行鸟国王 | 1 |
| S101 | 1 | 40730 | 蒸气巡逻兵 | 6 |
| S101 | 10 | 40727 | 大族长 / 瓦纳鲁齐 | 1 |
| S101 | 22 | 40728 | 狮族盗团领袖 / 帕帕尔‧莱恩 | 1 |
| S101 | 31 | 40729 | 古老的被诅咒者 / 启源使者‧尼诺 | 1 |
| S201 | 1 | 40843 | 蒸气巡逻兵 | 32 |
| S201 | 10 | 40840 | 大族长 / 瓦纳鲁齐 | 1 |

白石单人场景还关联40731重型机甲警卫、40732狮族盗匪、40733狮族术士、40734神殿巨岩守护者、40735蝙蝠。
五人版对应40844..40848，三项首领名称对应40840..40842；模式之间同名生物使用不同定义ID，不能混用模板。
S101第132行事件文本为「2王死亡出任務NPC」，含`Event_If_Monster 22 3 0`；
第140行为「3王死後帕帕爾出現+傳送們」，含`Event_If_Monster 31 3 0`。
这些是文件中的阶段关联证据，宏参数和完整服务端状态机尚未实现。

S002未找到对应定义的编号：13171、13369、13370、13371、13402、13704、15887、23177、23178、24834、24835。
每项保持unknown，不用场景记录ID兜底或从旧版补名。S001也有11条未匹配记录，完整清单在原始比较报告。
客户端文件中的关联已确认；是否当前官服开放、实际刷出条件、刷新计时和实时实例数量仍需官服观察验证。

新导出及完整关联报告在`work/exports/18.0.1.58_21b311448cd9_scene-roster-20261008-072337-116540/client-tables/`：
`summary.json`、`scenes/*.ini`、`scene-roster-comparison.json`。比较报告保留每条场景记录行号、原始字段和定义名称；
其初始mapping_status是MCP完成前的候选状态，最终类型绑定验证另保存在`association-verification.json`。
S101原文SHA-256为`3ca933d91e7926df01588b1a261607ebb11c381d4080a27e6182052f8cb5abd3`；
S201为`35c098cf83bc622bf591be23a8477d84caaf85353949f1739977e77fb4ad954c`。

## 已确认：源神相关附属表

以下 C 表都已解压并入库。`C_Partner*` 共用 `nfs/9/9068f5c7`，
`C_Eudemon*` 共用 `nfs/a/a56916c0`。名称体现加载模块，具体字段语义只按已核对部分解释。

| 原表 | 数据记录 | 内容线索 |
| --- | ---: | --- |
| `C_PartnerGrow.ini` | 150 | 成长数值配置 |
| `C_PartnerTalk.ini` | 3,520 | 源神 ID、名称及对话编号列表 |
| `C_PartnerMission.ini` | 1,062 | 源神任务、对话与奖励配置 |
| `C_PartnerMemories.ini` | 2,059 | 回忆配置，含地图踏点标识 |
| `C_PartnerCombo.ini` | 3,724 | 源神组合与技能编号配置 |
| `C_PartnerSoulInfusion.ini` | 636 | 灌注相关数值及效果文本 |
| `C_EudemonStarAbility.ini` | 15 | 星级能力配置 |
| `C_EudemonBackground.ini` | 251 | 源神空间背景及获得说明 |
| `C_EudemonCollect.ini` | 96 | 源神集合、奖励与加成文本 |
| `C_EudemonTalk.ini` | 236 | 对话相关配置 |
| `C_EudemonRank.ini` | 712 | 关系等级名称等配置 |
| `C_EudemonBattle.ini` | 273 | 远征关卡，如“高加索山 Ⅰ” |
| `C_EudemonBattleItem.ini` | 195 | 远征专用物品配置 |
| `C_EudemonBattleMap.ini` | 5 | 远征专用地图配置 |
| `C_EudemonBattleMission.ini` | 492 | 远征专用任务配置 |
| `C_EudemonBattleBiology.ini` | 1,116 | 远征专用生物配置 |
| `C_EudemonBattleSpell.ini` | 1,049 | 远征专用技能配置 |
| `C_EudemonBattleEnchant.ini` | 2,541 | 远征专用效果配置 |

对应的中文表也已导出和入库：`T_PartnerSoulInfusion_cn`、`T_EudemonBackground_cn`、
`T_EudemonCollect_cn`、`T_EudemonRank_cn`、`T_EudemonBattle_cn` 以及远征 Map/Mission/
Biology/Spell/Enchant 的 `T_*_cn.ini`。本次索引没有找到 `T_EudemonBattleItem_cn.ini`；
没有自行创建替代表。所有附属表逐项位置、编码、记录数与 SHA-256 在 `summary.json`。
远征专用表与普通世界表有不同表名，即使 ID 相同也不能混为同一对象。

## 已确认：编码与中文表首组

`C_MissionList.ini` 和 `C_Transport.ini` 严格 UTF-8 解码失败；严格 Big5 解码并重新编码后
与原字节完全一致。本次明确指定 Big5，没有用替换字符吞掉错误。其余 38 张表严格 UTF-8 解码通过。

带版本头的中文表在 `V.*|列数|` 后先放一组数字布局说明，再放 ID/文本记录。
例如 `T_Partner_cn.ini` 首组是 `[1,4,5,8,128,129]`，下一组才是源神 ID 1 的文本。
IDA 翻译读取器在读出列数后显式跳过这组字段。因此首组不能算作业务 ID 1，
也不能与真实 ID 1 发生重复键冲突。

新导出使用 `format_version=2`，把首组保存为 `translation_layout`，它不计入 `record_count`。
SQLite schema 2 的 `source_layouts` 单独保存编码和布局 JSON；原始 INI 字节仍完整保留。
不依据布局数字自动重写未知主表字段。

这一证据也纠正先前 NPC/物品初版统计：`T_Item_cn.ini` 的真实文本记录为 26,210，
`T_Biology_cn.ini` 为 26,005，分别比旧的固定宽度组数少 1。初版库未覆盖，仍可按旧格式复核；
业务应选择新的 schema 2 资料库，避免使用初版中的元数据伪记录。

## 样本、产物与验证

- 资源样本：18.0.1.58，`game.bin` SHA-256：
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- `packageindex` SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 新部分快照：`work/samples/18.0.1.58_21b311448cd9_tables-20261007/`。
  `manifest.json` 登记 20 个输入文件，完成时与安装目录逐个重算哈希一致；旧快照未修改。
  已捕获的 Eudemon 容器也含后来补解压的远征附属表，不需要修改完成的快照。
- 最终导出：`work/exports/18.0.1.58_21b311448cd9_tables-20261007/world-tables/`。
  含 40 份原表、五种名称 TSV、三个场景原文、地图场景索引及摘要/验证报告。
- 最终资料库：`work/runtime/sqlite/client-world-data.18.0.1.58_21b311448cd9.db`。
  schema 2，57,495,552 字节，40 张源表合计 140,616 条数据记录。
- 数据库 SHA-256：`63cbadb67294643a1f5d801a7f9c226fe2d3676c3a5793006a856041cb73a5a1`。

验证：资源头哈希、索引大小、完整 zlib 流及 Adler-32；编码/列数/数值 ID 唯一性；
C# 单事务导入并逐条读回全部 ID、顺序和字段；独立 Python 解析原表后逐条比对；
SQLite integrity/foreign key 检查及只读写入拒绝。自定义资源校验算法仍未验证。
`database-independent-verification.json` 保存独立复核报告，`database-import-*.json` 为 C# 导入报告。

资料库与业务库分离的规则沿用 [资料库决策](../../snapshots/20261016/project/client-reference-database.md)。
新增 `missions`、`maps`、`partners` 查询视图和 `GetMission`、`GetMap`、`GetPartner` 只读接口。
未接入任务进度、源神实例、背包或地图事件的业务写入流程。

## IDA MCP 依据与版本边界

本轮分析前 `uv run --frozen task ida:check` 成功，所有 IDA 读取经
`http://127.0.0.1:13336/mcp`。模块 `game.bin` 基址 `0x140000000`，仍是原位的 18.0.1.57：
SHA-256 `a787a9306bf5d1db497ec4376390a10da2e803517515eb43b4e914e0a9ad13da`。
以下地址只属于该 IDA 样本；18.0.1.58 使用实际资源哈希/解压内容验证，没有套用旧版内存地址。

| 地址 | RVA | 静态依据 |
| --- | --- | --- |
| `0x1411D7D40` | `0x011D7D40` | 中央游戏数据加载入口 |
| `0x141216B80` | `0x01216B80` | C_Mission 路径与读取调用 |
| `0x14120D5C0` | `0x0120D5C0` | C_MissionList 路径与读取调用 |
| `0x1411EB020` | `0x011EB020` | C_Node 路径与读取调用 |
| `0x141242CF0` | `0x01242CF0` | C_Transport 路径与读取调用 |
| `0x141257B30` | `0x01257B30` | C_Partner 路径与读取调用 |
| `0x141258710` | `0x01258710` | C_PartnerGrow 加载 |
| `0x1412599A0` | `0x012599A0` | C_PartnerTalk 加载 |
| `0x14125AB60` | `0x0125AB60` | C_PartnerMission 加载 |
| `0x1411F6840` | `0x011F6840` | C_PartnerMemories 加载 |
| `0x1412029C0` | `0x012029C0` | C_PartnerCombo 加载 |
| `0x141283370` | `0x01283370` | C_PartnerSoulInfusion 加载 |
| `0x141234210` | `0x01234210` | C_EudemonBattle 加载 |
| `0x141271330` | `0x01271330` | C_EudemonBattleMap 加载 |
| `0x1412722E0` | `0x012722E0` | C_EudemonBattleMission 加载 |
| `0x141273EE0` | `0x01273EE0` | C_EudemonBattleBiology 加载 |
| `0x1412760F0` | `0x012760F0` | C_EudemonBattleSpell 加载 |
| `0x141278D40` | `0x01278D40` | C_EudemonBattleEnchant 加载 |
| `0x1411FF9F0` | `0x011FF9F0` | 场景加载函数，识别多个区段 |
| `0x1411FFAFA` | `0x011FFAFA` | 构造 data/scene/%s.ini 路径 |
| `0x1411E4510` | `0x011E4510` | 由 C_ 文件名生成 T_*_cn.ini 翻译路径 |
| `0x1411E4CFD` | `0x011E4CFD` | 读取中文表声明列数 |
| `0x1411E4D0E` | `0x011E4D0E` | 跳过首组布局字段，之后才处理数据记录 |

MCP 原始证据在 `work/exports/18.0.1.57_a787a9306bf5/`：
`central-loader-table-paths.json` 保存各加载函数与表名；`scene-section-dispatch.json` 保存场景路径和区段分发；
`translation-layout-reader.json` 保存中文表读取逻辑。其余定位记录也保存在该目录。

## 推测 / 待验证

- 主表 ID 对应和原始字段保留已验证；跨表关联字段的完整语义、条件/奖励脚本执行规则待验证。
- 已定位场景区段；所有出生点的 ID、位置、朝向、刷新与事件字段仍需逐个读取器核实。
- 其余 972 个场景只定位资源，没有实际解压。全部场景采集需另建包含相应容器的新快照。
- 加载入口还出现 `C_CutScene.ini`、`C_SeasonPassMission.ini` 等其他系统表，本批没有解压、入库或宣称覆盖。
- 本批不是客户端所有数据表的完整清单，也不等同于可运行的任务/地图/源神服务端实现。
