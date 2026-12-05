# 模型规范入库与普通攻击责任收敛：B17

> 2026-10-09 文档校正：本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续[B18显式动作](../combat/ordinary-explicit-actions-b18-20261009.md)、[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)及[B26玩家动作回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。

日期：2026-10-09。目标继续active。本批将已确认的8份当前KFM原始资源及实际NIF/Motion映射补入唯一规范SQLite，
修正未归档文件名与已确认静态映射的资格表达，并明确普通AI不需要凭空构造S45144效果资源。
动态动作家族、完整自动攻击、事件生成器、复杂交互和实机验收仍未完成。

## 当前证据与V15候选

当前Impact模块`game.bin`，imagebase`0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
packageindex SHA-256`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
模型原件/当前MCP链复用[B16模型研究](model-ordinary-action-family-b16-20261009.md)，
本轮新13336 stage分别核实际模块/hash后读取
[B17动态动作](model-ordinary-action-family-b17-20261009.md)、
[独立补充](model-ordinary-action-family-followup-b17-20261009.md)和
[当前结果资源](../combat/ordinary-result-resources-b17-20261009.md)。原件与失败项分别登记于各批独立索引。

V15 ZoneServer单独13338/hash
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，imagebase`0x400000`，
fresh preflight后研究[普通攻击通知](../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)。
旧版算法/掩码/绝对HP通知只作业务候选，当前布局、ID、资料和字段来自当前Impact。

## 规范库与读取接口

当前唯一库`work/runtime/sqlite/impact_client_18_0_1_58.db`，核心schema5加可选模型扩展1。
只新增`model_resource_metadata`、`model_resource_fields`、`model_resources`三个表，全部AUTOINCREMENT。
既有1,166份文本/场景来源、206数据布局、975场景、989地图关联、1,157,155原始记录完整保留。
模型资源单独计8份，保留完整payload和原始NFS provenance，不把它们称八个资料表。

| KFM原始资源 | 字节内实际NIF basename/Motion key | 当前生成怪物布置覆盖 |
| --- | --- | --- |
| biology/m021.kfm | M021.nif / m021 | 8 |
| biology/m025.kfm | M025.nif / m025 | 5 |
| biology/m030.kfm | M030.nif / m030 | 6 |
| biology/m035.kfm | M035.nif / m035 | 10 |
| biology/m067.kfm | M067.nif / m067 | 6 |
| biology/m208.kfm | M208.nif / m208 | 9 |
| biology/m316.kfm | M316.nif / m316 | 3 |
| biology/n419.kfm | N419.nif / n419 | 6 |

当前parser只支持确证的header`2.2.0.0b\n`、endian1、byte37 signed长度和byte41 NIF字符串。
严格限定非空、边界内、printable ASCII及非空NIF basename；不猜其他KFM版本，不声称已解析动画注册表。
Native实际路径为Tool+32 NIF→getter044710→EC37F0→EC4D60 basename→238E00 ASCII lower。
因此已归档模型使用字节内真实NIF，不再把KFM stem当实际来源。
未归档模型保留`StaticModelLinkConfirmed=false`及候选解释；归档模型也明确live加载/动态family尚未qualified。

实现：`ClientKfmResources.cs`负责当前前缀、原始virtual path/hash绑定、扩展字典与hash校验、不可变来源和原子发布；
`ClientResourceCatalog`提供hash-checked只读模型查询；`ClientMotionCatalog`和`BiologyMotionDefinition`
携带实际来源与静态确认状态；`ClientResourceImporter`全量重建保留并验证扩展、模型ID和已预留自增序列。
独立运行输入仍来自canonical DB，不读取work JSON或硬编码8份映射表作为业务定义。

`client:models:import`的manifest loader核对已登记snapshot与安装game/index，逐项核对包索引、文件名hash/bucket、
完整容器hash和解压原字节。公开Publish入口同时检查virtual path/resource hash，避免绕过CLI的调用者带入假绑定。
Payload先复制为受控archive，再事务写临时原库复制；完整读回、integrity、FK、原库fingerprint通过才File.Replace。
既有source的bytes/identity/provenance不允许覆盖；同输入重跑Added0且canonical完整SHA保持。
离线要求由实际进程/连接核对落实，不只凭没有SQLite sidecar。

改前canonical SHA-256`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`；
历史回滚归档`work/database/reference-backups/impact_client_18_0_1_58-before-b17.db`同hash，非运行来源。
改后canonical SHA-256`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
`canonical-before/after.json`独立比对214项核心表记录（含过滤扩展entries后的sqlite_sequence）：
每项row、字段字典、payload hash、原始id与core sequence完全一致。

## 普通AI消息责任

当前Field40通过真实manager/vptr/virtual864/holder loader明确指向`C_Enchant.ini`与`C_ItemMallEnchant.ini`共享树。
两来源实际有72,086个互不重叠的正signed32主键。缺key返回fallback槽，ctor该槽null；不制造零号效果。
官服八条51245是“狂怒霸气LV4”效果tick，不能改称普通攻击证据。
S45144 key0本身改变客户端HP，仍不能和S53742重复发同一增量。

V15已读普通AI起手A80974发totalDamage/result/正motion；DelayCut到期943A70重新判目标/alive、GetHurt、
HP属性与每cut FFFF直接结果，随后KilledBy。每cut都有直接结果，没有另一个统一结束包。
普通链无需合成Field40或效果向量。当前正常普通命令结束调用no-op并析构，Force只在特定flush/积压责任下表现amount，
不能指望起手amount在正常动画结束时自动显示/扣血。

可以在当前已映射S53742 HP与S219直接结果上接V15候选，明确飘字amount与actual HP delta不同（含overkill），
当前raw1/3/8消费者表现已核而生产flags仍是候选；raw4死亡含义未完成，不据此代替权威death transition。
多个连接分别协调HP发布，现有own-player/biology资格不扩张为任意其他玩家正ID同步。
旧普通首cut还带XYZ distance/DefaultFlySpeed的flight偏移；现pure近战timing没有该offset，
应保留本地无flight候选边界，不能说完整复刻旧首deadline。

动态动作family仍hold。本轮闭合ordinary command/event/render真实链、manager0x80写入及actor+40 component创建，
没有确证普通0x10正向writer；初始化0、其他actor vptr或“没找到”都不提升为所有普通实例的base family。
不统一硬编码1020，不从缺1220/1320推fallback。

## 验证、运行与RMI对比

新增1组有意义的KFM回归：不同KFM/NIF名称、当前prefix边界、身份/来源篡改、path/hash错绑、sidecar、
重复导入字节不变、完整重建保留ID/高自增序列、只读性和stored derived字段篡改拒绝。
首轮发现synthetic Motion夹具没有19列KEY_Table导致来源资格失败，修正夹具后通过；
工具CLI局部version变量重名编译失败后修正，最终工具build0、全库verify0、统一check0、71组PASS且canonical未SKIP。
Root和两位peer独立复核；公开API path/hash建议已落实，实际core fingerprint补充测试组的全表保留覆盖。

新5分钟场景audit与B16逐行比对，只移除新增模型metadata/静态确认解释后完全相同：
391生成、68延后、338静态、42AI；53怪物静态模型映射确认，47 base timeline/44 hit cut仍未冒充自动攻击资格。
158/159生成抑制、411/432与412/433初始状态差异仍保持，任务/活动状态机尚未完整。

RMI最新`comparison-v8`只升级当前Field40来源注释；旧v7保存。
V15 Zone scoped1212、PC863(356 C2S/507 S2C)；Impact1140(Login9/World139/Zone992，1129唯一wire)。
PC crosswalk仍11已确认业务、46业务候选、769顺序候选、37未对应；106/1140有注释。
不把同形body、旧mask或Field40类型确认算新增跨版本anchor。

本批运行、逐文件hash、完整check与证据索引最终事实集中于
`work/exports/18.0.1.58_21b311448cd9/model-kfm-canonical-b17-20261009/batch-final-validation.json`。
本批没有game/launcher实机验收；health和TCP回归只证明本地服务与明确子集。
后续优先：当前KFM实际动作资格/动态family与普通发布调度，随后任务/活动生成生命周期、复杂对话/商店与实机验收。
