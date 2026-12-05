# 文档逐篇校正与归档记录：2026-10-16

## 已执行范围

按当前源码与已有后续证据改写现行正文，消除旧单进程、Game/Archive和S1阶段对五服务部署的相反指引；Game资产、Map实时状态、Archive普通异步/严格事务、共同完成和正常退休以唯一契约维护。合并7份旧模块页及2份重复协议，原件全部保留。当前规则13篇、业务说明17篇、协议48篇集中存放；导航不再追加运行流水。

具体校正包括：不在scene gate等待PG；旧SQLite业务事务与schema迁移退出当前指引；商城目录由实际运营配置和分批codec给出，不再固定早期版本2/两分类/零限购；C21783与C5016分开，跳跃C41097非内置技能走公共施法入口；强化使用已绑定结果消息；任务进度/追踪与工具阶段按最新公共链说明；已确认C_Level/C_Spell语义列按实际Schema与Catalog改写SQL；字段未知、V15候选、原生表现与实机缺口继续保留。

正文中的协议字段与消费者沿已有同版本证据校正，本次没有重新执行IDA、业务测试、编译、数据库操作或服务启停，也不将文档整理当成新玩法验收。原PID/hash/指标、失败、未完成状态及后续修复各保留在原阶段，不回填历史成功。

## 归档保真与引用

562篇findings原文、11篇项目阶段记录迁入history分类；当前正文和入口改写前版本另存snapshots。归档正文只调整Markdown引用目的地及文本编码/换行，样本哈希、VA/RVA、函数、字段原序号、失败正文与work原始路径保持。历史内部链接优先指向相应旧版本，当前模块指向原证据。JSON台账只替换搬迁的文档路径，消息/状态/证据内容不重算。代码或工具中本次涉及的改动也只替换文档路径。

[哈希清单](documentation-archive-manifest-20261016.json)列每份原文和归档SHA-256；原始字节副本与检查详细输出保存在忽略目录`work/tmp/docs-restructure-20261016/`。下表列本次每篇既有Markdown的正文处理或归档去向；不表示历史算法被重新取证或重新实测。

## 逐篇处置

| 整理前路径 | 正文/原文去向 | 处理 |
| --- | --- | --- |
| `AGENTS.md` | [AGENTS.md](../../../AGENTS.md) | 重写当前入口/约定；原件存snapshot |
| `README.md` | [README.md](../../../README.md) | 重写当前入口/约定；原件存snapshot |
| `docs/README.md` | [README.md](../../README.md) | 重写当前入口/约定；原件存snapshot |
| `docs/catalog.md` | [catalog.md](../../catalog.md) | 重写当前入口/约定；原件存snapshot |
| `docs/findings/adventure-encyclopedia-data-20261011.md` | [冒险百科：资料来源、空列表筛选与兑换入口](../implementation/character/adventure-encyclopedia-data-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/adventure-encyclopedia-exchange-20261012.md` | [冒险百科神域点数消费接入](../implementation/character/adventure-encyclopedia-exchange-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/adventure-road-central-attributes-20261011.md` | [冒险之路中央被动属性接入](../implementation/character/adventure-road-central-attributes-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/adventure-road-current-20261011.md` | [冒险之路：当前客户端核对记录（2026-10-11）](../implementation/character/adventure-road-current-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/all-profession-main-weapon-combat-contracts-20261009.md` | [全职业主武器共用战斗契约](../implementation/combat/all-profession-main-weapon-combat-contracts-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/all-profession-main-weapon-equipment-20261009.md` | [全职业主武器穿戴修正](../implementation/items/all-profession-main-weapon-equipment-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/all-profession-skill-combat-repair-20261010.md` | [全职业技能与源核炮战斗修复进展（2026-10-10）](../implementation/combat/all-profession-skill-combat-repair-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/all-profession-skill-extended-inventory-20261010.md` | [当前 Impact 职业关联扩展定义清单（2026-10-10）](../validation/all-profession-skill-extended-inventory-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/all-profession-skill-full-inventory-20261010.md` | [当前 Impact 全职业技能逐项清单（2026-10-10）](../validation/all-profession-skill-full-inventory-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/all-profession-skill-inventory-20261010.md` | [当前 Impact 全职业技能盘点与通用执行器复用（2026-10-10）](../validation/all-profession-skill-inventory-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/antelope-combat-qualification-b29-20261009.md` | [垂耳羚羊受伤资格与普通 AI 分离（B29）](../implementation/scene/antelope-combat-qualification-b29-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/antelope-incoming-combat-ai-coupling-b29-20261009.md` | [垂耳羚羊受击资格与巡逻 AI 错误耦合（B29，2026-10-09）](../implementation/scene/antelope-incoming-combat-ai-coupling-b29-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/archive-character-storage-boundary-20261014.md` | [角色基础存储与普通成长的 Archive 边界](../implementation/services/archive-character-storage-boundary-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/archive-host-foundation-20261014.md` | [Archive 独立宿主：P1 传输基础](../implementation/services/archive-host-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/archive-pg-execution-20261014.md` | [Archive PG 公共执行、归属与固定回执（2026-10-14）](../implementation/services/archive-pg-execution-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/asset-runtime-deployment-20261012.md` | [完整服务端部署与资产模式启用](../deployments/asset-runtime-deployment-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/asset-work-health-isolation-20261012.md` | [资产计算、持久工作池与HP调度隔离（2026-10-12）](../implementation/services/asset-work-health-isolation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/async-persistence-pressure-optimization-20261013.md` | [普通异步保存：百人压力后的容量、排队与请求入口优化](../validation/async-persistence-pressure-optimization-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/attribute-families-20261011.md` | [属性家族解析与计算规则：第一批（2026-10-11）](../implementation/combat/attribute-families-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/attribute-storage-and-composition-current-20261010.md` | [属性存储与汇总的当前实现核对（2026-10-10）](../implementation/combat/attribute-storage-and-composition-current-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/automatic-combat-qualification-review-b18-20261009.md` | [自动普通攻击资格独立复核：B18](../validation/automatic-combat-qualification-review-b18-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/automatic-ordinary-combat-adaptation-b18-20261009.md` | [共享普通 AI 自动攻击候选接入：B18](../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/azerothcore-architecture-study-20261014.md` | [AzerothCore 架构源码研究与 HXSY 借鉴边界](../research/azerothcore/azerothcore-architecture-study-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/azerothcore-attribute-snapshot-comparison-20261014.md` | [AzerothCore 属性计算、角色快照与贡献汇总：HXSY 对照](../research/azerothcore/azerothcore-attribute-snapshot-comparison-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/azerothcore-buff-lifecycle-comparison-20261014.md` | [AzerothCore Buff 生命周期研究与 HXSY 对照](../research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/biology-attack-defence-inputs-20261009.md` | [当前Impact普通生物攻击、防御输入（B12）](../implementation/scene/biology-attack-defence-inputs-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/biology-attributes-and-level.md` | [当前Impact生物模板等级与攻防字段（B07）](../implementation/scene/biology-attributes-and-level.md) | 完整归档，退出当前入口 |
| `docs/findings/biology-combat-data.md` | [当前Impact生物战斗资料映射（B06）](../implementation/scene/biology-combat-data.md) | 完整归档，退出当前入口 |
| `docs/findings/biology-final-attributes-candidate-b16-20261009.md` | [普通生物最终属性候选（B16）](../implementation/scene/biology-final-attributes-candidate-b16-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/box-random-weapon-stone-rewards-20261010.md` | [箱包中的武器与秘石：奖励记录和随机实例生成候选](../implementation/items/box-random-weapon-stone-rewards-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/buff-attribute-contributions-20261010.md` | [Buff 属性贡献与统一属性工厂接入](../implementation/combat/buff-attribute-contributions-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/buff-expiry-icon-20261010.md` | [buff 到期后最后图标残留与闪烁](../implementation/combat/buff-expiry-icon-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/buff-lifecycle-integration-20261010.md` | [Buff 生命周期与公共状态出口整合](../implementation/combat/buff-lifecycle-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/buff-player-panel-20261010.md` | [狂怒霸气与玩家面板属性同步排查](../implementation/combat/buff-player-panel-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/business-high-frequency-write-optimization-20261011.md` | [业务高频写入续批：临时属性、死亡批次与掉落维护](../implementation/services/business-high-frequency-write-optimization-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/character-assets-memory-shop-20261012.md` | [百人单服首批：角色资产入口、版本与普通购买异步保存](../implementation/services/character-assets-memory-shop-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/character-command-foundation-20261014.md` | [角色命令公共基础与迁移授权桥接（2026-10-14）](../implementation/character/character-command-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/character-core-relational-storage-20261012.md` | [角色核心字段关系化存储](../implementation/character/character-core-relational-storage-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/character-experience-growth-20261010.md` | [当前角色经验消费与普通升级](../implementation/character/character-experience-growth-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/character-face-change-log-review-20261013.md` | [角色面板造型更换入口与日志核对](../validation/character-face-change-log-review-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/character-level-growth-current-20261010.md` | [当前角色等级六轴来源与候选基线资格](../implementation/character/character-level-growth-current-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/character-list-progress-sync-20261011.md` | [角色列表等级与同步复查（2026-10-11）](../implementation/character/character-list-progress-sync-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/character-location-exit-only-20261012.md` | [角色位置仅在会话退出时保存](../implementation/character/character-location-exit-only-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/character-location-persistence-b26-20261009.md` | [角色离线位置保存与重登恢复 B26](../implementation/character/character-location-persistence-b26-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/character-selection-controls-20261011.md` | [选人创建按钮与角色分类栏（2026-10-11）](../implementation/character/character-selection-controls-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/character-selection-costume-preview-20261009.md` | [选人列表的已穿时装外观](../validation/character-selection-costume-preview-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/chat-channel-routing-20261011.md` | [聊天频道、消息收发与本地过滤](../implementation/character/chat-channel-routing-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/chat-lock-decoupling-20261012.md` | [普通聊天锁拆分与可丢弃投递](../implementation/character/chat-lock-decoupling-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/chat-player-implementation-20261011.md` | [普通玩家纯文本聊天接入](../implementation/character/chat-player-implementation-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/chat-player-receive-20261011.md` | [普通玩家聊天回包与路由研究续记](../implementation/character/chat-player-receive-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/client-chat-retention-20261013.md` | [当前客户端聊天历史容量](../research/impact/client-chat-retention-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/client-data-tables.md` | [客户端 NPC 与物品数据位置](../research/impact/client-data-tables.md) | 完整归档，退出当前入口 |
| `docs/findings/client-entry-durability-crash-b27-20261009.md` | [选人加载后崩溃：耐久实例最大值为零 B27](../research/impact/client-entry-durability-crash-b27-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/client-item-icons.md` | [当前客户端物品图标位置](../research/impact/client-item-icons.md) | 完整归档，退出当前入口 |
| `docs/findings/client-level-experience-field-registration-20261010.md` | [当前等级表经验阈值字段登记](../research/impact/client-level-experience-field-registration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/client-level-field-registration-20261010.md` | [当前等级表六轴字段登记](../research/impact/client-level-field-registration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/client-model-action-sql-20261010.md` | [当前 KFM 动作明细 SQL 入库](../research/impact/client-model-action-sql-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/client-panel-crash-20261007.md` | [人物面板卡退定位](../research/impact/client-panel-crash-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/client-reference-full-import.md` | [全量客户端资料入库](../research/impact/client-reference-full-import.md) | 完整归档，退出当前入口 |
| `docs/findings/client-rmi-count.md` | [客户端 RMI／协议消息注册项数量](../research/impact/client-rmi-count.md) | 完整归档，退出当前入口 |
| `docs/findings/client-skill-database.md` | [普通技能与效果表入库](../research/impact/client-skill-database.md) | 完整归档，退出当前入口 |
| `docs/findings/client-spell-root-field-registration-20261010.md` | [当前技能根效果字段证据登记](../research/impact/client-spell-root-field-registration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/client-table-coverage.md` | [客户端资料提取与入库缺口](../research/impact/client-table-coverage.md) | 完整归档，退出当前入口 |
| `docs/findings/client-tooltip-crash-20261011.md` | [2026-10-11 装备说明崩溃与 group2 初始化修正](../research/impact/client-tooltip-crash-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/client-town-crash-20261008.md` | [2026-10-08 入城闪退：时装初始化缺少 group7](../research/impact/client-town-crash-20261008.md) | 完整归档，退出当前入口 |
| `docs/findings/client-world-data.md` | [客户端任务、地图与源神数据](../research/impact/client-world-data.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-calculation-skill-coverage-review-20261013.md` | [战斗计算与技能覆盖审查（2026-10-13）](../validation/combat-calculation-skill-coverage-review-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-client-server-authority.md` | [战斗消息与客户端／服务端计算边界](../implementation/combat/combat-client-server-authority.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-effect-departed-caster-expiry-20261013.md` | [施法者离场后目标效果不消失（2026-10-13）](../implementation/combat/combat-effect-departed-caster-expiry-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-equipment-snapshot-20261012.md` | [战斗装备内存快照与资源事务优化](../implementation/combat/combat-equipment-snapshot-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-latency-log-review-20261012.md` | [13:55–13:56实机战斗卡顿日志核对](../validation/combat-latency-log-review-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-live-fixes-b28-20261009.md` | [死亡、横扫斩与敌对鼠标：B28 实机问题收口](../implementation/combat/combat-live-fixes-b28-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-live-loadout-b26-20261009.md` | [实机购买武器导致普攻、狂斩共同失败（B26）](../implementation/combat/combat-live-loadout-b26-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-memory-assets-20261012.md` | [普通战斗资产：内存接纳、角色顺序和异步 PG 保存](../implementation/combat/combat-memory-assets-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-priority-fixes-20261013.md` | [战斗计算重点漏算修复（2026-10-13）](../implementation/combat/combat-priority-fixes-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-recovery-memory-20261012.md` | [药剂内存恢复、未知请求和奖励入口修复](../implementation/combat/combat-recovery-memory-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/combat-rejection-and-nonplayer-hp.md` | [当前Impact技能失败清理与非玩家HP增量路由](../implementation/combat/combat-rejection-and-nonplayer-hp.md) | 完整归档，退出当前入口 |
| `docs/findings/concentrated-mmo-regression-20261013.md` | [服务端集中回归与多人协议压力](../validation/concentrated-mmo-regression-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/concentrated-mmo-regression-failures-20261013.md` | [集中回归未通过项（2026-10-13）](../validation/concentrated-mmo-regression-failures-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/continuous-skill-comparison-20261014.md` | [当前Impact持续施放技能对照](../implementation/combat/continuous-skill-comparison-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/control-input-gate.md` | [加载后玩家输入标志](../implementation/combat/control-input-gate.md) | 完整归档，退出当前入口 |
| `docs/findings/costume-attributes-reroll-enchant-20261013.md` | [时装属性、洗炼与附魔研究（2026-10-13）](../implementation/items/costume-attributes-reroll-enchant-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/costume-equip-rejection-feedback-20261015.md` | [武器时装职业限制与穿戴失败提示（2026-10-15）](../implementation/items/costume-equip-rejection-feedback-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/costume-equipment.md` | [时装穿脱与自身模型刷新](../implementation/items/costume-equipment.md) | 完整归档，退出当前入口 |
| `docs/findings/cross-character-fair-persistence-20261013.md` | [奖励等待、GM定位与资产／HP公平保存](../implementation/services/cross-character-fair-persistence-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/cross-responsibility-lock-audit-20261012.md` | [不同职责共用锁及持锁I/O审查（2026-10-12）](../validation/cross-responsibility-lock-audit-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/cross-role-connection-wait-20261013.md` | [跨角色数据库等待放大：角色准入前移与商城余额只读（2026-10-13）](../implementation/services/cross-role-connection-wait-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/current-weapon-affix-census-20261010.md` | [当前武器组合词条清单（2026-10-10）](../validation/current-weapon-affix-census-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/database-operation-issues-20261012.md` | [数据库操作问题与高价值事件现状（2026-10-12）](../implementation/tools/database-operation-issues-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/death-journal-observer-isolation-20261012.md` | [死亡意图落盘与同场景观察者隔离](../implementation/combat/death-journal-observer-isolation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/death-reward-async-overlap-20261012.md` | [死亡奖励与异步角色资产的交叉核对](../implementation/quests/death-reward-async-overlap-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/death-reward-memory-admission-20261012.md` | [死亡奖励内存接纳与后台保存](../implementation/quests/death-reward-memory-admission-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/death-reward-pg-roundtrips-20261012.md` | [死亡奖励 PG 往返收敛（2026-10-12）](../implementation/quests/death-reward-pg-roundtrips-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/debuff-native-cache-refresh-20261013.md` | [怪物 Debuff 刷新留下客户端缓存（2026-10-13）](../implementation/combat/debuff-native-cache-refresh-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/derived-stats-baseline.md` | [初始派生属性与本地百分比基线](../implementation/character/derived-stats-baseline.md) | 完整归档，退出当前入口 |
| `docs/findings/development-profession-roster-20261012.md` | [开发库全职业85级角色与高等级装备（2026-10-12）](../implementation/character/development-profession-roster-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/documentation-direction-cleanup-20261014.md` | [架构方向更新与过期文档清理](../implementation/tools/documentation-direction-cleanup-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/documentation-three-layer-cleanup-20261014.md` | [文档三层整理与入口降噪](../implementation/tools/documentation-three-layer-cleanup-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/effect-3001-2217-adaptation-20261011.md` | [3001周期生命与2217目标技能组伤害接入（2026-10-11）](../implementation/combat/effect-3001-2217-adaptation-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/effect-3001-attack-terms-20261011.md` | [3001 P3/P4附加伤害与治疗接入](../implementation/combat/effect-3001-attack-terms-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/effect-command-factory-20261011.md` | [效果命令工厂（2026-10-11）](../implementation/combat/effect-command-factory-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/effect-macro-implementation-inventory-20261011.md` | [当前效果宏处理入口统计（2026-10-11）](../validation/effect-macro-implementation-inventory-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/eidolon-rmi-v15-audit-20261009.md` | [源神 RMI 台账、当前实现与 V15 差异](../validation/eidolon-rmi-v15-audit-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/eidolon-system-20261008.md` | [源神获得召唤与洗炼](../implementation/character/eidolon-system-20261008.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-baseline-strengthening-consumption-20261010.md` | [显式属性基线与强化投影：源核炮暴击伤害消费](../implementation/items/equipment-baseline-strengthening-consumption-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-box-support-20261010.md` | [武器箱、防具箱、饰品箱统一开启范围](../implementation/items/equipment-box-support-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-generation-rules-20261010.md` | [普通装备生成规则与公共入口（2026-10-10）](../implementation/items/equipment-generation-rules-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-illusion-trigger-20261013.md` | [无尽幻象事件冲突与冷却接入（2026-10-13）](../implementation/items/equipment-illusion-trigger-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-memory-assets-20261013.md` | [在线换装与背包内存提案（2026-10-13）](../implementation/items/equipment-memory-assets-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-qualification-class-accessory-20261011.md` | [特殊穿戴资格、原生选职与饰品强化](../implementation/items/equipment-qualification-class-accessory-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-set-attack-trigger-completion-20261013.md` | [套装攻击触发补接（2026-10-13）](../implementation/items/equipment-set-attack-trigger-completion-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-set-attack-trigger-coverage-20261013.md` | [套装攻击触发效果覆盖统计（2026-10-13）](../implementation/items/equipment-set-attack-trigger-coverage-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-set-attributes-20261013.md` | [套装资料与统一属性贡献接入（2026-10-13）](../implementation/items/equipment-set-attributes-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-strengthening-20261008.md` | [装备强化：当前资料、客户端入口与协议线索](../implementation/items/equipment-strengthening-20261008.md) | 完整归档，退出当前入口 |
| `docs/findings/equipment-strengthening-asset-read-reuse-20261012.md` | [装备、强化与资产失效重载的公共读取入口](../implementation/items/equipment-strengthening-asset-read-reuse-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/eudemon-little-helper.md` | [源神小助手显示门控](../implementation/character/eudemon-little-helper.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-archive-host-lifecycle-20261014.md` | [五服务S1b：Archive公共宿主生命周期](../implementation/services/five-service-archive-host-lifecycle-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-baseline-delta-concentrated-retest-20261015.md` | [Game / Map 基线增量百人集中复验](../validation/five-service-baseline-delta-concentrated-retest-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-client-protocol-extraction-20261014.md` | [五服务S1：纯客户端协议类库提取](../implementation/services/five-service-client-protocol-extraction-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-cold-load-pg-parameter-20261015.md` | [五服务原生入场的 PG 冷加载类型拒绝](../implementation/services/five-service-cold-load-pg-parameter-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-common-operation-journals-20261014.md` | [Game / Map 共同操作、资产预约及退休证据（2026-10-14）](../implementation/services/five-service-common-operation-journals-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-concentrated-tests-20261015.md` | [五服务事件容量、恢复及角色隔离集中测试](../validation/five-service-concentrated-tests-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-contract-foundation-20261014.md` | [五服务 S1 公共值契约](../implementation/services/five-service-contract-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-control-transport-20261014.md` | [五服务 S1b：共享管理控制传输与真实停服观察](../implementation/services/five-service-control-transport-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-cross-map-event-integration-20261015.md` | [五服务跨图与复杂场景事件整合](../implementation/services/five-service-cross-map-event-integration-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-cross-map-lifecycle-20261015.md` | [五服务跨图退休与再入场入口（2026-10-15）](../implementation/services/five-service-cross-map-lifecycle-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-event-capacity-deployment-20261015.md` | [极端事件积压容量与五服务发布](../deployments/five-service-event-capacity-deployment-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-asset-delta-entry-20261015.md` | [Game 资产入口与 Map 增量生产（2026-10-15）](../implementation/services/five-service-game-asset-delta-entry-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-business-migration-20261014.md` | [五服务S4：Game角色业务迁入与工程拆分](../implementation/services/five-service-game-business-migration-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-character-lifecycle-migration-20261014.md` | [五服务 S4：Game 角色生命周期入口迁入](../implementation/services/five-service-game-character-lifecycle-migration-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-equipment-items-20261015.md` | [五服务 Game 换装关联、强化与普通道具入口](../implementation/services/five-service-game-equipment-items-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-map-baseline-delta-20261015.md` | [Game / Map 入场基线与日常增量](../implementation/services/five-service-game-map-baseline-delta-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-map-capabilities-20261015.md` | [Game / Map 业务场景能力接线（2026-10-15）](../implementation/services/five-service-game-map-capabilities-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-quest-chat-gm-business-20261015.md` | [五服务 Game 任务、NPC、聊天与 GM 公共业务入口](../implementation/services/five-service-game-quest-chat-gm-business-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-role-ingress-20261014.md` | [Game 角色来源值与唯一调度入口](../implementation/services/five-service-game-role-ingress-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-game-zone-business-20261015.md` | [五服务 Game Zone 业务统一入口与资产/场景联动](../implementation/services/five-service-game-zone-business-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-gateway-business-migration-20261014.md` | [五服务 S2：Gateway 真实连接迁入与兼容业务适配](../implementation/services/five-service-gateway-business-migration-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-gateway-login-business-migration-20261014.md` | [五服务首批业务迁入：Gateway、Login与唯一Game过渡内核](../implementation/services/five-service-gateway-login-business-migration-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-ground-owner-save-rejection-20261015.md` | [满包落地的资产保存所有者校验修复](../implementation/services/five-service-ground-owner-save-rejection-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-host-lifecycle-foundation-20261014.md` | [五宿主与公共生命周期基础](../implementation/services/five-service-host-lifecycle-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-hosting-lifecycle-20261014.md` | [公共 Hosting 配置、健康与真实停服生命周期](../implementation/services/five-service-hosting-lifecycle-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-login-archive-account-bridge-20261014.md` | [Login到Archive的真实账号事务通路](../implementation/services/five-service-login-archive-account-bridge-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-login-authority-20261014.md` | [Login 账号认证、一次性票据与 Archive 账号边界](../implementation/services/five-service-login-authority-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-baseline-projection-20261015.md` | [Game/Map 入场基线与日常增量：Map 消费及属性阶段](../implementation/services/five-service-map-baseline-projection-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-business-migration-20261014.md` | [五服务 S5：Map 场景与共同提交迁入](../implementation/services/five-service-map-business-migration-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-compact-release-20261015.md` | [Map 共同完成 Release 的紧凑证明](../implementation/services/five-service-map-compact-release-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-gateway-routing-20261014.md` | [Map迁入：Gateway路由与输出入口](../implementation/services/five-service-map-gateway-routing-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-reward-qualification-20261015.md` | [Map 入场与完整怪物奖励资格隔离](../implementation/services/five-service-map-reward-qualification-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-runtime-extraction-20261014.md` | [五服务 S5：Map 场景运行与实际共同提交入口](../implementation/services/five-service-map-runtime-extraction-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-scene-event-runtime-20261015.md` | [五服务 Map 事件图运行入口（2026-10-15）](../implementation/services/five-service-map-scene-event-runtime-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-scheduling-20261015.md` | [Map 角色请求与整图推进解耦（2026-10-15）](../implementation/services/five-service-map-scheduling-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-map-snapshot-capture-20261015.md` | [Map 快照与共同预约捕获收窄](../implementation/services/five-service-map-snapshot-capture-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-mixed-combat-concentrated-test-20261015.md` | [五服务百人战斗、移动与少量资产混合集中测试](../validation/five-service-mixed-combat-concentrated-test-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-native-reward-output-barrier-20261015.md` | [原生集中测试的奖励输出与 EOF 边界](../implementation/services/five-service-native-reward-output-barrier-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-native-shop-burst-matrix-20261015.md` | [五服务原生连续购买集中测试夹具（2026-10-15）](../implementation/services/five-service-native-shop-burst-matrix-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-pg-open-fairness-20261015.md` | [Archive 建连等待、未执行重试与纯读退休](../implementation/services/five-service-pg-open-fairness-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-presentation-journal-reuse-20261015.md` | [展示事件数组复用与本次视图索引](../implementation/services/five-service-presentation-journal-reuse-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-real-client-loading-repair-20261015.md` | [实机加载停滞：原生输入分发与异常会话退休](../implementation/services/five-service-real-client-loading-repair-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-recovery-publication-20261015.md` | [五服务药剂恢复的共同发布出口](../implementation/services/five-service-recovery-publication-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-role-scene-event-progress-20261015.md` | [Game 场景事件图的角色状态与固定进度](../implementation/services/five-service-role-scene-event-progress-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-rpc-frozen-values-20261015.md` | [五服务 RPC 固定值与封闭包装收口（2026-10-15）](../implementation/services/five-service-rpc-frozen-values-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-rpc-ordered-preprocessing-20261015.md` | [公共 RPC 有界纯预处理与按序接纳](../implementation/services/five-service-rpc-ordered-preprocessing-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-rpc-performance-observation-20261015.md` | [五服务 RPC 与 Map 调度性能观测](../implementation/services/five-service-rpc-performance-observation-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-s1-engineering-foundation-20261014.md` | [五服务 S1：公共契约与工程依赖首批](../implementation/services/five-service-s1-engineering-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-scene-event-capacity-20261015.md` | [场景事件积压的紧凑来源与退休容量](../implementation/services/five-service-scene-event-capacity-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-scheduling-concentrated-retest-20261015.md` | [公共调度与 Map 调用链百人复验](../validation/five-service-scheduling-concentrated-retest-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-scheduling-map-latency-20261015.md` | [公共调度与 Map 调用链排队优化](../implementation/services/five-service-scheduling-map-latency-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-skill-reserved-qualification-20261015.md` | [技能预约内完整资格与实际参与者等待](../implementation/services/five-service-skill-reserved-qualification-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-source-layout-20261014.md` | [五服务源码目录与编译归属整理](../implementation/services/five-service-source-layout-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-transport-extraction-20261014.md` | [五服务S1：纯值契约与共享传输拆分](../implementation/services/five-service-transport-extraction-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/five-service-transport-prefix-retirement-20261015.md` | [服务间闭链与已接纳输出前缀](../implementation/services/five-service-transport-prefix-retirement-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/four-request-chain-b23-20261009.md` | [四条原全拒绝请求的成功子链（B23）](../implementation/combat/four-request-chain-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/full-server-deployment-20261012-1913.md` | [服务端完整编译部署（2026-10-12 19:13）](../deployments/full-server-deployment-20261012-1913.md) | 完整归档，退出当前入口 |
| `docs/findings/fury-on-hit-native-notification-20261009.md` | [怒气第四档效果伤害的当前通知](../implementation/combat/fury-on-hit-native-notification-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/generator-eligibility-b13-20261009.md` | [当前 S002 生成资格、出生参照与 V15 生成器边界（B13）](../implementation/scene/generator-eligibility-b13-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/generic-skill-executor-integration-20261010.md` | [通用技能执行链集中验证与运行更新](../implementation/combat/generic-skill-executor-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-gameplay-commands-20261011.md` | [GM经验、等级、召唤与目标死亡命令](../implementation/tools/gm-gameplay-commands-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-god-mode-20261011.md` | [GM无敌模式](../implementation/tools/gm-god-mode-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-item-equipment-reference-20261010.md` | [GM道具页与当前装备字段同步（2026-10-10）](../implementation/tools/gm-item-equipment-reference-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-item-grant-integration-20261010.md` | [GM在线道具发放接入](../implementation/tools/gm-item-grant-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-presentation-testing-20261010.md` | [GM光效、声音与动作ID测试](../implementation/tools/gm-presentation-testing-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-resource-browser-20261010.md` | [GM资源与动作目录及客户端预览](../implementation/tools/gm-resource-browser-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-server-management-20261012.md` | [GM服务端编译、部署与重启界面](../implementation/tools/gm-server-management-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/gm-startup-temp-permissions-20261013.md` | [GM启动临时目录权限修复](../implementation/tools/gm-startup-temp-permissions-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/gold-equipment-fixed-effects-20261010.md` | [当前金装的固定属性与效果（2026-10-10）](../implementation/items/gold-equipment-fixed-effects-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/healing-presentation.md` | [HP 恢复的绿色数字表现](../implementation/combat/healing-presentation.md) | 完整归档，退出当前入口 |
| `docs/findings/health-checkpoint-commit-recovery-20261013.md` | [HP检查点提交结果未知恢复](../implementation/services/health-checkpoint-commit-recovery-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-centered-chain-20261012.md` | [圣剑自身施法与弹跳目标发布修复（2026-10-12）](../implementation/combat/holy-centered-chain-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-equipment-refusal-20261013.md` | [圣剑与影舞施放被固定HP装备事件资格阻断](../implementation/combat/holy-equipment-refusal-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-ground-field-presentation-20261012.md` | [圣焰关联领域的地面表现补齐（2026-10-12）](../implementation/combat/holy-ground-field-presentation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-presentation-followup-20261012.md` | [圣裁爆发动作、霜冰领域与接力出招续查（2026-10-12）](../implementation/combat/holy-presentation-followup-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-sword-held-release-20261012.md` | [圣剑短按、蓄力松开及成功出招中断修复](../implementation/combat/holy-sword-held-release-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-sword-preparation-20261012.md` | [圣剑蓄力动作与进度条（2026-10-12）](../implementation/combat/holy-sword-preparation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-sword-skill-20261011.md` | [圣剑主动技能、圣能与通用领域接入（2026-10-11）](../implementation/combat/holy-sword-skill-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/holy-v15-flow-adaptation-20261012.md` | [圣剑三技能按V15流程适配当前Impact（2026-10-12）](../implementation/combat/holy-v15-flow-adaptation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/hostile-hover-and-skill-refusal-ui-b28-20261009.md` | [敌对鼠标与技能失败 UI：B28 当前客户端核验](../implementation/combat/hostile-hover-and-skill-refusal-ui-b28-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-ai-runtime-fields-20261009.md` | [Impact 当前 AI 资料读取与普通 AI 参数候选（B11）](../research/impact/impact-ai-runtime-fields-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-generator-adaptation-b21-20261009.md` | [Impact 生成点资料与固定中心候选适配（B21）](../research/impact/impact-generator-adaptation-b21-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-patrol-policy.md` | [Impact 场景巡逻资料与本地策略边界](../research/impact/impact-patrol-policy.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-patrol-runtime-fields-20261009.md` | [当前 Impact 巡逻槽、速度单位与 AI 引用（B10）](../research/impact/impact-patrol-runtime-fields-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-patrol-runtime-parameters-20261009.md` | [当前巡逻休眠参数来源核对](../research/impact/impact-patrol-runtime-parameters-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-profession-1084-details-20261011.md` | [当前职业技能1084逐槽描述对照（2026-10-11）](../research/impact/impact-profession-1084-details-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-profession-1084-semantics-20261011.md` | [当前 Impact 职业技能 1084 描述与参数对照（2026-10-11）](../research/impact/impact-profession-1084-semantics-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-skill-root-macro-details-20261011.md` | [当前 Impact 逐技能根效果与宏（2026-10-11）](../research/impact/impact-skill-root-macro-details-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-skill-root-macro-inventory-20261011.md` | [当前 Impact 技能直接引用宏清单（2026-10-11）](../research/impact/impact-skill-root-macro-inventory-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/impact-spawn-fields-b20-20261009.md` | [Impact 场景生成字段与限时 NPC 能力边界（B20）](../research/impact/impact-spawn-fields-b20-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/initial-character-profile.md` | [一级角色属性快照](../implementation/character/initial-character-profile.md) | 完整归档，退出当前入口 |
| `docs/findings/initial-inventory-data.md` | [Impact 初始装备与物品定义](../implementation/character/initial-inventory-data.md) | 完整归档，退出当前入口 |
| `docs/findings/inventory-entry-fix-deployment-20261013.md` | [进场卡住修复运行更新（2026-10-13）](../deployments/inventory-entry-fix-deployment-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/inventory-organization-20261013.md` | [基础背包整理接线与当前完成包](../implementation/items/inventory-organization-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-attribute-buffs-20261013.md` | [一般属性Buff药剂：公共生命周期接入（2026-10-13）](../implementation/items/item-attribute-buffs-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-batch-currency-chain-20261009.md` | [C5016 带数量使用：即时个人货币子链](../implementation/items/item-batch-currency-chain-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/item-batch-fortune-source-20261009.md` | [C5016 箱包家族：当前经营内容来源与 V15 抽组选取候选](../implementation/items/item-batch-fortune-source-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/item-currencies-20261013.md` | [货币奖励消耗品盘点与固定奖励整类接入](../implementation/items/item-currencies-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-field-semantics-20261011.md` | [道具与 NPC 商品字段语义（2026-10-11）](../implementation/items/item-field-semantics-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-gift-bundles-20261013.md` | [礼包普通物品与混合装备奖励接入（2026-10-13）](../implementation/items/item-gift-bundles-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-icon-quality-20261011.md` | [物品图标品质颜色与旧实例修复](../implementation/items/item-icon-quality-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-main-fields-remaining-20261011.md` | [道具主表剩余 27 列追踪（2026-10-11）](../implementation/items/item-main-fields-remaining-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-activities-capture-20261011.md` | [商城炼金、流星花园与英雄远征的采集边界](../implementation/items/item-mall-activities-capture-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-capture-20261011.md` | [官服商城定向采集与离线过滤](../implementation/items/item-mall-capture-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-categories.md` | [商城主分类与子页签](../implementation/items/item-mall-categories.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-configuration-20261011.md` | [商城目录树与炼金、许愿池、英雄远征配置](../implementation/items/item-mall-configuration-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-database.md` | [商城资料库接入](../implementation/items/item-mall-database.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-display-only-limits-20261013.md` | [采集限购商品购买返回99：运营配置修复](../implementation/items/item-mall-display-only-limits-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-dressroom-capture-20261011.md` | [商城试衣间的独立消息与本轮采集覆盖](../implementation/items/item-mall-dressroom-capture-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-gp-lp-open.md` | [GP / LP 铺的独立开启状态](../implementation/items/item-mall-gp-lp-open.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-limit-display-20261013.md` | [商城限购数量标记恢复](../implementation/items/item-mall-limit-display-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-management-20261011.md` | [独立商城运营目录与GM管理](../implementation/items/item-mall-management-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-official-content-gap.md` | [官服商城与本地模板目录的差异](../implementation/items/item-mall-official-content-gap.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-open-state.md` | [商城入口的两层门控](../implementation/items/item-mall-open-state.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-pending-delay-20261009.md` | [连续购买后的暂存列表延迟](../implementation/items/item-mall-pending-delay-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-purchase-limits-20261012.md` | [商城账号限购规则、原子计数与购买等待边界](../implementation/items/item-mall-purchase-limits-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-quota-refresh-20261013.md` | [商城剩余额度刷新与达到上限停用购买按钮](../implementation/items/item-mall-quota-refresh-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-mall-search-listing-20261011.md` | [商城关键词检索、体型筛选与无效商品下架](../implementation/items/item-mall-search-listing-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/item-scene-memory-admission-20261013.md` | [普通道具施法、自身效果与场景待办的内存接纳](../implementation/items/item-scene-memory-admission-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-special-memory-async-20261013.md` | [普通工具、职业重置券和时装附魔的角色内存处理](../implementation/items/item-special-memory-async-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-use-coverage-20261013.md` | [当前道具使用入口覆盖率（2026-10-13）](../implementation/items/item-use-coverage-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/item-use-data.md` | [资料驱动的物品使用：固定量持续 HP 恢复](../implementation/items/item-use-data.md) | 完整归档，退出当前入口 |
| `docs/findings/item-use-routing-20261010.md` | [可使用道具分类、统一入口与字段映射（2026-10-10）](../implementation/items/item-use-routing-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/kfm-action-registry-b18-20261009.md` | [当前 KFM 动作注册与显式普通攻击资格：B18](../implementation/scene/kfm-action-registry-b18-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/launcher-direct-login-ui-20261015.md` | [本地启动器界面与直接登录（2026-10-15）](../implementation/tools/launcher-direct-login-ui-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/launcher-directinput-startup-20261015.md` | [客户端 DirectInput 启动弹窗诊断](../implementation/tools/launcher-directinput-startup-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/launcher-hp-schema-startup-failure-20261013.md` | [登录器启动失败：缺少 HP 保存回执结构（2026-10-13）](../implementation/tools/launcher-hp-schema-startup-failure-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/launcher-preparation-diagnostics-20261013.md` | [登录器准备脚本报错与诊断修复（2026-10-13）](../implementation/tools/launcher-preparation-diagnostics-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/launcher-server-startup-wait-20261009.md` | [登录器等待服务启动卡住（2026-10-09）](../implementation/tools/launcher-server-startup-wait-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/life-skills-rmi-static-survey-20261013.md` | [生活技能 RMI 与静态资料初步盘点（2026-10-13）](../implementation/character/life-skills-rmi-static-survey-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/live-scene-position-combat-fixes-b26-20261009.md` | [活动出生、下线位置与实际装备战斗修复 B26](../implementation/combat/live-scene-position-combat-fixes-b26-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/local-server-runtime-update-20261010-2139.md` | [本地服务端运行更新（2026-10-10 21:39）](../deployments/local-server-runtime-update-20261010-2139.md) | 完整归档，退出当前入口 |
| `docs/findings/lv28-weapon-box-static-source-20261010.md` | [Lv28武器箱及静态奖励来源补充](../implementation/items/lv28-weapon-box-static-source-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/main-weapon-combat-adaptation-b23-20261009.md` | [B23 实际双手斧装备、攻击输入与原子耐久](../implementation/items/main-weapon-combat-adaptation-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/main-weapon-strengthening-integration-b23-20261009.md` | [强化贡献接入主武与战斗资源事务（B23）](../implementation/items/main-weapon-strengthening-integration-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/mall-lease-activity-decoupling-20261012.md` | [商城目录、角色租约续期与场景活动配置解耦](../implementation/services/mall-lease-activity-decoupling-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/map-effect-executor-scope-20261015.md` | [公共效果执行器按实际 owner 发布](../implementation/scene/map-effect-executor-scope-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/map-effect-owner-cow-and-control-diagnostics-20261015.md` | [Effect owner 写时复制与控制提案诊断（2026-10-15）](../implementation/scene/map-effect-owner-cow-and-control-diagnostics-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/map-observer-retirement-publication-20261015.md` | [Map 退休先停止观察，再完成已接纳发布](../implementation/scene/map-observer-retirement-publication-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/map-published-effect-read-cache-20261015.md` | [已发布 Effect owner 的不可变读取复用（2026-10-15）](../implementation/scene/map-published-effect-read-cache-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/map-recovery-publication-expiry-20261015.md` | [已提交恢复结果跨越 Buff 显示到期点](../implementation/scene/map-recovery-publication-expiry-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/map-scheduled-frame-advancement-20261015.md` | [Map 场景按帧推进与退出跟进](../implementation/scene/map-scheduled-frame-advancement-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/melee-action-presentation-20261009.md` | [Impact 普通攻击起手、模型 text key 与结果表现](../implementation/combat/melee-action-presentation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-archive-ipc-client-20261014.md` | [Game → Archive IPC 与管理入口（2026-10-14）](../implementation/services/mmo-archive-ipc-client-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-character-entry-scheduler-20261014.md` | [角色旧入口纳入公平调度：受控异步续段](../implementation/services/mmo-character-entry-scheduler-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-code-review-20261013.md` | [多人 MMO 全仓代码审查与框架取舍](../validation/mmo-code-review-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-connection-pipeline-20261014.md` | [MMO连接输入与输出流水收口（2026-10-14）](../implementation/services/mmo-connection-pipeline-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-entry-scene-connection-20261014.md` | [MMO 改造：角色入口、场景共同提交和连接流水](../implementation/services/mmo-entry-scene-connection-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-foundation-first-batch-20261014.md` | [百人单服 MMO 改造：首批公共基础](../implementation/services/mmo-foundation-first-batch-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-pipeline-test-deployment-20261014.md` | [MMO 入口、场景提交与连接流水测试部署](../validation/mmo-pipeline-test-deployment-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-scene-commit-foundation-20261014.md` | [场景共同提交公共入口（2026-10-14）](../implementation/services/mmo-scene-commit-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/mmo-urgent-correctness-20261013.md` | [多人 MMO 首批紧急正确性与角色隔离修复](../implementation/services/mmo-urgent-correctness-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/model-bounds-catalog-20261009.md` | [当前 Impact 模型边界资料接口](../implementation/scene/model-bounds-catalog-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/model-kfm-canonical-adaptation-b17-20261009.md` | [模型规范入库与普通攻击责任收敛：B17](../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/model-motion-catalog-20261009.md` | [当前模型动作与命中时间资料接口](../implementation/scene/model-motion-catalog-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/model-ordinary-action-family-b16-20261009.md` | [当前普通攻击动作家族与选中模型路径资格](../implementation/scene/model-ordinary-action-family-b16-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/model-ordinary-action-family-b17-20261009.md` | [当前普通动作家族：具体 manager 写入口与实时事件链](../implementation/scene/model-ordinary-action-family-b17-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/model-ordinary-action-family-followup-b17-20261009.md` | [B17 补充：普通动作家族的精确下游与表现组件身份](../implementation/scene/model-ordinary-action-family-followup-b17-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/monster-ai-skill-gap-20261011.md` | [跳跳兔老大不放技能：当前怪物 AI 接入边界](../implementation/scene/monster-ai-skill-gap-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/monster-death-presentation-b28-20261009.md` | [怪物死亡动画链修复（B28）](../implementation/scene/monster-death-presentation-b28-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/monster-death-rewards-20261010.md` | [通用怪物死亡奖励与副本经验对照（2026-10-10）](../implementation/scene/monster-death-rewards-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/monster-displacement-effects-20261011.md` | [通用怪物跃击、击退与浮空接入](../implementation/scene/monster-displacement-effects-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/monster-skill-ai-adaptation-20261011.md` | [怪物技能 AI 通用接入与当前资料入库](../implementation/scene/monster-skill-ai-adaptation-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/mount-system-research-20261013.md` | [坐骑资料、骑乘协议与业务边界研究](../implementation/scene/mount-system-research-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/notification-routing-20261011.md` | [五类玩家通知与客户端自动伤害日志](../implementation/combat/notification-routing-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-equipment-shop-adaptation-b24-20261009.md` | [普通装备店购买接入 B24](../implementation/items/npc-equipment-shop-adaptation-b24-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-equipment-shop-instance-adaptation-20261009.md` | [NPC10210／store514 装备实例创建适配](../implementation/items/npc-equipment-shop-instance-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-interaction-boundary-b20-20261009.md` | [当前 NPC 对话与商店开窗边界（B20，2026-10-09）](../implementation/quests/npc-interaction-boundary-b20-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-potion-costume-purchase-b29-20261009.md` | [NPC 药水与时装购买修复 B29](../implementation/items/npc-potion-costume-purchase-b29-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-shop-native-indices-b24-20261009.md` | [当前 NPC 商店商品索引修复 B24](../implementation/items/npc-shop-native-indices-b24-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-shop-p1-fishing-purchase-20261009.md` | [NPC 商店 P1 首批：普通金币钓具与鱼饵（2026-10-09）](../implementation/items/npc-shop-p1-fishing-purchase-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-shop-priorities-p0-20261009.md` | [NPC 商店 P0/P1/P2 与首批接入（2026-10-09）](../implementation/items/npc-shop-priorities-p0-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-shop-purchase-adaptation-b23-20261009.md` | [普通 NPC 购买成功链路 B23](../implementation/items/npc-shop-purchase-adaptation-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-shop-purchase-checkpoint-b22-20261009.md` | [普通NPC商店购买检查点 B22](../implementation/items/npc-shop-purchase-checkpoint-b22-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/npc-shop-support-inventory-20261009.md` | [当前 Impact NPC 商店支持清单（2026-10-09）](../validation/npc-shop-support-inventory-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/official-capture-decryption-20261007.md` | [官服自有会话抓包解密（2026-10-07）](../research/impact/official-capture-decryption-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/official-gameplay-alignment-20261007.md` | [官服操作采集的首批对齐项](../research/impact/official-gameplay-alignment-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/official-gameplay-capture-20261007.md` | [官服玩法参考抓包与解密（2026-10-07）](../research/impact/official-gameplay-capture-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/official-initialization-capture-20261007.md` | [官服角色入场参考抓包（2026-10-07）](../research/impact/official-initialization-capture-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/official-jump-reference-20261007.md` | [官服地面起跳与二段跳参考](../research/impact/official-jump-reference-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/official-login-network-20261007.md` | [官服 Click Start 卡住与连接中断](../research/impact/official-login-network-20261007.md) | 完整归档，退出当前入口 |
| `docs/findings/online-hp-memory-only-20261013.md` | [在线HP内存化与退出保存](../implementation/services/online-hp-memory-only-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/orange-equipment-fixed-effects-20261010.md` | [当前橙装的固定属性与效果（2026-10-10）](../implementation/items/orange-equipment-fixed-effects-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-attack-cache-adaptation-b16-20261009.md` | [玩家目标缓存、怪物最终属性候选与当前结果协议接入（B16/I12）](../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-attack-result-cache-b16-20261009.md` | [当前普通命中共用属性结果缓存：B16](../implementation/combat/ordinary-attack-result-cache-b16-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-combat-adaptation-plan-20261009.md` | [普通怪对玩家近战的最小适配方案（B13）](../implementation/combat/ordinary-combat-adaptation-plan-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-combat-attributes-20261009.md` | [普通生物战斗属性当前输入（B13）](../implementation/combat/ordinary-combat-attributes-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-explicit-actions-b18-20261009.md` | [当前显式普通动作与共享攻击接入边界：B18](../implementation/combat/ordinary-explicit-actions-b18-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-item-memory-async-20261013.md` | [普通道具使用与开箱统一内存处理](../implementation/items/ordinary-item-memory-async-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-melee-damage-candidate-b14-20261009.md` | [普通怪对玩家的独立近战伤害候选（B14）](../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-module-memory-20261013.md` | [换装、强化和任务统一角色内存处理](../implementation/services/ordinary-module-memory-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-module-memory-deployment-20261013.md` | [换装、强化和任务内存入口运行升级](../deployments/ordinary-module-memory-deployment-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-player-action-review-20261010.md` | [玩家普攻动作与武器显示复核（2026-10-10）](../validation/ordinary-player-action-review-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-result-resources-b17-20261009.md` | [当前普通结果资源与起手责任：B17](../implementation/combat/ordinary-result-resources-b17-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-skill-inputs.md` | [当前普通技能输入：距离与伤害系数消费者](../implementation/combat/ordinary-skill-inputs.md) | 完整归档，退出当前入口 |
| `docs/findings/ordinary-skill-target-distance-20261009.md` | [当前普通技能目标距离与资料接入（B12）](../implementation/combat/ordinary-skill-target-distance-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/origin-helper-enable-20261011.md` | [启源小帮手开启条件](../implementation/combat/origin-helper-enable-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/periodic-buff-display-20261012.md` | [周期Buff重复新增包修复（2026-10-12）](../implementation/combat/periodic-buff-display-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/persistence-contract-foundation-20261014.md` | [Game / Archive：首批纯值协议基础](../implementation/services/persistence-contract-foundation-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/player-attribute-factory-20261010.md` | [当前 Impact 属性目录与来源工厂](../implementation/combat/player-attribute-factory-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/player-attribute-inventory-current-20261010.md` | [当前 Impact 属性目录（工具生成）](../implementation/combat/player-attribute-inventory-current-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/player-combat-attributes-b14-20261009.md` | [B14 当前玩家最终防御、闪躲属性映射](../implementation/character/player-combat-attributes-b14-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-combat-attributes-b15-20261009.md` | [B15 当前玩家防御、闪躲缓存字段与基础面板消费链](../implementation/character/player-combat-attributes-b15-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-death-repair-20261010.md` | [玩家死亡不同步及死亡后移动修复](../implementation/combat/player-death-repair-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/player-glide-dive-effects-20261013.md` | [翔天术与急降效果层接入](../implementation/combat/player-glide-dive-effects-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/player-glide-dive-research-20261013.md` | [翔天术与急降实现研究](../implementation/combat/player-glide-dive-research-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/player-health-checkpoint-20261011.md` | [玩家HP内存提交与合并保存](../implementation/services/player-health-checkpoint-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/player-initial-skills.md` | [职业学习条件与初始技能下发](../implementation/character/player-initial-skills.md) | 完整归档，退出当前入口 |
| `docs/findings/player-melee-candidate-and-npc-b20-20261009.md` | [B20 玩家普通裁定、生成职责与实机交互记录](../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-offensive-attributes-b19-20261009.md` | [B19 当前玩家进攻缓存字段与独立共享快照](../implementation/character/player-offensive-attributes-b19-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-ordinary-attack-adaptation-b19-20261009.md` | [B19 玩家普通请求、进攻快照与生成事件边界](../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-ordinary-combat-adaptation-b20-20261009.md` | [玩家普通近战输入与共享实例执行接入（B20）](../implementation/combat/player-ordinary-combat-adaptation-b20-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-ordinary-request-b19-20261009.md` | [当前玩家普通攻击请求：B19](../implementation/combat/player-ordinary-request-b19-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-skill-cast-movement-20261012.md` | [玩家施法位移与圣剑跃击接线](../implementation/combat/player-skill-cast-movement-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/player-skill-effects-fury-adaptation-b23-20261009.md` | [玩家技能效果与怒气档位业务适配（B23）](../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-skill-targeting-catalog-20261009.md` | [当前版本职业技能与学习条件](../research/impact/player-skill-targeting-catalog-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-skill-terminal-cancellation-20261015.md` | [玩家技能中止终态与生物效果归属退休（2026-10-15）](../implementation/combat/player-skill-terminal-cancellation-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/player-skill-timing-adaptation-b23-20261009.md` | [当前目标技能定时适配（B23）](../implementation/combat/player-skill-timing-adaptation-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/player-stat-points-current-20261011.md` | [攻击 / 防御点数与六轴分配（2026-10-11）](../implementation/character/player-stat-points-current-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/pool-static-isolation-20261013.md` | [共享PG容量与静态资料首次加载隔离（2026-10-13）](../implementation/services/pool-static-isolation-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/postgres-foundation-assets-20261011.md` | [PG 公共连接池、事务入口与库存／货币并发样板](../implementation/tools/postgres-foundation-assets-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/postgres-login-ground-optimization-20261011.md` | [PG 登录读取、连接准备与地面掉落投影优化](../implementation/tools/postgres-login-ground-optimization-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/postgres-login-scene-latency-20261011.md` | [PG 切换后登录与城镇进入延迟](../implementation/tools/postgres-login-scene-latency-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/postgres-runtime-cutover-20261011.md` | [业务与商城 PostgreSQL 迁移和运行切换](../deployments/postgres-runtime-cutover-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/postgres-schema-comments-20261012.md` | [共用开发库表与字段中文备注](../implementation/tools/postgres-schema-comments-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-blood-energy-public-chain-20261013.md` | [3032/3033/3034血能与血魂公共链（2026-10-13）](../implementation/combat/profession-blood-energy-public-chain-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-frequent-macro-v15-adaptation-20261011.md` | [高频职业技能宏：V15参考与当前接入（2026-10-11）](../implementation/combat/profession-frequent-macro-v15-adaptation-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-macro-next-20261011.md` | [职业技能剩余宏续追与2039治疗量候选接入（2026-10-11）](../implementation/combat/profession-macro-next-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-multistroke-public-chain-20261013.md` | [1031连击公共伤害与Runtime接线（2026-10-13）](../implementation/combat/profession-multistroke-public-chain-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-periodic-priority-20261013.md` | [职业宏续批：2054持续伤害增幅、3023周期吸血与后续优先级（2026-10-13）](../implementation/combat/profession-periodic-priority-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-shield-public-chain-20261013.md` | [2069次数护盾公共链：消耗、破盾与到期效果（2026-10-13）](../implementation/combat/profession-shield-public-chain-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-skill-catalog.md` | [当前版本职业技能与学习条件](../research/impact/profession-skill-catalog.md) | 完整归档，退出当前入口 |
| `docs/findings/profession-summon-public-chain-20261013.md` | [职业召唤2077／1080与1999关联技能公共链（2026-10-13）](../implementation/combat/profession-summon-public-chain-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/public-server-reference-20261008.md` | [公开服务端参考资源调查](../implementation/combat/public-server-reference-20261008.md) | 完整归档，退出当前入口 |
| `docs/findings/quality-combo-combat-adaptation-b26-20261009.md` | [品质词条进入装备与战斗贡献（B26，2026-10-09）](../implementation/combat/quality-combo-combat-adaptation-b26-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-buff-observer-families-20261011.md` | [任务 Buff 观察公共能力与后续生产者缺口（2026-10-11）](../implementation/quests/quest-buff-observer-families-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-buff-recycling-families-20261011.md` | [任务 Buff 原子回收公共能力（2026-10-11）](../implementation/quests/quest-buff-recycling-families-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-capability-families-20261011.md` | [任务公共能力整类补齐：首批与缺口台账](../implementation/quests/quest-capability-families-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-card-native-close-regression-20261013.md` | [任务卡开窗后被NPC关闭回包重置（2026-10-13）](../validation/quest-card-native-close-regression-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-click-3227-network-20261010.md` | [任务3227点击无响应：当前网络入口与普通子集接入](../implementation/quests/quest-click-3227-network-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-deferred-assets-compatibility-audit-20261012.md` | [任务链与异步角色资产的兼容核对（2026-10-12）](../validation/quest-deferred-assets-compatibility-audit-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-effect-macros-buffcheck-20261011.md` | [效果宏与 BuffCheck 公共接线（2026-10-11）](../implementation/quests/quest-effect-macros-buffcheck-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-event-notifications-20261012.md` | [任务事件提交后通知与取消数据库轮询（2026-10-12）](../implementation/quests/quest-event-notifications-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-field-consumers-20261011.md` | [任务未知列的当前客户端消费者续追（2026-10-11）](../implementation/quests/quest-field-consumers-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-field-semantics-20261011.md` | [任务主表字段语义与物理改名（2026-10-11）](../implementation/quests/quest-field-semantics-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-field-semantics-continued-20261011.md` | [任务字段语义续追与正式列名迁移（2026-10-11）](../implementation/quests/quest-field-semantics-continued-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-flow-latency-and-kill-progress-20261010.md` | [任务延迟、后续开窗与跳跳兔数量更新（2026-10-10）](../implementation/quests/quest-flow-latency-and-kill-progress-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-full-control-self-system-effects-20261010.md` | [3236完整领取链与2055本人系统子效果（2026-10-10）](../implementation/quests/quest-full-control-self-system-effects-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-gather-inventory-progress-20261011.md` | [采集、任务物品自动入包与数量同步（2026-10-11）](../implementation/quests/quest-gather-inventory-progress-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-gather-motion-20261011.md` | [采集距离、准备动作与结束状态修复（2026-10-11）](../implementation/quests/quest-gather-motion-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-item-effect-lifecycle-20261011.md` | [道具效果生命周期与生成器事件生产链（2026-10-11）](../implementation/quests/quest-item-effect-lifecycle-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-live-assets-projection-20261012.md` | [任务目标与异步角色资产的即时投影适配（2026-10-12）](../implementation/quests/quest-live-assets-projection-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-memory-async-persistence-20261013.md` | [任务内存提案与统一异步保存（2026-10-13）](../implementation/quests/quest-memory-async-persistence-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-native-lifecycle-candidate-20261010.md` | [普通任务原生宏与事务消费者：第一批候选实现](../implementation/quests/quest-native-lifecycle-candidate-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-npc-item-transfer-families-20261011.md` | [任务物品公共转交与领取（2026-10-11）](../implementation/quests/quest-npc-item-transfer-families-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-patrol-summon-presentation-20261011.md` | [捕鸟模式2与1070特殊召唤呈现（2026-10-11）](../implementation/quests/quest-patrol-summon-presentation-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-postgres-access-audit-20261012.md` | [任务链 PostgreSQL 高频访问审计（2026-10-12）](../validation/quest-postgres-access-audit-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-prerequisites-and-diary-sync-20261010.md` | [任务前置缺口清单与日志同步修复（2026-10-10）](../implementation/quests/quest-prerequisites-and-diary-sync-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-query-batching-20261012.md` | [任务事实批量读取与事务回执复用（2026-10-12）](../implementation/quests/quest-query-batching-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-reentry-initialization-20261015.md` | [五服务任务重登初始化遗漏修复（2026-10-15）](../implementation/quests/quest-reentry-initialization-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-reward-chain-20261011.md` | [任务奖励实例、升级属性与后续任务衔接公共链](../implementation/quests/quest-reward-chain-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-reward-experience-integration-20261010.md` | [当前任务 RewardExp 与成长事务接口接入](../implementation/quests/quest-reward-experience-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-reward-owner-binding-20261015.md` | [任务内存奖励未绑定领取角色导致交付拒绝](../implementation/quests/quest-reward-owner-binding-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-scene-event-acceptance-20261010.md` | [后续任务3236接取阻断与任务场景事件入口（2026-10-10）](../implementation/quests/quest-scene-event-acceptance-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-self-item-capability-families-20261011.md` | [212种自身事件道具：公共能力阻断与生产链（2026-10-11）](../implementation/quests/quest-self-item-capability-families-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-self-item-event-chain-20261011.md` | [自身任务道具施用与事件生产链（2026-10-11）](../implementation/quests/quest-self-item-event-chain-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-starter-branches-20261010.md` | [后续职业任务接取修复（2026-10-10）](../implementation/quests/quest-starter-branches-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-summon-player-context-20261011.md` | [1070召唤与生成器击杀玩家上下文（2026-10-11）](../implementation/quests/quest-summon-player-context-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-system-clues-20261008.md` | [游戏任务系统线索（2026-10-08）](../implementation/quests/quest-system-clues-20261008.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-target-tool-preparation-20261016.md` | [目标任务道具动作、读条与到期结算（2026-10-16）](../implementation/quests/quest-target-tool-preparation-20261016.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-tool-family-audit-20261010.md` | [任务锤与同类任务工具覆盖调查（2026-10-10）](../validation/quest-tool-family-audit-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-tool-integration-20261010.md` | [任务工具统一接入（2026-10-10）](../implementation/quests/quest-tool-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-tracker-live-refresh-20261015.md` | [已交付任务追踪残留与全量包边界（2026-10-15）](../implementation/quests/quest-tracker-live-refresh-20261015.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-tracking-preferences-and-quick-items-20261016.md` | [任务追踪偏好与快捷任务道具（2026-10-16）](../implementation/quests/quest-tracking-preferences-and-quick-items-20261016.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-transfer-eidolon-gender-20261011.md` | [任务传送、源神阶段奖励与体型事件公共接线](../implementation/quests/quest-transfer-eidolon-gender-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/quest-turnin-growth-disconnect-20261011.md` | [交付任务升级后断线：运行时属性回执缺失](../implementation/quests/quest-turnin-growth-disconnect-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/remaining-cross-character-storage-waits-20261013.md` | [紧急修复后的跨角色存储等待复核](../implementation/services/remaining-cross-character-storage-waits-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/remaining-equipment-wearing-20261011.md` | [剩余装备通用穿戴接入](../implementation/items/remaining-equipment-wearing-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/reward-channel-pickup-ui-20261013.md` | [奖励分类频道与物品获得 UI 补接](../implementation/quests/reward-channel-pickup-ui-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-business-candidates-checkpoint-b22-20261009.md` | [46项RMI业务候选审计checkpoint（B22）](../research/impact/rmi-business-candidates-checkpoint-b22-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-business-name-examples.md` | [RMI 相关业务函数名称示例](../research/impact/rmi-business-name-examples.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-c44722-20261009.md` | [World C44722：格式已确认，业务用途待验证](../research/impact/rmi-c44722-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-migration-progress-20261009-b23.md` | [RMI全量归类与独立进度轴](../research/impact/rmi-migration-progress-20261009-b23.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-migration-progress-20261009-b24.md` | [RMI全量归类与独立进度轴](../research/impact/rmi-migration-progress-20261009-b24.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-migration-progress-20261009-v2.md` | [RMI全量归类与独立进度轴（B22）](../research/impact/rmi-migration-progress-20261009-v2.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-migration-progress-20261009.md` | [RMI全量归类与独立进度轴（B22）](../research/impact/rmi-migration-progress-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/rmi-migration-progress-20261013.md` | [1140项RMI最新进度（2026-10-13）](../research/impact/rmi-migration-progress-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-activity-operation-gates-b26-20261009.md` | [S002 活动出生与本地运营开关（B26）](../implementation/scene/scene-activity-operation-gates-b26-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-biology-death-cleanup-adaptation-b15-20261009.md` | [共享生物死亡终态与注销候选接入（B15/I11）](../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-collision-adaptation-20261011.md` | [通用跃击与击退的地图碰撞](../implementation/scene/scene-collision-adaptation-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-entry-frozen-inventory-save-20261013.md` | [换装保存失败后无法进入场景（2026-10-13）](../implementation/scene/scene-entry-frozen-inventory-save-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-event-activation-reconstruction-b18-20261009.md` | [S002 场景事件入口与生成启停边界（B18）](../implementation/quests/scene-event-activation-reconstruction-b18-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-event-consumers-b14-20261009.md` | [Impact .58 场景事件解析与 born_area 消费边界（B14）](../implementation/quests/scene-event-consumers-b14-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-event-consumers-b15-20261009.md` | [Impact .58 SceneData 的实际读取链与活动生成边界（B15）](../implementation/quests/scene-event-consumers-b15-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-event-routing-and-dialogue-boundary-b19-20261009.md` | [任务/活动 NPC 的 Zone 回包与条件对白边界（B19）](../implementation/quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-events-common-executor-20261010.md` | [任务工具故障与场景事件共用执行器](../implementation/scene/scene-events-common-executor-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-generator-business-adaptation-b21-20261009.md` | [共享生成器数量、源槽与死亡补刷接入（B21）](../implementation/scene/scene-generator-business-adaptation-b21-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-monster-population-s002-20261010.md` | [S002普通怪数量与补刷现状查询](../implementation/scene/scene-monster-population-s002-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-multi-map-admission-20261010.md` | [当前 Impact 通用地图接入](../implementation/scene/scene-multi-map-admission-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-ordinary-ai-business-adaptation-20261009.md` | [普通追击、返程与原生止动接入（B11 / I07）](../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-ordinary-ai-controller-adaptation-20261009.md` | [普通被动 AI 候选控制器接入（B11）](../implementation/scene/scene-ordinary-ai-controller-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-ordinary-attack-commit-adaptation-b14-20261009.md` | [普通攻击提交与玩家HP同步接入（B14/I10）](../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-ordinary-attack-inputs-adaptation-20261009.md` | [普通攻击资料与候选计时接入（B13/I09）](../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-ordinary-combat-business-adaptation-20261009.md` | [普通AI返程恢复与战斗输入适配（B12 / I08）](../implementation/scene/scene-ordinary-combat-business-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-patrol-all-modes-adaptation-20261009.md` | [全模式巡逻候选接入](../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-patrol-business-adaptation-20261009.md` | [普通怪巡逻业务接入与地图复核（B10 / I06）](../implementation/scene/scene-patrol-business-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-placement-spatial-audit.md` | [S002 布置、巡逻与官服坐标离线审计](../validation/scene-placement-spatial-audit.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-return-hp-business-adaptation-20261009.md` | [普通生物返程完成后的共享HP恢复候选](../implementation/scene/scene-return-hp-business-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-runtime-business-corrections-20261009.md` | [地图生成与静态实体移动修正](../implementation/scene/scene-runtime-business-corrections-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-spawn-eligibility-policy-20261009.md` | [当前场景出生资格与物件巡逻修正](../implementation/scene/scene-spawn-eligibility-policy-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-state-no-move-adaptation-20261010.md` | [2055 StateNoMove 场景、移动与 AI 消费](../implementation/scene/scene-state-no-move-adaptation-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-storage-decoupling-20261012.md` | [场景持久提交、HP保存与奖励调度解耦](../implementation/scene/scene-storage-decoupling-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/scene-target-relations.md` | [场景生物类型与攻击目标关系](../implementation/scene/scene-target-relations.md) | 完整归档，退出当前入口 |
| `docs/findings/self-hud-panel-resource.md` | [自角色 HUD 面板资源前置条件](../implementation/combat/self-hud-panel-resource.md) | 完整归档，退出当前入口 |
| `docs/findings/self-hud-refresh.md` | [自角色 HUD 刷新](../implementation/combat/self-hud-refresh.md) | 完整归档，退出当前入口 |
| `docs/findings/server-latency-b25-20261009.md` | [服务端请求延迟诊断 B25（2026-10-09）](../implementation/tools/server-latency-b25-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/server-reuse-entry-exit-review-20261010.md` | [服务端公共入口、出口与硬编码审查](../validation/server-reuse-entry-exit-review-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/server-reuse-followup-20261011.md` | [货币、物品事务与公共状态出口整合续批](../implementation/tools/server-reuse-followup-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/server-reuse-integration-20261010.md` | [服务端公共出入口整合实施记录](../implementation/tools/server-reuse-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/server-runtime-configuration-20261011.md` | [业务数据库运营配置与统一热重载](../implementation/tools/server-runtime-configuration-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/session-exit-rmi-20261009.md` | [菜单退出倒计时与返回选人链（2026-10-09）](../implementation/character/session-exit-rmi-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-cast-equipment-refusal-20261013.md` | [手里剑技能全面拒绝：套装事件缺口](../implementation/combat/shuriken-cast-equipment-refusal-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-cast-latency-20261013.md` | [手里剑首次召唤、伙伴技能卡顿](../implementation/combat/shuriken-cast-latency-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-damage-followup-20261012.md` | [手里剑无伤害与风遁无效果续修（2026-10-12）](../implementation/combat/shuriken-damage-followup-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-ground-height-20261013.md` | [风遁持续风场高度修正（2026-10-13）](../implementation/combat/shuriken-ground-height-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-post-proc-skill-refusal-20261013.md` | [套装触发后再次无法施放技能](../implementation/combat/shuriken-post-proc-skill-refusal-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-skill-implementation-20261012.md` | [手里剑资源、影武者和蓄力修复（2026-10-12）](../implementation/combat/shuriken-skill-implementation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/shuriken-skill-troubleshooting-20261012.md` | [手里剑技能实机故障排查（2026-10-12）](../implementation/combat/shuriken-skill-troubleshooting-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-buff-hover-metadata-20261010.md` | [普通 buff 悬停的公式等级与周期字段](../implementation/combat/skill-buff-hover-metadata-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-combat-data.md` | [当前Impact技能战斗字段映射](../implementation/combat/skill-combat-data.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-control-system-effects-20261010.md` | [控制宏生成的系统子效果与当前 buff 缓存（2026-10-10）](../implementation/combat/skill-control-system-effects-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-field-followup-20261013.md` | [C_Spell 未确认字段续查（2026-10-13）](../implementation/combat/skill-field-followup-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-fields-continued-20261014.md` | [C_Spell 剩余字段续查与入库（2026-10-14）](../implementation/combat/skill-fields-continued-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-fields-next-batch-20261014.md` | [C_Spell 下一批字段：施放间隔、源视觉、受击动作与过场（2026-10-14）](../implementation/combat/skill-fields-next-batch-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-fields-remaining27-20261014.md` | [C_Spell 剩余27列续查与LAN超时诊断（2026-10-14）](../implementation/combat/skill-fields-remaining27-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-fields-remaining30-20261014.md` | [C_Spell 剩余30列续查：图标、战斗分类与自动使用替代（2026-10-14）](../implementation/combat/skill-fields-remaining30-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-fury-chain-20261009.md` | [定目标斧技能的怒气：当前字段、通知与 V15 候选状态](../implementation/combat/skill-fury-chain-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-generic-executor-field-map-20261010.md` | [当前技能字段映射与通用执行器依据（2026-10-10）](../implementation/combat/skill-generic-executor-field-map-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-native-transport-and-fury-buffs-20261009.md` | [当前技能日志传输与怒气图标证据](../implementation/combat/skill-native-transport-and-fury-buffs-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-next-effect-zero-level-20261010.md` | [宏1082子效果等级修正](../implementation/combat/skill-next-effect-zero-level-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-root-selected-reference-20261010.md` | [技能根效果的施法公式记录与等级来源](../implementation/combat/skill-root-selected-reference-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-scene-runtime-selection-20261010.md` | [技能效果运行时的场景归属](../implementation/combat/skill-scene-runtime-selection-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-source-modifier-qualification-20261010.md` | [技能来源状态、无修正资格与根类型排除字段追踪](../implementation/combat/skill-source-modifier-qualification-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/skill-unassigned-kind1-inventory-20261010.md` | [当前kind1、职业mask0技能定义待归属清单（2026-10-10）](../validation/skill-unassigned-kind1-inventory-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/special-currency-storage-20261010.md` | [当前特殊货币与存储字段](../implementation/items/special-currency-storage-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/spell-bit40-consumer-review-20261014.md` | [技能flags bit40消费者续查](../validation/spell-bit40-consumer-review-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/sqlite-high-frequency-write-audit-20261011.md` | [除实时血量外的 SQLite 高频访问审计](../validation/sqlite-high-frequency-write-audit-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/starball-2121-party-followup-20261013.md` | [星天球2121与范围队友续补（2026-10-13）](../implementation/combat/starball-2121-party-followup-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/starball-cast-disconnect-20261016.md` | [星天球命运选定施法断线修复（2026-10-16）](../implementation/combat/starball-cast-disconnect-20261016.md) | 完整归档，退出当前入口 |
| `docs/findings/starball-public-chain-20261013.md` | [星天球宏与职业公共链接入（2026-10-13）](../implementation/combat/starball-public-chain-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/starball-skill-macro-gaps-20261013.md` | [星天球技能宏缺口清单（2026-10-13）](../implementation/combat/starball-skill-macro-gaps-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/strengthening-attribute-adaptation-20261009.md` | [强化实例到装备贡献与玩家属性的适配接口](../implementation/items/strengthening-attribute-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/strengthening-memory-admission-20261013.md` | [强化统一角色内存提案与后台保存](../implementation/items/strengthening-memory-admission-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/strengthening-quality-attribute-adaptation-20261009.md` | [实例六品质与强化属性合成（2026-10-09）](../implementation/items/strengthening-quality-attribute-adaptation-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/strengthening-rmi-v15-audit-20261009.md` | [强化 RMI 台账、实现与 V15 差异核对](../validation/strengthening-rmi-v15-audit-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/sweep-skill-chain-b28-20261009.md` | [横扫斩的完整范围与动作链（B28）](../implementation/combat/sweep-skill-chain-b28-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-animation-regression-20261013.md` | [太刀出招通知回退：完整动作、特效与蓄力释放](../validation/tachi-animation-regression-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-cast-interval-consumers-20261014.md` | [我流原10施放间隔：期限读取与回包登记资格](../implementation/combat/tachi-cast-interval-consumers-20261014.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-cooldown-truncation-20261012.md` | [太刀我流 0.1 秒 CD：Impact 客户端冷却取整证据与适配](../implementation/combat/tachi-cooldown-truncation-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-dash-concurrent-action-20261013.md` | [暗牙突：突刺动作与突进同时启动（2026-10-13）](../implementation/combat/tachi-dash-concurrent-action-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-equipment-refusal-20261013.md` | [太刀与普攻被装备资格阻断：事件头读取及2148受物理暴击触发](../implementation/combat/tachi-equipment-refusal-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-input-projectile-followup-20261013.md` | [我流零冷却与居合斩短按、刀气修复](../implementation/combat/tachi-input-projectile-followup-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-keeping-exit-chain-20261013.md` | [我流每轮退出动作状态：结束回调与重新起手链](../implementation/combat/tachi-keeping-exit-chain-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-keeping-loop-evidence-20261013.md` | [我流动作仍停顿：V15通知续接与当前循环字段复核](../implementation/combat/tachi-keeping-loop-evidence-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-keeping-native-hit-stop-20261013.md` | [我流人物停顿：保持动作状态与原生命中停顿](../implementation/combat/tachi-keeping-native-hit-stop-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-keeping-publication-20261013.md` | [我流持续动作的发送抖动修复](../implementation/combat/tachi-keeping-publication-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-keeping-v15-continuity-20261013.md` | [我流保持循环"一顿一顿"：V15 续接流程与动作重播修复](../implementation/combat/tachi-keeping-v15-continuity-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-live-followup-20261012.md` | [太刀第二轮实机故障修复](../implementation/combat/tachi-live-followup-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-motion-cadence-20261013.md` | [太刀动作衔接、保持节奏与满蓄力表现](../implementation/combat/tachi-motion-cadence-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-skill-integration-20261012.md` | [太刀技能整类接入](../implementation/combat/tachi-skill-integration-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-skill-refusals-20261012.md` | [太刀实机技能拒绝定位](../implementation/combat/tachi-skill-refusals-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/tachi-two-skill-keeping-20261012.md` | [暗牙突与我流：V15 控制流程及当前候选适配](../implementation/combat/tachi-two-skill-keeping-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/targeted-skill-current-inputs-b23-20261009.md` | [当前目标技能的公式输入与动作映射（B23）](../implementation/combat/targeted-skill-current-inputs-b23-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/task-growth-death-runtime-integration-20261010.md` | [任务、经验成长与玩家死亡运行更新](../implementation/quests/task-growth-death-runtime-integration-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/trophy-equipment-events-20261013.md` | [战利品穿戴、常驻属性与装备事件接入](../implementation/items/trophy-equipment-events-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/unified-attribute-producers-20261011.md` | [装备、等级与统一属性贡献入口（2026-10-11）](../implementation/combat/unified-attribute-producers-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/unified-combat-attributes-20261010.md` | [统一战斗入口与条件属性快照](../implementation/combat/unified-combat-attributes-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/unified-damage-modifier-completion-20261011.md` | [目标元素、技能组与周期伤害公共入口整合](../implementation/combat/unified-damage-modifier-completion-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/unified-damage-source-audit-20261011.md` | [装备、被动与 Buff 增减伤统一链路检查](../validation/unified-damage-source-audit-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-1084-reference-20261011.md` | [V15 1084 定向参考（2026-10-11）](../research/v15/v15-1084-reference-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-ai-parameters-targeting-reconstruction-20261009.md` | [V15 普通 AI 参数、主动资格与选敌入口（B11）](../research/v15/v15-ai-parameters-targeting-reconstruction-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-attribute-damage-reconstruction.md` | [V15 技能属性修正与随机伤害下限](../research/v15/v15-attribute-damage-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-base-growth-reconstruction.md` | [V15角色基础成长与等级选行还原（B04）](../research/v15/v15-base-growth-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-bat-weapon-prefix-comparison-20261010.md` | [V15 蝙蝠武器前缀与当前 Impact 对照（2026-10-10）](../research/v15/v15-bat-weapon-prefix-comparison-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-biology-attribute-reconstruction.md` | [V15普通生物基础与动态属性（B07）](../research/v15/v15-biology-attribute-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-cast-cooldown-reconstruction.md` | [V15：施法时间与技能冷却算法还原](../research/v15/v15-cast-cooldown-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-cast-resource-interruption-reconstruction.md` | [V15施法资源、材料消耗与打断还原（B03）](../research/v15/v15-cast-resource-interruption-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-cast-state-persistence-reconstruction.md` | [V15：共享技能冷却、施法门控与保存恢复](../research/v15/v15-cast-state-persistence-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-combat-calculation-code.md` | [V15 ZoneServer 的命中、伤害与 HP 提交](../research/v15/v15-combat-calculation-code.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-combat-rate-parameters-reconstruction.md` | [V15命中、闪避与防御换算参数（B06）](../research/v15/v15-combat-rate-parameters-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-combat-reference.md` | [V15 服务端资料的战斗参考](../research/v15/v15-combat-reference.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-combat-server-authority.md` | [V15 ZoneServer：战斗职责与处理链](../research/v15/v15-combat-server-authority.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-death-loot-reconstruction.md` | [V15 普通怪死亡、经验与掉落代码还原（B01）](../research/v15/v15-death-loot-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-death-spawn-runtime-reconstruction-20261009.md` | [V15 死亡清理、实体寿命与生成器边界（B12）](../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-dungeons-reference.md` | [V15 副本与场景机制参考](../research/v15/v15-dungeons-reference.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-dynamic-attribute-reconstruction.md` | [V15动态属性getter还原（B03）](../research/v15/v15-dynamic-attribute-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-effect-command-reconstruction.md` | [V15 效果命令与可逆属性修改还原（B02）](../research/v15/v15-effect-command-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-enchant-runtime-reconstruction.md` | [V15 Enchant 通用运行时还原（B01）](../research/v15/v15-enchant-runtime-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-equipment-attribute-reconstruction.md` | [V15装备属性合成算法还原 B01](../research/v15/v15-equipment-attribute-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-event-loop-database-locking-20261012.md` | [V15 ZoneServer事件循环、数据库交接与锁证据（2026-10-12）](../research/v15/v15-event-loop-database-locking-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-experience-points-reconstruction.md` | [V15普通角色经验阈值与潜力点消费者（B05）](../research/v15/v15-experience-points-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-gameplay-persistence-reference-20261013.md` | [V15实时玩法与存档交接：百人单服可借鉴边界](../research/v15/v15-gameplay-persistence-reference-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-hate-ownership-reconstruction.md` | [V15 仇恨、攻击目标与奖励归属还原（B02）](../research/v15/v15-hate-ownership-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-holy-control-flow-20261012.md` | [V15圣剑、范围子效果与弹跳控制流复核（2026-10-12）](../research/v15/v15-holy-control-flow-20261012.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-hp-damage-healing-reconstruction.md` | [V15 HP损伤与治疗提交](../research/v15/v15-hp-damage-healing-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-hunt-return-runtime-reconstruction-20261009.md` | [V15 普通 Hunt / Return 控制流重建（B11）](../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-impact-effect-macro-semantic-census-20261011.md` | [V15 / Impact 效果宏语义对照与参考移植清单（2026-10-11）](../research/v15/v15-impact-effect-macro-semantic-census-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-impact-rmi-comparison-20261009.md` | [V15 ZoneServer 与 Impact RMI 注册对照](../research/v15/v15-impact-rmi-comparison-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-implementation-audit-combat.md` | [当前实现与 V15：战斗、技能、属性和移动审计](../research/v15/v15-implementation-audit-combat.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-implementation-audit-items.md` | [V15 对照：背包、穿脱、使用/buff、商城与强化实现审计](../research/v15/v15-implementation-audit-items.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-implementation-audit-world.md` | [当前实现审计：场景、野怪 AI、任务与副本](../research/v15/v15-implementation-audit-world.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-implementation-gap-audit-20261008.md` | [当前实现与V15参考端的差异审计](../research/v15/v15-implementation-gap-audit-20261008.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-mission-persistence-consumer-20261013.md` | [V15 Mission持久化消费者：缓存、周期保存、PG连接与故障策略](../research/v15/v15-mission-persistence-consumer-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-mission-rmi-registry-b22-20261009.md` | [V15 MissionServer 网络注册表补全（B22）](../research/v15/v15-mission-rmi-registry-b22-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-mission-scene-events-b21-20261009.md` | [Mission 场景条件、启停与排期消费者（B21）](../research/v15/v15-mission-scene-events-b21-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-mission-spawn-population-b21-20261009.md` | [Mission 数量补足、启停与死亡补刷（B21）](../research/v15/v15-mission-spawn-population-b21-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-monster-combat-ai-code.md` | [V15 怪物战斗 AI 原生代码参考](../research/v15/v15-monster-combat-ai-code.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-monster-spawn-reconstruction.md` | [V15 怪物出生、移除与刷新边界（B02）](../research/v15/v15-monster-spawn-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-mount-state-reconstruction-20261013.md` | [V15 骑乘状态机参考](../research/v15/v15-mount-state-reconstruction-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-npc-interaction-business-20261009.md` | [V15 NPC 对话与商店业务参考](../research/v15/v15-npc-interaction-business-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-ordinary-attack-execution-reconstruction-20261009.md` | [V15 普通攻击执行、计时与返程恢复（B12）](../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-ordinary-attack-notification-reconstruction-b17-20261009.md` | [V15 普通攻击通知与当前最小接入候选（B17）](../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-patrol-runtime-reconstruction-20261009.md` | [V15 普通巡逻控制与 Impact 候选接入（B10）](../research/v15/v15-patrol-runtime-reconstruction-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-player-kfm-fallback-b26-20261009.md` | [V15 玩家普通攻击的空命中切片回退（B26）](../research/v15/v15-player-kfm-fallback-b26-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-player-ordinary-attack-reconstruction-b19-20261009.md` | [V15 玩家对普通怪物的普攻裁定与时序（B19）](../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-profession-resource-reconstruction.md` | [V15手里剑能量恢复与虚无队列使用还原（B04）](../research/v15/v15-profession-resource-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-quest-lifecycle-reconstruction-20261010.md` | [V15 任务接取、目标完成与交付调用链](../research/v15/v15-quest-lifecycle-reconstruction-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-reward-consumer-reconstruction.md` | [V15 币种、好友经验与生产经验最终消费者（B05）](../research/v15/v15-reward-consumer-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-reward-qualification-reconstruction.md` | [V15 死亡奖励名单、队伍扩展与提交门槛（B03）](../research/v15/v15-reward-qualification-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-reward-submit-reconstruction.md` | [V15 普通死亡金币、DKP、生产经验与积分提交（B04）](../research/v15/v15-reward-submit-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-runtime-research-summary.md` | [V15 参考研究：野外、副本与战斗入口](../research/v15/v15-runtime-research-summary.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-scene-spawn-event-reconstruction-20261009.md` | [V15 场景生成事件与 Zone 消费边界（B10）](../research/v15/v15-scene-spawn-event-reconstruction-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-spawn-definition-reconstruction.md` | [V15 生成点定义与实体寿命消费者（B03）](../research/v15/v15-spawn-definition-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-spawn-patrol-policy-reconstruction.md` | [V15普通出生位置与巡逻策略（B08）](../research/v15/v15-spawn-patrol-policy-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-spawn-population-reconstruction-b20-20261009.md` | [V15 生成数量、补刷排期与可实现生命周期边界（B20）](../research/v15/v15-spawn-population-reconstruction-b20-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-spell-range-code.md` | [V15 ZoneServer：施法距离与范围目标代码](../research/v15/v15-spell-range-code.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-target-relation-reconstruction.md` | [V15技能目标与敌我关系还原（B04）](../research/v15/v15-target-relation-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-update-event-scheduling-reconstruction.md` | [V15实体更新事件容器与实时调度还原（B05）](../research/v15/v15-update-event-scheduling-reconstruction.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-wild-monsters-reference.md` | [V15 参考包：野外生物、AI、巡逻与掉落](../research/v15/v15-wild-monsters-reference.md) | 完整归档，退出当前入口 |
| `docs/findings/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md` | [V15 Zone 出生位置、回程锚点与实体生命周期（B15）](../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md) | 完整归档，退出当前入口 |
| `docs/findings/weapon-box-opening-20261010.md` | [武器箱开启：自选、随机奖励与公共装备生成](../implementation/items/weapon-box-opening-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/weapon-class-reset-scroll-20261011.md` | [当前副武器重置券专用流程](../implementation/items/weapon-class-reset-scroll-20261011.md) | 完整归档，退出当前入口 |
| `docs/findings/weapon-expert-integration-20261013.md` | [武器专精资料、协议和业务接线（2026-10-13）](../implementation/combat/weapon-expert-integration-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/weapon-expert-opening-20261013.md` | [当前Impact武器专精开启条件（2026-10-13）](../implementation/combat/weapon-expert-opening-20261013.md) | 完整归档，退出当前入口 |
| `docs/findings/weapon-visual-binding-20261010.md` | [主武器外观绑定：初始化与穿脱只读取证](../implementation/items/weapon-visual-binding-20261010.md) | 完整归档，退出当前入口 |
| `docs/findings/whip-skill-integration-20261014.md` | [御神鞭技能接入（2026-10-14）](../implementation/combat/whip-skill-integration-20261014.md) | 完整归档，退出当前入口 |
| `docs/history/README.md` | [README.md](../README.md) | 保留历史内容，修复引用 |
| `docs/history/architecture/game-archive-deployment-plan-20261014.md` | [game-archive-deployment-plan-20261014.md](../architecture/game-archive-deployment-plan-20261014.md) | 保留历史内容，修复引用 |
| `docs/history/architecture/mmo-foundation-architecture-plan-20261014.md` | [mmo-foundation-architecture-plan-20261014.md](../architecture/mmo-foundation-architecture-plan-20261014.md) | 保留历史内容，修复引用 |
| `docs/history/architecture/postgresql-migration-plan-20261011.md` | [postgresql-migration-plan-20261011.md](../architecture/postgresql-migration-plan-20261011.md) | 保留历史内容，修复引用 |
| `docs/history/architecture/single-server-memory-assets-plan-20261012.md` | [single-server-memory-assets-plan-20261012.md](../architecture/single-server-memory-assets-plan-20261012.md) | 保留历史内容，修复引用 |
| `docs/history/records/document-index-timeline-through-20261014.md` | [document-index-timeline-through-20261014.md](document-index-timeline-through-20261014.md) | 保留历史内容，修复引用 |
| `docs/history/records/layout-policy-notes-through-20261014.md` | [layout-policy-notes-through-20261014.md](layout-policy-notes-through-20261014.md) | 保留历史内容，修复引用 |
| `docs/history/records/persistence-policy-evolution-20261014.md` | [persistence-policy-evolution-20261014.md](persistence-policy-evolution-20261014.md) | 保留历史内容，修复引用 |
| `docs/history/records/readme-timeline-through-20261014.md` | [readme-timeline-through-20261014.md](readme-timeline-through-20261014.md) | 保留历史内容，修复引用 |
| `docs/history/records/status-timeline-through-20261014.md` | [status-timeline-through-20261014.md](status-timeline-through-20261014.md) | 保留历史内容，修复引用 |
| `docs/project/async-gameplay-persistence-policy-20261013.md` | [async-gameplay-persistence-policy-20261013.md](../../project/async-gameplay-persistence-policy-20261013.md) | 移除“职责仍只是迁移目标”的过时断言，保留有效持久化契约，状态只引用统一入口。 |
| `docs/project/chat-routing-policy.md` | [聊天广播与跨服路由：本地设计](../../modules/chat.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/client-data-query-schema.md` | [client-data-query-schema.md](../../project/client-data-query-schema.md) | 保留SQL和结构参考，合并顶部逐批字段改名说明，剥离本机MCP安装/故障历史。 |
| `docs/project/client-reference-database.md` | [client-reference-database.md](../../project/client-reference-database.md) | 重写静态库与业务PG边界、实际目录、字段具名和发布规则；移除历史文件SHA和一次性备份指引。 |
| `docs/project/documentation-maintenance.md` | [documentation-maintenance.md](../../project/documentation-maintenance.md) | 把三层维护改为明确物理分层和正文合并/归档保真规则，禁止入口流水和只加提示。 |
| `docs/project/documentation-review-20261009.md` | [文档逐篇校正记录（2026-10-09）](project/documentation-review-20261009.md) | 完整归档，退出当前入口 |
| `docs/project/documentation-review-20261012.md` | [文档整理与数据库问题记录（2026-10-12）](project/documentation-review-20261012.md) | 完整归档，退出当前入口 |
| `docs/project/eidolon-module.md` | [源神模块第一版](../../modules/eidolon.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/equipment-strengthening.md` | [装备强化实现与运营配置](../../modules/strengthening.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/git-baseline-20261009.md` | [首个 Git 基线与远程仓库](project/git-baseline-20261009.md) | 完整归档，退出当前入口 |
| `docs/project/gm-console.md` | [浏览器 GM 工具框架](../../modules/gm.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/high-value-event-persistence-contract.md` | [high-value-event-persistence-contract.md](../../project/high-value-event-persistence-contract.md) | 移除“职责仍只是迁移目标”的过时断言，保留有效持久化契约，状态只引用统一入口。 |
| `docs/project/ida-mcp-endpoints.md` | [ida-mcp-endpoints.md](../../project/ida-mcp-endpoints.md) | 将地址/身份/故障规则与历史LAN连通测试、代理和uv故障分开。 |
| `docs/project/ida-mcp-timeouts.md` | [ida-mcp-timeouts.md](../../project/ida-mcp-timeouts.md) | 保留限时/日志参数与故障处理，移出单批验证流水和环境记录。 |
| `docs/project/layout-history-20261009.md` | [实现位置与目录说明归档（2026-10-09）](project/layout-history-20261009.md) | 完整归档，退出当前入口 |
| `docs/project/layout.md` | [layout.md](../../project/layout.md) | 建立清晰在用/历史目录树；保留实际五服务源码树，合并重复产物/配置规则。 |
| `docs/project/local-accounts.md` | [本地账号注册与密码登录](../../modules/accounts.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/local-launcher.md` | [本地登录器](../../modules/launcher.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/module-ownership.md` | [module-ownership.md](../../project/module-ownership.md) | 合并重复协作/验证段，保留业务及服务职责表，删除把聊天回执作为推进前置的历史。 |
| `docs/project/multi-service-deployment-plan-20261014.md` | [multi-service-deployment-plan-20261014.md](../../project/multi-service-deployment-plan-20261014.md) | 删除S0-S5重复流水及过时工程描述，重写为唯一五服务职责/共同完成/恢复/部署契约。 |
| `docs/project/quest-engine.md` | [数据驱动任务引擎](../../modules/quests.md) | 合并入唯一正文；原件存snapshot |
| `docs/project/readme-history-20261009.md` | [README 阶段记录归档（2026-10-09）](project/readme-history-20261009.md) | 完整归档，退出当前入口 |
| `docs/project/server-reconstruction-pause-checkpoint-20261009.md` | [2026-10-09 本轮停止点](project/server-reconstruction-pause-checkpoint-20261009.md) | 完整归档，退出当前入口 |
| `docs/project/server-reconstruction-progress.md` | [服务端业务逻辑分批还原进度](project/server-reconstruction-progress.md) | 完整归档，退出当前入口 |
| `docs/project/server-reference-policy.md` | [server-reference-policy.md](../../project/server-reference-policy.md) | 保留有效复用/交付条款，统一模块说明与阶段证据职责，不再用旧阶段否认当前五服务运行。 |
| `docs/project/server-reuse-contract.md` | [server-reuse-contract.md](../../project/server-reuse-contract.md) | 保留有效复用/交付条款，统一模块说明与阶段证据职责，不再用旧阶段否认当前五服务运行。 |
| `docs/project/shared-scene-combat-foundation.md` | [共享场景与战斗基础：第一阶段](project/shared-scene-combat-foundation.md) | 完整归档，退出当前入口 |
| `docs/project/status-history-20261009.md` | [状态流水归档（截至 2026-10-09）](project/status-history-20261009.md) | 完整归档，退出当前入口 |
| `docs/project/status.md` | [status.md](../../project/status.md) | 把阶段流水、重复指标和相反待办改为按模块一份当前源码/验证/部署/实机状态。 |
| `docs/project/workspace-cleanup-20261011.md` | [工作区产物清理（2026-10-11）](project/workspace-cleanup-20261011.md) | 完整归档，退出当前入口 |
| `docs/project/workspace-cleanup-20261014.md` | [工作区旧产物清理（2026-10-14）](project/workspace-cleanup-20261014.md) | 完整归档，退出当前入口 |
| `docs/protocols/actor-attribute-override.18.0.1.58.md` | [actor-attribute-override.18.0.1.58.md](../../protocols/actor-attribute-override.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/actor-movement-speed.18.0.1.58.md` | [actor-movement-speed.18.0.1.58.md](../../protocols/actor-movement-speed.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/adventure-road.18.0.1.58.md` | [adventure-road.18.0.1.58.md](../../protocols/adventure-road.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/biology-death-state.18.0.1.58.md` | [biology-death-state.18.0.1.58.md](../../protocols/biology-death-state.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/buffs.md` | [buffs.md](../../protocols/buffs.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/character-appearance.18.0.1.58.md` | [character-appearance.18.0.1.58.md](../../protocols/character-appearance.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/character-experience.18.0.1.58.md` | [character-experience.18.0.1.58.md](../../protocols/character-experience.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/chat-messages.18.0.1.58.md` | [chat-messages.18.0.1.58.md](../../protocols/chat-messages.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/class-resource-fury.md` | [class-resource-fury.md](../../protocols/class-resource-fury.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/costume-abilities.18.0.1.58.md` | [costume-abilities.18.0.1.58.md](../../protocols/costume-abilities.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/eidolon-requests.md` | [eidolon-requests.md](../../protocols/eidolon-requests.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/equipment-strengthening.md` | [equipment-strengthening.md](../../protocols/equipment-strengthening.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/gm-chat.18.0.1.58.md` | [gm-chat.18.0.1.58.md](../../protocols/gm-chat.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/gm-presentation.18.0.1.58.md` | [gm-presentation.18.0.1.58.md](../../protocols/gm-presentation.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/ground-treasure.18.0.1.58.md` | [ground-treasure.18.0.1.58.md](../../protocols/ground-treasure.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/hotbars.18.0.1.58.md` | [hotbars.18.0.1.58.md](../../protocols/hotbars.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/inventory.md` | [inventory.md](../../protocols/inventory.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/item-mall-transactions.md` | [item-mall-transactions.md](../../protocols/item-mall-transactions.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/item-mall.md` | [商城入口、空目录与待领取列表](../../protocols/item-mall-transactions.md) | 合并入唯一正文；原件存snapshot |
| `docs/protocols/item-use.md` | [item-use.md](../../protocols/item-use.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/jump-learned-abilities.md` | [初始跳跃技能登记](../../protocols/jumping.md) | 合并入唯一正文；原件存snapshot |
| `docs/protocols/jumping.md` | [jumping.md](../../protocols/jumping.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/login-characters.md` | [login-characters.md](../../protocols/login-characters.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/melee-attribute-result.18.0.1.58.md` | [melee-attribute-result.18.0.1.58.md](../../protocols/melee-attribute-result.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/monster-skill-preparation.18.0.1.58.md` | [monster-skill-preparation.18.0.1.58.md](../../protocols/monster-skill-preparation.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/monster-world-effects.18.0.1.58.md` | [monster-world-effects.18.0.1.58.md](../../protocols/monster-world-effects.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/mounts.18.0.1.58.md` | [mounts.18.0.1.58.md](../../protocols/mounts.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/movement.md` | [movement.md](../../protocols/movement.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/npc-interaction.18.0.1.58.md` | [npc-interaction.18.0.1.58.md](../../protocols/npc-interaction.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/ordinary-melee-presentation.18.0.1.58.md` | [ordinary-melee-presentation.18.0.1.58.md](../../protocols/ordinary-melee-presentation.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/ordinary-player-attack.18.0.1.58.md` | [ordinary-player-attack.18.0.1.58.md](../../protocols/ordinary-player-attack.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/ordinary-skill-results.md` | [ordinary-skill-results.md](../../protocols/ordinary-skill-results.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/player-actions.md` | [player-actions.md](../../protocols/player-actions.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/player-death-state.18.0.1.58.md` | [player-death-state.18.0.1.58.md](../../protocols/player-death-state.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/player-panel-attribute-rates.18.0.1.58.md` | [player-panel-attribute-rates.18.0.1.58.md](../../protocols/player-panel-attribute-rates.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/player-revive.18.0.1.58.md` | [player-revive.18.0.1.58.md](../../protocols/player-revive.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/player-skill-registration.18.0.1.58.md` | [player-skill-registration.18.0.1.58.md](../../protocols/player-skill-registration.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/player-stat-points.18.0.1.58.md` | [player-stat-points.18.0.1.58.md](../../protocols/player-stat-points.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/quests.18.0.1.58.md` | [quests.18.0.1.58.md](../../protocols/quests.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/rmi-catalog.md` | [rmi-catalog.md](../../protocols/rmi-catalog.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/scene-actor-presentation.18.0.1.58.md` | [scene-actor-presentation.18.0.1.58.md](../../protocols/scene-actor-presentation.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/scene-attack-relation-update.18.0.1.58.md` | [scene-attack-relation-update.18.0.1.58.md](../../protocols/scene-attack-relation-update.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/scene-entities.md` | [scene-entities.md](../../protocols/scene-entities.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/scene-initialization.md` | [scene-initialization.md](../../protocols/scene-initialization.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/scene-motion-cancel.18.0.1.58.md` | [scene-motion-cancel.18.0.1.58.md](../../protocols/scene-motion-cancel.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/scene-script-notifications.18.0.1.58.md` | [scene-script-notifications.18.0.1.58.md](../../protocols/scene-script-notifications.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/session-exit.18.0.1.58.md` | [session-exit.18.0.1.58.md](../../protocols/session-exit.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/target-selection.md` | [target-selection.md](../../protocols/target-selection.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/weapon-expert.18.0.1.58.md` | [weapon-expert.18.0.1.58.md](../../protocols/weapon-expert.18.0.1.58.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |
| `docs/protocols/world-zone.md` | [world-zone.md](../../protocols/world-zone.md) | 保留当前协议/字段/消费者证据，移除旧业务存储、源码路径与验证流水，改为五服务公共入口。 |

版本绑定业务对照原始JSON从`docs/findings/v15-impact-rmi-crosswalk.20261009.json`原样移至[历史V15目录](../research/v15/v15-impact-rmi-crosswalk.20261009.json)，SHA不变，候选配对不重算。

## 文档检查

- 当前正文、导航、索引、JSON及配置通过修改范围内的pre-commit检查；656份归档Markdown只执行产物、冲突、大文件与私钥检查，避免格式化改写原证据，原始对照JSON另通过格式检查且字节不变。`git diff --check`通过。
- 相对文件链接及锚点6740处通过；当前源码路径/类型入口存在性检查通过。每篇既有Markdown均有处置去向，分类索引覆盖全部归档原文。
- 648份本次归档/快照（647份Markdown及1份原始JSON）逐篇比对：除Markdown链接目的地、编码/换行及结尾换行外正文一致，链接标签保留；归档SHA与清单一致。已有历史原文继续保留。
- 两份RMI JSON递归语义比对通过，只变化精确搬迁的文档路径。21份C#与1份辅助Python的本次增量同样仅替换文档路径，完整原内容与已有在途改动均保留，未改业务逻辑。
- 初次pre-commit受全局缓存只读影响；改用已有workspace缓存和进程级work临时目录后检查通过，未修改全局环境或访问业务数据库。首次失败及后续输出均保留在`work/tmp/docs-restructure-20261016/`。

本次未运行工程编译、功能/联测/压力/恢复测试、IDA、数据迁移或服务启停；原有验证、部署与实机边界保持各自记录。
