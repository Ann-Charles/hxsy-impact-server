# 五服务运行与公共接线


## 职责与实现入口

| 层 | 当前源码与职责 |
| --- | --- |
| Hosts | GatewayHost/LoginHost/GameHost/MapHost/PersistenceHost五薄宿主；Archive执行仍在PersistenceHost |
| Gateway/Login | Services/Impact.Gateway持外部连接/路由，Impact.Login持认证/票据，账号存储经Archive |
| Game/Runtime | Impact.Game持角色/资产业务；Impact.Game.Runtime提供冻结来源值、依赖域、公平FIFO |
| Map | Impact.Map持Tick/AI/战斗/AOI/场景事件，唯一Zone场景输出 |
| Shared | Service.Contracts/Transport/Hosting、Client.Protocol、World.Operations与Gameplay.Core复用公共规则 |

现代Game不创建或推进场景，旧SceneCompatibility仅供Compatibility薄宿主使用。Core仍有PG兼容原语，物理存储纯化与所有旧入口退出没有因工程搬迁自动完成。禁止故障回旧Zone handler、本地PG或复制LocalServer。

## 原生与资产业务路线

Gateway接收准确连接/代次和序号，经Login认证、Game角色授权与共同入场建立Map lease，Zone后续实时输入直达Map。Map识别Game-owned资产业务后携可信来源转交Game；Game完成纯内存提案，涉及场景时走公共共同操作。纯Game变化也须使用实际参与者完成/来源关闭，不能假造Map确认。

明确入场失败经[公共收尾](../history/implementation/services/entry-failure-public-cleanup-20261017.md)返回准确负回执：Game准备拒绝需准确释放存档归属，Map预约拒绝需实际Map无actor证明与旧epoch fence，共同Abort沿原参与者证明。Gateway终止前台失败/超时Zone连接但保留原后台操作，不能以客户端断开完成未知业务。此批内部预约结果合同需Game/Map/Gateway同批更新；源码/最小复现完成，尚未发布。

入场安装完整基线，日常传facet增量；保存水位、资产revision、Map投影revision分别维护。RPC载荷冻结后记录hash，排队不保留可变对象引用；有界预处理与真实业务接纳顺序分开。输出完成前缀、实际observer退休、恢复/到期发布共用公共出口。

## 容量、发布与已知问题

Map按场景推进，角色入口与整图维护分开。事件在生产前预约credit，完成/退休使用紧凑来源及固定前缀，不能用扩队列代替正确来源释放。Archive池满/行锁等待只影响真实相关工作；普通玩法不为保存等待占住无关战斗worker。

五服务已有实际发布及集中协议/资产/退休记录。百人混合战斗测试仍观察到无关角色延迟扩大，Map计算/分配压力未解决；不能由连购优化或Ready宣告战斗流畅。加载/异常会话退休和星天球准备拒绝属于后续修复构建，旧压力结果不能自动覆盖新DLL；后续真实客户端与集中故障范围见状态页。

管理只使用`services:*`公共入口，旧`server:*`在五服务选择后转入同一管理器。普通更新复用准确完整构建和有效验证；按开发态授权，重启/部署默认通过dev-stop直接停止准确原进程、记录异常退出后重启，不要求业务排空。显式选择正常排空时保留控制通路并由Archive最后退出；`services:stop/down`保持此路径。直接停止不会清理持久根或伪造保存，旧角色租约到期与准确恢复仍有等待边界，见[开发直接重启](../history/implementation/tools/development-direct-restart-20261018.md)。本说明不指示立即执行一次部署。

部分启动同样保留真实完成边界：主机独立取消尚未结束的启动等待，仍等待原Start任务结束后排空；Game/Map启动依赖使用启动token，已运行业务与后续配置Reload继续使用业务lifetime。已结束启动的token不会因正常Active排空而取消。该公共修复的源码、原超时与最小复现边界见[部分启动取消记录](../history/implementation/services/partial-startup-cancellation-20261018.md)，部署及实际运行状态另计。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [five-service-map-business-migration-20261014](../history/implementation/services/five-service-map-business-migration-20261014.md)
- [five-service-game-zone-business-20261015](../history/implementation/services/five-service-game-zone-business-20261015.md)
- [five-service-game-map-baseline-delta-20261015](../history/implementation/services/five-service-game-map-baseline-delta-20261015.md)
- [five-service-mixed-combat-concentrated-test-20261015](../history/validation/five-service-mixed-combat-concentrated-test-20261015.md)
- [five-service-real-client-loading-repair-20261015](../history/implementation/services/five-service-real-client-loading-repair-20261015.md)
- [starball-cast-disconnect-20261016](../history/implementation/combat/starball-cast-disconnect-20261016.md)
