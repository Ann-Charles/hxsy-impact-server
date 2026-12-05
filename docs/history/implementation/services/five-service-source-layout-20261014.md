# 五服务源码目录与编译归属整理

阶段说明：本页保留S2/当次搬移证据；后续Game已移出旧Compatibility库，当前工程和结构以[Game S4记录](five-service-game-business-migration-20261014.md)及[layout](../../snapshots/20261016/project/layout.md)为准。

2026-10-14。本次是实际文件搬移和活动工程路径适配；职责目标以[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准。业务算法、namespace、程序集名、线格式及已有PG算法未随目录整理改变。Gateway、Login及Game迁移适配的后续业务改动由各自记录说明，本页不将目录存在写成业务或容量验收。

## 实际目录

| 新目录 | 工程 / 归属 |
| --- | --- |
| `src/server/Shared/` | `Impact.Service.Contracts`、`Impact.Persistence.Contracts`、`Impact.Service.Transport`、`Impact.Service.Hosting`、`Impact.Client.Protocol` |
| `src/server/Hosts/` | `Impact.GatewayHost`、`Impact.LoginHost`、`Impact.GameHost`、`Impact.MapHost`、`Impact.PersistenceHost` |
| `src/server/Compatibility/Impact.Server/` | 旧组合宿主的`Program.cs`、工程和锁定依赖文件；仅编译Program |
| `src/server/Compatibility/Impact.Server.Compatibility/` | 原Domain、Hosting、Persistence、Protocol、Runtime和SQL资源的真实存放位置；类库默认编译本地源码 |
| `src/server/Services/` | 按业务职责迁入的服务实现库；本次Gateway/Login及明确过渡Game backend由其负责人实现和登记，不以空宿主代表迁入完成 |

旧业务库不再通过`Compile Include="../Impact.Server/**/*.cs"`引用另一工程下的源码。12个PG SQL资源仍使用`Impact.Server.Persistence.Postgres.Schema.%(Filename)%(Extension)`逻辑名；纯客户端协议仍保留`Impact.Server.Protocol`namespace。原旧Server的friend属性文件搬为`Compatibility/Impact.Server.Compatibility/Properties/LegacyAssemblyInfo.cs`，保留已有同目录`AssemblyInfo.cs`，避免覆盖原组合宿主friend授权。

逐个Move前核对绝对源/目标都位于`F:/AI/hxsy/src/server/`内，拒绝已存在目标、路径祖先及子树中的reparse，采用PowerShell `Move-Item -LiteralPath`。18组移动即时核对搬前/搬后SHA-256全部一致；最初12个工程含751文件，二阶段旧业务实际搬入库的646文件不是新增或复制第二份实现。后续职责迁入若继续移动某个DTO或类，以其本轮记录为准。

## 活动路径替换清单

| 旧路径前缀 / 位置 | 新位置 / 调整 |
| --- | --- |
| `src/server/Impact.{Service.Contracts,Persistence.Contracts,Service.Transport,Service.Hosting,Client.Protocol}` | `src/server/Shared/`下同名工程 |
| `src/server/Impact.{GatewayHost,LoginHost,GameHost,MapHost,PersistenceHost}` | `src/server/Hosts/`下同名工程 |
| `src/server/Impact.Server.Compatibility` | `src/server/Compatibility/Impact.Server.Compatibility` |
| `src/server/Impact.Server/{Domain,Hosting,Persistence,Protocol,Runtime}` | `src/server/Compatibility/Impact.Server.Compatibility/`下对应目录 |
| `src/server/Impact.Server/Program.cs`及宿主工程路径 | `src/server/Compatibility/Impact.Server/` |
| 所有既有csproj ProjectReference | 按新物理位置更新相对引用；同名程序集和锁定依赖名不变 |
| `Hxsy.sln`、`Hxsy.ServiceFoundation.slnf` | 项目路径更新；solution增加Shared/Hosts/Compatibility/Services节点，保留原项目GUID |
| `Taskfile.yml` | 指定源码检查文件、旧组合宿主run/restore/build的工程路径更新；任务执行频率与逻辑不变 |
| `scripts/dev/local_archive.ps1` | Archive构建工程路径改到Hosts；运行DLL/完整部署输出位置不变 |
| `scripts/dev/audit_rmi_migration.py` | 扫描Compatibility业务Protocol/Hosting和Shared纯协议目录，不丢RMI消费者 |
| `scripts/dev/check_service_dependencies.py` | 旧宿主仅Program、Compatibility本地默认编译及原SQL逻辑名检查；新Gateway/Login纯库不得引用Compatibility/DB，明确Game过渡backend单独检查 |
| `tests/test_server_reuse.py`、`tests/Impact.Server.Tests/Impact.Server.Tests.csproj` | 当前源码参数与过渡库引用路径更新；未执行测试 |
| `src/tools/Impact.{ClientData,Gm,PostgresSetup,Service.Manager}`工程 | 类库及Shared引用更新 |
| `src/tools/Impact.Service.Manager/ServiceManagerCommand.cs` | 单宿主构建目标从`src/server/<name>`改到`src/server/Hosts/<name>` |
| GM `RmiWorkbenchService`及两个活动RMI JSON | 当前源码查看路径更新；补正7处已提取纯codec的旧业务路径，未修改协议证据、地址或状态 |

`check_server_reuse.py`已使用`src/server`宽入口和实际Hosting目录分量，本次读取确认仍适配新目录，无需添加另一个检查实现。`local_server.ps1`与`build_service_foundation.ps1`通过生产filter定位工程，现有运行DLL路径仍归`work/build/<ProjectName>/`；未因源码分层改动运行配置、服务状态或已有产物。`docs/history/`和旧批次finding里的原源码路径保留为当时证据，不批量替换。

## 静态检查与待验证

路径收口时检查21个工程的27条ProjectReference、16个既有生产filter工程路径、196个唯一活动RMI源码链接及12个SQL资源，均存在且无路径问题；4个相关Python检查/测试入口通过AST解析。新增服务工程的最后solution/filter登记及必要生产编译由总负责人合并后统一执行，以上数字仅表示本次目录检查快照。

依赖检查在新业务工程登记前通过17个生产工程，无exe引用或循环。随后检查器按本轮迁入目标加入Gateway/Login/Game过渡backend边界；其最终结果需随新增工程收口记录，不能复用旧17工程结果宣称新业务集成通过。未build、未运行测试/服务、未访问DB/IDA/网络、未部署。

合并后的必要生产filter19个根构建通过，0警告、0错误；最终依赖检查20个生产工程通过，23个工程的39条ProjectReference、19个filter路径、196个活动源码链接及12个SQL资源全部存在。本批业务检查及其待验证边界见[首批迁入](five-service-gateway-login-business-migration-20261014.md)，此前17工程检查数字保留为整理阶段快照，不替代最终结果。

集中测试仍需核对RMI目录反射跨程序集、SQL资源实际加载、旧组合宿主与新服务的必要入口、GM源码预览及发布包完整性。全部目录/每文件hash、活动前缀替换、7处纯协议链接修复与静态检查结果保存在`work/tmp/five-service-source-layout-20261014/`，不是运行库备份或验收材料。
