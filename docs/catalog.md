# 完整文档目录

2026-12-14：[趣事存档、公会状态、文字寄信与地图传送石](findings/social-travel-followup-20261214.md)。

2026-12-13：[任务、邮件、趣事、称号及公会接线](findings/gameplay-followup-20261213.md)；[当前模块入口](modules/achievements-and-guilds.md)。

[阅读导航](README.md) · [模块最新状态](project/status.md) · [历史分类](history/README.md)。这里列在用正文与分类索引；每篇归档原文由相应分类表列全，不把历史研究重复列作当前规范。

## 现行约定

- [源码交接与首次启动](project/source-handoff.md)：编译、从自备客户端重建静态资料、独立空 PG 与五服务初始化。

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
| [项目容量预算与产物保留](project/workspace-storage-policy.md) |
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
| [职业技能释放验收表与证据规则](modules/combat-skill-release-acceptance.md) |
| [NPC商店、商城与共享货币](modules/commerce.md) |
| [源神召唤与收起](modules/eidolon.md) |
| [源神召唤五服务接入记录](history/implementation/character/eidolon-summon-20261016.md) |
| [源神正文改写前版本](history/implementation/character/eidolon-before-summon-20261016.md) |
| [装备、品质、穿戴与永久属性](modules/equipment.md) |
| [GM、运营与服务管理](modules/gm.md) |
| [背包、道具与公共消耗](modules/inventory.md) |
| [账号卡库、牌组与守护关系](modules/cards-and-guardians.md) |
| [本地登录器与SDK桥接](modules/launcher.md) |
| [角色系统邮箱](modules/mailbox.md) |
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
| [法书幽能与虚空队列通知](protocols/book-void.18.0.1.58.md) |
| [普通 buff 的添加、刷新与移除](protocols/buffs.md) |
| [邮箱协议：Impact 18.0.1.58](protocols/mailbox.18.0.1.58.md) |
| [角色面板造型更换（Impact 18.0.1.58）](protocols/character-appearance.18.0.1.58.md) |
| [当前玩家经验与等级同步](protocols/character-experience.18.0.1.58.md) |
| [奥义单槽配置：当前正文与学习边界](protocols/hero-skill-slots.18.0.1.58.md) |
| [普通玩家聊天收发协议（Impact 18.0.1.58）](protocols/chat-messages.18.0.1.58.md) |
| [自身职业资源通知 S8034：斧系怒气](protocols/class-resource-fury.md) |
| [时装能力与附魔协议（Impact 18.0.1.58）](protocols/costume-abilities.18.0.1.58.md) |
| [源神召唤与洗炼请求线索](protocols/eidolon-requests.md) |
| [武器源神注魂：当前提交与完整状态](protocols/weapon-eidolon-infusion.md) |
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
| [当前自身技能登记 S41655、等级更新 S61419 与替换 S49406](protocols/player-skill-registration.18.0.1.58.md) |
| [当前技能组修饰 S19225 与独立速度百分比](protocols/player-skill-modifiers.18.0.1.58.md) |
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
| [V15历史研究（已停用）](history/research/v15/README.md) |
| [2026-10-16整理前完整正文](history/snapshots/20261016/README.md) |
| [原验证与失败](history/validation/README.md) |

| [项目沿革与整理记录](history/records/README.md) |

## 结构化台账

[RMI映射](protocols/rmi-workbench.18.0.1.58.json) · [注解台账](protocols/rmi-semantics.18.0.1.58.json)。目录迁移只改文档位置，不修改消息状态、字段或统计。

- [武器宝玉协议](protocols/weapon-gems.18.0.1.58.md)：原生装卸、独立向量状态与任务解锁边界。

- [武器宝玉公共接入](history/implementation/combat/weapon-jade-integration-20261017.md)：当前Impact装卸/状态、任务功能奖励、同类效果、PG保存与验收边界。

- [武器专精显示与变种修复](history/implementation/combat/weapon-expert-presentation-fix-20261017.md)：原生速度/技能组同步、真实技能替换与最小复现；[五服务部署记录](history/deployments/weapon-expert-presentation-20261017.md)保留启动失败、恢复及实机待验边界。

- [专精学习门槛修复](history/implementation/combat/weapon-expert-learning-gate-20261017.md)：未解锁变种提前登记根因、公共资格修复、最小复现及误启动测试记录。

- [任务传送准入与生成器资格分层](history/implementation/quests/quest-mission-transfer-admission-20261017.md)：真实Map准备/出生最小复现、严格完整预检与保留钩子边界，用户暂不更新。

- [专精0级残留修复](history/implementation/combat/weapon-expert-native-removal-20261017.md)：S26144移除已学登记、快捷栏原值保留与最小复现，尚未部署。

- [副本战斗与演出公共事件](history/implementation/quests/quest-dungeon-public-events-20261017.md)：公共生产/共同完成、援军战斗、视听通知及效果生命周期；源码与最小复现已完成，本批未运行更新，完整通关待验。

- [副本正常击杀、护血与后继任务闭环](history/implementation/quests/quest-dungeon-normal-chain-20261017.md)：更正1001出生动作映射，护血实例End切换；自然死亡及38步Map故事链、领奖/后继组件复现，未更新运行服务。

- [副本公共链五服务完整部署](history/deployments/quest-dungeon-five-service-deploy-20261017.md)：授权更新、196文件/hash及认证Ready核对，实机待验。

- [任务传送原始时间公共链修复](history/implementation/quests/quest-transfer-capture-time-20261017.md)：实际Map准备修前失败修后通过，严格校验保留，五服务已完整更新。

- [四职业组队47941协议验证](history/validation/four-profession-party-protocol-20261017.md)：御神鞭、双刀、镰刀、双手斧的公共修复、严格原生探针、定向场景结果与运行更新边界。

- [副本首领体型与护血施法资格](history/implementation/quests/quest-boss-scale-guard-20261018.md)：公共源码/生产构建完成，正常排空受阻且用户保留现状，未上线。

- [逐职业木桩：双枪专项与火炮](history/validation/skill-release-specials-and-cannon-20261020.md)：专项、真实条件触发/授予、逐项表格与当前追击边界；接续[先前普通批次](history/validation/skill-release-dummy-checkpoint-20261020.md)。
- [逐职业木桩：拳刃与公共生命周期修复](history/validation/skill-release-fist-public-fixes-20261020.md)：有限self标记图、keeping完整Motion End、原21职业身份公共入口、原失败及真实账号复验边界。
- [逐职业木桩：战弓蓄力、保持与耗材](history/validation/skill-release-bow-held-and-costs-20261020.md)：真实满蓄与keyup顺序、独审旧门拒绝/修复、keeping准确End、耗材数量及后续专项边界。
- [逐职业木桩：太刀普通、耗材与保持专项](history/validation/skill-release-tachi-native-20261020.md)：新增26项逐项真实验收、同实例两次扣物、移动/保持原失败与新批复验、六专项、工作簿保存和关联子技继续位点。
- [逐职业木桩：关联子技能与来源追加](history/validation/skill-release-linked-child-sources-20261020.md)：原1208行保留、追加14合法上下文，太刀impact/自身命令分别独审、实际冷却来源诊断及提前重施、逐项保存与镰刀/低档接续边界。
- [逐职业木桩：镰刀原等级、保持与耗材专项](history/validation/skill-release-scythe-native-20261020.md)：保留左1/右60，13真实批21项逐项保存、Kind2保持公共独审、材料精确请求与持久数量、六专项以及低档/召唤接续边界。
- [逐职业木桩：21职业分档资格与镰刀地面场](history/validation/skill-release-tier-ground-field-native-20261020.md)：既有Key资格显式迁移，本体/触发子场分项原表保存、完整周期及原生HP、合法Miss、缺包原件、精确专精成长入口与后续召唤边界。
- [逐职业木桩：镰刀召唤与纯目标命令](history/validation/skill-release-scythe-summon-command-20261020.md)：普通动作与新出生来源分审、基础/生效根公共替换、完整匹配接收集合及消费者工件入账门；公共修复后另批复验，旧失败保留，首次宠物自身技能、精确经验增长及右90档释放分别限定边界。
- [逐职业木桩：镰刀分档与现行来源资格](history/validation/skill-release-scythe-tier-and-source-policy-20261020.md)：四项分档父子逐项保存、旧90来源单独待复验、真实选支/精确XP、合法Miss与后继触发及接续位点。
- [逐职业木桩：镰刀Road实际来源合同](history/validation/skill-release-scythe-road-and-source-contract-20261020.md)：正常追加与原路保留、同Core规范源重读、亡灵契约左右分别原表保存、旧前缀/分母保留与准确接续边界。
- [逐职业木桩：圣剑普通释放与离线地图迁移](history/validation/skill-release-holy-direct-and-offline-map-move-20261020.md)：原入场失败保留、Game/Archive公共离线迁移与回执重放、真实数据保留、selector8普通释放冻结源审核及逐项原表保存。
- [逐职业木桩：圣剑右路普通释放097–103](history/validation/skill-release-holy-right-ordinary-097-103-20261020.md)：七项真实输入逐项审核、保存及冻结；中心攻击观察摘要问题、完整技能/奥义范围与未应用蓄力提案分别记录。
- [逐职业木桩：圣剑材料、专项与准备104–109](history/validation/skill-release-holy-material-specials-and-preparation-104-109-20261020.md)：材料真实扣物与HP准备边界、跳跃/召收、独立早松/满资源合同、整类来源待验迁移、实际逐项保存及继续位点。
- [当前奥义配置MCP核准](history/research/impact/hero-slot-protocol-current-client-20261020.md)：当前样本单槽正文、六槽及通知消费者；学习路径未核，原失败与端点恢复保留。
- [专精效果线有界末档候选](history/implementation/combat/weapon-expert-terminal-lane-candidate-20261020.md)：完整路线来源范围内续末档、全42路线边界、原字段/候选算法/新登记与未验释放分层。
- [技能验收账本Schema2分片](history/implementation/tools/skill-release-ledger-shards-20261020.md)：原93条历史/83项状态等值迁移、128KiB分片、严格hash/path/count读取与原子追加的纯文件验证。
- [追击公共输入链闭合](history/research/impact/pursuit-public-entry-closure-20261020.md)：当前Impact C41097待施法/发包、mode7物理证据与未实现的1997/-1目标浮空轨迹边界，不计技能通过。
- [公共追击准确选择与目标轨迹](history/implementation/combat/pursuit-target-trajectory-20261020.md)：准确身份/代数、目标受击轨迹、零期限根独立下降、延时目标预约与同批位移修复；必要构建及定向纯内存通过；后继选择竞争修复与实际发布见太刀本批，合法真实浮空前置和实机仍待闭合。
- [源神与十职业真实持久账号集中验收](history/validation/ten-profession-eidolon-boss-20261018.md)：公共机制修复、两队机制Boss重复战斗、保留业务数据与[逐项验收边界](history/validation/six-profession-acceptance-boundaries-20261018.md)。

- [源神当前成长表六轴、星级与档位核准](history/research/impact/eidolon-growth-mapping-20261018.md)：当前Impact远程MCP解析器/getter/UI证据、84项物理字段与公共Catalog、最终公式边界。

- [源神成长修复与十个真实账号复测](history/validation/eidolon-growth-real-accounts-20261018.md)：攻击/HP纠正、八属性缓存、四星横向实打、Gateway公共终态修复、原失败与保留数据及发布边界。

- [新手源神/坐骑奖励及入口公共接线](history/implementation/quests/quest-preface-capabilities-20261018.md)；[发布与任务回退](history/deployments/quest-preface-capabilities-20261018.md)。

- [场景事件效果的公共施法公式资格](history/implementation/combat/scene-event-spell-formula-qualification-20261018.md)：1076/1077/1078按精确typed槽位证明中性；113298合法NoMagic、资源回调与自然到期最小复现，不推算整类玩法通过。

- [逐职业木桩：圣剑满资源110–112](history/validation/skill-release-holy-full-resource-110-112-20261020.md)：三项真实释放逐项保存；净资源会计、中间0未观察、封存摘要与原观察窗边界、合法Miss及后继位点。

- [逐职业木桩：圣剑自体、居中攻击与连锁113–116](history/validation/skill-release-holy-self-centered-and-chain-113-116-20261020.md)：四项实际释放逐项保存；自体HP实变与有限回血、中心观察修复实证、单目标连锁与松键后时序边界、合法浮空待验及左支继续位点。

- [用户暂停：194通过，圣剑左支后三份审核待入表](history/validation/skill-release-user-pause-after-holy121-20261020.md)：实际保存与已取证待入表分开，保留真实58/v355释放、业务数据及恢复顺序。
- [21职业技能首轮巡检](history/validation/retained21-skill-survey-20261021.md)：先填写原表，分别记录施放、问题与未执行原因，本轮暂不修复。
- [五职业迁图后木桩续检](history/validation/retained-five-map3-skill-survey-20261021.md)：保留真实身份，经公共入口迁图并补记左右技能、专项、实际成本及续跑位点；问题不修复。
- [原为0职业正式释放逐项审核](history/validation/zero-professions-formal-release-review-20261021.md)：双刀及另外13职业复核实际原件，标记正式通过并保留准确阻塞，角色与业务数据不清理。
- [五职业新木桩逐项验收](history/validation/zero5-live-dummy-acceptance-20261021.md)：双手斧、幻龙偶、御神鞭、星天球、源核炮真实左右支输入、正式结果与来源/取消/条件边界，问题只记不修，保留角色与业务数据。
- [双手斧真实88级既有证据复核](history/validation/axe88-existing-evidence-requalification-20261021.md)：复用24项原始实际输入，独立实际等级来源层与逐Key正式结果，真实取消和旧策略绑定保持，未改账号等级或修复玩法。
- [法书逐技能单项木桩验收](history/validation/book-single-dummy-acceptance-20261021.md)：保留真实85级/左右60专精角色，新单项完整原生与canonical审核逐Key入账，旧批次失败、真实取消、未输入、替代/父门与来源待核分别记录；玩法问题只记不修。
- [法书剩余项目公共修复与木桩验收](history/validation/book-remaining-public-repair-dummy-20261021.md)：固定有限发射体准入、真实队尾控制及来源触发轨道分别独审；保留短尾窗失败、当前替换待验、自主AI问题及真实业务数据，公开恢复左专精。

- [圣剑当前档位木桩验收与审核入口修复](history/validation/holy-current-tier-dummy-repair-20261021.md)：8个左满圣能、真实材料和3专项逐项核准，日期/资源包对审核修复、未批准候选与原失败、原角色恢复及合法低档边界。

- [圣剑剩余15项低档木桩验收](history/validation/holy-remaining15-dummy-acceptance-20261021.md)：保留原85/60角色，新增真实85级角色向上完成1/30档12项；3原键全档替换边界、公共日期审核修复、完整业务与XLSX独审。

- [手里剑逐项木桩验收](history/validation/shuriken-dummy-acceptance-20261021.md)：原85/双60保留、额外真实85/双1验证低档；新增17通过，影沼和影武者协同缺口、持续场公共审核修复与完整保存位点。
- [普通召唤出生归属命名空间](history/implementation/combat/owned-birth-actor-template-namespace-20261021.md)：当前Impact MCP核准master实例与生物模板引用；公共编码/发布修复、真实原角色新报文和正常持久释放通过，原技能计数及剩余缺口保留。

- [手里剑影沼公共候选与实测](history/implementation/combat/shuriken-expiry-damage-candidate-20261021.md)：自然到期伤害、来源属性和一次仇恨候选；实际38子结果/HP416569、正常释放与完整快照保留，原表新增一项，官服公式及其它来源边界另列。

- [低通过率职业木桩逐项验收](history/validation/low-rate-professions-dummy-acceptance-20261022.md)：按保存位点动态统计新增通过/待复验，逐项效果、原生证据与真实数据保留边界。
- [手里剑协同反复斩击候选暂停位点](history/implementation/combat/shuriken-owned-rebound-paused-20261022.md)：004未编译/未验收/未部署，精确保存并移出活动编译；优先低通过率职业。

- [魔枪与双枪低通过率木桩验收](history/validation/lance-pistol-low-rate-dummy-acceptance-20261022.md)：实际双印记临时选择、双枪条件子技、逐项结果和真实账号保留；采集工具构建与产品部署分别记录。

- [低通过率职业木桩验收第三十批](history/validation/low-rate-throughput030-dummy-acceptance-20261022.md)：逐技能真实结果、公共修复、保留数据和后续优先顺序。

- [低通过率职业木桩验收第三十四批](history/validation/low-rate-throughput034-dummy-acceptance-20261022.md)：逐技能真实结果、公共修复、保留数据和后续优先顺序。

- [低通过率职业木桩验收第三十五批](history/validation/low-rate-throughput035-dummy-acceptance-20261022.md)：逐技能真实结果、公共修复、保留数据和后续优先顺序。

- [低通过率职业木桩验收第三十七批](history/validation/low-rate-throughput037-dummy-acceptance-20261022.md)：逐技能真实结果、公共修复、保留数据和后续优先顺序。

- [低通过率职业木桩验收第三十八批](history/validation/low-rate-throughput038-dummy-acceptance-20261022.md)：逐技能真实结果、公共修复、保留数据和后续优先顺序。
