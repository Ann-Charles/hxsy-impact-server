# 玩家战斗状态公共通知运行更新

2026-10-18，按当前常规服务端更新默认授权执行。[实现与原生证据](../implementation/combat/player-combat-state-notification-20261018.md)。

最初只读核对观察到共享环境另一轮启动失败/恢复，保留原日志，不并发覆盖。其后五服务全部Ready、没有管理命令在途，确认运行Core/Protocol尚不含本次编译后进行本批更新。

按必要生产增量编译→共同正常排空→完整构建及依赖复制→启动执行。最后审阅发现友方/自体准备仍须保留原退出占用门，作该源改动后完成一次必要增量构建及最终更新。没有编译或运行测试项目，没有新建/清理测试账号，没有数据迁移或临时PG探针。

第一轮down由管理器归档此前已退出Map实例a5dd5c07的crash-drain，原`safelyStopped=false`保留，不改写为正常保存。本批停止的当前五实例均正常stopped=true/forced=false，没有强杀、清owner或伪造回执。最终日志在 `work/tmp/combat-state-final-{build,down,pins,deploy,up}-20261018.log`；前一轮日志亦保留。

最终认证健康、完整构建逐文件核对及端口证据在 `work/tmp/combat-state-final-runtime-20261018.json`、`combat-state-final-proof-20261018.json`。新增通知的实机画面、全部攻击来源及状态竞争待集中测试；部署/编译通过不代表图形玩法验收。

最终五服务全部认证Ready，host hash与构建一致；Archive/Login/Game/Map/Gateway分别54/15/58/52/17文件，共196文件逐项匹配，9个约定监听端口属于本批对应进程。未决均0；Archive采样时Pending1，不冒称所有队列空。Game启动阶段有一次GameConfigurationRead未就绪拒绝，原stderr保留，其余宿主stderr为空；后续认证Ready与依赖已完成。没有因为该历史启动拒绝重做业务或再跑测试。
