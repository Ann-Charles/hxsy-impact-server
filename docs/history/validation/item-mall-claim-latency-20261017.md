# 商城领取入包延迟分段定位（2026-10-17）

本批回应“入包很慢，哪里延迟高”，只增加既有最小复现的可选计时，没有修改或发布运行服务。
已修复PG归属与拒绝基线的范围见[前批修复](../implementation/items/item-mall-archive-fence-rollback-retirement-fix-20261017.md)。

## 当前真实请求

Game17556的work/logs/20261017/services/game/50a0e32ba8b44fdc88209948bd26ddf5/stdout.log：

| C43615收到时间 | S46355成功日志时间 | Game处理间隔 |
| --- | --- | --- |
| 10:59:36.6490149 | 10:59:39.0015679 | 2352.55ms |
| 10:59:39.0130587 | 10:59:41.3452134 | 2332.15ms |
| 10:59:41.3600871 | 10:59:43.5862672 | 2226.18ms |
| 10:59:43.6012202 | 10:59:46.1745629 | 2573.34ms |

均status0，平均2371.06ms；从首个请求到最后成功日志共9525.55ms。
日志中下一次领取在前一次成功后约11–15ms到达，四件领取实际串行。
11:00:18的暂存列表已为空。此处理间隔不是客户端渲染延迟的直接测量。

## 开发库同路径最小计时

在既有MallClaimArchivePgFence实际PG最小组增加HXSY_MALL_CLAIM_TIMINGS=1可选输出，
只测本组账号/角色/订单，仍执行原防重与回滚断言并清理本组数据。没有新schema、全库扫描或运行服故障注入。
输出work/logs/20261017/mall-claim-stage-timings.log；selected=1/passed=1/failed=0，编译0警告/0错误。

| 本地直接调用实际Archive执行器的阶段 | 实测 |
| --- | --- |
| 同一PG连接连续SELECT 1，5次 | 27.28–29.66ms/次 |
| Pending暂存列表查询 | 58.59ms |
| 有效MallClaimPrepared事务 | 655.64ms |
| 已提交同根重放查回执 | 108.37ms |
| 首次完整角色加载 | 951.97ms |
| 领取后完整角色加载 | 787.28ms |
| 后续两次完整加载 | 784.44、786.83ms |

其余typed-Execute样本224.35/189.89ms是错误token/版本拒绝，332.85ms为原组的明确回滚负例，
不能拿它们当正常领取耗时。此组直接调用Archive方法，没有真实Game/Map/Gateway传输和调度，
测试角色也不是实机角色，因此不能直接用该分段相减给线上请求剩余部分分配精确百分比。

## 已定位与未量到的边界

最大已测项为完整角色重载，随后是领取事务本身；数据库一次最小查询往返约27–30ms，
多个串行SQL及回执往返累积，已经能解释明显等待，尚无证据归因到某一条服务器执行慢SQL。

代码每次StrictInventoryAsync先ExecuteStrictStorageAsync，再ReadAsync完整角色；
后者经过RemoteCharacterAssetPersistence.ExactCold的Resolve→Execute冷读取，
ColdLoaded启动冷根确认，ConfirmLoadedRole还同步Resolve/Confirm严格业务根，之后才生成库存差量并交Map。
因此每件不是只有一条订单/库存事务，而是包含重复全角色加载与多段回执处理。
这是真实已确认路径，不等于这些额外步骤都可以删除。

当前生产分段perf_diag未开启，没有owner等待、Flush、远程回执、Map队列和物理socket发送各段的独立样本；
不能把线上约2.3秒剩余部分全部说成网络、调度或Map延迟，也不能断言发包耗时为零。

优化应先保持严格事务、准确owner/版本、防重和Committed后安装契约，减少重复完整角色加载及串行数据库往返。
可研究严格事务返回经验证的固定资产结果/持久水位后安装Game基线，以及合并查询与回执处理；
不能直接用旧内存覆盖或先发成功再落库。本批仅定位，没有实施上述策略或声明优化后的耗时。

诊断时Game/Map另有未决状态；GameZoneEntry根e12501765eb648c3a06eaf272a0672eb在
ArchiveBusinessJournal.TryGet因既有业务scope未决而被保留。它不是上述四次成功领取的失败证据，
本批没有删除旧根、解除归属保护或重启进程。
