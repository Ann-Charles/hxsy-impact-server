# GM道具页与当前装备字段同步（2026-10-10）

用户授权依据本轮装备研究改造GM道具管理，并同步已确认数据库字段。范围包括当前物品/商城物品、品质、模板六属性、固定效果和组合候选；不改变装备生成或战斗执行算法。

## 当前证据与语义范围

样本18.0.1.58，game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex SHA256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。使用规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的source_tables、source_layouts、field_dictionary和source_payloads，注册同时绑定样本与每份来源SHA。

本批汇总已经读取的当前消费者证据，不用V15结构推断当前字段：

| 当前来源 / 原始列（1起） | 语义SQL名 | 当前证据 |
| --- | --- | --- |
| C_Item / C_ItemMall 8、9、10 | name_base、item_type_raw、equipment_part_raw | 共享holder与当前reader1411E6360，原9/10写+376/+384；[全职业穿戴](../items/all-profession-main-weapon-equipment-20261009.md) |
| 同上11 | static_flags_raw | 原始静态flags，已用于整类物品资格；不把未确认的bit都改称绑定/时限。见[购买实例研究](../items/npc-equipment-shop-instance-adaptation-20261009.md) |
| 同上13、14、15 | body_type_mask_raw、required_level_raw、maximum_level_raw | 当前reader +404 signed WORD、+406/+407 BYTE；现有ClientItemCatalog限制作同一映射，附加原16/17仍未知 |
| 同上18、23、28 | quality_code_raw、effect_ids_raw、stack_limit_raw | 原18→+416；原23模板效果引用；原28堆叠原值。见[初始物品](../character/initial-inventory-data.md)、[金装](../items/gold-equipment-fixed-effects-20261010.md)、[橙装](../items/orange-equipment-fixed-effects-20261010.md) |
| 同上32 | combo_group_raw | reader1411E6918→+528，组别不是组合ID，也不是类型token列表 |
| 同上41..46 | base_attack_raw、base_critical_raw、base_speed_raw、base_max_hp_raw、base_defence_raw、base_dodge_raw | 当前模板+592..612；消费者1404B4EA0映射临时+8..28，见[装备六轴](../items/strengthening-attribute-adaptation-20261009.md) |
| 同上54、69 | initial_durability_raw、class_mask_raw | 保持现有初始耐久/职业掩码映射；商城同共享物品布局 |
| C_ItemCombo 3..9 | name_base、applicable_item_types_raw、combo_category_raw、minimum_level_raw、maximum_level_raw、unique_key_raw、weight_raw | 当前loader141213780→reader141212B20及token reader141213850；原4为#结束的物品类型token，原24才是组别，见[组合原生布局](../items/npc-equipment-shop-instance-adaptation-20261009.md) |
| C_ItemCombo 11..16 | attack_raw、critical_raw、speed_raw、max_hp_raw、defence_raw、dodge_raw | reader141212B20/getter1412136E0与当前1404BE550合成输入；见[组合贡献](../combat/quality-combo-combat-adaptation-b26-20261009.md) |
| C_ItemCombo 21..24 | attack_attribute_raw、effect_id_raw、locale_limit_raw、combo_group_raw | 原始元素、效果引用、LocateLimit与组别；不推定实际官服概率。见[当前词条清单](../../validation/current-weapon-affix-census-20261010.md) |
| C_Enchant 10..37 | macro_1_id_raw、macro_1_arg_1_raw..macro_4_arg_6_raw | reader14121AFC0的4×7布局；只是命令ID和六个原始参数角色，各宏参数的玩法意义分别确认。复用ClientCombatEffectCatalog，不新建战斗宏解释器 |
| C_Enchant 42 | event_macro_slots_raw | 当前reader将该列的1起槽号放入事件映射，保持原始槽号，不因空槽压缩索引 |
| T_ItemCombo_cn 2；T_Enchant_cn / T_ItemMall_cn 2、3 | name；name、description | 同版本中文标题/说明与原始客户端ID关联，不把文案当完整算法证据 |

完整来源SHA与字段名列表在 `ClientItemFieldEvidence`；C_ItemMall SHA `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`，T_ItemMall_cn SHA `d36a670f0d0d297309b396145039834ffd226836241125b83518e2f32aff6114`，其他来源见上述金装/组合文档。

原16/17附加限制、C_ItemCombo原17..20的四个额外属性（只确认native索引）、其他时限/套装/强化结构与未确认Buff字段继续保留field_XXX和待验证状态。品质1的颜色没有确认，页面仅标“品质1 · 颜色待确认”。原文“白色”等非数字品质保留为未解析，不当作成功生成的数字回退。

## 数据库与Catalog

扩充既有 `ClientSemanticFieldNames`，导入时按样本/来源哈希应用语义列名与证据；显式迁移在同一SQLite事务中核对所有归档payload SHA、更新本批证据、重命名物理列和字典。重复执行不会再次改列，任何来源冲突或字段冲突回滚。原始列序号、原文、client_id/client_key、行主键、来源及payload不变。

通用ClientDataCatalog/ClientResourceCatalog继续按字典恢复原始字段顺序。GM查询不再为普通/商城分别硬写field_XXX列名，使用同一字典映射；模板固定效果复用ClientCombatEffectCatalog，组合候选复用ClientItemQualityCatalog，保留其明确V15候选筛选策略来源与locale缺口诊断。候选不是实例四槽内容，也不是抽取概率；类型范围、等级、权重和原始目标条件不因“复用”扩大。

## 页面

列表增加品质筛选、品质徽标和固定效果引用数；防具与饰品分类覆盖type37..39。详情增加六轴模板基础原值、品质/部位/体型/等级上限/flags、固定效果中文说明、普通/事件宏槽及原参数、组合候选及属性。所有资源文本使用textContent，保留未知/重复中文键和缺失效果诊断；原始字段可筛选已确认状态和查看来源SHA。页面展示定义，不标成战斗执行支持状态。

沿用GM工作台现有布局、色板、对话框和发放选择入口；手机宽度的筛选和六轴卡片折行。品质色均来自当前已核对颜色分类，不将未知品质1涂成已确认灰色。组合权重明确不是百分比。

## 验证与运行

GM编译与两组定向测试通过：物品浏览覆盖来源隔离、品质交叉筛选、异常品质原文、固定/事件宏、缺失效果、候选与注入文本；字段迁移覆盖来源哈希、幂等复跑不改数据库字节、原始值/ID、未知字段保留和冲突事务回滚。JS语法检查通过。指定4个服务端文件的server:reuse:check及--database检查通过；未运行全量check或全量服务端测试。

实际规范库迁移82列，重复执行返回0。迁移前已备份至 `work/runtime/sqlite/backups/impact-client-before-item-fields-20261010-180302-589.db`；7个本批来源的全行原始字段、主键、client_id、source_row及归档payload摘要迁移前后相同，摘要记录在 `work/exports/gm-item-reference-20261010/before.json` 与 `after.json`，不是游戏定义副本。

仅更新并重启本地GM，地址 `http://127.0.0.1:6580/#items`。实际API确认普通武器金色719条、橙色341条；10391有6项基础属性、1个固定效果、80个候选，10337有固定效果且未设置组合资格，110178有19个候选。非法品质筛选返回400。浏览器已确认金装/橙装筛选及详情、元素候选、固定效果说明、原始/事件宏槽和19个已确认物品字段。窄屏实际CSS宽度640px时六属性折为3列，页面无横向溢出，检查后恢复默认视口。页面保留模板与实例贡献边界。
