# GM、运营与服务管理


## 公共入口

GM工作台及聊天命令调用同一Game/Map/Archive能力，不复制一套发物、货币、成长、伤害或库存规则。工作台默认本机127.0.0.1:6580；RMI、商城运营和资源/动作页均是管理入口，实际监听以状态查询为准，不因旧PID记录声称运行。

Game核账号/角色定位与owner epoch，管理请求携稳定RequestId/hash及授权；发物固定品质/随机原型，经公共入包及Archive校验，在线结果安装后走公共出口。经验/等级/主副职业等复用角色完整memoryPlan；HP/god、场景实体与表现由准确Map实例执行。

`/gm expert-exp <正整数>`精确增加当前主职业已选分支的专精经验，限正的有符号64位整数；需存活、脱战、达到当前Catalog开放等级并具有合法分支及经验余量。未选分支、资料缺口、溢出、已到资料终端或无变化均明确拒绝。增量不乘普通怪物经验倍率，不附加普通角色经验、升级奖励或掉落。Game独立规划回执，经现有Game/Map共同完成、公共技能替换/已学集合/状态发布和Archive固定存档批保存；Map不持有专精经验权威。普通等级/经验、冒险之路、库存、全币种及其他专精状态保持；属性按新档位公共重算，当前HP仅在新上限内保留，不补满血。

当前开放等级5、逐级阈值和零阈值终端来自绑定的Impact资料；上限99属于现行本地候选政策，不冒充官服公式，不以普通角色等级限制专精等级。回复分别列请求、实际计入与舍弃量，不能替代持久提交或准确Confirmed。增长完成后，后续技能会话重新登录读取实际档位。一次真实增量、正常释放、保留项及90档被动数据边界见[专精经验原生验收](../history/validation/weapon-expert-direct-xp-retained-20261020.md)；该结果不登记技能释放通过，也不扩为图形页面验收。

统一Task入口`server:weapon-expert:xp`已登记且无隐式构建，但本机Task子环境的WMI仅见18个进程、五服务不可见，当前服务身份前置检查因而准确拒绝。本批实际通过相同已冻结脚本的直接入口`pwsh -NoProfile -File scripts/dev/run_retained_expert_experience.ps1 <显式参数>`首发成功；公共身份检查修复核准前仍使用直接wrapper，保留服务身份门，不能用GetProcess可见替代宿主DLL身份核对。须显式给出精确增量、预期原等级/余量和审核过的构建/服务来源；连接前真实持久状态不符即拒绝。WMI可见性限制与未证实的底层原因详见上述原记录。

`/gm team 队伍ID`通过现代Game/Map共同完成设置当前角色的服务端队伍归属，0离队，供开发期组队战斗和友方增益验证。复用聊天与战斗的同一成员判定；只保存于进程内，退选重进由Game重新提供seed，Game重启后的恢复、玩家邀请和队伍窗口协议尚未覆盖。运行发布与实际矩阵结果见[四职业组队验证](../history/validation/four-profession-party-protocol-20261017.md)。

普通自用物品类型57的非零效果期限复用现有公共期限解释器通过GM创建资格，不再把它当物品实例到期字段一律拦截；未映射期限仍拒绝。创建不证明效果宏可执行：生活VIP等缺消费者物品可入包，使用仍返回原库存且不扣物，见[真实VIP验证](../history/validation/buff-vip-real-character-validation-20261018.md)。原字段继续保留候选/未确认标记。

## 权限与恢复

离线地图迁移使用闭集`OfflineMapMovePreview/Apply`管理输入进入Game，再由Archive核当前释放epoch、真实冷释放Confirmed、保存前缀、未决业务/传送及预览版本。目标来自当前公共map/scene/entry/position与完整地图效果资格；不接受自由XY，不忽略未支持地图效果。Apply保留OwnerEpoch，只改位置和一次asset_version，固定请求/参数/结果与位置同事务提交；原请求重复解析回执，参数改变拒绝。它不产生新角色释放Confirmed，也不代表进入目的地图或技能释放通过。共享instance0和合格entry选择为显式本地管理策略。真实迁移、原件重放、变参拒绝和随后原生重新入场见[圣剑木桩入口记录](../history/validation/skill-release-holy-direct-and-offline-map-move-20261020.md)；其它负向并发/故障矩阵仍待集中测试。HTTP新端点已接源码，本批仅控制入口实跑，未代替工作台页面验收。

Archive提供闭集typed账号/配置/商城/资产操作，GM不取得任意SQL或业务PG连接池。Unknown操作沿原加密journal及请求根Resolve/Confirm，不能改ID重发或从发送失败推断回滚。角色查询/缓存命中不授权替代准确角色定位，旧版本结果不可覆盖在线基线。

RMI页面只读检索注解，不能把这项只读边界扩大为全部GM没有账号写操作；反之页面有按钮也不证明每项业务可执行。资源/动作预览使用当前Catalog，不把预览成功当战斗或真实模型资格。

## 运维边界

服务构建、配置、发布、启停统一走`services:*`和Impact.Service.Manager；登录器不启停服务。已有准确完整构建和有效验证直接复用，不因GM点击完整更新自动全量测试或PG巡检。普通开发库数据操作按现行授权，备份只按用户指定节点。

聊天`/gm help`以及hp/heal/god等已实现子集按当前命令解析器和[GM原生协议](../protocols/gm-chat.18.0.1.58.md)核对。旧界面截图、脚本路径和按钮清单留在原报告；新的五服务管理/运行/客户端验收不由旧单进程记录推定。

## 五服务工作台接线

在线角色、发物和资源表现页使用独立 Management principal 的闭集控制请求进入 Game，不再代理 Gateway 的旧单宿主 HTTP 接口。Game 定位原 owner/actor；物品复用角色顺序、严格存档预约、公共发放单和 Archive 事务，重载真实资产基线后通过公共库存出口发布。表现复用 Map 原角色 BusinessTurn、来源预约和 Game/Map 共同完成，保留脱战与模型资格。发放单可跨断线读取持久回执；表现只确认原 Game/Map 实例，不跨实例补发。GM 保存表现原请求号、固定正文 hash 和原 Game 实例；页面超时后只允许确认原请求。Map 表现回执上限 1024，GM 本地原根记录上限 4096，容量不足拒绝新接纳，不淘汰未知结果来重放。

运营配置读取/编辑经现有 Archive typed 操作，保存和审计仍为同一事务。发布按 Game → Map 重载，返回数据库 revision/hash 及各消费者实际加载 revision/hash；保存成功而服务离线时仍明确显示待发布。Map 复用 `ServerRuntimeConfiguration` / `ConfigurationSnapshot`，从准确 Game 读取同一快照，场景 AOI/同步与掉落可见半径使用该快照；没有 Map 业务 PG 池或第二份运营 JSON 权威。轮询仅刷新配置，不新增玩法 SQL 轮询；新参数只影响后续资格/既有明确刷新边界，不改已固定掉落期限、订单和事务。

服务页使用管理器 `inspect all` 独立展示五个服务的进程、实例、鉴权健康、生命周期、运行/构建版本与日志。单服务编译/启动/正常停止/重启和全部服务操作复用管理器；GM的重启和完整部署通过公共脚本默认dev-stop直接停止准确服务进程，不等待正常排空；部署仅支持完整五服务，以保留依赖构建 pin。后台 worker 的固定动作/目标、持久操作号、日志和 GM 重启后的确认保持不变；显式正常停止失败仍保留现场；开发直接停止按已授权目标结束原进程并记录异常退出，不擅自换目标、杀进程树或删持久回执。`services:inspect -- all` 是对应查询入口；`services:restart:graceful`保留主动排空选择。实现与待集中测试范围见[开发直接重启](../history/implementation/tools/development-direct-restart-20261018.md)。

控制线协议 v2 已配套更新五服务控制宿主、管理器和 GM，实际运行与读取范围见[部署记录](../history/deployments/gm-five-service-management-20261016.md)。五服务鉴权 Ready，GM 状态/在线列表/配置读取成功，Game/Map 加载 revision/hash 与数据库快照一致；没有执行配置改值、发物、购买或表现验收。源码和轻量检查范围、待集中测试清单继续见[五服务 GM 接线记录](../history/implementation/tools/gm-five-service-management-20261016.md)。

服务进程已经退出但仍有未正常退出记录时，按准确角色使用 `uv run --frozen task services:recover:crashed -- game` 或 `-- map`；公共入口把选择透传管理器，只核所选旧进程已退出并取得其独占管理/运行租约后保存准确旧实例/hash/原状态。未选中的Archive可继续在线解析持久回执，不要求它先停。多角色分别登记；只有全部目标均已退出时才使用 `-- all`，不传目标不会隐式扩大为全服。恢复登记不强杀、不把异常退出标成 SafelyStopped、不删除owner或持久业务回执；正常停服仍按Archive最后执行。GM 启动在已选五服务模式复用管理器的 Archive 启动/健康入口，范围与入口记录见[按角色异常恢复](../history/implementation/tools/scoped-crash-recovery-entry-20261018.md)。

## 任务重测

角色管理→角色详情→任务重测，填写起始任务ID、可选已交付前置及原因，先预览撤回任务、解除禁用分支、回收道具、Buff及阻断项，再按该预览执行。目标必须离线并完成保存；缺失的前置完成记录不会被补造。按当前任务依赖处理整条关联后续，不包含特定任务ID例外；业务清理范围见[任务模块](quests.md#gm任务重测)。

两个POST入口 `/api/gm/quests/retest/preview`、`/api/gm/quests/retest/apply` 使用独立Management身份经Game进入Archive闭集操作，GM无业务PG池。执行绑定准确角色、预览hash及稳定RequestId；同单重试读取PG提交回执，改参数拒绝，预览后状态变化需重新预览。默认保留奖励、经验、货币及位置，不能把它作为撤销奖励的完整回滚。离线row/epoch防护与保存重载的最小验证、实际角色191操作和部署记录见[重测实现](../history/implementation/quests/gm-quest-retest-20261016.md)；页面交互和重登玩法仍待实机。

[提交后日志报错修复](../history/implementation/quests/gm-quest-retest-ui-log-20261018.md)将重测归入characters日志，公共总览/记录允许未知模块显示原名；提交后的日志呈现与HTTP失败分开，成功保持执行按钮禁用，HTTP超时仍沿原操作单。用户报错单已核持久回执成功，本批仅更新GM，没有再次执行真实重测或重启游戏五服务。旧运行JS重现、修后隔离成功/同单重试和必要编译通过；真实重新接取玩法不由该UI修复宣告验收。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [gm-gameplay-commands-20261011](../history/implementation/tools/gm-gameplay-commands-20261011.md)
- [gm-item-grant-integration-20261010](../history/implementation/tools/gm-item-grant-integration-20261010.md)
- [gm-resource-browser-20261010](../history/implementation/tools/gm-resource-browser-20261010.md)
- [mmo-archive-ipc-client-20261014](../history/implementation/services/mmo-archive-ipc-client-20261014.md)
- [archive-pg-execution-20261014](../history/implementation/services/archive-pg-execution-20261014.md)
- [five-service-game-quest-chat-gm-business-20261015](../history/implementation/services/five-service-game-quest-chat-gm-business-20261015.md)
- [gm-quest-retest-20261016](../history/implementation/quests/gm-quest-retest-20261016.md)
