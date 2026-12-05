# B19 玩家普通请求、进攻快照与生成事件边界

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](four-request-chain-b23-20261009.md)及[B28战斗修复](combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

本批已把当前玩家普通请求从技能请求中分离，并接入已确认的进攻缓存字段。
普通攻击C31053严格解析目标/Mode；当前所有Mode仍拒绝，不制造伤害、仇恨或资源提交。
共享场景进攻缓存独立修订，现有普通怪→玩家自动候选保持其防御／闪躲资格。
任务/活动生成新读到了Zone登记数量回包，但启停和条件动作仍依赖未提供的Mission消费者。

## 样本与证据

当前`game.bin` 18.0.1.58，base`0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
V15 `ZoneServer`，base`0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
参考包`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
分别先预检13336/13338，再通过规定MCP核实际模块、base、完整输入哈希；没有使用其他IDA会话或猜Mission端口。

规范资料库保持SHA-256`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
新定向SQL均先核dataset/source/layout/dictionary，再按原client_key只读查询；不写资料库或新增运行资料副本。

| 分项 | 当前已确认／已接入 | 保留边界 |
| --- | --- | --- |
| 玩家普通请求 | Zone ordinal5/C31053，u32目标+u8 Mode；真实点击→普通命令→sender→writer；独立strict parser和拒绝route | mode1业务未闭合，mode2可非零目标；通用S1978没有已读C31053专用清锁／文字分支 |
| 玩家进攻缓存 | 两武器伤害、暴击、速度、爆伤／命中／治疗float原位；class4 level1本地资格；共享不可变快照和独立修订 | 武器值选择、最终装备／效果、HitRateExt、武器范围／攻速／动作、耐久参数未完成 |
| V15玩家攻击 | 严格`>`命中／暴击，独立0.8请求冷却、玩家专用物理重载、武器vector第一项、miss也可能扣耐久 | 当前目标Dodge未映射，不反向套怪物公式，不把未知值默认0 |
| 生成器回包 | 已登记实体按handle统计，HP不参与；251项分批并最终回包；text生成命令仍发Mission | 不等于当前Event_If_Monster活怪计数或Reborn模式启停 |
| NPC10218 | 原col50六段；Variable21/物品30607/事件825完整链保留；825不是C_Mission原键 | 整条件选项继续暂缓，不先扣物再省略事件；问候和无条件Talk/Shop沿用 |

## 调用链与实施

当前请求的注册、构造、实际对象/vptr和writer见
[当前请求研究](player-ordinary-request-b19-20261009.md)与[当前协议](../../snapshots/20261016/protocols/ordinary-player-attack.18.0.1.58.md)。
`CombatRequests`独立解析C31053/C59811，两者都不携带权威伤害。
`ZoneSession`scene-ready后解析普通请求并发送通用拒绝；当前不创建玩家攻击计划。
原生mode2没有被限定target0，其他byte也保留原值用于后续准入，未知模式不赋予资格。

进攻缓存完整字段／控件／文本／位宽／S8825映射见
[当前属性报告](../character/player-offensive-attributes-b19-20261009.md)。
`PlayerOffensiveCacheSnapshot`保存u32原值与三项float32 bits，并显式校验signed可用范围及来源。
`RegisterPlayer`绑定当前lease；持久化成功后在同一world gate更新profile-derived快照。
HP-only回执与相等属性不增修订；进攻更新不改变防御修订，防御更新不改变进攻修订。
不支持等级删除基线资格，新的登录不继承旧lease快照。

[V15玩家专用报告](../../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md)记录旧入口
`764600→57C370→9C6390→9899D0→56A2D0→646660→9E6A80→9441F0`、完整汇编和伪码。
低等级也不能自动等价空效果：真实主武器和最终目标Dodge仍是当前接入前置。
本批没有实现或启用玩家伤害计算器，没有把速度rating当时间，也没有沿用怪物动作1020/1120。

任务/活动边界见[Zone回包与对白报告](../quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md)。
`824C70→A4CCA0→MonsterServerMonsterReport`是登记数量，死亡待清理实体仍可计数。
Set/Remove/Detail三个文本入口仍转发Mission，不能填补当前场景宏5/6、7/8。
现QuestEngine没有生产原生handler且要求Mission30列/四phase；不能把NPC六段对白改称任务825。
原NPC出生初始资格和生成阶段保持；没有硬编码互换411/432，也没有绕过条件启用158/159。

## 验证和交付边界

新增回归覆盖原始字段资格／位值／独立修订与既有怪物cut兼容。
普通请求codec检查缺字节／尾随字节、u32高位和所有mode保存；NPC TCP fixture检查
0/1/2/255拒绝后玩家与NPC HP、缓存、运动、journal、库存保持，合法菜单仍可打开商店。
这些是本地自动验证，不能证明客户端普通攻击成功或已停止重试。

最终`uv run --frozen task check`退出0，75组服务端回归全部PASS，canonical未SKIP；
日志`work/logs/20261009/player-ordinary-b19-check.log`，源代码随后未变。
新五分钟scene审计JSON与B18逐字节相同：391生成、68暂缓、338静态、42普通AI、32自动候选，
type2/3移动0，158/159初始抑制保持。RMI两个生成入口退出0，v10和独立复核通过，旧v9文件保持。

刷新前核旧PID39016准确DLL、ready、0个Established且无game/launcher/GM；按现有任务入口仅停该服，
新独立PID40332已核ready、6545–6548监听、stderr空、0连接。
运行/构建DLL同为`065294f89999a00a72555b34ded5a5d95afd813ed13b670ed1fc8278992a5271`，
独立DLL位于`work/runtime/server/79c152ba066243ce87d840f1be9c7b98/Impact.Server.dll`。
ready/TCP/离线审计不等于原生客户端验收。

本批最终统一检查、地图审计、RMI、运行DLL与逐文件证据哈希登记到
`work/exports/18.0.1.58_21b311448cd9/player-ordinary-attack-b19-20261009/batch-final-validation.json`。
B18最终清单及PID39016保留为历史基线，不能替代本批事实。
没有客户端画面，木箱／土堆位置、任务活动阶段、追击／战斗动画、NPC对白和商店界面仍待实机；
完整普通／技能战斗、生成器启停／补刷及复杂交互没有全部完成，持续目标保持active。
