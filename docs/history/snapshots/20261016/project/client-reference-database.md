# 客户端资料库

日期：2026-10-09。范围仅为 Aura Kingdom Impact / 源神启动 18.0.1.58。

## 文件与来源约定

按用户要求，每个客户端版本保留一份静态资料库，命名为
`impact_client_<主版本>_<次版本>_<构建号>_<修订号>.db`。
当前文件为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，核心schema 5、模型资源扩展1，application_id 为 `0x48585344`。
文件名不包含快照日期、schema 或哈希；完整来源哈希保存在库内并由服务端校验。
同 PE 版本但客户端或索引哈希不同的资料不能混入已有库。

账号、角色、背包及商城等可变状态已于2026-10-11迁往PG，见[迁移与切换](../../../deployments/postgres-runtime-cutover-20261011.md)。`work/runtime/sqlite/impact.db`保留为切换前快照及兼容测试来源，不再承载在线写入。
资料类别共用一个库；业务状态与只读资料分开。

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 全量快照：`work/samples/18.0.1.58_21b311448cd9_all-data-20261008/`。
- 原文导出：`work/exports/18.0.1.58_21b311448cd9_all-data-20261008/reference/`。

范围为已盘点的 180 份游戏资料、11 份表现配置，以及地图关联的 975 个场景资源，共 1,166 份。
20 份未恢复原文件名的资源按哈希命名并入库，不能据此推定玩法语义。
不包含授权文本 lic1.ini，也不将所有模型、贴图、音频等二进制资源算作游戏数据表。
已登记的旧快照与历史导出保持不变。

B17另将同game.bin/packageindex哈希的8份已确认KFM完整原始资源补入该库，
不把模型二进制混入上述1,166份文本/场景资料计数。
B17补库完成时的规范库SHA-256为`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`；
这是历史文件快照哈希。同版本后续补库仍用同一路径，不能把该值作为永久当前哈希。
B26来源记录见[活动运营适配](../../../implementation/scene/scene-activity-operation-gates-b26-20261009.md)；实际读取时核对库内来源及当次文件身份。
改前`9908f982...949`仅保留历史回滚归档，不是并行运行资料源；详见
[B17规范模型入库](../../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md)。

## 数据读取优先级

游戏静态资料的查询、分析和服务端实现优先从当前版本的本地资源数据库获取。
先查询对应资料表、field_dictionary 与 source_tables；需要原文字节时读取 source_payloads。
已经入库的资料复用现有数据，避免重复解包或维护硬编码、CSV/JSON 等并行数据来源。

服务端优先使用现有只读 ClientDataCatalog、ClientResourceCatalog 及对应业务资料接口，
校验 game.bin/packageindex 哈希，并按原始 client_id/client_key 查找游戏定义。
库内缺失或字段含义缺少证据时，明确记录缺口，再查询同版本原始资源或按项目规定通过 IDA MCP 验证；
确认后补充入库和文档，不用其他版本的数据或推测值替代。
账号、角色、背包等运行状态仍从业务库获取。

## 主键与服务端 ID

所有用户表统一使用 `id INTEGER PRIMARY KEY AUTOINCREMENT`，包括来源和字段字典等元数据。
SQLite 自身维护的 sqlite_sequence 不属于用户表。

实体行另存 `client_key TEXT`，完整保留原始首字段，包括前导零、字符串和负数。
纯十进制 uint32 键提供生成列 `client_id INTEGER`，不能转换的原值为 NULL。
`source_id`、`source_row` 与 `section_name` 保存来源位置，原始重复键完整保留。
数据库主键 id 与游戏协议、业务物品模板引用的客户端 ID 具有不同含义。
服务端查资料必须使用 client_id 或 client_key；不能把自增 id 发给客户端作为模板 ID。

`ClientDataCatalog.GetItem/GetBiology/GetMission/GetMap/GetPartner` 仍接收、返回原始客户端 ID，
独立字段按原顺序重建，兼容已有物品定义与背包逻辑。
`ClientResourceCatalog` 提供任意资料按客户端 ID/原始键查询、场景分节查询和地图场景关联查询，
重复键返回多条记录；唯一实体接口遇到重复主表定义会明确报错。

同版本重建按 SQL 表、资源哈希、原始行位置保留已有实体自增 ID，source_tables.id 也保留。
先预留已有自增序列，再添加新来源和新行，避免补表或较早场景插入导致原编号漂移。
元数据辅助行的自增编号不作为持久业务引用；跨版本自增编号也不保证相同。

## 字段与证据

资料表为 data_*，中文文本为 text_*_cn，表现配置为 config_*，场景分节为 scene_*。
每类独立 SQL 表，字段展开为 TEXT 列，已确认物品数值另提供 INTEGER 筛选列。
未知字段使用原始序号 field_002 等，不把推测当作字段语义。
场景每行原有字段数量单独保存：原本空字段为 TEXT 空串，未出现的补齐列为 SQL NULL。

超过 256 个字段的场景行把后续字段存到 source_extra_fields 子表，
以 source_id、section_name、source_row、field_ordinal 定位，value 为单字段原值。
长数组可直接筛选、排序、关联，读取接口按序重建完整字段数组，绝不截断。
原始资源完整字节存入 source_payloads，脚本、换行和编码证据可以从库中恢复。
少数无法按 UTF-8/Big5 解码的表现配置使用可逆 Latin-1，字符语义仍待验证。
拆分行与字段不意味着任务脚本、事件、AI 或所有数值规则已经解析为可执行服务端逻辑。

模型扩展使用`model_resource_metadata`、`model_resource_fields`和`model_resources`三个AUTOINCREMENT表。
扩展版本与解析证据、字段字典、原始payload、资源/容器哈希、索引offset/size/checksum/stamp，
以及从原字节读出的NIF路径/字节位置/Motion key共存在同一个规范库。
`ClientResourceCatalog.GetModelResources/GetModelResource`仍通过相同game/index身份校验与只读连接。
只支持已确认的当前KFM 2.2.0.0b、endian1前缀；每次读回核对payload哈希、原始资源路径/hash绑定和派生字段。
`ClientMotionCatalog`对归档模型采用实际NIF basename，对未归档模型保留明确未确认的KFM文件名候选。
该静态映射本身不证明live动画存在或动态动作家族。自动攻击另有当前显式动作、切片及提交证据，
见[B18自动攻击](../../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)，不能从KFM入库单独推导全部动作支持。

KFM动作扩展1在同库增加`model_actions`、`model_action_sources`、`model_action_fields`、
`model_action_metadata`，全部使用自增主键，原动作编号另存`action_id`，按模型外键与动作编号组合唯一。
KF路径与`sequence_index`独立成列；原始KFM继续归档，来源记录保存原件SHA与完整解析结果摘要。
`ClientModelActionCatalog`通过`ClientResourceCatalog.GetModelActions()`读取SQL明细；
原reader用于导入和原件验证。模型追加导入自动补动作，全量重建保留动作ID及自增上限。
当前补库执行与定向验证见[动作SQL入库](../../../research/impact/client-model-action-sql-20261010.md)。

## 导入、发布与验证

文件替换式发布（全量导入/重建、原件模型追加）必须先停止资料库消费者，不能仅凭没有 WAL 判断无人读取。
KFM动作扩展允许由总负责人协调的同文件追加事务：先一致备份，核对当前game/index与旧来源，
`BEGIN IMMEDIATE`仅增加动作扩展，锁等待1秒且失败立即回滚，不重试、不替换原文件或重启消费者。
提交前对照原始KFM，提交后核对已有来源/ID/序列；读锁持续占用时此次写入放弃。
该例外不推广为其他资料写入；从备份恢复仍须停止消费者后由总负责人安排。
客户端导入 CLI 自动选择规范文件名，只接受 format 3 全量导出；旧摘要仅供历史库复核。

```powershell
uv run --frozen task server:stop
uv run --frozen task client:db:import -- work/exports/18.0.1.58_21b311448cd9_all-data-20261008/reference work/samples/18.0.1.58_21b311448cd9_all-data-20261008
uv run --frozen task client:db:verify -- work/exports/18.0.1.58_21b311448cd9_all-data-20261008/reference work/samples/18.0.1.58_21b311448cd9_all-data-20261008
uv run --frozen task server:start
```

全量采样入口为 task client:reference:export；辅助复核入口为 task client:db:verify:independent。
导入代码位于 src/server/Impact.Server/Persistence/ClientData/，CLI 位于 src/tools/Impact.ClientData/。
Python 仅用于资源快照/导出和独立比对，持久化实现使用 C# / .NET 8 与 Microsoft.Data.Sqlite。

模型补库入口`task client:models:import -- <canonical-db> <registered-sample> <work/exports/manifest.json>`，
必须先停止实际服务端/GM等消费者；CLI校验已登记快照、当前安装PE/index、包索引、容器hash和解压原字节。
输入manifest仅为导入运输与证据，不是运行来源。既有模型资源身份/字节/provenance必须保持，重复导入不改文件。
补库采用原库复制、临时库事务、完整读回/完整性/外键检查、原库fingerprint核对后原子替换。
全量文本库重建会验证并保留已存在模型资源及其ID/自增序列，不会静默丢失扩展。
独立入口`task client:models:verify:independent`逐表记录核心row/bytes/id/sequence，改后与改前基线比对，
并重新核对每份KFM原文件、当前包索引/容器、NIF前缀和归档字典。

发布顺序为核对快照、容器和资源哈希，严格解析并与原始字节重新比对，
临时库事务构建，逐行读回全部字段与超长子表，检查来源、完整性和外键，再原子替换规范文件。
已有来源必须全部保留且字节与身份不变；拒绝丢表、来源变化、活动 SQLite sidecar 或构建期间原库变化。
构建失败不修改正式库。跨版本引用需要重新验证；消费者核对完整 game.bin/packageindex 哈希。

测试覆盖前导零、字符串与重复客户端键、场景变长/超长字段、中文名称、物品数值、
地图关联、补表后编号稳定、禁止丢来源/混版本、解析字段篡改及失败发布保持原库。
历史 findings 中的旧库名仅描述当时产物。当前结构及 SQL 示例见 [字段化查询](client-data-query-schema.md)。
