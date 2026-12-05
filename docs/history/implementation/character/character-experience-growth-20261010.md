# 当前角色经验消费与普通升级

日期：2026-10-10。用户直接要求实现经验消费和升级，以接入任务经验奖励。
当前经验状态、阈值来源和通知字段已完成MCP映射；C#事务消费者及升级候选已实现并定向通过。
本页不将V15的奖励修正、单级限制、补满HP或本地上限100称作当前官服算法。

## 样本与资料

- Impact `game.bin` 18.0.1.58，base `0x140000000`，SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 开始执行`uv run --frozen task ida:check`成功；本轮`ida:read`固定13336，
  每个py_eval断言模块、base和完整hash，实际输入`work/database/gamebin/game.bin`。
- 规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`只读；dataset的客户端hash一致，
  packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- `C_Level.ini` source75，V.34，97列，150行，resourcehash `9c7b02405e3eb335`，
  原文SHA-256 `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
- 本轮MCP原件`work/exports/impact58_21b311448cd9/character-experience-20261010/`。
  既有六轴资料与查询证据见[等级成长来源](character-level-growth-current-20261010.md)。

## 已确认：当前经验字段、阈值及线格式

`xp-entrypoints.json`记录当前模块、输入路径和完整hash。真实自身玩家数据getter
`0x1403E2310` / RVA `0x003E2310`返回自身actor的数据指针，见`xp-setter-routes-full.json`。
`0x1403C3970` / RVA `0x003C3970`初始化玩家时将状态对象`+240`的QWORD写至玩家数据`+144`，
见`xp-wire-proof.json`的initial_windows。S4038编码对应+240槽已由会话负责人改为Profile.Experience。

| 当前链 | VA / RVA | 已确认含义 |
| --- | --- | --- |
| 属性64位通知桥 | `140416780` / `00416780` | primary slot608，按actor定位、槽360赋值；自身key1048触发经验UI事件234 |
| 64位setter | `1403F2200` / `003F2200` | 仅key1048写玩家数据+144，完整QWORD；玩家表还经`1403D86A0`thunk引用该setter |
| 网络callback | `14116C780` / `0116C780` | key<3000走primary+608，key1048在此范围，非secondary同槽 |
| payload reader | `14113FBC0` / `0113FBC0` | u32 actor、u16 key、u64 value，14字节body/16字节含ID |
| payload factory | `1410F2370` / `010F2370` | 安装payload表，reader thunk `14113FBAC`跳真正reader |
| payload ID getter | `14114A9C8` / `0114A9C8` | 读取word_141F5E9A8 |
| ID注册call/store | `141155CFD/141155D07` / `01155CFD/01155D07` | base4B01，当前完整注册模拟Zone ordinal759确认实际19201 |
| C_Level reader字段2 | call `141235721` / `01235721` | `141291B60`按十进制64位读取源列2，写LevelRecord+8 |
| 经验UI选阈值 | `140416780`与`1404100C0` | 当前等级低byte+1查询GameData slot704；正常非零SurvivalGhost模式取LevelRecord+8，另一模式取+200 |

`xp-callback-functions.json`区分primary/其他桥的同608槽；`xp-factory-reader.json`、
`xp-final-wire.json`、`xp-wire-reader-complete.json`闭合factory、reader、ID与注册顺序。
`xp-primary-bridges.json`保留阈值选择精确汇编及reader字段2映射；同表+200属于另一模式，
本实现不冒用其字段或把101后的曲线接到普通升级。

S53742 reader/ID复用[自身HUD](../combat/self-hud-refresh.md)当前证据。本轮完整
`1403ECF60`确认默认整数key1向玩家数据+12累加，因此可向已经存在的观察者发布等级+1；
S19201在等级更新后按新等级读取正确下一阈值。该delta不能回放给已从S4038得到新等级的重入视图。

本轮`xp-setter-routes.json`被MCP标记截断，已从同13336返回的`/output/`地址保存完整
`xp-setter-routes-full.json`，仅以完整内容作证。早期只筛call漏掉尾调用jmp的查找结果保留，
随后`xp-callback-confirm.json`及实际callback读取纠正，不把未命中当无消费者。

## 已实现：事务合同与候选升级策略

`CharacterInitialProfile.Experience`为ulong当前等级余经验，旧JSON缺字段默认为0；不猜经验的
ExtendedProperties键，不另建并行经验资料表。初次/重登S4038通过+240恢复经验状态。
`ClientCharacterGrowthCatalog.GetNormalExperienceRequired(currentLevel)`按原始client_id取
当前等级+1的C_Level字段2；严格核资料布局/hash、唯一键和有效十进制。例：1→543、2→1230、
99→2506089375；最后一个超过有符号32位，不能转int。业务仅支持本地普通等级1..100。

`CharacterExperienceStore.ApplyRewardInTransaction(connection, transaction, characterId, amount)`：

1. 核对调用方活动连接/事务、真实角色class与Profile，拒绝死亡、未知正常状态、坏来源及坏余经验。
2. 正基础奖励按1倍本地候选政策累加；奖励来源资格、防重由任务/其他业务调用者负责。
3. 未跨阈值只保存余经验，不改变等级或补HP。
4. 跨阈值一次升一级，设置显式成长来源，调用现有装备Catalog按新基础/原库存重建，随后补满新MaxHP。
5. 余量夹到下一阈值−1；到本地100级清零。满级后奖励不再增长，收据明确记录被cap舍弃的量。
6. 同事务更新XP/等级/来源/基线/派生属性，保留货币及未知JSON。没有另开事务或发送网络消息。

在线存在活动属性时传入`WeaponAttributePercentages`和第三构造参数的
`IPlayerEquipmentContributionAdapter`；调用现有typed重建合同保留当前怒气攻击加成。
未升级的重建保持/夹限原HP，不补血。存在活动来源却缺adapter时整笔奖励拒绝并回滚。

升级控制流参考[V15成长B04](../../research/v15/v15-base-growth-reconstruction.md)：ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base`0x400000`，
`GainExp@0xA05970`、升级刷新`0xA05B5E–0xA05C24`、余量限制
`0xA0660B–0xA06614/0xA064DB–0xA064F1`。一次最多一级、升级补满HP及余量钳制是已读旧算法的
当前候选；经验加成、ExpFinal、点数分配、成长装备、MP及特殊阶段尚未恢复，不能暗称已执行。
上限100是当前普通战斗/基线范围内的本地政策，不由150行资料推断正式角色上限。

成长provider的高等级资格要求Profile.Provenance=`LocalImpact58NormalLevelGrowthV1`、
candidate policy=`Impact58NormalLevelGrowthV1`、SourceClientId等于实际Level及精确sourceSHA。
非class4按当前六轴等级原值提供候选；class4按独立校准的一级装备前核心加C_Level[N]−C_Level[1]
差值，并保留锚点的裸手间隔、命中和治疗，避免首次升级属性或频率跳变。
基础暴伤150/装备炮155保持。仅手改Level的旧Profile不会自动获得成长/战斗资格。

## 任务接入与提交后发布

```csharp
var experience = new CharacterExperienceStore(new ClientCharacterGrowthCatalog(resources), equipmentCatalog);
experience.RegisterQuestRewards(effects); // before constructing NativeQuestStore
```

注册`quest.reward-exp`，仅接受一个正整数基础奖励参数≤int.MaxValue；执行时复用任务奖励传入
的db/tx/characterId。任务已有交付防重/整笔原子性继续由任务模块维护。
当前组装入口为`NativeQuestStore.CreateCurrent`，可传入activeEquipment及activeAttributeSource；
来源callback只能返回scene gate内捕获的不可变快照，不能在数据库事务内查询/重入场景。
需要显式收据的业务直接调用ApplyRewardInTransaction，返回Before/Profile/BaseReward/Advance。
CharacterExperiencePackets.CommittedTransition只构造数据，调用方必须在提交成功后执行一次：
已升级时S9190普通升级（绝对Level/当前HP，原生光效和音效）→S8825派生→S19201 key1048绝对余经验；
2026-10-10替换原等级/HP delta链，避免先更新等级抑制特效及重复加HP，证据见[当前同步格式](../../snapshots/20261016/protocols/character-experience.18.0.1.58.md)。
未升级只需S19201。本人派生包和经验包不能向其他玩家覆盖发送；观察者升级广播未在本批扩展。
重入视图使用S4038状态。在线Host应先进入共享场景gate，再同步执行完整奖励事务并返回提交后的
Profile（`ZoneSession.CommitPlayerProgressAsync<T>`及`ScenePersistedHealth<T>`合同），使数据库提交与live
Level/攻防缓存/revision/怒气状态更新保持同一场景执行窗口，随后同步ZoneSession私有Profile。
禁止先在gate外提交数据库、再只发包假装live等级已更新；事务回调内不发送网络、不再递归进入scene。

## 定向验证与集成边界

### 2026-10-10升级光效/音效修正

当前Impact MCP确认S9190（Zone:435）mode0原生升级链，替换本人原等级/HP delta；
通用任务及怪物奖励复用`PlayerProgressPublisher`。`ZoneSession`通过view updateGate发布，
`ZoneSceneRuntime`发送成功后推进绝对HP基线；保留同事务成长与提交失败不发包约束。
未知对象+44只确认u32布局、当前普通消费者未使用，编码为0，没有猜测MP等业务含义。

独立构建`work/build/level-up-presentation-20261010/`，0警告/0错误。
`work/logs/20261010/level-up-directed-tests.log`三组PASS：当前XP原子事务/线格式、原生任务生命周期、
怪物死亡TCP。怪物fixture分别验证初始XP0与500，46XP前者不升级、后者一级500→二级3，
S9190只一次且先于派生；后续tick/重复死亡不重发HP/升级，重登无升级通知。
`work/logs/20261010/level-up-combat-tests.log`目标技能会话组PASS，含斧/炮L2、Fury保持及重连。
消息身份和尾字段未知状态登记RMI注解及工作台。未重启/更新运行服务，客户端光效/音效实机pending。
`work/logs/20261010/level-up-rmi-tests.log`RMI注解组PASS；本次共5个定向组通过。
4个修改服务端文件的`server:reuse:check --files`通过；仅检查本批13个源码、测试、协议与状态文件，
未执行全量check或全量服务端测试。

独立runner `work/tmp/character-experience-check/`，buildroot `work/build/character-experience/`。
`character-experience-build-r4.log`编译0警告/0错误，`character-experience-short-r4.log`三组PASS：
CharacterExperienceTests、CharacterGrowthTests、装备负责人更新的EquipmentAttributeBaselineTests。
覆盖准确阈值543、下一阈值1230、32位以上阈值/持久化XP，过量单级与余量钳制，XP/等级/HP原子回滚，
重开资格，class4锚点及源核炮实例保持，死亡XP拒绝时金币一并回滚，未知字段/货币保持，满级收据，
伪造source拒绝，以及独立S19201 actor/key/u64字节fixture。
活动5%升级/未升级均保留当前来源，缺adapter导致整笔回滚；source callback在任务事务内一次消费。
限定本模块源码/测试及文档的pre-commit全部适用检查通过，日志
`work/logs/20261010/character-experience-precommit.log`；scoped source/test whitespace与diff检查通过。
初始编译修正了测试对InventoryStore接口的误用，首轮运行将字典引用比较修正为序列化值比较；
保留原失败日志及自动管理的失败现场，不将失败称为已通过。

会话负责人S4038经验编码/相邻字节定向已通过；装备负责人当前L2/50/100及21职业L2消费已通过。
战斗负责人已完成L2斧活动tier升级保留加成、普攻/51501/重连及L2炮155、普攻/52333/重连，
失败persist不publish，真实TCP与旧Fury共享/transport定向通过；证据见
[战斗成长消费](../combat/all-profession-skill-combat-repair-20261010.md)，日志`work/tmp/skill-growth-combat-20261010/`。
任务负责人已通过当前3234的真实资料联测：一级400+RewardExp302→二级159，金币11、
10534×5及完成状态同事务提交；并发/重开只发一次，XP执行后的满包、死亡、在线校验拒绝均整笔回滚。
活动来源转交及缺adapter回滚亦通过，日志`work/logs/20261010/quest-lifecycle/quest-xp-directed-02.log`，
见[任务XP事务接入](../quests/quest-reward-experience-integration-20261010.md)。
总负责人已登记CharacterExperienceTests公共入口；同构建集成定向结果由其统一记录，运行更新仍待安排。
根同一构建已完成14组定向（含单独RMI组），build0警告/0错误，374份源码前后指纹一致。
覆盖任务、Profile/经验编码、攻防缓存、升级技能TCP/Fury、基线、成长与强化消费；日志与summary
位于`work/logs/20261010/growth-quest-integration/`。本模块没有重复执行该批。
本模块未执行全量check、修改运行业务库或启动运行更新。新面板经验条/升级表现及重登实机仍待验证。
当前线格式入口见[经验与等级同步](../../snapshots/20261016/protocols/character-experience.18.0.1.58.md)。
本模块维护Zone:759/S19201注解、工作台分类及普通经验链，S53742仅追加key1证据，保留HP消费者范围。
不可变1140登记join验证通过，当前122注解/20链；新增codec不计任务网络成功链或clientVerified。
新增工作台中文已严格UTF8解码并核对Unicode码点：Zone:759为“玩家绝对余经验”，整条新链无U+FFFD。

## 后续运行登记（2026-10-10 12:55）

本批经验及普通成长消费已纳入PID51960的独立运行快照，任务会话组装和schema12迁移完成，
原有业务数据保持；运行DLL、备份及就绪证据见
[任务、成长与死亡运行更新](../quests/task-growth-death-runtime-integration-20261010.md)。
死亡通知登记后全局为123注解/20链，原122计数保留经验登记时点。
客户端经验条、升级表现及重登仍待实机；本批源码冻结已解除。
后续问题和交叉冲突直接解决并记录，功能交付只做对应模块与受影响链路定向验证，不再通过聊天往返或自动全量检查收口。

## 2026-10-11：成长后的普通技能登记

升级提交原先只更新等级、经验和属性，已学技能仍停留在一级基线。
共享 `CommitPlayerProgressCoreAsync` 现按当前资料与已提交等级重建普通主武技能差集，
在会话锁内更新服务端学习资格，并交给 `PlayerProgressCommit.NewAbilities`。
GM、任务和怪物经验均通过原公共提交/状态出口发送S41655，不另开持久化连接扣发奖励。
事务失败不改变登记；发送失败不重做业务提交；入场S4480从持久化等级恢复遗漏普通技能。
等级、HP、属性和经验原有事务/发送顺序保留，新增登记位于升级状态后、绝对经验前。
协议、候选范围与验证入口见[自身技能登记](../../snapshots/20261016/protocols/player-skill-registration.18.0.1.58.md)。
