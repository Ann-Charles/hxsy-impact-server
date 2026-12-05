# 五宿主与公共生命周期基础

日期：2026-10-14。范围：五服务方案 S1b 公共宿主与管理基础；S2 Gateway 原生接入及 S3–S5 业务迁移尚未完成。用户要求仅必要编译、修改文件检查、记录待集中测试，暂不部署。

## 已实现的入口与边界

| 入口 | 当前源码职责 |
| --- | --- |
| `Impact.GatewayHost` / `Impact.LoginHost` / `Impact.GameHost` / `Impact.MapHost` | 各自独立 composition root，只引用公共 Hosting；真实管理监听、身份、配置、日志和正常停服，不启动旧 LocalServer |
| `Impact.PersistenceHost --service-config` | 将现有 Archive PG 执行、认证 control/data、固定结果/回执接入公共生命周期；保留旧 native CLI 兼容入口 |
| `Impact.Service.Hosting` | 统一严格配置、实例/部署身份、进程租约、状态与日志、应用适配器、健康、关闭准入、排空、Quiesce及信号入口 |
| `Impact.Service.Transport` | 有界认证管理连接，Health/BeginDrain/ResolveDrain/Quiesce；复用现有底层帧与可靠输出，Archive v2协议不改 |
| `Impact.Service.Manager` | 公共配置初始化、构建、验证、完整副本部署、认证状态、启动、正常停服、整体 up/down |

公共接口接入的是服务真实生命周期。尚未迁入业务的四宿主使用统一 `UnmigratedServiceApplication`，报告 Degraded、无业务能力、关闭业务准入；不能把管理端口监听或 PID 存在解释为客户端可进入五服务。没有为每个宿主复制旧全服，也没有创建第二份角色或场景权威。实际归属仍按原迁移保护运行。

Archive现代入口复用原dispatcher、PG池及事务，使用公共实例身份与实际宿主build，不重新生成第二运行实例。普通启动只要求已安装schema，不执行DDL；健康只读取已有内存状态，不加临时PG探针。具体见[Archive接线](five-service-archive-host-lifecycle-20261014.md)。

审查同时确认冷角色加载和ID预留具有归属/计数副作用。其现有RPC尚无完整持久恢复契约，未知结果按原typed参数、producer、correlation及hash保留，定向拦住相关角色的新请求；其他角色仍准入，正常运行报告Degraded。整体停服不能把此未知当已完成，进入排空后保留恢复通路；完整cold恢复合同留待后续公共协议收口。

## 配置、身份和启动

配置模板在 `config/services/<role>.example.json`；实际文件位于忽略目录 `work/runtime/services/<role>/host.local.json`。每服务有稳定 deployment/operator ID及独立管理key，每次运行产生新 instance ID。管理 principal独立于五种业务服务身份。模板不含PG凭据，只有Archive可引用既有、独立的native `.local.json`，实际PG选库仍由Archive既有忽略配置决定。

首批管理端点限定 loopback，默认 Gateway/Login/Game/Map/Archive 分别6601–6605；Archive原6590/6591协议端点独立保留。配置拒绝空身份、错角色、未知属性、越界预算、运行路径别名/越界和非Archive native配置。健康包含真实role/deployment/instance、入口build、契约、能力、依赖和队列，不因管理启动提升为Ready。

公共管理入口登记于 Taskfile：

```powershell
uv run --frozen task services:build
uv run --frozen task services:config:init
uv run --frozen task services:validate -- all
uv run --frozen task services:deploy -- all
uv run --frozen task services:up
uv run --frozen task services:status -- all
uv run --frozen task services:down
```

上述是后续获授权时的使用顺序，本批仅执行第一步的必要生产编译及静态检查。`config:init`不覆盖已有配置/key，不复制或生成PG配置；Archive native配置仍须已有明确配置。`deploy`只复制现有完整构建及依赖到不可变运行副本，不隐式构建/启动；`up`只启动已准备副本，不隐式发布、建库或升级schema。单角色构建用 `services:build:role -- <role>`，其余入口用 `services:validate/deploy/start/status/stop/restart -- <role>`；整体重启使用down/up，不能逐个以错误顺序重启全体。角色名精确匹配，拒绝数字或逗号组合；单角色构建不重写正运行的Manager自身构建。

进程元数据含实际PID、OS启动时刻、实例及入口build；PID回收不视为原进程。状态文件只是本机观测，认证健康才是服务事实。按真实实例写 `work/logs/<date>/services/<role>/<instance>/`，完整构建留 `work/build/`，运行副本及管理journal留 `work/runtime/services/`。管理动作有短的本地互斥，应用/PG等待不放入共享状态锁。

## 排空、顺序与恢复

BeginDrain先关闭新准入，保留已有结果和恢复通路；Drained只有实际接纳工作、未知结果与输出前缀收口后才能声明。Quiesce沿原排空根执行应用停服，终态管理回复真正写完才允许正常退出。请求取消、超时、断线不等同于应用工作被取消或提交失败。

管理journal在首次发送前保存operation ID及原目标实例；收到回执后保留原Begin请求/root。新管理进程可沿授权operator恢复，不能换instance、hash或另启排空根重做业务。对Unknown、未决退出和身份冲突返回失败并保留原根，不强杀，不将Received/Queued当持久成功。归属、角色顺序、原子PG事务、固定批次/Committed水位及防重仍由既有业务契约负责，管理协议不重新发放或执行游戏结果。

整体启动顺序为Archive→Map→Login→Game→Gateway。整体停服先Gateway/Login关准入，再同时开启Game/Map排空，等待两者安全收口后退出；Gateway保留到结果通道不再需要，Archive最后排空退出。单独停止Archive要求已管理的其他服务安全退出，旧组合宿主还监听6545–6548时拒绝Archive正常停服，要求走旧入口完成最终保存。业务尚未迁入时，四宿主只排空自己实际接纳的管理生命周期；Game/Map逐角色退休、最终捕获及跨域业务协调仍待后续实现。

## 验证与待集中测试

必要生产编译：`dotnet build Hxsy.ServiceFoundation.slnf`包含16个生产工程，最终0警告/0错误；首轮Hosting条件表达式语法报错修正后通过。只读复核后修正Manager角色名称解析、Game/Map并行发起排空、旧安全状态仍需核真实lease、启动等待预算及单角色构建入口，随后只增量编译Manager与依赖，0警告/0错误。完整及最后Manager日志分别保留在`work/tmp/five-service-s2/build-final.log`与`build-manager-final.log`，未重复测试或构建测试项目。

修改文件检查：68个本批文件的UTF-8/冲突/空白、JSON/XML/YAML、相对文档链接与产物边界检查通过；33个服务端源文件`server:reuse:check`同一脚本入口通过，无字段语义改动，未增加database检查。生产依赖检查通过17个项目，无引用exe或依赖环；新Hosting/四宿主/Manager均无业务库、PG或额外框架包依赖，Python检查脚本Ruff通过。SDK新生成lockfile只补规范末尾换行，不改变依赖。

没有执行功能/协议/并发/故障/退出恢复测试，没有编译测试工程，没有生成本机五宿主配置、启动/停止/部署任何服务，没有修改PG/SQLite或运行选择。编译、源码审查与轻量静态检查不构成实际健康、正常停服、跨域原子性或百人容量验收。

待集中测试：

1. 五宿主独立启动/复用/退出，错角色/deployment/instance/PID回收、重复启动、模板初始化保留已有配置与完整依赖复制。
2. 管理鉴权、错key/operator、nonce/session/序列重放、帧/连接/队列预算；慢连接不阻塞其他管理与Archive control/data。
3. BeginDrain重试、不同manager沿原根恢复、丢ACK、迟完成、startup/drain/quiesce超时、未知状态不强杀、真实终态回复前不得退出。
4. Archive排空期间Resolve/Confirm及结果通道仍可用，PG接受前缀与实际输出前缀一致；不回滚已提交事务、不重算固定结果。cold RPC未知只隔离相关角色且阻止正常Drained，补齐其持久恢复契约后再验收完整恢复。
5. Game/Map业务迁入后补齐逐角色共同退休、最终HP及保存水位、防重与Archive最后停止；目前bootstrap不证明此业务已验收。
6. 完整五服务真实客户端流程、跨域/故障/同图分图百人容量按方案S7集中验证。

实现细节见[公共Hosting](five-service-hosting-lifecycle-20261014.md)、[管理传输](five-service-control-transport-20261014.md)与[Archive适配](five-service-archive-host-lifecycle-20261014.md)；历史S1基础见[工程拆分记录](five-service-s1-engineering-foundation-20261014.md)。
