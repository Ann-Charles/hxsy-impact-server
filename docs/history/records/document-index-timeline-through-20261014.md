# 文档索引变更流水快照（截至2026-10-14）

本页保存三层导航整理前的变更流水，供追溯当时的源码、验证及运行记录。历史文字中的“当前”“最新”“未部署”、数字和PID只属于记录阶段；现行约定与模块状态分别以 [文档导航](../snapshots/20261016/docs-README.md)、[状态页](../snapshots/20261016/project/status.md) 为准。原报告及Impact/V15证据均保留。

来源为 `work/tmp/doc-three-layer-20261014/preimages.json` 中的整理前快照。按节标题提取，不依赖固定行号；仅调整历史页的标题层级及相对链接，未把旧结论改写成新验收结果。完整分类入口见 [catalog.md](../snapshots/20261016/catalog.md)。

## 来源一：docs/README.md 原变更流水

范围：原标题起，至 `## 按用途查阅` 之前。

### 文档导航

文档维护：[架构方向更新与过期文档清理](../implementation/tools/documentation-direction-cleanup-20261014.md)，旧计划已归档、当前入口统一，实证与历史验证保留。

当前架构与部署：[Gateway/Login/Game/Map/Archive 五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 是唯一现行架构入口，覆盖职责、路由、跨域共同完成、故障退休与独立部署；五服务实施和验收另行安排。

架构参考：[AzerothCore 源码研究与 HXSY 借鉴边界](../research/azerothcore/azerothcore-architecture-study-20261014.md)。固定源码提交与机制证据保留，按最新五服务方案选取可复用做法；WoW协议、字段和数值不替代Impact证据。旧计划集中在 [历史方案目录](../README.md)。

2026-10-14 14:32：[MMO接线测试部署](../validation/mmo-pipeline-test-deployment-20261014.md)：24个相关组最终通过，Game PID18796、端口/health正常。10人协议短测通过，百人200次退出一致；同图延迟和隔离窗口仍待确认，压力早于末次修复，不等于最终DLL或实机验收。下列接线状态保留首次交付边界。

底层实施记录（历史批次）：[角色入口、场景提交与连接流水](../implementation/services/mmo-entry-scene-connection-20261014.md)、[角色续段](../implementation/services/mmo-character-entry-scheduler-20261014.md)、[共同场景提交](../implementation/services/mmo-scene-commit-foundation-20261014.md)、[连接队列](../implementation/services/mmo-connection-pipeline-20261014.md) 保留实现与当时验证。后续 [PG执行](../implementation/services/archive-pg-execution-20261014.md)、[角色存储边界](../implementation/services/archive-character-storage-boundary-20261014.md)、[IPC与管理](../implementation/services/mmo-archive-ipc-client-20261014.md) 已有源码；不再用 [首批基础](../implementation/services/mmo-foundation-first-batch-20261014.md)、[协议](../implementation/services/persistence-contract-foundation-20261014.md)、[宿主](../implementation/services/archive-host-foundation-20261014.md) 的仅握手边界描述当前状态。五服务迁移、最新运行切换与集中验收仍须各自记录。

技能字段：[10月14日剩余27列续查](../implementation/combat/skill-fields-remaining27-20261014.md)：54文本宏12入库、69扩大客户端依赖用途并兼容旧名，60确认/1键/26缺口；范围按阶段补10/12消费者，76仍保留缺口。TCP探测默认10秒和阶段耗时日志已接，最小传输验证通过；未部署，服务端测试待集中。

技能字段：[C_Spell续查与41列缺口](../implementation/combat/skill-field-followup-20261013.md)。新确认并入库原9/15/35/36/46，最新45列语义确认、1列技能ID、41列待确认；读取接线/资料工具编译、7文件及资料库语义检查通过，测试待集中，未部署。

任务卡接取：[开窗后NPC关闭回包回归修复](../validation/quest-card-native-close-regression-20261013.md)，2026-10-13 23:00已更新PID38600，开发PG单项最小复现通过，实际窗口待重连核对。

2026-10-13：[怪物Debuff刷新缓存残留](../implementation/combat/debuff-native-cache-refresh-20261013.md)：当前Impact MCP确认负actor追加/首条删除、多来源重复键不刷新；公共原生槽替换及存活索引重建已更新PID24028，旧客户端需完全重开，实机待核对。

2026-10-13：[IDA MCP局域网地址](../snapshots/20261016/project/ida-mcp-endpoints.md)：主机改为192.168.1.9，沿用Impact13336、V15 Zone13338/Mission13339；辅助入口适配已完成，当日三个端点握手及健康读取通过。每次开始分析仍须预检并核对完整样本哈希，历史证据保留。

2026-10-13：[角色面板造型更换](../snapshots/20261016/protocols/character-appearance.18.0.1.58.md)：补能力65、C13726和S38006，范围读取当前参数，外观与体型资格走公共资产接纳/后台保存；增量编译和15文件复用检查通过，未部署，待集中测试与实机。

2026-10-13：[普通道具与开箱内存处理](../implementation/items/ordinary-item-memory-async-20261013.md)：恢复/角色币值/箱包、自身效果/施法、工具/副职业重置/时装附魔统一提案；钱物/CD/任务与实际效果同批，固定随机与流式容量拒绝，生命周期不等刷盘。必要编译0警告/错误、35生产文件复用检查通过，待集中测试、未部署，无新结构升级。

2026-10-13 19:33：[进场失败与离场Debuff修复更新](../deployments/inventory-entry-fix-deployment-20261013.md)：最终PID35452，完整构建/依赖一致、四端口/health ready；复用已有故障最小验证，未追加测试，实机待重连。

2026-10-13：[换装冻结保存失败导致进场卡住](../implementation/scene/scene-entry-frozen-inventory-save-20261013.md)：资产批次补通用完整库存保存、循环移动及强化/品质/附魔，角色退出再加载PG最小复现通过；同日19:33已部署，见[运行更新](../deployments/inventory-entry-fix-deployment-20261013.md)。客户端进场仍待重连确认，不将失败批次未保存的换装视为已恢复。

2026-10-13 19:09：[角色内存处理运行升级](../deployments/ordinary-module-memory-deployment-20261013.md)：资产模块显式升级已提交、公共注释缺失已修复，完整构建/依赖启动PID24228，四端口/health/哈希确认；未执行测试，原待测点保留。

2026-10-13：[换装、强化和任务统一内存处理](../implementation/services/ordinary-module-memory-20261013.md)：公共角色提案、固定异步批次、属性预编译后原子接纳、任务奖励与普通掉落合批，保留顺序/原子性/防重；生产编译0警告/错误、56生产文件复用检查通过。同日19:09资产模块结构升级及部署已完成，见[运行升级记录](../deployments/ordinary-module-memory-deployment-20261013.md)，功能与多人压力仍待集中测试。

2026-10-13：[任务内存提案与统一异步保存](../implementation/quests/quest-memory-async-persistence-20261013.md)：任务接取/计数/交付/道具交接、死亡任务奖励与普通掉落同批，场景outbox/效果投影及快捷栏共享角色版本；27文件复用静态检查通过，统一编译见上方集成记录、业务待集中测试，未升级库或部署。

2026-10-13：[百人压力后的普通异步保存优化](../validation/async-persistence-pressure-optimization-20261013.md)：5秒候选合并、角色保留预算、后台排队/尝试期限分离、PG共享借用与纯请求取消Flush；原子性/归属/版本/防重保留。生产编译0警告/错误、13生产文件复用及18源文件轻量检查通过，集中测试待跑，未部署，不宣称延迟已降低。

2026-10-13：[V15 Mission保存消费链](../research/v15/v15-mission-persistence-consumer-20261013.md)：角色缓存与同角色延迟事件合并、配置周期、按World PG长连接/串行PQexec、普通购买即时确认与新增物品INSERT；失败清脏/断线停Zone等边界单列，未改业务。

2026-10-13：[V15实时玩法与存档交接借鉴](../research/v15/v15-gameplay-persistence-reference-20261013.md)：独立MCP复核事件循环、Mission输出交接、金币先内存/通知后局部保存；连接/线程数与消费确认尚未读清，未改业务或部署。

2026-10-13：[集中回归与10/50/100人协议压力](../validation/concentrated-mmo-regression-20261013.md)：274组225通过/49失败，PG功能28组通过；百人后台保存饱和、普通入口隐式排空及退出超时已记录。[完整未通过清单](../validation/concentrated-mmo-regression-failures-20261013.md)，本轮未部署。

2026-10-13 14:00：[圣剑/影舞施放被装备事件阻断](../implementation/combat/holy-equipment-refusal-20261013.md)：3002固定HP子族补接，真实装备资格及回血最小复现通过，PID2676已更新且健康，实机待复测。

2026-10-13：[施法者离场后目标效果到期修复](../implementation/combat/combat-effect-departed-caster-expiry-20261013.md)：旧来源离场不再冻结目标计时，剩余效果正常到期并回收属性/图标；最小故障复现、编译及两文件检查通过，多人 TCP/实机待集中测试，未部署。

2026-10-13：[货币奖励消耗品](../implementation/items/item-currencies-20261013.md)：246候选中57种源码资格（20可批量），商城币/普通神域余额复用公共事务、施用与CD；LP期限、神域积分累计和独立账号钱包仍有缺口，编译/10文件检查完成，待集中测试，未部署。

客户端聊天历史：[每个分页最近100条、战斗消息共用容量及清理边界](../research/impact/client-chat-retention-20261013.md)，当前Impact MCP与C_Parameter1417确认。

2026-10-13：[奖励频道与原生物品获得 UI](../implementation/quests/reward-channel-pickup-ui-20261013.md)：公共正净入包统一频道/弹窗、拾取去重、只读任务投影不推进库存基线；MCP及生产编译/5文件静态检查完成，未部署、待集中测试。

2026-10-13：[在线HP内存化与退出保存](../implementation/services/online-hp-memory-only-20261013.md)：取消在线HP写入及隐式HP屏障，复活/GM血量走内存，长期复活结果共同异步保存；退出准确代次与回执不变。生产编译及35文件检查通过，待集中测试，未部署。[普通玩法异步保存约定](../snapshots/20261016/project/async-gameplay-persistence-policy-20261013.md)中的其余资产屏障/背压仍待处理。

2026-10-13：[奖励等待、GM定位与资产/HP公平保存](../implementation/services/cross-character-fair-persistence-20261013.md)：等待移出工作者，角色FIFO与短锁重排共用入口；必要编译/15文件检查通过，待集中测试，未部署。

2026-10-13：[基础背包整理](../implementation/items/inventory-organization-20261013.md)：C498兼容合堆、稳定收拢空位与S59616原生完成接入；编译/7文件检查和故障最小组件复现通过，PG/会话/实机待集中测试，未部署。

2026-10-13：[礼包普通物品与混合装备奖励](../implementation/items/item-gift-bundles-20261013.md)：装备箱公共入口扩展静态物品，完整预检、同事务扣包及公共合堆/拆堆/满包回滚；编译/5文件检查完成，待集中测试，未部署。

2026-10-13：[坐骑资料、骑乘协议与业务边界](../implementation/scene/mount-system-research-20261013.md)：C29313上/下骑、S38006模型/共乘列表，1232条骑乘效果静态关联及资料缺口；[V15状态机参考](../research/v15/v15-mount-state-reconstruction-20261013.md)。仅研究与注解，未接业务/部署/实机验收。

2026-10-13：[时装属性、洗炼与附魔接入](../implementation/items/costume-attributes-reroll-enchant-20261013.md)、[当前协议与状态](../snapshots/20261016/protocols/costume-abilities.18.0.1.58.md)：补group1固定属性、C56951/S50873洗炼候选及五方案、C21783目标附魔与DataItem两组记录。覆盖/升级策略保留候选边界，待集中测试，未部署。

翔天术／急降：[效果层接入](../implementation/combat/player-glide-dive-effects-20261013.md)已补通用主动飞行、急降和来源清理；任务授予及kind13按键入口待接，新增场景待集中测试、未部署。前批[实现研究](../implementation/combat/player-glide-dive-research-20261013.md)保留输入与样本证据。

2026-10-13：[一般属性Buff药剂接入](../implementation/items/item-attribute-buffs-20261013.md)：SelfBuff复用公共属性/Buff、扣物与CD事务，纯属性药剂无需场景事件；必要编译与8文件静态检查通过，待集中测试，未部署。

2026-10-13：[生活技能RMI与静态资料盘点](../implementation/character/life-skills-rmi-static-survey-20261013.md)：定位18种当前直接相关消息及候选，涵盖钓鱼、烹饪、考古与共用制造；6张重点表及生涯建议/公共资料边界，未改业务或部署。

2026-10-13：[当前道具使用入口覆盖率](../implementation/items/item-use-coverage-20261013.md)：运行版本完整资料/路由资格149/14685（1.01%），含130种消费与19种重复使用候选；不是实机通过率，专属强化流程另计。

战斗计算：[重点漏算修复](../implementation/combat/combat-priority-fixes-20261013.md)：攻防快照、怪物Buff/健康效果、Fury、数值域及直接物理技能公共执行接线；编译/18文件检查通过，未部署、待集中测试。完整盘点及未映射宏/字段见[技能覆盖审查](../validation/combat-calculation-skill-coverage-review-20261013.md)。

武器专精：[资料、协议及业务接线](../implementation/combat/weapon-expert-integration-20261013.md)。18列语义已入库；选择/加点/重置、角色资产、击杀经验、属性/面板、技能替换和恢复已接入。特殊宏缺口明确拒绝，未部署，待集中测试；[当前包格式](../snapshots/20261016/protocols/weapon-expert.18.0.1.58.md)。

2026-10-13：[套装资料与统一属性贡献](../implementation/items/equipment-set-attributes-20261013.md)：591套成员与逐档来源接线、当前字段迁移及未知宏诊断，待集中测试，未部署。

2026-10-13：[套装攻击触发补接](../implementation/items/equipment-set-attack-trigger-completion-20261013.md)：事件资格100/102，常驻及事件完整资格98/102，21种直接宏/120槽可编译；反伤、消耗及通用子效果接线，队伍/字段/2185缺口明确，待集中测试，未部署。

2026-10-13：[无尽幻象触发](../implementation/items/equipment-illusion-trigger-20261013.md)：V15确认事件类型组/优先级投影，按当前源值接入公共互斥冷却及首次暴击；事件101/102、常驻+事件99/102。当前原生消费者仍待证，编译/5文件检查通过，夹具待集中，未部署。

圣剑：[圣焰地面表现修正](../implementation/combat/holy-ground-field-presentation-20261012.md)，2026-10-13 08:37更新PID8624；S18972候选实机失败，改接S35255原生领域贴地/寿命。编译、4文件reuse与单项故障复现通过，未跑全量回归，画面待实机；晚连接/提前取消有协议缺口。圣雷接力已有用户成功反馈。

太刀：[我流循环与动作收尾](../implementation/combat/tachi-keeping-loop-evidence-20261013.md)、[免命中顿帧入口](../implementation/combat/tachi-keeping-native-hit-stop-20261013.md)、[暗牙突并行动作](../implementation/combat/tachi-dash-concurrent-action-20261013.md)及[整类接入](../implementation/combat/tachi-skill-integration-20261012.md)。21:47版我流实机仍停顿，V15通知/当前表与KF原件续查已记录，原生循环或无停顿续播入口未闭合，未修好，本轮无新部署；暗牙突动作获用户确认。

手里剑2026-10-13：[风遁持续风场高度修正](../implementation/combat/shuriken-ground-height-20261013.md)。复用公共S35255原生Shape14地形采样，实际运行PID8624已包含贴地出口；风遁最小发包、必要编译及3文件reuse通过，画面待用户重新施放核验。

GM新增[服务端编译、部署与重启界面](../implementation/tools/gm-server-management-20261012.md)：源码与必要编译完成，实际操作待集中测试，未部署。

角色位置保存最新约定见[退出时保存](../implementation/character/character-location-exit-only-20261012.md)：取消移动5秒写库，保留下线/断连保存，待集中测试、未部署。

死亡奖励最新处理见[内存接纳与后台保存](../implementation/quests/death-reward-memory-admission-20261012.md)：新死亡不写意图日志、不等待刷盘，旧日志恢复兼容保留；新增路径待集中测试、未部署。

普通聊天：[移除事务/会话门、有界独立投递及允许丢失的边界](../implementation/character/chat-lock-decoupling-20261012.md)。服务端增量编译和静态检查，回归待集中测试。

任务查询：[事件／刷新批量事实与事务回执复用](../implementation/quests/quest-query-batching-20261012.md)，含1／10任务SQLite及PG命令计数对照、直接链路验证与剩余重复查询；未部署。

数据库备注：[共用PG业务/商城表与字段中文说明](../implementation/tools/postgres-schema-comments-20261012.md)，已直接补充当前schema的52表、2视图及334字段。

角色业务库：[核心字段关系化、旧数据迁移及读写入口](../implementation/character/character-core-relational-storage-20261012.md)。

开发角色：[全职业85级角色与装备、时装准备](../implementation/character/development-profession-roster-20261012.md)。

当前运行：[14:37药剂内存恢复与战斗输入修复部署](../implementation/combat/combat-recovery-memory-20261012.md)，PID33540，四端口/health正常；前批[13:51完整部署](../deployments/asset-runtime-deployment-20261012.md)和[14:21战斗位移更新](../implementation/combat/player-skill-cast-movement-20261012.md)保留历史身份。

任务即时目标：[异步资产的内存投影、迟到回执与原子交付重验](../implementation/quests/quest-live-assets-projection-20261012.md)，九组定向和11生产文件reuse通过；未部署，严格提交I/O与任务专属掉落仍保留原边界。

任务与异步资产：[兼容审查](../validation/quest-deferred-assets-compatibility-audit-20261012.md)保留基线；后续[死亡奖励交叉修复](../implementation/quests/death-reward-async-overlap-20261012.md)已移出自动观察的门内等待，并核对收尾进入的即时目标投影；其他严格回调按任务模块记录，未部署。

普通战斗资产：[耗材、耐久、怪物成长、落地与拾取的内存处理和异步保存](../implementation/combat/combat-memory-assets-20261012.md)；13组定向验证及20生产文件reuse通过，PG WAL与尚缺统一应用WAL分开说明，未部署。

V15调度参考：[实际事件循环、存档输出队列与锁证据](../research/v15/v15-event-loop-database-locking-20261012.md)，区分串行游戏事件、底层原子同步和未读取的数据库端锁；未改当前实现。

共用锁：[跨职责持锁I/O审查](../validation/cross-responsibility-lock-audit-20261012.md)是改造前基线；后续[角色资产与普通购买实现](../implementation/services/character-assets-memory-shop-20261012.md)已移除商店持锁PG回调，其他类别仍按对应模块记录核对。

死亡奖励：[后台持久化与异步资产交叉核对](../implementation/quests/death-reward-async-overlap-20261012.md)，修复负责人更换恢复、任务刷新和死亡消费者顺序，19组定向及29个相关生产文件reuse通过，新增投影交叉后复验三个直接组，未部署；[PG往返收敛](../implementation/quests/death-reward-pg-roundtrips-20261012.md)为前批记录。

任务事件：[提交后通知、取消空闲与等待期数据库轮询](../implementation/quests/quest-event-notifications-20261012.md)，源码改造，尚未部署。前批[访问审计](../validation/quest-postgres-access-audit-20261012.md)保留其他重复查询热点。

数据库现行约定：[普通异步保存与在线HP内存](../snapshots/20261016/project/async-gameplay-persistence-policy-20261013.md) · [持久化分级](../snapshots/20261016/project/high-value-event-persistence-contract.md) · [公共复用契约](../snapshots/20261016/project/server-reuse-contract.md) · [数据库操作问题](../implementation/tools/database-operation-issues-20261012.md)。早期设计和已完成迁库计划见 [历史方案](../README.md)；[首批资产/版本与普通购买](../implementation/services/character-assets-memory-shop-20261012.md) 保留当时实施证据。

PG登录与移动延迟：[合并初始化及场景掉落投影](../implementation/tools/postgres-login-ground-optimization-20261011.md)，源码/9组定向验证完成；后续[10月12日运行更新](../implementation/combat/combat-equipment-snapshot-20261012.md)包含该批改动，整体实机收益待测。

业务写入优化：[Fury临时属性、经验与死亡批次、掉落维护和位置去重](../implementation/services/business-high-frequency-write-optimization-20261011.md)，源码/定向验证交付；该批交付时未部署，后续运行更新见上方10月12日记录，未做多人容量验收。

数据库运行：[PG业务/商城迁移与切换](../deployments/postgres-runtime-cutover-20261011.md)，静态Catalog保留SQLite。

数据库迁移历史与约束：[PostgreSQL 迁移计划](../architecture/postgresql-migration-plan-20261011.md)及[公共连接池／事务与库存／货币并发首批](../implementation/tools/postgres-foundation-assets-20261011.md)。独立 PG 18.4基础验证通过；后续运行迁移和切换已完成，见上方最新记录。

SQLite 频繁访问：[除实时血量外的 Buff 重写、战斗资源事务、逐击杀结算及只读入口写锁审计](../validation/sqlite-high-frequency-write-audit-20261011.md)。频率为源码触发条件，运行吞吐尚未测量。

道具字段2026-10-11：[模板期限、价格、类型参数、攻击属性、提示参数及40组NPC商品槽](../implementation/items/item-field-semantics-20261011.md)；108列物理改名，保留未知编号及具体缺口。

道具主表续追：[剩余27列逐项证据、15个新语义与30列物理改名](../implementation/items/item-main-fields-remaining-20261011.md)。模型、目标距离、攻速、附加属性、修理价格、圣能引用、位阶和聊天链接已具名；各主表剩12列待验证。

任务字段：[当前消费者续追与正式列名迁移](../implementation/quests/quest-field-consumers-20261011.md)：最新新增30列，主表剩9列、相关表剩15列待确认；字典、导入、原子迁移与全部相关源行验证同步。

2026-10-11：[任务传送、源神阶段奖励、体型事件及3243场景阻断](../implementation/quests/quest-transfer-eidolon-gender-20261011.md)。


普通玩家聊天：[纯文本接入、频道过滤、双连接密语及定向验证](../implementation/character/chat-player-implementation-20261011.md)；[五类具名通知、奖励提示与原生伤害日志](../implementation/combat/notification-routing-20261011.md)。成员业务与实机/部署边界单独记录。

任务交付升级断线、最终属性回执与同类回归见[升级交付断线修复](../implementation/quests/quest-turnin-growth-disconnect-20261011.md)。
任务装备/特殊单件奖励、升级至后续窗口与阻断提示见[奖励衔接公共链](../implementation/quests/quest-reward-chain-20261011.md)。

聊天频道：[20项过滤与输入通路](../implementation/character/chat-channel-routing-20261011.md) · [普通玩家回包研究](../implementation/character/chat-player-receive-20261011.md) · [Impact包体与接收链](../snapshots/20261016/protocols/chat-messages.18.0.1.58.md) · [本地广播与跨服设计](../snapshots/20261016/project/chat-routing-policy.md)。当前协议为静态确认；用户要求路由自行定义，尚未实现或实机验收。

采集、任务掉落自动入包与物品目标部分数量同步见[公共采集与库存进度](../implementation/quests/quest-gather-inventory-progress-20261011.md)。
采集边距、弯腰准备动作、完成/中断状态和重复点击修复见[采集动作链](../implementation/quests/quest-gather-motion-20261011.md)。
NPC转交/领取任务物品、同事务扣物入包、PMS3/4和完整3240/1079 TCP见[任务物品公共转交](../implementation/quests/quest-npc-item-transfer-families-20261011.md)。

掉落、商城、场景可见/同步、任务与打怪经验倍率及GM编辑见[运营配置与统一热重载](../implementation/tools/server-runtime-configuration-20261011.md)。

冒险百科：[本地定义与初始化能力](../implementation/character/adventure-encyclopedia-data-20261011.md) · [神域/金色点数消费](../implementation/character/adventure-encyclopedia-exchange-20261012.md)。累计19列语义名，C33329已接公共扣币/扣材料/入包事务；上下文和实例缺口按类别诊断。兑换源码编译及轻量检查通过，待集中测试，未部署。

查阅当前支持范围先看[当前状态](../snapshots/20261016/project/status.md)，查某个模块使用下面的入口；
查全部文件使用[完整文档目录](../snapshots/20261016/catalog.md)，逐篇变更与保留理由见[最新整理记录](project/documentation-review-20261012.md)。根入口见[项目 README](../snapshots/20261016/workspace-README.md)。

当前职责与协作方式见[模块分工与协作策略](../snapshots/20261016/project/module-ownership.md)：问题及交叉冲突自行解决，作者直接维护结果和必要入口，不靠聊天往返推进。功能交付只验证对应模块及直接受影响链路，全量检查仅在用户明确要求时执行。

## 来源二：docs/catalog.md 原变更流水

范围：原标题起，至 `## 分类索引` 之前。

### 完整文档目录

2026-10-14：[架构文档清理](../implementation/tools/documentation-direction-cleanup-20261014.md)：四份过期计划移入历史目录、13份实施/审计记录加阶段标记；AzerothCore参考与五服务方案成为当前入口，更新约定和引用，不改变业务与运行服务。

当前架构：[五服务拆分与独立部署方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为唯一现行架构入口，参考对象为 [AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)。五服务职责、权威、跨域共同完成、故障与发布边界已记录，迁移和验收另行安排；旧方案集中见 [历史目录](../README.md)。

2026-10-14：[AzerothCore 架构源码研究](../research/azerothcore/azerothcore-architecture-study-20261014.md)：固定源码提交，记录authserver/worldserver、执行上下文、地图/AOI、AI/脚本与存档机制；作为当前架构参考，HXSY采用边界以五服务方案为准，源码研究不等于移植或运行验证。

2026-10-14 14:32：[MMO接线测试部署](../validation/mmo-pipeline-test-deployment-20261014.md)：24个相关组最终通过，已部署Game PID18796、端口/health正常。10人短测通过，百人200次退出一致，同图延迟和隔离短窗口保持待确认；压力数据早于末次修复，不当作最终DLL百人验收。下列接线条目为首次交付记录。

2026-10-14：[MMO角色入口、场景提交与连接流水](../implementation/services/mmo-entry-scene-connection-20261014.md)：[续段调度](../implementation/services/mmo-character-entry-scheduler-20261014.md)、[共同场景提交](../implementation/services/mmo-scene-commit-foundation-20261014.md)、[连接单读/单writer](../implementation/services/mmo-connection-pipeline-20261014.md)已接源码，角色跨来源/跨CPU与Storage lane保序，固定效果/最新HP合并、可靠批次/生命周期前缀排空。只生产编译/修改文件检查，待集中测试，未部署或迁PG；同角色独立scene依赖、复杂计算及P5/P6仍待后续。

2026-10-14历史首批：[MMO公共基础](../implementation/services/mmo-foundation-first-batch-20261014.md) 保留角色调度、资产授权、固定批次/hash及独立Archive宿主的当时交付范围；其“PG执行未接”已被后续 [PG执行](../implementation/services/archive-pg-execution-20261014.md)、[角色边界](../implementation/services/archive-character-storage-boundary-20261014.md) 和 [IPC](../implementation/services/mmo-archive-ipc-client-20261014.md) 源码记录补充。不同批次验证不互相替代，不把五服务方案或源码当部署完成。

2026-10-14：[角色命令与迁移授权](../implementation/character/character-command-foundation-20261014.md)、[共享存档协议](../implementation/services/persistence-contract-foundation-20261014.md)、[Archive宿主基础](../implementation/services/archive-host-foundation-20261014.md)：模块实现、边界及待集中测试点分别记录，不将排队/内存接纳或握手冒充PG提交。

2026-10-14：[C_Spell剩余27列续查](../implementation/combat/skill-fields-remaining27-20261014.md)：54文本宏12、69依赖用途扩名及旧名兼容，60确认/1键/26缺口；范围新增impact10/12，76追至Tooltip参数。TCP3秒探测误归为握手超时已纠正，独立10秒/阶段日志和最小传输验证通过，未部署、服务端测试待集中。

2026-10-13：[C_Spell字段续查](../implementation/combat/skill-field-followup-20261013.md)：执行视觉变体/投射资源、形态掩码、施法所需物品、目标重复视觉时间窗5列已物理改名，45确认/1键/41缺口。当前Impact MCP证据、范围分模式边界与暴击/关联技能未确认项；编译/7文件及DB检查通过，待集中测试，未部署。

2026-10-13 23:00：[任务卡开窗后关闭回包回归](../validation/quest-card-native-close-regression-20261013.md)：当前Impact UI1002/211重置已追证，按公共窗口状态阻止尾随actor0竞争关闭；开发PG内存入口最小TCP通过，已更新PID38600，四端口／health正常，未改用户任务记录。

2026-10-13：[星天球宏与职业公共链](../implementation/combat/starball-public-chain-20261013.md)、[2121/范围队友续补](../implementation/combat/starball-2121-party-followup-20261013.md)：17种局部入口不变，新增固定仇恨候选、当前20/25队友范围及公共内存恢复；免控生产、原生组队/PVP仍有缺口。生产编译和13文件检查通过，测试待集中，本次未部署。

2026-10-13：[暗牙突残留与通用原生Buff缓存平衡](../implementation/combat/debuff-native-cache-refresh-20261013.md)：补上一批服务端Clock修复遗漏的客户端缓存路径，负actor/多来源刷新和存活来源重建先删再加；最小故障模型通过，已更新PID24028，实机待核对。

2026-10-13：[IDA MCP当前端点约定](../snapshots/20261016/project/ida-mcp-endpoints.md)：用户指定局域网192.168.1.9；现行约定已更新，端口映射沿用、模块/连接待核验，现有脚本host限制明确记录。

2026-10-13：[角色面板重新捏人](../snapshots/20261016/protocols/character-appearance.18.0.1.58.md)：开关、提交解析、当前资料范围、自身模型刷新及外观统一资产保存已接；不涉及另一条换装保存故障，未部署，待集中测试及实机。

2026-10-13：[普通道具和开箱统一角色内存入口](../implementation/items/ordinary-item-memory-async-20261013.md)：即时/施法/效果/箱包与既有特殊自用类同提案，任务Ready合并、固定结果后台保存、满包流式早拒绝及当前控制事实；生产编译0警告/错误、35文件复用检查通过，功能待集中测试，未部署。

2026-10-13 19:33：[进场卡住修复运行更新](../deployments/inventory-entry-fix-deployment-20261013.md)：最终PID35452、运行哈希与完整构建一致、6545–6548和health正常；没有新数据库升级或回归，客户端重连待核对。

2026-10-13：[角色15进场失败与库存资产保存修复](../implementation/scene/scene-entry-frozen-inventory-save-20261013.md)：真实运行日志定位旧投递校验拒绝换装，完整冻结库存保存与退出重载最小验证通过；原归属/版本保护保留，未部署。

2026-10-13 19:09：[换装、强化和任务运行升级](../deployments/ordinary-module-memory-deployment-20261013.md)：开发业务资产模块升级提交，时装/附魔/token共用注释资源，必要重编译及完整部署；PID24228、端口/health/哈希正常，未跑回归。

2026-10-13：[换装、强化和任务公共内存入口](../implementation/services/ordinary-module-memory-20261013.md)：公共提案/场景预编译/个人多币种/固定批次，旧ACK不覆盖新状态，奖励收尾无PG回退，总量及pending预算分开；生产编译0警告/错误、56生产文件复用检查通过，待集中测试、未部署，新增资产模块结构未应用。

2026-10-13：[任务统一内存提案及异步PG](../implementation/quests/quest-memory-async-persistence-20261013.md)：整类任务效果复用库存/货币/成长算法，真实死亡lease和sequence边界、防重/ACK/内部outbox token，普通死亡准入不等PG；27源文件复用检查通过，业务待集中测试，结构未应用、未部署。

2026-10-13：[普通异步保存压力续改](../validation/async-persistence-pressure-optimization-20261013.md)：角色脏状态合并/保留估算预算、临时失败同批恢复、提案接纳才消费ID、前后台弹性容量、执行预算及只读/严格请求分流；5秒为本地候选，生产编译0警告/错误、13生产文件复用与18源文件轻量检查通过，新增集中测试未运行，未部署。

2026-10-13：[V15 Mission持久化消费者](../research/v15/v15-mission-persistence-consumer-20261013.md)：13339完整样本核对及Zone13338闭合，角色缓存/周期合并、PG连接归属、同步SQL、普通购买和失败/事务边界；不是完整套件容量验收，未实施或部署。

2026-10-13：[V15百人单服参考：实时内存与保存职责](../research/v15/v15-gameplay-persistence-reference-20261013.md)：当前13338模块/完整SHA复核，Zone存档交接与金币入口汇编证据；映射当前保存屏障改进，Mission最终SQL/并发预算保留缺口。

2026-10-13：[全量服务端集中回归与多人压力](../validation/concentrated-mmo-regression-20261013.md)：274组最后结果、28组PG功能验证、10/50/100人真实加密TCP混合操作、角色行锁注入及保存池饱和；[49组未通过附表](../validation/concentrated-mmo-regression-failures-20261013.md)。没有百人性能/实机验收结论，未部署。

2026-10-13：[圣剑/影舞装备固定HP事件资格修复](../implementation/combat/holy-equipment-refusal-20261013.md)：当前42619/42620源槽证据、3002公共解码/周期与生命提交、真实装备/回血最小复现；14:00更新PID2676，实机待复测。

2026-10-13：[换角色后怪物 Debuff 不消失](../implementation/combat/combat-effect-departed-caster-expiry-20261013.md)：公共来源代次与目标到期生命周期修复，失效周期预约释放；最小故障验证通过，实机及忙保存离场待集中测试，未部署。

2026-10-13：[货币消耗品盘点及固定奖励整类接入](../implementation/items/item-currencies-20261013.md)：商城效果来源、57种固定币种奖励、施用/CD与拒绝189种原因；当前/V15证据分开，编译/静态检查和只读资格盘点完成，业务待集中测试，未部署。

2026-10-13：[客户端聊天历史容量](../research/impact/client-chat-retention-20261013.md)：当前C_Parameter1417=100，每个子窗口deque达到上限淘汰最旧消息；战斗分类共用窗口容量，在线不保留全部历史，具体切图/重登生命周期待实机。

2026-10-13：[奖励分类频道与物品获得 UI 补接](../implementation/quests/reward-channel-pickup-ui-20261013.md)：公共入包按模板净增量发送分类14及原生S31688，保持经验/金钱既有出口，修复任务展示吞库存差量；生产编译/5文件检查通过，测试项目未编译、待集中测试，未部署。

2026-10-13：[在线HP内存化与退出保存](../implementation/services/online-hp-memory-only-20261013.md)：统一HP注册/读取/写保护、移除在线HP屏障，内存复活/GM血量及共同资产批次，正常离线/停服最终回执；必要编译及35生产文件检查通过，待集中测试，未部署。[异步保存约定](../snapshots/20261016/project/async-gameplay-persistence-policy-20261013.md)记录其余资产屏障与背压差距。

2026-10-13：[奖励等待与资产/HP公平保存](../implementation/services/cross-character-fair-persistence-20261013.md)：奖励异步角色头、GM直接定位/内存状态、公共短尝试与角色FIFO；锁忙让出执行名额，保留原身份/授权/原子性。必要编译0警告/错误、15生产文件静态检查通过，待集中测试，未部署。

2026-10-13：[基础背包整理](../implementation/items/inventory-organization-20261013.md)：当前请求/完成包证据、单页公共事务合堆及稳定收拢；编译/静态检查/故障最小组件复现完成，其余待集中测试，未部署。

2026-10-13：[跨角色存储等待复核](../implementation/services/remaining-cross-character-storage-waits-20261013.md)：紧急修复后仍有资产/奖励工作者饱和、HP与资产后台容量共享及外部GM全角色等待；只读源码和配置核对，未采样、测试或修改业务代码。

2026-10-13：[坐骑系统研究](../implementation/scene/mount-system-research-20261013.md) · [当前骑乘协议](../snapshots/20261016/protocols/mounts.18.0.1.58.md) · [V15骑乘状态机](../research/v15/v15-mount-state-reconstruction-20261013.md)：穿戴与骑乘分离、宏2134/2051、模型/动作/共乘、升华/洗炼/刻印边界；未实现或部署。

2026-10-13：[多人 MMO 首批紧急修复](../implementation/services/mmo-urgent-correctness-20261013.md)：审查R01–R05、R08，周期Buff故障隔离、拾取与到期预约、HP未知提交回执、维护职责重试、奖励角色预算及连续操作年龄；只做必要编译/静态检查，待集中测试，未升级数据库或部署。

2026-10-13：[生活技能RMI与静态资料盘点](../implementation/character/life-skills-rmi-static-survey-20261013.md)：钓鱼9、烹饪2、考古1、共用3、制造通知3，共18种消息及候选；生产/等级/合成/收藏/评分/牧场资料与字段未确认范围，仅研究。

2026-10-13历史审查：[多人 MMO 全仓代码审查](../validation/mmo-code-review-20261013.md) 保留14项当时缺陷/能力缺口、处理顺序与待测点；旧框架选型是历史比较，当前架构参考与实施方向以AzerothCore研究和五服务方案为准。

2026-10-13：[战斗重点漏算修复](../implementation/combat/combat-priority-fixes-20261013.md)：R1–R6与R7直接物理技能公共接线，增量编译/18文件检查通过，未部署、待集中测试。[技能覆盖审查](../validation/combat-calculation-skill-coverage-review-20261013.md)保留21职业514定义/374直接根、31条根能力缺口（16条普通授予候选）与46个未确认字段的原始统计；副武器等缺口仍待追。

2026-10-13：[武器专精资料、协议和业务接线](../implementation/combat/weapon-expert-integration-20261013.md)：21职业/42分支/24共通定义及18列语义；选择/加点/收费重置、PG/资产、击杀经验、公共属性和技能消费者、面板及恢复已接线。部分特殊宏仍拒绝，未部署，待集中测试。

2026-10-13：[PG共享容量和静态资料首次加载隔离](../implementation/services/pool-static-isolation-20261013.md)：一个池的三类保留预算、可配置容量和关闭排空；按地图/定义键合并构建、共享索引预热。必要编译及14生产文件检查通过，待集中测试，未部署。

2026-10-13：[角色等待移出PG租约与商城余额只读](../implementation/services/cross-role-connection-wait-20261013.md)。严格资产写先角色预约/排空再租连接，避免A排队请求耗尽共享容量；保留原角色行锁/归属/版本/防重，商城已有钱包查询不再拿账号写锁。必要编译和33生产文件检查通过，待集中测试，未部署。

2026-10-13：[登录器准备脚本诊断与宿主修复](../implementation/tools/launcher-preparation-diagnostics-20261013.md)：优先PowerShell7、保留脚本错误日志；修复构建与最小启动调用成功，旧窗口替换被自动审批阻止，独立新版本待用户打开。

2026-10-13：[圣焰关联领域的地面表现](../implementation/combat/holy-ground-field-presentation-20261012.md)：S18972/Z=0候选实机失败，改接S35255/140473880 shape14地形查询与原49寿命；08:37更新PID8624，编译、4文件reuse、单项故障复现及健康通过，画面待实机，晚连接/提前取消仍待研究。

2026-10-13：[太刀/普攻装备资格阻断修复](../implementation/combat/tachi-equipment-refusal-20261013.md)：日志拒绝source-equipment-effects-not-qualified，套装头误读文字、2148受物理暴击事件漏接；实际角色15装备未消费数2→0，编译、9文件检查及触发/到期/20秒内冷却最小复现通过，12:51部署PID13180，待实机/集中测试。此前[出招通知回退记录](../validation/tachi-animation-regression-20261013.md)保留。

2026-10-12：[我流0.1秒CD的客户端取整证据与截断适配](../implementation/combat/tachi-cooldown-truncation-20261012.md)：S16863冷却字段消费链0x140436E50→0x14054C3A0→0x140C42DD0，非零原样采用、零走0x14053BA30且经`(int)`截断；定位服务端`Round(AwayFromZero)`把0.8抬成1导致52409常驻0.1秒，改为`Truncate`并扩S3857归零条件。0警告/0错误、2文件reuse通过，已部署PID34104（6545–6548及health ready），按住连放待实机。

2026-10-13：[我流零冷却、居合斩短按与刀气修复](../implementation/combat/tachi-input-projectile-followup-20261013.md)：当前C59811直接释放bit0输入证据、shape1默认动作刀气消费分支、持续动作CD跳过/清除。01:57部署PID8180，必要编译、6文件reuse及最小通知复现通过，待实机/集中测试。此前[暗牙突与我流专项修复](../implementation/combat/tachi-two-skill-keeping-20261012.md)及[整类接入](../implementation/combat/tachi-skill-integration-20261012.md)保留。

手里剑2026-10-12：[无伤害/风遁续修](../implementation/combat/shuriken-damage-followup-20261012.md)。最新实机日志定位52991/2062中断父命中及52750关联风场mode5拒绝；接入2062目标属性增伤公共通道/上限、shape14关联资格、复合特效资源和2051固定移速最小值/回滚。必要编译0警告0错误、13文件静态检查和故障最小复现通过。未部署，新增场景待集中测试，实机待验。

2026-10-12：[GM服务端管理界面](../implementation/tools/gm-server-management-20261012.md)：三操作共用脚本、后台日志/编号防重、运行状态与正常退出信号；待集中测试，未部署。

2026-10-12 19:13：[完整服务端编译部署](../deployments/full-server-deployment-20261012-1913.md)：Rebuild通过后直接复制完整依赖并重启PID40584，启动状态正常，未执行测试。

2026-10-12：[资产计算、保存队列及HP轮次隔离](../implementation/services/asset-work-health-isolation-20261012.md)：角色独立门、角色FIFO与前台预留容量、HP非阻塞轮换接纳和关闭排空；必要编译/4文件检查通过，待集中测试，未部署。

2026-10-12：[商城目录、租约及活动配置解耦](../implementation/services/mall-lease-activity-decoupling-20261012.md)：公共后台快照、同事务购买验证、按角色跳过忙续租与独立调度。编译/8生产文件检查通过，仅记录集中待测，未部署。

2026-10-12：[跨职责共享锁再审查](../validation/cross-responsibility-lock-audit-20261012.md#再审查仍有a拖住无关b的入口)：商城目录锁内PG、跨角色一批续租、活动文件共享门仍有等待；分片计算、工作池与HP批屏障另列。仅源码审查，未改代码/回归/部署。


2026-10-12：[普通聊天锁拆分与可丢弃后台投递](../implementation/character/chat-lock-decoupling-20261012.md)：聊天无现有写库；移除角色/World/场景门等待，复用实时位置引用，每角色64条队列，失效/过期丢弃，保留RC4帧发送门。增量编译/静态检查，回归待集中测试，未部署。

2026-10-12：[场景存储提交、HP保存与奖励调度解耦](../implementation/scene/scene-storage-decoupling-20261012.md)：三项续批将授予/Once、目标工具、同场景传送移出场景存储长锁，公共角色预约与局部图合并，保留原事务/随机结果/防重。编译0警告/0错误、15文件检查通过，回归待集中，本聊天未部署。 Tick续批隔离跨场景调度并修正旧Lease断言，编译/文件检查通过，新入口待集中测试。

2026-10-12：[任务查询批量化与回执复用](../implementation/quests/quest-query-batching-20261012.md)：同事务事实、参数化计数批读、NPC正常候选预检、初始化／进度／列表共用快照；1／10任务SQLite与PG命令计数对照，严格重验和防重保留，未部署。

2026-10-12：[共用开发库表与字段中文备注](../implementation/tools/postgres-schema-comments-20261012.md)：PG原生COMMENT ON已补当前52表、2视图、334字段共388项，缺失0；源码嵌入定义与建库/升级入口同步，未知字段语义保留待确认。

2026-10-12：[角色核心字段关系化存储](../implementation/character/character-core-relational-storage-20261012.md)：等级/经验/职业状态、生命、点数、冒险节点、任务限制和复活点迁出JSON；15:13实际共享PG升级schema23并迁移4角色，运行PID33776，四端口及health正常，迁移核对和只读模块验证通过。

2026-10-12：[药剂内存恢复与战斗输入修复](../implementation/combat/combat-recovery-memory-20261012.md)：扣药/冷却/计划统一序号并异步保存，未知请求免资产屏障，失效奖励快照门外恢复，纯回血Buff按能力通过技能资格；七组定向和12文件reuse通过，14:37已部署PID33540，四端口/health正常。

2026-10-12：[实机战斗卡顿日志核对](../validation/combat-latency-log-review-20261012.md)：13:55–13:56确认药剂同步恢复、unknown消息资产屏障与连接顺序阻塞、奖励事务回退及恢复Buff下技能拒绝；原只读定位；后续四处修复与部署见上述药剂记录。

2026-10-12：[完整服务端部署与资产模式启用](../deployments/asset-runtime-deployment-20261012.md)：显式升级PG资产扩展，13:51启动PID19120，运行哈希、四端口与health确认；用户要求停止追加复验。

2026-10-12：[任务即时资产投影适配](../implementation/quests/quest-live-assets-projection-20261012.md)：内存库存／等级／装备／Buff目标、Revision合并、暂停角色保护、后台观察水位及同事务交付重验；九组定向、11生产文件reuse通过，未部署。

2026-10-12：[死亡奖励与异步资产交叉核对](../implementation/quests/death-reward-async-overlap-20261012.md)：负责人令牌绑定保存水位、退役/更换后回执恢复、自动观察移出门内等待及共同死亡意图；19组定向、收尾任务投影交叉后三个直接组及29个生产文件reuse通过，未部署；任务模块其他职责按其记录处理。

2026-10-12：[任务与异步角色资产兼容核对](../validation/quest-deferred-assets-compatibility-audit-20261012.md)：库存／等级目标快照、刷新写屏障、严格回调持门I/O、迟到目标版本及击杀／专属掉落顺序；仅源码审查。

2026-10-12：[普通战斗内存资产与WAL边界](../implementation/combat/combat-memory-assets-20261012.md)：角色顺序、普通耗材/耐久/怪物成长/落地/拾取后台保存、进度版本、死亡日志恢复及13组定向验证；运行未升级/未部署，统一应用WAL未实现。

2026-10-12：[V15事件循环、数据库交接与锁证据](../research/v15/v15-event-loop-database-locking-20261012.md)：13338核对ZoneServer样本，实际main派发、存档输出链表及原子指令；数据库端提交与锁仍待验证。

2026-10-12：[跨职责共用锁审查](../validation/cross-responsibility-lock-audit-20261012.md)：区分会话门、场景锁、角色行锁及HP保存/投影/发送门；记录等待范围与必要原子性，未改实现。

2026-10-12：[死亡奖励PG往返收敛](../implementation/quests/death-reward-pg-roundtrips-20261012.md)：前批事务内库存快照、批次回执与经验审计，保留防重和回滚；后续解耦与交叉修复见本页最新记录，运行更新待处理。

日期条目记录各批交付快照，不能把其中旧PID、未部署或缺口直接视为当前状态。当前入口见[状态页](../snapshots/20261016/project/status.md)，本轮清理依据见[10月12日文档整理](project/documentation-review-20261012.md)。

2026-10-12：[角色资产与普通购买首批实施](../implementation/services/character-assets-memory-shop-20261012.md)：统一入口、4逻辑分区、PG归属/版本/水位、严格屏障及内存购买/后台保存；16个不同定向组分阶段通过，未部署；百人真实PG混合负载仍待测。

2026-10-12历史方案：[单服内存资产初稿](../architecture/single-server-memory-assets-plan-20261012.md) 已退出当前架构入口，仅保留早期PG、普通购买异步、资产顺序/版本与严格事务分级的设计演进；当前方案见本页首项。

2026-10-12：[持久化分级约束](../snapshots/20261016/project/high-value-event-persistence-contract.md) · [数据库操作问题与掉落阻塞技能](../implementation/tools/database-operation-issues-20261012.md) · [战斗装备快照及运行更新](../implementation/combat/combat-equipment-snapshot-20261012.md)。

2026-10-12：[任务事件通知与取消轮询](../implementation/quests/quest-event-notifications-20261012.md)：任务／道具／到达提交后通知、空闲与等待期零事件查询、PG只读到达；源码改造，尚未部署。

2026-10-12：[任务PG高频访问审计](../validation/quest-postgres-access-audit-20261012.md)：历史热点快照；前三个P0随后已改造，逐任务发布和死亡库存重复读取仍待优化。

2026-10-11：[PG登录初始化、公共连接准备与地面掉落共享投影](../implementation/tools/postgres-login-ground-optimization-20261011.md)：只读合并、原子初始化、提交后投影及定向验证；该批交付时未部署，后续运行更新见上方10月12日记录。

2026-10-11：[业务高频写入续批](../implementation/services/business-high-frequency-write-optimization-20261011.md)：永久/临时属性分离、经验单批合并、死亡结算批次、过期维护及静止地点去重，保留事务和防重。

2026-10-11：[PG运行数据迁移与业务/商城切换](../deployments/postgres-runtime-cutover-20261011.md)：43表核对、统一事务、定向验证和回退导出。

2026-10-11历史计划：[PG迁移与切换计划](../architecture/postgresql-migration-plan-20261011.md) 已完成并归档；保留静态SQLite、驱动/SQL适配、公共事务与迁移验证的当时设计，不再作为待执行迁库任务。

2026-10-11：[PG公共连接池、事务入口与库存／货币真实并发样板](../implementation/tools/postgres-foundation-assets-20261011.md)：独立18.4测试、统一算法、防重和回滚、有界准入及测试schema清理；未迁运行数据或切换运行服。

2026-10-11：[除实时血量外的 SQLite 高频访问审计：持久 Buff 整批重写、耐久与临时属性、恢复进度、击杀回执及只读轮询写锁](../validation/sqlite-high-frequency-write-audit-20261011.md)。

2026-10-11：[道具与NPC商品字段语义、108列物理改名及原始记录不变验证](../implementation/items/item-field-semantics-20261011.md)。

2026-10-11：[道具主表剩余27列续追：15个新语义、30列物理改名、12列具体缺口](../implementation/items/item-main-fields-remaining-20261011.md)。

2026-10-11：[任务字段消费者续追：最新30列实际改名、主表剩9列/相关表剩15列及9表全100591行不变验证](../implementation/quests/quest-field-consumers-20261011.md)；[上一批48列记录](../implementation/quests/quest-field-semantics-continued-20261011.md)。

2026-10-11：[任务传送、源神阶段奖励与体型事件公共接线](../implementation/quests/quest-transfer-eidolon-gender-20261011.md)。


2026-10-11：[五类具名通知、奖励提示与原生伤害日志](../implementation/combat/notification-routing-20261011.md)。

2026-10-11：[普通玩家纯文本聊天服务端接入与定向验证](../implementation/character/chat-player-implementation-20261011.md)。

2026-10-11：[任务交付升级断线、属性回执恢复与同类TCP验证](../implementation/quests/quest-turnin-growth-disconnect-20261011.md)。
2026-10-11：[任务奖励实例、升级属性与后续任务衔接公共链](../implementation/quests/quest-reward-chain-20261011.md)。

2026-10-11：[聊天频道过滤、C52087/C49717与S23855消息通路](../implementation/character/chat-channel-routing-20261011.md)。

2026-10-11：[普通玩家回包续记](../implementation/character/chat-player-receive-20261011.md)、[World/Zone同号异构S52641及密语协议](../snapshots/20261016/protocols/chat-messages.18.0.1.58.md)、[自行定义的频道范围和跨服路由](../snapshots/20261016/project/chat-routing-policy.md)。

2026-10-11：[业务库运营配置、统一热重载、GM及经验倍率](../implementation/tools/server-runtime-configuration-20261011.md)。

2026-10-11新增：[货币、物品事务与公共状态出口整合续批](../implementation/tools/server-reuse-followup-20261011.md)。

整理日期：2026-10-09；协作策略入口增补：2026-10-10。以下保留原分类目录并增补模块分工入口；分类用于查阅，不表示实现或验收状态。目录计数是本页已登记条目数，不作为工作目录实时文件数。
模块推荐入口见[文档导航](../snapshots/20261016/docs-README.md)，当前支持范围见[当前状态](../snapshots/20261016/project/status.md)。文件名保留批次与版本信息，相同标题按文件区分。

RMI 结构化资料：[语义注解](../../protocols/rmi-semantics.18.0.1.58.json) · [工作台台账](../../protocols/rmi-workbench.18.0.1.58.json)。

GM表现预览：[光效、声音、当前角色KFM动作ID测试](../implementation/tools/gm-presentation-testing-20261010.md) · [当前S18972/S39132协议](../snapshots/20261016/protocols/gm-presentation.18.0.1.58.md)（2026-10-10完成源码与定向验证；2026-10-11经用户授权更新GM及游戏服运行，实机播放待验）。
GM资源与动作：[网页目录与统一在线预览](../implementation/tools/gm-resource-browser-20261010.md)（4715个光效引用、66个场景声音/音乐引用、四体型4576个动作；声音包未全覆盖）。
GM成长与怪物：[获得经验、绝对等级调整、按原始怪物ID召唤和指定目标击杀](../implementation/tools/gm-gameplay-commands-20261011.md)（2026-10-11源码及定向验证通过，未更新运行服）。
GM无敌：[游戏聊天开关、会话租约和统一伤害入口](../implementation/tools/gm-god-mode-20261011.md)（2026-10-11，7组定向通过，运行更新及实机验证独立记录）。

跨模块源码审查：[服务端公共入口、出口与硬编码](../validation/server-reuse-entry-exit-review-20261010.md)（2026-10-10，仅静态审查）。
授权实施：[公共入口出口整合与字段迁移](../implementation/tools/server-reuse-integration-20261010.md)（2026-10-10，定向验证与运行记录）。
装备生成：[普通品质、金装参数与词条公共入口](../implementation/items/equipment-generation-rules-20261010.md)（2026-10-10，V15候选已接入，橙装精铸独立）。
图标品质：[模板品质、旧NULL实例与公共库存出口](../implementation/items/item-icon-quality-20261011.md)（2026-10-11，九组物品定向通过，本地服已更新，实机待验）。
装备箱开启：[Lv28自选、运营随机与公共生成事务](../implementation/items/weapon-box-opening-20261010.md)（2026-10-10，七组定向通过，资料已补齐，运行服未更新）。
装备箱范围：[Lv75静态随机与武器/防具/饰品统一入口](../implementation/items/equipment-box-support-20261010.md)（2026-10-10，205条名称检索/56种普通箱可执行，静态次数候选，未部署）。

### 同来源补充：分类区原附带阶段摘要

分类表中的链接继续留在完整目录；下列附带的进展与运行摘要移至本节，避免在检索入口形成另一份状态流水。

### 分类索引前附带摘要

任务公共能力：[首批整类接入、全3391任务只读能力报告与剩余类别](../implementation/quests/quest-capability-families-20261011.md)（2026-10-11；静态预检与生命周期验证分开）。
采集与任务库存：[内置采集同类、自动入包/满包拾取、type2/type10部分数量及恢复](../implementation/quests/quest-gather-inventory-progress-20261011.md)（2026-10-11；当前36生成器×两动作，TCP与实机分别登记）。
采集动作后续：[边距、准备动作、终止释放、重复点击与同类验证](../implementation/quests/quest-gather-motion-20261011.md)（2026-10-11；36生成器×两动作，画面待实机）。
任务物品转交：[NPC送收物生产链、原子库存/PMS3/4、同类生命周期及完整3240/1079 TCP](../implementation/quests/quest-npc-item-transfer-families-20261011.md)（2026-10-11；84目标族通过不表示84完整任务，8份剩余资格缺口单列）。
任务Buff能力：[权威观察、四比较、到期反转、650同类扫描与施用/生产/回收缺口](../implementation/quests/quest-buff-observer-families-20261011.md)（2026-10-11；1183条完整静态通过不表示实机验收）。
任务Buff回收：[本人公共Runtime原子回收、奖励回滚、原生删除与重入](../implementation/quests/quest-buff-recycling-families-20261011.md)（2026-10-11；370个同类目标族通过、全任务1260条静态通过，实机独立）。

自身任务道具：[施用、2051移速、完整事件图、有限Buff重登与村医3237](../implementation/quests/quest-self-item-event-chain-20261011.md)（2026-10-11；已更新运行服，212个同类道具完整资格1个，TCP与实机验收分开）。
自身道具后续：[211种阻断分类与生产者闭包](../implementation/quests/quest-self-item-capability-families-20261011.md)（2026-10-11；图资格3/212，生成器预检1/212；公共状态/前置施法代码已验证，尚未更新运行服）。

### Impact 场景、生成器、巡逻与 AI

当前普通野怪数量及死亡补充：[S002运行查询与整类修复](../implementation/scene/scene-monster-population-s002-20261010.md)（2026-10-10，跳跳兔14只、八类94只，source-center候选及六组定向验证）。
通用地图入口：[原始地图 ID 加载、保存恢复与选人切图](../implementation/scene/scene-multi-map-admission-20261010.md)（2026-10-10，989条映射按需加载，S001/S003/S004资料验证，地图间实体隔离）。
当前怪物 AI：[通用技能候选执行与模型资料入库](../implementation/scene/monster-skill-ai-adaptation-20261011.md)（2026-10-11，按资料选技/动作/冷却/基础伤害/已映射根效果；位移及部分种类仍有缺口）。[早期不放技能核查](../implementation/scene/monster-ai-skill-gap-20261011.md)保留为PID35812历史。

同日最新：[通用跃击、击退与浮空](../implementation/scene/monster-displacement-effects-20261011.md) · [当前S44113/S47983通知](../snapshots/20261016/protocols/monster-world-effects.18.0.1.58.md)，按1802/1804/2000宏补齐，上条位移缺口为早期状态，强制位移碰撞后续见[当前地图碰撞与截停](../implementation/scene/scene-collision-adaptation-20261011.md)，动态门开关与部分种类仍有边界。

同日补充：[怪物技能准备与地板预警协议](../snapshots/20261016/protocols/monster-skill-preparation.18.0.1.58.md)，当前 S50740/S63186、原生红色形状消费者与候选准备时序；修复已知承受伤害减益错误阻断怪物出手。

### Impact 战斗、技能与属性适配

圣剑本批：[主动技能、圣能与公共领域](../implementation/combat/holy-sword-skill-20261011.md)，完整41条当前主动及内部领域定义清单、共用链路、候选决策和定向验证。
圣剑后续：[蓄力动作和专用进度条](../implementation/combat/holy-sword-preparation-20261012.md)，当前MCP协议、主技能准备／爆发动作阶段和统一取消入口。
玩家施法位移：[圣剑跃击与通用Movement阶段](../implementation/combat/player-skill-cast-movement-20261012.md)，资源前预检、一次位移、碰撞截停、普通／爆发TCP及公共重启入口。
圣剑按住／松开：[当前C44639与完成动作修复](../implementation/combat/holy-sword-held-release-20261012.md)，短按普通、能量延后消费、成功不再发中断，四组定向验证。

圣剑实机输入／弹跳：[自身施法与有序目标链](../implementation/combat/holy-centered-chain-20261012.md)，更正C41097、补原生S42606，演员实例锁定与伤害复用，4组功能及RMI定向通过。
圣剑画面续查：[爆发位移动作、范围领域及接力出招](../implementation/combat/holy-presentation-followup-20261012.md)，普通圣裁保留，爆发动作字段、范围怪物类别、DamageOnce诊断及接力链日志；必要编译与9文件reuse通过，19:31更新PID40528，待集中测试／实机。
V15圣剑控制流：[位移先于出招、范围逐对象分发和逐跳消息](../research/v15/v15-holy-control-flow-20261012.md)，13338独立样本证据与13336当前S47988映射分开；仅研究，更正此前S42606为完整接力的过强结论。
圣剑V15流程适配：[普通／爆发位移顺序、范围子效果独立提交与逐跳](../implementation/combat/holy-v15-flow-adaptation-20261012.md)，当前Impact资料／S47988接线，复用原HP、Buff及资源入口，待集中测试及实机。

周期Buff显示：[排期偏移与真实续期区分](../implementation/combat/periodic-buff-display-20261012.md)，圣念激发两个图标每秒新增的根因、共用比较修复和十次周期／到期TCP验证。

战斗访问优化：[装备内存快照与资源事务](../implementation/combat/combat-equipment-snapshot-20261012.md)，登录建缓存、变更后替换，普攻/施法/承伤装备资格不再重复读库，真正扣物和耐久提交仍原子。
2026-10-12：[装备、强化与资产重载公共读取](../implementation/items/equipment-strengthening-asset-read-reuse-20261012.md)，复用事务内状态与提交回执，保留重验/防重，编译与轻量检查通过，待集中测试。

### V15 装备、交互与奖励

- [通用怪物死亡奖励与副本经验对照](../implementation/scene/monster-death-rewards-20261010.md) · [当前地面战利品协议](../snapshots/20261016/protocols/ground-treasure.18.0.1.58.md)（2026-10-10，普通奖励/满包落地源码候选，实机pending）。

自身道具生命周期：[公共效果与生成器事件生产链](../implementation/quests/quest-item-effect-lifecycle-20261011.md)（2026-10-11；定义资格6/212、生成器预检3/212，30300/31128/30181实际链路验证，不能等同118种全通）。

自身道具后续：[效果宏与BuffCheck公共接线](../implementation/quests/quest-effect-macros-buffcheck-20261011.md)（2026-10-11；1074/1081、本人BuffCheck、空命令标记及实际叠层持久化；定义资格21/212、生成器预检9/212，32982条件链和2727完整任务TCP；前置夹具及隔离宏验证边界单独登记）。

自身道具后续：[1070召唤与生成器击杀玩家上下文](../implementation/quests/quest-summon-player-context-20261011.md)（2026-10-11；事务后出生、寿命清理、精确击杀lease及NodeGod；六种道具TCP、1105完整任务，11组直接定向；定义资格28/212、生成器预检15/212，运行PID30000，季节任务及其他前置未宣称通过）。

公共能力后续：[捕鸟模式2与特殊召唤呈现](../implementation/quests/quest-patrol-summon-presentation-20261011.md)（2026-10-11；随机点/重复点人口与重生、1070当前特效/挂点、出生后视野出口；捕鸟双物件、31373三段启用和召唤同类TCP，当前资源及夹具/模板边界分别登记）。

- [死亡奖励内存接纳与后台保存](../implementation/quests/death-reward-memory-admission-20261012.md)：新死亡无意图日志、公共资产后台保存、固定结果、防重及正常停止排空；待集中测试，未部署。
- [死亡意图日志与同场景观察者隔离](../implementation/combat/death-journal-observer-isolation-20261012.md)：同日中间方案历史记录，已由内存接纳方案替代。
- [角色位置仅在会话退出时保存](../implementation/character/character-location-exit-only-20261012.md)：移除移动时5秒checkpoint，保留下线/断连最终保存与多人内存视角；待集中测试、未部署。
- [翔天术与急降实现研究](../implementation/combat/player-glide-dive-research-20261013.md)：62048/62049当前原始定义、任务授予、C41097/C36684、S47983与V15状态机；仅研究，未实现。
- [翔天术与急降效果层接入](../implementation/combat/player-glide-dive-effects-20261013.md)：通用1997/1996、主动运动、当前物理通知与飞行来源清理；任务学习/按键入口仍待接，待集中测试、未部署。

2026-10-13：[太刀动作衔接与保持节奏](../implementation/combat/tachi-motion-cadence-20261013.md)：14:08部署PID22712，暗牙突运动动作适配、我流精确周期/到时分段/起手去重及蓄力状态发布顺序；编译、7文件检查及最小复现通过，画面待实机，满蓄力缩放入口未确认。

2026-10-13：[我流持续动作发送抖动修复](../implementation/combat/tachi-keeping-publication-20261013.md)：20:00部署PID1192；保持族按期限调度并唤醒公共发包，实际连接路径对照旧运行500/1002ms→565–568ms，40cut/一次接纳/停止/退场最小复现、编译及5文件检查通过，画面待实机。

2026-10-13：[暗牙突并行动作](../implementation/combat/tachi-dash-concurrent-action-20261013.md)：当前Impact确认完整动作排在移动后，单次S44113直接启动资料动作与E资源，省去重复出招；必要编译、10文件reuse及实际资料/连接最小复现通过，复用21:15当前部署PID24028，画面待实机。

2026-10-13：[我流原生命中停顿修复](../implementation/combat/tachi-keeping-native-hit-stop-20261013.md)：保持族显式动作从Spell flag41设置actor保持状态，跳过普通命中停顿；21:47部署PID9536，必要编译、2文件reuse及十轮/40cut/一次接纳最小复现通过，画面待实机；暗牙突动作获本轮用户反馈正确。

2026-10-13：[我流循环与动作收尾复核](../implementation/combat/tachi-keeping-loop-evidence-20261013.md)：免顿帧版实机仍停顿；V15仅续命中、当前逐轮起手，表44/45空、KF默认CLAMP，运行时循环/无停顿续播入口仍未闭合。只读研究，无新部署，我流未修好。
