# 任务字段语义续追与正式列名迁移（2026-10-11）

## 样本与边界

本轮开始先执行 `uv run --frozen task ida:check`，再经 MCP13336 的 `server_health` 和
`ida_nalt.retrieve_input_file_sha256()` 核实原位 `game.bin`：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址 `0x140000000`。
资源索引 SHA256 为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
下述地址均属于当前 Impact .58；RVA 为 VA 减基址。本轮没有使用 V15 地址或旧客户端地址作为字段证据。
旧 .57 文档中的入口只用于定位候选范围，实际函数起点、路径、字段和消费者全部重新经当前 MCP 查询核实。

先查询正式资料库的 `source_tables/source_layouts/field_dictionary/source_payloads`；每张源表的归档字节
SHA256 必须与登记值一致。数据来自 `work/runtime/sqlite/impact_client_18_0_1_58.db`，未建立并行资料副本。
原始 MCP 查询、导入/迁移前后证明放在
`work/exports/18.0.1.58_21b311448cd9/quest-field-semantics-continued-20261011/`。

## 本轮新增已确认的任务主表列

原列序号从 1 开始。继上一批 10 个实际重命名后，本轮新增 7 个，原先 18 个待确认列降为 11 个。
主表最终为 1 个原始主键、18 个已确认列、11 个待确认列。

| 原列 | 实际 SQL 列名 | 当前解析位置与消费证据 |
| --- | --- | --- |
| 2 | icon_reference_raw | 原始行 string+8；virtual968 → `1411DBED0` 返回原始任务记录；`140E45DD0` 返回 +8 字符串；`140E8D860` 格式化后写任务日志 Icon 控件属性。不能因运行时转换器未复制它就认作无用列。 |
| 4 | mission_level_raw | 原始 BYTE+80 → 运行时 WORD+120；`140E8D860@140E8DAA7` 与玩家等级相减，用于任务名难度颜色。表示任务展示等级，不自动解释为接取最低等级。 |
| 5 | mission_kind_raw | DWORD+84 → 运行时+72；`140E890D0@140E89229` 按此值选择进行中任务类型标签；`140E87710` 也据此路由任务/声望窗口。未把所有枚举值翻译成猜测名称。 |
| 6 | mission_flags_raw | DWORD+92 → 运行时+80；当前转换器按 mask0x08 控制复合字段，解析器将 mask0x08 任务另建索引。确认位掩码角色，其他 bit 的具体业务含义仍待验证。 |
| 9 | journal_group_base_raw | string+104 → 运行时+88；`140E8BD80@140E8CCA2/140E8CD52` 按此字符串建立任务日志分组树。 |
| 11 | accept_item_id_raw | DWORD+140 → 运行时+132；`140E3AD20` 接取分支 virtual776 → `1411DBB60` 查询物品 map+648。中央 `1411D81E0` 的共享物品加载器 `1411E7D00` 使用 manager+592、map+56，确认同一物品库。 |
| 18 | turn_in_item_id_raw | DWORD+252 → 运行时+436；`140E3AD20` 交付分支使用相同物品 getter。不是 NPC 定位字段；列名不承诺自动扣物行为。 |

任务读取仍由 `ClientResourceCatalog` 按字典的 `source_column` 顺序投影，再交给现有 `ClientQuestCatalog`。
`QuestSourceColumns` 同步登记新语义对应的零基序号；本轮不增加接取条件、奖励或协议行为。

## 其他任务相关表

| 源表 | 原列数 / 行数 | 本轮新增实际列名 | 解析与消费者 |
| --- | --- | --- | --- |
| C_MissionList.ini | 33 / 1 | 原2 accept_npc_id_raw；原3..32 mission_1_id_raw..mission_30_id_raw，共31列 | 当前 `14120DA60` 构造源路径并指定 row `14120D830`；30个任务 ID 建立 `141FBFC78` 反查索引。`140CDBEB0` 按任务 ID 取列表，再取列表+4、经 Biology virtual1520 作为接取 NPC 导航目的地。原33被跳过，保留匿名。 |
| C_PartnerMission.ini | 20 / 1062 | 原5 message_text_id_raw | 当前 `14125B000` → `14125A8C0`；`1408370D0` virtual1384 → `1411DC410` 取记录+16，通过文本 virtual896 解析后显示。精确任务阶段未确认，未命名为接取/领奖台词。 |
| C_EudemonBattleMission.ini | 13 / 492 | 原5 portrait_reference_raw；原6 initial_dialogue_id_raw；原10..13 reward_item_1_id_quantity_raw..reward_item_4_id_quantity_raw，共6列 | 当前 `141272780` → `141272190`；`140A1F780` virtual1800 → `1411DB150`，经 `140E611B0` 交给界面。`140E61270@140E61308/140E6138C` 将 string+80 拼 .dds 并加载 chroimage；原6 DWORD+112 初始化对话向量，再由 virtual960 读台词。4个奖励槽拆 itemId;quantity，经物品 virtual776 验证非零 ID/数量并进入奖励列表+128。 |
| C_SeasonPassMission.ini | 16 / 58 | 原13 reward_command_script_raw | 当前 `141280380` → `14127FA20`；string+152 为诊断中的 RewardCmds，按 #/: 拆分、经 `141295AA0` → 公共 `141294C20` 解析。原11/12被跳过，不能只因日期形状就命名为生效时间。 |
| C_Dialogue.ini | 2 / 46273 | 原2 dialogue_markup_base_raw | 当前 `14123F040` → `14123EE50` 读 string+8；`1411DA270` 返回文本，`140E3E460` → `140E36230` 排版任务台词。保留 markup 原文，不当成服务端事件脚本。 |
| T_Dialogue_cn.ini | 2 / 45486 | 原2 dialogue_markup_raw | 当前对应译文表仅一列正文；`1411E49B0` 为当前翻译加载链，C_Dialogue 原2经 `1411E47C0/1411E4780` 翻译标识路径。源码和译文分开保留。 |
| T_Mission_cn.ini | 4 / 3336 | 无新增；原2既有 name 保留 | 同批刷新来源限定的字典证据；原3/4的译文到实际控件对应尚未确认，保留 field_003/004。 |
| T_EudemonBattleMission_cn.ini | 3 / 492 | 无新增 | 当前读取器会本地化两个字符串，但各自界面角色未确认；保留 field_002/003，补来源限定的缺口证据。 |

相关表共新增41个实际列名，加主表7个，本轮合计48个。8张相关表共93列：8个原始主键、42个已确认列、43个待确认列。
任务及相关表合计9张、100591条原始记录；不以通过预检的任务数代替字段接通率。

## 仍保留的主表 11 列

| 原列 | 当前已读清的布局/控制流 | 缺口 |
| --- | --- | --- |
| 7 | BYTE+96/WORD+98，mask0x08门控，进入运行时+122/+152/+126 | 复合参数的日程、重复或期限角色未核实。 |
| 8 | DWORD+100，mask0x08门控，进入运行时 WORD+124 | 单位及业务角色未核实。 |
| 14 / 22 | DWORD+368/+372 → 运行时+144/+448 | 选项/呈现控制的实际消费者未核实。 |
| 23 | string+304，当前转换器没有直接消费 | 不能依据形似奖励物品列表就称作可选奖励。 |
| 25 | DWORD+40 → 运行时+1024，当前全为空 | 无有效实例和已限定消费者。 |
| 26 | 本地化 string+376 | 文本形状像简介，实际显示/追踪消费者未核实。 |
| 27 | WORD+412，两行99，其余空 | 值99含义和消费者未核实。 |
| 28 | WORD+414 → 运行时+1032，部分为1 | 不能仅据1/空推断为自动接取或布尔开关。 |
| 29 | DWORD+416；`141217130` 用 context+8 作为位下标过滤，当前全部0 | context具体业务身份未确认；不命名为区域/版本掩码。 |
| 30 | string+424，少量分号组合引用 | 关联对象类型和消费链未核实。 |

其余相关表匿名列也保留 original 序号与来源哈希；源码读到的布局单独记入字典，不升级为语义确认。

## 同步实现与验证

- `ClientMissionFieldEvidence` 更新主表确认名及证据；新增 `ClientQuestRelatedFieldEvidence` 同时维护相关表确认名、已读布局和缺口。
- `ClientSemanticFieldNames` 注册新名，源限定迁移沿用样本、资源索引、归档 payload 验证和同一 SQLite DDL 事务；无新增列名的两张译文表可以同事务刷新缺口证据。
- `ClientResourceImporter` 新导入直接建立语义列名和对应字典；迁移后 Catalog 继续按原始序号读取，不靠别名或并行硬编码资料。
- 定向验证覆盖主表3391行和8张相关表全部97200行：新导入、匿名旧库迁移、所有行 ID/字段/顺序不变、重复迁移数据库字节不变、跨表冲突完整回滚、错误样本拒绝。
- `uv run --frozen task server:quest:fields:check` 五组通过，编译0警告/0错误；其中两组覆盖直接受影响的任务脚本与实际交付链。未运行全量测试或全量检查。

## 正式库交付记录

正式库 source-scoped `semantic-names` 事务实际返回 `Confirmed semantic columns renamed: 48`。
随后统一字典中 `0x08` 的掩码表述，再次同源迁移返回0个 DDL 改动；这里是掩码0x08（位下标3），不是位下标8。
`before-canonical.json` 与 `after-canonical.json` 对9表全部100591行逐表核对：原列顺序、字段原值、SQLite id、source_id、source_row，以及9份归档 payload SHA256 全部不变。
所有已确认列在物理表与字典中同名，不再使用 field_XXX；未知列仍为 unverified。
修改文件及正式库 `server:reuse:check --database` 通过。

迁移前核对实际PID、命令行和DLL哈希，只暂停持有资料库的两个进程，提交后恢复同一运行快照：
服务端 `work/runtime/server/a5011527d5bb46b0b374250579f4a4d4/Impact.Server.dll`，
SHA256 `082111208a00c2e152940da51da3c7bb07d0dbdac8129eeacff6151f612a82f1`；
GM `work/runtime/gm/4f4c68de08e94785a837afa491bdd7c9/Impact.Gm.dll`。
最后核实服务端health为ready、GM为local-resources，两端stderr均为空。
当前PID见私有 `runtime-restored.json`；没有部署工作区其他在途业务改动。

追加核对译文布局：T_Mission的归档 `translation_layout_json=[1,3,9,26]`，T_EudemonBattleMission为[1,2,3]，T_Dialogue为[1,2]。
T_Mission原3指向已确认的C原9，原4指向仍待确认的C原26；尚未完成当前客户端每个译文槽到对应控件的映射，因此未据布局单独命名这些未知列。
