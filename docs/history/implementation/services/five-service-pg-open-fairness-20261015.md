# Archive 建连等待、未执行重试与纯读退休

10角色原生协议集中测试有一个World认证连接在读取角色列表时失败。实际Archive栈为 `BusinessDatabase.Open → PostgresConnectionPool.RentAsync → Npgsql AuthenticateSASL → TimeoutException`，约10秒；不是库存写入、事务行锁或技能场景锁。错误发生在业务连接返回、事务和业务SQL执行之前，旧入口却统一报CommitUnknown/NotReady，导致该World连接退出，并给Archive留下不能正常排空的只读观察根。证据在 `work/tmp/five-service-concentrated-tests-20261015/pg-authentication-failure/`；不据一次样本断言PG服务器慢或网络一直异常。

## 公共修复

Archive固定快照、Cold、Owner和闭合业务入口声明一个 `AtomicDatabaseUnit`：唯一外层PG事务，内部Store借用原连接/事务。只对这一可证明原子单位，连接租用按原工作任务保留一个async flight，未完成立即返回公平队列，不占保存/前台工作者或持有场景锁。暖连接可立即领取；物理连接预算、lane预留及共享额度保持原计数。原任务结束时，尚未领取的实际连接必须完成清理并释放，不能把迟到连接交给另一个任务。

`scheduledOpenTimeoutMilliseconds` 默认1000，请求取消单次建连；Npgsql实际完成取消/清理前仍保留真实物理槽位，不提前宣布容量释放。原任务的整体新请求期限仍有效。不存在为了通过测试扩大PG池、延长所有超时或提高工作者数的配置改动。

只有上述原子单位的公共Open失败可标记 `BeforeOperation`，且只对暂时不可用/取消按原队列重试。数据库命令异常、约束拒绝、错误凭据及提交未知不能由此自动重跑。普通可含多个事务的回调默认不启用该能力，避免后续Open失败重放先前已经提交的业务。多角色/账号操作保留调度预算，SQL归属仍依据明确声明的实际参与者，不能把调度queue key当作角色授权。

严格只读 `Execute` 已由闭合策略和PG只读事务约束；其失败仍对调用者返回失败，但不保留一个虚构的业务提交未知根阻挡其它写者退休或Archive停服。Resolve/Confirm及所有可能写入的业务仍保留原未知结果规则。Received/Queued与写到socket不算Committed。

## 验证

`PostgresScheduledOpenIsolationTests.PreOperationRetryAndFairness` 使用真实TCP故意不完成PG认证；A等建连时，B在同一个前台工作者完成；随后明确关闭未认证连接，验证原Open失败分类、原任务重试、取消后全部lane槽位实际归还。另反射实际Archive入口验证：纯读NotReady为失败终态，写入NotReady继续未知；普通命令Unavailable、CommitUnknown及Rejected不会变成安全建连重试。假服务不接收业务SQL，也不访问另一个测试库。

首次同步等待版本暴露工人仍被握手等待占用，已改为原任务async flight。早期夹具对Npgsql取消响应耗时的假设也单独保留失败，不当作通过；最终改为可控关闭未认证连接验证确定失败。`pg-open-final-recheck.json` 两组通过，包含原Cold期限/安装确认/角色隔离组；实际10/100角色链及最终部署状态由[整合记录](../../validation/five-service-concentrated-tests-20261015.md)维护。

本次没有业务schema升级、数据全库复制、额外备份或整库巡检。旧部署中尚未支持本契约的失败根保留原诊断及SafelyStopped=false异常实例证据，不能被新测试追认成功。
