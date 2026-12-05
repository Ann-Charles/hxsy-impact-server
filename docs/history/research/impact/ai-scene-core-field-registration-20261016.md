# Impact .58 AI与场景核心字段登记（2026-10-16）

## 样本与方法

- 当前Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，ImageBase `0x140000000`。
- packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Ai.ini：`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`，V.3/48列；C_Biology.ini：`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。
- 当前端点 `http://192.168.1.9:13336/mcp`。先执行 `uv run --frozen task ida:check`，再核实际模块完整哈希，通过同端点MCP读取当前函数。下文地址均为该样本VA，不能套用其他版本。
- 原始MCP结果、批作业、迁移前后值摘要：`work/exports/impact58_21b311448cd9/ai-scene-fields-20261016/`。本批确认不依赖V15样本。

## 已确认并实际入库的14列

| 来源/原始列 | SQL语义列 | 当前Impact证据 |
| --- | --- | --- |
| C_Ai 15/25/35 | skill_group_1/2/3_primary_skill_id_raw（实际列名分别展开） | 0x141238660读DWORD48+64*i；0x14086FBB0逐组查询C_Spell并展示技能 |
| C_Ai 18/28/38 | skill_group_1/2/3_skill_ids_raw（实际列名分别展开） | 同一解析器读分号分隔ushort vector56+64*i；同一消费者逐个查询C_Spell |
| C_Biology 28 | ai_template_id_raw | 0x14120F780解析DWORD296；0x14045F4E0、0x14086FBB0以该值查询GameData+768的AI定义 |
| scene_biology 2 | biology_template_id_raw | 0x1411FE550解析DWORD4；0x140CDB630据此查询当前Biology定义 |
| scene_biology 3 | patrol_mode_id_raw | 同解析器DWORD8；0x1403C0650据此查询SceneData+224的巡逻表 |
| scene_biology 6/7 | position_x_raw / position_y_raw | 同解析器float20/24；0x1403C0650、0x1403C5C70、0x140CDB630进行XY位置、距离或输出 |
| scene_mob_patrol_mode 2/3 | first_point_x_raw / first_point_y_raw | 0x1411FDDF0首点float0/4；0x1403C0650读取点的XY |
| scene_mob_patrol_mode 114，仅115列布局 | v5_location_selection_mode_raw | V>=5的16组7列之后读DWORD32；0x1403C0650仅值3进入巡逻点位置选择。其它值的完整行为仍待核 |

AI技能引用的关键闭环：GameData虚表地址点`0x1415952E8`，+768为`0x1411D9510`（AI树this+544），+832为`0x1411E27A0`（技能树this+1352）。`0x1411D81E0`初始化调用`0x1411EF820`，后者明确加载`.\data\db\C_Spell.ini`至holder1296，树在holder+56。初始化反编译变量为`__int64*`，`j+162`须乘8，不能把指针索引当字节偏移。

## 同批实现与迁移

新增ClientAiFieldEvidence、ClientSceneCoreFieldEvidence，扩展ClientBiologyFieldEvidence及ClientSemanticFieldNames。普通表绑定来源完整哈希，场景逐个校验归档payload与source_tables SHA；以同一事务完成14次物理列改名和相应字典确认，任一步异常回滚。保留原始序号、键、原文、payload及所有字段值。

ClientResourceSchema/Importer让后续新导入产生相同名称和证据。AI技能引用通过公共具类型读取入口消费，调度中的阶段/概率/时间仍保留原候选边界。ClientSceneCatalog及ClientResourceCatalog的两处场景Biology引用SQL按字典解析已登记的语义名，也兼容未迁移快照的原列名。场景布置、XY、巡逻及Biology的AI引用消费者同步使用原序号常量。

实际命令：

```powershell
uv run --frozen task client:scene-ai:fields -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9_all-data-20261008
```

规范库返回`Confirmed semantic columns renamed: 14`。迁移前后只读比较本批字段、raw_text、id/source_id/source_row、field_count：data_ai 5,119行、data_biology 27,006行、scene_biology 90,189行、scene_mob_patrol_mode 76,359行，四组摘要完全一致。14个物理列与字典均为语义名/confirmed。

巡逻布局现存83列1份、99列18份、115列891份，另65份为空节1列。第一点XY是共同前缀；后续点不能按V5的7列步长给旧布局统一改名。生物布置原4数量、5刷新时间、13存活时间、14启用条件仍不能仅凭V15含义登记成当前已确认。

## 验证与边界

- 资料工具及受影响生产依赖增量编译成功，0警告/0错误；未编译测试工程。
- 实际规范库定向迁移与原值保全核对通过；`server:reuse:check --files ... --database ...`通过，覆盖11个修改的服务端文件及规范库已确认字段的具名状态；日志在`work/tmp/ai-scene-fields-reuse.log`。本次文件的`git diff --check`通过。
- 既有语义迁移夹具补入C_Ai来源/最小数据；功能回归、新导入往返、混合巡逻布局加载、两处Catalog查询、迁移重复执行与后段冲突回滚均待集中测试。
- 未更新或重启游戏服务。资料字段确认、服务端候选业务算法、运行发布、真实客户端行为是独立结论。
- 按上一轮相同口径：AI未确认47→41、场景去重原始槽位322→315、生物模板67→66，合计436→422。动态阻挡长数组重复元数据不计入此分母；该计数不代表玩法完成率。
