# 静态资料结构与字段查询

库路径、样本身份、模型扩展和更新规则统一见[资料库](client-reference-database.md)。本页只维护当前资源结构与查询例子，不维护业务PG结构或本机MCP安装流水。

## 来源与结构

先核`dataset`的game_sha256/packageindex_sha256，再查`source_tables/source_layouts/field_dictionary/source_payloads`。当前通用结构使用ClientResourceSchema及ClientSemanticFieldNames；ClientRelationalSchema保留旧资料兼容映射，不能把其旧建表代码作为当前全量库结构。

| 内容 | 当前存放 |
| --- | --- |
| 来源身份、布局、字段状态 | source_tables、source_layouts、field_dictionary |
| 原文字节/超长字段 | source_payloads、source_extra_fields，保留分节/行/原序号 |
| 静态表/中文/表现配置 | data_*、text_*_cn、config_* |
| 场景各分节与关联 | scene_*、map_scene_links |
| 模型、原始KFM与动作 | model_resources及对应metadata/fields、model_actions及来源/字段扩展 |

实体以库内自增id作主键，原始client_key完整保留，纯数字键提供client_id；查询与网络引用只用原ID。重复原键返回全部来源，唯一定义接口遇歧义明确失败。原空串与未出现的NULL不同，长数组不能截断；模型action_id仅在对应模型内唯一，sequence_index不是动作ID。

## 具名字段与未知字段

已确认语义必须使用实际SQL语义列，字段字典保留原序号/原文/证据。以下名称来自当前具名映射源码，不能再用旧field_列或查询别名代替完成迁移：

| 来源 | 当前语义列示例 |
| --- | --- |
| C_Level | normal_experience_threshold_raw、base_damage_raw、base_critical_raw、base_speed_raw、base_max_hp_raw、base_defence_raw、base_dodge_raw |
| C_Partner | star_1_attack_grade_raw / star_1_critical_grade_raw / star_1_speed_grade_raw / star_1_max_hp_grade_raw / star_1_defence_grade_raw / star_1_dodge_grade_raw，至star_4六轴 |
| C_PartnerGrow | attack_grade_1_raw至attack_grade_10_raw；critical/speed/max_hp/defence/dodge各十档 |
| C_Spell | skill_action_id_raw、skill_kind_raw、skill_flags_raw、weapon_class_mask_raw、base_cooldown_tenths_raw、base_max_cast_distance_raw、root_effect_ids_raw、effect_duration_tenths_raw |
| T_Spell_cn | name |
| C_Item / C_ItemMall | quality_code_raw、base_attack_raw、combo_group_raw、lifetime_unit_raw、price_type_raw等，按具体来源字典核对 |
| C_Store | goods_1_item_id_raw / goods_1_quantity_raw至40组 |
| C_Ai | skill_group_1_primary_skill_id_raw / skill_group_1_skill_ids_raw，至3组 |
| C_Biology | ai_template_id_raw、template_attribute_code_raw |
| scene_biology | biology_template_id_raw、patrol_mode_id_raw、position_x_raw、position_y_raw |
| scene_mob_patrol_mode | first_point_x_raw、first_point_y_raw；v5_location_selection_mode_raw仅115列布局 |

C_Spell原64仍是布局已核而完整语义未确认的原序号字段；原65已使用effect_duration_tenths_raw，正值tooltip单位证据不能扩成全部负值/服务端时长语义。C_Level原4..9已具名六轴，不能继续写“仍保留field_004..009”；UI基础值不等于完整官服最终成长算法。

C_Partner原12..35的四星级×六轴grade及C_PartnerGrow原2..61的六轴×十档，已由当前解析器、getter与中文UI确认并接入`ClientEidolonGrowthFieldEvidence`，详见[源神成长映射](../history/research/impact/eidolon-growth-mapping-20261018.md)。轴顺序为attack、critical、speed、max_hp、defence、dodge；旧HP/攻击颠倒应修正，不作为未确认字段继续使用。表中名称是当前源码的84字段映射；规范库的实际物理改名/字典刷新须由公共资料工具同事务完成，本批执行结果尚待单独记录，不能以provider已存在宣称旧库已迁移。原始key不计入这84字段，其他列不因本次映射改名。

物品/任务/场景等其他具名字段以同库字典及ClientSemanticFieldNames、各Client*FieldEvidence为准，不在本页复制整份易变列数统计。布局/未知项保持field_XXX和待验证，不为命名而臆测宏或数组。

## 查询示例

```sql
-- 先核来源及列名，再写依赖某一字段的查询。
SELECT source_table, source_column, sql_table, sql_column, meaning_status, evidence
FROM field_dictionary
WHERE source_table IN ('C_Spell.ini', 'C_Level.ini', 'T_Spell_cn.ini')
ORDER BY source_table, source_column;

-- 原始模板ID与库内主键分开；视图保留中文和原名回退。
SELECT id, client_id, client_key, display_name, item_type, required_level, stack_limit
FROM items WHERE client_id = 10067;

SELECT client_id, name FROM text_spell_cn WHERE client_id = 1;
SELECT client_id, skill_kind_raw, base_cooldown_tenths_raw, root_effect_ids_raw
FROM data_spell WHERE client_id = 51501;

-- 普通经验UI按当前等级的下一条Level记录；不以此宣告完整升级算法。
SELECT client_id, normal_experience_threshold_raw, base_max_hp_raw
FROM data_level WHERE client_id = 2;

-- 源神84字段完成公共语义迁移后，按原client_key查询；未迁移旧库先查字典，不造别名冒充物理列。
SELECT client_key, star_1_attack_grade_raw, star_1_max_hp_grade_raw
FROM data_partner WHERE client_key = '2';
SELECT client_key, attack_grade_5_raw, max_hp_grade_2_raw
FROM data_partner_grow WHERE client_key = '80';
-- 对应源神2/星1的grade5攻击与grade2最大HP；此为静态基线，不是完整最终属性。

-- 来源与当前SQL表布局，空表也保留。
SELECT s.table_name, l.section_name, l.sql_table, l.column_count, l.record_count
FROM source_tables s JOIN source_layouts l ON l.source_id = s.id
ORDER BY s.table_name, l.section_name;

-- 超长数组按原序号读回，不做列截断。
SELECT e.field_ordinal, e.value
FROM source_extra_fields e JOIN source_tables s ON s.id = e.source_id
WHERE s.scene_key = 'S823' AND e.section_name = 'dynamic_block' AND e.source_row = 149
ORDER BY e.field_ordinal;
```

通用资源查询仍走ClientResourceCatalog；派生结构按原字段顺序重建并校验来源。缺翻译可回退原名，LIKE不自动代表已有全文索引。查询不调用业务写入、SQLite不承载当前在线资产。

## 查询通道与更新

本机只读SQLite MCP/CLI只是查询通道，不能替代样本/字段身份校验。写库、补表或语义具名使用既有资料工具的显式入口，确认时同批更新物理列、字典、导入/迁移、Catalog及必要消费者。旧MCP安装、热加载、自检及uv访问拒绝留在[整理前版本](../history/snapshots/20261016/project/client-data-query-schema.md)，不把过去健康当本次工具可用性。

查询C表只能确认当前资料及其证据范围，不能冒充当前S端权威。服务端专属bit/公式不要求找到客户端裁定消费者才采用候选映射；原值、布局、映射和算法分别记录，未知字段继续保留原序号。协议/原生显示仍查当前消费者，详见[统一边界](server-reference-policy.md#客户端c表与服务端业务的证据边界)。

场景/AI具名入口为`client:scene-ai:fields`，同事务核来源归档、修改物理列及字典；已完成的规范库迁移见[证据](../history/research/impact/ai-scene-core-field-registration-20261016.md)。未确认字段继续保留诊断，语义迁移不作为业务算法或客户端验收。
