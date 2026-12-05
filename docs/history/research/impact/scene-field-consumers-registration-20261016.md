# 场景与生物核心字段消费者闭环及入库（2026-10-16）

## 结果与范围

本批新增确认12个原始槽位，已实际迁移规范SQLite物理列、字段字典和导入映射，并同步通用Catalog及必要消费者。全部新增确认来自当前Impact客户端；没有把V15参考语义升级为当前确认。

当前AI分组原12/13、16/19及后续组同槽仍保留未确认；仅凭数值形状或其他表存在同ID不能确认它们是对白、技能或事件引用。本批没有减少这部分AI未确认计数。

## 样本与查询

- Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，ImageBase `0x140000000`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Biology.ini SHA-256：`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`，V.11/71列。
- 先阅读README、layout及规范库来源/字典，再执行`uv run --frozen task ida:check`；同一`http://192.168.1.9:13336/mcp`核模块、完整哈希及基址后查询。以下地址均为本样本VA。
- 新MCP作业/原件、反编译文本及定向迁移摘要：`work/exports/impact58_21b311448cd9/ai-scene-consumers-20261016/`。

通过`0x1411FD880`、`0x1411FDDF0`、`0x1411FE550`的真实xref定位场景分派器`0x1411FFE90`。旧记录中的`0x1411FF9F0`本次反编译落入`0x1411FF780`函数，不能继续作为分派器函数边界；本批`scene-loader.json`保留为定位过程，不用于字段语义证明。准确证据是`scene-dispatch.json`和各实际区段reader。

## 新增确认字段

| 来源/原列 | SQL语义列 | 当前客户端实际链路 |
| --- | --- | --- |
| C_Biology 9 | template_level_raw | 解析器0x14120F780写BYTE212；0x14045E080普通初始化写actorData+12；0x140477D60读取同一等级位置 |
| C_Biology 11 | interaction_type_raw | 同解析器写DWORD208；0x14045F4E0按此区分当前生物类型，与已有S36124同版类型证据一致 |
| C_Biology 12 | template_flags_raw | 同解析器以64位helper写定义+160；0x14045DD00读取模板并测试0x80000；0x140CDB630测试0x4000。不是运行actor flags，也未宣告全部位已命名 |
| scene_globe_data 4 | format_version_raw | 0x1411FD880读取V开头原文，解析后缀到SceneData+0；区段reader按此版本分支读取 |
| scene_event_area 2/3 | position_x_raw / position_y_raw | 0x1411FCC90写float4/8；0x1403C63E0由普通区域引用查询NORMAL几何并将这两个值送入地图位置/移动目标路径 |
| scene_event_area 7 | area_kind_raw | 同reader按原文GATEWAY/NORMAL/BORN/REVIVE/MUSIC分派不同SceneData索引，分别保存内部kind。原文种类不等于场景事件ID |
| scene_normal_area 2 | normal_area_id_raw | 0x1411FDB00写DWORD4；0x1403C63E0遍历SceneData+144并以该字段匹配目的地区域编号 |
| scene_normal_area 3 | event_area_id_raw | 同reader写DWORD8；同消费者用该引用匹配SceneData+160的NORMAL几何记录首DWORD |
| scene_position 2/3/4 | position_x_raw / position_y_raw / position_z_raw | 0x1411FE230写float4/8/12，登记SceneData+208；0x14049C200从此表选择记录并复制到transform translation+128/+132/+136，随后安装三个轴向量 |

普通模板等级的特殊初始化分支按既有证据单独处理，不把模板初值当作实例动态等级或成长公式。位置标记的额外浮点、选择码以及区域宽高/旋转/扩展参数未在本批闭合，继续保留原序号；不会因为确认XYZ就把位置标记都生成成怪物或玩家出生点。

scene_position原4的Z证据不能推广到巡逻每点原4：mob_patrol_mode的该临时float没有复制到节点对象，仍不能登记为已确认运行高度。

## 同批实现

ClientBiologyFieldEvidence登记三项来源哈希绑定语义，Catalog继续读取原始序号并保留等级/64位标志资格。SceneBiologyDefinition增加从原始字段派生的具类型交互类型读取，LocalSceneInteraction统一消费；使用派生读取而非第二份缓存，保持`with`替换RawFields后结果一致。

ClientSceneCoreFieldEvidence登记九项场景字段，物理列、字典和新导入共用同一注册。迁移校验由注册表生成受影响source_layout谓词，逐来源核归档payload/SHA，覆盖新增globe/area/position来源，避免只校验原来的biology/patrol子集。

ClientSceneCatalog统一读取已确认格式版本槽；ClientSceneTransportCatalog统一读取普通区域编号、几何引用、区域种类及XY，按当前DWORD语义比较区域编号及几何原client_id，不再依赖数字原文的字符串形式完全一致。原先“normal_area关系只有V15参考”的注释已由当前直接消费者证据替换；服务端精确落点、边界/合法性验证仍是独立策略。position字段由现有通用ClientResourceCatalog按字典恢复原序号数组，本批没有添加新的自动落点或出生行为。

沿用`client:scene-ai:fields`入口，普通表按完整来源哈希、场景按归档来源逐项校验，在同一事务执行本批12次DDL及元数据更新。没有并行CSV/JSON运行资料，也没有改变原资源bytes、原始client_key/client_id或source ordinal。

## 实际迁移与核对

使用本批资料工具完整构建执行：

```powershell
dotnet work/build/client-data-tools/Impact.ClientData/bin/Debug/net8.0/Impact.ClientData.dll scene-ai-fields work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9_all-data-20261008
```

返回`Confirmed semantic columns renamed: 12`。定向迁移前后摘要比较覆盖目标字段、raw_text、id/source_id/source_row及field_count：

| SQL表 | 行数 | 原值、原文、行身份、数量 |
| --- | ---: | --- |
| data_biology | 27006 | 一致 |
| scene_globe_data | 975 | 一致 |
| scene_event_area | 15517 | 一致 |
| scene_normal_area | 2550 | 一致 |
| scene_position | 3299 | 一致 |

12个物理语义列与字典confirmed状态一致；新导入使用相同语义映射。既有13个参考业务槽位的待验证边界保持。严格去重未知计数：AI38不变、生物66→63、场景315→306，合计419→407；动态阻挡长数组重复元数据不计入该分母。

资料工具及生产依赖必要增量编译0警告0错误；`server:reuse:check --files ... --database ...`通过，覆盖8个本批服务端文件及规范库具名状态。日志`work/tmp/ai-scene-next-final-build.log`、`ai-scene-next-migration.log`、`ai-scene-next-final-reuse.log`；摘要在本批目录before/after-migration.json。定向字典状态/计数、既有参考状态保留、文档链接和本批`git diff --check`通过；计数原件为final-field-audit.json。没有编译或执行测试工程。

待集中测试：新导入往返及旧快照兼容、混合场景格式/空区段、普通区域传送查找与歧义拒绝、位置标记读取、动态替换定义后的类型一致性、后段冲突原子回滚。运行更新、真实客户端传送/加载及AI行为均未验收；本批未部署或重启服务。
