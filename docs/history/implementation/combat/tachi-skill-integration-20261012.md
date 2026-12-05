# 太刀技能整类接入

日期：2026-10-12。按用户“开始接入太刀全部的技能”实施；此前实机拒绝见[故障定位](tachi-skill-refusals-20261012.md)。本批完成源码接线与静态资料能力检查，并按后续“部署一下吧，我去测试看看”授权于20:39更新运行副本；未执行模块回归、联测或实机验收。

## 接入范围与状态

当前规范库按职业掩码1024、kind2/18查得26条定义，覆盖舞翔闪、飞燕返、斩击魂、暗牙突、居合斩、煌龙闪、一瞬千斩、刀语、我流．乱舞太刀及进阶/变体定义。沿根效果、1081/1082/1084/7002/7004/2215子边和蓄力参数展开49个效果。以生产Catalog读取这些记录，26条技能均映射成功，49个效果均无宏编译缺口。

“无编译缺口”不代表全部实机可释放。学习等级、服务端登记、武器归属、目标、状态、技能专精和变体授予继续使用公共资格；没有自动授予隐藏变体、指定技能成功白名单或样本数值回退。实机故障、候选业务规则与静态覆盖分别登记。

## 已接线

- 职业selector7/key0增加斩魂，资源上限100；数值归属于同一场景效果Runtime的精确角色incarnation。施法准入和耗材接纳完成后进入OnCast候选阶段，爆发form3期间停止普通正增加。
- 3025支持正/负delta、form3正增加抑制和耗尽时按类型范围清理；2136的完整非模型变身子族负责form位。资源、形态、周期、End子效果在同一分离提案中提交；新的资源/被动标记写入使用Owner副本，预约重基比较包含这些状态，避免持久提案丢失或覆盖资源变化。
- 斩击魂使用真实零冷却；Timing和Domain均允许显式0，仍保留独立原始列10施法门。空魂拒绝、再次使用关闭形态及爆发结束清理走公共生命周期。乱舞的爆发资格在Domain重验；其高位flag与当前描述构成本地候选分类，未声称该flag的完整官方业务已还原。
- 居合斩的flag0x400000000、当前准备动作、warning tenths和Variables key2/3接通公共准备/动作入口。半蓄、全蓄分别添加当前定义的51284/51285，松开提前开始实际出招；两个效果同时存在时技能组增伤相加。正常完成、取消及故障退出共用清理入口，不把永久蓄力效果留在角色上。

清理未能提交时保留场景内待办和250ms重试截止时间，并阻止该角色的新资源施法；后续复用同一移除/回滚入口。重试不重做已提交的施法或耗材接纳，角色离场后移除待办。
- 技能组2202/2204/2206/2208接入公共属性快照，分别供伤害、冷却、爆伤与范围消费者使用；2215作为活跃效果持有的命中子效果，在同一分离命中执行中处理，保留目标/施法者及后续1081参与者交换。
- 2180复用已有穿透投影；2086分离速度冷却额外桶与闪躲机率额外桶；2142补物理0的输出伤害/爆击渠道。2059仅开放当前参数完整的selector0子族，按当前描述实现物理受伤百分比候选；其他selector继续拒绝，未将已撤回的V15旧2050对应重新当作证据。
- 1821接入按正/负效果类别、概率、数量和可选类型范围的随机驱散；3101/3102只开放完整的无HP/其他控制参数类型条件，其他参数返回明确缺口。无实例所有权的外部效果不假装可驱散或可按类型判断。
- 修正公共7002阶段：V15的End命令在到期/移除撤销后执行，7004保留添加阶段。斩击魂的清理子效果不会在开启时立即清掉刚添加的爆发效果。跨职业使用这两个宏的时序变化列入集中测试。
- 主武器/冒险之路已完整编译的被动来源，为条件执行提供独立只读标记；不伪造一个战斗Buff、不重复加属性，也不把该标记混进普通施法Formula来源快照。太刀中心的2202因此可与原2114/2210公共投影共同生效。

主要位置：`Hosting/PlayerSkillProfessionHooks.cs`、`ZoneSession.cs`及准备/冒险之路分部；`Domain/CandidateCombatEffectRuntime.Profession.cs`、`SharedScenePlayerProfession.cs`、`SharedScenePlayerSkillCharge.cs`及共用效果/技能/属性消费者；`Persistence/ClientData/ClientEffect*`；资源/形态由现有Protocol和ZoneSceneRuntime发布。

## 当前Impact证据

模块`game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，imagebase`0x140000000`。资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

当前资料只读使用`work/runtime/sqlite/impact_client_18_0_1_58.db`及现有ClientResourceCatalog/Catalog；C_Spell源SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。原字段已经具名，本批没有新确认SQL字段、资料迁移或业务库写入。

本轮在13336执行ida:check，并通过同端点server_health/py_eval确认模块与完整哈希：

| 当前消费者 | VA / RVA | 本批证据范围 |
| --- | --- | --- |
| 资源回调 | 0x14041DC20 / 0x41DC20 | mask0x400进入TachiTacticWnd/event1078，沿用已映射S8034双DWORD线格式 |
| 准备UI | 0x140437D50 / 0x437D50 | flag0x400000000读取消息准备tenths，进入castingbarwnd通道223；与selector8专属圣剑窗口区分 |
| 属性绝对回调 | 0x140415AE0 / 0x415AE0 | S57191字段40是float；原key17形态解释在[第二轮修复](tachi-live-followup-20261012.md)撤回，当前自身形态使用key13→actorData+60 |
| 前置判断 | 0x1403C1AE0 / 0x3C1AE0 | 已分页读取并保存；不把仅阅读到该函数当作所有特殊状态或高位flag的完整语义证明 |

资料与原件位于`work/exports/tachi-skills-20261012/`，包括`current-resource-evidence.json`、`full-graph.json`、`impact-identity.json`、`impact-class-resource.json`、`impact-preparation-ui.json`、`impact-actor-properties.json`及前置判断分页。JSON仅是本轮证据归档，不是并行运行资料来源。

## V15参考，独立标明

模块`ZoneServer`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，imagebase`0x400000`。先检查13338，再同端点核对实际模块和输入哈希。下列算法是V15候选参考，不能作为Impact协议、内存布局或ID证据。

| 调用链 | VA / RVA | 候选行为 |
| --- | --- | --- |
| OnCast → GetGrudge | 0xA9DD20 / 0x69DD20 | selector7，key0首值加入斩魂，非form4，通知mask1024 |
| Grudge Init / Execute | 0xB05970 / 0x705970；0xB057F0 / 0x7057F0 | 非零delta、双边clamp、类型范围清理及form抑制 |
| AttrForm Init / Execute / RollBack | 0xAD0DE0 / 0x6D0DE0；0xAD0C10 / 0x6D0C10；0xAD0B00 / 0x6D0B00 | form序号→bit，添加和撤销；旧端通知key14不复用 |
| BlastCharge → AddSelfChargeEffect / RemoveSelfChargeEffect | 0x5ECA80 / 0x1ECA80；0xA9FE00 / 0x69FE00；0xA9D670 / 0x69D670 | 提前出招，按charge索引查key2/3，添加永久自身效果后在施法结束清理 |
| SpellGroupData Init / Execute | 0xB32B20 / 0x732B20；0xB32690 / 0x732690 | kinds1/9/10/12的有符号整值累加与回滚 |
| SpellGroupEnchant | 0xB32960 / 0x732960；0xB32060 / 0x732060 | 组、子效果及duration登记；命中执行采用同一当前效果图 |
| EnchantCheckByType | 0xAFC360 / 0x6FC360 | 类型存在/不存在分支；本批没有开放未映射HP控制 |
| EnchantKillRandom | 0xAFE1C0 / 0x6FE1C0 | 实例集合、类别、保护标志、概率、随机数量；反编译失败后同端点汇编补证 |

Decode的阶段/类型片段另见本轮`v15-phase-cases.json`与`v15-macro-cases.json`：7002@0x8BB0DB写End流+0x420、7004@0x8BAF57写Start流+0x2C0；2202/2204/2206/2208分别写kind1/10/9/12；2136在p1非零时另有Transform，本批拒绝该未接入分支。Add/RemoveSelfChargeEffect同样保留反编译失败，并以完整汇编补证，没有换端点或直接读IDB。

状态机候选：普通技能准入后加魂→命中/子效果额外加魂→自身爆发设置form3并安装效果→周期扣魂→0时撤销form及End清理；居合斩准备→半蓄添加key2→全蓄追加key3→松开/满蓄出招→结束/取消统一移除两组临时效果。周期是否需要延迟补执行、准备达到满值后自动释放的实机表现，以及当前2059 selector0候选，均待实机差异核对。

## 验证与跨模块记录

- 必要生产增量编译通过，0警告/0错误；修改文件server:reuse:check通过31个文件，未做全量或database检查（本批未迁移字段）。
- 故障所需的只读能力定位工具位于忽略的`work/tmp/tachi-inspect/`，引用生产程序集，结果`work/exports/tachi-skills-20261012/current-capabilities-final.log`：Definitions=26、graph=49、无映射/宏编译缺口。它不是服务端回归或真实施法成功测试。
- 保留共享文件同期领域/接力改动，修正其中CandidateCombatEffectApplication的保存标志拼写为实际PersistSelfEffect，并再次增量编译；未代其他模块宣布功能验收。
- 未编译/运行测试项目，未启动全量检查、联测、并发、故障注入、备份或迁移，未停止/重启运行服。

待集中测试：九项基础技能与实际登记的进阶技能；至少两个selector7样本与非太刀归属拒绝；主/副武器额外加魂差异、100上限、爆发期间正增加抑制、逐周期耗尽及提前关闭；零冷却与独立门；乱舞爆发条件、叠层及结束；居合斩短按/半蓄/满蓄/移动取消/死亡/断连和增益清理；主武器中心替换50690与条件额外5魂；2215命中子链及冷却/范围修饰；多人资源/形态可见性；7002公共End对圣剑、手里剑及怪物效果的直接影响；2059物理受伤候选和2086闪躲额外值；职业切换期间资源注册/清理。均未宣布通过。

## 20:39部署记录

复用20:28:31最新完整增量构建（晚于本批源码修改），执行`uv run --frozen task server:deploy`；旧PID42228正常排空停服，完整复制构建与依赖并逐文件核对哈希，启动PID33276。运行程序集SHA-256为`C35AA5678CD5CD15CC376D15DC0E2FDE5841C557311ED936C383F282EFBF034F`，与构建一致；6545–6548均由新进程监听，健康状态ready。日志：`work/logs/20261012/local-server-203908-382.out.log`及同名err.log。未重复编译、迁移或运行回归；用户实机测试待反馈。

## 20:44实机故障与后续修复

用户反馈最后一招断开、位移方向错误、1.5秒内连续释放无效。PID33276日志确认：20:44:35收到C41097后，`SkillCastPackets.TargetAction`因零冷却抛`ArgumentOutOfRangeException(castId)`，沿Started/RefreshAsync退出连接；不是网络超时。20:44:29/31技能52407还被目标52406的`source-spell-modifier-consumer-unavailable`拒绝；20:44:15/22居合斩结束出现`skill-charge-cleanup-rejected`。

按公共能力修复，未加技能成功例外：

- S16863允许已资格化的0冷却，继续保留cast/actor/action及坐标检查。0在客户端使用原始冷却计算路径，不编造正冷却。
- 冷却按既有[V15冷却证据](../../research/v15/v15-cast-cooldown-reconstruction.md)0x97EC00末尾`max(0,lroundf(...))`补下限。当前51281的2204(group52404,-100)不再因结果为负而被拒；当前资格化冷却为0时不受此前的正冷却截止时间阻止，公共独立施法门和未结束的施法仍检查。51281/51282分别保留当前资料的15/80 tenths生命周期，不硬编码窗口。
- 玩家保留最近接纳的移动方向，停止输入不清掉方向；准入的目标施法更新朝向到目标。固定距离位移使用此方向，替换停下后永远(0,-1)的回退。当前52404的1809参数21/2/70因此沿目标方向突刺。该方案属于本地朝向候选，未臆测C46982 Heading的数值单位；画面与碰撞仍待实机。
- 蓄力效果添加/移除/重试在已持有场景门、已推进时间的路径中不再次UpdateActors，避免准备后的提案因重复推进效果时钟或递归清理失效。仍保留提交拒绝、待办和阻止新资源施法机制。
- 普通目标资格检查允许已编译控制产生的隐藏AntiStun命令，其不含技能等级/持续时间生产者；源角色检查保持原限制。未绕过未知宏、属性快照及实例归属检查。

必要服务端增量编译0警告/错误，9个修改文件reuse通过。首次编译撞上同期召唤模块的5个未完成接口引用；再次读取时该模块已自行更新，保留其改动后编译通过。最小故障定位工具直接引用生产程序集，`work/exports/tachi-skills-20261012/fault-probes-2044.log`确认零冷却39字节发包成功、当前52406目标资格成功；26定义/49效果结构覆盖仍无缺口。未编译测试项目或执行模块回归。位移、窗口连续出招、蓄力取消/结束与8秒窗口冷却仍待实机及集中测试，未宣布通过。

20:52按持续实机修复流程执行server:deploy，完整构建与依赖复制到新运行副本，PID24764，SHA-256 `AE8F73D0471268894FDB7EE8669D3645E0CFED49917722C247869940FDEC4478`。启动日志`work/logs/20261012/local-server-205246-470.out.log`及同名err.log；6545–6548均由新进程监听，health ready。
