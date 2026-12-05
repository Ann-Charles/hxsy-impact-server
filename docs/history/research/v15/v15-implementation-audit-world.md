# 当前实现审计：场景、野怪 AI、任务与副本

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

状态：2026-10-08，只读审计当前 C# 源码，并复用已经归档的 V15 代码及配置证据。
本轮没有修改源码、资料库或 IDA 数据库，没有启动服务端、执行下载程序或重新发起 IDA 查询。
审计对象是工作区现有文件及下列行号，不是某个已提交版本；工作区尚无可用的 HEAD 提交基线。

B01/B02后续补读已确认[普通死亡/掉落](v15-death-loot-reconstruction.md)、
[仇恨/归属/切目标](v15-hate-ownership-reconstruction.md)和[Zone出生/注销](v15-monster-spawn-reconstruction.md)。
下文“本轮未读”的表述保留初次审计边界；当前源码92份未变，实现缺口仍成立。
外部刷新、完整奖励资格与场景宏消费者仍未恢复，不能用后续局部还原推定完整系统已对齐。

## 结论及判定范围

当前场景模块已实现**从当前资料库读取部署、显示附近对象、移除远处对象和本地循环巡逻**。
它还没有独立于玩家连接的权威生物状态，也没有怪物 AI、死亡／重生、场景事件或副本阶段运行层。
任务已有可复用的解析、规则注册、规划和 SQLite 事务基础，但没有原生宏注册、目标计数和游戏请求接线。

这些主要是功能缺口和原型简化，并非已完成算法中的数值错误。
V15 实际代码足以证明怪物选目标、追击、攻击计时和返回状态属于服务端职责；
副本报告主要证明配置引用关系，**未恢复完整 Event_* 和任务宏消费者，不能断言其通用参数或状态机与本地相同／不同**。

严重度用于当前计划中的野怪战斗、任务和副本目标：

- **P1**：缺少完成该目标所需的权威状态或业务闭环，必须补齐后才能宣称可用。
- **P2**：原型限制或明确的本地策略，扩展到对应功能时需要替换／适配。
- **不可比较**：原生消费者或当前字段语义证据不足，不给出一致性结论。

下文“已确认”分别指当前源码行为、V15 实际代码行为或原始配置事实，不自动合并为 Impact 官服行为。

## 样本与复核材料

| 对象 | 身份及证据 |
| --- | --- |
| 当前 Impact 客户端 | `game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | `packageindex` SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前静态目录 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5；本轮复用已有来源／字段审计及实际目录代码，没有另建静态数据副本 |
| V15 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`；SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`；版本标签仍为发布者标注 |
| V15 原生模块 | `ZoneServer`，基址 `0x400000`；SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |

本页 V15 地址均为上述 ZoneServer 的 VA，RVA = VA − `0x400000`。
已有代码证据通过显式 MCP 端点 `http://127.0.0.1:13338/mcp` 归档；本轮仅阅读这些结果和报告。
当前 Impact 客户端端点仍为 13336，不复用旧端地址、对象偏移、消息编号或原始枚举。

| 已有研究 | 本页使用的已确认内容 | 原始输出 |
| --- | --- | --- |
| [野外配置参考](v15-wild-monsters-reference.md) | S002 的部署／路线／事件引用、Biology→AI→技能原始 ID、跨版本列宽差异 | `work/exports/v15-server_ff7e039fe330/wild/audit-summary.json`、`examples.json` |
| [怪物 AI 代码](v15-monster-combat-ai-code.md) | Roam→Hunt→Combat→Return、目标过滤、计时、技能工厂调用、延迟普攻 | `work/exports/v15-server_ff7e039fe330/combat-code/ai/` |
| [战斗计算代码](v15-combat-calculation-code.md) | 服务端写 HP、判死后调用 KilledBy；不包含完整掉落／任务／重生策略 | `work/exports/v15-server_ff7e039fe330/combat-code/damage/hp-death-closure.json` |
| [范围与目标代码](v15-spell-range-code.md) | 按节点枚举服务端实体，按关系和状态筛选；不是仅判断客户端敌对光标 | `work/exports/v15-server_ff7e039fe330/combat-code/range/` |
| [副本配置参考](v15-dungeons-reference.md) | S101 三王、S1001 随机波次／挡墙、当前出口参数与旧包不同 | `work/exports/v15-server_ff7e039fe330/dungeons/audit.json`、`sources.json` |

## 差异总表

| 编号／严重度 | 分类 | 当前源码事实及位置 | V15 证据／可比较范围 | 影响 |
| --- | --- | --- | --- | --- |
| W1 / P1 | 功能缺口 | `Hosting/ZoneSession.cs:72` 每连接构造 `ZoneSceneRuntime`；`Hosting/ZoneSceneRuntime.cs:49` 新建状态；`:62` 以该连接启动时间为巡逻时钟 | `Roam::SelectEnemy@0xA851B0` 保存生物目标，`Combat::Update@0xA809F0` 和 `GetHurt@0x9441F0` 消费服务端实体状态 | 没有共享地图／独立副本的权威实体；不同连接看见的是各自运行的对象视图 |
| W2 / P1 | 功能缺口 | `Domain/LocalSceneActor` 在 `LocalSceneState.cs:13` 仅含身份与 XY；`:73` 每次从全部静态 entries 算位置；`ZoneSceneRuntime.cs:96` 调出生包，未传等级／HP | `GetHurt` 的 `0x9444A7` 实际写 HP；`0xA9ED48` 交给 `CBiology::KilledBy@0x940280` | 没有 HP、存活、死亡提交、重生截止时间及死亡事件；出生等级／当前 HP／最大 HP 使用 `SceneEntityPackets.cs:21` 起的默认 `1/1/1` |
| W3 / P1 | 功能缺口 | `ZoneSceneRuntime.cs:87` 只推进兴趣视图；`LocalSceneState.cs:75` 只作巡逻插值；`ZoneSession.cs:235` 选目标仅记日志；未找到当前 C_Ai 业务消费者 | `Roam@0xA85670` 发 ToHunt；`Hunt@0xA81610` 检查范围／计时；`Combat@0xA809F0` 先技能后普攻或追击 | 有敌对光标和移动对象不代表怪物会攻击；缺少目标、追击、攻击节拍、施法和脱战状态 |
| W4 / P1 | 功能缺口；具体宏语义不可比较 | `ClientSceneCatalog.cs:24` 只加载 biology／patrol；`SceneMapData.cs:35` 不承接事件／生成器状态；`ZoneSceneRuntime.cs:42` 把所有可显示部署加入候选 | 两版 S002 事件601/701引用部署49/52；S101事件14→二王22，事件22→出口37；这些是原文关联，不是完整宏消费者 | 没有按事件启停部署、演出替身、Boss阶段和出口；不能因模型／类型可解析就将所有预置对象当作当前常驻对象 |
| W5 / P1 | 功能缺口；任务原生语义不可比较 | `QuestRules.cs:18` 注册表初始为空；生产 `Program.cs:19` 起没有装配 QuestEngine／QuestStore；`ZoneSession.cs:188` 至 `:290` 无任务请求处理 | V15 完整任务宏消费者未读；本地缺口由源码独立确认。当前任务协议已有 C27827／C59378 线索 | 原生任务接取、击杀／交互计数、交付、奖励及重登入场同步均未接入运行服务 |
| W6 / P2 | 原型限制／版本适配 | `Program.cs:50` 固定 GetMap(2)；`ZoneSession.cs:70` 拒绝非 S002；`:15` 固定出生 XY；`ZoneInitializationPackets.cs:18` 默认地图2 | 当前 S101／S102 出口从旧 Transport 参数改为 `-1 0 0 53/54`，注释“回到進入前位置” | 没有入副本前返回点、场景身份、实例归属或切图链；不能直接复用旧固定出口 |
| W7 / P1（副本门禁） | 功能缺口；碰撞算法不可比较 | `SceneMapData.cs:35` 无 dynamic_block／event-area；`ZoneSceneRuntime.cs` 只有生成／移动／淡出 | 当前 S1001部署17是挡墙，dynamic_block同键，事件99含 `Event_RebornMonster 17 6 8`；V15碰撞消费者未读 | 尚无门禁碰撞与状态同步；隐藏模型不能证明玩家被阻挡或结算门已正确开放 |
| W8 / P2 | 简化行为／显式本地策略 | `LocalScenePatrol.cs:21` 只支持115字段的mode3与至少两点；`LocalSceneState.cs:114` 循环直线插值；统一速度3／tick500ms见`:9` | V15 Hunt／Return具有守卫、视线、回归目标分支；完整寻路及所有巡逻模式未恢复 | 可以用于当前显示验证，不足以代替战斗追击、不可达处理、等待／动作事件及返程路径 |

以上位置均相对于 `src/server/Impact.Server/`。下文补充判断边界及可保留内容。

## W1／W2：兴趣视图不能承担实体生命周期

**当前代码已确认**：`Hosting/LocalServer.cs:258` 为每个角色连接创建 ZoneSession，
关闭连接在 `:283` Dispose；`ZoneSession.cs:552` 随之停止场景 tick。
`LocalSceneState.cs:49` 从固定负数域分配 Actor ID；部署身份保存在 PlacementId，模板身份保存在 BiologyId，
这三种身份没有混用，但分配器、巡逻时间和可见集合属于各自连接，没有共享实体拥有者。

`LocalSceneState.cs:86` 的移除条件是远离观察者；`:91` 的两秒等待用于客户端淡出后重新显示，
**不是怪物死亡后的重生计时**。对象离开视野后仍以 elapsed 计算巡逻位置，返回便重新生成展示。
当前没有“减 HP → 死亡一次 → 移除／掉落／事件 → 到期重生”的状态改变。

**V15 代码已确认**：`CBiology::GetHurt@0x9441F0` 的 `0x9444A7` 写回 HP，
`OnHitLfeDamage` 的 `0xA9ED29–0xA9ED48` 根据死亡返回值调用 KilledBy。
`Roam::SelectEnemy@0xA851B0` 也实际保存当前目标至实体，而不是向每个观察者临时生成一个战斗结果。
这些证明需要权威实体状态；**未证明 V15 地图分片、实例持久化、Actor 分配算法或重生全套细节**。

可保留现有兴趣算法、显示包和逐玩家 sentPositions；在其前面增加地图／实例拥有的实体集合。
显示层只查询其中已启用且存活的实体，离开视野不改变 HP、目标、死亡或生成器状态。
普通对象的出生属性应经当前资料映射或集中候选策略生成，不能把旧版 HP 数值直接套进默认字段。

## W3：怪物 AI 缺失，不是敌对位缺失

`Domain/LocalSceneInteraction.cs:21` 按当前同版本证据给 type2/type5 开攻击位、type3 关攻击位，
未知类型保留原值且不启用攻击。这是当前客户端交互分类适配，可以保留。
它没有关系表、主动仇恨、存活过滤或服务器伤害提交，不能扩展成完整敌我系统。

V15 已确认的最小控制链：

| 业务 | 实际代码点 | 与当前实现的比较 |
| --- | --- | --- |
| 候选过滤／选目标 | `Roam::SelectEnemy@0xA851B0`；`0xA85288` IsAlive、`0xA852ED` 守卫范围检查，`0xA854CF–0xA854FC` 某分支随机选候选并写目标 | 当前只有选目标消息日志和静态部署，无怪物候选／目标状态；不能擅改成所有怪物最高仇恨选人 |
| 追击与攻击准备 | `Hunt::Update@0xA81610`；`0xA827FF` InAttackRange，`0xA829F2` 计时，`0xA82A4D` ToCombat | 当前无此状态及攻击计时 |
| 技能与普攻节拍 | `Combat::Update@0xA809F0`；`0xA80B2A` CheckUseSpell，`0xA80D48` 普攻范围，`0xA80E9A` Attack | 当前 patrol tick 不含战斗；不能每tick播放／扣血代替这些门控 |
| 技能选择与执行 | `CheckUseBattleSpell@0xA76180` 有阶段／概率门槛；`CheckUseSpell@0xA76AA0` 在 `0xA77215` 实际调用 CastToLife | 当前缺少 AI资料接口和怪物施法调用；旧运行偏移到当前 C_Ai 列仍待适配 |
| 普攻命中调度 | `Attack@0xA802F0` 的 `0xA808F1` 建立延迟伤害事件，`0xA80974` 可视范围广播 | 当前仅有巡逻移动包，无普攻事件；完整延迟取消和旧线格式仍待验证 |
| 返回与清理 | `Return::Update@0xA82D50` 的 `0xA82DCF` GetReturnGoal；`0xA839E2` 关系清理；`0xA83AC6` ToRoam | 当前没有脱战返回；不能断言返程永远是出生点或无条件回满HP |

当前数据库已经具有普通兔子的资料关联：S002部署29 → Biology40323 → AI2358 → 技能58018。
这是适合首个闭环的 ID 链，不代表阶段／概率／守卫距离都已经恢复。
旧 S_Ai44列、当前 C_Ai48列，旧 Biology AI候选列27、当前列28；不能按相同 ordinal 复制解析器。

死亡后的掉落、经验和任务事件也是缺口，但 V15 KilledBy 内部未完整展开，
本页不提供“固定掉落算法”或“死亡必然重置全部状态”的对齐结论。

## W4／W7：当前数据足够提供引用，执行语义还要适配

参考原始资源身份：

| V15 ZIP 内资源 | SHA-256 | 当前资源 SHA-256 |
| --- | --- | --- |
| `hxsy/Data/scene/S002.ini` | `1eb649a7a111571fac00ef97b817486f3c6499598ce609ab3afd0f6a2951a589` | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| `hxsy/Data/scene/S101.ini` | `08868621a0b708f167c5fab147c92b73ba82cd2bb328eaae69d3678def3f53a2` | `3ca933d91e7926df01588b1a261607ebb11c381d4080a27e6182052f8cb5abd3` |
| `hxsy/Data/scene/S1001.ini` | `b672c609064fed7b009af15ecefb3bf517bdd85aa30e5564ce066cd6508bc5cb` | `22181bcc4bd4887fead97acb2b771b92b795512298e4e031873156473e34f5d3` |

S002工人链的两版原文关联已确认：
当前 biology `source_row=729` 部署49、模板40338，原列10为601；
`source_row=732` 部署52、模板20269，原列10为701。
事件601（`source_row=1315`）含 `Event_If_Monster 49 3 0` → `Event_RebornMonster 52 5 7`；
事件701（`source_row=1322`）含 `Event_If_Monster 52 3 0` → `Event_RebornMonster 52 6 8`。
生成器49/52、模板40338/20269和网络Actor必须分别保留身份。

**当前实现缺口已确认**：完整 RawFields 留在 SceneBiologyPlacement，但 `ZoneSceneRuntime.cs:42`
只向运行态传模板、位置和巡逻点；事件分节根本没有进入 SceneMapData。
因此上述切换不会发生，当前全部可显示预置条目也都可能进入兴趣候选。
**语义待验证**：原列14是否为通用初始启用位、比较码3、动作5/6及附带7/8、计时单位均未恢复完整消费者。
不能仅按原列14先全局过滤，也不能把部署列10统一命名成死亡回调。

S101当前原文一基行144事件14引用生成器10/22，行140事件22引用31/34/32/35/37；
S1001当前行90事件202有三个脚本分支、行92事件203有两个分支，行88事件99包含挡墙17处理。
这些引用证明场景需要生成器、事件状态、变量、分支及调度模型；
分支执行优先级、开关枚举、随机分布和触发时间仍属消费者缺口。
dynamic_block还要独立处理碰撞／当前协议同步，不能把可见对象退场当作其完整实现。

现有 `Persistence/ClientData/ClientResourceCatalog.cs:18` 能按场景分节读取，`:74` 起复原溢出字段，
可以直接复用当前规范库，不需要再抽出另一份 JSON／CSV作为运行时静态来源。

## W5：任务基础可保留，原生任务业务尚未装配

已确认可保留的部分：

- `Domain/Quests/QuestDefinition.cs:17` 限定当前30列布局；`:21` 按当前第12/15/16/20列分阶段，
  `:36` 保留槽位。依据当前 Impact 解析证据，不要求按 V15旧表重新编写。
- `QuestRules.cs:29` 预检整份任务，未知宏明确拒绝；`:53` 的顶层 AND 是显式本地策略。
- `QuestEngine.cs:39` 接取、`:43` 刷新、`:47` 交付组成一次性任务规划；交付重新检查目标。
- `Persistence/QuestStore.cs:26` 在立即写事务中读权威事实，`:33` 执行效果，`:47` 提交状态与奖励；
  `BusinessDatabase.cs:122` 以角色／原始mission ID作主键，保存修订号。

当前没有生产宏注册：全仓库注册调用只在 `tests/Impact.Server.Tests/QuestEngineTests.cs:126/131/138`，
分别是 SyntheticFact／SyntheticCount／SyntheticGrant。
`Program.cs` 没有装配 ClientQuestCatalog、QuestRules、QuestEngine或QuestStore；
Zone未知请求最终落入 `Hosting/LocalServer.cs:271` 的归档入口，没有 C27827/C59378 任务处理。
通用类存在、合成测试通过，不等于真实NPC可发任务或真实战斗会推进任务。

持久化现仅存任务状态／revision，不存逐目标计数、计时截止、分支选择或奖励选项。
这属于当前功能范围，不是已经确认的 V15算法差异。
顶层AND、一次性生命周期、`3/4/1` 状态、空目标拒绝与脚本只接受一个 `#` 的限制，
均不能在未读取 V15任务消费者时判为一致／不一致；当前官方状态范围也不能从新人单任务推及全部任务。

原生适配应先做一条当前任务链：权威NPC交互 → 接取条件 → 权威库存／装备／战斗事实 →
事务交付 → 提交后发送当前任务状态与奖励同步。
怪物击杀不能采用客户端声明；NPC实例／模板关联、交互距离和场景归属需要世界实体层提供。
任务宏与场景 Event_* 宏即便名字相似也不要共用参数解释器，二者作用域分别是角色／实例。

## 三项补齐优先级

1. **先建立权威地图／实例实体与生成器生命周期。** 从当前只读目录取得部署和定义，
   由场景拥有 Actor、HP、存活、出生位置、当前位置及世代；玩家连接仅持兴趣视图。
   明确淡出与死亡、重生的区别，保留现有 Spawn／Move／Remove适配。
   最小验证是两个观察者看到同一实体状态，断开一个连接不重置另一个，出视野不复活死亡怪物。
2. **用普通兔子补 Roam／Hunt／Combat／Return与伤害／死亡闭环。** 复用已确认的V15流程，
   AI／技能原始ID和线格式映射到当前Impact；由统一战斗模块执行技能和延迟普攻。
   普通候选、攻击节拍、守卫／返回参数尚未映射的部分集中标为候选策略，不能逐怪物硬编码。
   最小验证包含目标失效、脱战、重复死亡、到期重生，以及死亡只产生一次权威业务事件。
3. **接场景事件队列和首条真实任务，再验证第一份副本。** 从当前库加载完整多分支事件，
   场景层管理生成器／事件状态、变量、返回点、计时和世代取消；角色层使用既有QuestStore提交任务与奖励。
   先核实工人49/52的宏消费者／当前适配，再做S101三王→任务NPC→出口，最后扩展S1001随机波次与挡墙。
   最小验证包含重复触发不重复出生／发奖、重置取消旧延迟、出口返回原地图和位置。

上述验证是后续实现验收建议；本轮没有运行服务或写测试数据库。
先完成这一共同基础，再补更多野怪／副本资料，可避免把每张地图写成独立手工逻辑。

## 本轮验证与未比较项

只读检查覆盖当前生产调用点、场景模型／协议、任务模型／持久化、任务装配调用，以及已有相关合成测试。
没有重新执行全项目测试；文档修改的单文件 pre-commit 检查全部通过。

仍未给出一致性结论的内容：V15完整场景宏／任务宏消费者、刷新时间算法、掉落取样与归属、
每日／共享／限时任务、组队实例归属、断线保留／回收、完整寻路／障碍视线和动态碰撞解释。
这些不能用配置词法相同、对象名字相同或客户端“看起来可攻击”替代实际消费者证据。
