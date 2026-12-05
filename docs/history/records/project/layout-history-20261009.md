# 实现位置与目录说明归档（2026-10-09）

2026-10-09 文档整理前的入口内容归档。正文保留各阶段原有表述，
其中的“当前”、PID、哈希、数量、暂停状态及检查结果均属于原记录上下文。
查阅现有支持范围请从[当前状态](../../snapshots/20261016/project/status.md)进入；目录规则以[目录规划](../../snapshots/20261016/project/layout.md)为准。
本归档用于追溯，不继续追加新状态。

`Domain/ScenePatrolController.cs`实现mode0..6候选选点/计时/终点，
`LocalScenePatrol.cs`保存源槽及mode1逆程扩展；`SharedSceneSnapshot.PatrolStates`提供
绑定incarnation的状态及64条待映射事件。mode4无敌与外部移动效果分别持有，统一战斗资格消费并集；
`SceneAuditReport`输出初末状态。当前支持及独立缺口见[全模式巡逻接入](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)。

`Protocol/HotbarPackets.cs`编码当前快捷栏修改与初始化，`Persistence/HotbarStore.cs`在业务schema11
以8字节BLOB逐格保存角色UI引用；`ZoneSession`绑定当前认证角色保存和恢复。
锁定开关仍是客户端本地配置，见[快捷栏协议](../../snapshots/20261016/protocols/hotbars.18.0.1.58.md)。

## 可提交内容

| 路径 | 用途 |
| --- | --- |
| `docs/project/` | 范围、目录规则、计划和项目决策 |
| `docs/findings/` | 可复核的分析结论，按主题组织 |
| `docs/protocols/` | 消息格式、状态机、字段证据 |
| `src/server/` | C# / .NET 兼容服务端实现，含 SQLite 结构与迁移代码 |
| `src/launcher/` | WinForms 本地登录器与原生 SDK 登录回调桥接库 |
| `src/tools/` | 可复用工具，不依赖某个 IDA 会话；Python 仅作样本分析辅助 |
| `scripts/ida/` | IDA 插件和自动化脚本 |
| `scripts/dev/` | 环境初始化、检查等维护脚本 |
| `tests/` | 代码测试和小型合成测试数据 |
| `config/` | 配置模板，如 `server.example.toml` |

根目录只保存入口文档、项目约定和工具配置，不存放分析中间文件。空目录通过 `.gitkeep` 保留。现有服务端工程使用 C# / .NET 8 与 Microsoft.Data.Sqlite / SQLite，客户端资料库与业务库分开。

`src/tools/Impact.Gm/` 是 .NET 8 浏览器 GM 工具框架；`wwwroot/` 保存静态页面、样式和模块交互，
`Services/` 保存 GM 业务接口、请求模型及明确返回待接入的占位实现。
由独立的 loopback HTTP 主机在 `127.0.0.1:6580` 提供页面，不依赖游戏服启动。
`scripts/dev/local_gm.ps1` 管理本任务启动的进程；入口为 `gm:build/run/start/stop/status`。
构建产物放 `work/build/Impact.Gm/`，进程状态放 `work/runtime/gm.local.json`，
日志放 `work/logs/<日期>/`。道具管理已通过服务端 `ClientItemBrowseCatalog`
只读查询当前客户端资料库，详情复用 `ClientResourceCatalog` 和字段字典；
不修改资料库。账号/角色由服务端 `GmManagementStore` 只读查询现有业务库，
账号注册与密码重置复用 `LocalAccountStore`；道具发送仍为占位。边界见 [GM 工具框架](../../snapshots/20261016/project/gm-console.md)。

时装沿用 `Domain/ItemDefinition.cs` 的装备组/格位与条件属性、
`Persistence/ClientData/ClientItemCatalog.cs` 的规范资料库读取和
`Persistence/InventoryStore.cs` 的原子穿脱/交换。新增容器声明不重发初始物品；
`Hosting/ZoneSession.cs` 解析自动穿戴格与自动卸下的背包组/格哨兵，
`Protocol/InventoryPackets.cs` 继续编码确认及权威格位。证据见[时装穿脱](../../implementation/items/costume-equipment.md)。

场景交互类型与已核实的可攻击状态策略位于 `Domain/LocalSceneInteraction.cs`，
由 `Hosting/ZoneSceneRuntime.cs` 随出生消息下发；协议字段位序位于 `Protocol/SceneEntityPackets.cs`。
`Domain/NpcInteraction.cs`保存连接会话菜单和目标校验；
`ClientNpcInteractionCatalog.cs`通过同一只读资料库解析简单无条件Talk/Service。
`Protocol/NpcInteractionPackets.cs`编码当前原生对话和商店开窗；
`ZoneSession`处理索引选择与单次消费、AOI/范围/有效租约重验；普通商店购买通过
`NpcShopPurchaseStore`原子扣金币/入包，`SharedSceneNpcShopAccess`在同一gate重验会话与NPC身份，
成功发送库存、金币及S49136完成刷新；其他购买家族见B23缺口。
`Domain/ItemDurability.cs`记录当前耐久实例的current/maximum约束；`InventoryStore`在入场及
显式补正事务中只修复旧的无效field58，并保留磨损、品质、词条及其他业务状态。
创建、主武/强化资格和原生编码共用该语义，见[B27耐久崩溃](../../research/impact/client-entry-durability-crash-b27-20261009.md)。
业务与协议边界见[NPC交互](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)。
共享实例由`Domain/SharedSceneInstance.cs`管理实体、单调时钟、租约及生命提交，
`Domain/SceneActivityPolicy.cs`和`SharedSceneActivities.cs`保存本地运营活动的每实例出生/移除控制；
`ClientSceneActivityCatalog`核对规范场景source与原placement/biology引用，运行状态放
`work/runtime/scene-activities.local.json`，模板为`config/scene-activities.example.json`。
状态/UTC时窗每2秒热读，默认关闭；原initial0/eligibility仍独立校验，成员变更需重启。
具体运营来源、候选范围和实机边界见[活动出生开关](../../implementation/scene/scene-activity-operation-gates-b26-20261009.md)。
`LocalSceneState.cs`只管理独立连接视野；`Hosting/ZoneSceneDefinition.cs`一次编译当前地图，
`LocalServer`持有同一实例，`ZoneSession`持久化成功后提交共享HP；
`ZoneSceneRuntime`集中发布当前own-player HP，药水路径不再从`ZoneSession`第二次发送同一增量。
当前技能请求解析位于`Protocol/CombatRequests.cs`；B23的狂斩51501已接通真实资格下的
起手、冷却、首次hit资源、HP/结果与怒气效果。尚未映射家族仍按真实资格失败处理；
最新范围见[四条请求链B23](../../implementation/combat/four-request-chain-b23-20261009.md)，
[共享场景与战斗基础](shared-scene-combat-foundation.md)保留早期阶段记录。
B28的`ScenePlayerTargetSkillAreaPolicy`提供显式范围/目标资料资格，共用动作调度读取当前hit-like节点；
`TargetedSkillFailurePackets`以S40994失败分支刷新原生技能界面。
`BiologyDeathPackets`以S63709死亡mask1驱动原生动作，连接视野保留已有尸体的原清理窗口。
实现、验证和鼠标未决边界见[战斗实机修正B28](../../implementation/combat/combat-live-fixes-b28-20261009.md)。
`SceneBiologyPlayerCombatProfile.BodyRadius`和`LocalScenePlacement.BodyRadius`独立提供玩家攻击与
范围伤害的当前模型半径，不依赖巡逻/AI是否已接入；布置140实机拒绝原因见
[垂耳羚羊受伤资格B29](../../implementation/scene/antelope-combat-qualification-b29-20261009.md)。
`ClientSceneCatalog`从规范库原生物列21提供typed`TemplateMaxHp`及异常来源；
`LocalScenePlacement.InitialMaxHp`只参与共享实体首次初始化，不在视野重入时重置HP。
缺值/异常的本地HP1回退计数由共享场景和runtime暴露，证据见[生物战斗资料](../../implementation/scene/biology-combat-data.md)。
`ClientAiMovementCatalog`复用hash-checked`ClientResourceCatalog`，按生物原列28的原AI引用
读取当前C_Ai原列4/7候选walk/run，保留来源和缺口。`ScenePatrolController`由共享实例逐actor持有，
保存源槽、目标、速度、段时间和等待；`LocalSceneState`携带共享运动修订，
runtime只在新目标/变速时下发原生消息。启动、休息与直线路径的候选边界见
[巡逻业务接入](../../implementation/scene/scene-patrol-business-adaptation-20261009.md)。
`ClientAiMovementCatalog`追加当前类型化Runtime前十列，`ClientSceneCatalog`追加原类别、ulong flags、范围与模型尺寸。
`ClientModelBoundsCatalog`只读查询原BoundInfo键、保留列3..9与列8候选半径，m/n与r分离。
`SceneOrdinaryAiProfileFactory`按完整布置资格构造type5普通候选；`SceneOrdinaryAiController`持有Hunt/Return状态，
共享实例维护实际伤害形成的本地threat与有效目标租约，返程保留巡逻源槽。
`SceneEntityPackets.Stop`编码当前mode101，runtime在休息/等待/死亡取消旧移动；
尺寸、候选参数与普通攻击的边界见[普通AI接入](../../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md)。
共享实例在Return完成后按候选SkipReturnRecovery决定是否恢复当前MaxHp，复用当前HP实际增量；
BloodArmor、动态MaxHp、效果与冷却清理尚未接入，见[返程HP](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md)。
`CandidateBiologyCombatDefinition`保留当前原列14/17/18/19/20/22/25/26的八项typed原值、各WasEmpty及完整来源，
新增`WaveRaw/WaveWasEmpty`来自当前原14→DWORD+248；53处普通type5布置的22定义均精确空串，读取为0。
业务Wave/Attack/Defence/Critical/Recover/CriticalDamage/Hit与间隔单位标明V15候选；当前原24 DWORD保持未知。
当前读取布局、严格异常隔离见[战斗属性输入](../../implementation/combat/ordinary-combat-attributes-20261009.md)；
最终玩家Defence/Dodge仍未闭合，TipForCompareWnd与高级加成/穿透不能代替它们，见[玩家属性边界](../../implementation/character/player-combat-attributes-b14-20261009.md)。
`ClientResourceCatalog.GetSection`复用同一hash-checked只读接口；`ClientMotionCatalog`解析当前Motion.ini分节及BiologyList.ini，
按已选定picture保留模型来源与默认动作timeline。KFM文件基名→Motion model key是资料关联候选。
`Domain/CandidateOrdinaryAttackTiming.cs`独立计算候选攻速与不可变切片；53处当前type5等级≤100的定向范围
不代替未知高等级分母，也不直接开启自动扣血。53模型/47基础timeline/44可切片及3无hit、6缺timeline
见[模型动作资料](../../implementation/scene/model-motion-catalog-20261009.md)和[B13接入](../../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md)。
`Domain/CandidateOrdinaryMeleeDamage.cs`是独立普通怪→玩家命中、暴击与物理伤害候选计算器，
只接受显式最终属性和已知普通无效果资格，非零Wave及未知玩家属性拒绝；见[计算器边界](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md)。
`Domain/SharedSceneOrdinaryAttack.cs`扩展同一共享实例的攻击计划，绑定incarnation、目标lease和有序切片，
按实际deadline逐次提交并取消失效计划；`Persistence/CharacterCombatStore.cs`在SQLite事务内写当前权威HP。
提交成功后共享`CommitHealth`生成实际增量和一次死亡事件，transport继续由runtime负责。
接口和持久化边界见[B14共享攻击接入](../../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md)。
B13归档时64组服务端回归和统一check通过，历史日志位于`work/logs/20261009/ordinary-attack-inputs-b13-check-stable.log`；
新scene-audit-v2与独立运行副本验证清单位于
`work/exports/18.0.1.58_21b311448cd9/model-combat-resources-b13-20261009/`，最终以`batch-final-validation.json`为准。
B14最终统一重检退出0，66组注册服务端回归全部通过，含canonical与药水TCP；日志为
`work/logs/20261009/scene-ordinary-attack-b14-check-recheck.log`。
本批`scene-audit-v1.json`退出0，391/68/338静态/42AI/63多数量/574容量及53模型/47基础timeline/44切片保持，
53处/22定义的八项输入全部可读，WaveRaw=0且WasEmpty=true。
旧PID41876核准确DLL、0个Established连接且无game后已刷新独立PID11896；ready、6545–6548监听、stderr空及运行/构建DLL一致已核。
规范DB、comparison-v6及105项注解保持不变；本批审计、运行SHA与完整清单位于
`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-commit-b14-20261009/batch-final-validation.json`。
`SkillTargetingDefinition`保留当前原列33归一化模式、40基础最大距离及未命名41；
invalid输入逐列诊断而不删除学习定义，当前消费者边界见[目标距离](../../implementation/combat/ordinary-skill-target-distance-20261009.md)。
`SceneAuditReport`同时输出source生成定义、多数量布置数和候选容量，明确当前一布置一实体的限制。
本地测试落点与原BORN候选区域分别审计；158/159生成前抑制、411/412与432/433后续互换未执行，
具体原键、事件宏与跨Mission消费者边界见[生成资格复核](../../implementation/scene/generator-eligibility-b13-20261009.md)。
当前事件AST的分节加载器、宏opcode与参数布局及born_area精确入口另见
[B14事件消费边界](../../implementation/quests/scene-event-consumers-b14-20261009.md)；该研究没有新增运行资料来源或事件执行器，
参数枚举/作用域/生效时机和真实出生选择尚缺，不据此变更411/432生成阶段。
`Domain/SharedSceneBiologyLifecycle.cs`扩展同一实例gate内的死亡journal与分阶段注销，
profile独立于巡逻/AI，普通type5采用500ms、Boss类别4/11采用首次实际执行后30秒的V15候选政策。
`SharedSceneSnapshot.RetiredBiology`保留有限实例的不可变终态，runtime供已有HP/位置基线的连接补HP→Stop→Remove，
不参与新的AOI出生；actorId不回收、无生成器补刷或持久化通知交接。
接口与候选边界见[B15死亡清理](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md)，
资料读取边界见[B15 SceneData消费者](../../implementation/quests/scene-event-consumers-b15-20261009.md)与
[V15出生锚点/生命周期](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)。
B15实际EquipmentWnd控件与标签已闭合PData DWORD+36/+40的防御/闪躲缓存语义；
该批不改属性源码，typed目标快照后由B16接入；最终属性业务仍待接入，客户端点数/属性预览不移植为服务端公式，
见[当前玩家属性缓存](../../implementation/character/player-combat-attributes-b15-20261009.md)。
B15统一check退出0，67组注册回归通过；日志`work/logs/20261009/scene-death-cleanup-b15-check-first.log`。
新生产审计保持391/68/338静态/42AI，并登记53处清理资格、2处Boss候选；14条正寿命仍未放行。
运行副本PID20804核对ready、6545–6548、stderr空、0连接且无game；运行/构建DLL同为
`aee08a9793881c03e111b31746454128684e4cdc5537c5ea6faae599b97f18bd`，规范DB保持。
最终B15审计、运行及清单位于`work/exports/18.0.1.58_21b311448cd9/scene-death-cleanup-b15-20261009/`，
以`batch-final-validation.json`为准；B14段保留历史，活动参数/执行、出生选择和普通攻击自动调度尚未接入。
`Domain/PlayerCombatCacheSnapshot.cs`在B16复制现有class4/level1有来源的Defence/Dodge缓存，保留原unsigned位及signed非负解释。
实际`ZoneSession`注册注入cache，恢复receipt带`CommittedProfile`由同一实例gate原子更新Level/cache/revision；
`SharedSceneOrdinaryAttack`捕获target revision，变化取消未结算plan，HP-only及同值副本不取消。
`ItemUseStore.Advance`先构造完整receipt后commit；`CharacterCombatStore`提交前拒绝level0，避免profile-bearing receipt晚失败。
`Domain/CandidateBiologyAttributeCalculator.cs`只接受显式普通低等级空战斗效果候选，
`SceneAuditReport`输出六项Final并用FinalRecover计算间隔，不赋予live actor空效果或攻击资格。
`Protocol/MeleeAttributeResultPackets.cs`独立编码当前S45144，key0已改变native HP；未来必须协调HP基线避免重复S53742。
8个选中当前KFM的内部NIF→Motion静态关联在B16确认，B17已补规范库/接口，未归档模型的同stem关联保持候选。
完整边界见[B16接入](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md)及[结果协议](../../snapshots/20261016/protocols/melee-attribute-result.18.0.1.58.md)。
B16最终统一check退出0、70组注册回归通过；历史PID21996已核ready、6545–6548、stderr空且0连接；
运行/构建DLL同为`d7de5bd6a4de4decec4699dc16764d097590ca5548dfcd334ba36226f292537f`，规范库保持，comparison-v7注解106项。
最终清单在`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-cache-b16-20261009/`；B15段为历史。
`Persistence/ClientData/ClientKfmResources.cs`解析当前已确认KFM前缀并原子补库，保留full payload/provenance；
三个模型扩展表和字段字典位于同一核心schema5 canonical DB，不另建运行JSON来源。
`ClientResourceCatalog.GetModelResources/GetModelResource`只读并hash校验；`ClientMotionCatalog`采用实际NIF key，
`BiologyMotionDefinition.StaticModelLinkConfirmed`只证明静态关联，live动作/family仍hold。
`ClientResourceImporter`全量重建验证并保留扩展和模型ID/sequence，工具`KfmResourceManifest.cs`核对当前安装/包索引/容器原字节。
新增Task入口`client:models:import`、`client:models:verify:independent`；后者逐表确认214项core row/bytes/id/sequence不变。
B17最终统一check退出0、71组PASS；最新PID38408核ready、6545–6548、stderr空、0连接且无game/GM；
运行/构建DLL`7c5e019c46046ec8f5b30edcb5440f94474876df5f095db8b30643fd45defdd8`，
canonical SHA`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
完整边界见[B17模型接入](../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md)，最终清单在该批exports目录。
B18的`ClientModelActionCatalog`从canonical完整payload解析真实action/KF/sequence，
`ModelActionDefinition`供`ClientSceneCatalog`同源关联；`SceneAutomaticOrdinaryAttackProfile`限制type5/普通AI/有效当前时序。
`SharedSceneAutomaticCombat.cs`由`LocalServer`独立timer调用，持有不可重入共享health gate、实例计划与有限journal；
`ZoneSession`提供owner/cache绑定的SQLite能力，`CharacterCombatStore`先构造receipt再commit。
`ZoneSceneRuntime`按自身target/已知biology source与独立cursor发HP、`OrdinaryMeleePackets`起手及FFFF结果。
32处候选自动profile/64正action引用，静态0；player-native attack/活动生成/复杂交互与实机仍未完成。
详见[B18自动候选接入](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)。

B21的`Domain/CandidateSceneGenerator.cs`保存候选mode3计数、单次出生票据、源槽及计时；
`CandidateSceneGeneratorProfile.cs`从既有当前资料严格筛选固定点、空副作用定义。
`SharedSceneGenerators.cs`在共享gate内生成多个新actorId，生命首阶段释放槽位并补刷。
`LocalScenePlacement.GeneratorProfile`保留定义，演员使用独立BornAt，视野按actorId管理。
`SceneAuditReport`区分编译定义和实际演员；已删除终态与fade延期都避免无限积累。
当前S002首批391定义／393演员，其余散点、条件事件和碰撞见
[B21接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。

B19的`Domain/PlayerOffensiveCacheSnapshot.cs`从同一已持久化profile保存当前已命名进攻原值，
`SharedSceneActor.OffensiveCacheRevision`与防御资格分开；登录和成功profile提交由同一gate更新。
`CombatRequests.ParseOrdinary`独立解析C31053，`ZoneSession`已接mode0普通攻击及mode2取消。
`ClientPlayerOrdinaryCombatCatalog`读取当前体型KFM/Motion、攻速及范围，
`SharedScenePlayerOrdinaryCombat`在实例gate内调度真实切片/HP/threat/death，runtime消费原子事件快照发送S219。
非零目标取消受当前租约约束；B23已接真实主手斧、无有效主武及已资格强化属性/Fury，
未知Mode、非零wave或未消费装备效果仍保持明确缺口。
协议在`docs/protocols/ordinary-player-attack.18.0.1.58.md`；当前范围见
[本轮链路](../../implementation/combat/four-request-chain-b23-20261009.md)，B19/B20文档保留历史适配阶段。
B20的`Domain/CandidatePlayerMeleeDamage.cs`提供独立纯玩家→普通生物候选裁定，
输入要求显式最终主武器伤害、目标攻防资格及空效果，保留玩家strict>和独立float32分支；
不连接当前native请求，不执行冷却／耐久／生命提交。来源与交互／生成职责见
[B20接入](../../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md)。
同一Catalog从生物原列9提供typed`TemplateLevel`，共享实例首次采用正byte；
`SkillResultPackets`集中当前S8941的目标/来源、signed结果和显式表现字段；
B23的`SharedScenePlayerTargetSkill.cs`在共享gate持有来源lease、目标incarnation、独立冷却与actor门槛，
首impact才执行OnAttack、首次武器耐久和基础伤害裁定，`SharedScenePlayerFury.cs`持有lease-local怒气owner。
`CandidateFuryState`/`CandidatePlayerFuryResources`直接复用已读V15 GetFury/FuryTime及事件/互斥顺序；
`ClientSpellVariableCatalog`/`ClientCurrentFuryCatalog`从当前规范库适配key0、四档宏族和Formula实际key。
`CandidateFuryAreaTargetPolicy`与`CandidateFuryReceivedDamage`分别负责已资格范围/float32距离及普通怪近战减伤。
当前通知由`SkillCastPackets`、`SkillResultPackets`、`CharacterResourcePackets.Fury`、`BuffPackets`、`EffectDamagePackets`编码，
`ZoneSceneRuntime`按同一快照发布；51245的S45144自身应用客户端HP，不重复同量S53742。
V15函数链、当前字段、原始证据和待实机范围见
[技能效果与怒气](../../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md)、
[技能定时](../../implementation/combat/player-skill-timing-adaptation-b23-20261009.md)及
[本轮汇总](../../implementation/combat/four-request-chain-b23-20261009.md)。

`ClientMainWeaponCatalog`/`ClientMainWeaponStrengtheningAdapter`组合当前真实主武、整套已映射强化贡献与active Fury。
`PlayerWeaponResourceStore`在装备/强化外层事务重建属性，并分别提供cast前验证、普通攻击准备验证与实际wear、
技能first-hit原子wear；未知宏保留在`UnappliedEffects`并关闭对应战斗资格。
`Domain/MainWeaponCombat.cs`中的`PlayerSkillAttackComposition`保存百分比前基数，避免重复加武器或Fury。
完整范围见[主武与原子耐久](../../implementation/items/main-weapon-combat-adaptation-b23-20261009.md)和
[强化与战斗资源整合](../../implementation/items/main-weapon-strengthening-integration-b23-20261009.md)。

物品使用定义位于 `Domain/ItemUseDefinition.cs`；`Persistence/ClientData/ClientItemUseCatalog.cs`
从只读资料库按使用条件、效果宏和冷却生成支持定义与拒绝原因。
`Persistence/ItemUseStore.cs` 在业务库事务内扣物、保存冷却和恢复进度；
`Hosting/ZoneSession.cs` 串行处理使用请求与恢复 tick，`Protocol/ItemUseRequests.cs` 和
`ItemUsePackets.cs` 保留请求布局并复用已有格子更新。未知效果不按物品 ID 猜测实现。
`ItemUseStore.UseBatch`为C5016即时个人货币8006家族原子扣完整数量并更新当前余额；
成功由库存状态和S30580绝对余额闭环，其他数量家族独立记录，普通持续回血药不改走该批量入口。
资料、事务和剩余箱包等家族见[数量使用货币子链](../../implementation/items/item-batch-currency-chain-20261009.md)。
业务库现为schema8：迁移6为本地凭据，迁移7为源神，迁移8为装备强化；
迁移仍放在 `Persistence/BusinessDatabase.cs`，运行状态只放 `work/runtime/sqlite/`。

装备强化定义位于`Domain/StrengtheningDefinition.cs`；`ClientStrengtheningCatalog`复用当前只读资料库。
`Persistence/StrengtheningStore.cs`原子保存材料、金币、绑定、阶数、潜力、倍率和操作记录，
`StrengtheningConfiguration.cs`保存schema8配置表与2秒热加载，`StrengtheningConfigurationCommand.cs`提供调参入口。
`Protocol/StrengtheningPackets.cs`编码原生加工结果、拒绝与金币更新；`ZoneSession`先下发权威状态再回复结果。
规则、命令和边界见[装备强化实现](../../snapshots/20261016/project/equipment-strengthening.md)。

源神业务模型位于 `Domain/Eidolon.cs`；`Persistence/ClientData/ClientEidolonCatalog.cs`
从当前只读资料库读取钥匙、源神和守护洗炼卷轴关联，`Persistence/EidolonStore.cs`
处理账号共享拥有列表、角色编队、召唤占用和洗炼候选事务。
`Protocol/EidolonRequests.cs` 保留已确认的请求布局；原生同步与随机池待补齐，
当前 Zone 请求不改变源神状态或消耗相关道具，见[源神模块第一版](../../snapshots/20261016/project/eidolon-module.md)。

`Persistence/LocalAccountStore.cs` 保存本地密码哈希并复用旧账号归属；
`Hosting/LocalAuthenticationService.cs` 管理一次性启动票据，`LocalAuthenticationHost.cs` 提供6545本地HTTP接口。
登录器通过`LocalAuthenticationClient.cs`注册/校验密码，原生桥接只传票据，见[本地账号](../../snapshots/20261016/project/local-accounts.md)。
`src/launcher/Impact.Launcher/LauncherSettingsStore.cs` 保存登录器配置与可选的Windows DPAPI密码密文，
绑定当前Windows用户和账号；私有配置位于`work/runtime/launcher.json`，不保存登录票据。
`tests/Impact.Launcher.Tests/` 覆盖加密往返、清除、损坏恢复及WinForms控件事件，入口`launcher:test`纳入`check`。
`Domain/ItemBuffState.cs` 表示已提交效果的身份/到期时间及实际恢复量；
`Protocol/BuffPackets.cs` 编码原生添加/刷新/移除，`HealingPackets.cs` 编码绿色数字表现。
业务实例 ID 不当作原生buff键，实际按效果ID与来源匹配；未知线字段保留对象偏移命名。

`docs/protocols/rmi-semantics.18.0.1.58.json` 保存按当前样本绑定的 RMI 语义注解，
`Protocol/RmiCatalog.cs` 只读校验并按注册层/编号/方向查询。原始1140项工厂表仍保留在 `work/exports/`；
`scripts/dev/annotate_rmi_map.py` 通过 `task rmi:annotate` 将原表与注解连接成新的全表CSV，
输出仍放 `work/exports/`，不覆盖原始证据。字段布局、业务含义、实现状态与实机验证分别标记。

`scripts/dev/compare_rmi_reference.py`通过`task rmi:compare`连接V15网络注册导出、当前工厂方向证据
与`docs/findings/v15-impact-rmi-crosswalk.20261009.json`业务锚点，完整查询产物写入新的
`work/exports/`目录。条件结构顺序候选只用于安排研究，不进入runtime或当前生产协议命名；
计数、样本与候选边界见[全量RMI对照](../../research/v15/v15-impact-rmi-comparison-20261009.md)。

`src/tools/nfs_tables.py` 读取已完成快照中的选定客户端数据表，通过 `task client:data` 调用。
解压原表和名称索引放 `work/exports/<样本标识>/`，容器与输入索引仍留在对应样本快照中。
`--preset world` 选择当前确认的 40 张资料表，`--scene S001` 等参数额外导出选定场景原文；
地图总表同时生成场景资源索引。默认仍导出四张 NPC/物品表，使用新版摘要分离中文表布局元数据。
`--preset world-skills` 额外选取普通技能 C_Spell 和效果 C_Enchant，共 42 张表；
需要包含对应容器的快照。schema 4 在独立表中展开新增字段，见 [技能入库](../../research/impact/client-skill-database.md)。

`client:dump` 调用 `scripts/dev/read_client_dump.py`，只读取 AMD64 转储的异常、寄存器和模块元数据。
输入、输出限制在 `work/`，原始崩溃与配套日志按轮保存在 `work/captures/`；代码地址仍需 IDA MCP 复核。

客户端静态资料库独立于账号/角色业务库，每个客户端版本只保留一份
`work/runtime/sqlite/impact_client_<主版本>_<次版本>_<构建号>_<修订号>.db`；同版本补表或升级结构更新同一路径，
不按快照批次或 schema 版本另建长期产物。结构与导入逻辑放
`src/server/Impact.Server/Persistence/ClientData/`，C# 导入 CLI 放 `src/tools/Impact.ClientData/`，
入口为 `task client:db:import` / `task client:db:verify`。详见
[资料库分离决策](../../snapshots/20261016/project/client-reference-database.md)。
当前 schema 5 的结构/全量导入由 `ClientResourceSchema.cs`、`ClientResourceImporter.cs` 定义；
原 42 份已确认字段映射沿用 `ClientRelationalSchema.cs`。资料与场景分节独立存储，字段字典随库保存。
`ClientSkillCatalog.cs` 复用只读资源接口查询武器职业、技能学习等级及中文名称；
`PlayerSkillDefinition.cs` 保留已确认主/副武等级与未知原值字段。
Zone入场只发送已观察的双手斧一级技能基线与四项共用登记，高等级/其他职业的授予规则不从表值猜测。
`task client:skills:audit` 从同一资料库生成职业技能分析文档；`client:skills:evidence` 在停止消费者后
只更新已确认字段的证据元数据，不修改原始资料行或资源字节。
用户表统一自增主键，客户端原始键单独保存。
`Domain/Quests/` 保存数据驱动任务解析、宏注册和本地一次性任务状态机；
`Persistence/ClientData/ClientQuestCatalog.cs` 只读任务模板，`Persistence/QuestStore.cs` 原子保存角色任务。
任务结构审计入口为 `task client:quest:audit`；原生宏与网络接入的边界见 [任务引擎](../../snapshots/20261016/project/quest-engine.md)。
`ClientSceneCatalog.cs` 只读加载地图、生物定义和完整巡逻字段；`Domain/LocalSceneState.cs`
维护独立连接视野，`SharedSceneInstance.cs`保存共享实体与单调时钟；
`LocalScenePatrol.cs`保存当前槽布局和候选路线资格，`ScenePatrolController`按逐actor状态推进，`LocalScenePolicy`集中可调整参数。
`ScenePlacementPolicy.cs`保留当前V6/V7/V8出生定义与候选资格决策；
共享演员创建前过滤暂缓的布置，`LocalScenePlacement.PatrolEnabled`独立于可攻击标志。
`ZoneSceneDefinition`保存实际巡逻数和生成原因计数，`ZoneSceneRuntime.IsVisibleAsync`验证已发送成员与有效租约。
`src/tools/Impact.ClientData/SceneAuditReport.cs`复用生产执行器做五分钟审计，
入口`client:scene:audit`将新的逐条报告保存到work/exports，不覆盖原始产物或建立并行运行数据源。
当前mode3消费者是玩家地图查位，不能将其当作怪物AI执行器；
槽布局、已确认语义及未映射的启停/等待见[巡逻资料边界](../../research/impact/impact-patrol-policy.md)。
`Hosting/ZoneSceneRuntime.cs` 在入场完成后按定时器发送生物生成、移动和视野移除，连接结束时停止；
线格式由 `Protocol/SceneEntityPackets.cs` 独立编码，见[场景生物实体](../../snapshots/20261016/protocols/scene-entities.md)。
`client:reference:export` 调用 `scripts/dev/export_client_reference.py`，将已盘点资料与全部关联场景
建立在新的不可变快照目录；`client:db:verify:independent` 调用独立辅助复核脚本。查询方式见 [字段化结构](../../snapshots/20261016/project/client-data-query-schema.md)。

## 本地工作数据

整个 `work/` 被 Git 忽略，pre-commit 也会拒绝其中的文件。

官服参考采集由 `scripts/dev/capture_official.ps1`、`watch_game_connections.ps1` 和
`capture_marker.py` / `analyze_game_capture.py` 管理，对应 `capture:official`、`capture:watch`、
`capture:mark`、`capture:analyze`。每轮在独立抓包目录保存 `game.pcapng`、`manifest.json`、
`connections*.jsonl`、`udp-endpoints*.jsonl`、`observation-errors*.jsonl` 和 `events.jsonl`；
派生的 `tcp-summary.json` 与 `tcp-frames.tsv` 也留在同目录。所有原始流量、连接、操作标记及样本哈希记录
只放忽略的 `work/`，不提交原始文件。

`capture:official -Scope Targeted` 为默认的主机/端口 TCP 过滤，保留 128 MiB 停止限制；
`-Scope Full` 使用 `(tcp or udp) and not net 127.0.0.0/8`，不设置该大小限制。
`-Purpose` 保存本轮操作目的，`-DurationSeconds` 支持 1800 秒。manifest 在结束后保存时间、
实际耗时、退出状态及完整 PCAP SHA-256/字节数。Full 记录所选接口上的其他应用 TCP/UDP 流量，
整理后的文档只保存与项目有关的结论。

观察器按 PID/可执行路径缓存首次 SHA-256，TCP/UDP 每行追加 `clientSha256/hashStatus`，
不可读路径明确记录 null；UDP 只记录本地绑定，不编造远端。已有输出文件采用后缀分流，
不覆盖。`capture:mark` 按活动采集目录追加带 UTC/相对时间的开始、结束及结果标记，
结束标记必须匹配本轮唯一未结束的 start、operationId 和 action，不接受跨轮或重复结束。
CIM/TCP/UDP 瞬时查询失败分别写入错误元数据文件并重试，不保存错误正文。
活动目录索引仍为 `work/runtime/official-capture.json`。补充代理回环抓包放该轮 `proxy-loopback/`，
主目录只保留一个 PCAP，供现有分析/重组工具选择；补采独立记录起止、过滤器和哈希。
定向过滤器须包含实际重定向主机，并用进程连接采样复核；未覆盖的采集不能作为完整初始化证据。

`src/tools/Impact.CaptureKeySearch/` 为 C# 离线密钥候选搜索工具，入口 `capture:keys:search`；
`scripts/dev/decrypt_game_capture.py` 为 Python TCP 重组和解密辅助脚本，入口 `capture:decrypt`。
重组后的流、密钥候选、逐消息明文及验证清单放在该轮抓包目录的 `decryption/`，不修改原始 PCAP。
每个解密清单绑定客户端样本和 PCAP 哈希；密钥恢复与字段语义分析分别记录。

| 路径 | 用途与命名 |
| --- | --- |
| `work/samples/<version>_<sha256前12位>/` | 后续客户端样本快照及本地清单；不原地更新 |
| `work/samples/aurakingdom-v15-server_<sha256前12位>/` | 用户授权的旧版服务端参考包、来源和文件清单；不可视作当前Impact协议证据，不原地更新 |
| `work/database/<样本标识>/` | 对应 IDA 数据库及其输入副本 |
| `work/captures/<YYYYMMDD>/<场景>/` | 原始抓包和会话记录 |
| `work/exports/<样本标识>/` | 字符串、伪代码、符号等批量导出 |
| `work/logs/<YYYYMMDD>/` | 工具与运行日志 |
| `work/cache/` | 可重新生成的缓存 |
| `work/tmp/` | 临时文件，手动确认后可清理 |
| `work/build/` | 构建产物 |
| `work/runtime/sqlite/` | SQLite 运行数据库及 WAL/SHM/journal 文件 |
| `work/runtime/client-local-<桥接库哈希前12位>/` | 本地运行副本、账号配置与客户端日志；资源目录以 junction 引用安装目录 |

官方安装目录仍为 `F:\GAME\hxsy\AuraKingdom_Impact`，由官方更新器管理。今后分析使用工作区样本快照，并记录来源、时间、版本、完整 SHA-256。

现有 `work/database/gamebin/` 保留：其中 `game.bin` 是 IDA 输入副本，`game.bin.id0/id1/id2/nam/til` 为当前会话文件。不要在 IDA 打开期间移动或改名；IDA 界面显示 `.i64` 路径，不表示合并后的文件已经写出。

Git 忽略不等于备份。`work/` 中样本和 IDA 数据库需要另外备份；数据库应在 IDA 正常保存并关闭之后复制。

## 记录规则

分析文档使用有含义的文件名，例如 `login-flow.md`。每份记录包含状态（已确认、推测、待验证）、样本完整哈希、模块与地址/RVA、依据及待验证项。整理后的文字和必要的小型示例进入 docs/，原始大批量材料保留在 work/，通过相对路径引用。

V15服务端逻辑还原按模块在`docs/findings/`记录调用链、算法伪代码和状态机，
并分别标注当前Impact数据映射与本地接入状态；项目约定见
[服务端参考与适配](../../snapshots/20261016/project/server-reference-policy.md)。当前协议结构继续放`docs/protocols/`，
实现代码继续放`src/server/`，旧端原生结构和偏移只留作参考样本证据。

本机配置使用 `.env` 或 `*.local.*`；可复用的无凭据示例放 config/。新增目录或工具入口时同步更新本文件和 Taskfile.yml。

`scripts/dev/audit_rmi_migration.py`通过`task rmi:progress`复用既有RMI注册表、crosswalk和语义注解，
生成全量分类／源码分派观察及独立进度轴；CSV、JSON和manifest使用新的`work/exports/`目录，
可选报告写入`docs/findings/`。不以codec、候选顺序或显式拒绝作为完整业务移植。

商城价格/推荐的本地运营配置为`work/runtime/item-mall.local.json`，模板为
`config/item-mall.example.json`；它只保存本地策略，商品模板与属性统一从当前资料库读取。

`ida:read -- <job.json>` 先检查默认13336端点，再由 `scripts/ida/read_batch.py` 执行经人工核对的
MCP 查询并归档；任务及新输出必须位于 `work/exports/`，拒绝覆盖既有导出。
`py_eval` 的代码仍需调用方保证只读，不得用任务入口绕过数据库与样本保护约定。

用户指定的V15 ZoneServer参考会话使用独立端口13338，保留Impact的13336和打开中的数据库：

```powershell
uv run --frozen task ida:check -- --port 13338
uv run --frozen task ida:read -- work/exports/<参考样本标识>/<查询任务>.json --port 13338
```

端口覆盖仅允许本机loopback的合法端口；必须核对同一端点的模块和完整输入SHA-256，
不能以另一个工具绑定会话的状态替代。连接或握手失败仍须通知用户并停止IDA依赖操作。
V15输入放`work/database/v15-zoneserver_363784bd6787/`，本轮原始MCP结果放
`work/exports/v15-server_ff7e039fe330/combat-code/`，整理结论见
[V15战斗职责](../../research/v15/v15-combat-server-authority.md)。
大结果需检查`_meta.ida_mcp.output_truncated`；即使返回指令数/游标显示完成，也可能只有部分正文。
可按小页补读或获取该MCP端点提供的`/output/`导出，保留初始结果并在新文件保存完整结果。
