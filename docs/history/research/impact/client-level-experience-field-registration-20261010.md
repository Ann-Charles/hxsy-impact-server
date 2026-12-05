# 当前等级表经验阈值字段登记

2026-10-10，客户端数据库模块处理成长模块的字段登记协作请求；仅补当前资料字典和导入保留。
XP消费、升级算法与业务接口由角色属性与成长负责人维护，本模块不修改业务库或角色状态。

## 已确认与未确认

复用[当前角色经验证据](../../implementation/character/character-experience-growth-20261010.md)：Impact game.bin
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`；
packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前唯一库的 `C_Level.ini` source75、V.34、97列150行、资源 `9c7b02405e3eb335`、
原文SHA `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。

原列2保留 `data_level.field_002`；当前 reader `0x1412356D0` 在 `0x141235721`
调用十进制64位 reader `0x141291B60`，写 LevelRecord+8。
正常非零 SurvivalGhost 模式的经验UI桥 `0x140416780` / `0x1404100C0`
按当前等级低byte+1查询 GameData slot704 / `0x1411DBD40`，取记录+8。
因此原列2为该行等级的到达经验阈值；当前等级N的正常经验条取client_id=N+1。
例如1→543、2→1230、99→2506089375（超过signed32，不能转int）。
原列3及另一模式 record+200 保持未确认。经验奖励修正、升级一次几级、余量、上限和补HP不由该UI字段证明。
没有新开IDA分析；复核已有当前MCP产物
`work/exports/impact58_21b311448cd9/character-experience-20261010/xp-primary-bridges.json`
及成长模块证据，不使用V15列布局代证。

## 实现与写入边界

`ClientLevelFieldEvidence.For` 新增零基ordinal1，按完整客户端/索引/源表hash限定登记；
重新导入会保存其 confirmed 状态与当前字段证据。六轴证据原字符串保持，原列名/值/ID不改。
`ClientResourceImporter.RefreshLevelExperienceFieldEvidence` 专门更新这一条字典，
原 `RefreshLevelFieldEvidence` 继续只刷新六轴、返回6，保持旧调用合同。
共用来源校验及精确 source_id/section/ordinal/sql_column 定位，schema5、归档hash均须一致；
`BEGIN IMMEDIATE`、1秒锁等待、失败回滚且不重试，不替换文件或重启消费者。
canonical更新前需总负责人单独开放字典写窗口，并先制作一致备份。

CLI `level-experience-evidence <canonical-db> <registered-sample>`；公共Task登记交总负责人。
私有定向辅助：

```powershell
dotnet work/build/level-xp-evidence-directed-20261010/LevelXpEvidenceDirected/bin/Debug/net8.0/LevelXpEvidenceDirected.dll
# 仅在本次明确开放的窗口执行：
dotnet work/build/level-xp-evidence-directed-20261010/LevelXpEvidenceDirected/bin/Debug/net8.0/LevelXpEvidenceDirected.dll --apply
```

## 定向验证和当前状态

独立server/tool构建与定向辅助构建0警告0错误。
私有自动清理SQLite夹具用canonical C_Level原文验证重新导入登记、精确1条字典更新、
字段3未提升、既有六轴保持、64位下一等级阈值、原数据/来源/ID/序列不变、
重复刷新字节不变、错误列映射回滚、源payload/客户端hash隔离及写锁有界失败。
原六轴的既有私有验证也定向重跑通过，保持六条刷新合同；
日志 `work/tmp/level-evidence-compatibility-{build-,}20261010.log`。
新日志 `work/tmp/level-xp-evidence-directed-build.log`、`work/tmp/level-xp-evidence-directed.log`、
`work/tmp/level-xp-evidence-tool-build.log`。
总负责人审阅并独立复跑私有定向后开放本次字典写窗口，已成功提交唯一一条修改：
source75、dictionary_id2250、原column2、`field_002` 的状态从unverified改为confirmed，附当前证据。
写前/后等级字典97行对比仅1行变化；列3与六轴状态/证据保持。
C_Level150行原始资料、来源/归档payload SHA与全部既有自增序列的定向指纹保持
`c64d2dcb94e66ec1215c8b674585b04de423ef7cfe528d072ad9affb5e0b44ff`。
一致备份：`work/runtime/sqlite/backups/impact_client_18_0_1_58.level-xp-20261010034941-f9d8b138.db`；
SHA-256：`61fe4c68890837cb59453a039da520e9e4a76a8560b9b3540b50a943d1eeebb5`。
实际日志：`work/tmp/level-xp-evidence-applied-20261010.log`。
公共Task `client:level:experience:evidence` 已由总负责人登记并验证解析；
其独立定向记录 `work/logs/20261010/level-xp-registration/directed-tests.log`。
本次不执行全量检查/历史审计/运行更新，不修改业务库。
