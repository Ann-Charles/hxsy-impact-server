# 幻想神域：源神启动工作区

研究与实现 Aura Kingdom Impact `18.0.1.58` 兼容服务端，使用 C# / .NET 8；业务与商城状态使用 PostgreSQL，当前客户端静态资料使用只读 SQLite。C表不是准确的当前S端定义；服务端业务映射及候选实现不以找到客户端裁定消费者为前置，证据分层见[参考约定](docs/project/server-reference-policy.md#客户端c表与服务端业务的证据边界)。

当前架构以 [Gateway / Login / Game / Map / Archive 五服务方案](docs/project/multi-service-deployment-plan-20261014.md) 为准，架构参考对象为 [AzerothCore](docs/history/research/azerothcore/azerothcore-architecture-study-20261014.md)。五宿主已有源码和发布记录；源码、集中测试、运行更新与实机验收各自有边界，见模块状态。Impact 协议、字段、ID 和数值使用当前客户端证据；已读清的 V15 业务流程可作候选参考。

## 阅读入口

| 层级 | 查阅内容 | 入口 |
| --- | --- | --- |
| 现行约定 | 当前架构、职责、复用、持久化和开发流程 | [文档导航](docs/README.md) · [工作区约定](AGENTS.md) · [文档维护规则](docs/project/documentation-maintenance.md) |
| 在用模块正文 | 当前业务职责、公共链和支持边界 | [模块说明](docs/modules/README.md) |
| 模块最新状态 | 各业务模块的支持范围、最新记录与待验证边界 | [模块状态](docs/project/status.md) |
| 历史记录 | 旧方案、部署、分批统计、失败及验证证据 | [历史目录](docs/history/README.md) · [完整资料索引](docs/catalog.md) |

文件与产物存放见[目录规划](docs/project/layout.md)；人员按业务职责分工，见[模块分工](docs/project/module-ownership.md)。README 只维护范围、操作和入口，模块进展更新状态页，PID、DLL哈希及部署过程留在对应批次记录。

## 常用操作

前置工具与锁定依赖以项目配置和 `uv.lock` 为准；服务端使用 .NET 8，本地登录器为 WinForms，Windows x64 SDK桥接使用 C DLL。常用任务维护在 `Taskfile.yml`，可用 `uv run --frozen task --list` 查询。

```powershell
uv run --frozen task setup
uv run --frozen task doctor
uv run --frozen task --list
uv run --frozen task launcher:run
uv run --frozen task server:status
uv run --frozen task server:start
uv run --frozen task server:stop
uv run --frozen task gm:start
uv run --frozen task gm -- help
```

也可使用 `.\task.ps1 <任务名>`。五服务部署由Gateway统一提供账号6545、登录6546、World6547、Zone6548；已选择五服务后，`server:*`公共脚本入口转入同一管理器。登录器直接连接已运行的账号入口，不负责服务启停。独立服务管理使用`services:*`，首次配置应用执行`services:config:applications`，更新build pin时先停服并加`-- -RefreshBuildPins`。GM工作台为[127.0.0.1:6580](http://127.0.0.1:6580)，[RMI查看页](http://127.0.0.1:6580/rmi.html)、[商城管理](http://127.0.0.1:6580/#mall)与[资源/动作](http://127.0.0.1:6580/#resources)由该入口提供。这些地址是访问约定，实际监听与版本需执行状态查询确认；部署与实机边界见[模块状态](docs/project/status.md)。

游戏聊天框输入 `/gm help` 查看命令，例如 `/gm hp 100`、`/gm heal`、`/gm god on` 和 `/gm god off`。完整用法见[GM工作台与聊天命令](docs/modules/gm.md)；账号和登录器分别见[本地账号](docs/modules/accounts.md)、[本地登录器](docs/modules/launcher.md)。

开发期普通改动只做必要增量编译和修改文件的轻量检查，功能、并发与实机事项记录后集中验证。部署不自动触发回归；更新按“增量编译 → 停服 → 复制完整构建及依赖 → 启动 → 确认端口和健康状态”，复用有效验证，只应用本次确需且尚未执行的结构升级。细则见[开发与部署约定](docs/project/server-reference-policy.md)。

## 静态资料与 IDA

当前规范资料库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。优先使用只读 `ClientDataCatalog` / `ClientResourceCatalog` 及业务资料接口，先核对字段字典、来源和样本哈希，再按原始 `client_id` / `client_key` 查询；库内自增 `id` 不作为客户端ID。已确认字段使用语义列名，缺口保留诊断，见[资料库约定](docs/project/client-reference-database.md)及[字段查询](docs/project/client-data-query-schema.md)。

| 样本 | MCP端点 | 端口选择 |
| --- | --- | --- |
| Impact客户端 | `http://192.168.1.9:13336/mcp` | 默认13336 |
| V15 ZoneServer | `http://192.168.1.9:13338/mcp` | 显式13338 |
| V15 MissionServer | `http://192.168.1.9:13339/mcp` | 显式13339 |

每次开始分析前执行预检，核对实际端点、模块和完整输入SHA-256；显式覆盖主机时，检查与读取使用相同参数。地址、等待配置和故障处理分别见[IDA端点](docs/project/ida-mcp-endpoints.md)、[IDA等待说明](docs/project/ida-mcp-timeouts.md)。

```powershell
uv run --frozen task ida:check
uv run --frozen task ida:check -- --port 13338
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --port 13338
uv run --frozen task ida:check -- --host 192.168.1.9 --port 13339
```

端口或握手失败时通知用户并停止依赖IDA的操作，不绕过MCP，不移动、覆盖或关闭正在打开的数据库。样本、运行副本、抓包、日志、凭据和本机配置留在忽略的 `work/` 对应目录。
