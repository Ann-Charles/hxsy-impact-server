# GM 五服务管理接线（2026-10-16）

## 授权与范围

按用户指定顺序实现在线管理、五服务状态/启停、配置发布；复用现有能力和管理器。仅必要生产项目增量编译、修改文件的轻量检查；功能登记待集中测试，先不部署。不运行全量检查、测试项目、数据库探针、迁移或备份，不更改运行配置/密钥。

## 源码接线

- `ServiceManagementRequest/Result` 为闭集操作值；沿现有鉴权 Control transport 进入宿主应用，独立 Management principal 不伪装为 Gateway/Game。请求正文、操作号与目标进入语义 hash，原连接/实例鉴权、帧预算、输出队列和宿主回复排空继续复用。控制协议版本提升至 2，旧版本不静默降级。
- GM 的 `/items/grants`、`/items/grant`、`/presentation/online`、`/presentation/preview` 进入 Game 管理能力。原只读资源 Catalog、账号和商城 Archive 操作继续复用。
- Game 在线结果合并 Map 的实时 HP/坐标与 Game 的经验/等级/模型。发物按原 owner epoch 和顺序处理，等待严格保存预约和资产前缀排空后使用 `GmItemGrantStore` / 公共入包 / Archive 事务；一次事务写入整单和审计。真实资产基线安装后使用 `InventoryStatePublisher`，经准确 Map 输出；发送失败不能重做事务，原单可查持久回执。
- 表现保留管理 DTO，不伪造 Gateway 序号或客户端输入。Map 在原 actor BusinessTurn 中捕获来源，Game 使用 `GameGmPresentationBusiness`，之后走原 Common Prepare/Decision/Finalize/Confirm/Release 和公共帧出口，保留脱战、模型与原角色资格。Map 保留最多 1024 个请求 hash/实际完成任务，容量满拒绝新请求。GM 忽略目录记录最多 4096 个原 Game 实例/hash；页面保存原单号/正文，超时只确认原请求，Game 实例更换时拒绝向新实例补发。
- 配置读写走现有 Archive `RuntimeConfigurationRead/Update`；原版本 CAS、审计及事务边界保留。保存后按 Game → Map 观察/重载；返回 `revision/configurationHash` 和 `publication` 各角色 `loadedRevision/loadedHash/applied`，不把未确认发布写成保存失败或已生效。
- Map 通过准确 Game 的 `GameConfigurationRead` 取得同一 `ServerConfigurationSnapshot`，复用 `ConfigurationSnapshot` 两秒刷新及拒绝加载保留前值机制，初始取不到快照不暴露运行就绪。AOI/同步参数经 `ApplyTo(LocalScenePolicy)`；掉落可见半径原默认值消费者改读运营快照。任务/打怪倍率仍由原 Game 奖励链使用，GM 直接经验命令维持原数量；已有固定业务不重算。
- `Service.Manager inspect <role|all>` 汇总独立观察，单角色离线不阻断其它状态；核进程创建时间、原实例、鉴权健康、完整依赖构建。`local_services.ps1` 保留登录器需要的 Gateway 兼容字段，同时增加五角色状态和 fleetReady。
- GM 后台 job 增加 `Target`（all/gateway/login/game/map/archive）和 start/stop；操作号同时绑定动作和目标。编译、启动、停止、重启依旧使用管理器；完整部署仅 all，沿已有 down → 配置构建 pin → deploy → up，保留正常排空、依赖检查和未知保存守卫。固定脚本子进程使用局部 ExecutionPolicy Bypass，不修改机器策略。
- 页面显示五角色状态与操作目标；配置显示数据库与消费者版本，原 HP 配置标签纠正为退出保存重试间隔，不暗示开启在线 HP SQL。

## 验证边界

必要生产依赖图增量编译及修改文件轻量静态检查在本次完成记录中登记。编译修复只恢复缺失引用/公共访问能力，不编译测试项目。JavaScript 仅语法解析，PowerShell 仅 AST 解析，复用检查仅指定修改文件；这些不构成功能、部署或客户端验收。

- 生产依赖图 `dotnet build Hxsy.ServiceFoundation.slnf --no-restore --disable-build-servers`：最终增量编译通过，0 警告、0 错误。GM 新共享宿主依赖所需还原在首次构建完成，修复编译引用后仅增量续编；未编译测试项目。日志：`work/logs/gm-five-service-build-final-20261016.log`。
- `server:reuse:check -- --files ...`：27 个本轮指定服务端文件通过，未执行资料库字段检查。首次执行受系统 TEMP 权限影响，改用本构建进程的 `work/tmp/gm-build` 后通过，没有改变机器策略。
- 四个修改的前端脚本 Node 语法解析、两个运维脚本 PowerShell AST、指定变更空白检查通过；新增 C# 管理入口仅做 whitespace 格式整理。

## 待集中测试（本轮未执行）

1. 五服务鉴权在线读取，角色精确定位、入场前/退休拒绝，多角色与重新登录；Game 资产状态和 Map 实时状态的职责核对。
2. 发物整单容量失败无写入，品质/随机原型及入包一致；与普通库存/奖励并发；原单重复、正文冲突、HTTP/GM/服务断线、Archive Unknown Resolve/Confirm；保存已提交但发布失败不重复发放，冷基线安装后继续普通业务。
3. 表现脱战/模型/失效 actor 拒绝；原请求并发确认不重复；GM/浏览器重开恢复原号、原 Game 或 Map 实例更换、1024/4096 回执预算拒绝；发送队列与共同完成故障恢复；实机光效/声音/动作表现另验。
4. 配置 revision CAS、保存和审计原子性、非法字段/范围拒绝、旧快照保留；Game 离线/Map 离线时数据库保存与待发布状态分开；恢复后的 reload、revision/hash 一致、后台刷新竞争；场景范围/同步/掉落半径及两项经验倍率从真实消费者验收；既有掉落期限、订单和业务固定值不变。
5. 五服务全部就绪、部分离线、进程存在但鉴权失败、陈旧 PID/实例/构建、缺依赖构建；单个查询失败仍展示其它服务；五角色日志和状态来源一致。
6. 单角色/全部编译和正常启停、依赖拒绝、Game/Map 协调排空、Archive 最后退出、严格 Unknown 阻止停服；worker/GM/浏览器重启恢复、同操作号跨目标冲突；部署只全套构建，版本 pin 与完整依赖校验，不自动运行测试或强杀。

## 发布边界

本轮先不部署。未复制到运行快照、未重启 GM 或五服务、未执行管理 API 功能调用。后续明确授权后将五服务控制宿主、管理器与 GM 一并更新；不能仅替换 GM 就宣布 v2 管理入口可用。现有部署和既有验证证据不由本记录重写。
