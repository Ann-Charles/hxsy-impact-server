# 普通技能与效果表入库

最新字段状态：[2026-10-14剩余27列续查](../../implementation/combat/skill-fields-remaining27-20261014.md)，60列语义确认、1列技能ID、26列待确认；早期匿名列和统计按各轮日期保留，不作为当前字典。

2026-10-13字段最新状态见[C_Spell续查](../../implementation/combat/skill-field-followup-20261013.md)：45列语义确认、1列技能ID、41列待确认。以下早期匿名列说明和入库统计保留历史范围；以当前物理列及字段字典为准。

> 2026-10-09 文档校正：本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见[当前状态](../../snapshots/20261016/project/status.md)与[资料库约定](../../snapshots/20261016/project/client-reference-database.md)。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。

日期：2026-10-08。状态：两张源表已独立入库，全部 ID 和字段已逐条核对；字段业务语义待进一步验证。
范围仅为 Aura Kingdom Impact / 源神启动 18.0.1.58。

## 已确认：本次增加的实体表

| 源文件 | SQLite 实体表 | 版本 | 源列数 | 记录数 |
| --- | --- | --- | ---: | ---: |
| `C_Spell.ini` | `spell_definitions` | V.16 | 87 | 18,135 |
| `C_Enchant.ini` | `enchant_definitions` | V.3 | 63 | 68,061 |

原有 40 份资料完整保留在新库，当前为 **42 张资料实体表、1,143 个源字段位置、226,812 条源记录**。
SQLite schema version 升为 4。源 ID 保存为 `id`，文本原值为 `client_id_raw`，顺序为 `source_row`。
两张新增表的其他列按源序号保存为独立 `field_002` 到 `field_087` / `field_063`，没有 JSON 记录列。
这些列的具体业务名称尚未逐个核实，`field_dictionary` 中标为 `unverified`。
没有根据原表样例把数值自动命名为冷却、伤害、职业或技能等级。

普通技能、效果和远征专用技能使用不同实体表和 ID 命名空间；ID 数值相同不自动认定有关联。
先前已观察到物品效果字段与 C_Enchant 中 ID 35001、40009 的对应，
该证据不能推广为所有同数值 C_Spell/C_Enchant 对象一一对应。
名称与简体中文翻译本轮未新增语义映射/关联，也没有新增技能执行逻辑。

## 来源与版本

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Spell：`nfs/8/8f68f463`，资源头偏移 1,388,848，解压大小 8,150,797 字节。
  表 SHA-256：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
- C_Enchant：`nfs/a/a56916db`，资源头偏移 0，解压大小 11,220,212 字节。
  表 SHA-256：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。

本轮从两个已登记的不可变快照组装新部分快照：
`work/samples/18.0.1.58_21b311448cd9_skills-20261008/`。
来源分别为 `..._tables-20261007/` 的世界资料容器，以及 `..._inventory-20261007/` 的技能/效果容器。
复制前验证两个样本的客户端和资源索引哈希相同，22 个新快照文件逐个核对来源清单和复制后哈希。
新 `manifest.json` 保存来源快照、来源清单哈希及文件哈希；不是当前安装目录的新版本采集。
原有快照和旧资料库没有修改。

新导出在 `work/exports/18.0.1.58_21b311448cd9_skills-20261008/client-tables/`。
新库：`work/runtime/sqlite/client-world-data.18.0.1.58_21b311448cd9.relational-v4.db`，57,593,856 字节。
数据库 SHA-256：`c1271843aae78a30571b3b2d5d555b876ac2bbb6bb4a392a86ff79742af7bf1a`。

本轮没有开始新的 IDA 分析。已存在的表定位依据包括：
Impact 18.0.1.57 `game.bin`（基址 `0x140000000`，SHA-256
`a787a9306bf5d1db497ec4376390a10da2e803517515eb43b4e914e0a9ad13da`）
中 `0x1411EF380` / RVA `0x011EF380` 的 C_Spell 加载路径，原始 MCP 导出
`work/exports/18.0.1.57_a787a9306bf5/central-loader-table-paths.json`。
该地址只适用于对应 .57 样本；本次 .58 的表身份依靠索引、资源头哈希和实际解压验证。
当前 .58 物品效果证据与原始导出见 [初始物品资料](../../implementation/character/initial-inventory-data.md)。

## 查询和复核

```sql
SELECT count(*) FROM spell_definitions;   -- 18135
SELECT count(*) FROM enchant_definitions; -- 68061

SELECT * FROM spell_definitions WHERE id = 35001;
SELECT * FROM enchant_definitions WHERE id = 35001;

SELECT source_column, sql_column, meaning_status
FROM field_dictionary
WHERE source_table = 'C_Spell.ini'
ORDER BY source_column;
```

```powershell
uv run --frozen task client:data -- --sample work/samples/18.0.1.58_21b311448cd9_skills-20261008 --output work/exports/18.0.1.58_21b311448cd9_skills-20261008/client-tables-rerun --preset world-skills --scene S001 --scene S002 --scene S003
uv run --frozen task client:db:verify -- work/exports/18.0.1.58_21b311448cd9_skills-20261008/client-tables work/samples/18.0.1.58_21b311448cd9_skills-20261008
```

完整验证包括资源头/索引/zlib EOF 和 Adler-32、严格 UTF-8、列数、ID 唯一性，
C# 单事务导入和只读重开逐条读回，以及独立 Python 从 INI 按原列序重新解析比对。
42 张表的 226,812 条记录全部 ID、顺序和字段一致，原有物品数值列也逐项复核。
SQLite integrity/foreign key 检查通过，只读写入拒绝；schema 3 旧库仍可用新版工具完整复核。
测试覆盖技能/效果相同 ID 的隔离与多行字段保留。运行中的服务器、业务库和技能行为没有切换。
独立报告与字段字典在新导出根目录的 `verification/`，C# 报告在 `client-tables/database-import-*.json`。

## 同版本归并（2026-10-08）

随后按用户要求统一固定文件名，当前查询路径为
`work/runtime/sqlite/client-data.18.0.1.58_21b311448cd9.db`，57,593,856 字节，
SHA-256：`197975dc995e6fb08f02e5c6909e195544f06a360533ad221c0b2c752e37e878`。
这是同一客户端与索引来源的完整 schema 4 重建，全部 42 张表、226,812 条记录再次逐字段复核。
本节以前的 relational-v4 文件名与哈希保留为首次技能入库的历史证据。

固定路径的独立报告在新导出根目录 `single-database-verification/`；原始导出及已登记快照不变。
旧 29 表库和 relational-v3 库已删除；旧世界库仍被当前运行服务端使用，
旧 relational-v4 库被 IntelliJ IDEA 的 SQLite JDBC 连接占用，待重启确认和断开连接后清理。
服务端启动路径已更新；同版本补表改为完整验证后原子替换固定文件，见
[资料库管理规则](../../snapshots/20261016/project/client-reference-database.md)。统一检查通过（17 组 C#）。

## 待验证

87/63 列的业务语义、技能等级变体、效果参数、普通技能中文表关联和运行逻辑仍需当前版本消费者证据。
本次数量是源表定义记录数，不等于玩家技能树中可见技能数。
