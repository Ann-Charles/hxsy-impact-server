# 五服务S1b：Archive公共宿主生命周期

日期：2026-10-14。范围为五个独立宿主的公共配置、认证管理、健康及正常停服基础，**不是方案S2 Gateway业务迁移完成**。当前职责以[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准；公共宿主见[Hosting实现](five-service-hosting-lifecycle-20261014.md)，本页只记录Archive适配。

状态：已有Archive真实PG执行宿主接入公共生命周期源码；本模块只做源码/静态检查，生产构建由本轮统一执行。没有访问PG/SQLite、IDA、网络、运行服务、修改本机配置、部署或执行测试。不得将此记录当作最新schema、运行切换、百人容量或实机验收。

## 已有能力与本次复用

原`ArchiveComposition`构造现有PG目标/共池、规范资料、运营配置缓存、闭集业务执行器及公平dispatcher；不启动旧LocalServer、角色在线资产/HP或场景权威。固定批次、原Game/token/epoch、版本/连续前缀、同ID/hash防重、PG回执与Confirm裁剪沿[PG执行记录](archive-pg-execution-20261014.md)保留。

原v2 control/data端口、双向HMAC、Game deployment/build权限、完整载荷分块、schema/Catalog/policy核对、真实PG执行及输出能力继续由同一`ArchiveFoundationHost`提供。新管理端口和operator密钥独立，不更换原v2 wire DTO或把健康/停服管理变成数据库入口。

新增`ArchiveServiceApplicationFactory`只构造适配器，不在factory阶段打开PG、创建worker或监听端口。实际初始化在一次`StartAsync`中复用原composition与native host，不复制业务startup或建立第二份Archive状态。

## 启动入口、配置和实际身份

| 入口 | 实际行为 |
| --- | --- |
| `--service-config <Archive服务.local.json> [--validate-config]` | 转公共`ServiceHostRunner`，明确Archive角色；`NativeArchiveConfigurationFile`指向旧native忽略配置 |
| `--config <native.local.json>` | 保留原独立Archive v2启动；复用认证材料加载及改造后的正常排空，不创建五服务空壳 |
| `--config <native.local.json> --upgrade-schema` | 保留显式结构升级分支，只有此分支调用Install/InstallOperations |
| `--health <workspace>` | 保留原认证v2健康命令；本次不为健康新增SQL探针 |

公共配置、native配置必须指向同一workspace。管理端口不得与v2 control/data端口重合；native运行文件留在忽略的work/runtime，拒绝reparse别名。部署锁、native旧锁、配置和认证文件不能相互覆盖；operator与native服务认证不仅路径分开，还校验实际密钥材料不同，比较副本立即清零。

新模式的`ArchiveProcessIdentity`直接使用`ServiceHostContext.Identity.InstanceId/BuildHash/ProcessId/StartedUtc`，不再生成另一个native实例。因此管理健康和v2 Hello/receipt来源能对应同一个实际Archive进程；旧单独模式仍使用原Create。

公共derived deployment锁与native旧独占锁同时持有，防止新`--service-config`与旧`--config`重复占用。它们不是角色归属租约的替代；正常阶段保持到真实排空/停止，未知或超时不因调用方断线释放。

普通启动仍是RequireReady：核已应用schema和实际规范资料，不自动Install。部分startup失败时回收已创建的运营配置poller和PG对象；晚完成的startup仍受到sticky CloseAdmission，不能在管理已关闭准入后重新接收新业务。

## 健康的实际边界

管理健康只读取已安装dispatcher状态、实际listener/startup观察、队列数量/字节/年龄、未解析结果及生命周期阶段，不连接数据库、临时探针或重新扫描静态资料。

- 未完成实际PGcomposition与native监听时只能Alive/RecoveryRequired，不给Persistence能力或Ready。
- 成功安装后声明Archive自身Persistence/ReceiptResolution能力；实际queue over-budget、未知根及listener故障分别反映Degraded或RecoveryRequired。
- 正常运行的单角色cold未知只定向隔离其相关新请求；无关角色仍可准入，整体健康为Degraded，不能因A未知把全部Archive准入关闭。
- 整体BeginDrain后健康关闭正常新业务准入；任何未解析结果阻止正常Drained。Queue的UnresolvedOperations使用总数一次，Cold数量仅用于分类，不重复计数。
- 原v2 HealthResponse在整体drain关闭数据准入后不再宣称可用。Hello仍保留已安装executor的兼容能力，允许既有客户端重新连接进行控制恢复；新数据实际由dispatcher拒绝，原因明确标注drain。

健康是缓存/执行观测，不保证其后每次PG操作一定成功；当前没有数据库持续可用性探测或运行压力验收。

## 准入、排空与真正停止

1. **CloseAdmission / BeginDrain**：短metadata操作关闭新data业务；原v2 ResolveReceipt、ConfirmReceipt、严格操作Resolve/Confirm以及准确owner Resume/Renew/Release/Resolve继续可用。Acquire/new cold角色加载不能偷渡为恢复。
2. **DrainCommitted**：等待原已接纳PG请求及其completion入队完成，再通过共享outbox的FlushAcceptedPrefixAsync等实际已接纳输出前缀写完。该flush不关闭新输出，管理和native控制不被提前断开。
3. **Unknown**：原固定batch/严格operation/owner记录保持身份与结果未知。后来的实际Resolve等确定结果按接纳观察序号更新；晚到的旧Unknown不得覆盖更新的确定观察。观察和字节预算只在metadata门内变更，结果读取/序列化/hash不在共享gate执行。
4. **Final seal**：必须已无accepted completion及Unknown才允许seal；seal后没有新PG操作能穿过已完成drain。若此时实际输出前缀失败，恢复控制准入，data保持关闭，不靠断socket或改operation完成停服。
5. **Stop**：前缀确实完成后才停止native accept/read；先join两listener准入任务，再捕获/等待已有连接，避免晚接连接回调在slot已释放后仍运行。dispatcher最终关闭、worker及completion join复用同一final-drain Task；既有连接完成buffered路由、outbox正常排空。
6. **Quiesce结果**：公共管理的终端回复实际写完才允许公共宿主退出；native资源、PG对象与两层租约按真实停止收尾。没有新增强杀或“超时当保存完成”。

Archive适配器返回一次owned Drain/Stop Task；管理deadline只结束观察，不取消该Task、重新执行SQL或遗忘角色/receipt。超时进入RecoveryRequired并保留管理/native控制，原工作或原结果解析后同Task可以实际完成，再由原生命周期ID继续Resolve/Quiesce。

`IArchiveRequestDispatcher`的BeginDrain、DrainCommitted、TrySeal、ResumeRecovery和最终Drain全部是必实现接口；不提供默认0/true/CompletedTask来让遗漏实现者虚报安全排空。

旧Windows停服信号/Ctrl+C也先BeginDrain，未完成时只等待同一批工作与恢复结果，保留旧native锁；不会以强制进程终止补齐正常停服。极端外部强制退出仍属于异常恢复，不是本入口成功。

## Cold RPC仍缺的恢复合同

源码确认`ArchiveFixedAssetExecutor.Load`虽经ColdRead调用，却会建立/更新角色owner、epoch/lease并预留ID；ReserveIdentifiers也写分配计数。不能因为名字是Read就当作只读查询或据后续快照认定原调用结果。

本批不扩PG算法、DDL或新read协议：

- 对这两类已有副作用RPC，保留确切typed请求、目标角色、原producer/correlation及固定参数hash，纳入有界未知观察。
- 不保留任意SQL/callback，也不在日志或管理健康输出owner token等请求内容。
- 未解析cold结果不被同参数的后来成功RPC、普通只读查询或另一个owner响应清除；现有合同没有原attempt的持久结果身份，不能伪造Committed/NotStarted。
- 原Resolve/Confirm/owner控制和无关角色工作继续；整体正常停服仍被该Unknown阻止。进入停服阶段后保持RecoveryRequired，不能以丢掉观察集合宣布Drained。

后续需要按副作用类别建立统一cold recovery合同，证明原归属/ID分配是否完成，再提供真实定向解析。当前cold未知观察属于本进程保留，并未新增跨Archive异常重启的持久cold journal；该恢复缺口明确未验收。

## 修改范围与待集中测试

本模块修改PersistenceHost内部8个源码文件：Program、ArchiveHostOptions、ArchiveComposition、ArchiveFoundationHost、ArchiveConnection、IArchiveRequestDispatcher、ArchivePersistenceDispatcher及新增ArchiveServiceApplication。ArchiveProcessIdentity/Lease/ShutdownSignal经审计复用，未另建实例/租约实现。项目引用、公共Hosting/Transport及宿主脚本由本轮统一集成，不在本模块重复改写。

本模块完成所选文件冲突/空白/diff与调用链检查；共同production编译结果由[宿主总记录](five-service-host-lifecycle-foundation-20261014.md)补充，未在此宣称测试通过。

待集中测试：

- v2认证和双通道与新管理同时运行，准确instance/build、operator权限、不同密钥、端点冲突及两种入口互斥。
- 带已有保存/Strict未知时BeginDrain，健康不探PG；A慢库/未知仅隔离实际相关角色，B仍继续，控制预算及Resolve/Confirm不被大载荷饿死。
- 已接纳completion、fair writer前缀、丢回复/断连、实际写失败后恢复控制、seal与最后控制请求竞态、late accept与slot释放顺序。
- 管理deadline/断线不取消owned phase；原ID重复Begin/Resolve/Quiesce、终端回复丢失及真正写完后才退出。
- cold归属/ID分配未知的定向保护、准确请求留存与禁止无依据清除；统一cold recovery合同仍待实施。
- partial/late startup、schema或Catalog缺口、独立native listener故障、poller清理、正常最终保存后Archive最后停及异常重启恢复。
