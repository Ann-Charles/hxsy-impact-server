# 当前客户端静态资料库

本页管理Impact客户端静态资料及资源修订。服务与GM当前统一绑定`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`与下表索引；资源更新按独立索引身份导入，不因PE版本号未变覆盖旧库。使用Microsoft.Data.Sqlite/SQLite只读Catalog；业务/商城状态使用Archive持有的Npgsql/PostgreSQL，两者不能混称“项目数据库已全部改PG”。旧impact.db/mall.db不是在线业务权威。

## 身份与来源

| 身份 | 当前登记 |
| --- | --- |
| game.bin SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| packageindex SHA-256 | `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997` |
| application_id | `0x48585344` |
| 核心资源结构 | ClientResourceSchema版本5；基础/扩展版本分别由实际metadata登记 |
| 已登记全量样本 | `work/samples/18.0.1.58_21b311448cd9_idx_f6ca849d0efe_20261017/` |

同一game.bin与packageindex身份下补表、语义列/模型/动作扩展继续使用同一路径，完整数据库文件SHA随合法更新改变；不再把B17的41ba…或其他历史文件SHA列作永久当前身份。Catalog必须校验原客户端、索引、来源和资源哈希；同PE版本但字节不同也不能混入已登记样本。

官方更新可能只改变packageindex而不改变PE版本或game.bin。本例新修订使用`impact_client_18_0_1_58_idx_f6ca849d0efe.db`，后缀来自完整索引SHA-256的前12位；完整哈希仍在dataset及快照清单中校验。每个资源修订只有一份SQL资料源，旧库只保留为历史样本，不能混表。[更新批次](../history/implementation/tools/client-resource-update-20261017.md)记录原件导入；[运行切换](../history/deployments/client-resource-cutover-20261017.md)记录字段适配、完整构建发布与服务重启。

C开头资料是当前客户端静态定义，不是准确的同版本S端定义。字段保留不保证客户端有运行消费者；服务端用途按当前资料映射、同类说明及显式本地策略接公共候选链，不以客户端bit裁定函数为前置。V15按[停用决定](server-reference-policy.md#v15参考停用-2026-10-17)仅保留历史来源。原值/布局、业务映射、候选算法、协议表现与实机证据分开，详见[统一边界](server-reference-policy.md#客户端c表与服务端业务的证据边界)。

## 查询与原始ID

先查`source_tables/source_layouts/field_dictionary/source_payloads`，再复用ClientDataCatalog、ClientResourceCatalog及专属业务Catalog。按原client_id/client_key查询，保留前导零、字符串/负键、重复原键、source_row和分节信息。自增id只作库内主键，不代替网络ID；唯一实体查询遇重复主定义要明确报错。

同版本重建按来源/资源哈希/行位置保持已有实体ID与自增上限，跨版本不承诺同一自增ID。长字段、原空串与未出现的NULL分别保存；超256列放source_extra_fields并按原序重建，不截断数组。

## 字段、模型与来源

已确认语义使用实际SQL语义列，不能继续只写文档、SELECT别名或维护field_XXX平行语义。确认时同批更新字段字典、导入/迁移、Catalog、必要消费者及待集中测试点；布局确认或未知项继续保留原序号/原文及待验证状态，不按V15偏移或多数相同值猜名。

原始payload及来源证据留在同库/原归档。模型资源、KFM/NIF身份、动作、sequence index与Motion语义分别记录；原始KFM、来源hash和逻辑ID保留。静态动作存在不等于live动画已加载，模型扩展不计入旧文本表数量。

当前实现入口为`src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/`，资料CLI为`src/tools/Impact.ClientData/`。Python只用于辅助采样/导出，运行定义仍经规范Catalog读取，不另建长期CSV/JSON或单ID硬编码来源。

原演出资源另存同库`cutscene_resources/cutscene_resource_sources/cutscene_resource_field_dictionary`，包括payload、包索引/容器来源、场景原宏与具名header时长。`ClientCutsceneTimingCatalog`按实际观察到的stem读取；新增表不改变原dataset导入时间、game/index身份或核心schema5，完整文件SHA仍随合法追加变化。按协调窗口进行的additive追加不替换库文件；原件完整重建继续要求消费者离线，并保留演出档案/原来源。具体批次见[演出资料规范追加](../history/implementation/quests/scene-client-trigger-completion-20261018.md#演出原件与时长规范追加)。

## 更新与发布

全新克隆使用 `client:reference:bootstrap -- --install <本机客户端安装目录>`，从匹配安装恢复静态资料。来源清单只记录定位信息，原始客户端资源由本机安装提供。安装已换版本时，`--candidate` 可从同一清单启动新版本资料比对，另存候选样本和导出。首次运行和可重建范围见[源码交接](source-handoff.md#从客户端生成静态资料库)。

文件替换式导入/重建先停止所有实际消费者，包括五服务中读取该库的应用及GM；无WAL不证明无人读取。校验已登记样本和包索引，临时构建/事务、读回来源/完整性/外键、核原文件fingerprint后原子替换；失败保持原库。模型/动作补充保留既有来源、ID及原字节，不重置已确认数据。

Taskfile提供`client:reference:export`、`client:db:import`、`client:db:verify`、`client:models:import`、`client:fields:rename`等入口，实际参数按任务和CLI帮助。旧单次KFM“先备份再在线追加”的执行窗口属于历史批次，不自动成为每次补库要求；备份只按用户明确节点，已有不可变样本与备份不删除。

更新提取使用`client:reference:update:snapshot -- --install <官方安装目录> --baseline-db <旧资料库> --sample <新快照目录> --output <新导出目录>`。旧库仅提供已登记名称/布局线索，原始数据全部从新索引指向的容器读取；额外扫描当前C表桶，中文清单核资源键，新地图从当前C_Node读取，KFM按BiologyList真实文件名关联。`--models-only`可单独补齐全模型清单。快照/导出目录必须新建，复制前后及导出结束核输入哈希；原件、原ID和未知字段保留。

跨索引导入不自动放宽业务Catalog中既有样本限定，也不把旧索引的字段确认批量套到新内容。字段证据复核、必要消费者适配及切换仍按实际改动处理。本次game.bin字节相同、已有来源的表版本与列布局相同，按原证据对应序号恢复语义列并绑定新来源哈希；未知字段不升级为confirmed。来自旧官服抓包的动态礼包快照没有新版本重取时继续留在旧库，不当作新包内静态资料复制。

静态资料确认/迁移需要修改文件的`server:reuse:check`及涉及字段时的`--database`检查，功能测试遵守开发/集中约定。原件重新导入的核对与新字段语义确认分别记录。SQL查询方式见[字段查询](client-data-query-schema.md)，各次入库与模型证据从[资源模块](../modules/resources.md)检索。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/client-reference-database.md)，不继续作为当前执行步骤。
