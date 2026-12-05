# 完整文档目录

[阅读导航](README.md) · [模块最新状态](project/status.md) · [历史分类](history/README.md)。这里列在用正文与分类索引；每篇归档原文由相应分类表列全，不把历史研究重复列作当前规范。

## 现行约定

现行架构、职责、持久化、资料与开发规则。

| 文档 |
| --- |
| [普通玩法以内存为准，后台保存](project/async-gameplay-persistence-policy-20261013.md) |
| [静态资料结构与字段查询](project/client-data-query-schema.md) |
| [当前客户端静态资料库](project/client-reference-database.md) |
| [文档维护与正文更新](project/documentation-maintenance.md) |
| [高价值事件持久化约束](project/high-value-event-persistence-contract.md) |
| [IDA MCP端点与样本检查](project/ida-mcp-endpoints.md) |
| [IDA MCP等待、诊断与停止规则](project/ida-mcp-timeouts.md) |
| [工作区与在用文档目录](project/layout.md) |
| [模块职责与自主协作](project/module-ownership.md) |
| [五服务架构与部署契约](project/multi-service-deployment-plan-20261014.md) |
| [服务端参考、Impact 适配与交付约定](project/server-reference-policy.md) |
| [服务端复用与资源驱动约束](project/server-reuse-contract.md) |
| [模块最新状态](project/status.md) |

## 当前模块

每项业务的一份当前说明：权威、公共流程、支持边界与证据。

| 文档 |
| --- |
| [账号、角色与会话](modules/accounts.md) |
| [聊天范围与投递](modules/chat.md) |
| [技能、战斗与Buff公共执行](modules/combat.md) |
| [NPC商店、商城与共享货币](modules/commerce.md) |
| [源神原型与未闭合网络链](modules/eidolon.md) |
| [装备、品质、穿戴与永久属性](modules/equipment.md) |
| [GM、运营与服务管理](modules/gm.md) |
| [背包、道具与公共消耗](modules/inventory.md) |
| [本地登录器与SDK桥接](modules/launcher.md) |
| [生活技能、坐骑及其它未闭合玩法](modules/life-and-mounts.md) |
| [角色资产与Archive持久化](modules/persistence.md) |
| [等级、六轴、冒险之路与专精](modules/progression.md) |
| [任务、NPC与奖励](modules/quests.md) |
| [静态资料、模型与RMI登记](modules/resources.md) |
| [Map场景、移动、AI与事件](modules/scene.md) |
| [五服务运行与公共接线](modules/services.md) |
| [强化与加工](modules/strengthening.md) |

## 当前协议

当前Impact线格式、消费者、字段与未知语义。

| 文档 |
| --- |
| [Actor 属性覆写通知：Impact 18.0.1.58](protocols/actor-attribute-override.18.0.1.58.md) |
| [场景生物速度更新：Impact 18.0.1.58](protocols/actor-movement-speed.18.0.1.58.md) |
| [冒险之路原生消息（18.0.1.58）](protocols/adventure-road.18.0.1.58.md) |
| [生物死亡状态通知](protocols/biology-death-state.18.0.1.58.md) |
| [普通 buff 的添加、刷新与移除](protocols/buffs.md) |
| [角色面板造型更换（Impact 18.0.1.58）](protocols/character-appearance.18.0.1.58.md) |
| [当前玩家经验与等级同步](protocols/character-experience.18.0.1.58.md) |
| [普通玩家聊天收发协议（Impact 18.0.1.58）](protocols/chat-messages.18.0.1.58.md) |
| [自身职业资源通知 S8034：斧系怒气](protocols/class-resource-fury.md) |
| [时装能力与附魔协议（Impact 18.0.1.58）](protocols/costume-abilities.18.0.1.58.md) |
| [源神召唤与洗炼请求线索](protocols/eidolon-requests.md) |
| [装备强化请求：通用加工kind7](protocols/equipment-strengthening.md) |
| [当前客户端聊天框与本地测试 GM 命令](protocols/gm-chat.18.0.1.58.md) |
| [GM 光效、声音与附带动作消息（Impact 18.0.1.58）](protocols/gm-presentation.18.0.1.58.md) |
| [地面战利品（Impact 18.0.1.58）](protocols/ground-treasure.18.0.1.58.md) |
| [快捷栏保存与登录恢复](protocols/hotbars.18.0.1.58.md) |
| [本地背包与装备](protocols/inventory.md) |
| [商城交易与领取](protocols/item-mall-transactions.md) |
| [普通物品使用](protocols/item-use.md) |
| [跳跃协议与当前对齐范围](protocols/jumping.md) |
| [登录与角色协议](protocols/login-characters.md) |
| [当前近战属性结果与命中缓存 S45144](protocols/melee-attribute-result.18.0.1.58.md) |
| [怪物技能准备与预警（Impact 18.0.1.58）](protocols/monster-skill-preparation.18.0.1.58.md) |
| [当前怪物强制位移与浮空通知](protocols/monster-world-effects.18.0.1.58.md) |
| [Impact 18.0.1.58 骑乘请求与模型同步](protocols/mounts.18.0.1.58.md) |
| [场景移动协议](protocols/movement.md) |
| [Impact .58 NPC 对话与普通商店](protocols/npc-interaction.18.0.1.58.md) |
| [当前普通攻击表现：S219 与权威 HP](protocols/ordinary-melee-presentation.18.0.1.58.md) |
| [当前玩家普通攻击命令 C31053](protocols/ordinary-player-attack.18.0.1.58.md) |
| [Impact 普通技能结果](protocols/ordinary-skill-results.md) |
| [玩家动作请求与失败通知](protocols/player-actions.md) |
| [玩家死亡状态与窗口通知](protocols/player-death-state.18.0.1.58.md) |
| [玩家面板六轴比例同步：Impact 18.0.1.58](protocols/player-panel-attribute-rates.18.0.1.58.md) |
| [玩家附近复活与死亡角色重登](protocols/player-revive.18.0.1.58.md) |
| [当前自身技能登记 S41655 与等级更新 S61419](protocols/player-skill-registration.18.0.1.58.md) |
| [攻击 / 防御属性点原生消息（Impact 18.0.1.58）](protocols/player-stat-points.18.0.1.58.md) |
| [普通任务窗口与状态增量（Impact 18.0.1.58）](protocols/quests.18.0.1.58.md) |
| [RMI 语义注解与完整标记表](protocols/rmi-catalog.md) |
| [Impact18.0.1.58 场景实体特效呈现](protocols/scene-actor-presentation.18.0.1.58.md) |
| [场景生物攻击目标关系更新 S38043](protocols/scene-attack-relation-update.18.0.1.58.md) |
| [场景生物实体](protocols/scene-entities.md) |
| [本地场景初始化](protocols/scene-initialization.md) |
| [Impact 生物移动取消与位置校正（B11）](protocols/scene-motion-cancel.18.0.1.58.md) |
| [场景脚本文字与生物动作通知（Impact18.0.1.58）](protocols/scene-script-notifications.18.0.1.58.md) |
| [当前菜单退出倒计时与回到角色选择](protocols/session-exit.18.0.1.58.md) |
| [目标选择报告](protocols/target-selection.md) |
| [Impact .58 武器专精包与状态](protocols/weapon-expert.18.0.1.58.md) |
| [World 与 Zone 协议](protocols/world-zone.md) |

## 历史分类

| 分类 |
| --- |
| [已废止架构](history/architecture/README.md) |
| [已执行部署](history/deployments/README.md) |
| [角色与成长交付](history/implementation/character/README.md) |
| [战斗与效果交付](history/implementation/combat/README.md) |
| [装备、库存与商业交付](history/implementation/items/README.md) |
| [任务与交互交付](history/implementation/quests/README.md) |
| [场景与AI交付](history/implementation/scene/README.md) |
| [五服务与公共基础交付](history/implementation/services/README.md) |
| [工具与资料交付](history/implementation/tools/README.md) |
| [旧项目流水](history/records/project/README.md) |
| [AzerothCore架构参考](history/research/azerothcore/README.md) |
| [Impact客户端研究](history/research/impact/README.md) |
| [V15业务参考](history/research/v15/README.md) |
| [2026-10-16整理前完整正文](history/snapshots/20261016/README.md) |
| [原验证与失败](history/validation/README.md) |

| [项目沿革与整理记录](history/records/README.md) |

## 结构化台账

[RMI映射](protocols/rmi-workbench.18.0.1.58.json) · [注解台账](protocols/rmi-semantics.18.0.1.58.json)。目录迁移只改文档位置，不修改消息状态、字段或统计。
