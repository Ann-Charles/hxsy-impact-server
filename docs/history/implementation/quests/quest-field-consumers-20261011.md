# 任务未知列的当前客户端消费者续追（2026-10-11）

本批新增确认并物理改名30列：任务主表2列、相关表28列。主表原11个未知列剩9个，相关8表原43个未知列剩15个。
结论来源为当前 Impact .58 的实际读取器、转换器和消费函数，不以数据形状、旧版字段名称或 V15 布局代替证据。
前两批历史记录见[首次命名](quest-field-semantics-20261011.md)和[相关表续追](quest-field-semantics-continued-20261011.md)。

## 样本与访问

开始分析前执行 `uv run --frozen task ida:check`，随后通过 MCP13336 核对 `server_health`、模块、基址与输入 SHA256：

- 模块 `game.bin`，基址 `0x140000000`，SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 资源索引 SHA256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 原位 IDB `work/database/gamebin/game.bin.i64` 未移动、覆盖或修改。本批没有使用 V15 作为字段语义证据。
- 下文地址均为当前样本 VA；RVA = VA − `0x140000000`，原列序号从1开始。

先查询正式库 `source_tables/source_layouts/field_dictionary/source_payloads`。源哈希限定与前批相同，
代码中的 `ClientMissionFieldEvidence` / `ClientQuestRelatedFieldEvidence` 为导入、字典与迁移共同使用的唯一语义登记。
所有 MCP 原始结果、完整函数的定向摘录、字典清单及正式库前后证明位于
`work/exports/18.0.1.58_21b311448cd9/quest-field-consumers-20261011/`。
大型反编译结果默认截断时，另经 MCP `py_eval` 从完整 cfunc 提取对应消费窗口；没有将前500行未出现当成未消费证据。

## 新增确认与实际列名

| 来源 / 原列 | 新 SQL 列名 | 当前消费者与边界 |
| --- | --- | --- |
| C_Mission / 26 | description_base_raw | 原始 string+376；`1406A8830@1406A8C4A` 经 Catalog virtual968 → `1411DBED0` 取原始记录，`1406A8C5B` 复制说明，`1406A8CE1` 交给 `1406B9360` 作为任务提示正文，再显示目标和奖励。 |
| C_Mission / 28 | journal_rank_points_raw | 原始 WORD+414 → 运行时 WORD+1032；`140E85450@140E85770` 的实际机器指令读取 `[rsi+408h]`，`140E8577E` 格式化为整数并写 `RankPoint`。`140E8D860@140E8E3C9/140E8E3D8` 也显示同一积分。不是自动接取开关。 |
| T_Mission_cn / 3 | journal_group_raw | 当前原生翻译函数 `141216510@141216930/141216962` 将原3写到原始+104，`141216A78..141216A97` 复制到运行时+88；`140E8BD80` 以其建立日志分组树。 |
| T_Mission_cn / 4 | description_raw | `141216510@1412169CF/141216A02` 将原4写到原始+376，再由上述任务提示正文链使用。主表说明与译文对应现在有消费证据，不只依赖翻译表头。 |
| C_PartnerMission / 4 | panel_label_text_id_raw | `140DFBD10@140DFBD5B` virtual1384 → `1411DC410` 取记录，`140DFBD74` 将 DWORD+12 经文本 virtual896 解析，显示到控件 a1[156]。控件文本角色已确认，具体任务阶段未指定。 |
| C_PartnerMission / 6 | additional_message_text_id_raw | `140DDE6D0@140DDE77A` 将 DWORD+20 经文本 virtual896 解析，与原5消息连接，`140DDE8D3` 送到 `140DFAF00`。不命名成接取或奖励阶段台词。 |
| C_PartnerMission / 7,9,11,13 | required_item_1_options_raw .. required_item_4_options_raw | `14125A8C0` 建立四个槽位到候选物品 ID 向量的 map+24；`140DFBD10` 经物品 virtual776 解析候选，`140846E70` 将同一映射复制到背包选择流程。保留分号候选原文。 |
| C_PartnerMission / 8,10,12,14 | required_item_1_quantity_raw .. required_item_4_quantity_raw | 同一读取器构造数量 vector+40；同一面板按槽位取数量并与候选物品一起显示；背包选择流程读取同一数量容器。 |
| C_PartnerMission / 16..19 | required_item_1_tooltip_id_raw .. required_item_4_tooltip_id_raw | vector+72；`140DFBD10` 按槽位取值，`140DFBF49` 转为字符串，调用 `140F5AE90` 设置 `Tip` 属性。确认提示引用，不进一步猜测其命名空间，也不是奖励数量。 |
| C_PartnerMission / 20 | configured_item_required_quantity_raw | WORD+96；`140DFBD10@140DFC0D8` 显示配置项所指物品的数量，`140846E70@1408472B0` 用相同数量约束背包选择。不在服务端增加固定物品 ID。 |
| C_EudemonBattleMission / 2 | heading_name_base_raw | string+8；`140A1F780` virtual1800 → `1411DB150` 取远征任务，`140A1EF10@140A1F3FD` 追加标题名称，`140A1F7EA/140A1F7FC` → `140E5CB50@140E5CB9A` 显示组合标题。 |
| C_EudemonBattleMission / 3 | heading_prefix_base_raw | string+40；`140A1EF10@140A1F0A8` 先以 `BlueMarkNormal` 样式构造标题前缀，再追加原2。只按显示角色命名，不猜成地图或 NPC 引用。 |
| C_SeasonPassMission / 3 | display_order_raw | WORD+70；`140AE8DA0@140AE8E8C` 作为有序任务行键，已领取状态另加100000。 |
| C_SeasonPassMission / 4 | objective_text_id_raw | DWORD+72；`140AE4FF0@140AE5187` virtual2144 取记录，`140AE51B3` 送 `140AE6C80`，各目标分支以文本 virtual896 读取此格式引用。 |
| C_SeasonPassMission / 5 | tab_category_raw | DWORD+76；`140AE3F50@140AE400B` 将类别1/2路由到 `140ADC700` 对应界面容器。具体枚举标签保留待验证。 |
| C_SeasonPassMission / 6 | objective_kind_raw | DWORD+80；`140AE6C80` switch 决定目标格式化及目标资料查询类别。只确认选择器角色。 |
| C_SeasonPassMission / 7 | icon_reference_raw | string+88；`140AE6C80` 复制 a2+11，经 `140576820` 格式化资源，在 `Image` 属性写入 `140F66E80`。 |
| C_SeasonPassMission / 8 | objective_target_ids_raw | 分号 vector+120；`140AE6C80` 复制 a2+15，按目标 kind 选择物品等不同资料库解析。保留原始复合内容，不把所有目标当作物品 ID。 |
| C_SeasonPassMission / 9 | objective_required_count_raw | WORD+144；`140AE6C80` 将运行时进度与该数值填入文本10024“任务目标：%s1/%s2”，经 `140F5A980(a1[39])` 显示。 |
| C_SeasonPassMission / 14 | reward_activity_points_raw | DWORD+184；`140AE6C80` 经 `140F80A50` 格式化，连接文本200014“获得活跃积分：”，经 `140F5AB90(a1[48])` 显示。 |
| C_SeasonPassMission / 16 | auto_teleport_destination_raw | `14127FA20` 拆四元组到 DWORD+48、float+52/+56、DWORD+60；`140AE2C90@140AE318A` 在自动传送确认文本9938分支把元组送 `1403A55D0`，后者构造事件并提交 `14107EB40`。面板按+48/+60启用传送按钮。保持整体原文，各分量引用命名空间尚未全部确认。 |

## 仍未知的24列

| 来源 | 原列 | 已读清 / 尚缺证据 |
| --- | --- | --- |
| C_Mission | 7、8 | mask0x08 控制的复合数值及转换已读清；日程/次数/期限角色与单位未确认。 |
| C_Mission | 14、22 | 进入运行时+144/+448；未限定实际选择/展示消费条件。 |
| C_Mission | 23 | 原始 string+304 未见转换器直接复制；不能仅依据物品列表形状称作可选奖励。 |
| C_Mission | 25、27 | 原25全空，原27仅两行99；未限定语义消费者。 |
| C_Mission | 29 | `141217130` 按 context+8 的位下标过滤；具体 context 身份未确认，源值全0。 |
| C_Mission | 30 | 少量分号引用；关联对象类型和消费链未确认。 |
| C_MissionList | 33 | 当前读取器跳过；仅一行类似备注，不能凭形状命名。 |
| C_PartnerMission | 2、3、15 | DWORD+4/+8/+64；尚不能确认任务所属对象、阶段或奖励引用。 |
| C_EudemonBattleMission | 4、7、8、9 | WORD+72、DWORD+116/+120/+124；尚未限定排序/对话阶段的消费链，后三列源值为空。 |
| C_SeasonPassMission | 2、10、11、12、15 | WORD+68/+146、读取器跳过的两列、DWORD+188；所属期/状态位及日期业务尚未确认。 |
| T_EudemonBattleMission_cn | 2、3 | C 表两个标题文本的 UI 角色已确认；该翻译源各槽位到 C 行的原生翻译回写尚未限定，仍保持编号。 |

这些列继续使用原 `field_XXX`、`unverified` 与来源限定的缺口；没有用推测强行补齐字段名。
位掩码和枚举字段即使已确认其角色，也不代表所有 bit 或枚举值已确认。

## 同步实现和验证范围

新名称登记由导入器直接建物理语义列和字典；已有库经 `ClientSemanticFieldNames.RefreshSources` 同事务刷新证据并执行真实 `ALTER TABLE ... RENAME COLUMN`。
共享 `ClientResourceCatalog` 仍按 `source_column` 投影全部原始字段。`QuestSourceColumns` 增加说明和日志积分的零基序号，脚本消费者继续使用同一映射。
没有新增并行 CSV/JSON 业务资料，也没有改变任务接取、交付或奖励逻辑。

定向测试覆盖新导入、旧匿名库迁移、9表全部100591行身份/值/顺序、迁移幂等字节不变、错误样本拒绝以及跨表冲突完整回滚。
相关表迁移族由41列扩至69列，主表由17列扩至19列；已有语义化任务名称另保留。
只执行 `server:quest:fields:check` 的5个定向组及指定服务端文件的 `server:reuse:check --database`，不执行全量检查。

## 正式库交付结果

迁移前已保存独立 SQLite 备份 `work/runtime/sqlite/backups/impact_client_18_0_1_58-quest-consumers-20261011.db`。
来源限定迁移实际返回 `Confirmed semantic columns renamed: 30`，字典刷新与全部改名在同一事务提交。
`before-canonical.json` / `after-canonical.json` 对9表全部100591行逐表核对原序号投影、原值、raw_text、SQLite id、source_id、source_row及归档 payload SHA256，全部不变。
迁移后的全部确认字段均有同名物理列，未知列仍使用编号；主表为1个键/20个confirmed/9个unverified，相关表为8个键/70个confirmed/15个unverified。

测试及工具编译均0警告/0错误；`server:quest:fields:check` 的5个定向组通过。
最终 `server:reuse:check --files ... --database ...` 对5个指定服务端文件及已迁移规范库通过，格式差异检查通过。
日志分别为 `work/logs/20261011/quest-consumer-fields-check.log`、`quest-consumer-tools-build-final.log`、
`quest-consumer-canonical-migration.log`、`quest-consumer-reuse-check-final.log`。

迁移前核对进程命令行和服务端DLL哈希，只暂停两个实际资料库消费者，19:58恢复原部署：
服务端 `work/runtime/server/a5011527d5bb46b0b374250579f4a4d4/Impact.Server.dll`，
SHA256 `082111208a00c2e152940da51da3c7bb07d0dbdac8129eeacff6151f612a82f1`；GM恢复原 `4f4c68de08e94785a837afa491bdd7c9` 快照。
服务端 health 为 ready、GM 为 local-resources，两端 stderr 均为0字节。具体进程、哈希与健康响应见私有 `runtime-restored.json`。
本批为字段资料更新，没有将工作区其他在途业务部署到运行服。
