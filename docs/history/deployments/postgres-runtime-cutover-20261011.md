# 业务与商城 PostgreSQL 迁移和运行切换

2026-10-11用户授权“开始迁移和切换”。本轮迁移业务schema22的38张表与独立商城的5张表，静态资料继续读取只读 `impact_client_18_0_1_58.db`。PG实际服务为18.4，驱动Npgsql9.0.5，服务端.NET8。本记录是本地持久化与验证证据，不是Impact官方算法证据。

## 已确认的实现

- `BusinessDatabaseTarget` 明确承载SQLite或PG目标与连接池生命周期；游戏和GM分别拥有一个池，业务与商城schema共享本进程的池。没有全局连接注册表，也没有每个Store另建PG池。
- `BusinessConnection/BusinessTransaction`统一现有业务事务签名；库存、消耗、货币、快捷栏、任务、源神、强化、奖励与回执继续在调用者的同一连接和事务中提交。现有Store同步API保留，PG底层使用有预算的驱动异步操作；这尚未把所有场景内数据库等待变成无等待提案管线。
- 写入在公共入口锁定角色，账户钱包和共享源神按账户→角色顺序加锁；同事务缓存已验证的角色所属账户。HP批次按角色ID排序锁定。配置保存锁修订行并在同事务验证、写入、审计；原生PG触发器发布修订。
- 只读快照采用PG RepeatableRead/READ ONLY；无修改事务继续预览、关闭读事务、重新锁定并重读写入。静态Catalog保留SQLite类型和来源校验。
- PG SQL直接实现JSONB局部合并、UPSERT、二进制、UTC时间和语义字段读取，没有运行时正则SQL翻译。保留未知JSON属性、完整uint32物品ID与拆分uint64余额，原生DDL保留FK、唯一键、CHECK、索引和修订触发器。
- 补齐PG错误分类到登录、会话、配置、场景和GM响应；已知冲突/锁预算与提交结果未知区分，通用资产入口不自动重放提交结果未知的操作。注册并发唯一键冲突转为重复账号；GM发放继续复用已有单号回执。
- PG选中后要求两个schema都为已核对的ready迁移，配置或连接错误直接失败，不自动回落SQLite；启动不执行历史SQLite迁移或自动导入。

## 数据迁移证据

一致备份通过SQLite backup API获取，不直接复制可能遗漏WAL的主库。原始备份：
`work/runtime/sqlite/backups/pg-cutover-20261011-215055/`。
切换前再次备份为`pg-cutover-20261011-223039/`，清退遗留旧GM后再次备份为`pg-cutover-20261011-223331/`；三次业务和商城摘要相同，后两次重新核对PG全部43表通过。

| 内容 | SHA-256 |
| --- | --- |
| impact.db，schema22 | `44dcde3c1fbe0ddc42e67a0dd01ea4f434854bf91d7e9409726d551461f19c33` |
| mall.db，user_version0 | `3bb0cde733ae05d5a3f00a7ac028b2b4e3e469a72da796a5be66b92ca75138f5` |

迁入目标：`hxsy_business_20261011_220513`与`hxsy_mall_20261011_220513`。
按FK顺序用显式类型的binary COPY导入；两个schema的数据和ready标记在同一PG事务提交。
逐表核对行数与排序后的行摘要，认证字节、库存品质/组合、完整余额、REAL位值和未知JSON值都参与；JSON仅忽略排版/键顺序，数字按精确系数和指数归一，不转double。
导入期间只关闭业务USER触发器，内部FK约束保持启用；完成后恢复触发器并重设identity序列。

原始运行库没有移动或覆盖。数据核对清单：
`work/exports/postgres-migration-20261011/migration-report.json`，43张表全部一致。
运行账号1个、角色4个、原始库存53件、币种账本29行、商城商品5835条；GM运行只读接口复核账号/角色数1/4。

## 定向验证

没有执行全量check、全量服务端测试或全量历史审计。

| 验证 | 已确认结果与日志 |
| --- | --- |
| PG公共基础2组 | 配置、故障分类、80次争用扣物扣币40提交/40拒绝、80次首次入账、防重、回滚、uint64、只读隔离、不同角色并行、取消和池准入；`pg-runtime-validation.log`末尾PASS |
| PG真实Store/迁移 | 43表迁移核对；账号密码/新身份；拆合与80次扣物扣币守恒；货币回滚、快捷栏、位置、HP/Buff、未知JSON、GM读取、配置触发器、源神租约、跨角色商城钱包和领取；并测任务接受/交付、HP合并/退役屏障、经验及冒险之路；`pg-runtime-stores-final.log` PASS |
| PG加密登录与商城 | 登录、角色创建/选人、World/Zone初始化、原生库存变化、商城购买/领取/防重、重连和错误ticket；`pg-runtime-final-validation.log`对应组PASS |
| PG加密恢复与Buff | 扣物、冷却拒绝、定时回血、Buff增删、币种单次/批次、重连；`pg-runtime-final-v7.log`对应组PASS |
| PG加密技能初始化 | 初始技能、保存装备、派生面板与移动速度；`pg-runtime-final-v7.log`对应组PASS。此组合成资料不用于当前采集动作或完整战斗资格证据 |
| SQLite直接受影响15组 | 资产、认证/登录、存档、快捷栏、位置、任务、商城、配置、强化和HP；`pg-sqlite-compatibility.log`全PASS |
| 复用约束 | 最终82个明确选择的持久化/PG/直接受影响入口文件通过；`pg-reuse-final.log`。未改变静态字段语义，无需资料库字段重命名检查 |
| 回退演练 | 已修改PG的账户/角色、资产、任务、配置及商城后，反向导出43表逐表核对，SQLite重新初始化并验证密码、完整余额、3个新角色及5835条商城；`pg-runtime-rollback-verified.log` PASS，成功测试副本清理 |

测试schema使用当次GUID前缀，清理只能针对当次构造的两个测试schema，不能从运行配置读取删除目标。
测试发现并修复`ItemUseStore.ReadProfile`和`NativeQuestStore.ReadProfile`尚未关闭读取器就查询账本的问题。
旧TCP夹具补齐新增经济通知和延迟Buff UI复位包的消费；PG恢复夹具把tick间隔放大到3秒以留出网络往返，原生包字段与状态断言保留。技能移动速度断言读取同一档案的实际浮点值；采集合成资料缺口不冒充已验证。

## 配置与运行

运行选择文件：忽略的 `work/runtime/business-database.local.json`，模板 `config/business-database.example.json`。
它引用忽略的PG连接配置及明确的业务/商城schema，不含数据库密码；密码只保存在用户填写的本机文件。
游戏、GM网页、商城导入CLI及强化配置CLI都读取同一选择文件。

2026-10-11 22:31启动PG游戏服务：PID7272，账号6545、登录6546、World6547、Zone6548。
服务器运行DLL：`work/runtime/server/fdc4fecf604a4e9d99efa79121856b65/Impact.Server.dll`，
SHA-256 `EEB80FEA2D5204DB4C40829E6E38096866F326C6F38BFC60B7638A57A48DCEB5`。
日志`local-server-223129-050.out.log`明确确认PG目标，stderr空，账号health ready。
PG GM：PID28760，6580，`api/gm/status`明确返回postgresql及两个目标，账号/角色读取成功，stderr空。
端口冲突时核对并停止了本工作区19:58遗留GM进程PID42800，它未被旧状态文件追踪；没有停止其他项目或IDA进程。

## 回退与后续边界

PG接受真实新写入后禁止直接重开旧SQLite。需要先停止游戏/GM写入，再使用`server:postgres:tool -- export <配置> <业务schema> <商城schema> <原始备份目录> <新目录>`。
反向导出使用一个PG RepeatableRead只读快照，把43表写入全新SQLite副本；保留原SQLite结构，导出中暂停修订触发器，FK/值核对后恢复触发器，保留自增序列高水位，最后才生成`verified-export.json`。
只核对成功的输出可作为停写后的回退候选，运行选择切换仍是单独明确操作。失败输出不会写ready标记、不会覆盖原库或运行配置。

对应命令：`server:postgres:backup`、`server:postgres:tool`、`server:postgres-runtime:check`。
迁移/导出不由游戏启动自动调用。当前完成本地数据迁移和运行切换，未做100/500/1000玩家的MMO容量验收，也未完成所有场景内同步I/O的解耦；这些保持计划后续项，不能由本轮并发样板推定容量。
