# 公共 Hosting 配置、健康与真实停服生命周期

日期：2026-10-14。范围：现行[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)的 **S1b 宿主基础**；不是 S2 Gateway 业务迁移交付。集成入口和必要编译由[本批总记录](five-service-host-lifecycle-foundation-20261014.md)维护。本模块没有自行编译、测试、生成本机配置、启停服务、部署或访问数据库。

## 工程与现行边界

`src/server/Impact.Service.Hosting` 只依赖 `Impact.Service.Contracts` 和 `Impact.Service.Transport`；不引用旧 Compatibility、PG、SQLite、角色/场景运行对象或客户端连接。认证管理监听复用统一控制传输，不另做 HTTP、裸 shutdown 或未经认证的 admin 通路。Archive 原生 v2 wire、批次/hash、归属、水位和严格 Committed 成功点不因公共生命周期改变。

Gateway/Login/Game/Map 的默认 `UnmigratedServiceApplication` 只提供真实管理生命周期：健康 Degraded、`AdmitsNewWork=false`、业务能力为空。没有复制旧 LocalServer、启动业务 worker 或接纳登录/角色/场景玩法。管理监听、PID 和配置验证都不能证明五服务业务已运行。Archive 必须显式提供真实 `IServiceApplicationFactory`，不允许用默认空应用假报存档就绪；适配细节见[Archive 生命周期](five-service-archive-host-lifecycle-20261014.md)。

## 公共配置与入口

`ServiceHostRunner.RunAsync(expectedKind,args,factory?,cancellationToken)` 接受 `--config <path>` 和可选 `--validate-config`，拒绝重复/未知选项。配置检查仅解析和校验指定配置及本机 key，不拿租约、不创建监听、不调用应用、不安装 schema。Archive 的 `--service-config` 由其薄入口转换为共同参数，旧 native CLI 保留独立兼容路径。

`ServiceHostConfiguration.Load(path,expectedKind)` 严格拒绝未知 JSON 属性、错角色、空 deployment/operator ID、非 loopback 地址、非法端口和越界预算。配置必须位于 `work/runtime/services/<kind>/**.local.json`，key/native 配置必须位于忽略的 `work/runtime`；拒绝路径越界及祖先 reparse alias。共享 schema 不含 PG 连接字段；只有 Archive 可以且必须指定独立 `NativeArchiveConfigurationFile`。key 是本机 base64 32–128 字节，日志不输出配置或异常中的任意文本。

默认 startup/drain/quiesce 观察预算分别为 10s/30s/10s，范围分别 100ms–60s/100ms–120s/100ms–60s。控制连接默认 8，范围 1–64；帧默认 64KiB，范围 64KiB–1MiB，与传输实际最小值一致。模板/Manager/Task 集成由总记录维护，不在 Hosting 中构造 PG 配置或改变选库。

每次真实启动生成新 `ServiceInstanceIdentity(kind,deploymentId,instanceId)`；入口程序集的真实 SHA-256 作为 build 身份，记录实际 OS PID 及 `ProcessStartUtcTicks`，不能把 PID 复用当作原实例。部署租约路径由 kind/deployment 派生为 `work/runtime/services/.leases/<kind>/<deployment>.lock`，调用者不能指定第二个锁文件来重复启动同部署。Archive 还保留其旧 native 入口租约，以排除兼容入口与现代入口同时占有原生端口和存档权威。

Runner 自己将 stdout/stderr 写到 `work/logs/<date>/services/<kind>/<instance>/`，无需外层 shell 或长期重定向管道。`ServiceProcessState` 含 PID、OS 创建时点、完整身份、入口 build、启动时刻、Lifecycle/SafelyStopped 和两份日志路径；它是本机观察，不是健康、业务归属或 Ready 证明。状态发布在单 owner publication gate 内重新读取最新阶段，使用唯一 `.pending` 文件原子替换，较早排队的观察不携带旧阶段覆盖较新的发布。

## 应用和控制的共同生命周期

`IServiceApplicationFactory.Create` 仅构造应用；监听、线程/worker、租约和数据库交互必须属于 `StartAsync`。应用提供纯内存 `ObserveHealth`、粘性的 `CloseAdmission`、实际 `DrainAsync` 与实际 `StopAsync`。这些回调/Task 仅在宿主内部使用，不放进消息契约或 Archive wire。

`ServiceLifecycleCoordinator` 在短 gate 内预留唯一 startup/drain/quiesce task 和管理根，应用 I/O 在 gate 外执行。管理监听建立后若早到 BeginDrain/本地信号：尚未开始的应用不再启动；已开始则等待预留的真实 startup task 收尾，再次关闭准入，防止出现“已 Drained 后才启动 worker/listener”。

BeginDrain 先停止新的业务准入，保留应用自己的 Resolve/Confirm、已接受输出、owner 退休和恢复通路。实际排空任务还包括迟完成的 startup；只取消有界观察等待，不取消/丢弃原任务。应用实际结果只有 `Completed=true` 且 `UnresolvedOperations=0` 才能转 Drained；超时/故障保留应用、任务、实例租约和管理通路，报告 RecoveryRequired。后续 Resolve/健康观察可以据原 Task 的真实迟完成恢复为 Drained，不能重做已接受业务、重算游戏结果或将等待取消解释成事务失败。

Quiesce 只沿原管理根、在真实 Drained 后调用一次实际 `StopAsync`。其观察超时同样保留原 Task；实际收口后可观察 Quiesced。认证管理的 Quiesced 终态响应真正写完，才触发 Runner 退出许可；随后还要等待控制传输自己的已接纳工作/响应和连接真正退休，才释放实例租约、日志和 key。Received/Queued、不成功的 wait 和静态对象保留均不能代替真实完成。

Runner 在应用启动后的异常路径继续保持 `Main` 等待实际生命周期，原控制/信号注册始终有效；不存在“把对象存进 static 后 return 让 OS 结束未决任务”的路径。若构造或控制启动失败且应用 `StartAsync` 从未被调用，明确没有应用业务被启动；已接受的早到 signal/drain 仍须真实完成，只在部分控制资源实际退休后允许非零返回。控制监听故障不等于应用已退出，须继续保留并由实际应用恢复/本地信号完成收口。应用已停但控制退休中段失败，也保持宿主和租约；若传输明确报告 `ResourcesRetired=true`，表示原接纳 dispatch/reply、连接与 key 已全部真实收口，只因历史 listener 故障令 Task 失败，则可以安全非零退出，仍不宣称正常成功。Task 故障本身不是该证明。

本地 Ctrl+C/SIGTERM/宿主 token 请求同一个实际 drain，不伪造网络管理 principal/root，也不生成阻挡后续管理的私有 operation ID。首次认证 Begin 可以将原请求身份绑定到该同一 drain，继续 Resolve/Quiesce；之后保持原 ID/request/hash/target。存在管理根时，正常控制通路仍等待终态响应真正写完；控制监听已经失效时，可信本地信号可请求实际收口，资源释放仍以真实控制退休为前提。重复信号只观察既有 phase，不重做业务，也不强杀进程。

健康由应用纯内存快照与共同阶段组成：Starting/Draining/RecoveryRequired 不接纳新业务；Quiesced/Stopped 清空业务能力。原应用迟完成只恢复应用阶段，不能清除独立的控制/宿主故障。公共生命周期不接管业务 SQL、固定批次和跨 Game/Map Finalize；这些仍按既有 Committed/原子性/防重和最终 HP 共同契约处理，S3–S5 后续迁入时才有相应业务能力。

## 静态检查与待集中测试

本模块做了新文件范围的源码审查、接口与依赖核对、`git diff --check`；生产编译结果由总记录汇总。没有运行功能/协议/并发/故障/退出恢复测试，不把接口声明或必要编译当作运行验收。配置检查命令的实现未在本轮实际执行。

待集中测试：

1. 错角色/deployment/operator、未知字段、大小/预算、key、路径大小写别名/reparse、重复部署租约；Archive 新旧入口同时启动必须互斥。
2. 管理监听刚建立就 Drain/信号；startup 失败或超过预算后实际迟完成，不能在 Drained 后启动应用。
3. drain/quiesce 超时、迟完成、断管理连接、管理进程重启/原根恢复、早 Quiesce、真实终态响应丢失/输出未完成；保留原任务而非重放业务。
4. 本地信号先到且超时，认证管理随后接续；已接受管理根后信号、control listener 故障、control stop 超时/中段失败，不能提前释放 lease 或结束 Main。
5. 多个健康/Resolve 与阶段转换同时发布状态，较旧观察不回退元数据；PID 回收、真实退出与 Manager instance/build/OS 创建时点核对。
6. Archive 未决 PG 根及 output prefix 的真实恢复和最后停服；Game/Map 最终 HP、watermark 与跨域 Finalize 在业务迁入后集中验证。本批 management-only 四宿主不证明这些业务已经实现。
