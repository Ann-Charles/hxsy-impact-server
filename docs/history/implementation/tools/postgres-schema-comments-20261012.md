# 共用开发库表与字段中文备注

日期：2026-10-12。用户指出当前库表及字段没有备注；本次直接对当前选择的PG业务与商城schema补充原生`COMMENT ON`，并将定义纳入源码建库/升级入口。

## 已确认范围与结果

| schema | 表 | 视图 | 字段 | 补充备注 |
| --- | --- | --- | --- | --- |
| `hxsy_business_20261011_220513` | 46 | 2 | 303 | 表/视图48项、字段303项 |
| `hxsy_mall_20261011_220513` | 6 | 0 | 31 | 表6项、字段31项 |
| 合计 | 52 | 2 | 334 | 388项 |

操作前由`pg_class`、`pg_attribute`与`pg_description`读取真实元数据，54个表/视图和334列全部缺少备注。补充后在同一事务内重读：缺失表/视图备注0，缺失字段备注0；事务已提交。读写仅涉及数据库备注元数据，不修改游戏业务行、结构版本或运行目标，不需要停服。

背包的`inventory_items`18列、`inventory_containers`5列，以及关系化`character_progress`11列均已完整补充。数据库工具刷新schema/表元数据后可直接查看中文备注。

## 语义与来源

说明依据当前业务/商城PG结构、schema23角色结构、资产扩展及对应C#消费者：账号、登录凭据、角色成长/生命/点数、任务/复活点、背包/装备、货币、奖励/掉落、源神、强化、资产版本/租约、商城目录/钱包/订单、运行配置和迁移状态。

备注包含业务用途、主键/外键ID归属、客户端原始ID与库内主键的区别、时间单位、已确认状态值、数值范围及JSON保留用途。JSON与原始二进制归档按现有消费者解释，不为了填备注推测未读清的协议含义。

待确认语义仍明确保留：`inventory_items.field58`对耐久型定义是最大耐久，堆叠型含义待确认；绑定/角色控制/人物状态的未知位、SurvivalGhostMode其他取值、商城活动Raw字段继续注明待确认/待验证。备注不构成新增Impact或V15取证结论，也不重命名这些字段。

## 实现与入口

SQL定义位于`src/server/Impact.Server/Persistence/Postgres/Schema/comments-{common,character,assets,config,mall}.sql`。`PostgresSchemaComments`加载同批嵌入资源，视图说明复用现有`CurrentCurrencies.Definitions`映射，避免建立另一份货币资料权威。

当前共用库通过`Impact.PostgresSetup comment-schemas <workspace>`补充；先核对两个schema的全部目标都有定义，再在一份事务中补充缺失备注，已有非空备注保留。空定义、重复定义、缺少实际列的说明或写入失败都会中止，不以泛化“未知字段”占位充数。

新建PG目标、角色结构显式升级、资产扩展显式安装入口同步补备注。游戏普通启动继续只检查已有结构，不增添每次启动的写库或备注扫描。

Task入口：

```powershell
uv run --frozen task server:database-comments:apply
uv run --frozen task server:database-comments:inspect
```

二者使用当前忽略配置选择的共用开发库；可选传入`work/`下的元数据报告路径。没有新建独立数据库或测试schema。

## 验证与产物

服务端和显式管理工具必要编译：0警告、0错误。8个修改服务端文件的`server:reuse:check`通过。实际库备注完整性已由应用事务内元数据重读确认；没有启动全量检查、功能回归、迁移数据巡检或运行服重启。

产物位于`work/exports/database-comments-20261012/`：`before.json`、`after.json`为仅含结构/备注的元数据报告，`inspect-before.log`、`apply.log`、`build.log`、`reuse.log`保留对应结果，不包含连接凭据或业务行。未来新建schema/升级自动补充与手工已有备注保留的集中测试场景已登记，未建立一次性独立环境重复测试。
