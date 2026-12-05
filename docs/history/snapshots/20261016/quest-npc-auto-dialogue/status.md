# 模块最新状态

整理截至2026-10-16。此页只汇总各模块已有记录的源码、验证、部署与待验范围；不重新执行测试或检查实时进程。实现规则读[五服务契约](multi-service-deployment-plan-20261014.md)，在用业务说明集中在[modules](../modules/README.md)，运行PID/hash、旧指标和失败原文读[历史索引](../history/README.md)。

## 五服务与公共基础

| 模块 | 已有能力与最近记录 | 验证、运行及剩余边界 |
| --- | --- | --- |
| 五服务/源码归属 | Gateway/Login/Game/Map/Archive应用、公共契约/传输/Hosting、Game.Runtime及World.Operations已有源码并已五宿主发布；现代Game不Tick场景，Map持实时权威。见[服务说明](../modules/services.md) | 不再列“只有S1空宿主/Map未迁入”为待办；Core仍有PG兼容原语，全部旧入口纯化未完成，按已覆盖业务验收 |
| Archive/资产 | 冷加载、租约/ID预留、固定批次、严格事务、Resolve/Confirm和保存前缀已有typed路径。见[持久化](../modules/persistence.md) | 有真实断线重入、最终保存/正常停服重启、百人精确资产/归属及行锁隔离记录；跨端崩溃、严格业务丢ACK和兼容入口穷尽仍未全面验收 |
| Game/Map基线与增量 | 入场基线、变化facet、独立保存水位/投影版本、真实参与者共同完成、紧凑来源/退休credit已接。见[基线记录](../history/implementation/services/five-service-game-map-baseline-delta-20261015.md) | 相关集中协议/资产/跨图/正常退休已记录；不由此推定所有复杂Buff、严格商城或异常进程组合通过 |
| 调度/战斗性能 | [百人混合记录](../history/validation/five-service-mixed-combat-concentrated-test-20261015.md)覆盖主窗、最终资产/实际释放；无关角色不等完整A行锁 | 混合负载仍扩大无关角色延迟，Map公共计算/分配压力未解决，不能宣布战斗流畅。连购优化仅辅助/极端隔离证据，完整实时AOI/长测与故障仍待安排 |
| 静态资料/RMI | 当前Impact只读SQLite、语义字段/Catalog、模型动作与独立RMI进度轴；AI/场景具名字段已实际迁移，位置用途、传送门几何引用及首个事件引用已有当前消费者证据；另27个核心槽位的有界参考映射已入字典，导入/消费者同步；[分组剩余12槽](../history/research/impact/ai-group-runtime-20261016.md)已接公共效果和喊话。见[资源说明](../modules/resources.md)；[RMI分类](../history/research/impact/rmi-classification-20261016-b7.md)已按当前Impact请求发送与通知消费链补归模块，仅元数据更新，接入/实机状态未升级 | 按实际字典/JSON核对可变计数；字段/codec/注解数不等于玩法率，本批增量编译与迁移原值保全核对通过；新导入/功能回归待集中测试，未部署 |

## 角色、场景与玩法

| 模块 | 当前支持 | 验证与待验 |
| --- | --- | --- |
| 登录器/认证/会话 | [账号会话](../modules/accounts.md)、[登录器](../modules/launcher.md)；登录器直接请求已运行Gateway，不启停服务，角色生命周期由Game/Map/Archive共同处理 | 旧单进程回选人有用户汇总验收；五服务协议组及最新加载/异常Session退休修复有记录，但旧用户确认不覆盖新的全部实机链 |
| 最新加载修复 | [公共分发/异常退休](../history/implementation/services/five-service-real-client-loading-repair-20261015.md)修准确消息归属、故障Session退休与授权前拒绝，已发布修复构建 | 相关最小组/认证健康有记录；新画面重新入场待用户复测，旧异常代次与真实归属证据保留，不写成全面恢复通过 |
| 场景/AI/AOI/跨图 | [Map说明](../modules/scene.md)；出生/移动、巡逻候选、实时战斗、事件图及共同跨图/退休入口已有源码；AI阶段/队列及mode3超点数资格已按参考修正，阶段附加效果与三类喊话已走公共提交/发布；[分组剩余字段](../history/research/impact/ai-group-runtime-20261016.md)参考证据已入库。[挥空核对](../history/research/impact/ai-whiff-trigger-20261016.md)确认V15缺少对应槽位，当前触发仍待证；引用/定义独立绑定，模式0停止误走玩家目标执行器。[组外字段](../history/research/impact/ai-scene-outer-fields-20261016.md)已入库并接公共位置读取、分种类几何引用及AI空BYTE修复；挥空按用户要求保留待验证。[退避/事件字段](../history/research/impact/ai-retreat-scene-events-20261016.md)新增914条首个事件引用登记；参考退避按HP阶段、严格计时/概率、碰撞裁剪与取消/攻击互斥接公共AI，XY/基础范围候选边界保留。等级/类型/模板标志、区域引用/坐标/位置XYZ具名见[字段证据](../history/research/impact/scene-field-consumers-registration-20261016.md) | 本批必要增量编译/修改文件检查、914条事件引用登记及退避证据同步完成，新增退避/事件槽与既有阶段效果/喊话测试待集中测试，未部署；路由/正常跨图和满载/退休已有分批验证，完整复杂图、联动物件/未知条件、所有碰撞/实时AOI与异常多端恢复仍待覆盖 |
| 技能/属性/Buff/HP | [公共战斗](../modules/combat.md)；永久与临时贡献、公共伤害、控制/周期/到期、附近复活及在线HP内存化已接；[镰刀核对](../history/implementation/combat/scythe-skill-integration-20261016.md)补宠物/主人筛选、治疗、受击次数、指令、限时保持与固定CD公共链；[双刀核对](../history/implementation/combat/dual-blade-public-chain-20261016.md)补原始类型ID/被动类型门、施法者条件、持续伤害组修正与闪躲溢出上限；[法书基础幽能/队尾解放](../history/implementation/combat/book-void-public-chain-20261016.md)已接公共资源、临时资格、1021回血及S37227；[极意续查](../history/implementation/combat/book-void-mastery-generation-20261016.md)确认当前50点说明并补生成策略/附加根公共诊断；[公用空中技能](../history/implementation/combat/player-glide-dive-execution-20261016.md)已补已习得kind13自身技能的Formula/时间线/根效果准入、一次高度报告绑定、滑翔/急降接纳和公共发布/清理 | 法书未部署、功能待集中测试；溢出/抽样/临时等级为候选，极意条件/权重及原66..68附加效果阶段待证。双刀[公共链续接](../history/implementation/combat/dual-blade-public-boundary-completion-20261016.md)按统一C/S边界采用bit45映射、保留V15倍率候选，不强追客户端裁定消费者；位移/产气、散华雪二层及背击结算已有公共链，0x400已从实际结果接原生出口；印记耗材/互斥/副武重置复用既有公共完成与来源清理。[主武中心授予](../history/implementation/combat/dual-blade-center-grants-20261016.md)已从C_AdventureRoad闭合五项来源，补普通被动2215公共投影；头目攻防、印记强化、附加命中及攻击叠层已有源码链。当前7/7参数与说明概率差异保留候选边界，新增源码待集中测试、未部署。镰刀[六选三与两种死亡保护](../history/implementation/combat/scythe-selection-death-protection-20261016.md)已接资料驱动选择、轮换复召、出生条件与统一HP消费，耗材已确认走现有公共共同完成链，[队伍增益互斥与副武重置](../history/implementation/combat/scythe-team-buff-lifecycle-20261016.md)已接公共来源与Map效果/扣券共同完成，离场撤销属本地候选策略；出生字段映射和模板等级保留候选边界；新增源码待集中测试、未部署。不以字段/宏数宣布全技能可玩；PVP、多职业/队伍/主副手组合、复杂效果与原生表现分别待验；正常最终HP保存不替代崩溃恢复；本批空中链Game/Map必要增量编译通过，功能与按键/三维落点待集中测试，未部署，沿用现有低等级时序资格 |
| 星天球最新故障 | [命运选定断线修复](../history/implementation/combat/starball-cast-disconnect-20261016.md)统一空施放间隔、selector34准备准入和资格拒绝；必要编译/最小复现及指定检查完成，五服务完整构建已发布 | 发布含经授权异常终止旧Map，原RecoveryRequired/失败证据保留，不能记为全部正常停服；第三格准备/取消/连续施法真实连接表现待复测 |
| 连续技能/职业资源 | [战斗说明](../modules/combat.md)中的太刀、手里剑、圣剑、御神鞭等公共阶段与资源接线 | 对照研究不等于统一连续循环已完成；我流动作停顿、御神鞭血能/模型时序及其它职业组合按各自记录待验 |
| 装备/品质/时装 | [装备说明](../modules/equipment.md)、21种主武器契约及公共实例/贡献；普通防具/饰品/副武/钓具映射、套装/幻象与失败反馈已有接线；武器时装跨武器展示模式的误拦截已同步修正穿戴与属性重算 | 本次Game增量编译及5文件复用/字段检查通过，未更新运行服务；新增资格用例待集中测试，跨职业穿戴/固定属性及进出战斗显示待实机；定义/穿戴契约不等于全职业战斗 |
| 强化/加工 | [强化说明](../modules/strengthening.md)；kind7普通内存提案、潜力/品质与完整属性联动，后台Archive保存 | 旧实例事务后另事务重算为历史，不再作当前指引；其它加工kind、未知宏和最新Map联动/客户端表现仍按覆盖范围待验 |
| 库存/物品/快捷栏 | [库存说明](../modules/inventory.md)；公共创建/扣物/入包、移动整理、箱包、货币/属性道具与快捷栏。LP24种取得期限、晶石146种角色月期累计；神域五档已改系统邮件，货币候选233/246的原资格口径保留 | 期限子表显式升级、运行发布及集中功能/实机仍待执行；最新邮件变更见[证据](../history/implementation/items/mailbox-system-rewards-20261016.md)。首用/装备期限、账号钱包/累计与原生积分面板仍有边界 |
| 角色系统邮箱 | [邮箱说明](../modules/mailbox.md)；Game角色独立普通系统信、列表/已读/单封和批量物品领取/删除、数量提示和重登保存；神域新达档发永久信，成功领取时启动LP期限 | 必要生产编译和18文件复用检查通过；功能、PG/共同完成恢复及客户端待集中测试，未部署。玩家寄件、账号/付费、金币附件和退信未开放，原生永久截止表示有2038上界 |
| 等级/六轴/被动 | [成长说明](../modules/progression.md)；经验/点数、冒险之路/专精、永久属性与技能登记走Game完整Plan；显式公用kind13习得经角色模块事实恢复。指定开发角色21个体型/时装、专精/源神资格及翔天术/急降已在离线事务调整 | 本批生产编译/复用与事务断言通过；用户指定保持停服、暂不更新运行版本，新增读取逻辑未发布。已习得空中技能执行链已接源码，按键/三维地形落点、角色重登与视觉待集中实机，仍保留重置/切职、撤销及并发HP等边界；[批次记录](../history/implementation/character/character-customization-loli-utility-20261016.md) |
| 任务/NPC/奖励 | [任务说明](../modules/quests.md)；普通接取/交付/目标、来源奖励、角色事件图及增量已接。[完成物品回收](../history/implementation/quests/quest-completion-item-cleanup-20261016.md)已补公共列表；最新[GM任务重测](../history/implementation/quests/gm-quest-retest-20261016.md)按依赖清后续、保留奖励，角色191已重置为3234交付、3235未接并撤回3236，五服务/GM已更新；最新[追踪物品通知修复](../history/implementation/quests/quest-trace-item-notifications-20261016.md)补主包数量/删除依赖通知，五服务已更新；[采集自然来源](../history/implementation/quests/quest-gather-natural-admission-20261016.md)已按类别补齐Map准入与Game任务奖励路径，五服务已更新；[放弃任务公共链](../history/implementation/quests/quest-abandon-public-lifecycle-20261016.md)公共链已补，五服务已更新 | 放弃操作5及工具/药剂/采集、事件来源重接/合并保存、开发PG重载最小组通过；运行文件/身份/端口/健康已核，真实列表/追踪/Map呈现待实机。实际Map采集36点×两技能72例、其中10例任务入包/Ready/物品通知/防重通过；普通怪物缺口拒绝组通过，跨进程采集及真实动作待验。追踪物品绑定模型修前失败修后通过，相关库存协议组通过；新五服务单角色准确羚羊血槽位S52719数量1/2及PMS1/2收包通过，真实追踪UI待实机。重测依赖／离线防护／持久防重开发PG最小组通过；实际角色经验、货币、库存未变，8文件reuse／必要编译完成。回收列表914/919校验不代表完整任务率；5条资料缺口、额外仓库、隐藏脚本依赖、重测重登接取／连续交付、工具时钟／中断及UI待实机／集中测试 |
| 普通商店/商城 | [商业模块](../modules/commerce.md)；普通Game内存购买与严格Archive订单/领取分开，运营目录/额度在PG；[现代商城领取入口漏接](../history/implementation/items/item-mall-claim-modern-entry-gap-20261016.md)已定位，尚未修复 | 有百人普通购买/跨图/最终资产证据；10-16实机商城领取反复99：World仍查旧本地ZoneSession，未进入领取事务，暂存仍1项；本次只定位，未更新/重启。严格Claim/周期额度/丢ACK与真实界面仍须各自验证 |
| 聊天/GM | [聊天](../modules/chat.md)、[GM](../modules/gm.md)；v2 五服务管理入口已配套[部署](../history/deployments/gm-five-service-management-20261016.md)，最新增加[通用任务重测](../history/implementation/quests/gm-quest-retest-20261016.md)，角色详情可预览／执行，经Game→Archive事务及持久操作单防重；五服务和GM已更新，角色191实际执行成功 | 重测开发PG最小组及HTTP实操作通过、保留资产已核；页面交互／重登玩法待实机，其它[功能待集中测试](../history/implementation/tools/gm-five-service-management-20261016.md)。发物Unknown恢复、配置改值／重载、非空在线表现及崩溃恢复组合仍待验，普通聊天不承诺可靠已读 |
| 源神 | [源神说明](../modules/eidolon.md)；C13189已接Game账号/编队资格与Map共同操作，S2962/S554成功状态、AOI演员、替换/收起/碰撞跟随及准确owner退休；[本轮记录](../history/implementation/character/eidolon-summon-20261016.md) | 必要Game/Map编译、轻量静态检查；新增测试待集中执行，未部署/实机；拥有/编队初始同步、完整召唤门、战斗/守护及真实洗炼池仍有边界，C表候选不当准确S端定义 |
| 生活/坐骑等 | [模块说明](../modules/life-and-mounts.md)；10-16驾驶位上下骑、公共效果/速度、模型发布、战斗/死亡/期限/装备解除源码已接五服务；增量编译及21文件复用/字段检查通过，Node11命名迁移完成；[完整五服务已部署并Ready](../history/deployments/mount-full-fleet-deployment-20261016.md) | 新增骑乘用例待集中测试，未实机验收；多人出生/后来可见、共乘、特殊参数、水域门和养成未闭合；钓鱼/烹饪/考古及社交共享资产范围不变 |

## 当前验证原则

普通开发仅必要增量编译和修改文件检查，功能/并发/压力/恢复由用户安排集中测试；实际故障只最小复现。已有有效结果按范围复用，新源码、运行构建及实机分别记录，不把旧日志当前化。优先解决战斗/移动流畅和真实依赖隔离，保留正常资产顺序/防重与共同完成。

运行身份、PID、DLL/hash、精确指标、旧失败和恢复现场只放原模块/部署/验证记录；本页不维护活进程证明、不追加部署流水。源码晚于发布的部分继续待验，不通过文档整理擅自运行测试、迁移或重启。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/status.md)，不继续作为当前执行步骤。
