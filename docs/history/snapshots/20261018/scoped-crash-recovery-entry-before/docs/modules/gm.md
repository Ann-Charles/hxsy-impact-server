# GM、运营与服务管理


## 公共入口

GM工作台及聊天命令调用同一Game/Map/Archive能力，不复制一套发物、货币、成长、伤害或库存规则。工作台默认本机127.0.0.1:6580；RMI、商城运营和资源/动作页均是管理入口，实际监听以状态查询为准，不因旧PID记录声称运行。

Game核账号/角色定位与owner epoch，管理请求携稳定RequestId/hash及授权；发物固定品质/随机原型，经公共入包及Archive校验，在线结果安装后走公共出口。经验/等级/主副职业等复用角色完整memoryPlan；HP/god、场景实体与表现由准确Map实例执行。

`/gm team 队伍ID`通过现代Game/Map共同完成设置当前角色的服务端队伍归属，0离队，供开发期组队战斗和友方增益验证。复用聊天与战斗的同一成员判定；只保存于进程内，退选重进由Game重新提供seed，Game重启后的恢复、玩家邀请和队伍窗口协议尚未覆盖。运行发布与实际矩阵结果见[四职业组队验证](../history/validation/four-profession-party-protocol-20261017.md)。

## 权限与恢复

Archive提供闭集typed账号/配置/商城/资产操作，GM不取得任意SQL或业务PG连接池。Unknown操作沿原加密journal及请求根Resolve/Confirm，不能改ID重发或从发送失败推断回滚。角色查询/缓存命中不授权替代准确角色定位，旧版本结果不可覆盖在线基线。

RMI页面只读检索注解，不能把这项只读边界扩大为全部GM没有账号写操作；反之页面有按钮也不证明每项业务可执行。资源/动作预览使用当前Catalog，不把预览成功当战斗或真实模型资格。

## 运维边界

服务构建、配置、发布、启停统一走`services:*`和Impact.Service.Manager；登录器不启停服务。已有准确完整构建和有效验证直接复用，不因GM点击完整更新自动全量测试或PG巡检。普通开发库数据操作按现行授权，备份只按用户指定节点。

聊天`/gm help`以及hp/heal/god等已实现子集按当前命令解析器和[GM原生协议](../protocols/gm-chat.18.0.1.58.md)核对。旧界面截图、脚本路径和按钮清单留在原报告；新的五服务管理/运行/客户端验收不由旧单进程记录推定。

## 五服务工作台接线

在线角色、发物和资源表现页使用独立 Management principal 的闭集控制请求进入 Game，不再代理 Gateway 的旧单宿主 HTTP 接口。Game 定位原 owner/actor；物品复用角色顺序、严格存档预约、公共发放单和 Archive 事务，重载真实资产基线后通过公共库存出口发布。表现复用 Map 原角色 BusinessTurn、来源预约和 Game/Map 共同完成，保留脱战与模型资格。发放单可跨断线读取持久回执；表现只确认原 Game/Map 实例，不跨实例补发。GM 保存表现原请求号、固定正文 hash 和原 Game 实例；页面超时后只允许确认原请求。Map 表现回执上限 1024，GM 本地原根记录上限 4096，容量不足拒绝新接纳，不淘汰未知结果来重放。

运营配置读取/编辑经现有 Archive typed 操作，保存和审计仍为同一事务。发布按 Game → Map 重载，返回数据库 revision/hash 及各消费者实际加载 revision/hash；保存成功而服务离线时仍明确显示待发布。Map 复用 `ServerRuntimeConfiguration` / `ConfigurationSnapshot`，从准确 Game 读取同一快照，场景 AOI/同步与掉落可见半径使用该快照；没有 Map 业务 PG 池或第二份运营 JSON 权威。轮询仅刷新配置，不新增玩法 SQL 轮询；新参数只影响后续资格/既有明确刷新边界，不改已固定掉落期限、订单和事务。

服务页使用管理器 `inspect all` 独立展示五个服务的进程、实例、鉴权健康、生命周期、运行/构建版本与日志。单服务编译/启动/正常停止/重启和全部服务操作复用管理器；部署仅支持完整五服务，以保留依赖构建 pin。后台 worker 的固定动作/目标、持久操作号、日志和 GM 重启后的确认保持不变；失败不强杀，也不自动改目标重试。`services:inspect -- all` 是对应命令入口。

控制线协议 v2 已配套更新五服务控制宿主、管理器和 GM，实际运行与读取范围见[部署记录](../history/deployments/gm-five-service-management-20261016.md)。五服务鉴权 Ready，GM 状态/在线列表/配置读取成功，Game/Map 加载 revision/hash 与数据库快照一致；没有执行配置改值、发物、购买或表现验收。源码和轻量检查范围、待集中测试清单继续见[五服务 GM 接线记录](../history/implementation/tools/gm-five-service-management-20261016.md)。

全部服务进程已经消失但仍有未正常退出记录时，明确使用 `services:recover:crashed`，同时核全部旧进程不存在并取得独占运行租约后保存准确旧实例/hash/原状态，再允许新副本启动；不自动恢复、不强杀、不把异常退出标成 SafelyStopped、不删除持久业务回执。GM 启动在已选五服务模式复用管理器的 Archive 启动/健康入口。

## 任务重测

角色管理→角色详情→任务重测，填写起始任务ID、可选已交付前置及原因，先预览撤回任务、解除禁用分支、回收道具、Buff及阻断项，再按该预览执行。目标必须离线并完成保存；缺失的前置完成记录不会被补造。按当前任务依赖处理整条关联后续，不包含特定任务ID例外；业务清理范围见[任务模块](quests.md#gm任务重测)。

两个POST入口 `/api/gm/quests/retest/preview`、`/api/gm/quests/retest/apply` 使用独立Management身份经Game进入Archive闭集操作，GM无业务PG池。执行绑定准确角色、预览hash及稳定RequestId；同单重试读取PG提交回执，改参数拒绝，预览后状态变化需重新预览。默认保留奖励、经验、货币及位置，不能把它作为撤销奖励的完整回滚。离线row/epoch防护与保存重载的最小验证、实际角色191操作和部署记录见[重测实现](../history/implementation/quests/gm-quest-retest-20261016.md)；页面交互和重登玩法仍待实机。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [gm-gameplay-commands-20261011](../history/implementation/tools/gm-gameplay-commands-20261011.md)
- [gm-item-grant-integration-20261010](../history/implementation/tools/gm-item-grant-integration-20261010.md)
- [gm-resource-browser-20261010](../history/implementation/tools/gm-resource-browser-20261010.md)
- [mmo-archive-ipc-client-20261014](../history/implementation/services/mmo-archive-ipc-client-20261014.md)
- [archive-pg-execution-20261014](../history/implementation/services/archive-pg-execution-20261014.md)
- [five-service-game-quest-chat-gm-business-20261015](../history/implementation/services/five-service-game-quest-chat-gm-business-20261015.md)
- [gm-quest-retest-20261016](../history/implementation/quests/gm-quest-retest-20261016.md)
