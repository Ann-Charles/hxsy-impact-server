# README 阶段记录归档（2026-10-09）

2026-10-09 文档整理前的入口内容归档。正文保留各阶段原有表述，
其中的“当前”、PID、哈希、数量、暂停状态及检查结果均属于原记录上下文。
查阅现有支持范围请从[当前状态](../../snapshots/20261016/project/status.md)进入；目录规则以[目录规划](../../snapshots/20261016/project/layout.md)为准。
本归档用于追溯，不继续追加新状态。原 README 的相对链接已按归档位置调整。

巡逻已接入mode0..6：顺序循环、往返、单程停止和尾点重试，mode4移动无敌走完后解除。
当前S002巡逻与普通AI为53处，NPC/物件保持静态；事件和联动物件执行仍有独立缺口，实机待验。
见[全模式巡逻接入](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)。

快捷栏C28526已接入按角色逐格SQLite保存，入场C32821/S42299恢复完整四栏八格；
快捷栏锁定开关由客户端`client.ini`的`ShortcutLock`保存，两者分开。
实机重登待验，协议与证据见[快捷栏保存](../../snapshots/20261016/protocols/hotbars.18.0.1.58.md)。

范围：Aura Kingdom Impact（源神启动）。工作区已有本地服务端原型，已定位客户端 NPC、物品、任务、地图、源神数据并建立独立资料库。现有工程使用 **C# / .NET 8** 和 **Microsoft.Data.Sqlite / SQLite**；Python 环境只用于项目辅助工具。

游戏静态资料的查询、分析和服务端实现优先读取当前版本的本地资源数据库；缺少资料或语义证据时再检查同版本原始资源。读取顺序与接口约定见 [客户端资料库](../../snapshots/20261016/project/client-reference-database.md)。

装备强化已接入Zone C64136的kind7加工请求：单次/批量、潜力保底、扣卷/金币、绑定及实例持久化同事务提交。
本地概率、潜力、费用和倍率放在业务SQLite配置表，每2秒校验并热加载内存快照；原生结果/拒绝与权威格位同步已实现，实机待验。
初次启用需重启服务端，之后使用`uv run --frozen task strengthening:config -- show`查看或修改规则。
配置及支持范围见[装备强化实现](../../snapshots/20261016/project/equipment-strengthening.md)，协议证据见[强化协议](../../snapshots/20261016/protocols/equipment-strengthening.md)。

普通NPC商店购买已接当前商品过滤、品质4武器、药水/品质2身体时装及品质0普通武器/防具创建。
各店复用资料驱动的购买流程，金币与背包同事务，装备品质/词条保存后重连不重新随机。
P0首批新增1211个跨店商品项，普通入口可买店17→50家；三家代表店34种商品的购买/回包、
连续购买、满包回滚与重连定向验证通过。共用运行副本待总负责人集中集成，Impact实机待验。
全部515店分级、剩余饰品/其他品质/币种/条件范围见
[NPC商店P0/P1/P2](../../implementation/items/npc-shop-priorities-p0-20261009.md)。

NPC10209药水店购买失败已补药水和品质2身体时装创建：药水按数量入包/合并，
时装保留品质2及耐久30/30；八项商品的原生购买、重登入包和满包回滚检查已通过。
当前运行副本已核包含修复，实机复测待验，见[药水与时装购买B29](../../implementation/items/npc-potion-costume-purchase-b29-20261009.md)。

B26针对实机反馈补活动出生、离线位置和已购买武器战斗链：S002已盘点的16组活动默认关闭，
状态与UTC时窗每2秒热读；角色位置保存已确认的SourceXY，并在重登恢复同一地图与实例。
真实品质斧的四词条贡献已接入，当前body2斧动作没有hit时按V15选择同模型默认1020及其完整时序；
普攻和狂斩51501的TCP链已通过，其他技能仍按各自移植范围记录。
本轮实现、验证与运行更新见[场景、位置与战斗B26](../../implementation/combat/live-scene-position-combat-fixes-b26-20261009.md)。
随后B27从实机转储确认重登入场耐久100/最大耐久0导致整数除零；已修正创建和历史实例补正，
详情见[入场耐久崩溃](../../research/impact/client-entry-durability-crash-b27-20261009.md)，当前客户端效果待再次重登确认。

B28已补怪物原生死亡状态与尸体窗口、横扫斩51502的完整三个动作节点和多目标伤害，
以及技能失败后的原生界面刷新。受影响短检及加密TCP链通过，画面待复测；
敌对鼠标的具体阻断分支仍待定位，见[战斗实机修正B28](../../implementation/combat/combat-live-fixes-b28-20261009.md)。

B29确认垂耳羚羊布置140因巡逻模式未接入，被错误禁止玩家受伤；
玩家战斗属性及模型半径现与普通AI执行资格分离，见
[垂耳羚羊受伤资格](../../implementation/scene/antelope-combat-qualification-b29-20261009.md)。

当前21种武器职业的普通/类型18技能及主、副武学习等级已从规范资料库整理，见
[职业技能目录](../../research/impact/profession-skill-catalog.md)。当前双手斧一级角色入场登记
狂斩、横扫斩及四项官服共用技能，合计6项；需要重登触发下发，实机技能面板待验收。
登记与施法资格分别记录。B23已接通一级双手斧狂斩51501的明确子链：真实主武资格、
起手与冷却、首次hit耐久、公式伤害、HP/仇恨/死亡，以及怒气定时、档位buff和第四档范围伤害。
怒气和效果业务沿用已读清的V15函数链，当前Impact只提供协议、字段、ID、资料与动作适配；
横扫斩51502的基础范围链已在B28接入；满足烙印条件的复杂子效果仍待接入，全部待实机。
见[四条请求链B23汇总](../../implementation/combat/four-request-chain-b23-20261009.md)、
[技能效果与怒气](../../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md)及
[初始技能下发](../../implementation/character/player-initial-skills.md)。

商城已接入当前资料库的商城模板及中文表：14,507种有效道具，支持分批目录、购买扣款和领取入包。
默认每份50测试点数，价格与新品展示数量可由`work/runtime/item-mall.local.json`设置，
模板和游戏属性均从资料库读取；详见[商城资料库接入](../../implementation/items/item-mall-database.md)。
目录按时装坐骑、源神相关、装备强化、其他道具、时装染色、特殊、商品进化及子页签分类；
新品上架只保留少量展示，见[商城分类](../../implementation/items/item-mall-categories.md)。

物品使用按资料库的使用条件、效果 ID 和共享冷却解析，代码按效果类型复用处理器，
不逐个物品 ID 编写行为。首批支持固定数值的持续 HP 回复；扣物、冷却和恢复进度原子保存，
未知效果拒绝且不扣物。实机右键使用及冷却界面待验收，见[物品使用数据](../../implementation/items/item-use-data.md)
与[使用协议](../../snapshots/20261016/protocols/item-use.md)。
持续效果现接入 buff 添加、刷新、到期移除和重登剩余时间同步；实际 HP 恢复另发送原生绿色数字表现消息。
图标、倒计时与飘字的实机表现待验收，见[buff协议](../../snapshots/20261016/protocols/buffs.md)与
[回血表现](../../implementation/combat/healing-presentation.md)。
药水实机验收步骤已记录在[物品使用协议](../../snapshots/20261016/protocols/item-use.md)，按用户安排留到晚点测试。
时装穿脱现按资料库中的类型与装备部位解析group1及真实格位，支持拖拽、自动穿戴、
占槽换装、右键找空背包格卸下及重登保存，并核对体型、等级与已确认的武器职业条件。
既有成功移动确认负责刷新自身模型；具体模型显示仍待实机确认，见
[时装穿脱](../../implementation/items/costume-equipment.md)。
首次入城闪退已按转储和MCP定位为时装组缺少原生group7展示依赖，现已在初始化消息补齐；
统一检查通过并重开本地服/游戏，真实入城复测待确认，见[入城闪退修正](../../research/impact/client-town-crash-20261008.md)。
已分析 RMI 的注解表保存在 [RMI语义标记](../../../protocols/rmi-semantics.18.0.1.58.json)，
按注册层和消息编号查询，并区分线格式、语义、实现及实机状态。
`task rmi:annotate -- --map <原始RMI映射JSON> --catalog <注解JSON> --output <work/exports中的新CSV>`
生成带标记的完整1140项表；未知项继续标为未注解，不改原始工厂映射。

V15与当前Impact的[全量RMI对照](../../research/v15/v15-impact-rmi-comparison-20261009.md)
已统计五张旧端网络表1212项，当前客户端1140项；同口径的场景消息为V15 PC863与Impact Zone992。
当前方向已全量复核；comparison-v11有12项业务对应、46项业务候选、768项条件结构候选与37项未映射，注解107项。
v11补当前ShopWnd条件展示价字段；v10普通攻击锚点及更早原件保持。
`task rmi:compare`生成完整查询表，候选顺序不用于生产协议ID、字段或命名。

2026-10-09持续目标扩大为全量RMI归类、比对进度百分比及逐项业务适配。
登记清单、业务对应、线格式、本地处理子集和实机证据分别统计，顺序候选不计完成移植；
当前1212项是V15 ZoneServer五张网络表的口径，后续继续补MissionServer等实际接口。
已读旧端业务采用C#实现，当前消息、结构和资料仍以Impact客户端为准。
可复算的[RMI进度台账](../../research/impact/rmi-migration-progress-20261009-b23.md)已保留1140项当前消息和1212项旧端登记。
`task rmi:progress`生成各项身份、分类候选、处理scope及独立百分比，输出使用新的work目录以保留历史。

2026-10-09用户调整移植流程：1140项保持全量登记，优先逐项移植V15已支持的业务链路，完成后确认模块归属；
V15已读逻辑优先复用、当前结构独立适配，单项做编译及必要短检查后尽快实机试用。
当前版本确认新增的功能低优先级记录、后续补全；未找到V15对应先标待判定，旧功能的新字段适配仍优先。
模块负责人只做本模块必要编译和定向验证，跨模块事项通过已有任务聊天联系对应负责人；
全量本地回归由“逆向总负责人”在阶段收口或提交前统一安排，不在每个模块完成后自行执行。
拒绝占位与成功接入、待实机与已验收分别记录。
具体规则见[移植期执行约定](../../snapshots/20261016/project/server-reference-policy.md)。RMI界面完成后用户已恢复迁移，
优先走通现有全拒绝业务，按请求、状态变更、关联回包与客户端消费的完整链路推进。

B23已将四条原全拒绝请求改为具有真实成功子链：C56923普通金币商店购买、
C5016即时个人货币物品的数量使用、C31053普通攻击/取消，以及C59811狂斩51501。
普通攻击支持已资格的无有效主武动作与真实主手斧，强化2085/2091贡献和Fury共同重算；
未知装备效果保留缺口，不按空效果结算。每项的请求、事务、通知、当前资料与V15参考
分别登记，不能将四个成功子链算成四项全部家族完成；支持范围见
[本轮链路汇总](../../implementation/combat/four-request-chain-b23-20261009.md)。
本轮必要短检已完成，阶段最终统一检查由主流程收口，当前尚未登记全量通过或实机验收。

RMI查看界面已加入本地GM网站：`uv run --frozen task gm:start`后访问
`http://127.0.0.1:6580/rmi.html`，支持1140项检索、分类／状态筛选、关联链路和源码／协议证据。
接入子集与实机状态分别展示，台账更新后可刷新读取；详见[GM工作台](../../snapshots/20261016/project/gm-console.md)。

B21已接入共享生成器数量／源槽／死亡补刷候选，首批完整资格为S002布置436：
一份定义生成3份独立演员，500ms死亡通知释放槽位后按资料补刷，使用新ID与新生时钟。
五分钟审计仍有391份定义／68份暂缓，实际393演员；38处物件和300处普通NPC保持静态。
范围散点、任务／活动事件及碰撞仍待适配，见[共享生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。

IDA 必须通过 MCP 访问：`http://127.0.0.1:13336/mcp`（端口 **13336**）。开始分析前检查连接；端口未开放或 MCP 不可用时，必须通知用户并停止依赖 IDA 的工作，不绕过 MCP。

用户授权的 V15 ZoneServer 基础业务参考使用独立 MCP 端口 **13338**：
`uv run --frozen task ida:check -- --port 13338`；查询同样显式传入端口并核对模块与完整输入哈希。
默认13336仍用于Impact，V15地址、消息编号和公式不直接视作当前版本证据。
实际施法、射程与伤害职责见[V15战斗代码研究](../../research/v15/v15-combat-server-authority.md)。
后续按模块还原旧端算法和状态机供C#实现参考，协议及数据结构按当前Impact客户端适配；
已明确的逻辑完成当前映射后可先接入，实机差异再调整，见
[服务端参考与适配约定](../../snapshots/20261016/project/server-reference-policy.md)。
当前源码与V15的逐模块差距见[实现差异审计](../../research/v15/v15-implementation-gap-audit-20261008.md)，
后续实际算法、状态机和事件消费者按[分批还原进度](server-reconstruction-progress.md)归档。

B05归档后的共享场景与战斗基础改造已实现：一个服务端实例共用实体、巡逻时钟、位置与HP，
连接只管理自己的视野和已发状态；药水事务成功后更新共享HP，内部伤害提交保证死亡转换一次。
当前怪物初始HP已读取规范库生物表第21列，受伤后视野重入保留共享现值；
S002459实体中26处缺值采用明确本地HP1，来源问题保留，见[生物HP接入](../../implementation/scene/biology-combat-data.md)。
普通生物等级已读取规范库第9列；通用技能结果编码已映射，普通技能仍原生拒绝，
最终攻防、技能公式和成功施法业务待映射，详见
[共享场景第一阶段](shared-scene-combat-foundation.md)。
当前目标模式/基础冷却及其缺口见[技能战斗字段](../../implementation/combat/skill-combat-data.md)；
参考端的[命中/防御参数](../../research/v15/v15-combat-rate-parameters-reconstruction.md)与
[属性伤害修正](../../research/v15/v15-attribute-damage-reconstruction.md)已补读，不计作成功战斗已接入。

B08已完成[位置分布审计](../../validation/scene-placement-spatial-audit.md)与
[当前巡逻资料边界](../../research/impact/impact-patrol-policy.md)：坐标覆盖全图，出生点附近的显示受视野限制。
2026-10-09恢复改造后，基础出生与移动资格已分开：S002编译391处、暂缓68处条件/未启用布置，
38物件和300普通NPC保持静态；B10普通巡逻改为42处独立状态，
按规范库AI候选步行/跑步基速与到点休息推进，完整目标只在切换时下发。
资料引用、逐槽控制、当前变速协议及实机边界见
[巡逻业务接入](../../implementation/scene/scene-patrol-business-adaptation-20261009.md)。
B11按当前AI类型、Biology类别/64位flags/范围和选定模型尺寸，接入42处普通怪的被动追击与返程候选；
实际伤害才创建本地仇恨，离场/死亡/旧登录租约清理目标，返程恢复保留源槽的巡逻。
到点、休息与死亡现在使用当前S44113 mode101原生止动，HP先同步、移动停止后再移除。
模型读取与算法来源、自动回归和实机边界见
[普通AI接入](../../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md)。
B11阶段在攻击范围内等待后续执行；后续候选计算和共享提交见下述B14，技能和导航仍待接入。
B12补入完成返程后的共享HP恢复候选，跳过恢复标志、死亡与未知返程能力独立校验；
当前生物原17/18/22提供typed间隔/攻击/防御候选输入，尚未用于定时扣血。
当前普通技能原列40已闭合到客户端两actor距离比较，职业资料接口保留目标模式、基础最大距离和未命名列41。
生成审计同时区分391实体与63处多数量布置的574候选容量；数量分配及死亡补刷仍需生成器消费者。
见[返程恢复](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md)、
[生物战斗输入](../../implementation/scene/biology-attack-defence-inputs-20261009.md)和
[当前目标距离](../../implementation/combat/ordinary-skill-target-distance-20261009.md)。
B13扩展当前生物原19/20/25/26，与17/18/22共同保留七项typed候选输入及空值、原键与来源；原24 DWORD保持未知。
当前Motion.ini与BiologyList.ini已接只读Catalog，53处type5布置均找到选定模型，
1020/1120各47处有基础timeline、44处可生成候选切片；3处无hit，另6处缺timeline。
用BiologyList的KFM文件基名关联Motion仍是资料关联候选，不证明实际动作资格。
独立候选攻速和切片已实现；53处当前等级均≤100的定向范围不代替未知高等级分母。
当前玩家最终Defence/Dodge和普通结果缓存仍缺，未开启自动扣血；共享攻击提交由下述B14补入，见
[B13接入](../../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md)、
[当前战斗属性](../../implementation/combat/ordinary-combat-attributes-20261009.md)与[模型动作资料](../../implementation/scene/model-motion-catalog-20261009.md)。
B14追加当前生物原14 WaveRaw/WasEmpty，与此前七项共同提供八项typed候选输入；
S002的53处普通type5布置涉及22个定义，原14均为精确空串，当前整数读取结果为0，空值来源保留。
独立普通怪→玩家命中/暴击/物理伤害计算器已按V15普通无效果分支实现，保留float32、随机边界和有符号宽度；
非零Wave、未知玩家最终Defence/Dodge或复杂目标资格明确拒绝，未据此开启自动伤害。
共享实例新增绑定incarnation与目标lease的攻击计划、按序deadline切片和取消校验；
CharacterCombatStore在SQLite事务内提交权威HP，成功后复用共享实际增量与死亡事件。
当前ZoneSceneRuntime集中发布自身HP，药水提交不再从ZoneSession第二次发送同一增量。
实现、候选边界与验证见[B14共享攻击接入](../../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md)
及[独立近战计算器](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md)。
当前玩家属性研究已排除TipForCompareWnd及高级加成/穿透输入，尚未闭合最终Defence/Dodge，
见[玩家战斗属性边界](../../implementation/character/player-combat-attributes-b14-20261009.md)。
本地落点(466.198,437.207)旁158/159已在生成前抑制；原BORN候选区域(515.188,298.706)
旁411/412和432/433仍只生成初始阶段，后续互换未执行。两处参照不可混同，
任务/活动生命周期、数量分配及补刷仍待接通，见[生成资格复核](../../implementation/scene/generator-eligibility-b13-20261009.md)。
B14已确认当前event宏分类、参数保存及born_area精确加载入口；参数枚举、事件执行和实际出生选择仍缺，
不能据parser切换411/432的启停阶段，见[当前事件消费边界](../../implementation/quests/scene-event-consumers-b14-20261009.md)。
B13归档时统一check退出0，64组server:test通过；历史副本PID41876核对ready、6545–6548监听、DLL一致且stderr空。
该阶段场景审计及运行证据以
`work/exports/18.0.1.58_21b311448cd9/model-combat-resources-b13-20261009/batch-final-validation.json`为准。
B14最终统一重检退出0，66组已注册服务端回归全部通过，包含canonical与药水TCP；
日志`work/logs/20261009/scene-ordinary-attack-b14-check-recheck.log`。
本批`scene-audit-v1.json`退出0，391/68/338静态/42AI及63处多数量/574容量保持，
53处/22定义都有八项输入且WaveRaw=0、WasEmpty=true，53模型/47基础timeline/44切片保持。
核对历史PID41876的准确DLL、0个Established连接且无game后，已刷新独立副本PID11896；
ready、6545–6548监听与stderr空已核对，运行DLL与构建SHA-256同为
`4c46aaba1a1cfbe101cfbf729509bf11e63454af661123aa65b3d1aeb9cd41d5`。
规范DB、comparison-v6和105项注解保持不变。
最终事实以`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-commit-b14-20261009/batch-final-validation.json`为准。
B15新增独立死亡终态与注销候选：普通type5首次HP0后最早500ms注销；类别4/11的Boss候选从首次实际清理执行起再保留30秒。
终态绑定incarnation/死亡sequence，冻结移动并取消攻击计划；慢连接仍补HP0→Stop→Remove，新连接不重生已注销实体。
S002有53处死亡清理资格、其中2处Boss候选；14条正寿命布置仍未启用，391/68/338静态/42AI与数量/模型统计保持。
当前新EventMap读者只提取Transport目的地供坐标查询和地图列表，BornArea与placement事件运行入口、5/6、7/8及180单位仍缺。
B15已闭合当前玩家防御/闪躲缓存字段语义：PData DWORD+36/+40对应实际面板标签；typed目标快照与最终属性业务仍待接入，
没有移植客户端属性预览作为服务端算法，见[当前玩家属性缓存](../../implementation/character/player-combat-attributes-b15-20261009.md)。
实现见[B15死亡清理接入](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md)，
研究见[当前SceneData读取边界](../../implementation/quests/scene-event-consumers-b15-20261009.md)与[V15出生锚点和生命周期](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)。
B15统一check退出0、67组注册回归通过；新生产审计与运行记录位于`work/exports/18.0.1.58_21b311448cd9/scene-death-cleanup-b15-20261009/`。
B15历史独立副本PID20804的ready、6545–6548监听、stderr空、0连接且无game已核；该批运行与构建DLL SHA-256同为
`aee08a9793881c03e111b31746454128684e4cdc5537c5ea6faae599b97f18bd`，规范库哈希保持。
B15最终事实保存于该目录`batch-final-validation.json`；B14清单保留为历史记录，未开启自动普通攻击、活动阶段或数量补刷。
B16将防御/闪躲typed缓存接入实际Zone注册和恢复事务；仅当前class4/level1本地baseline有来源资格，
同值/HP-only更新保留计划，缓存或等级改变取消未结算slice；未知值不夹0，旧JSON字段和unsigned线格式保留。
V15普通空效果六项最终属性计算器已实现；当前S45144结果codec已接入独立验证，key0本身更新客户端HP，未来不能重复发同值HP增量。
实际8个当前KFM里的NIF→Motion静态关联在B16确认，覆盖53处普通怪；B17已补入规范库，动态family和实例播放资格继续待接。
完整实现与缺口见[B16缓存和结果接入](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md)。
修正受控伤害事务的level0提交前校验后，最终统一check退出0、70组注册回归通过；规范库哈希与场景391/68/338静态/42AI保持。
B16历史独立PID21996已核ready、6545–6548监听、stderr空、0连接且无game，运行/构建DLL同为
`d7de5bd6a4de4decec4699dc16764d097590ca5548dfcd334ba36226f292537f`；
最终证据在`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-cache-b16-20261009/batch-final-validation.json`，B15清单保留历史。
B17将8份当前KFM原字节、包来源、实际NIF/Motion key和字段字典补入同一canonical DB；
214项核心表记录的row/bytes/id/sequence改前改后一致，重复导入Added0且文件hash不变。
规范库现为核心schema5/模型扩展1，SHA-256
`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`；53个生成怪物的静态模型映射确认。
普通AI无需合成S45144效果ID；当前Field40为Enchant lookup，普通每cut仍须独立HP发布和S219直接结果候选。
统一check退出0、71组PASS，391/68/338静态/42AI保持；最新独立PID38408核ready、6545–6548、stderr空、0连接且无game/GM，
运行/构建DLL同为`7c5e019c46046ec8f5b30edcb5440f94474876df5f095db8b30643fd45defdd8`。
最新comparison-v8仍1212/1140、11/46/769/37、106注解；完整事实见
[B17规范模型接入](../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md)与该批`batch-final-validation.json`。
持续目标尚未完成，实机木箱/土堆、出生点与交互仍待验收。
B18新增规范KFM完整action只读查询及共享普通攻击候选：32处合格怪物使用实际1020/1120和当前hit/end时序，
独立100ms时钟调度、SQLite提交生命、每连接先HP后S219；连接数和视野刷新不重复结算。
五分钟生产地图仍391/68/338静态/42普通AI，静态对象移动0；10处NoAttack普通AI继续排除。
原生玩家攻击C59811仍未实现，内部威胁测试不能当实机普攻；条件/活动NPC及复杂交互仍待完成。
边界与新验证见[B18自动候选接入](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)。

B20新增独立玩家→普通生物裁定，保留strict>、min等级及独立float32物理分支；当前主武器／Dodge适配仍缺，原生伤害未启用。
当前生成数量细分、限时NPC资格和真实ShopWnd消费链见[B20接入](../../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md)。
用户本次登录与NPC商店请求已到达现有B19副本；源码构建独立进行，测试中的服务保持运行。

B19确认玩家普通请求C31053与技能C59811分开，前者正文u32目标+byte Mode；现严格解析后拒绝。
两武器伤害、暴击、速度和三个百分比已由实际人物面板闭合，接入独立进攻快照与修订。
当前目标Dodge、实际武器选择/动作/耐久仍缺映射，未开启玩家伤害；任务事件825不是任务ID，条件选项继续暂缓。
见[B19接入](../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md)。
本批统一check及75组服务端回归通过，五分钟地图审计与B18逐字节相同；新独立本地服PID40332已核ready。
候选出生条件、任务/活动调度与完整战斗AI的边界见
[生成与静态移动修正](../../implementation/scene/scene-runtime-business-corrections-20261009.md)。
`client:scene:audit`通过生产Catalog和共享实例输出逐条决策与五分钟位置审计，原始报告只放work/exports。
NPC普通对话及商店开窗已接入当前C27827/C58997→S19722/S65429，
菜单从同一资料库读取，选择时重新核对实体、视野与距离；复杂条件脚本和购买事务仍拒绝。
当前线格式、候选服务分类与实机待验项见[NPC交互](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)。

## 目录约定

```text
docs/                 项目约定、分析结论、协议记录（进 Git）
src/server/           C# / .NET 8 兼容服务端代码
src/launcher/         本地登录器和 SDK 登录回调桥接库
src/tools/            通用工具代码
scripts/dev/          开发环境和检查脚本
scripts/ida/          将来的 IDA 自动化脚本
tests/                将来的代码测试及小型合成数据
config/               可提交的配置模板
work/                 本地样本、数据库、原始数据及产物（不进 Git）
```

详细存放规则见 [目录规划](../../snapshots/20261016/project/layout.md)，当前已知状态见 [当前状态](../../snapshots/20261016/project/status.md)。

## 使用

前置工具：Git、uv、Python 3.12 或更高版本、.NET SDK 8.0.405。本地登录桥接库使用 x64 MinGW GCC（当前环境 13.1.0）。Task、pre-commit 和 Ruff 通过 `uv.lock` 固定在项目 `.venv` 中。

在 PowerShell 进入本目录后运行：

```powershell
.\task.ps1 setup    # 恢复环境、创建本地目录、安装提交钩子
.\task.ps1 doctor   # 检查环境
.\task.ps1 ida:check # 检查 IDA MCP 端口和协议握手
.\task.ps1 check    # 检查全部项目文件，包括未提交的新文件
.\task.ps1 format   # 修正 Python 格式及可自动修复的问题
.\task.ps1          # 列出任务
```

也可以用 `uv run --frozen task check`，无需更改 PowerShell 执行策略或全局 PATH。

本地服务端与登录器：

```powershell
.\task.ps1 launcher:run # 编译并打开简易登录器；注册或登录本地账号，可选记住密码
.\task.ps1 server:start # 后台启动本地登录 6546 / 角色 6547 / 场景连接骨架 6548
.\task.ps1 server:status
.\task.ps1 server:stop
.\task.ps1 server:test  # 合成客户端验证，不等于真实客户端界面验证
.\task.ps1 client:restore # 恢复早期测试对官服连接配置的修改
```

浏览器 GM 工具框架：`uv run --frozen task gm:start` 后访问
[本地 GM 工作台](http://127.0.0.1:6580)。道具管理已只读接入当前资源库的普通和商城物品，
支持分类、来源、原始类型、名称/ID/说明筛选、分页及完整字段详情。
账号与角色管理已接入本地业务库，支持搜索、新建账号、密码重置和角色属性/背包详情。
发放单通过搜索选择角色与物品，不手填 ID；实际道具发送与副本操作仍为占位。
`gm:status` 查看状态，`gm:stop` 停止工作台，`gm:run` 在前台运行。
详见 [GM 工具框架](../../snapshots/20261016/project/gm-console.md)。

运行副本与 SDK 登录回调的隔离方式见 [本地登录器](../../snapshots/20261016/project/local-launcher.md)。
本地登录器现支持账号注册和密码登录：已有免密账号用原名注册设置密码后继续使用原角色。
服务端密码存PBKDF2哈希；登录器可勾选“记住密码”，成功登录后保存Windows加密的本机密文，
下次自动填入，取消勾选或切换账号会清除。启动票据单次使用且不保存到配置；见[本地账号](../../snapshots/20261016/project/local-accounts.md)。
登录/角色消息证据见 [登录与角色协议](../../snapshots/20261016/protocols/login-characters.md)。
本地已通过真实客户端验证重登选人、选角跳转、Zone 身份校验和最小场景入场。
用户也已确认人物面板和背包可以打开。见 [World 与 Zone 连接](../../snapshots/20261016/protocols/world-zone.md)及
[场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)。
已接入同职业初始等级/HP及 SQLite 背包事务，见 [初始属性](../../implementation/character/initial-character-profile.md)与
[背包协议](../../snapshots/20261016/protocols/inventory.md)。20:03 的人物面板卡退已按转储定位并修正能力开关，
修复后打开界面已实测通过；服务端日志已记录物品移动提交，视觉变化与重登持久化仍待确认。
已接入加载完成后的 S8825 基础速率与三项 float 100 本地策略，以及 C46982 → S65238 源坐标确认。
用户已确认三项百分比显示 100%，但当轮移动与鼠标镜头仍无响应。`.58` MCP 与官服消息共同确认：
本地保留了加载时的 ActorFlags `0x01010000`，遗漏加载完成后的 S63709 更新；其中 `0x10000` 会阻断
移动和镜头共用的输入入口。接入 C15433 后仅清除此位的更新后，用户已确认移动与镜头恢复。见
[输入门控](../../implementation/combat/control-input-gate.md)、[派生属性基线](../../implementation/character/derived-stats-baseline.md)、
[移动协议](../../snapshots/20261016/protocols/movement.md)与 [卡退记录](../../research/impact/client-panel-crash-20261007.md)。
随后走动时出现仅移动停止、镜头仍可转的新问题：C51826 kind 4 设置了另一项动作待响应位，
本地未回复导致该位保留。现已为未实现动作接入原生 S1978 拒绝，用户已确认操作后可继续移动；
kind 7 偏好报告只记录，不称已实现动作或偏好持久化。见 [玩家动作](../../snapshots/20261016/protocols/player-actions.md)。
此前实测左上角 HUD 仍显示错误值；新官服参考确认 S8383 创建界面后还有一次 World S63789
全局能力更新，触发 HUD 通知。本地现按 C22971 接入保留能力 133=1 的最小更新，移除无效的
ready 零 HP 增量尝试。23:50–23:51 实机已发出这条更新，但用户再次确认 HUD 仍错误，
后续 MCP 发现初始化 S4038 的 HUD 面板编号为0，当前 C_Panel 没有该项，刷新函数在更新姓名/等级/HP前返回。
现按同版本默认项与两份官服数据，将编号对齐为1；旧角色JSON自动兼容。
2026-10-08 00:09 用户已确认左上角姓名、职业、等级、血量正常。
见 [HUD 刷新](../../implementation/combat/self-hud-refresh.md)与 [面板资源缺项](../../implementation/combat/self-hud-panel-resource.md)。
S4480 现按官服登记本地通用技能 62005/1、62006/1；地面 C41097 → S47983 已对齐
mode4 与 0/.88/.88 参数，并严格接收 C36684 相对高度报告。
已加入每次飞行一次的二段跳、单次报告消费和预计落地复位；支持首段上升及下落时起跳。
动态力度采用有界本地平地策略，尚未精确复刻官服算法；用户已确认二段跳可用，
但缺少空翻动画。现已补上同版本官服的40994/16863/8941技能链，
为首跳/二段跳分别发送602/603动画选择值，再发送47983；用户已确认空翻、商城开窗和移动正常，
二段跳高度主观偏低，力度继续保留为待对齐的本地策略。见
[初始跳跃技能](../../snapshots/20261016/protocols/jump-learned-abilities.md)与 [起跳协议](../../snapshots/20261016/protocols/jumping.md)。
自动穿戴请求的目标 65535 现按已确认物品定义在 SQLite 事务内解析，成功确认返回真实装备格。
商城开窗已补上 Zone S34943 的11项初始化状态；后续补齐AK、GP、LP独立开启项，
GP/LP的目录上架与交易尚未配置，见[GP/LP开启状态](../../implementation/items/item-mall-gp-lp-open.md)。
2026-10-08 已实现本地测试商城 v2：提供4种当前客户端物品，首次建立账户钱包时发放
10,000测试点数；支持购买扣款、增量待领取、领取入包和SQLite持久化。
价格与点数是本地测试策略，商品在推荐/全部分类各展示一份；未接入充值、赠送或活动商城。
协议及验证边界见 [商城交易与领取](../../snapshots/20261016/protocols/item-mall-transactions.md)。
首次复测仍失败；后续定位真实按钮还需要全局能力key2，已在早60647/晚63789补2=[1]并保留133。
World C1844/C54370/C7200分别返回零余额、完成的空商品目录、空待领取列表；购买与发货尚未实现。
用户已确认能力key2修正版可以打开空目录商城；开窗后日志也记录了持续移动。
零余额显示仍未单独实测。见
[首批官服对齐项](../../research/impact/official-gameplay-alignment-20261007.md)与 [商城待领取列表](../../snapshots/20261016/protocols/item-mall.md)。

官服参考抓包需要本机 Wireshark/Npcap。`task capture:official` 将 PCAP 与样本清单写入
`work/captures/<日期>/official-initialization-<时间>/`，可用 `-AdditionalGameAddresses` 加入重定向地址。
默认 `-Scope Targeted` 保留游戏主机/端口的 TCP 过滤及 128 MiB 自动停止限制；
`-Scope Full` 使用 `(tcp or udp) and not net 127.0.0.0/8`，不按游戏主机定向，也不设置该文件大小限制。
`-Purpose` 记录本轮目的，两种模式都支持 `-DurationSeconds 1800`；默认时长仍为 600 秒。

```powershell
uv run --frozen task capture:official -- -Scope Full -DurationSeconds 1800 -Purpose "Official-shop-quests-costumes-combat-respawn"
uv run --frozen task capture:watch -- -OutputDirectory "<抓包目录绝对路径>" -DurationSeconds 1800 -IntervalSeconds 1
uv run --frozen task capture:mark -- "商城开始" --action shop --phase start
uv run --frozen task capture:mark -- "商城结束" --action shop --phase end --operation "<start返回的operationId>" --result success
```

连接观察保持 `connections*.jsonl` 的 TCP 字段，另写 `udp-endpoints*.jsonl` 的游戏进程本地 UDP 绑定；
UDP 端点不提供远端地址。每个 PID/可执行路径首次计算完整 SHA-256，记录 `clientSha256/hashStatus`；
路径不可读时哈希为 null 并继续观察。重跑观察器会创建新文件，不覆盖旧记录。
CIM、TCP、UDP 查询的瞬时错误各自写入 `observation-errors*.jsonl` 并重试，不保存错误正文。
`capture:mark` 将操作开始、结束、结果及相对采集时间写入当前目录的 `events.jsonl`，
可标记跳跃、面板、商城、任务接取/完成、穿戴、战斗、切图和刷新等操作阶段。
结束标记必须匹配本轮唯一未结束的开始记录及 action；跨轮 UUID 或重复结束会被拒绝。
采集结束后 manifest 记录结束时间、耗时、退出状态及完整 PCAP 哈希/字节数；原始数据全部留在忽略的 `work/`。

2026-10-07 22:26:11–22:48:33 的 Full 采集已停止并计算哈希，目录为
`work/captures/20261007/official-initialization-222611-609/`，另有 `proxy-loopback/` 补采本机 7897。
用户确认商城浏览、任务接取/完成、普通装备穿戴、战斗/技能与官服二段跳；
时装与换图因进度未开放而未做，拾取和怪物刷新未单独确认。操作反馈不替代消息语义验证。
`task capture:analyze -- <抓包目录>` 输出 TCP 摘要和帧索引，不解密游戏数据。
已完成的两轮采集与覆盖范围见 [官服入场抓包](../../research/impact/official-initialization-capture-20261007.md)。
现有三段连接已离线恢复密钥并解出 672 条消息，交叉校验见
[抓包解密](../../research/impact/official-capture-decryption-20261007.md)。
`capture:keys:search` 搜索本地已知明文假设对应的种子候选；短匹配必须继续验证完整消息和跳转资料。
`capture:decrypt -- <抓包目录> --stream <编号> --key-file <唯一候选文件>`
严格重组并输出私有明文，`--prepare` 可只重组。密钥、账号、token 和原始明文均留在忽略的 `work/`。
`check` 也验证离线搜索工具和重组/连续 RC4 测试。

已定位的客户端表与样本证据见 [客户端数据位置](../../research/impact/client-data-tables.md)。
源神钥匙与碎片、账号共享、召唤/收起和守护/装备洗炼的当前版本研究见
[源神系统](../../implementation/character/eidolon-system-20261008.md)及
[源神请求线索](../../snapshots/20261016/protocols/eidolon-requests.md)。已确认资料和部分请求，业务与实机仍待验证。
`uv run --frozen task client:data -- --sample <快照目录> --output <空导出目录>` 可解压选定表并导出名称索引。
`check` 同时运行客户端资源辅助工具的合成测试。

已盘点的客户端静态资料现已全量入库：180 份游戏资料、11 份表现配置、975 个地图关联场景，
共 206 张资料表、1,157,155 条源记录。技能、效果及对应中文文本均包含；重复和字符串键完整保留。
当前文件为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5。
用户表统一自增 `id`；客户端原键保存为 `client_key`，数值客户端 ID 为 `client_id`。
服务端已切换新库，物品模板与协议仍使用原始客户端 ID。每版本只保留一份资料库，业务库为 `impact.db`。

字段分别保存为 SQL 列；超长场景后续字段按序号进入子表，所有原始资源字节也在库内归档。
独立复核覆盖全部 42,625,678 个源字段，20 份未恢复文件名的资源按哈希命名并入库。
入库范围及语义边界见 [全量资料入库](../../research/impact/client-reference-full-import.md)，
命名与发布保护见 [客户端资料库](../../snapshots/20261016/project/client-reference-database.md)，
表名与查询示例见 [字段化结构](../../snapshots/20261016/project/client-data-query-schema.md)。

`task client:reference:export` 根据当前已核实清单建立新快照与全量原文导出，
`task client:db:import` / `task client:db:verify` 用 C# 构建或复核规范库，
`task client:db:verify:independent` 提供辅助脚本独立复核。
原先 `client:data -- --preset world-skills` 是历史选表导出入口，不能替代当前全量入库摘要。
任务/AI/事件原文入库不代表规则已经实现，未知字段语义仍标注待验证。

S002 生物/NPC 现接入本地场景运行策略：只读当前资料库，在加载完成后发送附近对象，
按视野进出生成与淡出；当前type5普通怪配合mode3多点路线采用候选循环，NPC与物件保持静态。
模型从当前生物定义解析，实例编号使用独立负数域，实体创建/移除/移动消息分别为36124/34024/44113。
生成半径100、移除半径140、最多128个可见对象、tick500ms、重进等待2秒
由 `LocalScenePolicy` 调整；普通怪速度读取当前AI候选资料并由逐actor状态推进，地形导航与官服规则仍待对齐。
普通模板等级/HP已读取当前规范库，缺值保留明确回退；出生资格过滤已接入候选策略，
完整事件、战斗AI、任务或死亡补充仍待接通；实机表现仍需验证。
已补齐生物表原列11的交互类型与出生包可攻击状态，区分已确认的NPC、怪物和可攻击机关；
未知类型保留原值并关闭攻击位。目标识别与主动仇恨、伤害计算分别处理，见
[生物目标关系](../../implementation/scene/scene-target-relations.md)。
证据和线格式见 [场景生物实体](../../snapshots/20261016/protocols/scene-entities.md)。

SQLite 运行文件放在 `work/runtime/sqlite/`，结构定义和迁移代码随服务端代码管理。`doctor` 同时检查 IDA MCP；MCP 未启动时返回失败并提示原因。

提交时 pre-commit 自动运行：Python lint/格式、YAML/TOML/JSON 语法、冲突标记、私钥、空白和文件大小检查。客户端二进制、IDA 数据库及 `work/` 内容即使强制暂存也会被目录检查拦截。单个提交文件上限为 512 KiB；原始导出和大文件放在 `work/`，文档只保存整理后的结论。

`setup` 可重复执行。新检出时若没有 `.git`，先执行 `git init -b main`。工具版本更新需要同时更新 `pyproject.toml` 与 `uv.lock`，随后重跑 `setup` 和 `check`。

历史校验：2026-10-08 00:05 的 `uv run --frozen task check` 全部通过（17 组 C# 测试），
记录为 `work/tmp/hud-panel-id-check.log`；包含HUD面板编号位置、旧JSON兼容及原有能力/自动穿戴/商城回归。
HUD实机已确认正常；地面起跳姿势与自动穿戴实机结果仍待确认。
2026-10-08 的二段跳与商城开窗版本统一检查通过（17组），记录为 `work/tmp/jump-mall-check.log`；
覆盖二段跳响应、第三跳拒绝、不能以零高度重置飞行、商城初始化顺序、零余额、空目录和重复打开查询。
用户已确认二段跳物理可用；商城capability2补丁已通过实机空目录开窗验证。
空翻消息链阶段的统一检查通过（17组），记录为 `work/tmp/jump-flip-check.log`；
覆盖技能动画与物理响应顺序、身份/施法编号、602/603选择、拒绝路径及原有移动/商城回归。
07:05 已重开独立运行副本；随后用户确认空翻、商城开窗和移动正常，二段高度仍待对齐。
官服操作参考已收包并严格解密 8,503 条消息；跳跃数值对照见
[官服跳跃参考](../../research/impact/official-jump-reference-20261007.md)。任务与战斗业务尚未实现。
任务分析已定位 NPC 交互 C27827、任务操作 C59378、窗口回复 S14457、进度增量 S13039
和入场全量同步 S18443，并与官服新人任务接取、装备目标和交付链交叉核对。
窗口状态与角色任务进度使用不同数值，未知脚本参数和奖励事务继续待验证；见
[任务系统线索](../../implementation/quests/quest-system-clues-20261008.md)。

数据驱动任务引擎基础现已实现：只读当前任务模板、按宏注册处理器、统一接取/目标检查/交付，
并在 SQLite 事务内保存状态和奖励效果，防止重复发奖。原生宏语义、目标事件计数与网络接入仍待验证，
当前不代表客户端已能完成真实任务。`task client:quest:audit -- <资料库路径> <样本快照目录>`
可只读盘点任务结构与宏家族，详见 [通用任务引擎](../../snapshots/20261016/project/quest-engine.md)。
2026-10-08 的任务引擎统一检查全部通过（24 组 C# 测试），记录为 `work/tmp/quest-engine-check.log`。

源神业务原型已实现：账号共享拥有列表、钥匙获得事务、角色四格编队、召唤占用及两阶段守护洗炼。
静态定义从当前 SQLite 资料库读取；真实洗炼池和源神同步回包未确认，客户端请求暂不扣除相关道具。
接口、本地策略与实测缺口见[源神模块第一版](../../snapshots/20261016/project/eidolon-module.md)。
