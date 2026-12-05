# GM服务端编译、部署与重启界面

2026-10-12用户要求为GM增加服务端管理界面。本批完成源码、必要增量编译与所改文件轻量检查；未更新运行GM/游戏服，功能待集中测试。

## 已实现

GM新增 `#server` 服务端管理页，沿用现有侧栏与面板。运行区显示受管理PID、四个监听端口、健康状态、运行/构建摘要，折叠显示构建目录和运行日志路径。
三个入口分别是：

| 操作 | 共用脚本模式 | 行为 |
| --- | --- | --- |
| 编译服务端 | `build` | 只对服务端项目做一次增量build；还原缓存缺失才locked restore；不停止游戏服 |
| 部署已有构建 | `deploy` | 核对已有完整构建，停服、复制全部文件及依赖、启动、核对6545–6548归属与health；不再次编译 |
| 重启当前副本 | `restart-current` | 复用运行指针指向的当前版本，不编译；同一复制/启动/健康确认链路 |

既有 `start`、`restart`（编译后重启）、`stop`、文本status及 `-UseBuildDirectory` 接口保留，新增 `status -AsJson` 给GM读取。
Task登记 `server:compile`、`server:deploy`、`server:restart-current`，均复用 `scripts/dev/local_server.ps1`。
操作不启动测试项目/全量检查、备份、数据库探针或显式迁移，不修改PG目标选择，不控制GM/登录器/客户端/IDA。

构建完整性按deps清单检查托管、RID运行依赖和本地化资源。部署复制完整目录，逐文件核对复制哈希。
停止前重新核对进程命令行与创建时间；未归属进程或占用端口拒绝接管，不扫杀dotnet进程。
CLI和网页通过同一工作区具名Mutex避免并发执行服务端操作。

## 后台任务与停止链路

`ServerManagementService`只接受固定build/deploy/restart及Guid操作编号，`ProcessStartInfo.ArgumentList`传参；HTTP不接受命令、路径或脚本文本。
POST沿用GM已有loopback、Host、Origin、`X-GM-Action: local`限制。
任务由 `server_management_job.ps1` 独立执行，页面断开不会取消部署；日志及开始/完成/失败状态保存到 `work/logs/server-management/`，当前指针放 `work/runtime/server-operation.local.json`。
GM重开后读取指针、worker PID/创建时间与任务文件。相同编号重投返回已有任务，不再次执行；不同任务在上一任务执行中拒绝。
页面显示阶段与日志末尾约24KB，离开页面停止轮询；提交结果不明时保留原编号用于重新确认，不自动生成新编号重试。
运行状态读取子进程超时仅结束该只读子进程，不取消真实操作。健康等待失败保留实际进程状态和日志，不自动反复重启。

当前服务端新增 `LocalServerShutdownSignal`，Windows具名事件按运行PID隔离，信号只触发现有shutdown CancellationTokenSource。
管理脚本等待正常退出，复用既有连接释放、位置保存、资产/HP与后台工作排空链路；120秒未退出则终止此次部署推进，不强制结束新副本。
此前已经运行的旧DLL没有信号时，首次更新保留原有受管理进程停止方式并明确写入日志；新DLL启动后使用正常停止信号。
这是对现有停服缺口的必要接线，没有修改奖励、PG事务、防重或资产恢复机制。

## 检查与待集中测试

已执行GM项目必要增量编译（引用服务端）：0警告、0错误。
JavaScript模块语法、PowerShell脚本AST、所改C#空白格式、diff轻量检查通过；修改的2个服务端文件server:reuse:check通过（该入口不接受GM工具源文件）。
Windows PowerShell任务脚本保存UTF-8 BOM，保留中文状态/错误内容。
日志入口：`work/logs/20261012/gm-server-management/`。
静态模板布局通过独立16680预览核对并保存 `layout-preview.jpg`，预览不加载GM后台/数据库、不执行服务端操作；不是功能测试结果。
未编译测试项目、未执行业务模块回归/并发/故障注入、未备份或写入业务数据库、未部署或重启运行进程。

待集中测试场景：

- 编译成功/失败仅影响构建，原运行进程持续工作；还原缺失与依赖缺失有定位日志。
- 部署复用刚完成构建，依赖完整、四端口同PID且health就绪；启动失败/超时显示真实结果而不是成功。
- 当前副本重启保持版本摘要，新PID和完整副本可被原管理脚本识别。
- 两个页面、网页与CLI同时提交；同编号响应丢失重投不重复执行，不同编号互斥。
- 页面刷新/离开、GM进程重开、worker退出/中断后的状态与日志恢复，提交未确认的原编号恢复。
- Host/Origin/请求头、未知操作及额外字段拒绝，日志文本按textContent呈现。
- 新停止信号触发连接关闭与后台排空，正常位置/资产保存；停止超时不强杀；旧DLL兼容边界。
- 窄屏布局、键盘操作、日志跟随及状态变化，操作完成后的构建/运行状态刷新。

本批不涉及客户端协议/静态字段确认或IDA研究，不新增样本VA/RVA与算法结论。

## 2026-10-13执行策略故障修复

用户截图显示管理页读取失败：Windows PowerShell以当前策略拒绝执行未签名 `local_server.ps1`。
固定子进程入口此前未指定执行策略；已在 `ServerManagementService.Shell` 增加
`-ExecutionPolicy Bypass`，覆盖状态读取及任务worker，并为worker内部调用共用脚本补上同一参数。
范围仅为执行固定工作区脚本的子进程，未调用Set-ExecutionPolicy、修改系统/用户配置或开放任意命令执行。
页面读取失败明确显示“状态读取失败／构建状态未确认”，不继续显示“正在读取”。

必要GM增量编译0警告/0错误，未重复restore、未编译测试项目；所改C#空白、脚本AST及diff检查通过。
临时16681 GM只做GET状态最小复现，返回游戏服PID33724、ready=true、6545–6548均监听及完整构建可用，随后停止。
执行策略前后数值相同：MachinePolicy/UserPolicy/Process为Undefined，CurrentUser=RemoteSigned，LocalMachine=AllSigned。
这不是编译/部署/重启任务的全流程验收，相关集中待测场景仍保留。

用户随后明确授权“只更新并重启GM”。复用本批完整GM构建及依赖，旧GM PID11432更新为PID4116；
构建/运行GM DLL哈希相同，6580状态查询返回HTTP200，浏览器显示“服务已就绪”、四个监听端口及可用按钮。
游戏服运行指针、PID33724和DLL保持原值，未执行服务端管理POST、数据库写入/备份或全量检查。
运行身份、GET结果、编译及恢复截图保存在 `work/logs/20261013/gm-execution-policy/`：
`deployment.json`、`status-minimal.json`、`status-live.json`、`build.log`、`page-recovered.jpg`。
