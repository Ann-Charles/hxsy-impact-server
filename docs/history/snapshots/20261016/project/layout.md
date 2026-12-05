# 目录规划

部署职责和工程目标以[五服务方案](multi-service-deployment-plan-20261014.md)为准，参考对象为[AzerothCore](../../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本页维护目录及产物规则；现有源码和迁移边界由[模块状态](status.md)维护，旧选型从[历史目录](../../../README.md)追溯，不将拟定工程写成已交付工程。

本页只维护目录、产物和记录规则。功能支持范围见[当前状态](status.md)，
协议和研究按[文档导航](../docs-README.md)查阅；原有实现路径与阶段验证已保存在
[实现位置与目录说明归档](../../../records/project/layout-history-20261009.md)。

## 当前源码结构

```text
src/server/
├─ Shared/
│  ├─ Impact.Service.Contracts/    # 身份、完成值及角色/场景纯值
│  ├─ Impact.Persistence.Contracts/
│  ├─ Impact.Service.Transport/
│  ├─ Impact.Service.Hosting/
│  ├─ Impact.World.Operations/   # 有界共同提交、参与者与退休账本
│  ├─ Impact.Client.Protocol/      # 外部帧、RC4和纯codec
│  └─ Impact.Gameplay.Core/        # 共享算法、Catalog、业务codec与存储适配
│     ├─ Domain/                  # 可复用角色/场景算法，只有实际应用持权威
│     ├─ Scenes/                  # 场景构造/技能适配/发布器及typed跨域视图
│     ├─ Protocol/
│     └─ Persistence/             # Catalog/Store/Archive适配及待纯化PG原语
├─ Hosts/                         # 五个薄宿主入口；Archive现PG执行仍在其宿主
│  ├─ Impact.GatewayHost/
│  ├─ Impact.LoginHost/
│  ├─ Impact.GameHost/
│  ├─ Impact.MapHost/
│  └─ Impact.PersistenceHost/
├─ Services/
│  ├─ Impact.Gateway/              # 外部连接、路由和物理输出
│  ├─ Impact.Login/                # 认证/票据，账号存储远程Archive
│  ├─ Impact.Game.Runtime/         # 无DB的角色来源值、依赖域和公平FIFO
│  │  └─ Commands/
│  ├─ Impact.Map/                  # Tick/AI/战斗/AOI/掉落及真实场景预约
│  │  ├─ Runtime/
│  │  └─ Transport/
│  └─ Impact.Game/                 # 角色生命周期及资产业务唯一应用
│     ├─ Characters/              # 创建/列表/选人、业务服务与公共出口
│     │  └─ Business/             # Zone 纯业务规划；共同完成后由 Map 输出
│     ├─ Transport/               # 真实Gateway route明文入口
│     ├─ Composition/             # Game启动、唯一资产权威与角色接线
│     ├─ Scenes/                  # Game/Map固定资产提案、决定及退休适配
│     ├─ SceneCompatibility/      # 仅旧组合宿主的已有适配，现代Game不启用
│     └─ Legacy/                  # 仅旧薄宿主启用的本地HTTP/认证适配
└─ Compatibility/
   └─ Impact.Server/              # 只保留旧Program，反向复用Game
```

Game和Map已按职责迁入源码，旧Impact.Server.Compatibility及Impact.Game.Compatibility库已移除；partial与算法不复制第二份。命名空间与SQL资源逻辑名保留。Game原生业务规划与联动见[业务接线](../../../implementation/services/five-service-game-zone-business-20261015.md)及[跨图/事件统一入口](../../../implementation/services/five-service-cross-map-event-integration-20261015.md)。角色事件规划在`Characters/Business/GameSceneEventBusiness.cs`，跨图在`Scenes/GameMapBridge.Transfers.cs`，Map图调度在`Runtime/MapRuntime.GameSceneEvents.cs`，公共进度/预约与存档分别归Core的`Scenes/Contracts`、`Domain`和`Persistence`。当前共同协议、核心场景范围和待测边界见[Map迁入记录](../../../implementation/services/five-service-map-business-migration-20261014.md)，Game阶段见[原记录](../../../implementation/services/five-service-game-business-migration-20261014.md)。Core仍含PG兼容原语，不是纯值库；现代Game不构造或Tick场景，旧SceneCompatibility只供旧薄宿主使用。后续部署与待验边界见[容量及发布记录](../../../deployments/five-service-event-capacity-deployment-20261015.md)。新增业务分别进入实际Game/Map应用，公共规则归Core或更窄纯库。

## 可提交内容

| 路径 | 用途 |
| --- | --- |
| `README.md` / `AGENTS.md` | 项目入口与工作区约定 |
| `docs/README.md` / `docs/catalog.md` | 三层导航与按需完整资料索引，不追加部署流水 |
| `docs/project/` | 现行规则、决策、模块最新状态及专题入口；已有历史文档按历史目录索引 |
| `docs/findings/` | 按主题整理的可复核分析结论与适配记录 |
| `docs/protocols/` | 当前 Impact 消息格式、状态机、字段证据及 RMI 注解 |
| `src/server/` | C# / .NET 8 服务端、PG原生结构/迁移与SQLite兼容结构 |
| `src/server/Services/Impact.Game.Runtime/Commands/` | 角色命令值契约、有界公平调度及即时迁移授权，复用资产公共入口 |
| `src/server/Shared/Impact.Client.Protocol/Transport/` | 每连接唯一输入泵、RC4、有界帧FIFO和可靠单writer；接纳/实际送完分别表示 |
| `src/server/Shared/Impact.Persistence.Contracts/` | 原Archive纯值协议、固定hash/请求/回执与公共身份适配；认证、帧和Outbox归Service.Transport，不复制实现 |
| `src/server/Shared/Impact.Service.Contracts/` | 五服务纯身份、信封/预算/健康及共同完成值与校验，不依赖宿主/数据库/运行对象 |
| `src/server/Shared/Impact.Service.Transport/` | 复用原Archive的有界认证、帧/分块和公平输出；不包含PG执行 |
| `src/server/Shared/Impact.Service.Hosting/` | 五宿主共用严格配置、身份/进程租约、日志、健康、应用适配和正常排空；不含PG或游戏业务 |
| `src/server/Hosts/` | Gateway/Login/Game/Map/Archive五个薄宿主；业务状态由实际应用报告，源码迁入不代表已部署 |
| `src/server/Services/` | Gateway连接路由、Login认证票据、Game角色资产与Game.Runtime、Map实时场景；按职责迁入业务 |
| `src/server/Shared/Impact.Client.Protocol/` | 已提取的纯客户端协议、连接/RC4流水与codec；保留原namespace |
| `src/server/Shared/Impact.Gameplay.Core/` | 唯一共享算法、Catalog、业务codec与存储适配；暂存场景算法及PG兼容原语继续按S5/S6纯化 |
| `src/server/Services/Impact.Game/` | 角色生命周期、资产业务及共同决定/退休入口；现代运行不写场景，不引用Compatibility |
| `src/server/Services/Impact.Map/` | 唯一实时场景、原生Zone输入/输出、自然事件和真实预约；不引用Game应用或业务Store |
| `src/server/Shared/Impact.World.Operations/` | 无I/O的共同预约/决定/完成/退休账本，只依赖纯服务契约 |
| `src/server/Compatibility/Impact.Server/` | 旧组合宿主仅保留Program及工程，复用同一组合工厂，不重复编译业务 |
| `src/server/Hosts/Impact.PersistenceHost/` | 已有Archive PG执行/归属/回执及typed业务源码；最新schema、运行切换和五服务验收分别记录 |
| `src/launcher/` | WinForms 本地登录器与 Windows x64 C SDK 回调桥接库 |
| `src/tools/` | 可复用工具；Python 仅作项目辅助 |
| `src/tools/Impact.Service.Manager/` | 五宿主统一配置初始化/构建/完整发布/启动/认证状态/排空停服；无业务PG直连 |
| `src/tools/Impact.PostgresSetup/` | 显式创建PG数据库、迁移/核对业务与商城、停写后反向导出；不由游戏启动自动执行 |
| `scripts/ida/` | IDA MCP 插件和分析脚本 |
| `scripts/dev/` | 环境初始化、检查、抓包与维护脚本 |
| `tests/` | 代码测试和小型合成测试数据 |
| `config/` | 无凭据、无本机账号信息的配置模板 |
| `docs/history/architecture/` | 已退出现行约定的架构与迁库计划；统一由历史目录索引，不指导当前部署 |
| `docs/history/records/` | 入口/状态时间线及约定演进；保留原批次判断和证据，不继续追加当前状态 |

根目录只放入口、项目约定和工具配置。常用命令统一维护在 `Taskfile.yml`，
新增工具或目录时同步维护本页和相应任务；空目录用 `.gitkeep` 保留。

## 本地工作数据

整个 `work/` 被 Git 忽略，提交检查也拒绝其中的文件。

| 路径 | 用途与命名 |
| --- | --- |
| `work/samples/<version>_<sha256前12位>/` | 当前客户端不可变样本快照与本地清单 |
| `work/samples/aurakingdom-v15-server_<sha256前12位>/` | 授权 V15 参考包、来源与文件清单 |
| `work/database/<样本标识>/` | IDA 数据库和输入副本 |
| `work/captures/<YYYYMMDD>/<场景>/` | 原始抓包、崩溃转储和会话记录 |
| `work/exports/<样本标识>/` | 原始 MCP 输出、批量导出、审计结果与验证清单 |
| `work/logs/<YYYYMMDD>/` | 工具、定向验证和运行日志 |
| `work/cache/` | 可重新生成的缓存 |
| `work/tmp/` | 临时产物，确认后可清理 |
| `work/build/` | 构建产物 |
| `work/runtime/sqlite/` | 当前静态资料库、SQLite兼容夹具及切换前业务备份；含对应 WAL / SHM / journal |
| `work/runtime/client-local-<桥接库哈希前12位>/` | 独立运行副本、账号配置与客户端日志；资源以 junction 引用安装目录 |
| `work/runtime/*.local.*` | 服务、GM、商城及活动等本机状态 / 配置 |

本机配置可使用忽略的 `.env` 或 `*.local.*`，原始账号与凭据不提交；`config/` 只保留模板。
PG目标选择文件为`work/runtime/business-database.local.json`，远端Archive入口配置为`work/runtime/game-archive.local.json`。五服务目标中业务PG凭据与连接池只归Archive，其他服务只持端点、授权及资源身份；现有迁移边界从[模块状态](status.md)核对，不因文档整理改变运行配置。
当前选择的业务/商城schema均为开发库，按用户授权直接准备和修改开发数据，不默认创建独立测试库或GUID隔离schema。schema划分业务职责，连接文件即使带`test`字样也不表示另一个环境。
PG迁移的原清单保留在`work/exports/postgres-migration-20261011/`，切换事实见[PG切换记录](../../../deployments/postgres-runtime-cutover-20261011.md)；旧`impact.db`/`mall.db`及已有备份仅为历史快照或兼容夹具，不作为在线业务权威。规范静态资料库保持原SQLite位置。
本地运营配置如 `item-mall.local.json`、`scene-activities.local.json` 保存明确本地策略，
游戏模板和属性仍来自规范资料库，不成为游戏静态资料的并行来源。

商城运营目录、分类和价格由PG商城schema与GM公共配置入口维护；静态物品定义仍归资源库，钱包和订单归业务持久化。配置与结构升级只经明确入口，不重复导入旧JSON种子或生成统一单价目录。迁移依据见[独立商城记录](../../../implementation/items/item-mall-management-20261011.md)及[PG切换](../../../deployments/postgres-runtime-cutover-20261011.md)；活动排期的已有本机入口见[配置范围](../../../implementation/tools/server-runtime-configuration-20261011.md)。

任务定向测试的 `work/runtime/sqlite/quest-tests-<GUID>/` 由测试夹具自动管理：成功后释放
SQLite 连接池并立即删除，失败现场及历史未标记目录合计只保留最近 3 个。活动租约、
被占用文件、子目录和链接会跳过，后续测试再尝试回收；规范资料库、业务库和 `backups/` 不在清理范围。
新增同类 SQLite 夹具复用 `tests/Impact.Server.Tests/SqliteTestDirectory.cs`，使用独立模块前缀，
不要在业务库目录持续累积一次性测试数据库。

官方安装目录 `F:\GAME\hxsy\AuraKingdom_Impact` 由官方更新器管理。
研究使用独立样本快照，记录版本、来源、时间和完整 SHA-256；已登记样本不原地更新，
客户端更新后创建新快照目录。已授权的客户端修改仅限 `work/` 中的独立运行副本。

现有 `work/database/gamebin/` 保持原位：`game.bin` 是 IDA 输入副本，
`game.bin.id0/id1/id2/nam/til` 是会话文件。界面显示 `.i64` 不表示合并文件已写出；
不在 IDA 打开期间移动、改名或覆盖。Git 忽略不等于备份，IDA 数据库应正常保存并关闭后另行复制备份。

## 资料库与代码入口

静态资料与账号 / 角色业务库分开。每个当前客户端版本只保留一份
`work/runtime/sqlite/impact_client_<版本数字以_连接>.db`，当前为
`impact_client_18_0_1_58.db`；同版本补表或升级结构继续使用同一路径。业务/商城状态由PG目标承载；`impact.db`仅为切换前快照及兼容测试文件，不是在线权威。
详见[客户端资料库](client-reference-database.md)和[字段查询](client-data-query-schema.md)。

| 职责 | 代码入口 / 说明 |
| --- | --- |
| 资料结构、导入与只读查询 | `src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/`；复用 `ClientDataCatalog` / `ClientResourceCatalog` 及业务 Catalog |
| 资料工具 | `src/tools/Impact.ClientData/`；`client:db:import` / `client:db:verify` 等 Task 入口 |
| 开箱奖励资料与覆盖 | 同一资料工具；`client:fortune:append` 原子追加当前完整S46230，`client:item-containers:audit`只读箱包族资格；实现及证据见[武器箱开启](../../../implementation/items/weapon-box-opening-20261010.md) |
| 服务端业务、算法与存储适配 | 角色应用在`Services/Impact.Game/`、调度在`Impact.Game.Runtime/`；共享Domain/Protocol/Persistence在`Shared/Impact.Gameplay.Core/` |
| 公共基础构建/存档宿主 | `server:foundation:build`编译生产solution filter的兼容宿主、Archive、公共库和本次涉及工具，排除测试/登录器；`server:services:dependencies`只检查依赖边界；`archive:build`只遍历Archive必要依赖。显式运行另依用户安排，编译不代表PersistenceReady |
| GM 工作台 | `src/tools/Impact.Gm/`；静态界面 `wwwroot/`、业务接口 `Services/`，由 `scripts/dev/local_gm.ps1` 管理 |
| 抓包辅助 | `scripts/dev/`；`capture:official` / `capture:mall` / `capture:watch` / `capture:mark` / `capture:analyze`；商城解密后用 `capture:mall:filter` 定向导出 |
| 离线密钥搜索与重组 | `src/tools/Impact.CaptureKeySearch/`、`scripts/dev/decrypt_game_capture.py`；输出留在本轮抓包目录 |
| IDA 批量查询 | `scripts/ida/read_batch.py`；`ida:read -- <job.json> [--host <主机>] [--port <端口>]` |

资料查询先查表、字段字典和来源，核对客户端与资源索引哈希；定义按原始 `client_id` / `client_key`
查找，自增 `id` 只用于库内主键。缺表或语义不足时记录缺口，再查同版本资源或规定 MCP，确认后补库。
不重复导出已入库静态资料作为长期 CSV / JSON 运行来源。

抓包每轮使用独立目录，PCAP、manifest、连接观察、操作标记、密钥与明文均留在 `work/`。
重跑工具创建新输出，保留原始输入；采集、解密与字段语义验证分别记录。
历史具体命令及产物约定保留在[目录说明归档](../../../records/project/layout-history-20261009.md)，实际参数以 `Taskfile.yml` 及工具帮助为准。

## 记录与检查规则

结论放 `docs/findings/`，当前协议放 `docs/protocols/`，决策和执行约定放 `docs/project/`。
记录至少包含“已确认 / 推测 / 待验证”、样本完整 SHA-256、模块、VA / RVA、验证方式、
原始产物路径、当前适配与待实机事项；某版本地址不能当作通用地址。
V15 业务逻辑另记调用链、伪代码与状态机，当前数据与线格式独立取证，见[服务端参考约定](server-reference-policy.md)。

IDA当前主机按2026-10-13用户指定改为 `192.168.1.9`：Impact 13336、V15 ZoneServer 13338、V15 MissionServer 13339，均使用 `/mcp`；见[连接地址](ida-mcp-endpoints.md)。每次分析前核对实际端点、模块和完整输入哈希。
项目 `ida:check` / `ida:read` 及单次查询共用局域网默认主机，支持 `--host` / `--port`，检查与读取透传同一端点；非默认样本仍显式选端口，覆盖主机时预检和查询均使用相同参数。
查询 HTTP 等待默认 300 秒，可用 `ida:read -- <job.json> --timeout 300 --handshake-timeout 30`
调整；`ida:check -- --timeout 30`只调整握手等待；TCP探测独立使用 `--connect-timeout`，
2026-10-14起默认10秒。阶段诊断见[IDA等待说明](ida-mcp-timeouts.md)。
IDA 插件执行超时与 HTTP 等待相互独立，配置、诊断与超时后处理见[IDA MCP 超时](ida-mcp-timeouts.md)。
端口或握手失败时通知用户并停止依赖 IDA 的操作，不改用 UI 或直接读数据库绕过 MCP。
任务和原始 MCP 输出保存到新的 `work/exports/` 路径，不覆盖既有结果；`py_eval` 仍必须只读。
大结果检查 `_meta.ida_mcp.output_truncated`，必要时同端点分页或保存其 `/output/` 导出。

模块负责人自主完成本模块实现、文档及定向验证，正常调用已有接口和只读查询无需报备。
接口语义变更和交叉冲突由当前处理者自行解决并记录，保留已有有效改动；业务库迁移及服务重启先核对实际状态，避免并发和重复执行，见[模块分工](module-ownership.md)。
开发期普通交付只做必要增量编译及修改文件轻量检查，功能/并发/实机事项留待集中测试；实际故障最小复现及用户指定验证按[执行约定](server-reference-policy.md)处理，总负责人同样遵守。
模块记录保留问题、代码范围、解决方案、实际检查和待测边界，不发送例行交接或登记请求。最新状态只更新[状态页](status.md)，原PID/hash及逐次部署过程留在历史证据，不复制到README或导航。
提交文件上限为 512 KiB；原始产物与大文件留在 `work/`。文档按[三层维护规则](documentation-maintenance.md)整理。
