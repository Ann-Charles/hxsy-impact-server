# 客户端资料表与字段查询

2026-10-11道具续追：`data_item`/`data_item_mall`各14列、`data_store`的40组商品ID/数量，共108列已物理改名。
新查询使用`lifetime_unit_raw`/`lifetime_value_raw`、`price_type_raw`/`base_price_raw`、`description_base`、
`type_parameter_0_values_raw`到`type_parameter_3_values_raw`、`attack_attribute_raw`、`tooltip_text_id_raw`及三个参数，
商品使用`goods_1_item_id_raw`/`goods_1_quantity_raw`直到40组。原字段值、ID、原文和来源BLOB不变，
前批完成时未知主表27列与商店42列仍编号；[前批字段与验证](../../../implementation/items/item-field-semantics-20261011.md)。
主表续追又命名原3/4、39/40、47..50、55、57..61、68，两表共新增30个物理列。
新查询使用`equipped_model_reference_raw`、`ground_model_reference_raw`、`maximum_target_distance_raw`、
`attack_speed_tenths_raw`、四项附加`base_*_raw`、`repair_price_per_durability_hundredths_raw`、
`sacred_energy_1_effect_id_raw`到3档、`rank_requirement_type_raw`/`required_rank_raw`及`chat_link_policy_raw`。
原始值及41294行身份不变，当前各主表剩12个编号字段；[完整27列清单与单位/生效边界](../../../implementation/items/item-main-fields-remaining-20261011.md)。

2026-10-11任务字段消费者续追：`data_mission`累计实际命名19个原匿名列，剩9列待确认；8张相关表累计命名69个原匿名列，剩15列待确认。最新30列包含任务说明/积分、伙伴任务物品要求与提示、远征标题及赛季目标/积分/传送。新导入和事务迁移共用同一映射，Catalog保留原序号与原文，见[消费者续追记录](../../../implementation/quests/quest-field-consumers-20261011.md)。

2026-10-11 冒险百科：`data_treasure_index`与`text_treasure_index_cn`共17个已确认列已原子具名，
新查询使用`subcategory_id_raw`、`item_template_id_raw`、`capability_1_threshold_raw`、
`location_map_coordinates_raw`、`currency_11_cost_raw`等；[字段与当前样本证据](../../../implementation/character/adventure-encyclopedia-data-20261011.md)。
公共语义迁移可指定来源范围，原始序号/原文/ID保持；未确认的百科列仍保留序号。

2026-10-10 装备研究同步：物品/商城物品的品质、部位、六轴基础属性及组合/效果的已确认列，
与GM道具页一起补齐语义映射、字典和物理迁移；[字段清单与验证](../../../implementation/tools/gm-item-equipment-reference-20261010.md)。
例如查询使用 `data_item.quality_code_raw`、`base_attack_raw`、`combo_group_raw`，
组合效果使用 `data_item_combo.effect_id_raw`，效果宏使用 `data_enchant.macro_1_id_raw`。
保留原始TEXT及字段序号；品质1颜色和未确认附加属性不作推断。

2026-10-10 战斗接入同步：C_Biology原始27已确认并原子改名为
`data_biology.template_attribute_code_raw`，导入、字段字典与Catalog同步。
当前Impact parser/getter证据、来源哈希及27006行迁移不变验证见
[统一战斗字段记录](../../../implementation/combat/unified-combat-attributes-20261010.md#当前资料与字段已确认)。

2026-10-10 16:25 更新：C_Level、C_Spell、T_Spell_cn 共15个已确认匿名列已物理改为语义名，
字典与导入器同步，原始序号/原文/来源保留。下文原序号名称属于登记历史；新查询使用
[语义映射与迁移记录](../../../implementation/tools/server-reuse-integration-20261010.md#字段物理改名)。
确认字段须同批命名，执行[复用契约](server-reuse-contract.md)，不能再只登记证据而保留匿名列。

> 2026-10-09 文档校正：核心schema5与模型扩展版本分别登记；后续KFM元数据、字段与原始payload仍存同一规范库，见[模型扩展约定](client-reference-database.md)。文本表总量不包含模型资源，旧库文件SHA不是同版本补库后的永久身份。

日期：2026-10-08。当前库为 work/runtime/sqlite/impact_client_18_0_1_58.db，schema 5。
命名、主键和版本规则见 [客户端资料库](client-reference-database.md)。

2026-10-10 已新增 `model_actions`：动作ID、KF路径和sequence index独立成列，
通过 `model_resource_id` 关联 `model_resources`，动作ID只在同一模型内唯一。
当前12模型共4,766动作；小兔子及技能关联SQL示例见[动作查询与入库记录](../../../research/impact/client-model-action-sql-20261010.md)。

`data_level.field_002` 的当前正常经验UI阈值证据和字典写入状态见
[等级经验字段登记](../../../research/impact/client-level-experience-field-registration-20261010.md)；当前等级N查下一等级client_id=N+1。

## 表名约定

| 原文 | SQL 表 | 常用视图 |
| --- | --- | --- |
| C_Item.ini | data_item | items |
| C_Biology.ini | data_biology | biology |
| C_Mission.ini | data_mission | missions |
| C_Node.ini | data_node | maps |
| C_Partner.ini | data_partner | partners |
| C_Spell.ini / C_Enchant.ini | data_spell / data_enchant | 直接查询 |
| T_Item_cn.ini / T_Spell_cn.ini | text_item_cn / text_spell_cn | 物品视图含中文名称 |
| C_PartnerGrow.ini 等 | data_partner_grow 等 | 直接查询 |
| Motion.ini 等 | config_motion 等 | 直接查询 |
| S*.ini 的 biology / event 等分节 | scene_biology / scene_event 等 | 按场景筛选 |
| 未恢复名字的资源 | data_unresolved_<16位资源哈希> | 名字与语义待验证 |

data_* 与 text_* 的蛇形命名来自源文件名；不是根据玩法猜测命名。
source_tables 记录每份原文；source_layouts 记录其分节、实际 SQL 表、列数与记录数。
field_dictionary 记录每个原始字段的位置、SQL 映射、确认状态与证据。
source_payloads 存完整原始 BLOB，source_extra_fields 存超长记录的逐字段子表。
map_scene_links 按原始地图 ID 关联地图行主键与场景来源主键。

## 字段类型与主键

C_Spell 原64保留 field_064，字典语义状态仍为 unverified，但 evidence 记录已确认的 BYTE 布局；
原65保留 field_065，正值十分之一秒的 tooltip 映射为 confirmed，负值等运行含义仍待验证。
证据范围及窄更新见[技能根效果字段登记](../../../research/impact/client-spell-root-field-registration-20261010.md)。

C_Level 原第4..9列的当前 UI 等级基础六轴证据由角色属性与成长负责人确认，
导入与字典登记保留 field_004..009 原列名，具体语义、哈希限定和窄元数据更新见
[等级字段登记](../../../research/impact/client-level-field-registration-20261010.md)。这不代表完整服务器最终成长公式。

用户表统一 id INTEGER PRIMARY KEY AUTOINCREMENT。实体原始键为 client_key，数值查询键为 client_id。
原客户端 ID 和库内自增 ID 必须区分。前导零、字符串键、负数和重复记录均保留。
未知源字段为 TEXT field_XXX，XXX 是从 1 开始的原字段序号；首字段为 client_key。
已确认的 name_base、scene_key 等沿用当前 .58 客户端证据。
通用资源上下文为 resource_scene_key，避免与地图原文的 scene_key 同名。

物品筛选列 item_type / required_level / stack_limit / initial_durability / class_mask
为 INTEGER 生成列，各自原文存对应 *_raw 字段；无效数值返回 NULL，原文保留。
普通技能与效果全部字段已经拆列，尚未确认的列仍为原序号。
多值列表和脚本原文仍需后续语义分析，不能仅因入库就用于执行任务或战斗规则。

## 查询示例

```sql
-- 查游戏模板 ID，同时显示库内行主键。
SELECT id, client_id, client_key, display_name, item_type, required_level, stack_limit
FROM items WHERE client_id = 10067;

SELECT id, client_id, display_name, required_level
FROM items WHERE item_type = 2 AND required_level >= 50
ORDER BY required_level, client_id;

SELECT id, client_id, display_name, scene_key FROM maps WHERE client_id = 2;
SELECT id, client_id, display_name, title_cn FROM partners WHERE client_id IN (1, 2);
SELECT client_id, display_name FROM missions WHERE client_id = 1030;

-- 普通技能、对应中文名称：通过源字段字典查名称在哪一列，再 SELECT。
SELECT source_column, sql_column, meaning_status
FROM field_dictionary WHERE source_table = 'T_Spell_cn.ini' ORDER BY source_column;
SELECT id, client_id, field_002 FROM text_spell_cn WHERE client_id = 1;

-- 按名称查场景生物布置，field_002 是已确认的 C_Biology 原始 ID。
SELECT r.id, r.client_key, r.field_002 AS biology_client_id, b.name_cn
FROM scene_biology r
LEFT JOIN biology b ON b.client_id = CAST(r.field_002 AS INTEGER)
WHERE r.resource_scene_key = 'S101' AND r.section_name = 'biology';

-- 地图到场景的显式关联。
SELECT m.client_id, m.display_name, s.scene_key
FROM map_scene_links l JOIN maps m ON m.id = l.map_row_id
JOIN source_tables s ON s.id = l.scene_source_id WHERE l.map_client_id = 101;

-- 重复客户端键保持不同的自增主键。
SELECT id, client_id, client_key FROM text_enchant_cn WHERE client_id = 146983;

-- 长数组第 257 个以后的值都在子表，字段序号从 1 开始。
SELECT e.field_ordinal, e.value
FROM source_extra_fields e JOIN source_tables s ON s.id=e.source_id
WHERE s.scene_key='S823' AND e.section_name='dynamic_block' AND e.source_row=149
ORDER BY e.field_ordinal;

-- 完整资料清单（空表也保留）。
SELECT s.table_name, s.kind, l.section_name, l.sql_table, l.column_count, l.record_count
FROM source_tables s JOIN source_layouts l ON l.source_id=s.id
ORDER BY s.table_name, l.section_name;
```

client_id/client_key 有非唯一索引。物品类型/等级、主要名称、场景键/分节/行号及子表字段定位有索引。
包含关键词 LIKE 搜索通常仍需扫描，未建立全文索引。
缺翻译返回 NULL，display_name 回退原名称；不对应主表的翻译记录仍保留。
主表唯一定义接口拒绝歧义，通用 ClientResourceCatalog 返回所有匹配行。

当前结构代码为 ClientResourceSchema.cs、ClientResourceImporter.cs、ClientResourceCatalog.cs。
原 42 份资料的字段语义证据沿用 ClientRelationalSchema.cs 和现有 findings。
旧 schema 1–4 只作为历史兼容读取；当前发布工具统一构建 schema 5。

## 只读 MCP 查询入口

2026-10-13 起，临时查库优先走只读 SQLite MCP，不再为此新建一次性 Python 脚本。

| 项 | 值 |
| --- | --- |
| serverName / 工具前缀 | `sqlite` / `mcp__sqlite__*` |
| 服务脚本 | `scripts/dev/sqlite_mcp.py`（stdio，`uvx --with "mcp>=2,<3" python …`） |
| 自检脚本 | `scripts/dev/check_sqlite_mcp.py` |
| profile 条目 | `mcp-sqlite-reference`（`~/.dsh/profiles/desktop/cordis.patch.yml` 与 `~/.dsh/profiles/web/cordis.patch.yml` 的 `@deepseek-ai/dsh-mcp-client` 插入项） |
| Codex 配置 | `~/.codex/config.toml` 的 `mcp_servers.sqlite`，已启用；使用绝对路径启动同一脚本并绑定当前规范资料库 |
| 默认库 | `work/runtime/sqlite/impact_client_18_0_1_58.db` |
| 命令 | `uvx --with "mcp>=2,<3" python scripts/dev/check_sqlite_mcp.py`；任务别名 `uv run --frozen task mcp:sqlite:check` / `mcp:sqlite:serve` |
| 自检原始记录 | `work/tmp/sqlite-mcp-check/check-20261013.log` |

工具：

- `read_query(sql, max_rows)`：单条 `SELECT/WITH/EXPLAIN` 或只读 `PRAGMA`；默认 200 行、上限 2000 行，截断在 `truncated` 标记；BLOB 只回长度，超长文本按 `MAX_CELL_CHARS` 截断。
- `list_tables(name_like)`、`describe_table(table)`：表/视图清单，以及列、索引和当前行数。
- `database_info(include_hash)`：路径、大小、修改时间、`application_id`、schema 版本与 `dataset` 身份，可选全文件 SHA-256。
- `field_dictionary(source_table, sql_table, limit)`：按来源返回 `source_tables`、`source_layouts`、`field_dictionary`，用于取值前先确认字段语义。

只读边界为三层：连接使用 SQLite `mode=ro` URI，设置 `PRAGMA query_only`，并用 authorizer 拒绝 INSERT/UPDATE/DELETE/CREATE/DROP/ALTER/ATTACH/DETACH 等写操作码；语句层只放行 `SELECT/WITH/EXPLAIN/PRAGMA`，一次调用只允许一条语句。自检覆盖 delete、insert、update、drop、attach、create、`pragma journal_mode=wal` 与多语句共八类写入尝试，全部被拒绝且库文件 SHA-256 前后一致。

MCP 只替代查询通道：字段确认、原始 `client_id`/`client_key` 查询、样本哈希与 `dataset` 身份核对等证据要求不变；写库、补表和字段具名仍走 `client:db:import`、`client:fields:rename` 等既有任务。profile 改动对新会话生效，`desktop` profile 在改动后热加载；`failOnStartupError: true` 使连接或工具同步失败直接报错，而不是静默缺少工具。

2026-10-13 已另行通过 `codex mcp add sqlite` 接入当前 Codex。从 `codex mcp get sqlite --json` 读取实际配置，按该配置完成 stdio 握手、五个工具枚举及 `items` 单行查询，均成功；最小检查脚本位于 `work/tmp/sqlite-mcp-check/codex-smoke.py`。已有只读自检记录继续复用，本次未重复执行写入拒绝检查或服务端测试。当前聊天尚未暴露 SQLite 工具时，重新开启聊天或重启 Codex 后使用。

本机 2026-10-13 观察：凡由 `go-task` 子进程再拉起 `uv` 的任务（既有 `uv run --frozen task doctor`、`task ida:check` 与本次新增任务都一样）都会在 uv 启动阶段报 ``failed to open file `…\uv\cache\sdists-v9\.git`: 拒绝访问`` 并以 exit 201 失败；同一命令由 `pwsh`/`cmd` 直接运行正常。该现象与本次改动无关，自检因此在修复前以直接命令为准，任务别名在环境恢复后同样可用。
