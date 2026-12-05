# 模块最新状态

更新日期：2026-10-15。本页按业务职责维护源码支持范围、已记录验证与待测边界；详细实现、数字和部署流水读对应记录。原状态页的全部模块证据见[完整历史归档](../../../records/status-timeline-through-20261014.md)。

当前目标是[Gateway / Login / Game / Map / Archive五服务](multi-service-deployment-plan-20261014.md)，参考[AzerothCore架构研究](../../../research/azerothcore/azerothcore-architecture-study-20261014.md)。公共工程、五宿主、Gateway/Login/Game及Map核心场景和跨域共同协议已有源码；存储原语最终纯化、剩余业务接线和运行验收仍须继续。最新范围见S5记录，同进程旧保护不当作跨进程成功证明。[事件容量及首次发布](../../../deployments/five-service-event-capacity-deployment-20261015.md)和[前批集中测试](../../../validation/five-service-concentrated-tests-20261015.md)保留阶段证据，当前构建的运行、性能与剩余边界以下一段最新复验为准。

百人性能与恢复的最新证据为[基线 / 增量集中复验](../../../validation/five-service-baseline-delta-concentrated-retest-20261015.md)：原四窗口经验 p95 从前批 2.43～2.68 秒降至 0.79～0.94 秒，A 实际行锁下其余角色无需等其解锁。真实断线再入场、12288 来源、HP 最终保存及五服务正常停服重启通过对应断言。随后修复 NPC 资格链的重复全场快照，受影响的百人 800 次连续购买 / 跨图 / 真实归属释放 / 精确最终资产再次通过；首笔 p95 约 0.82～0.85 秒，四连购累计从约 4.32 秒降至 2.27～2.28 秒，公共提交往返仍有优化空间。前批[调度复验](../../../validation/five-service-scheduling-concentrated-retest-20261015.md)保留历史失败与旧构建对照，各批实际 DLL 分别记录，不能覆盖未测的持续 AOI、真实战斗混合长测或掉电恢复。

性能优先级按用户最新要求转为[战斗流畅与职责隔离](server-reference-policy.md#性能验收重点战斗流畅与职责隔离)。最新[百人战斗 / 移动与少量资产混合测试](../../../validation/five-service-mixed-combat-concentrated-test-20261015.md)完成三个主窗和100份最终资产 / 实际归属释放断言；A实际存档行锁未让其他角色等待整段保存。但混合负载仍扩大无关角色延迟，Map公共计算 / 分配压力尚未解决，不能宣布战斗流畅达标；两条取消原因的旧日志证据缺口独立保留。公共技能完整预约资格、真实参与者等待、恢复 / 退休发布与停服依赖环已收口并聚焦验证；失败批次、构建与实际运行边界分别见该记录。普通购买允许一定延迟，百人同时连购继续只作极端隔离场景。

业务与商城使用PostgreSQL，静态资料使用当前Impact只读SQLite规范库。普通玩法先接纳完整角色内存结果、异步保存固定批次；在线HP留内存，正常离线/停服保存。商城/充值等严格操作需确定持久化回执，Received/Queued不代表Committed。异常掉电允许近期普通结果损失，不能据此放宽顺序、归属、原子性或防重。

[2026-10-14 14:32验证批次](../../../validation/mmo-pipeline-test-deployment-20261014.md)记录24组最终通过、10人协议短测通过；百人短测的同图隔离窗口未确认，且压力执行早于最终生产修复。它不验收随后新增的Archive PG执行源码，不证明当前DLL的百人容量。该旧验证不能覆盖本轮五服务；本轮五服务的后续集中协议/资产测试单独见上述最新记录，不能沿用旧运行验收。

既有[Game / Map 基线与增量](../../../implementation/services/five-service-game-map-baseline-delta-20261015.md)继续复用：入场建立装备与永久属性投影，资产水位和投影版本分离，日常只传变化 facet；普通资产使用真实单 Game 参与者及一次 Map 来源关闭。其冷装载、来源计费、取消基线、JSON、旧连接和 NPC 重复快照的阶段证据保留；本轮公共战斗 / 发布 / 退休改动与实际构建以[最新混合测试记录](../../../validation/five-service-mixed-combat-concentrated-test-20261015.md)为准。属性阶段、原根顺序、防重和保存前缀保持公共入口；普通道具、复杂 Buff / 被动组合、商城严格事务及异常进程故障仍须按未覆盖范围集中验证。

百人混合测试构建已部署，测试角色已正常释放并清理；前期异常失败角色及其原归属证据保留。随后实机角色191出现[加载分发与异常会话退休故障](../../../implementation/services/five-service-real-client-loading-repair-20261015.md)，已修公共消息归属、故障 Session 退休和授权前明确拒绝回执，三个相关最小组通过并部署修复版。旧异常代次证据保留，从最后真实存档冷恢复且未清资产归属；修复版五服务认证健康Ready、未决为零、完整构建一致，实机重新入场待用户复测。临时性能诊断关闭，未重跑百人或全量回归，源码验证、故障恢复与实机验收分别记录。

## 基础边界与存储

**五服务S1工程与契约**：已拆纯服务值、Archive传输和客户端协议库；S1时原业务唯一编译于Compatibility，后续物理迁入范围见S4/S5。Archive/工具不再引用游戏exe；见[首批工程记录](../../../implementation/services/five-service-s1-engineering-foundation-20261014.md)。
S1必要生产编译和修改文件检查已记录，未部署；现有业务/PG耦合明确保留在迁移区。

**五宿主与公共生命周期**：四个独立薄宿主、Archive真实应用适配、统一严格配置/身份/日志/认证健康/排空与公共管理工具已接入，见[宿主基础](../../../implementation/services/five-service-host-lifecycle-foundation-20261014.md)。
S1b只做必要生产编译与修改文件检查，当时四宿主未迁业务；后续范围见S2/S4/S5。本轮集中测试已覆盖真实五进程端口、正常停服重启和Game/Map最终保存；其余故障类型仍待验证，不把宿主存在或源码迁入视为运行验收。

**Gateway/Login首批业务与目录**：[业务迁入记录](../../../implementation/services/five-service-gateway-login-business-migration-20261014.md)收口Gateway原生连接、Login认证/票据、Archive账号事务回执和唯一Game兼容内核。源码实际按Shared/Hosts/Services/Compatibility分层，见[结构树](layout.md)及[搬移校验](../../../implementation/services/five-service-source-layout-20261014.md)。
S2当时只做必要生产编译和修改文件检查，未测试/部署，World/Zone位于唯一过渡内核；当前Game和Map核心场景已按下项拆出，五进程认证/选角/入场链已在本轮集中测试运行，剩余原生业务及GM管理HTTP范围仍须逐项确认。单请求超时/容量拒绝不撤销已接纳执行、不主动中断无关角色共享链路；遗失记录维持Unknown。

**Game角色业务迁入**：[S4记录](../../../implementation/services/five-service-game-business-migration-20261014.md)将角色生命周期/状态出口迁至Impact.Game，公平角色调度独立为Impact.Game.Runtime；公共算法/Catalog/Store迁至Core，旧两Compatibility库已移除。Archive没有Game/Login应用依赖；所有现有Zone/GM/商城/奖励等生产角色调度来源已收口为冻结值入口。
S4必要生产编译及修改文件检查结果见记录，当时未测试/部署且场景留Game，当前分离范围由S5维护。删除角色缺少已有当前业务链，保留缺口。准确World/Zone代际、选择版本、退出失败归属保留和初始化异常统一退休已接源码；本轮已覆盖百人断线/重入及正常最终退休，剩余故障组合与玩法待集中测试。

**Map核心场景迁入**：[S5记录](../../../implementation/services/five-service-map-business-migration-20261014.md)接固定Game/Map共同决定、双方完成确认、真实场景预约与准确退休；现代Game不构造世界/Tick，Map持Tick/AI/战斗/AOI/地面物，Zone后续输入直接Map，Map独占Zone输出。异步保存前缀复用原Archive实际Committed，完成与归属不由超时推断；[路由及宿主](../../../implementation/services/five-service-map-gateway-routing-20261014.md)记录实际工程边界。初迁阶段仅编译/静态检查；后续已发布并完成真实MapRuntime满载及百人退休/跨图/断线/正常停服重启链，实机战斗/AOI与实时容量仍待验收，不据源码迁入宣称全部旧业务或性能通过。

**Game Zone、跨图与事件统一入口**：[业务接线](../../../implementation/services/five-service-game-zone-business-20261015.md)接商店、背包、快捷栏、换装、强化、道具、任务与聊天GM；[跨图与复杂图整合](../../../implementation/services/five-service-cross-map-event-integration-20261015.md)继续接统一退休/新票据再入场、固定目的地与到达确认、角色事件进度、自动事件生产及 Map 真实步骤。完整内存提案、来源 FIFO/hash/防重、真实预约和双方共同完成复用原算法；延时和接受事件根不冒称整图完成，在线HP不夹带入库。只做生产编译/修改文件检查，协议、故障、多人与实机待集中测试。后续[紧凑事件容量](../../../implementation/services/five-service-scene-event-capacity-20261015.md)接生产前credit、退休Completion预留和固定保存前缀确认；本轮已应用schema25及Archive显式升级并发布五服务，详见[运行记录](../../../deployments/five-service-event-capacity-deployment-20261015.md)。

**服务职责**：Gateway负责客户端连接及输出，Login负责账号认证，Game负责角色长期资产/顺序，Map负责场景实时状态，Archive统一业务PG读写、共池和事务；详见[五服务方案](multi-service-deployment-plan-20261014.md)。
待实施/验收：剩余原生业务与PG原语纯化、五宿主其它玩法/故障组合、跨Game/Map共同决定双方异常重启恢复及百人实时延迟优化；本轮正常停服重启不替代进程崩溃恢复。旧同进程/两宿主计划仅保留为历史。

**静态资料与字段**：服务端复用ClientDataCatalog / ClientResourceCatalog，按原client_id/client_key读取当前Impact来源；已确认字段须同步语义列、字典、导入和消费者，规则见[公共复用契约](server-reuse-contract.md)。
验证边界：资料缺失或语义未知返回定位诊断；未知字段不凭名称猜测，V15流程仅作有明确证据的候选业务参考。

**角色关系化存储**：[核心字段关系化](../../../implementation/character/character-core-relational-storage-20261012.md)将长期角色业务与派生/未知字段分开；PG迁移事实见[切换记录](../../../deployments/postgres-runtime-cutover-20261011.md)。
待集中测试：后续Archive冷加载、固定批次及退出保存的端到端一致性；旧迁库结果不等于最新分进程运行已切换。

**角色统一调度**：准确账号/角色/epoch、角色FIFO、有界逻辑分片、外部等待让出worker、接纳/持久回执分开；Zone、GM与成长等接线见[统一入口](../../../implementation/services/mmo-entry-scene-connection-20261014.md)。
已记录基础组验证；CPU短步骤不会被抢占，同角色有关操作仍保序。完整typed Prepare分段、超时/Unknown隔离恢复和峰值公平性待集中测试。

**场景共同提交**：一次性typed授权绑定真实lease/incarnation和实际依赖；完整角色计算后TryEnter短提交，接受前拒绝不改状态，接受后异常不可重放；见[共同提交](../../../implementation/services/mmo-scene-commit-foundation-20261014.md)。
已记录一次授权、资源/profile原子性与HP Rebase聚焦组通过；复杂工厂、Buff图和未来帧仍有门内计算，不能宣布所有CPU移出或跨Game/Map提交完成。

**Archive PG执行**：已有固定批次、冷加载、ID预留、归属、Resolve/Confirm及闭集业务执行源码；同ID/hash已提交回执先于版本判断，确认后裁剪，详见[执行记录](../../../implementation/services/archive-pg-execution-20261014.md)。
已随本批显式升级并启动Archive，认证健康与发布不等于功能验收。待集中测试：五服务实链、丢ACK/迟提交/重启/归属栅栏、控制预算、公平排队及退出排空；不将新增源码认定为最新运行容量验收。

**角色存储迁入**：Character/Inventory/Profile/Location/Hotbar/Currency冷读、任务内存算法、固定Buff/事件与最终HP已接typed边界；见[角色存储边界](../../../implementation/services/archive-character-storage-boundary-20261014.md)。
待集中测试：冷初始化/重连、实际资产基线安装后Confirm、失败不回本地PG。全部奖励SQL兼容分支、离线HP和工具入口仍须按该记录逐项核对，不宣称全库入口穷尽完成。

**IPC与连接流水**：已有单reader/writer、有界帧FIFO、可靠输出完成前缀、认证/分块、公平输出及控制准入；Archive不在socket读循环等SQL，见[IPC记录](../../../implementation/services/mmo-archive-ipc-client-20261014.md)。
旧基础运输组有记录；最新认证、32MiB分块/慢接收、数据满时控制通行及停服顺序待集中测试。出队/queued不等于实际送达，运输失败不重授业务。

## 场景、战斗与技能

**场景生成与移动**：现有场景初始化、生物实例、出生/位置和移动消息入口，使用当前资料与服务器目标资格；证据见[实体协议](../protocols/scene-entities.md)、[移动协议](../protocols/movement.md)。
待集中与实机：多人AOI/后来进入视野、切图换代、碰撞/速度资格及动态状态；旧敌对光标确认只覆盖原实例，不能推断所有怪物/玩家关系已验收。

**Tick、AI与共享资源隔离**：已有按场景推进及角色保存公平性改造，已知慢回调和共享容量审计见[多人代码审查](../../../validation/mmo-code-review-20261013.md)及[入口接线](../../../implementation/services/mmo-entry-scene-connection-20261014.md)。
待集中测试：无关A/B场景与角色的CPU、PG、排队隔离；保留必要短状态保护，不能由移出I/O推断完全没有共享容量竞争。

**在线HP与复活**：伤害/治疗/换装/成长/药剂统一内存HP；正常退出在资产水位后保存准确退休incarnation，附近复活复用场景与资产共同接纳；见[在线HP](../../../implementation/services/online-hp-memory-only-20261013.md)及[Archive角色边界](../../../implementation/services/archive-character-storage-boundary-20261014.md)。
已有集中HP/附近复活及退出终态记录；最新Archive最终保存、重连旧finalizer、Buff End致死不复活和异常关闭待集中测试。其他复活模式未据附近复活认定完成。

**属性与伤害算法**：装备、被动和Buff按同类宏进入贡献计划、不可变攻防帧与公共伤害请求，保留各自阶段；见[属性生产者](../../../implementation/combat/unified-attribute-producers-20261011.md)、[增减伤收口](../../../implementation/combat/unified-damage-modifier-completion-20261011.md)。
该入口已有当批定向验证；目标动态防御、周期/技能修补见[战斗优先修复](../../../implementation/combat/combat-priority-fixes-20261013.md)。PVP、未映射参数及所有职业组合仍未整体验收。

**Buff生命周期与显示**：已有触发/周期/到期/移除、来源贡献撤销、持久投影和原生显示出口；怪物Debuff缓存后续修复见[显示缓存记录](../../../implementation/combat/debuff-native-cache-refresh-20261013.md)。
待实机：完整客户端重启后的多来源刷新/撤销/切图；[AzerothCore生命周期建议](../../../research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md)中的策略值、移除原因等仍是未实施建议，不直接套用WoW语义。

**技能字段**：当前C_Spell记录为60列confirmed、1列source_key、26列unverified；原54/69语义消费者及同批迁移见[最新字段证据](../../../implementation/combat/skill-fields-remaining27-20261014.md)。
记录包含资料工具/生产编译、物理列与字典检查；新C#夹具及文本宏/活动消息/视觉参数边界待集中测试。字段确认数不是技能可用率。

**职业宏与公共能力**：已映射宏按属性、伤害、护盾、周期、召唤/威胁等公共能力执行，未知宏/参数保留诊断；最新链见[多段攻击](../../../implementation/combat/profession-multistroke-public-chain-20261013.md)、[星天球跟进](../../../implementation/combat/starball-2121-party-followup-20261013.md)。[命运选定施法断线修复及发布](../../../implementation/combat/starball-cast-disconnect-20261016.md)已统一空施法间隔读取、补selector34准备准入和资格错误拒绝边界；最小资料复现、相关宿主编译与四文件检查通过。旧Map停服失败后经用户授权异常终止并保留现场，完整五服务构建已发布，认证健康Ready、准入恢复、依赖哈希与端口核对通过；实际第三格准备、取消及连续施法的连接表现待实机复测，其余组合待集中测试。
不在状态页沿用旧根入口覆盖率推算全技能支持；逐职业施法、资源、目标、主副手、队伍/PVP及原生表现待集中与实机验证。

**连续技能与御神鞭**：御神鞭保持/追击、同批恢复和关联附加攻击已有公共接线；见[御神鞭整合](../../../implementation/combat/whip-skill-integration-20261014.md)。[连续技能对照](../../../implementation/combat/continuous-skill-comparison-20261014.md)仍是限定样本研究。
待集中与实机：御神鞭血能生产、原生动作/旗标与时序；太刀我流停顿未因对照研究修复，各类连续技能没有已确认的统一循环宏或完整验收。

## 角色成长、库存与任务

**等级、六轴与经验**：已有角色成长、经验审计、长期Profile与统一属性出口；GM成长和角色属性重建接共同memoryPlan，见[Archive执行补漏](../../../implementation/services/archive-pg-execution-20261014.md)及[经验协议](../protocols/character-experience.18.0.1.58.md)。
待集中测试：跨级/终点、并发伤害与属性重建、Buff End后的最新0HP保留；面板显示不能仅由长期缓存或构建通过推定正确。

**冒险之路与武器专精**：中央/手动被动贡献、专精分支/经验/加点/切换已有Catalog与公共属性入口；见[中央属性](../../../implementation/character/adventure-road-central-attributes-20261011.md)、[专精接线](../../../implementation/combat/weapon-expert-integration-20261013.md)。
最新纯PlanState/PlanMemory及冷工具角色调度见[角色边界](../../../implementation/services/archive-character-storage-boundary-20261014.md)；重置/职业切换、来源撤销、技能出口及客户端页面待集中与实机。

**库存与快捷栏**：已有公共入包/扣物、实例地址、移动交换/拆堆/丢弃/整理与快捷栏联动，在线普通操作走同角色完整提案；见[普通模块内存化](../../../implementation/services/ordinary-module-memory-20261013.md)、[快捷栏协议](../protocols/hotbars.18.0.1.58.md)。
待集中测试：最新Archive冷快照/保存、容量失败无部分修改、实例ID预留与旧批次确认；成功发送失败不得重新入包。

**装备、套装与时装**：换装/耐久/永久属性复用统一贡献与异步批次；套装攻击事件和幻象冲突/冷却使用公共Buff/事件入口，见[套装补接](../../../implementation/items/equipment-set-attack-trigger-completion-20261013.md)、[幻象后续](../../../implementation/items/equipment-illusion-trigger-20261013.md)。穿戴失败已补公共等级/职业/武器家族/体型原因及ACK/状态后文字提示，见[职业限制与拒绝反馈](../../../implementation/items/costume-equip-rejection-feedback-20261015.md)；本批增量编译及6文件检查通过，未部署，提示实机待验。
源码资格尚有队伍选择、常驻宏等缺口；字段的V15候选与当前Impact确认分开。真实换装/损坏/撤销、同帧多击、时装来源和视觉均按各记录待验，资格统计不是玩法通过率。

**强化**：同一角色提案固定扣物/金币、强化结果、永久属性及审计，后台重试不重新随机；见[强化内存准入](../../../implementation/items/strengthening-memory-admission-20261013.md)。
待集中测试：当前配置版本、失败/满包/提交未知、连续请求及同实例防重；不将既有编译或其他资产组通过扩展成全部强化规则验收。

**普通道具与开箱**：药剂恢复、货币、固定/随机/选择箱、自身Buff、任务工具等已接共同内存处理和异步保存，见[道具异步入口](../../../implementation/items/ordinary-item-memory-async-20261013.md)、[特殊道具](../../../implementation/items/item-special-memory-async-20261013.md)。
待集中测试：固定随机结果重试、完整资格/容量失败、CD与目标incarnation、同批任务更新；未接业务不能通过单物品白名单放行，独立合法点击不按相同参数误判重复。

**任务、场景事件与采集目标**：已映射接取/刷新/交付、奖励、道具交接、NPC计数、任务Buff/传送合并角色提案；见[任务内存化](../../../implementation/quests/quest-memory-async-persistence-20261013.md)及[角色边界](../../../implementation/services/archive-character-storage-boundary-20261014.md)。
任务卡关闭顺序见[原修复记录](../../../validation/quest-card-native-close-regression-20261013.md)，[奖励领取者](../../../implementation/quests/quest-reward-owner-binding-20261015.md)统一绑定原型角色。[入图初始化](../../../implementation/quests/quest-reentry-initialization-20261015.md)及[追踪增量边界](../../../implementation/quests/quest-tracker-live-refresh-20261015.md)保留历史→MigrationDone→界面通知，日常不覆盖十槽；[追踪偏好](../../../implementation/quests/quest-tracking-preferences-and-quick-items-20261016.md)接通Game／Archive保存与重登恢复，真实PG重载两组通过。最新[目标工具准备链](../../../implementation/quests/quest-target-tool-preparation-20261016.md)补共用纯准备技能壳、动作／读条、到期结算及原实例／目标身份检查，15个合格同类定义最小规划验证通过，必要编译及14文件reuse完成；计时候选保留。各批运行结果见模块记录；动作观感／真实读条、Map中断与竞争、追踪重登／跨图、连续交付及完整脚本族待实机／集中测试。

**死亡奖励与地面掉落**：普通经验/掉落/任务计数共同内存接纳，奖励等待不占实时场景执行；Archive固定删除回执确定后才确认地面投影，见[普通模块](../../../implementation/services/ordinary-module-memory-20261013.md)与[角色边界](../../../implementation/services/archive-character-storage-boundary-20261014.md)。
待集中测试：批量击杀、自然来源防重、拾取归属/满包/过期、切图重连和Ground失败恢复；存储兼容分支与UI通知不能由基础入包组推定全部接通。

## 商店、运营与未闭合玩法

**普通商店**：已有当前资料目录/资格与公共库存、货币算法；连续购买先角色内存接纳、后台保存固定结果，见[普通商店资产入口](../../../implementation/services/character-assets-memory-shop-20261012.md)。
旧百角色购买与持续购买组有记录；最新Archive慢库/断连、满包/币不足、商店上下文换代及百人公平性待集中测试，不以队列容量推算实测性能。

**货币与账号共享资产**：角色币种与物品兑换使用公共货币/入包入口，目录与编号证据见[特殊货币](../../../implementation/items/special-currency-storage-20261010.md)。
角色普通变更异步，账号/跨角色严格操作保留归属和参与者事务；未知生产者、共享额度及余额完整协议仍按各模块缺口处理，不把显示字段视为业务已实现。

**商城与充值订单**：购买/限购/扣款/订单及固定原型领取已有typed Archive路径；目录与账号额度分开，见[Archive商城执行](../../../implementation/services/archive-pg-execution-20261014.md)。购买后S362→S19611刷新见[额度后续](../../../implementation/items/item-mall-quota-refresh-20261013.md)。
待集中与实机：最新两进程购买/Claim、共享额度/周期切换、重复订单/丢ACK、分类/收藏页数量与按钮；其他支付币种及活动流程不由AKP路径推定完成。

**冒险百科**：静态目录和初始化显示开关已有修复记录；神域点数/材料兑换接公共资格与入包，见[显示资料](../../../implementation/character/adventure-encyclopedia-data-20261011.md)、[兑换接线](../../../implementation/character/adventure-encyclopedia-exchange-20261012.md)。
兑换记录仍留余额/材料/容量回滚、严格屏障和客户端窗口待测点；不把显示出现解释为全部兑换及动态属性已验收。

**GM与管理**：聊天GM、god/HP/成长与公共状态出口已有实现；装备发放在Game固定品质结果、Archive校验并原子入包，管理账号/配置/商城走typed闭集，见[GM命令](../../../implementation/tools/gm-gameplay-commands-20261011.md)、[Archive执行](../../../implementation/services/archive-pg-execution-20261014.md)、[管理IPC](../../../implementation/services/mmo-archive-ipc-client-20261014.md)。
待集中测试：角色准确定位、在线基线安装、同RequestId防重、Unknown加密journal及确认阶段、管理缓存版本；当前运行菜单/命令可用性须按实际部署查证。

**登录器、认证与角色会话**：[启动器界面与直接登录](../../../implementation/tools/launcher-direct-login-ui-20261015.md)已补源码并编译，注册/登录直接请求现有账号入口，不再启停服务；界面渲染已检查，交互及真实登录待集中测试/实机。已有角色创建/选择、Zone入场、初始化和退出回选人链，协议见[登录角色](../protocols/login-characters.md)，启动故障见[登录器准备脚本记录](../../../implementation/tools/launcher-hp-schema-startup-failure-20261013.md)。
旧登录/切换组与用户反馈只覆盖各批次；新ColdInitializer/资产Prepare、连接输出前缀与最终保存、五服务Gateway/Login拆分待集中与实机，历史PID不作为当前运行证据。

**源神**：账号拥有、扣钥匙、编队、召唤占用/续期、洗炼两阶段等内部原型与prepared Archive路径已有记录；见[原型边界](eidolon-module.md)、[当前Archive迁入](../../../implementation/services/archive-pg-execution-20261014.md)。
客户端成功入口、召唤实体/跟随/切图尚未闭合；未确认守护能力池继续关闭。Archive不重新随机，源码迁入不等于源神玩法开放或实机通过。

**生活技能**：[生活技能盘点](../../../implementation/character/life-skills-rmi-static-survey-20261013.md)已核部分当前RMI身份和生产/收藏资料来源；任务采集沿现有场景/任务公共链。
钓鱼、烹饪、考古未实现业务；完整codec、状态机、材料/奖励校验与小游戏防伪待研究，任务采集成功不能替代生活技能验收。

**坐骑与共乘**：当前普通坐骑可复用穿戴入口，骑乘协议/资料和V15状态机有研究；见[坐骑边界](../../../implementation/scene/mount-system-research-20261013.md)。
上下骑、状态/模型广播、速度/战斗解除、共乘及刻印/洗炼未按研究完成实现；装备槽支持不等于骑乘功能，当前Impact映射和实机待闭合。

## 后续验证与历史查证

- 集中测试优先：角色/场景准确依赖与一次接纳；Archive同根Unknown/Resolve/Confirm；多角色慢库/池满/磁盘慢隔离；正常退出最终HP及存档排空；重复自然来源不重授。
- 五服务另行实施并验证：Gateway/Login边界、Game/Map共同提案与因果、服务断连恢复、完整压力和真实客户端。不能将当前同进程聚焦测试直接迁为跨进程证明。
- 普通开发只做必要编译与修改文件检查，已有效的验证记录按范围复用；待测未执行就保留待测。部署流程与集中测试约定见[服务端参考策略](server-reference-policy.md)。
- 旧模块地址、样本、统计、失败、测试与部署完整留在[状态流水归档](../../../records/status-timeline-through-20261014.md)；需要某批运行身份时查原报告，本页不维护当前PID或重复流水。
