# 完整文档目录

2026-10-14：[AzerothCore 属性、快照与贡献对照](../../research/azerothcore/azerothcore-attribute-snapshot-comparison-20261014.md)：属性阶段/加乘组规则/依赖重算、当前完整来源与不可变帧、HP/面板/存档边界、重绑元数据遗漏与读取推进场景，附改造顺序；纯研究，未修改业务或运行测试。

本页按需检索项目约定、Impact协议与证据、参考样本及历史报告。分类和报告标题用于定位，不表示当前实现、部署或验收状态；不再追加变更流水，也不以目录条目数代表实时文件数。

## 现行约定

[五服务架构与部署](project/multi-service-deployment-plan-20261014.md) · [复用契约](project/server-reuse-contract.md) · [执行约定](project/server-reference-policy.md) · [文档维护](project/documentation-maintenance.md)。AzerothCore是架构参考；当前协议和资料使用Impact证据，V15算法参考单独分类。

## 模块最新状态

当前范围、缺口及验证/运行状态统一查 [状态页](project/status.md)，常用模块入口查 [文档导航](docs-README.md)。下列旧报告保留其阶段证据，不能把标题中的批次、数量或当时状态当作当前结论。

五服务最新实施：[百人调度与恢复复验](../../validation/five-service-scheduling-concentrated-retest-20261015.md) · [公共调度与Map延迟优化](../../implementation/services/five-service-scheduling-map-latency-20261015.md) · [Map调度收口](../../implementation/services/five-service-map-scheduling-20261015.md) · [容量、恢复与隔离集中测试](../../validation/five-service-concentrated-tests-20261015.md) · [事件积压容量与发布](../../deployments/five-service-event-capacity-deployment-20261015.md) · [紧凑来源](../../implementation/services/five-service-scene-event-capacity-20261015.md) · [跨图/复杂图整合](../../implementation/services/five-service-cross-map-event-integration-20261015.md) · [跨图生命周期](../../implementation/services/five-service-cross-map-lifecycle-20261015.md) · [角色事件进度](../../implementation/services/five-service-role-scene-event-progress-20261015.md) · [Map事件运行](../../implementation/services/five-service-map-scene-event-runtime-20261015.md) · [Game Zone业务](../../implementation/services/five-service-game-zone-business-20261015.md) · [装备/道具](../../implementation/services/five-service-game-equipment-items-20261015.md) · [任务/聊天/GM](../../implementation/services/five-service-game-quest-chat-gm-business-20261015.md) · [Map能力](../../implementation/services/five-service-game-map-capabilities-20261015.md) · [S5 Map与共同协议](../../implementation/services/five-service-map-business-migration-20261014.md) · [共同账本](../../implementation/services/five-service-common-operation-journals-20261014.md) · [场景运行](../../implementation/services/five-service-map-runtime-extraction-20261014.md) · [Map路由/宿主](../../implementation/services/five-service-map-gateway-routing-20261014.md)。历史阶段证据继续保留，编译不代替测试或部署。

基线与增量：[百人资产、连续购买及恢复复验](../../validation/five-service-baseline-delta-concentrated-retest-20261015.md) · [整合实现](../../implementation/services/five-service-game-map-baseline-delta-20261015.md) · [角色入口](../../implementation/services/five-service-game-asset-delta-entry-20261015.md) · [Map 属性投影](../../implementation/services/five-service-map-baseline-projection-20261015.md) · [RPC 不可变值](../../implementation/services/five-service-rpc-frozen-values-20261015.md) · [原生连购夹具](../../implementation/services/five-service-native-shop-burst-matrix-20261015.md)。各批源码、实际 DLL、失败证据和验收范围分别记录。

战斗混合与公共执行：[百人战斗、移动、资产与保存集中记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md) · [按帧推进](../../implementation/scene/map-scheduled-frame-advancement-20261015.md) · [效果执行范围](../../implementation/scene/map-effect-executor-scope-20261015.md) · [展示事件复用](../../implementation/services/five-service-presentation-journal-reuse-20261015.md) · [恢复表现发布](../../implementation/services/five-service-recovery-publication-20261015.md)。失败批次和不完整样本不算百人验收通过。

## 历史记录

[历史目录](../../README.md) · [原索引变更流水快照](../../records/document-index-timeline-through-20261014.md)。旧架构计划与历史批次用于追溯，实施以现行约定为准。

## 分类索引

- [项目规则与模块决策](#category-1)
- [项目历史与批次](#category-2)
- [当前 Impact 协议](#category-3)
- [Impact 资料库、资源与职业目录](#category-4)
- [Impact RMI 登记与阶段台账](#category-5)
- [Impact 官服参考、入场与实机故障](#category-6)
- [Impact 场景、生成器、巡逻与 AI](#category-7)
- [Impact 战斗、技能与属性适配](#category-8)
- [Impact 物品、商店、商城与装备](#category-9)
- [Impact 任务与源神](#category-10)
- [V15 登记、对照与研究入口](#category-11)
- [V15 场景、生成器与 AI](#category-12)
- [V15 战斗、技能、属性与效果](#category-13)
- [V15 装备、交互与奖励](#category-14)
- [MMO运行基础、持久化与运行记录](#category-15)
- [工具、文档维护与架构参考](#category-16)

<a id="category-1"></a>

## 项目规则与模块决策

| 文档 | 文件 |
| --- | --- |
| [模块分工与协作策略](project/module-ownership.md) | `module-ownership.md` |
| [服务端复用与资源驱动约束](project/server-reuse-contract.md) | `server-reuse-contract.md` |
| [客户端资料表与字段查询](project/client-data-query-schema.md) | `client-data-query-schema.md` |
| [客户端资料库](project/client-reference-database.md) | `client-reference-database.md` |
| [源神模块第一版](project/eidolon-module.md) | `eidolon-module.md` |
| [装备强化实现与运营配置](project/equipment-strengthening.md) | `equipment-strengthening.md` |
| [浏览器 GM 工具框架](project/gm-console.md) | `gm-console.md` |
| [GM在线道具发放接入](../../implementation/tools/gm-item-grant-integration-20261010.md) | `gm-item-grant-integration-20261010.md` |
| [目录规划](project/layout.md) | `layout.md` |
| [本地账号注册与密码登录](project/local-accounts.md) | `local-accounts.md` |
| [本地登录器](project/local-launcher.md) | `local-launcher.md` |
| [数据驱动任务引擎](project/quest-engine.md) | `quest-engine.md` |
| [服务端逆向参考与Impact适配约定](project/server-reference-policy.md) | `server-reference-policy.md` |
| [共享场景与战斗基础：第一阶段](../../records/project/shared-scene-combat-foundation.md) | `shared-scene-combat-foundation.md` |
| [当前状态](project/status.md) | `status.md` |
| [Game角色业务迁入与工程拆分](../../implementation/services/five-service-game-business-migration-20261014.md) | `five-service-game-business-migration-20261014.md` |
| [Game角色生命周期](../../implementation/services/five-service-game-character-lifecycle-migration-20261014.md) | `five-service-game-character-lifecycle-migration-20261014.md` |
| [Game角色来源值](../../implementation/services/five-service-game-role-ingress-20261014.md) | `five-service-game-role-ingress-20261014.md` |
| [Gateway/Login首批业务迁入](../../implementation/services/five-service-gateway-login-business-migration-20261014.md) | `five-service-gateway-login-business-migration-20261014.md` |
| [Gateway原生连接与路由迁入](../../implementation/services/five-service-gateway-business-migration-20261014.md) | `five-service-gateway-business-migration-20261014.md` |
| [Login认证与票据权威迁入](../../implementation/services/five-service-login-authority-20261014.md) | `five-service-login-authority-20261014.md` |
| [五服务源码目录与编译归属](../../implementation/services/five-service-source-layout-20261014.md) | `five-service-source-layout-20261014.md` |
| [Login到Archive账号事务桥](../../implementation/services/five-service-login-archive-account-bridge-20261014.md) | `five-service-login-archive-account-bridge-20261014.md` |
| [五服务拆分与独立部署方案](project/multi-service-deployment-plan-20261014.md) | `multi-service-deployment-plan-20261014.md` |
| [历史记录目录](../../README.md) | `README.md` |
| [IDA MCP 当前连接地址](project/ida-mcp-endpoints.md) | `ida-mcp-endpoints.md` |
| [普通玩法以内存为准，后台保存](project/async-gameplay-persistence-policy-20261013.md) | `async-gameplay-persistence-policy-20261013.md` |
| [高价值事件持久化约束](project/high-value-event-persistence-contract.md) | `high-value-event-persistence-contract.md` |
| [货币、物品事务与公共状态出口整合续批](../../implementation/tools/server-reuse-followup-20261011.md) | `server-reuse-followup-20261011.md` |
| [文档导航](docs-README.md) | `README.md` |
| [服务端公共入口、出口与硬编码审查](../../validation/server-reuse-entry-exit-review-20261010.md) | `server-reuse-entry-exit-review-20261010.md` |
| [服务端公共出入口整合实施记录](../../implementation/tools/server-reuse-integration-20261010.md) | `server-reuse-integration-20261010.md` |
| [完整文档目录](catalog.md) | `catalog.md` |
| [幻想神域：源神启动工作区](workspace-README.md) | `README.md` |
| [IDA MCP 等待时间与无响应诊断](project/ida-mcp-timeouts.md) | `ida-mcp-timeouts.md` |
| [文档维护规则](project/documentation-maintenance.md) | `documentation-maintenance.md` |

<a id="category-2"></a>

## 项目历史与批次

| 文档 | 文件 |
| --- | --- |
| [文档逐篇校正记录（2026-10-09）](../../records/project/documentation-review-20261009.md) | `documentation-review-20261009.md` |
| [首个 Git 基线与远程仓库](../../records/project/git-baseline-20261009.md) | `git-baseline-20261009.md` |
| [实现位置与目录说明归档（2026-10-09）](../../records/project/layout-history-20261009.md) | `layout-history-20261009.md` |
| [README 阶段记录归档（2026-10-09）](../../records/project/readme-history-20261009.md) | `readme-history-20261009.md` |
| [2026-10-09 本轮停止点](../../records/project/server-reconstruction-pause-checkpoint-20261009.md) | `server-reconstruction-pause-checkpoint-20261009.md` |
| [服务端业务逻辑分批还原进度](../../records/project/server-reconstruction-progress.md) | `server-reconstruction-progress.md` |
| [状态流水归档（截至 2026-10-09）](../../records/project/status-history-20261009.md) | `status-history-20261009.md` |
| [V15 骑乘状态机参考](../../research/v15/v15-mount-state-reconstruction-20261013.md) | `v15-mount-state-reconstruction-20261013.md` |
| [文档整理与数据库问题记录（2026-10-12）](../../records/project/documentation-review-20261012.md) | `documentation-review-20261012.md` |
| [百人单服：实时内存与 PG 资产持久化改造方案](../../architecture/single-server-memory-assets-plan-20261012.md) | `single-server-memory-assets-plan-20261012.md` |
| [业务持久化迁往 PostgreSQL 的实施计划](../../architecture/postgresql-migration-plan-20261011.md) | `postgresql-migration-plan-20261011.md` |
| [截至2026-10-14的索引流水快照](../../records/document-index-timeline-through-20261014.md) | `document-index-timeline-through-20261014.md` |
| [README阶段与部署记录（截至2026-10-14）](../../records/readme-timeline-through-20261014.md) | `readme-timeline-through-20261014.md` |
| [模块状态流水（截至2026-10-14）](../../records/status-timeline-through-20261014.md) | `status-timeline-through-20261014.md` |
| [持久化及协作约定阶段沿革](../../records/persistence-policy-evolution-20261014.md) | `persistence-policy-evolution-20261014.md` |
| [目录页历史阶段说明](../../records/layout-policy-notes-through-20261014.md) | `layout-policy-notes-through-20261014.md` |

<a id="category-3"></a>

## 当前 Impact 协议

| 文档 | 文件 |
| --- | --- |
| [当前菜单退出倒计时与回到角色选择](protocols/session-exit.18.0.1.58.md) | `session-exit.18.0.1.58.md` |
| [当前玩家经验与等级同步](protocols/character-experience.18.0.1.58.md) | `character-experience.18.0.1.58.md` |
| [当前自身技能增量登记与升级授予](protocols/player-skill-registration.18.0.1.58.md) | `player-skill-registration.18.0.1.58.md` |
| [当前玩家面板六轴比例同步](protocols/player-panel-attribute-rates.18.0.1.58.md) | `player-panel-attribute-rates.18.0.1.58.md` |
| [当前普通任务窗口与状态增量](protocols/quests.18.0.1.58.md) | `quests.18.0.1.58.md` |
| [场景生物速度更新：Impact 18.0.1.58](protocols/actor-movement-speed.18.0.1.58.md) | `actor-movement-speed.18.0.1.58.md` |
| [Actor属性覆写通知：Impact 18.0.1.58](protocols/actor-attribute-override.18.0.1.58.md) | `actor-attribute-override.18.0.1.58.md` |
| [生物死亡状态通知](protocols/biology-death-state.18.0.1.58.md) | `biology-death-state.18.0.1.58.md` |
| [玩家死亡状态与窗口通知](protocols/player-death-state.18.0.1.58.md) | `player-death-state.18.0.1.58.md` |
| [玩家附近复活与死亡角色重登](protocols/player-revive.18.0.1.58.md) | `player-revive.18.0.1.58.md` |
| [普通 buff 的添加、刷新与移除](protocols/buffs.md) | `buffs.md` |
| [自身职业资源通知 S8034：斧系怒气](protocols/class-resource-fury.md) | `class-resource-fury.md` |
| [源神召唤与洗炼请求线索](protocols/eidolon-requests.md) | `eidolon-requests.md` |
| [装备强化请求：通用加工kind7](protocols/equipment-strengthening.md) | `equipment-strengthening.md` |
| [快捷栏保存与登录恢复](protocols/hotbars.18.0.1.58.md) | `hotbars.18.0.1.58.md` |
| [本地背包与装备](protocols/inventory.md) | `inventory.md` |
| [商城交易与领取](protocols/item-mall-transactions.md) | `item-mall-transactions.md` |
| [商城入口、空目录与待领取列表](protocols/item-mall.md) | `item-mall.md` |
| [普通物品使用](protocols/item-use.md) | `item-use.md` |
| [初始跳跃技能登记](protocols/jump-learned-abilities.md) | `jump-learned-abilities.md` |
| [跳跃协议与当前对齐范围](protocols/jumping.md) | `jumping.md` |
| [登录与角色协议](protocols/login-characters.md) | `login-characters.md` |
| [当前近战属性结果与命中缓存 S45144](protocols/melee-attribute-result.18.0.1.58.md) | `melee-attribute-result.18.0.1.58.md` |
| [场景移动协议](protocols/movement.md) | `movement.md` |
| [Impact .58 NPC 对话与普通商店](protocols/npc-interaction.18.0.1.58.md) | `npc-interaction.18.0.1.58.md` |
| [当前普通攻击表现：S219 与权威 HP](protocols/ordinary-melee-presentation.18.0.1.58.md) | `ordinary-melee-presentation.18.0.1.58.md` |
| [当前玩家普通攻击命令 C31053](protocols/ordinary-player-attack.18.0.1.58.md) | `ordinary-player-attack.18.0.1.58.md` |
| [Impact 普通技能结果](protocols/ordinary-skill-results.md) | `ordinary-skill-results.md` |
| [玩家动作请求与失败通知](protocols/player-actions.md) | `player-actions.md` |
| [RMI 语义注解与完整标记表](protocols/rmi-catalog.md) | `rmi-catalog.md` |
| [场景生物攻击目标关系更新 S38043](protocols/scene-attack-relation-update.18.0.1.58.md) | `scene-attack-relation-update.18.0.1.58.md` |
| [场景生物实体](protocols/scene-entities.md) | `scene-entities.md` |
| [本地场景初始化](protocols/scene-initialization.md) | `scene-initialization.md` |
| [Impact 生物移动取消与位置校正（B11）](protocols/scene-motion-cancel.18.0.1.58.md) | `scene-motion-cancel.18.0.1.58.md` |
| [目标选择报告](protocols/target-selection.md) | `target-selection.md` |
| [World 与 Zone 协议](protocols/world-zone.md) | `world-zone.md` |
| [角色面板造型更换（Impact 18.0.1.58）](protocols/character-appearance.18.0.1.58.md) | `character-appearance.18.0.1.58.md` |
| [Impact 18.0.1.58 骑乘请求与模型同步](protocols/mounts.18.0.1.58.md) | `mounts.18.0.1.58.md` |
| [普通玩家聊天收发协议（Impact 18.0.1.58）](protocols/chat-messages.18.0.1.58.md) | `chat-messages.18.0.1.58.md` |
| [语义注解](../../../protocols/rmi-semantics.18.0.1.58.json) | `rmi-semantics.18.0.1.58.json` |
| [工作台台账](../../../protocols/rmi-workbench.18.0.1.58.json) | `rmi-workbench.18.0.1.58.json` |
| [GM 光效、声音与附带动作消息（Impact 18.0.1.58）](protocols/gm-presentation.18.0.1.58.md) | `gm-presentation.18.0.1.58.md` |
| [当前怪物强制位移与浮空通知](protocols/monster-world-effects.18.0.1.58.md) | `monster-world-effects.18.0.1.58.md` |
| [怪物技能准备与预警（Impact 18.0.1.58）](protocols/monster-skill-preparation.18.0.1.58.md) | `monster-skill-preparation.18.0.1.58.md` |
| [地面战利品（Impact 18.0.1.58）](protocols/ground-treasure.18.0.1.58.md) | `ground-treasure.18.0.1.58.md` |
| [Impact .58 武器专精包与状态](protocols/weapon-expert.18.0.1.58.md) | `weapon-expert.18.0.1.58.md` |

<a id="category-4"></a>

## Impact 资料库、资源与职业目录

| 文档 | 文件 |
| --- | --- |
| [客户端 NPC 与物品数据位置](../../research/impact/client-data-tables.md) | `client-data-tables.md` |
| [当前客户端物品图标位置](../../research/impact/client-item-icons.md) | `client-item-icons.md` |
| [全量客户端资料入库](../../research/impact/client-reference-full-import.md) | `client-reference-full-import.md` |
| [当前KFM动作明细SQL入库](../../research/impact/client-model-action-sql-20261010.md) | `client-model-action-sql-20261010.md` |
| [当前等级表经验阈值字段登记](../../research/impact/client-level-experience-field-registration-20261010.md) | `client-level-experience-field-registration-20261010.md` |
| [普通技能与效果表入库](../../research/impact/client-skill-database.md) | `client-skill-database.md` |
| [客户端资料提取与入库缺口](../../research/impact/client-table-coverage.md) | `client-table-coverage.md` |
| [客户端任务、地图与源神数据](../../research/impact/client-world-data.md) | `client-world-data.md` |
| [当前 KFM 动作注册与显式普通攻击资格：B18](../../implementation/scene/kfm-action-registry-b18-20261009.md) | `kfm-action-registry-b18-20261009.md` |
| [当前 Impact 模型边界资料接口](../../implementation/scene/model-bounds-catalog-20261009.md) | `model-bounds-catalog-20261009.md` |
| [模型规范入库与普通攻击责任收敛：B17](../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md) | `model-kfm-canonical-adaptation-b17-20261009.md` |
| [当前模型动作与命中时间资料接口](../../implementation/scene/model-motion-catalog-20261009.md) | `model-motion-catalog-20261009.md` |
| [当前普通攻击动作家族与选中模型路径资格](../../implementation/scene/model-ordinary-action-family-b16-20261009.md) | `model-ordinary-action-family-b16-20261009.md` |
| [当前普通动作家族：具体 manager 写入口与实时事件链](../../implementation/scene/model-ordinary-action-family-b17-20261009.md) | `model-ordinary-action-family-b17-20261009.md` |
| [B17 补充：普通动作家族的精确下游与表现组件身份](../../implementation/scene/model-ordinary-action-family-followup-b17-20261009.md) | `model-ordinary-action-family-followup-b17-20261009.md` |
| [当前版本职业技能与学习条件](../../research/impact/profession-skill-catalog.md) | `profession-skill-catalog.md` |
| [全职业技能盘点与通用执行器复用](../../validation/all-profession-skill-inventory-20261010.md) | `all-profession-skill-inventory-20261010.md` |
| [全职业514条面板技能逐项清单](../../validation/all-profession-skill-full-inventory-20261010.md) | `all-profession-skill-full-inventory-20261010.md` |
| [1241条职业关联扩展技能定义](../../validation/all-profession-skill-extended-inventory-20261010.md) | `all-profession-skill-extended-inventory-20261010.md` |
| [477条kind1技能定义待归属清单](../../validation/skill-unassigned-kind1-inventory-20261010.md) | `skill-unassigned-kind1-inventory-20261010.md` |
| [87字段登记、V15分发与职业钩子](../../implementation/combat/skill-generic-executor-field-map-20261010.md) | `skill-generic-executor-field-map-20261010.md` |
| [C_Spell 剩余27列续查与LAN超时诊断（2026-10-14）](../../implementation/combat/skill-fields-remaining27-20261014.md) | `skill-fields-remaining27-20261014.md` |
| [C_Spell 未确认字段续查（2026-10-13）](../../implementation/combat/skill-field-followup-20261013.md) | `skill-field-followup-20261013.md` |
| [开发库全职业85级角色与高等级装备（2026-10-12）](../../implementation/character/development-profession-roster-20261012.md) | `development-profession-roster-20261012.md` |

<a id="category-5"></a>

## Impact RMI 登记与阶段台账

| 文档 | 文件 |
| --- | --- |
| [客户端 RMI／协议消息注册项数量](../../research/impact/client-rmi-count.md) | `client-rmi-count.md` |
| [RMI迁移阶段台账](../../research/impact/rmi-migration-progress-20261013.md) | `rmi-migration-progress-20261013.md` |
| [46项RMI业务候选审计checkpoint（B22）](../../research/impact/rmi-business-candidates-checkpoint-b22-20261009.md) | `rmi-business-candidates-checkpoint-b22-20261009.md` |
| [RMI 相关业务函数名称示例](../../research/impact/rmi-business-name-examples.md) | `rmi-business-name-examples.md` |
| [World C44722：格式已确认，业务用途待验证](../../research/impact/rmi-c44722-20261009.md) | `rmi-c44722-20261009.md` |
| [RMI全量归类与独立进度轴](../../research/impact/rmi-migration-progress-20261009-b23.md) | `rmi-migration-progress-20261009-b23.md` |
| [RMI全量归类与独立进度轴](../../research/impact/rmi-migration-progress-20261009-b24.md) | `rmi-migration-progress-20261009-b24.md` |
| [RMI全量归类与独立进度轴（B22）](../../research/impact/rmi-migration-progress-20261009-v2.md) | `rmi-migration-progress-20261009-v2.md` |
| [RMI全量归类与独立进度轴（B22）](../../research/impact/rmi-migration-progress-20261009.md) | `rmi-migration-progress-20261009.md` |

<a id="category-6"></a>

## Impact 官服参考、入场与实机故障

| 文档 | 文件 |
| --- | --- |
| [登录器等待服务启动卡住（2026-10-09）](../../implementation/tools/launcher-server-startup-wait-20261009.md) | `launcher-server-startup-wait-20261009.md` |
| [选人列表的已穿时装外观](../../validation/character-selection-costume-preview-20261009.md) | `character-selection-costume-preview-20261009.md` |
| [角色列表等级与同步复查](../../implementation/character/character-list-progress-sync-20261011.md) | `character-list-progress-sync-20261011.md` |
| [选人创建按钮与角色分类栏](../../implementation/character/character-selection-controls-20261011.md) | `character-selection-controls-20261011.md` |
| [菜单退出倒计时与返回选人链（2026-10-09）](../../implementation/character/session-exit-rmi-20261009.md) | `session-exit-rmi-20261009.md` |
| [选人加载后崩溃：耐久实例最大值为零 B27](../../research/impact/client-entry-durability-crash-b27-20261009.md) | `client-entry-durability-crash-b27-20261009.md` |
| [人物面板卡退定位](../../research/impact/client-panel-crash-20261007.md) | `client-panel-crash-20261007.md` |
| [2026-10-08 入城闪退：时装初始化缺少 group7](../../research/impact/client-town-crash-20261008.md) | `client-town-crash-20261008.md` |
| [2026-10-11 装备说明崩溃与 group2 初始化修正](../../research/impact/client-tooltip-crash-20261011.md) | `client-tooltip-crash-20261011.md` |
| [加载后玩家输入标志](../../implementation/combat/control-input-gate.md) | `control-input-gate.md` |
| [一级角色属性快照](../../implementation/character/initial-character-profile.md) | `initial-character-profile.md` |
| [当前等级六轴与基础暴伤](../../implementation/character/character-level-growth-current-20261010.md) | `character-level-growth-current-20261010.md` |
| [当前角色经验消费与普通升级](../../implementation/character/character-experience-growth-20261010.md) | `character-experience-growth-20261010.md` |
| [狂怒霸气与玩家面板属性同步排查](../../implementation/combat/buff-player-panel-20261010.md) | `buff-player-panel-20261010.md` |
| [buff 到期后最后图标残留与闪烁](../../implementation/combat/buff-expiry-icon-20261010.md) | `buff-expiry-icon-20261010.md` |
| [Buff 生命周期与公共状态出口整合](../../implementation/combat/buff-lifecycle-integration-20261010.md) | `buff-lifecycle-integration-20261010.md` |
| [Buff 属性贡献与统一属性工厂接入](../../implementation/combat/buff-attribute-contributions-20261010.md) | `buff-attribute-contributions-20261010.md` |
| [统一战斗入口与条件属性快照](../../implementation/combat/unified-combat-attributes-20261010.md) | `unified-combat-attributes-20261010.md` |
| [装备、等级、加点的统一属性来源与快照出口](../../implementation/combat/unified-attribute-producers-20261011.md) | `unified-attribute-producers-20261011.md` |
| [套装资料与统一属性贡献接入](../../implementation/items/equipment-set-attributes-20261013.md) | `equipment-set-attributes-20261013.md` |
| [套装攻击触发效果覆盖统计](../../implementation/items/equipment-set-attack-trigger-coverage-20261013.md) | `equipment-set-attack-trigger-coverage-20261013.md` |
| [套装攻击触发补接及剩余缺口](../../implementation/items/equipment-set-attack-trigger-completion-20261013.md) | `equipment-set-attack-trigger-completion-20261013.md` |
| [无尽幻象事件冲突与冷却接入](../../implementation/items/equipment-illusion-trigger-20261013.md) | `equipment-illusion-trigger-20261013.md` |
| [属性家族逐类解析与计算规则：第一批](../../implementation/combat/attribute-families-20261011.md) | `attribute-families-20261011.md` |
| [装备、被动与 Buff 增减伤统一链路检查](../../validation/unified-damage-source-audit-20261011.md) | `unified-damage-source-audit-20261011.md` |
| [目标元素、技能组与周期伤害公共入口整合](../../implementation/combat/unified-damage-modifier-completion-20261011.md) | `unified-damage-modifier-completion-20261011.md` |
| [活动出生、下线位置与实际装备战斗修复 B26](../../implementation/combat/live-scene-position-combat-fixes-b26-20261009.md) | `live-scene-position-combat-fixes-b26-20261009.md` |
| [官服自有会话抓包解密（2026-10-07）](../../research/impact/official-capture-decryption-20261007.md) | `official-capture-decryption-20261007.md` |
| [官服操作采集的首批对齐项](../../research/impact/official-gameplay-alignment-20261007.md) | `official-gameplay-alignment-20261007.md` |
| [官服玩法参考抓包与解密（2026-10-07）](../../research/impact/official-gameplay-capture-20261007.md) | `official-gameplay-capture-20261007.md` |
| [官服角色入场参考抓包（2026-10-07）](../../research/impact/official-initialization-capture-20261007.md) | `official-initialization-capture-20261007.md` |
| [官服地面起跳与二段跳参考](../../research/impact/official-jump-reference-20261007.md) | `official-jump-reference-20261007.md` |
| [官服 Click Start 卡住与连接中断](../../research/impact/official-login-network-20261007.md) | `official-login-network-20261007.md` |
| [自角色 HUD 面板资源前置条件](../../implementation/combat/self-hud-panel-resource.md) | `self-hud-panel-resource.md` |
| [自角色 HUD 刷新](../../implementation/combat/self-hud-refresh.md) | `self-hud-refresh.md` |
| [服务端请求延迟诊断 B25（2026-10-09）](../../implementation/tools/server-latency-b25-20261009.md) | `server-latency-b25-20261009.md` |
| [本地服务端运行更新（2026-10-10 21:39）](../../deployments/local-server-runtime-update-20261010-2139.md) | `local-server-runtime-update-20261010-2139.md` |
| [角色命令公共基础与迁移授权桥接（2026-10-14）](../../implementation/character/character-command-foundation-20261014.md) | `character-command-foundation-20261014.md` |
| [怪物 Debuff 刷新留下客户端缓存（2026-10-13）](../../implementation/combat/debuff-native-cache-refresh-20261013.md) | `debuff-native-cache-refresh-20261013.md` |
| [当前客户端聊天历史容量](../../research/impact/client-chat-retention-20261013.md) | `client-chat-retention-20261013.md` |
| [登录器准备脚本报错与诊断修复（2026-10-13）](../../implementation/tools/launcher-preparation-diagnostics-20261013.md) | `launcher-preparation-diagnostics-20261013.md` |
| [普通聊天锁拆分与可丢弃投递](../../implementation/character/chat-lock-decoupling-20261012.md) | `chat-lock-decoupling-20261012.md` |
| [普通玩家纯文本聊天接入](../../implementation/character/chat-player-implementation-20261011.md) | `chat-player-implementation-20261011.md` |
| [聊天频道、消息收发与本地过滤](../../implementation/character/chat-channel-routing-20261011.md) | `chat-channel-routing-20261011.md` |
| [普通玩家聊天回包与路由研究续记](../../implementation/character/chat-player-receive-20261011.md) | `chat-player-receive-20261011.md` |

<a id="category-7"></a>

## Impact 场景、生成器、巡逻与 AI

| 文档 | 文件 |
| --- | --- |
| [2055 StateNoMove 场景、移动与 AI 消费](../../implementation/scene/scene-state-no-move-adaptation-20261010.md) | `scene-state-no-move-adaptation-20261010.md` |
| [当前 S002 生成资格、出生参照与 V15 生成器边界（B13）](../../implementation/scene/generator-eligibility-b13-20261009.md) | `generator-eligibility-b13-20261009.md` |
| [Impact 当前 AI 资料读取与普通 AI 参数候选（B11）](../../research/impact/impact-ai-runtime-fields-20261009.md) | `impact-ai-runtime-fields-20261009.md` |
| [Impact 生成点资料与固定中心候选适配（B21）](../../research/impact/impact-generator-adaptation-b21-20261009.md) | `impact-generator-adaptation-b21-20261009.md` |
| [Impact 场景巡逻资料与本地策略边界](../../research/impact/impact-patrol-policy.md) | `impact-patrol-policy.md` |
| [当前 Impact 巡逻槽、速度单位与 AI 引用（B10）](../../research/impact/impact-patrol-runtime-fields-20261009.md) | `impact-patrol-runtime-fields-20261009.md` |
| [当前巡逻休眠参数来源核对](../../research/impact/impact-patrol-runtime-parameters-20261009.md) | `impact-patrol-runtime-parameters-20261009.md` |
| [Impact 场景生成字段与限时 NPC 能力边界（B20）](../../research/impact/impact-spawn-fields-b20-20261009.md) | `impact-spawn-fields-b20-20261009.md` |
| [S002 活动出生与本地运营开关（B26）](../../implementation/scene/scene-activity-operation-gates-b26-20261009.md) | `scene-activity-operation-gates-b26-20261009.md` |
| [共享生物死亡终态与注销候选接入（B15/I11）](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md) | `scene-biology-death-cleanup-adaptation-b15-20261009.md` |
| [S002 场景事件入口与生成启停边界（B18）](../../implementation/quests/scene-event-activation-reconstruction-b18-20261009.md) | `scene-event-activation-reconstruction-b18-20261009.md` |
| [Impact .58 场景事件解析与 born_area 消费边界（B14）](../../implementation/quests/scene-event-consumers-b14-20261009.md) | `scene-event-consumers-b14-20261009.md` |
| [Impact .58 SceneData 的实际读取链与活动生成边界（B15）](../../implementation/quests/scene-event-consumers-b15-20261009.md) | `scene-event-consumers-b15-20261009.md` |
| [任务/活动 NPC 的 Zone 回包与条件对白边界（B19）](../../implementation/quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md) | `scene-event-routing-and-dialogue-boundary-b19-20261009.md` |
| [共享生成器数量、源槽与死亡补刷接入（B21）](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md) | `scene-generator-business-adaptation-b21-20261009.md` |
| [普通追击、返程与原生止动接入（B11 / I07）](../../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md) | `scene-ordinary-ai-business-adaptation-20261009.md` |
| [普通被动 AI 候选控制器接入（B11）](../../implementation/scene/scene-ordinary-ai-controller-adaptation-20261009.md) | `scene-ordinary-ai-controller-adaptation-20261009.md` |
| [普通攻击提交与玩家HP同步接入（B14/I10）](../../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md) | `scene-ordinary-attack-commit-adaptation-b14-20261009.md` |
| [普通攻击资料与候选计时接入（B13/I09）](../../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md) | `scene-ordinary-attack-inputs-adaptation-20261009.md` |
| [普通AI返程恢复与战斗输入适配（B12 / I08）](../../implementation/scene/scene-ordinary-combat-business-adaptation-20261009.md) | `scene-ordinary-combat-business-adaptation-20261009.md` |
| [全模式巡逻候选接入](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md) | `scene-patrol-all-modes-adaptation-20261009.md` |
| [普通怪巡逻业务接入与地图复核（B10 / I06）](../../implementation/scene/scene-patrol-business-adaptation-20261009.md) | `scene-patrol-business-adaptation-20261009.md` |
| [S002 布置、巡逻与官服坐标离线审计](../../validation/scene-placement-spatial-audit.md) | `scene-placement-spatial-audit.md` |
| [普通生物返程完成后的共享HP恢复候选](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md) | `scene-return-hp-business-adaptation-20261009.md` |
| [地图生成与静态实体移动修正](../../implementation/scene/scene-runtime-business-corrections-20261009.md) | `scene-runtime-business-corrections-20261009.md` |
| [当前场景出生资格与物件巡逻修正](../../implementation/scene/scene-spawn-eligibility-policy-20261009.md) | `scene-spawn-eligibility-policy-20261009.md` |
| [场景生物类型与攻击目标关系](../../implementation/scene/scene-target-relations.md) | `scene-target-relations.md` |
| [换装保存失败后无法进入场景（2026-10-13）](../../implementation/scene/scene-entry-frozen-inventory-save-20261013.md) | `scene-entry-frozen-inventory-save-20261013.md` |
| [S002普通怪数量与补刷现状查询](../../implementation/scene/scene-monster-population-s002-20261010.md) | `scene-monster-population-s002-20261010.md` |
| [当前 Impact 通用地图接入](../../implementation/scene/scene-multi-map-admission-20261010.md) | `scene-multi-map-admission-20261010.md` |
| [怪物技能 AI 通用接入与当前资料入库](../../implementation/scene/monster-skill-ai-adaptation-20261011.md) | `monster-skill-ai-adaptation-20261011.md` |
| [跳跳兔老大不放技能：当前怪物 AI 接入边界](../../implementation/scene/monster-ai-skill-gap-20261011.md) | `monster-ai-skill-gap-20261011.md` |
| [通用怪物跃击、击退与浮空接入](../../implementation/scene/monster-displacement-effects-20261011.md) | `monster-displacement-effects-20261011.md` |
| [通用跃击与击退的地图碰撞](../../implementation/scene/scene-collision-adaptation-20261011.md) | `scene-collision-adaptation-20261011.md` |
| [通用怪物死亡奖励与副本经验对照（2026-10-10）](../../implementation/scene/monster-death-rewards-20261010.md) | `monster-death-rewards-20261010.md` |

<a id="category-8"></a>

## Impact 战斗、技能与属性适配

| 文档 | 文件 |
| --- | --- |
| [当前属性来源工厂与资格边界](../../implementation/combat/player-attribute-factory-20261010.md) | `player-attribute-factory-20261010.md` |
| [V15 / Impact效果宏语义对照与参考移植清单](../../research/v15/v15-impact-effect-macro-semantic-census-20261011.md) | `v15-impact-effect-macro-semantic-census-20261011.md` |
| [当前Impact技能根效果宏清单及逐技能追踪](../../research/impact/impact-skill-root-macro-inventory-20261011.md) | `impact-skill-root-macro-inventory-20261011.md` · `impact-skill-root-macro-details-20261011.md` |
| [职业技能1084描述与参数证据、待确认项](../../research/impact/impact-profession-1084-semantics-20261011.md) | `impact-profession-1084-semantics-20261011.md` · `impact-profession-1084-details-20261011.md` |
| [效果命令工厂、家族注册与公共Runtime接线](../../implementation/combat/effect-command-factory-20261011.md) | `effect-command-factory-20261011.md` |
| [职业高频宏V15参考与接入边界](../../implementation/combat/profession-frequent-macro-v15-adaptation-20261011.md) | `profession-frequent-macro-v15-adaptation-20261011.md` |
| [职业剩余40种宏、2039治疗量局部接入及召唤／承伤消费者续追](../../implementation/combat/profession-macro-next-20261011.md) | `profession-macro-next-20261011.md` |
| [职业召唤2077／1080、1999关联技能公共链、当前ID与参数、生命周期](../../implementation/combat/profession-summon-public-chain-20261013.md) | `profession-summon-public-chain-20261013.md` |
| [职业2054持续伤害增幅／3023吸血公共周期链、护盾证据与剩余25种优先级](../../implementation/combat/profession-periodic-priority-20261013.md) | `profession-periodic-priority-20261013.md` |
| [2069次数护盾公共Runtime、破盾／到期后续、当前ID与单位、魂枪刻印](../../implementation/combat/profession-shield-public-chain-20261013.md) | `profession-shield-public-chain-20261013.md` |
| [1031连击三组概率/倍率、当前职业ID、公共伤害/Runtime/护盾/HP](../../implementation/combat/profession-multistroke-public-chain-20261013.md) | `profession-multistroke-public-chain-20261013.md` |
| [3032/3033/3034血能、血魂、selector29、当前ID/单位及公共资源/伤害/Runtime](../../implementation/combat/profession-blood-energy-public-chain-20261013.md) | `profession-blood-energy-public-chain-20261013.md` |
| [御神鞭技能接入、1813持续追击、同图最大HP恢复、1999追加攻击及领域爆发](../../implementation/combat/whip-skill-integration-20261014.md) | `whip-skill-integration-20261014.md` |
| [3001基础周期生命与2217目标技能组伤害、ID/单位、23槽接入及剩余缺口](../../implementation/combat/effect-3001-2217-adaptation-20261011.md) | `effect-3001-2217-adaptation-20261011.md` |
| [3001 P3/P4附加伤害与治疗、当前描述核对、公共入口28/29槽与执行边界](../../implementation/combat/effect-3001-attack-terms-20261011.md) | `effect-3001-attack-terms-20261011.md` |
| [玩家HP内存权威、合并保存、生命周期屏障及V15存档证据](../../implementation/services/player-health-checkpoint-20261011.md) | `player-health-checkpoint-20261011.md` |
| [当前属性完整登记目录](../../implementation/combat/player-attribute-inventory-current-20261010.md) | `player-attribute-inventory-current-20261010.md` |
| [通用技能执行链集中验证与运行更新](../../implementation/combat/generic-skill-executor-integration-20261010.md) | `generic-skill-executor-integration-20261010.md` |
| [任务、经验成长与玩家死亡运行更新](../../implementation/quests/task-growth-death-runtime-integration-20261010.md) | `task-growth-death-runtime-integration-20261010.md` |
| [当前技能字段映射与通用执行器依据](../../implementation/combat/skill-generic-executor-field-map-20261010.md) | `skill-generic-executor-field-map-20261010.md` |
| [玩家普攻动作与武器显示复核](../../validation/ordinary-player-action-review-20261010.md) | `ordinary-player-action-review-20261010.md` |
| [全职业主武器共用战斗契约](../../implementation/combat/all-profession-main-weapon-combat-contracts-20261009.md) | `all-profession-main-weapon-combat-contracts-20261009.md` |
| [主武器外观绑定初始化与穿脱取证](../../implementation/items/weapon-visual-binding-20261010.md) | `weapon-visual-binding-20261010.md` |
| [垂耳羚羊受伤资格与普通 AI 分离（B29）](../../implementation/scene/antelope-combat-qualification-b29-20261009.md) | `antelope-combat-qualification-b29-20261009.md` |
| [垂耳羚羊受击资格与巡逻 AI 错误耦合（B29，2026-10-09）](../../implementation/scene/antelope-incoming-combat-ai-coupling-b29-20261009.md) | `antelope-incoming-combat-ai-coupling-b29-20261009.md` |
| [自动普通攻击资格独立复核：B18](../../validation/automatic-combat-qualification-review-b18-20261009.md) | `automatic-combat-qualification-review-b18-20261009.md` |
| [共享普通 AI 自动攻击候选接入：B18](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md) | `automatic-ordinary-combat-adaptation-b18-20261009.md` |
| [当前Impact普通生物攻击、防御输入（B12）](../../implementation/scene/biology-attack-defence-inputs-20261009.md) | `biology-attack-defence-inputs-20261009.md` |
| [当前Impact生物模板等级与攻防字段（B07）](../../implementation/scene/biology-attributes-and-level.md) | `biology-attributes-and-level.md` |
| [当前Impact生物战斗资料映射（B06）](../../implementation/scene/biology-combat-data.md) | `biology-combat-data.md` |
| [普通生物最终属性候选（B16）](../../implementation/scene/biology-final-attributes-candidate-b16-20261009.md) | `biology-final-attributes-candidate-b16-20261009.md` |
| [角色离线位置保存与重登恢复 B26](../../implementation/character/character-location-persistence-b26-20261009.md) | `character-location-persistence-b26-20261009.md` |
| [战斗消息与客户端／服务端计算边界](../../implementation/combat/combat-client-server-authority.md) | `combat-client-server-authority.md` |
| [死亡、横扫斩与敌对鼠标：B28 实机问题收口](../../implementation/combat/combat-live-fixes-b28-20261009.md) | `combat-live-fixes-b28-20261009.md` |
| [实机购买武器导致普攻、狂斩共同失败（B26）](../../implementation/combat/combat-live-loadout-b26-20261009.md) | `combat-live-loadout-b26-20261009.md` |
| [当前Impact技能失败清理与非玩家HP增量路由](../../implementation/combat/combat-rejection-and-nonplayer-hp.md) | `combat-rejection-and-nonplayer-hp.md` |
| [初始派生属性与本地百分比基线](../../implementation/character/derived-stats-baseline.md) | `derived-stats-baseline.md` |
| [四条原全拒绝请求的成功子链（B23）](../../implementation/combat/four-request-chain-b23-20261009.md) | `four-request-chain-b23-20261009.md` |
| [怒气第四档效果伤害的当前通知](../../implementation/combat/fury-on-hit-native-notification-20261009.md) | `fury-on-hit-native-notification-20261009.md` |
| [HP 恢复的绿色数字表现](../../implementation/combat/healing-presentation.md) | `healing-presentation.md` |
| [敌对鼠标与技能失败 UI：B28 当前客户端核验](../../implementation/combat/hostile-hover-and-skill-refusal-ui-b28-20261009.md) | `hostile-hover-and-skill-refusal-ui-b28-20261009.md` |
| [B23 实际双手斧装备、攻击输入与原子耐久](../../implementation/items/main-weapon-combat-adaptation-b23-20261009.md) | `main-weapon-combat-adaptation-b23-20261009.md` |
| [强化贡献接入主武与战斗资源事务（B23）](../../implementation/items/main-weapon-strengthening-integration-b23-20261009.md) | `main-weapon-strengthening-integration-b23-20261009.md` |
| [Impact 普通攻击起手、模型 text key 与结果表现](../../implementation/combat/melee-action-presentation-20261009.md) | `melee-action-presentation-20261009.md` |
| [怪物死亡动画链修复（B28）](../../implementation/scene/monster-death-presentation-b28-20261009.md) | `monster-death-presentation-b28-20261009.md` |
| [玩家死亡不同步及死亡后移动修复](../../implementation/combat/player-death-repair-20261010.md) | `player-death-repair-20261010.md` |
| [玩家目标缓存、怪物最终属性候选与当前结果协议接入（B16/I12）](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md) | `ordinary-attack-cache-adaptation-b16-20261009.md` |
| [当前普通命中共用属性结果缓存：B16](../../implementation/combat/ordinary-attack-result-cache-b16-20261009.md) | `ordinary-attack-result-cache-b16-20261009.md` |
| [普通怪对玩家近战的最小适配方案（B13）](../../implementation/combat/ordinary-combat-adaptation-plan-20261009.md) | `ordinary-combat-adaptation-plan-20261009.md` |
| [普通生物战斗属性当前输入（B13）](../../implementation/combat/ordinary-combat-attributes-20261009.md) | `ordinary-combat-attributes-20261009.md` |
| [当前显式普通动作与共享攻击接入边界：B18](../../implementation/combat/ordinary-explicit-actions-b18-20261009.md) | `ordinary-explicit-actions-b18-20261009.md` |
| [普通怪对玩家的独立近战伤害候选（B14）](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md) | `ordinary-melee-damage-candidate-b14-20261009.md` |
| [当前普通结果资源与起手责任：B17](../../implementation/combat/ordinary-result-resources-b17-20261009.md) | `ordinary-result-resources-b17-20261009.md` |
| [当前普通技能输入：距离与伤害系数消费者](../../implementation/combat/ordinary-skill-inputs.md) | `ordinary-skill-inputs.md` |
| [当前普通技能目标距离与资料接入（B12）](../../implementation/combat/ordinary-skill-target-distance-20261009.md) | `ordinary-skill-target-distance-20261009.md` |
| [B14 当前玩家最终防御、闪躲属性映射](../../implementation/character/player-combat-attributes-b14-20261009.md) | `player-combat-attributes-b14-20261009.md` |
| [B15 当前玩家防御、闪躲缓存字段与基础面板消费链](../../implementation/character/player-combat-attributes-b15-20261009.md) | `player-combat-attributes-b15-20261009.md` |
| [职业学习条件与初始技能下发](../../implementation/character/player-initial-skills.md) | `player-initial-skills.md` |
| [冒险之路当前资料、原生状态与被动效果边界](../../implementation/character/adventure-road-current-20261011.md) | `adventure-road-current-20261011.md` |
| [冒险之路中央属性、统一来源与技能有效等级](../../implementation/character/adventure-road-central-attributes-20261011.md) | `adventure-road-central-attributes-20261011.md` |
| [冒险之路当前原生消息](protocols/adventure-road.18.0.1.58.md) | `adventure-road.18.0.1.58.md` |
| [攻击 / 防御属性点当前资料与六轴接入](../../implementation/character/player-stat-points-current-20261011.md) | `player-stat-points-current-20261011.md` |
| [攻击 / 防御属性点当前原生消息](protocols/player-stat-points.18.0.1.58.md) | `player-stat-points.18.0.1.58.md` |
| [B20 玩家普通裁定、生成职责与实机交互记录](../../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md) | `player-melee-candidate-and-npc-b20-20261009.md` |
| [B19 当前玩家进攻缓存字段与独立共享快照](../../implementation/character/player-offensive-attributes-b19-20261009.md) | `player-offensive-attributes-b19-20261009.md` |
| [B19 玩家普通请求、进攻快照与生成事件边界](../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md) | `player-ordinary-attack-adaptation-b19-20261009.md` |
| [玩家普通近战输入与共享实例执行接入（B20）](../../implementation/combat/player-ordinary-combat-adaptation-b20-20261009.md) | `player-ordinary-combat-adaptation-b20-20261009.md` |
| [当前玩家普通攻击请求：B19](../../implementation/combat/player-ordinary-request-b19-20261009.md) | `player-ordinary-request-b19-20261009.md` |
| [玩家技能效果与怒气档位业务适配（B23）](../../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md) | `player-skill-effects-fury-adaptation-b23-20261009.md` |
| [当前版本职业技能与学习条件](../../research/impact/player-skill-targeting-catalog-20261009.md) | `player-skill-targeting-catalog-20261009.md` |
| [当前目标技能定时适配（B23）](../../implementation/combat/player-skill-timing-adaptation-b23-20261009.md) | `player-skill-timing-adaptation-b23-20261009.md` |
| [当前Impact技能战斗字段映射](../../implementation/combat/skill-combat-data.md) | `skill-combat-data.md` |
| [全职业技能与源核炮战斗修复进展](../../implementation/combat/all-profession-skill-combat-repair-20261010.md) | `all-profession-skill-combat-repair-20261010.md` |
| [控制宏生成的系统子效果与当前 buff 缓存](../../implementation/combat/skill-control-system-effects-20261010.md) | `skill-control-system-effects-20261010.md` |
| [宏1082子效果等级修正](../../implementation/combat/skill-next-effect-zero-level-20261010.md) | `skill-next-effect-zero-level-20261010.md` |
| [普通 buff 悬停的公式等级与周期字段](../../implementation/combat/skill-buff-hover-metadata-20261010.md) | `skill-buff-hover-metadata-20261010.md` |
| [技能根效果的选定公式记录与等级来源](../../implementation/combat/skill-root-selected-reference-20261010.md) | `skill-root-selected-reference-20261010.md` |
| [技能来源状态资格与根类型排除字段追踪](../../implementation/combat/skill-source-modifier-qualification-20261010.md) | `skill-source-modifier-qualification-20261010.md` |
| [技能效果运行时的场景归属](../../implementation/combat/skill-scene-runtime-selection-20261010.md) | `skill-scene-runtime-selection-20261010.md` |
| [定目标斧技能的怒气：当前字段、通知与 V15 候选状态](../../implementation/combat/skill-fury-chain-20261009.md) | `skill-fury-chain-20261009.md` |
| [当前技能日志传输与怒气图标证据](../../implementation/combat/skill-native-transport-and-fury-buffs-20261009.md) | `skill-native-transport-and-fury-buffs-20261009.md` |
| [横扫斩的完整范围与动作链（B28）](../../implementation/combat/sweep-skill-chain-b28-20261009.md) | `sweep-skill-chain-b28-20261009.md` |
| [当前目标技能的公式输入与动作映射（B23）](../../implementation/combat/targeted-skill-current-inputs-b23-20261009.md) | `targeted-skill-current-inputs-b23-20261009.md` |
| [星天球宏与职业公共链接入（2026-10-13）](../../implementation/combat/starball-public-chain-20261013.md) | `starball-public-chain-20261013.md` |
| [星天球2121与范围队友续补（2026-10-13）](../../implementation/combat/starball-2121-party-followup-20261013.md) | `starball-2121-party-followup-20261013.md` |
| [圣剑与影舞施放被固定HP装备事件资格阻断](../../implementation/combat/holy-equipment-refusal-20261013.md) | `holy-equipment-refusal-20261013.md` |
| [施法者离场后目标效果不消失（2026-10-13）](../../implementation/combat/combat-effect-departed-caster-expiry-20261013.md) | `combat-effect-departed-caster-expiry-20261013.md` |
| [战斗计算重点漏算修复（2026-10-13）](../../implementation/combat/combat-priority-fixes-20261013.md) | `combat-priority-fixes-20261013.md` |
| [战斗计算与技能覆盖审查（2026-10-13）](../../validation/combat-calculation-skill-coverage-review-20261013.md) | `combat-calculation-skill-coverage-review-20261013.md` |
| [武器专精资料、协议和业务接线（2026-10-13）](../../implementation/combat/weapon-expert-integration-20261013.md) | `weapon-expert-integration-20261013.md` |
| [圣焰关联领域的地面表现补齐（2026-10-12）](../../implementation/combat/holy-ground-field-presentation-20261012.md) | `holy-ground-field-presentation-20261012.md` |
| [太刀与普攻被装备资格阻断：事件头读取及2148受物理暴击触发](../../implementation/combat/tachi-equipment-refusal-20261013.md) | `tachi-equipment-refusal-20261013.md` |
| [太刀出招通知回退：完整动作、特效与蓄力释放](../../validation/tachi-animation-regression-20261013.md) | `tachi-animation-regression-20261013.md` |
| [太刀我流 0.1 秒 CD：Impact 客户端冷却取整证据与适配](../../implementation/combat/tachi-cooldown-truncation-20261012.md) | `tachi-cooldown-truncation-20261012.md` |
| [我流零冷却与居合斩短按、刀气修复](../../implementation/combat/tachi-input-projectile-followup-20261013.md) | `tachi-input-projectile-followup-20261013.md` |
| [暗牙突与我流：V15 控制流程及当前候选适配](../../implementation/combat/tachi-two-skill-keeping-20261012.md) | `tachi-two-skill-keeping-20261012.md` |
| [太刀技能整类接入](../../implementation/combat/tachi-skill-integration-20261012.md) | `tachi-skill-integration-20261012.md` |
| [手里剑无伤害与风遁无效果续修（2026-10-12）](../../implementation/combat/shuriken-damage-followup-20261012.md) | `shuriken-damage-followup-20261012.md` |
| [药剂内存恢复、未知请求和奖励入口修复](../../implementation/combat/combat-recovery-memory-20261012.md) | `combat-recovery-memory-20261012.md` |
| [13:55–13:56实机战斗卡顿日志核对](../../validation/combat-latency-log-review-20261012.md) | `combat-latency-log-review-20261012.md` |
| [战斗装备内存快照与资源事务优化](../../implementation/combat/combat-equipment-snapshot-20261012.md) | `combat-equipment-snapshot-20261012.md` |
| [GM经验、等级、召唤与目标死亡命令](../../implementation/tools/gm-gameplay-commands-20261011.md) | `gm-gameplay-commands-20261011.md` |
| [GM无敌模式](../../implementation/tools/gm-god-mode-20261011.md) | `gm-god-mode-20261011.md` |
| [圣剑主动技能、圣能与通用领域接入（2026-10-11）](../../implementation/combat/holy-sword-skill-20261011.md) | `holy-sword-skill-20261011.md` |
| [圣剑蓄力动作与进度条（2026-10-12）](../../implementation/combat/holy-sword-preparation-20261012.md) | `holy-sword-preparation-20261012.md` |
| [玩家施法位移与圣剑跃击接线](../../implementation/combat/player-skill-cast-movement-20261012.md) | `player-skill-cast-movement-20261012.md` |
| [圣剑短按、蓄力松开及成功出招中断修复](../../implementation/combat/holy-sword-held-release-20261012.md) | `holy-sword-held-release-20261012.md` |
| [圣剑自身施法与弹跳目标发布修复（2026-10-12）](../../implementation/combat/holy-centered-chain-20261012.md) | `holy-centered-chain-20261012.md` |
| [圣裁爆发动作、霜冰领域与接力出招续查（2026-10-12）](../../implementation/combat/holy-presentation-followup-20261012.md) | `holy-presentation-followup-20261012.md` |
| [圣剑三技能按V15流程适配当前Impact（2026-10-12）](../../implementation/combat/holy-v15-flow-adaptation-20261012.md) | `holy-v15-flow-adaptation-20261012.md` |
| [周期Buff重复新增包修复（2026-10-12）](../../implementation/combat/periodic-buff-display-20261012.md) | `periodic-buff-display-20261012.md` |
| [翔天术与急降实现研究](../../implementation/combat/player-glide-dive-research-20261013.md) | `player-glide-dive-research-20261013.md` |
| [翔天术与急降效果层接入](../../implementation/combat/player-glide-dive-effects-20261013.md) | `player-glide-dive-effects-20261013.md` |
| [太刀动作衔接、保持节奏与满蓄力表现](../../implementation/combat/tachi-motion-cadence-20261013.md) | `tachi-motion-cadence-20261013.md` |
| [我流持续动作的发送抖动修复](../../implementation/combat/tachi-keeping-publication-20261013.md) | `tachi-keeping-publication-20261013.md` |
| [暗牙突：突刺动作与突进同时启动（2026-10-13）](../../implementation/combat/tachi-dash-concurrent-action-20261013.md) | `tachi-dash-concurrent-action-20261013.md` |
| [我流人物停顿：保持动作状态与原生命中停顿](../../implementation/combat/tachi-keeping-native-hit-stop-20261013.md) | `tachi-keeping-native-hit-stop-20261013.md` |
| [我流动作仍停顿：V15通知续接与当前循环字段复核](../../implementation/combat/tachi-keeping-loop-evidence-20261013.md) | `tachi-keeping-loop-evidence-20261013.md` |
| [风遁持续风场高度修正（2026-10-13）](../../implementation/combat/shuriken-ground-height-20261013.md) | `shuriken-ground-height-20261013.md` |
| [当前效果宏处理入口统计（2026-10-11）](../../validation/effect-macro-implementation-inventory-20261011.md) | `effect-macro-implementation-inventory-20261011.md` |
| [当前 Impact 逐技能根效果与宏（2026-10-11）](../../research/impact/impact-skill-root-macro-details-20261011.md) | `impact-skill-root-macro-details-20261011.md` |
| [当前职业技能1084逐槽描述对照（2026-10-11）](../../research/impact/impact-profession-1084-details-20261011.md) | `impact-profession-1084-details-20261011.md` |

<a id="category-9"></a>

## Impact 物品、商店、商城与装备

| 文档 | 文件 |
| --- | --- |
| [可使用道具分类、统一入口与字段映射](../../implementation/items/item-use-routing-20261010.md) | `item-use-routing-20261010.md` |
| [冒险百科本地资料、空列表门控与兑换请求](../../implementation/character/adventure-encyclopedia-data-20261011.md) | `adventure-encyclopedia-data-20261011.md` |
| [冒险百科神域点数消费接入](../../implementation/character/adventure-encyclopedia-exchange-20261012.md) | `adventure-encyclopedia-exchange-20261012.md` |
| [NPC 商店 P1 首批：普通金币钓具与鱼饵（2026-10-09）](../../implementation/items/npc-shop-p1-fishing-purchase-20261009.md) | `npc-shop-p1-fishing-purchase-20261009.md` |
| [强化 RMI 台账、实现与 V15 差异核对](../../validation/strengthening-rmi-v15-audit-20261009.md) | `strengthening-rmi-v15-audit-20261009.md` |
| [全职业主武器穿戴修正](../../implementation/items/all-profession-main-weapon-equipment-20261009.md) | `all-profession-main-weapon-equipment-20261009.md` |
| [剩余防具、饰品、副武与钓具通用穿戴](../../implementation/items/remaining-equipment-wearing-20261011.md) | `remaining-equipment-wearing-20261011.md` |
| [战利品穿戴、常驻属性与装备事件接入](../../implementation/items/trophy-equipment-events-20261013.md) | `trophy-equipment-events-20261013.md` |
| [特殊资格、原生选职与饰品强化](../../implementation/items/equipment-qualification-class-accessory-20261011.md) | `equipment-qualification-class-accessory-20261011.md` |
| [当前副武器重置券专用流程](../../implementation/items/weapon-class-reset-scroll-20261011.md) | `weapon-class-reset-scroll-20261011.md` |
| [时装穿脱与自身模型刷新](../../implementation/items/costume-equipment.md) | `costume-equipment.md` |
| [时装属性、洗炼与附魔研究（2026-10-13）](../../implementation/items/costume-attributes-reroll-enchant-20261013.md) | `costume-attributes-reroll-enchant-20261013.md` |
| [时装能力与附魔协议（Impact58）](protocols/costume-abilities.18.0.1.58.md) | `C56951 / S50873 / C21783 / DataItem bits6..15` |
| [装备强化：当前资料、客户端入口与协议线索](../../implementation/items/equipment-strengthening-20261008.md) | `equipment-strengthening-20261008.md` |
| [Impact 初始装备与物品定义](../../implementation/character/initial-inventory-data.md) | `initial-inventory-data.md` |
| [C5016 带数量使用：即时个人货币子链](../../implementation/items/item-batch-currency-chain-20261009.md) | `item-batch-currency-chain-20261009.md` |
| [当前特殊货币与存储字段](../../implementation/items/special-currency-storage-20261010.md) | `special-currency-storage-20261010.md` |
| [C5016 箱包家族：当前经营内容来源与 V15 抽组选取候选](../../implementation/items/item-batch-fortune-source-20261009.md) | `item-batch-fortune-source-20261009.md` |
| [商城主分类与子页签](../../implementation/items/item-mall-categories.md) | `item-mall-categories.md` |
| [商城关键词检索、体型筛选与无效商品下架](../../implementation/items/item-mall-search-listing-20261011.md) | `item-mall-search-listing-20261011.md` |
| [官服商城定向采集与离线过滤](../../implementation/items/item-mall-capture-20261011.md) | `item-mall-capture-20261011.md` |
| [商城试衣间的独立消息与本轮采集覆盖](../../implementation/items/item-mall-dressroom-capture-20261011.md) | `item-mall-dressroom-capture-20261011.md` |
| [商城炼金、流星花园与英雄远征的采集边界](../../implementation/items/item-mall-activities-capture-20261011.md) | `item-mall-activities-capture-20261011.md` |
| [独立商城运营目录与GM管理](../../implementation/items/item-mall-management-20261011.md) | `item-mall-management-20261011.md` |
| [商城目录树与炼金、许愿池、英雄远征配置](../../implementation/items/item-mall-configuration-20261011.md) | `item-mall-configuration-20261011.md` |
| [商城账号限购、原子计数与购买等待边界](../../implementation/items/item-mall-purchase-limits-20261012.md) | `item-mall-purchase-limits-20261012.md` |
| [采集限购商品购买返回99：运营配置修复](../../implementation/items/item-mall-display-only-limits-20261013.md) | `item-mall-display-only-limits-20261013.md` |
| [商城限购数量标记恢复](../../implementation/items/item-mall-limit-display-20261013.md) | `item-mall-limit-display-20261013.md` |
| [商城剩余额度刷新与达到上限停用购买](../../implementation/items/item-mall-quota-refresh-20261013.md) | `item-mall-quota-refresh-20261013.md` |
| [商城资料库接入](../../implementation/items/item-mall-database.md) | `item-mall-database.md` |
| [GP / LP 铺的独立开启状态](../../implementation/items/item-mall-gp-lp-open.md) | `item-mall-gp-lp-open.md` |
| [官服商城与本地模板目录的差异](../../implementation/items/item-mall-official-content-gap.md) | `item-mall-official-content-gap.md` |
| [商城入口的两层门控](../../implementation/items/item-mall-open-state.md) | `item-mall-open-state.md` |
| [连续购买后的暂存列表延迟](../../implementation/items/item-mall-pending-delay-20261009.md) | `item-mall-pending-delay-20261009.md` |
| [资料驱动的物品使用：固定量持续 HP 恢复](../../implementation/items/item-use-data.md) | `item-use-data.md` |
| [普通装备店购买接入 B24](../../implementation/items/npc-equipment-shop-adaptation-b24-20261009.md) | `npc-equipment-shop-adaptation-b24-20261009.md` |
| [NPC10210／store514 装备实例创建适配](../../implementation/items/npc-equipment-shop-instance-adaptation-20261009.md) | `npc-equipment-shop-instance-adaptation-20261009.md` |
| [当前 NPC 对话与商店开窗边界（B20，2026-10-09）](../../implementation/quests/npc-interaction-boundary-b20-20261009.md) | `npc-interaction-boundary-b20-20261009.md` |
| [NPC 药水与时装购买修复 B29](../../implementation/items/npc-potion-costume-purchase-b29-20261009.md) | `npc-potion-costume-purchase-b29-20261009.md` |
| [当前 NPC 商店商品索引修复 B24](../../implementation/items/npc-shop-native-indices-b24-20261009.md) | `npc-shop-native-indices-b24-20261009.md` |
| [NPC 商店 P0/P1/P2 与首批接入（2026-10-09）](../../implementation/items/npc-shop-priorities-p0-20261009.md) | `npc-shop-priorities-p0-20261009.md` |
| [普通 NPC 购买成功链路 B23](../../implementation/items/npc-shop-purchase-adaptation-b23-20261009.md) | `npc-shop-purchase-adaptation-b23-20261009.md` |
| [普通NPC商店购买检查点 B22](../../implementation/items/npc-shop-purchase-checkpoint-b22-20261009.md) | `npc-shop-purchase-checkpoint-b22-20261009.md` |
| [当前 Impact NPC 商店支持清单（2026-10-09）](../../validation/npc-shop-support-inventory-20261009.md) | `npc-shop-support-inventory-20261009.md` |
| [品质词条进入装备与战斗贡献（B26，2026-10-09）](../../implementation/combat/quality-combo-combat-adaptation-b26-20261009.md) | `quality-combo-combat-adaptation-b26-20261009.md` |
| [当前武器组合词条清单（2026-10-10）](../../validation/current-weapon-affix-census-20261010.md) | `current-weapon-affix-census-20261010.md` |
| [当前金装的固定属性与效果](../../implementation/items/gold-equipment-fixed-effects-20261010.md) | `gold-equipment-fixed-effects-20261010.md` |
| [当前橙装的固定属性与效果](../../implementation/items/orange-equipment-fixed-effects-20261010.md) | `orange-equipment-fixed-effects-20261010.md` |
| [GM道具页与当前装备字段同步](../../implementation/tools/gm-item-equipment-reference-20261010.md) | `gm-item-equipment-reference-20261010.md` |
| [V15蝙蝠武器前缀与当前Impact对照](../../research/v15/v15-bat-weapon-prefix-comparison-20261010.md) | `v15-bat-weapon-prefix-comparison-20261010.md` |
| [强化实例到装备贡献与玩家属性的适配接口](../../implementation/items/strengthening-attribute-adaptation-20261009.md) | `strengthening-attribute-adaptation-20261009.md` |
| [显式属性基线与强化投影：源核炮暴击伤害消费](../../implementation/items/equipment-baseline-strengthening-consumption-20261010.md) | `equipment-baseline-strengthening-consumption-20261010.md` |
| [实例六品质与强化属性合成（2026-10-09）](../../implementation/items/strengthening-quality-attribute-adaptation-20261009.md) | `strengthening-quality-attribute-adaptation-20261009.md` |
| [普通道具使用与开箱统一内存处理](../../implementation/items/ordinary-item-memory-async-20261013.md) | `ordinary-item-memory-async-20261013.md` |
| [货币奖励消耗品盘点与固定奖励整类接入](../../implementation/items/item-currencies-20261013.md) | `item-currencies-20261013.md` |
| [奖励分类频道与物品获得 UI 补接](../../implementation/quests/reward-channel-pickup-ui-20261013.md) | `reward-channel-pickup-ui-20261013.md` |
| [基础背包整理接线与当前完成包](../../implementation/items/inventory-organization-20261013.md) | `inventory-organization-20261013.md` |
| [坐骑资料、骑乘协议与业务边界研究](../../implementation/scene/mount-system-research-20261013.md) | `mount-system-research-20261013.md` |
| [生活技能 RMI 与静态资料初步盘点（2026-10-13）](../../implementation/character/life-skills-rmi-static-survey-20261013.md) | `life-skills-rmi-static-survey-20261013.md` |
| [道具与 NPC 商品字段语义（2026-10-11）](../../implementation/items/item-field-semantics-20261011.md) | `item-field-semantics-20261011.md` |
| [道具主表剩余 27 列追踪（2026-10-11）](../../implementation/items/item-main-fields-remaining-20261011.md) | `item-main-fields-remaining-20261011.md` |
| [普通装备生成规则与公共入口（2026-10-10）](../../implementation/items/equipment-generation-rules-20261010.md) | `equipment-generation-rules-20261010.md` |
| [物品图标品质颜色与旧实例修复](../../implementation/items/item-icon-quality-20261011.md) | `item-icon-quality-20261011.md` |
| [武器箱开启：自选、随机奖励与公共装备生成](../../implementation/items/weapon-box-opening-20261010.md) | `weapon-box-opening-20261010.md` |
| [武器箱、防具箱、饰品箱统一开启范围](../../implementation/items/equipment-box-support-20261010.md) | `equipment-box-support-20261010.md` |
| [礼包普通物品与混合装备奖励接入（2026-10-13）](../../implementation/items/item-gift-bundles-20261013.md) | `item-gift-bundles-20261013.md` |
| [一般属性Buff药剂：公共生命周期接入（2026-10-13）](../../implementation/items/item-attribute-buffs-20261013.md) | `item-attribute-buffs-20261013.md` |
| [当前道具使用入口覆盖率（2026-10-13）](../../implementation/items/item-use-coverage-20261013.md) | `item-use-coverage-20261013.md` |

<a id="category-10"></a>

## Impact 任务与源神

| 文档 | 文件 |
| --- | --- |
| [源神 RMI 台账、当前实现与 V15 差异](../../validation/eidolon-rmi-v15-audit-20261009.md) | `eidolon-rmi-v15-audit-20261009.md` |
| [源神获得召唤与洗炼](../../implementation/character/eidolon-system-20261008.md) | `eidolon-system-20261008.md` |
| [源神小助手显示门控](../../implementation/character/eudemon-little-helper.md) | `eudemon-little-helper.md` |
| [游戏任务系统线索（2026-10-08）](../../implementation/quests/quest-system-clues-20261008.md) | `quest-system-clues-20261008.md` |
| [普通任务原生宏与事务消费者：第一批候选实现](../../implementation/quests/quest-native-lifecycle-candidate-20261010.md) | `quest-native-lifecycle-candidate-20261010.md` |
| [当前任务 RewardExp 与成长事务接口接入](../../implementation/quests/quest-reward-experience-integration-20261010.md) | `quest-reward-experience-integration-20261010.md` |
| [任务3227点击无响应：网络入口与普通子集](../../implementation/quests/quest-click-3227-network-20261010.md) | `quest-click-3227-network-20261010.md` |
| [后续职业任务接取与打怪目标修复](../../implementation/quests/quest-starter-branches-20261010.md) | `quest-starter-branches-20261010.md` |
| [任务延迟、后续开窗与跳跳兔数量更新](../../implementation/quests/quest-flow-latency-and-kill-progress-20261010.md) | `quest-flow-latency-and-kill-progress-20261010.md` |
| [任务前置缺口清单与日志完整同步](../../implementation/quests/quest-prerequisites-and-diary-sync-20261010.md) | `quest-prerequisites-and-diary-sync-20261010.md` |
| [任务锤与同类工具覆盖调查及272种清单](../../validation/quest-tool-family-audit-20261010.md) | `quest-tool-family-audit-20261010.md` |
| [任务工具统一接入、工人事件链与3235 TCP](../../implementation/quests/quest-tool-integration-20261010.md) | `quest-tool-integration-20261010.md` |
| [任务工具实际故障、V15事件链与共用执行器](../../implementation/scene/scene-events-common-executor-20261010.md) | `scene-events-common-executor-20261010.md` |
| [3236完整控制本人系统子效果](../../implementation/quests/quest-full-control-self-system-effects-20261010.md) | `quest-full-control-self-system-effects-20261010.md` |
| [3236接取、MC事件入口与完整剧情链验证](../../implementation/quests/quest-scene-event-acceptance-20261010.md) | `quest-scene-event-acceptance-20261010.md` |
| [当前场景屏幕文字、动作与台词通知](protocols/scene-script-notifications.18.0.1.58.md) | `scene-script-notifications.18.0.1.58.md` |
| [任务卡开窗后被NPC关闭回包重置（2026-10-13）](../../validation/quest-card-native-close-regression-20261013.md) | `quest-card-native-close-regression-20261013.md` |
| [任务事实批量读取与事务回执复用（2026-10-12）](../../implementation/quests/quest-query-batching-20261012.md) | `quest-query-batching-20261012.md` |
| [死亡奖励与异步角色资产的交叉核对](../../implementation/quests/death-reward-async-overlap-20261012.md) | `death-reward-async-overlap-20261012.md` |
| [死亡奖励 PG 往返收敛（2026-10-12）](../../implementation/quests/death-reward-pg-roundtrips-20261012.md) | `death-reward-pg-roundtrips-20261012.md` |
| [任务事件提交后通知与取消数据库轮询（2026-10-12）](../../implementation/quests/quest-event-notifications-20261012.md) | `quest-event-notifications-20261012.md` |
| [任务未知列的当前客户端消费者续追（2026-10-11）](../../implementation/quests/quest-field-consumers-20261011.md) | `quest-field-consumers-20261011.md` |
| [任务字段语义续追与正式列名迁移（2026-10-11）](../../implementation/quests/quest-field-semantics-continued-20261011.md) | `quest-field-semantics-continued-20261011.md` |
| [任务传送、源神阶段奖励与体型事件公共接线](../../implementation/quests/quest-transfer-eidolon-gender-20261011.md) | `quest-transfer-eidolon-gender-20261011.md` |
| [交付任务升级后断线：运行时属性回执缺失](../../implementation/quests/quest-turnin-growth-disconnect-20261011.md) | `quest-turnin-growth-disconnect-20261011.md` |
| [任务奖励实例、升级属性与后续任务衔接公共链](../../implementation/quests/quest-reward-chain-20261011.md) | `quest-reward-chain-20261011.md` |
| [任务公共能力整类补齐：首批与缺口台账](../../implementation/quests/quest-capability-families-20261011.md) | `quest-capability-families-20261011.md` |
| [采集、任务物品自动入包与数量同步（2026-10-11）](../../implementation/quests/quest-gather-inventory-progress-20261011.md) | `quest-gather-inventory-progress-20261011.md` |
| [采集距离、准备动作与结束状态修复（2026-10-11）](../../implementation/quests/quest-gather-motion-20261011.md) | `quest-gather-motion-20261011.md` |
| [任务物品公共转交与领取（2026-10-11）](../../implementation/quests/quest-npc-item-transfer-families-20261011.md) | `quest-npc-item-transfer-families-20261011.md` |
| [任务 Buff 观察公共能力与后续生产者缺口（2026-10-11）](../../implementation/quests/quest-buff-observer-families-20261011.md) | `quest-buff-observer-families-20261011.md` |
| [任务 Buff 原子回收公共能力（2026-10-11）](../../implementation/quests/quest-buff-recycling-families-20261011.md) | `quest-buff-recycling-families-20261011.md` |
| [自身任务道具施用与事件生产链（2026-10-11）](../../implementation/quests/quest-self-item-event-chain-20261011.md) | `quest-self-item-event-chain-20261011.md` |
| [212种自身事件道具：公共能力阻断与生产链（2026-10-11）](../../implementation/quests/quest-self-item-capability-families-20261011.md) | `quest-self-item-capability-families-20261011.md` |
| [道具效果生命周期与生成器事件生产链（2026-10-11）](../../implementation/quests/quest-item-effect-lifecycle-20261011.md) | `quest-item-effect-lifecycle-20261011.md` |
| [效果宏与 BuffCheck 公共接线（2026-10-11）](../../implementation/quests/quest-effect-macros-buffcheck-20261011.md) | `quest-effect-macros-buffcheck-20261011.md` |
| [1070召唤与生成器击杀玩家上下文（2026-10-11）](../../implementation/quests/quest-summon-player-context-20261011.md) | `quest-summon-player-context-20261011.md` |
| [捕鸟模式2与1070特殊召唤呈现（2026-10-11）](../../implementation/quests/quest-patrol-summon-presentation-20261011.md) | `quest-patrol-summon-presentation-20261011.md` |
| [死亡奖励内存接纳与后台保存](../../implementation/quests/death-reward-memory-admission-20261012.md) | `death-reward-memory-admission-20261012.md` |
| [死亡意图落盘与同场景观察者隔离](../../implementation/combat/death-journal-observer-isolation-20261012.md) | `death-journal-observer-isolation-20261012.md` |

<a id="category-11"></a>

## V15 登记、对照与研究入口

| 文档 | 文件 |
| --- | --- |
| [公开服务端参考资源调查](../../implementation/combat/public-server-reference-20261008.md) | `public-server-reference-20261008.md` |
| [V15 ZoneServer 与 Impact RMI 注册对照](../../research/v15/v15-impact-rmi-comparison-20261009.md) | `v15-impact-rmi-comparison-20261009.md` |
| [当前实现与 V15：战斗、技能、属性和移动审计](../../research/v15/v15-implementation-audit-combat.md) | `v15-implementation-audit-combat.md` |
| [V15 对照：背包、穿脱、使用/buff、商城与强化实现审计](../../research/v15/v15-implementation-audit-items.md) | `v15-implementation-audit-items.md` |
| [当前实现审计：场景、野怪 AI、任务与副本](../../research/v15/v15-implementation-audit-world.md) | `v15-implementation-audit-world.md` |
| [当前实现与V15参考端的差异审计](../../research/v15/v15-implementation-gap-audit-20261008.md) | `v15-implementation-gap-audit-20261008.md` |
| [V15 MissionServer 网络注册表补全（B22）](../../research/v15/v15-mission-rmi-registry-b22-20261009.md) | `v15-mission-rmi-registry-b22-20261009.md` |
| [V15 参考研究：野外、副本与战斗入口](../../research/v15/v15-runtime-research-summary.md) | `v15-runtime-research-summary.md` |
| [V15 Mission持久化消费者：缓存、周期保存、PG连接与故障策略](../../research/v15/v15-mission-persistence-consumer-20261013.md) | `v15-mission-persistence-consumer-20261013.md` |
| [V15实时玩法与存档交接：百人单服可借鉴边界](../../research/v15/v15-gameplay-persistence-reference-20261013.md) | `v15-gameplay-persistence-reference-20261013.md` |
| [V15 ZoneServer事件循环、数据库交接与锁证据（2026-10-12）](../../research/v15/v15-event-loop-database-locking-20261012.md) | `v15-event-loop-database-locking-20261012.md` |

<a id="category-12"></a>

## V15 场景、生成器与 AI

| 文档 | 文件 |
| --- | --- |
| [V15 死亡清理、实体寿命与生成器边界（B12）](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md) | `v15-death-spawn-runtime-reconstruction-20261009.md` |
| [V15 副本与场景机制参考](../../research/v15/v15-dungeons-reference.md) | `v15-dungeons-reference.md` |
| [V15 普通 Hunt / Return 控制流重建（B11）](../../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md) | `v15-hunt-return-runtime-reconstruction-20261009.md` |
| [Mission 场景条件、启停与排期消费者（B21）](../../research/v15/v15-mission-scene-events-b21-20261009.md) | `v15-mission-scene-events-b21-20261009.md` |
| [Mission 数量补足、启停与死亡补刷（B21）](../../research/v15/v15-mission-spawn-population-b21-20261009.md) | `v15-mission-spawn-population-b21-20261009.md` |
| [V15 怪物战斗 AI 原生代码参考](../../research/v15/v15-monster-combat-ai-code.md) | `v15-monster-combat-ai-code.md` |
| [V15 怪物出生、移除与刷新边界（B02）](../../research/v15/v15-monster-spawn-reconstruction.md) | `v15-monster-spawn-reconstruction.md` |
| [V15 普通巡逻控制与 Impact 候选接入（B10）](../../research/v15/v15-patrol-runtime-reconstruction-20261009.md) | `v15-patrol-runtime-reconstruction-20261009.md` |
| [V15 场景生成事件与 Zone 消费边界（B10）](../../research/v15/v15-scene-spawn-event-reconstruction-20261009.md) | `v15-scene-spawn-event-reconstruction-20261009.md` |
| [V15 生成点定义与实体寿命消费者（B03）](../../research/v15/v15-spawn-definition-reconstruction.md) | `v15-spawn-definition-reconstruction.md` |
| [V15普通出生位置与巡逻策略（B08）](../../research/v15/v15-spawn-patrol-policy-reconstruction.md) | `v15-spawn-patrol-policy-reconstruction.md` |
| [V15 生成数量、补刷排期与可实现生命周期边界（B20）](../../research/v15/v15-spawn-population-reconstruction-b20-20261009.md) | `v15-spawn-population-reconstruction-b20-20261009.md` |
| [V15实体更新事件容器与实时调度还原（B05）](../../research/v15/v15-update-event-scheduling-reconstruction.md) | `v15-update-event-scheduling-reconstruction.md` |
| [V15 参考包：野外生物、AI、巡逻与掉落](../../research/v15/v15-wild-monsters-reference.md) | `v15-wild-monsters-reference.md` |
| [V15 Zone 出生位置、回程锚点与实体生命周期（B15）](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md) | `v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md` |

<a id="category-13"></a>

## V15 战斗、技能、属性与效果

| 文档 | 文件 |
| --- | --- |
| [V15 普通 AI 参数、主动资格与选敌入口（B11）](../../research/v15/v15-ai-parameters-targeting-reconstruction-20261009.md) | `v15-ai-parameters-targeting-reconstruction-20261009.md` |
| [V15 技能属性修正与随机伤害下限](../../research/v15/v15-attribute-damage-reconstruction.md) | `v15-attribute-damage-reconstruction.md` |
| [V15角色基础成长与等级选行还原（B04）](../../research/v15/v15-base-growth-reconstruction.md) | `v15-base-growth-reconstruction.md` |
| [V15普通生物基础与动态属性（B07）](../../research/v15/v15-biology-attribute-reconstruction.md) | `v15-biology-attribute-reconstruction.md` |
| [V15：施法时间与技能冷却算法还原](../../research/v15/v15-cast-cooldown-reconstruction.md) | `v15-cast-cooldown-reconstruction.md` |
| [V15施法资源、材料消耗与打断还原（B03）](../../research/v15/v15-cast-resource-interruption-reconstruction.md) | `v15-cast-resource-interruption-reconstruction.md` |
| [V15：共享技能冷却、施法门控与保存恢复](../../research/v15/v15-cast-state-persistence-reconstruction.md) | `v15-cast-state-persistence-reconstruction.md` |
| [V15 ZoneServer 的命中、伤害与 HP 提交](../../research/v15/v15-combat-calculation-code.md) | `v15-combat-calculation-code.md` |
| [V15命中、闪避与防御换算参数（B06）](../../research/v15/v15-combat-rate-parameters-reconstruction.md) | `v15-combat-rate-parameters-reconstruction.md` |
| [V15 服务端资料的战斗参考](../../research/v15/v15-combat-reference.md) | `v15-combat-reference.md` |
| [V15 ZoneServer：战斗职责与处理链](../../research/v15/v15-combat-server-authority.md) | `v15-combat-server-authority.md` |
| [V15动态属性getter还原（B03）](../../research/v15/v15-dynamic-attribute-reconstruction.md) | `v15-dynamic-attribute-reconstruction.md` |
| [V15 效果命令与可逆属性修改还原（B02）](../../research/v15/v15-effect-command-reconstruction.md) | `v15-effect-command-reconstruction.md` |
| [V15 Enchant 通用运行时还原（B01）](../../research/v15/v15-enchant-runtime-reconstruction.md) | `v15-enchant-runtime-reconstruction.md` |
| [V15 仇恨、攻击目标与奖励归属还原（B02）](../../research/v15/v15-hate-ownership-reconstruction.md) | `v15-hate-ownership-reconstruction.md` |
| [V15 HP损伤与治疗提交](../../research/v15/v15-hp-damage-healing-reconstruction.md) | `v15-hp-damage-healing-reconstruction.md` |
| [V15 普通攻击执行、计时与返程恢复（B12）](../../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md) | `v15-ordinary-attack-execution-reconstruction-20261009.md` |
| [V15 普通攻击通知与当前最小接入候选（B17）](../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md) | `v15-ordinary-attack-notification-reconstruction-b17-20261009.md` |
| [V15 玩家普通攻击的空命中切片回退（B26）](../../research/v15/v15-player-kfm-fallback-b26-20261009.md) | `v15-player-kfm-fallback-b26-20261009.md` |
| [V15 玩家对普通怪物的普攻裁定与时序（B19）](../../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md) | `v15-player-ordinary-attack-reconstruction-b19-20261009.md` |
| [V15手里剑能量恢复与虚无队列使用还原（B04）](../../research/v15/v15-profession-resource-reconstruction.md) | `v15-profession-resource-reconstruction.md` |
| [V15 ZoneServer：施法距离与范围目标代码](../../research/v15/v15-spell-range-code.md) | `v15-spell-range-code.md` |
| [V15技能目标与敌我关系还原（B04）](../../research/v15/v15-target-relation-reconstruction.md) | `v15-target-relation-reconstruction.md` |
| [V15圣剑、范围子效果与弹跳控制流复核（2026-10-12）](../../research/v15/v15-holy-control-flow-20261012.md) | `v15-holy-control-flow-20261012.md` |

<a id="category-14"></a>

## V15 装备、交互与奖励

| 文档 | 文件 |
| --- | --- |
| [V15 普通怪死亡、经验与掉落代码还原（B01）](../../research/v15/v15-death-loot-reconstruction.md) | `v15-death-loot-reconstruction.md` |
| [V15装备属性合成算法还原 B01](../../research/v15/v15-equipment-attribute-reconstruction.md) | `v15-equipment-attribute-reconstruction.md` |
| [V15普通角色经验阈值与潜力点消费者（B05）](../../research/v15/v15-experience-points-reconstruction.md) | `v15-experience-points-reconstruction.md` |
| [V15 NPC 对话与商店业务参考](../../research/v15/v15-npc-interaction-business-20261009.md) | `v15-npc-interaction-business-20261009.md` |
| [V15 任务接取、目标完成与交付调用链](../../research/v15/v15-quest-lifecycle-reconstruction-20261010.md) | `v15-quest-lifecycle-reconstruction-20261010.md` |
| [V15 币种、好友经验与生产经验最终消费者（B05）](../../research/v15/v15-reward-consumer-reconstruction.md) | `v15-reward-consumer-reconstruction.md` |
| [V15 死亡奖励名单、队伍扩展与提交门槛（B03）](../../research/v15/v15-reward-qualification-reconstruction.md) | `v15-reward-qualification-reconstruction.md` |
| [V15 普通死亡金币、DKP、生产经验与积分提交（B04）](../../research/v15/v15-reward-submit-reconstruction.md) | `v15-reward-submit-reconstruction.md` |

<a id="category-15"></a>

## MMO运行基础、持久化与运行记录

| 文档 | 文件 |
| --- | --- |
| [MMO 入口、场景提交与连接流水测试部署](../../validation/mmo-pipeline-test-deployment-20261014.md) | `mmo-pipeline-test-deployment-20261014.md` |
| [MMO 改造：角色入口、场景共同提交和连接流水](../../implementation/services/mmo-entry-scene-connection-20261014.md) | `mmo-entry-scene-connection-20261014.md` |
| [角色旧入口纳入公平调度：受控异步续段](../../implementation/services/mmo-character-entry-scheduler-20261014.md) | `mmo-character-entry-scheduler-20261014.md` |
| [场景共同提交公共入口（2026-10-14）](../../implementation/services/mmo-scene-commit-foundation-20261014.md) | `mmo-scene-commit-foundation-20261014.md` |
| [MMO连接输入与输出流水收口（2026-10-14）](../../implementation/services/mmo-connection-pipeline-20261014.md) | `mmo-connection-pipeline-20261014.md` |
| [百人单服 MMO 改造：首批公共基础](../../implementation/services/mmo-foundation-first-batch-20261014.md) | `mmo-foundation-first-batch-20261014.md` |
| [Archive PG 公共执行、归属与固定回执（2026-10-14）](../../implementation/services/archive-pg-execution-20261014.md) | `archive-pg-execution-20261014.md` |
| [角色基础存储与普通成长的 Archive 边界](../../implementation/services/archive-character-storage-boundary-20261014.md) | `archive-character-storage-boundary-20261014.md` |
| [Game → Archive IPC 与管理入口（2026-10-14）](../../implementation/services/mmo-archive-ipc-client-20261014.md) | `mmo-archive-ipc-client-20261014.md` |
| [Game / Archive：首批纯值协议基础](../../implementation/services/persistence-contract-foundation-20261014.md) | `persistence-contract-foundation-20261014.md` |
| [Archive 独立宿主：P1 传输基础](../../implementation/services/archive-host-foundation-20261014.md) | `archive-host-foundation-20261014.md` |
| [进场卡住修复运行更新（2026-10-13）](../../deployments/inventory-entry-fix-deployment-20261013.md) | `inventory-entry-fix-deployment-20261013.md` |
| [换装、强化和任务内存入口运行升级](../../deployments/ordinary-module-memory-deployment-20261013.md) | `ordinary-module-memory-deployment-20261013.md` |
| [换装、强化和任务统一角色内存处理](../../implementation/services/ordinary-module-memory-20261013.md) | `ordinary-module-memory-20261013.md` |
| [任务内存提案与统一异步保存（2026-10-13）](../../implementation/quests/quest-memory-async-persistence-20261013.md) | `quest-memory-async-persistence-20261013.md` |
| [普通异步保存：百人压力后的容量、排队与请求入口优化](../../validation/async-persistence-pressure-optimization-20261013.md) | `async-persistence-pressure-optimization-20261013.md` |
| [服务端集中回归与多人协议压力](../../validation/concentrated-mmo-regression-20261013.md) | `concentrated-mmo-regression-20261013.md` |
| [集中回归未通过项（2026-10-13）](../../validation/concentrated-mmo-regression-failures-20261013.md) | `concentrated-mmo-regression-failures-20261013.md` |
| [在线HP内存化与退出保存](../../implementation/services/online-hp-memory-only-20261013.md) | `online-hp-memory-only-20261013.md` |
| [奖励等待、GM定位与资产／HP公平保存](../../implementation/services/cross-character-fair-persistence-20261013.md) | `cross-character-fair-persistence-20261013.md` |
| [紧急修复后的跨角色存储等待复核](../../implementation/services/remaining-cross-character-storage-waits-20261013.md) | `remaining-cross-character-storage-waits-20261013.md` |
| [多人 MMO 首批紧急正确性与角色隔离修复](../../implementation/services/mmo-urgent-correctness-20261013.md) | `mmo-urgent-correctness-20261013.md` |
| [多人 MMO 全仓代码审查与框架取舍](../../validation/mmo-code-review-20261013.md) | `mmo-code-review-20261013.md` |
| [共享PG容量与静态资料首次加载隔离（2026-10-13）](../../implementation/services/pool-static-isolation-20261013.md) | `pool-static-isolation-20261013.md` |
| [跨角色数据库等待放大：角色准入前移与商城余额只读（2026-10-13）](../../implementation/services/cross-role-connection-wait-20261013.md) | `cross-role-connection-wait-20261013.md` |
| [服务端完整编译部署（2026-10-12 19:13）](../../deployments/full-server-deployment-20261012-1913.md) | `full-server-deployment-20261012-1913.md` |
| [资产计算、持久工作池与HP调度隔离（2026-10-12）](../../implementation/services/asset-work-health-isolation-20261012.md) | `asset-work-health-isolation-20261012.md` |
| [商城目录、角色租约续期与场景活动配置解耦](../../implementation/services/mall-lease-activity-decoupling-20261012.md) | `mall-lease-activity-decoupling-20261012.md` |
| [不同职责共用锁及持锁I/O审查（2026-10-12）](../../validation/cross-responsibility-lock-audit-20261012.md#再审查仍有a拖住无关b的入口) | `cross-responsibility-lock-audit-20261012.md` |
| [场景持久提交、HP保存与奖励调度解耦](../../implementation/scene/scene-storage-decoupling-20261012.md) | `scene-storage-decoupling-20261012.md` |
| [共用开发库表与字段中文备注](../../implementation/tools/postgres-schema-comments-20261012.md) | `postgres-schema-comments-20261012.md` |
| [角色核心字段关系化存储](../../implementation/character/character-core-relational-storage-20261012.md) | `character-core-relational-storage-20261012.md` |
| [完整服务端部署与资产模式启用](../../deployments/asset-runtime-deployment-20261012.md) | `asset-runtime-deployment-20261012.md` |
| [任务目标与异步角色资产的即时投影适配（2026-10-12）](../../implementation/quests/quest-live-assets-projection-20261012.md) | `quest-live-assets-projection-20261012.md` |
| [任务链与异步角色资产的兼容核对（2026-10-12）](../../validation/quest-deferred-assets-compatibility-audit-20261012.md) | `quest-deferred-assets-compatibility-audit-20261012.md` |
| [普通战斗资产：内存接纳、角色顺序和异步 PG 保存](../../implementation/combat/combat-memory-assets-20261012.md) | `combat-memory-assets-20261012.md` |
| [不同职责共用锁及持锁I/O审查（2026-10-12）](../../validation/cross-responsibility-lock-audit-20261012.md) | `cross-responsibility-lock-audit-20261012.md` |
| [百人单服首批：角色资产入口、版本与普通购买异步保存](../../implementation/services/character-assets-memory-shop-20261012.md) | `character-assets-memory-shop-20261012.md` |
| [数据库操作问题与高价值事件现状（2026-10-12）](../../implementation/tools/database-operation-issues-20261012.md) | `database-operation-issues-20261012.md` |
| [任务链 PostgreSQL 高频访问审计（2026-10-12）](../../validation/quest-postgres-access-audit-20261012.md) | `quest-postgres-access-audit-20261012.md` |
| [PG 登录读取、连接准备与地面掉落投影优化](../../implementation/tools/postgres-login-ground-optimization-20261011.md) | `postgres-login-ground-optimization-20261011.md` |
| [业务高频写入续批：临时属性、死亡批次与掉落维护](../../implementation/services/business-high-frequency-write-optimization-20261011.md) | `business-high-frequency-write-optimization-20261011.md` |
| [业务与商城 PostgreSQL 迁移和运行切换](../../deployments/postgres-runtime-cutover-20261011.md) | `postgres-runtime-cutover-20261011.md` |
| [PG 公共连接池、事务入口与库存／货币并发样板](../../implementation/tools/postgres-foundation-assets-20261011.md) | `postgres-foundation-assets-20261011.md` |
| [除实时血量外的 SQLite 高频访问审计](../../validation/sqlite-high-frequency-write-audit-20261011.md) | `sqlite-high-frequency-write-audit-20261011.md` |
| [五类玩家通知与客户端自动伤害日志](../../implementation/combat/notification-routing-20261011.md) | `notification-routing-20261011.md` |
| [聊天广播与跨服路由：本地设计（历史本地设计，候选证据）](project/chat-routing-policy.md) | `chat-routing-policy.md` |
| [装备、强化与资产失效重载的公共读取入口](../../implementation/items/equipment-strengthening-asset-read-reuse-20261012.md) | `equipment-strengthening-asset-read-reuse-20261012.md` |
| [角色位置仅在会话退出时保存](../../implementation/character/character-location-exit-only-20261012.md) | `character-location-exit-only-20261012.md` |

<a id="category-16"></a>

## 工具、文档维护与架构参考

| 文档 | 文件 |
| --- | --- |
| [五服务S1公共契约与工程依赖首批](../../implementation/services/five-service-s1-engineering-foundation-20261014.md) | `five-service-s1-engineering-foundation-20261014.md` |
| [五服务公共值契约基础](../../implementation/services/five-service-contract-foundation-20261014.md) | `five-service-contract-foundation-20261014.md` |
| [五服务纯客户端协议提取](../../implementation/services/five-service-client-protocol-extraction-20261014.md) | `five-service-client-protocol-extraction-20261014.md` |
| [五服务共用Archive传输提取](../../implementation/services/five-service-transport-extraction-20261014.md) | `five-service-transport-extraction-20261014.md` |
| [五宿主与公共生命周期基础](../../implementation/services/five-service-host-lifecycle-foundation-20261014.md) | `five-service-host-lifecycle-foundation-20261014.md` |
| [五宿主公共Hosting生命周期](../../implementation/services/five-service-hosting-lifecycle-20261014.md) | `five-service-hosting-lifecycle-20261014.md` |
| [五宿主管理认证传输](../../implementation/services/five-service-control-transport-20261014.md) | `five-service-control-transport-20261014.md` |
| [Archive公共宿主生命周期接线](../../implementation/services/five-service-archive-host-lifecycle-20261014.md) | `five-service-archive-host-lifecycle-20261014.md` |
| [架构方向更新与过期文档清理](../../implementation/tools/documentation-direction-cleanup-20261014.md) | `documentation-direction-cleanup-20261014.md` |
| [现行约定、模块状态与历史记录三层整理](../../implementation/tools/documentation-three-layer-cleanup-20261014.md) | `documentation-three-layer-cleanup-20261014.md` |
| [AzerothCore 架构源码研究与 HXSY 借鉴边界](../../research/azerothcore/azerothcore-architecture-study-20261014.md) | `azerothcore-architecture-study-20261014.md` |
| [GM服务端编译、部署与重启界面](../../implementation/tools/gm-server-management-20261012.md) | `gm-server-management-20261012.md` |
| [业务数据库运营配置与统一热重载](../../implementation/tools/server-runtime-configuration-20261011.md) | `server-runtime-configuration-20261011.md` |
| [GM光效、声音与动作ID测试](../../implementation/tools/gm-presentation-testing-20261010.md) | `gm-presentation-testing-20261010.md` |
| [GM资源与动作目录及客户端预览](../../implementation/tools/gm-resource-browser-20261010.md) | `gm-resource-browser-20261010.md` |
| [AzerothCore Buff 生命周期研究与 HXSY 对照](../../research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md) | `azerothcore-buff-lifecycle-comparison-20261014.md` |
