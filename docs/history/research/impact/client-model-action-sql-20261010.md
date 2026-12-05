# 当前 KFM 动作明细 SQL 入库

2026-10-10，客户端数据库模块。用户要求将现有 KFM 动作进一步拆表，沿用唯一规范库
`work/runtime/sqlite/impact_client_18_0_1_58.db`，不另建版本库或业务数据副本。

## 证据与范围

已确认：当前 Impact game.bin SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
资料来自已归档的 12 份 `model_resources.payload`，导入前逐份核对完整字节 SHA、路径、前缀与来源。
布局复用 [B18 当前动作证据](../../implementation/scene/kfm-action-registry-b18-20261009.md)：当前模块
`0x1400459F0` action record+0/+8/+16 分别为原动作 ID、KF 路径、sequence index；
`0x140EC37F0` 消费 KF 路径与对象数组索引。本次不新增 IDA 研究、不使用 V15 布局。

拆表仅证明静态动作登记。真实 KF 文件加载、控制器对象类型、动态默认动作选择和实例播放条件仍待运行验证；
不把 sequence index 当动作编号，也不由动作存在推断攻击命中时序。

## 表与接口

核心 schema5、模型资源扩展1继续保留，另登记动作扩展1；以下四表的 `id` 均为 AUTOINCREMENT。

| 表 | 内容 |
| --- | --- |
| `model_actions` | `model_resource_id`、原 `action_id`、`kf_path`、`sequence_index`、`source_byte_offset`、`source_byte_length` |
| `model_action_sources` | 模型外键、原件 SHA、解析状态、root name、解析字节数、动作数量、派生摘要或错误 |
| `model_action_fields` | 六个动作字段的已确认语义与当前版本证据 |
| `model_action_metadata` | 动作扩展版本及证据身份 |

动作唯一约束为 `(model_resource_id, action_id)`；按动作 ID 查询另有组合索引。
模型通过外键关联原 `model_resources.id`，原始 `payload`、来源和已有主键不改。
记录位置涵盖动作后的转换字段；转换内容、group 和默认 word 仍保留在原始 KFM，未另命名业务语义。
无动作模型也有来源记录；解析失败模型标为 `invalid_payload`，无动作子行，保持既有逐模型隔离行为。

`ClientModelActionImporter.Materialize` 在已核对版本/hash的库中追加缺失模型，不更新或删除已有动作；
旧动作必须通过来源与派生摘要校验，重复运行不写记录。读回后再次用当前 reader 与原始 KFM 比对，再提交。
`ClientResourceCatalog.GetModelActions()` 从 SQL 读取明细，校验来源、字典、数量、范围与摘要；
`ClientModelActionCatalog` 保留现有业务 API 与缓存，构造时消费该 SQL 接口，不再逐文件解析动作。
原 reader 保留给导入、原文验证和定向测试；缺少动作扩展的有模型库明确报需迁移，不偷偷建立第二来源。

模型追加导入自动生成新增模型动作；全量文本库重建验证并复制动作四表原主键与各自自增上限，
没有动作扩展的旧模型库会在重建时生成。既有资料验证入口同时核对已存在动作扩展与原件。

查询小兔子动作：

```sql
SELECT a.id, r.virtual_path, a.action_id, a.kf_path, a.sequence_index,
       a.source_byte_offset, a.source_byte_length
FROM model_actions AS a
JOIN model_resources AS r ON r.id = a.model_resource_id
WHERE r.virtual_path = 'char/l.kfm'
ORDER BY a.action_id;
```

技能动作查找必须指定模型，例如在确认 `field_004` 动作引用语义的消费者中：

```sql
SELECT s.client_id AS spell_id, a.action_id, a.kf_path, a.sequence_index
FROM data_spell AS s
JOIN model_resources AS r ON r.virtual_path = 'char/l.kfm'
JOIN model_actions AS a ON a.model_resource_id = r.id
                       AND a.action_id = CAST(s.field_004 AS INTEGER);
```

## 写入、回滚与验证

CLI：`Impact.ClientData model-actions-import <database-path> <registered-sample-path>`，
实现在 `src/server/Impact.Server/Persistence/ClientData/ClientModelActionStore.cs`。
公共 Task/测试入口由总负责人登记，模块不修改公共入口。

迁移为同文件 `BEGIN IMMEDIATE` 追加 DDL/DML，连接无池化、启用外键，SQLite 锁等待1秒；
失败事务回滚，不循环重试、不复制替换在用库、不重启服务。成功提交前完整读回动作并对照原件。
执行前使用 Microsoft.Data.Sqlite BackupDatabase 保存一致备份到 `work/runtime/sqlite/backups/`。
备份恢复必须由总负责人安排停止消费者；运行中的原库不得直接覆盖。
只读消费者继续使用旧缓存/已提交快照；SQLite 在提交时自行排他，持续读锁会导致有界失败及回滚。
实际规范库写入窗口由总负责人协调，与要求停消费者的文件替换式发布分开。

定向验证：独立工具/server 编译0警告0错误；
`ClientModelActionSqlTests` 覆盖旧库迁移、模型内唯一/外键、失败模型隔离、重复运行不变、
重建保持 ID 与预留序列、追加不回收 ID、错误身份回滚、写锁有界失败、
持久读快照阻止提交时完整回滚（新表不存在）、派生字段篡改拒绝。
另在一致副本逐条对照当前12份 KFM：4,766条动作、0失败；小兔子 `char/l.kfm` 为1,138条。
来源/模型 ID、原 payload SHA 与既有自增序列指纹保持
`3337b46cc2d6841381ca87627a10d3384440b94b93350789252e304851746d2d`。
日志：`work/tmp/model-action-sql-{build,directed-build,directed}.log`、
`work/tmp/model-action-sql-stage-20261010.log`。

规范库执行状态：总负责人开放本次四表同文件追加事务窗口后，已成功提交12模型、4,766条动作、0失败；
逐条对照原件通过，旧来源/模型ID、payload SHA及旧自增序列指纹与副本结果相同。
重复迁移 `AddedModels=0`，保持动作覆盖和ID。
一致备份：`work/runtime/sqlite/backups/impact_client_18_0_1_58.model-actions-20261010033239-eab6d275.db`；
备份SHA-256：`ae4bda37fb67a2ef22f45de56e0b9605ace6e70253d16bd6ec8a2bbf832956fc`。
实际写入日志：`work/tmp/model-action-sql-applied-20261010.log`。
现有 `ClientModelActionCatalogTests.Run` 定向重跑通过，覆盖原布局/非法输入、逐模型隔离、
当前12份资源及53处怪物布置的原API兼容；日志 `work/tmp/model-action-sql-catalog-20261010.log`。
本次不执行全量检查、历史审计或重启/实机验收，正在运行的旧进程不会自动换成新SQL读取实现。
