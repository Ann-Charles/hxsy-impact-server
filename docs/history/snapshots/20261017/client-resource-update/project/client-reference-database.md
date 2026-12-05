# 当前客户端静态资料库

本页只管理Impact `18.0.1.58`静态资料。唯一库为`work/runtime/sqlite/impact_client_18_0_1_58.db`，使用Microsoft.Data.Sqlite/SQLite只读Catalog；业务/商城状态使用Archive持有的Npgsql/PostgreSQL，两者不能混称“项目数据库已全部改PG”。旧impact.db/mall.db不是在线业务权威。

## 身份与来源

| 身份 | 当前登记 |
| --- | --- |
| game.bin SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| packageindex SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| application_id | `0x48585344` |
| 核心资源结构 | ClientResourceSchema版本5；基础/扩展版本分别由实际metadata登记 |
| 已登记全量样本 | `work/samples/18.0.1.58_21b311448cd9_all-data-20261008/` |

同版本补表、语义列/模型/动作扩展继续使用同一路径，完整数据库文件SHA随合法更新改变；不再把B17的41ba…或其他历史文件SHA列作永久当前身份。Catalog必须校验原客户端、索引、来源和资源哈希；同PE版本但字节不同也不能混入已登记样本。

C开头资料是当前客户端静态定义，不是准确的同版本S端定义。字段保留不保证客户端有运行消费者；服务端用途允许按当前资料映射和V15业务接公共候选链，不以客户端bit裁定函数为前置。原值/布局、业务映射、候选算法、协议表现与实机证据分开，详见[统一边界](server-reference-policy.md#客户端c表与服务端业务的证据边界)。

## 查询与原始ID

先查`source_tables/source_layouts/field_dictionary/source_payloads`，再复用ClientDataCatalog、ClientResourceCatalog及专属业务Catalog。按原client_id/client_key查询，保留前导零、字符串/负键、重复原键、source_row和分节信息。自增id只作库内主键，不代替网络ID；唯一实体查询遇重复主定义要明确报错。

同版本重建按来源/资源哈希/行位置保持已有实体ID与自增上限，跨版本不承诺同一自增ID。长字段、原空串与未出现的NULL分别保存；超256列放source_extra_fields并按原序重建，不截断数组。

## 字段、模型与来源

已确认语义使用实际SQL语义列，不能继续只写文档、SELECT别名或维护field_XXX平行语义。确认时同批更新字段字典、导入/迁移、Catalog、必要消费者及待集中测试点；布局确认或未知项继续保留原序号/原文及待验证状态，不按V15偏移或多数相同值猜名。

原始payload及来源证据留在同库/原归档。模型资源、KFM/NIF身份、动作、sequence index与Motion语义分别记录；原始KFM、来源hash和逻辑ID保留。静态动作存在不等于live动画已加载，模型扩展不计入旧文本表数量。

当前实现入口为`src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/`，资料CLI为`src/tools/Impact.ClientData/`。Python只用于辅助采样/导出，运行定义仍经规范Catalog读取，不另建长期CSV/JSON或单ID硬编码来源。

## 更新与发布

文件替换式导入/重建先停止所有实际消费者，包括五服务中读取该库的应用及GM；无WAL不证明无人读取。校验已登记样本和包索引，临时构建/事务、读回来源/完整性/外键、核原文件fingerprint后原子替换；失败保持原库。模型/动作补充保留既有来源、ID及原字节，不重置已确认数据。

Taskfile提供`client:reference:export`、`client:db:import`、`client:db:verify`、`client:models:import`、`client:fields:rename`等入口，实际参数按任务和CLI帮助。旧单次KFM“先备份再在线追加”的执行窗口属于历史批次，不自动成为每次补库要求；备份只按用户明确节点，已有不可变样本与备份不删除。

静态资料确认/迁移需要修改文件的`server:reuse:check`及涉及字段时的`--database`检查，功能测试遵守开发/集中约定。本次文档整理没有查询或改动资料库。SQL查询方式见[字段查询](client-data-query-schema.md)，各次入库与模型证据从[资源模块](../modules/resources.md)检索。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/client-reference-database.md)，不继续作为当前执行步骤。
