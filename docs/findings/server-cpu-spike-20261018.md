# CPU峰值与dotnet持续下载的定向观测

2026-10-18，用户报告整机CPU偶发100%。峰值发生时没有进程样本，当前不能确认来源。没有开展压力测试或全项目性能审计；只在既有新手旅程及服务恢复中取OS进程累计CPU时间，并定向读相关调度/失败日志。

## 当前实际样本

按12逻辑处理器归一化，以下为五个服务进程之和，不含PG、GM、编译器、模拟器、浏览器等其它进程。原始样本包含实际间隔、角色/PID和当时前8个占用进程，位于`work/logs/20261018/quest-holy-city-completion/`。

| 窗口 | 样本 | 五服务平均 | 最高 | 原件 |
| --- | --- | --- | --- | --- |
| 第五批启动/归属恢复 | 8个约2秒 | 7.24% | 13.11% | fleet-cpu-recovery5.json |
| 正常释放后空闲 | 8个约2秒 | 2.62% | 3.63% | fleet-cpu-idle5.json |
| 第19轮3251正常普攻/回击 | 12个约2秒 | 3.40% | 5.91% | fleet-cpu-journey5.json |

另一次五服务全部停止时整机约7%。这些短样本未复现100%，不能排除未捕获尖峰，也不能证明先前峰值必为编译。构建脚本已将默认编译工作线程限制为2，并在结束后恢复进程环境；这降低编译瞬时并发，不是硬CPU配额，不限制运行服务。

## 有限源码与原故障核对

场景Tick单worker按时推进、不重叠；异常退出与事件根Faulted均不继续无等待执行该根。未知RPC恢复包含250ms等待，预约冲突包含10ms等待；不能把有等待的重试称为无间歇死循环。原第四批Map stderr只有一次ordinary时点异常及15行栈，未见该异常持续打印。

仍有两项独立改进点，尚未修改或验证，不能作为此次100%原因：

- `MapRuntime.GameBusiness.cs`恢复任务异常后，原到期条件仍在，下个maintenance tick可再次启动并记录，缺独立失败退避。本次原故障日志未命中这一错误路径。
- `ConfigurationSnapshot.cs`以2秒周期重读配置，拒绝日志无合并；旧Map stdout的211次同配置拒绝符合这个周期，属于有间隔重试。管理配置可进一步改成显式发布/重载，当前未借此扩大新手旅程的运行改动。

本记录只区分实际样本、有限源码风险与未捕获峰值；完整任务发布与归属恢复见[运行记录](../history/deployments/quest-holy-city-completion-20261018.md#第五批电影回报609后段和战斗时点更新)。

## dotnet高下载的实际连接与字节数

用户随后提供dotnet.exe下载2.8MB/s和696.2KB/s截图，截图没有PID，不能直接将其中每一行绑定某个宿主。即时进程/TCP检查未见本项目编译器或外部HTTP下载；业务外连为远程PG `81.70.30.100:5433`，服务间为127.0.0.1。仅连接清单不用于推断带宽。

随后利用Windows逐TCP数据字节计数取12秒差值，原件`work/logs/20261018/quest-holy-city-completion/tcp-estats5.json`，当时第20轮已正常Closed、driver已退出：

| 接收进程 | 数据来源 | 实测平均接收 |
| --- | --- | --- |
| Archive PID36732 | 远程PG5433，local51646 | 1,147,382 B/s |
| Game PID29648 | 本机Archive6591 | 1,466,415 B/s |
| Archive其它两个PG连接 | 远程PG5433 | 各约1,212 B/s |
| Map PID42876 | 本机Game6626 | 约2,894 B/s |

窄查改前源码发现Game商城`startPolling:true`每2秒执行ReadPublished；远端分支先下载完整MallCatalogRead再比revision。Archive处理该请求又新建商城store，构造时以previous=null强制读取所有mall_products商品JSON、限购和分类树，再传给Game。该路径与上面两段大流量吻合，当前角色已离线仍持续发生；截图单秒峰值不能用12秒均值精确还原。本批正修改为host缓存读取、真实修改提交后显式发布/重载，禁止周期整表发现；源码、最小复现和部署后对比分别记录，未更新前不宣称流量已消除。

计数方法依照Microsoft的[GetPerTcpConnectionEStats](https://learn.microsoft.com/en-us/windows/win32/api/iphlpapi/nf-iphlpapi-getpertcpconnectionestats)及[数据计数字段](https://learn.microsoft.com/en-us/windows/win32/api/tcpestats/ns-tcpestats-tcp_estats_data_rod_v0)，只取连接数据字节差值，不抓取SQL内容或凭据。启用的计数随真实连接退休，不清零其它观察者的计数。

第六批更新后同口径12秒tcp-estats6.json：现存两条远程PG连接收发均0，Game所有观察连接合计接收240.55B/s、Archive80.24B/s，剩余为控制观察等小流量，持续MB级商城传输已消除。五服务再次authenticated/Ready且未决0。该空闲结果验证周期大读已消失；未捕获的100% CPU峰值仍不能直接归因，真实目录写入及故障发布待集中验证。用户要求本批结束后暂停，没有为此继续角色或制造负载。

修后8个约2秒空闲CPU样本为五服务合计平均0.02%、最高0.06%，原件fleet-cpu-idle6.json；与修前空闲2.62%是不同实时时段的同口径进程采样，不是负载基准或原100%峰值的归因证明。未做并发/性能压测。

用户恢复正常协议旅程后，旧批次第21轮战斗/第22轮登录窗口12个约2秒样本合计平均1.50%、最高5.44%（fleet-cpu-resume7.json）；第七批冷启动/入场窗口平均5.03%、最高12.15%（fleet-cpu-journey7.json）。第八批修复真实客户端自动区域请求断线并更新后，原号正常放弃重接3258、实际55720战斗期间再取12个约2秒样本，五服务合计平均0.74%、最高1.42%（fleet-cpu-fight8.json）。均为12逻辑处理器归一化的所列服务进程窗口，不能当整机CPU、并发压测、稳定性能基线或未捕获历史100%峰值的原因。只做有限OS计数观察，没有新增业务PG轮询、持续监控或制造负载；必要构建持续串行限2核。
