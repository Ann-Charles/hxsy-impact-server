# 当前等级表六轴字段登记

日期：2026-10-10。范围：Impact 18.0.1.58 本地资料库元数据及导入语义登记。

后续原列2的正常经验UI阈值独立登记见[经验字段补充](client-level-experience-field-registration-20261010.md)；
本页六轴范围与既有六条刷新接口保持。

## 已确认：登记范围

“角色属性与成长负责人”通过 Impact 13336 MCP 提交当前等级读取器到人物面板消费证据，
完整分析由[当前等级成长证据](../../implementation/character/character-level-growth-current-20261010.md)维护。
本模块复用该证据，只负责资料字典登记与重新导入时的证据保留。

| 原始列（从 1 开始） | 保留的 SQL 列 | 当前语义 | 读取后记录偏移（十进制） |
| --- | --- | --- | ---: |
| 4 | field_004 | 等级基础伤害输入 | 20 |
| 5 | field_005 | 等级基础暴击输入 | 24 |
| 6 | field_006 | 等级基础速度输入 | 28 |
| 7 | field_007 | 等级基础最大 HP 输入 | 32 |
| 8 | field_008 | 等级基础防御输入 | 36 |
| 9 | field_009 | 等级基础闪躲输入 | 40 |

这些是当前客户端 UI 计算消费的等级基础值，不是完整服务器最终公式、最终武器伤害或职业独有核心。
暴击与速度即使资料值相同，也有各自独立的读取器、消费者与 UI 证据。
C_Class 其他字段不因此次登记而改为已确认。

来源限定：

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Level.ini SHA-256：`ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
- 当前表身份：V.34、97 列、150 条、资源哈希 `9c7b02405e3eb335`。
- 模块 game.bin，基址 `0x140000000`；读取器 VA `0x1412356D0`、等级查询 VA `0x1411DBD40`、人物面板 VA `0x140C7FE00`。
- 顺序读取原4..9的调用 VA：`0x141235739/745/751/75D/769/775`。
- UI 消费者 VA：伤害 `0x14053EEA0 -> 0x140539BD0`；暴击 `0x140539F20`；
  速度 `0x14053ACC0`；最大 HP `0x14053EB60`；防御 `0x14053A390`；闪躲 `0x14053A7A0`。
- 原始 MCP 产物：`work/exports/impact58_21b311448cd9/character-growth-20261010/` 中的
  `identity-strings.json`、`level-mapping.json`、`level-six-consumers.json`、`level-six-ui-proof.json`。

这些地址只适用于上述当前样本；此次没有新增 IDA 查询，不以 V15 值对照确认当前语义。

## 实现与窄范围写入

`ClientLevelFieldEvidence` 按当前客户端、索引和源表完整哈希登记六个零基序号，
`ClientResourceImporter` 重新导入时保存 confirmed 状态及具体证据；其他样本默认保持未验证。
保持 data_level.field_004..009 原列，不改任何源记录、client_id/client_key 或自增主键。

`RefreshLevelFieldEvidence` 为既有 schema5 提供事务内的六条字典更新：
校验来源元数据和归档原文字节，按精确 source_id/section/ordinal/sql_column 定位；
任一映射缺失或不同都会回滚，重复执行得到同样的字典。
它不修改数据表、业务库、角色资格、成长算法或运行进程。

先由“逆向总负责人”安排规范库写入窗口，确认消费者状态；不能自行停止服务。
常用入口为 `task client:level:evidence -- <规范库路径> <同版本样本目录>`。
该 Task 会构建共用工具目录，窗口内也可使用已编译私有工具，避免覆盖共用输出：

```powershell
dotnet work/build/client-level-evidence-20261010/Impact.ClientData/bin/Debug/net8.0/Impact.ClientData.dll level-evidence work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9_all-data-20261008
```

总负责人确认运行服务 ready 后授权窄元数据写窗口，六条字典已从 unverified 更新为 confirmed。
更新前使用 Microsoft.Data.Sqlite.BackupDatabase 制作一致快照，更新事务校验客户端、索引、来源和归档原文。
实际执行命令为：

```powershell
dotnet work/build/client-level-evidence-directed-20261010/LevelEvidenceDirected/bin/Debug/net8.0/LevelEvidenceDirected.dll --apply
```

该定向辅助入口先备份，再调用同一个 RefreshLevelFieldEvidence，并对写前/写后目标资料和字段字典进行定向比较。
一致备份：`work/runtime/sqlite/backups/impact_client_18_0_1_58.level-fields-20261009162247806-5041813d.db`；
文件名时间使用 UTC。备份 SHA-256：
`7c695e81a206f9b0d864bee99f9946538c6d80611ea582b2a1438f1e4df3a41c`。
规范库 source_id=75，原4..9的 dictionary_id=2252..2257 保持原值，仅确认状态和证据更新。
等级原始数据、归档原文、来源、布局、相关自增序列和表定义的写前/后定向摘要均为：
`E3B789F65113E32BA9B544F9FDBEED8159228E0A95D8F55A1A8D8E30673486BB`。
C_Class 字典保持原状态；现有 ClientResourceCatalog 按 client_id=1/150 读取97字段正常。
未写业务库，也未停止或重启游戏与服务。日志：`work/tmp/client-level-evidence-applied-20261010.log`。
规范库整文件哈希会因已确认的字典更新而改变，历史导入时的整库哈希不是当前哈希。

## 定向验证与交接

工具在 `work/build/client-level-evidence-20261010/` 私有目录编译，0 警告、0 错误。
定向 C# 验证只在 `work/runtime/sqlite/tests/level-evidence-*/` 私有库执行：

- 使用规范库只读取得的 C_Level 原文，验证重新导入时六个语义分别登记，C_Class 保持原状态。
- 模拟旧字典后更新恰好六条，读回所有私有资料/归档/来源/布局/自增序列确认未改。
- 验证重复刷新、半途缺失列映射时整批回滚、归档字节篡改拒绝、客户端哈希隔离。

可复核定向命令：

```powershell
dotnet build work/tmp/level-evidence-directed-20261010/LevelEvidenceDirected.csproj -p:HxsyBuildRoot=F:/AI/hxsy/work/build/client-level-evidence-directed-20261010/
dotnet work/build/client-level-evidence-directed-20261010/LevelEvidenceDirected/bin/Debug/net8.0/LevelEvidenceDirected.dll
```

日志：`work/tmp/client-level-evidence-build.log`、`client-level-evidence-directed.log`。
仅格式化本次 C# 文件并检查差异；未执行全量 check、全量服务端测试或全量历史审计。
成长 provider、只读成长 Catalog、攻防资格及实机验证由角色属性与成长负责人维护。
