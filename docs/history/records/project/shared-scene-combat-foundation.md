# 共享场景与战斗基础：第一阶段

> 2026-10-12：本文是共享场景首阶段历史记录，旧SQLite持久化及未接AI/奖励等结论不能作为当前范围。后续业务已迁PG，装备读取已缓存；持久化回调持场景锁的剩余问题见[数据库问题](../../implementation/tools/database-operation-issues-20261012.md)，当前能力以[状态页](../../snapshots/20261016/project/status.md)及对应模块报告为准。

> 2026-10-09 文档校正：本页正文是I01–I04/B08基础阶段记录。早期全无AI、成功技能、死亡补刷及C59811统一S1978拒绝均只适用于该阶段；后续已有[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B21固定生成器](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)和[B28技能失败响应修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)。奖励/掉落、完整多人可见及复杂事件仍未随同完成；历史失败与检查结果保持原批次。

日期：2026-10-08。用户选择B05研究归档后先改造共享场景与战斗基础。
状态：共享场景、租约、生命提交、连接视图与原生拒绝已实现；合成验证通过，实机待验。
普通技能伤害计算、技能冷却、怪物成长、AI战斗、死亡奖励及刷新尚未接入。

## 实际改造

`LocalServer`首次构造一份`ZoneSceneDefinition`，复用现有当前资料库生成的`SceneMapData`。
每个`ZoneSession`加入同一`SharedSceneInstance`，不再为连接创建独立怪物集合与巡逻起点。
S002对象身份、重复键过滤、模型、巡逻坐标及当前交互类型沿用既有解析。
没有新增并行JSON/CSV静态资料源，也没有按怪物ID写行为。

| 职责 | 实现位置 | 契约 |
| --- | --- | --- |
| 实体、位置、HP、版本、唯一时钟 | `Domain/SharedSceneInstance.cs` | 同一锁内更新/快照，集合及路线防外部修改 |
| HP基础算术 | `Domain/CombatHealthMath.cs` | 伤害夹到剩余HP；治疗不复活、满血/超上限时恢复0 |
| 巡逻插值 | `Domain/LocalScenePatrolPosition.cs` | 唯一场景epoch推进，连接加入不重启路线 |
| 视野 | `Domain/LocalSceneState.cs` | 独立最近优先、半径滞后、数量上限与原淡出重入保护 |
| 当前编码与发送记录 | `Hosting/ZoneSceneRuntime.cs` | 只发可见生物，保存每视图最后发送的位置/HP |
| 持久化回复桥接 | `ZoneSession.CommitRecovery` / `ItemUseStore.Advance` | 在共享锁内同步执行SQLite事务，成功后更新内存；锁外发包 |

租约为actor ID加不透明token，旧租约不能移动、写HP或注销新会话。
退出仅释放自身视图/玩家租约，怪物和场景epoch保留至该服务端实例结束。
`LocalServer`继续禁止同一角色同时存在两条Zone连接；不能绕开这层保护并声称初始profile读取可安全替换活动会话。
现在支持同实例的多个观察连接，玩家彼此的出生/外观消息尚未映射，不能计作多人可见角色已完成。

玩家位置统一保存已确认移动请求中的源坐标报告；该报告仍需后续速度、寻路和服务器移动校验，
当前没有假称已经可信地裁定客户端请求的目的坐标。
慢速巡逻的每次小变化交给视图发包层累计判断，不能因单轮不到epsilon就永远停止同步。
I01的NPC等级为本地占位1；B07/I04改用已确认的普通模板第9列初值，特殊模板仍显式回退1。
B06/I02已核实当前生物表第21列为模板HP并接入首次初始化，
缺值、0和异常值回退1并保留来源；运行HP在视野重入或新观察者加入时不恢复模板值。
模板值不是所有实例动态最大HP/成长算法的证明，见[生物HP映射](../../implementation/scene/biology-combat-data.md)。
旧玩家362/351基线保留，注册不静默夹血；此时药水不恢复，不另行重算人物属性。

## 战斗和生命提交入口

`TryDamage(lease,targetId,serverCalculatedDamage,serverRange)`是**服务端内部**入口。
目标从同实例运行表查找，核对源租约/存活、目标存活/可攻击状态及二维范围后，原子扣血。
数值与范围必须来自服务端定义或计算，不从客户端包取伤害。
结果包含前后HP、实际减少/恢复量、版本与仅alive→0产生的死亡事件。
重复或并发攻击已死亡对象不会再产生死亡事件；该事件仍需后续奖励/掉落消费者接入。
当前可攻击门控是已确认的本地交互位，不称为完整Enemy/Friend/PVP阵营矩阵。

`TryCommitPlayerHealth`在同一锁内调用同步持久化回调，回调必须提交合法状态后返回HP。
回调异常或旧租约不会改内存；禁止回调重入场景或进行网络I/O。
药水在线恢复使用共享当前HP为起点，并保存实际结果与日程；离线恢复继续使用SQLite。
这样旧持久快照不能替换伤害后的HP或复活死亡玩家，SQL失败也不消耗恢复tick。
一般玩家伤害落库尚无客户端调用，不能把内部生命入口当作全部持久化战斗已实现。

## 当前协议依据

样本`game.bin` 18.0.1.58 SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前映射来自默认13336 MCP健康/完整哈希核对，见
[原生失败与非玩家HP](../../implementation/combat/combat-rejection-and-nonplayer-hp.md)。
V15只参考处理顺序，见[B05 HP提交](../../research/v15/v15-hp-damage-healing-reconstruction.md)。

- 已出生生物S53742/key0同时更新原生缓存与可见actor。缓存不夹零，所以发送最终HP减上次已发HP，
  用long计算差并分块成int32；不会把请求的过量伤害当delta。死亡先HP到零再S34024淡出。
  S34024仍是现有移除，不称为已经完成原生死亡动画/奖励。
- 视野离开不删除权威实体；重新进入发送共享当前HP，已死对象不再次出生。
  当前不安排死亡刷新，原2秒视野重入保护仍不是复活时钟。
- C59811严格读取u16技能/u32运行目标/opaque u16。当前技能公式和成功结果没有完整映射，
  返回S1978(requestId59811,context0)清除该请求的等待位，拒绝不修改HP、冷却或物品。
  这不是成功施法；Field24保留未命名语义。
- 已更新当前RMI注解的59811、53742和1978，编码、部分业务与实机状态分别登记。

## 自动验证与下一步

`uv run --frozen task server:test`通过，记录`work/tmp/shared-scene-server-test.log`。
新增测试实际注册到总入口：领域多观察者/租约/回滚/并发一次死亡、双连接原生HP差/独立视野、
严格技能请求与真实TCP拒绝，以及真实Zone药水事务→共享HP→单次HP增量链。
SQLite触发器失败验证日程及HP一起回滚，覆盖最终HP恰好等于旧数据库值的边界。
加密写入失败或写入取消后关闭底层连接，不继续使用已推进的RC4状态；
故障注入测试使用完整握手后分别触发这两类失败。
最终统一检查记录见`work/tmp/shared-scene-check.log`；合成测试不代替实机视觉确认。
最终`uv run --frozen task check`退出0，54组C#服务端验证及辅助检查通过。
实现源文件哈希、6处改动/5个新增与验证索引保存于
`work/exports/18.0.1.58_21b311448cd9/server-foundation-20261008/implementation-validation.json`。

后续先映射当前怪物属性、技能伤害/射程/冷却与成功结果，接入狂斩/横扫斩的真实请求闭环，
再把仇恨、AI攻击、死亡奖励/刷新接到这份共享状态。原有背包、商城、账号与当前协议适配继续复用。

## I02：当前模板HP接入

本次仅延伸已经核实的HP资料链：`SceneBiologyDefinition.TemplateMaxHp`来自
`ClientSceneCatalog`的只读规范数据，原列21严格解析正uint32；异常原文及布置键保存于Issues。
`LocalScenePlacement.InitialMaxHp`交给共享实例，构造时一次初始化CurrentHp/MaxHp。
运行等级不从未确认的数值列猜测；普通技能、AI与奖励没有因此新增成功处理。

S002规范资料实际构造459实体，26处为空而回退1。跳跳兔40323为140，老大41071为4149，
空值40338为1。三个已注册测试组扩展了catalog只读与异常值、共享状态及真实加密出生链，
并验证扣10之后离开/重入仍为同一actor及130/140。
该canonical分支本轮实际执行；没有本地样本时明确SKIP。
定向构建/测试和格式检查通过；最终`uv run --frozen task check`退出0，54组服务端验证
及辅助检查通过，canonical分支实际执行。日志`work/tmp/v15-reconstruction-b06-check.log`，
源码哈希另见`work/exports/v15-server_ff7e039fe330/reconstruction/batch-06/batch-final-validation.json`。
本次没有改资料库、迁移、运行进程、客户端副本或原生线格式；重新启动本地服后采用新初始值。

## I03：当前通用技能结果编码

B07纠正S8941 body+2为目标、body+6为来源；自指跳跃不能区分两个编号。
新增`SkillResultPackets.Result`，保留signed int32结果和显式flags／尾字段，
由当前消息→command→目标查找链和两方向官服fixture验证编码依据。
`JumpPackets.SkillResult`复用它并保持原26字节。已同步RMI字段及证据；
尚未从普通C59811调用成功结果，当前伤害／CD／射程输入未闭合，仍原生拒绝。
协议及客户端表现边界见[普通技能结果](../../snapshots/20261016/protocols/ordinary-skill-results.md)。

## I04：普通生物模板初始等级

B07经当前MCP确认原列9 byte→模板+212→普通ActorData+12及组件level getter，
`SceneBiologyDefinition.TemplateLevel`从现有只读库RawFields[8]严格解析正byte，
保留原文及场景键；缺失／0／非法值显式诊断并回退1。
`LocalScenePlacement.InitialLevel`交给共享实例首次初始化，不在观察者加入或视野重入时重置。
当前63499／63500明确跳过普通模板等级初始化，本地同样隔离并记录特殊等级仍未实现。

S002459实体等级均有正byte来源，普通怪物范围1–20；跳跳兔40323／老大41071为3，
48365为20。NPC模板高等级同样保留，不因类别统一改1。
场景出生的S36124+152继续本地wire1，与共享等级分开；客户端普通模板也自行取得第9列。
原HP初始化及运行扣血保持I02政策。证据与字段边界见[生物等级](../../implementation/scene/biology-attributes-and-level.md)。

本批源码比较、查询完整性、统一检查日志及实机边界另记
`work/exports/v15-server_ff7e039fe330/reconstruction/batch-07/batch-final-validation.json`。
运行数据库、规范资料库与当前进程未修改；新初值在下次重启服务端创建共享实例时采用。
普通伤害公式、资源／冷却和成功技能链、特殊等级同步、AI与死亡奖励仍待接入。

B07／I03／I04最终`uv run --frozen task check`退出0，55组已注册C#服务端验证及辅助检查通过；
S002真实等级／HP与RSA／RC4出生、视野重入、重登分支实际执行，未SKIP。
日志`work/tmp/v15-reconstruction-b07-check.log`，最终源码及证据哈希见本批验证清单。
新增普通结果codec未进行实机伤害验证，普通技能仍保持原生拒绝。

## B08归档后的实机准备

2026-10-09统一检查通过后已启动最新本地构建，I02/I04的共享初始HP/等级随新实例采用。
本地登录器已打开，当前未保存密码，进入角色待用户登录。
本批只更正巡逻注释和整理证据，没有改变出生/循环/条件刷怪行为；
位置、视野与官服运行状态的差异见[空间审计](../../validation/scene-placement-spatial-audit.md)。
按用户要求，本批完成后暂停持续研究，不自动开始下一批；实机结果尚未登记通过。
