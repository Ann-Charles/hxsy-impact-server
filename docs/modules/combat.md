# 技能、战斗与Buff公共执行

2026-12-11 按用户指定新增在线自然回血策略。Map 权威确认脱战满 10 秒后，每秒按当前最大 HP 恢复，站立 2%、坐下 5%，整数向下取整且最少 1 点；上限截断至最大 HP。再次战斗清空等待，死亡不恢复，预约期间不越过权威修改 HP，迟到 Tick 不补发离线或冻结时间的回血。复用 CommitHealth 与现有状态出口，不通过定时 PG 写入保存在线 HP。定向验证覆盖边界时刻、站坐切换、战斗重置、死亡、封顶和迟到 Tick；已部署，图形回血与复杂战斗组合待实机。

2026-12-11 核对魔枪镇魂绞杀（52951）。当前四种体型 Motion action2342 均有两次命中，约 0.326 秒和 0.765 秒；既有执行候选转为 3、7 个十分之一秒，未修改伤害倍数或时序算法。统一事件记录现覆盖普通与 ordered 执行路径。实机三次首段伤害 45,515／50,689／51,313，目标分别仅余 4,149／140／10,911，均首段死亡，因此没有第二次结算。最小回归覆盖目标存活时两段 HP 扣减和两个 S8941，以及首段死亡后不补伤害；这是漏段排查结论，不是已修复伤害翻倍。用户对本批整体反馈基本正常，真实高血量目标两段图形验收仍独立保留。

[继承共享子状态刷新修复与实测](../history/validation/low-rate-throughput030-dummy-acceptance-20261022.md)已接公共ApplyChild及来源/期限绑定：真实Refreshed、完整原定义及同一实例/拥有者相符、旧来源仍合法存活且新来源End与时钟期限完整可核时，转移唯一继承来源；旧精确GUID依赖级联不再拥有已转移子，显式End1823仍按现行效果ID命中。该规则保留当前资料的本地候选标签，不是官服多来源算法。新Core七组定向机制通过，旧Core仅首组准确复现原拒绝；三组真实木桩覆盖低档122667、高档122667及122669的活旧刷新，四个新项独审通过。完整Buff寿命、全部恢复/属性数值和图形表现仍另验；原失败、角色及实际业务变化保留。

[影沼子效果公共候选与实测](../history/implementation/combat/shuriken-expiry-damage-candidate-20261021.md)已接1005自然到期伤害与1121一次仇恨；原值7显式取实际已知主武器属性，缺来源仍拒绝，枚举和官服算法未确认。真实85/右1角色完整52710及38次52785子效果HP合计416569闭合，原表新增一项通过；完整父Buff寿命、仇恨数值及影武者协同另验，角色/库存/货币均保留。

[普通召唤出生归属修复](../history/implementation/combat/owned-birth-actor-template-namespace-20261021.md)按当前客户端MCP证据区分master角色实例与独立生物模板引用，所有owned actor统一发布真实主人到bit5，不再将普通召唤的角色编号写入bit8。必要编译、相关协议组、定向复用及完整发布已完成；原手里剑85/双60新出生报文与Map归属相符且正常Confirmed，完整角色/库存/货币保留。该归属修复批未新增技能通过；影沼后继已另批复验，协同动作及图形表现仍待验收。

后续研究和接入遵守[V15参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)。本页保留既有实现的历史来源；仅有V15依据的数值与流程仍为待复核候选。

当前首要目标依用户2026-10-20调整为：先完成21职业全部技能的逐项木桩验收并通过，覆盖左右专精、专项入口及合法条件/资源技能。通过一项更新表格，失败按公共机制修复后复验；来源未核清或仍未通过的适用项不能用阶段性计数替代全技能完成。真实账号、角色和业务数据保留，Boss及组队复测不属于当前阶段。

[法书公共修复与木桩验收](../history/validation/book-remaining-public-repair-dummy-20261021.md)按完整资料形态允许本提案新生/刷新且仍存活的零时命令载体准入有限固定发射体，普通依附宠物、旧过期/移除源门保持。无动作资源控制键先解析真实S37227队尾，沿实际父正登记临时资格、自然资源、真实子输入和完整End独审；不泛化空动作或伪造持久技能。父本体、轨道子技、固定发射体/effect HP分别审核；原短尾窗失败与召唤物自主AI问题保留，官服公式及图形表现另验。

[全职业分档与地面场独审](../history/validation/skill-release-tier-ground-field-native-20261020.md)按实际所选分支等级核准输入来源，保留各档独立待验状态。shape14周期场按公共提交逐次核原生结果、HP、源存活和自然到期；父本体与触发子技分开入账，缺原生报文仍为未证实，合法Miss按零伤害及对应标志闭合。完整根Buff期限、其它几何及官服公式仍另验。

[镰刀召唤与纯目标命令](../history/validation/skill-release-scythe-summon-command-20261020.md)分别审核普通释放动作/完整End、本次新生模板与准确生效来源，以及typed目标命令的全部匹配存活接收集合/实际提交/完整观察。基础技能根与Road公共替换后的根分别保留；原值-2的永久召唤根不冒充有限Buff寿命，纯命令不制造action0、自体Buff或角色伤害。入账隔离重放不可变纯审核，核整行、实际消费者和发布工件。左两项已通过；右两项083被真实自身目标技能资格诊断拒绝，023公共owned self-utility修复及024工具发布后，084新批分别通过，旧失败原件继续保留。38810首次51344动作、完整End尾窗、自身根与主人120610仅作独立附审，不新增自主技能通过行或完整100t寿命结论。085只证明所选右支精确经验增长，随后086另开会话按实际90档登记释放52505；合法动作通过与完整护盾机制分开记录，90档Route投影也不冒充官服规则。

[现行来源资格与分档验收](../history/validation/skill-release-scythe-tier-and-source-policy-20261020.md)进一步修复公共末档延续候选，并将旧正式审核与当前适用资格分层。旧90档52505在当前来源下改为待复验，历史原件不回填；新左30/60父技能与地面场子技逐项独审和保存。合法Miss可完成父释放，但不会被关联建场门当成命中；后继真实触发只记录尚未验收的子键，不重复计父。原表按版本绑定当前来源及每次精确证明，保留所有Key、既有计数范围和旧失败，未核来源不能补绿。专精终端政策仍是本地候选，字段原89和未确认语义不升级。

[Road实际来源与逐项验收](../history/validation/skill-release-scythe-road-and-source-contract-20261020.md)新增独立来源合同：真实已保存节点、原行/完整效果路径、正登记与替换撤销、原生学习及正常Confirmed分别核定；专精与Road分投影并经公共冲突门合并。静态Catalog布尔或来源SHA不能自证归属，正式冻结审核须用同Core及规范库完整重读后比对。旧899末档策略与正式inventory保持；本批亡灵契约左右普通释放分项保存，永久召唤寿命、受击被动与命令复合边界不随之升级。

[selector8普通释放合同](../history/validation/skill-release-holy-direct-and-offline-map-move-20261020.md)独立核准显式control1、当前完整主/变体家族、真实正登记、精确正常InstantStart、唯一master及完整Motion结束；本人资源取输入前真实值，不默认0或强制满条。正式冻结审核同Core规范重读后复放原帧，拒绝无条件降回旧ordinary门；普通释放不替代满蓄/keyup、隐含变体、耗条公式或GUI验收。旧Road与末档来源合同不变。保留角色位于未支持事件地图时，经公共离线管理迁移及真实重新入场继续木桩；原地图效果缺口与未发技能失败单独保留，不伪记技能失败。

[圣剑右路普通释放](../history/validation/skill-release-holy-right-ordinary-097-103-20261020.md)核实中心攻击与自体效果分别按当前Catalog判定，`SelfTarget`不能直接作为伤害观察对象；103原帧本体与另根HP分别核对。后继[材料、专项与准备条件](../history/validation/skill-release-holy-material-specials-and-preparation-104-109-20261020.md)已将原生请求目标与观察目标分开并必要编译，但新中心攻击实际诊断仍另验，旧103原件/摘要/绿标不回填。selector8早松/满资源变体采用独立typed合同、父技能实际登记、自然资源及完整家族/准备/动作/End审核；早松不重复记主技能通过，本次满蓄自动执行早于实际松键。整类合法变体来源先显式待验保存，实际通过逐项入账，不能以来源提名或工具退出0补绿。真实材料实耗、HP准备、源神召收及完整效果边界分别记录；全技能范围继续包含普通Catalog之外的奥义学习/配置/被动效果、左右低档和合法浮空条件。后继[满资源110–112](../history/validation/skill-release-holy-full-resource-110-112-20261020.md)核准源绑定净资源发布及完整取证摘要/原观察窗分离；[自体、居中攻击与连锁113–116](../history/validation/skill-release-holy-self-centered-and-chain-113-116-20261020.md)已分别保存四项。自体实际效果安装及有限回血原件、居中攻击独立木桩观察、单目标连锁、松键后动作时序和持久HP实际变化分别记录；合法Miss、完整命中与长期效果的验收边界继续保留。

2026-10-20按用户最新安排，当前先完成21职业全技能逐项木桩验收，不运行Boss。完整技能表、左右分支标记和证据账本见[职业技能释放验收](combat-skill-release-acceptance.md)；直接输入、专项、自动子技及来源授予后的输入分别核准来源、真实请求/结果、完整结束及准确Confirmed，实际效果另列。[战弓本批](../history/validation/skill-release-bow-held-and-costs-20261020.md)接续[拳刃公共修复批次](../history/validation/skill-release-fist-public-fixes-20261020.md)及[双枪专项与火炮](../history/validation/skill-release-specials-and-cannon-20261020.md)：核满蓄真实释放门、保持结束、实际耗材库存与原生更新，以及关联子技独立完整寿命；工具修复与产品状态分开，原失败和旧候选保留。21职业验收入口复用原4/6/11身份组，不另建夹具；实际通过仍由每个职业、分支及条件原件证明。[公共追击目标轨迹](../history/implementation/combat/pursuit-target-trajectory-20261020.md)已有准确选择/代数、受击float轨迹、相对支撑及独立下降；后继[太刀本批](../history/validation/skill-release-tachi-native-20261020.md)又修复选择发布中间态竞争与保持终态发送诊断，必要构建、改变的selection纯内存组及实际发布分别留证。太刀当前档位20普通/成本/保持上下文及左右六专项新增26项通过，原移动窗不足与旧保持诊断缺口保留，实际13727同实例98→97→96扣物及新保持停止均独立核定。现有514职业定义闭包及四保留伙伴12基础技未提供合法浮空前置，不代表其它触发/装备/Road来源不存在，62009继续专项待验，不用施法者跳跃或强授补验。后继[关联子技能本批](../history/validation/skill-release-linked-child-sources-20261020.md)追加14合法分支上下文、保留原1208行；左52880有限impact与右52420实际冷却重置/提前重施各自独审通过，父技能与根效果始终分开。公共reset只补实际命令来源、提交及成功发布诊断，原候选与失败保留；其它来源、概率、Buff生命周期和完整效果继续另验。后继[镰刀本批](../history/validation/skill-release-scythe-native-20261020.md)保留实际左1/右60与原Road，完成普通、保持、耗材及六项原生专项的逐项独审和保存；Kind2持续施放与真实材料扣物补公共审核，原失败和全部旧Key保留。分档来源已显式迁移；召唤与纯目标命令的公共修复后新批分项通过及右90档普通释放见上文，旧失败和真实浮空缺口继续保留。后续继续逐职业，低专精档位和来源未知条目不因当前档位未登记而剔除。历史Boss结果与未解决问题不代替逐技能验收；累计进展仅汇总于项目状态及账本。

[Node入场效果来源](../history/implementation/scene/map-node-player-effect-source-20261018.md)已按公共共同Admission准备整张玩家效果向量，沿用普通效果/属性/护血/后代生命周期。当前113181→113182→113183原链完整保留，但未把flags6240臆测为免伤/禁动作，也未制造失败演出；HP0入场元数据不等于复活。必要编译、真实HP0检查点的准备/共同提交/重复Ready/退休不持久最小组及怪物圆/线初始化受击、次目标预约续切片最小组通过；地图同类资格与实际通关分开，59938仍有明确宏缺口。未独立部署或实机验收。

[进入／退出战斗通知](../protocols/player-combat-state.18.0.1.58.md)已补公共Map源码：当前Impact确认S63709的0x40000边沿触发原生提示、退出菜单及DPS窗口；状态按原lease、攻击/技能/AI关系和统一已提交伤害观察发布，死亡/复活合并完整flags，重登清旧位。默认5秒无伤害缓冲是本地候选，活动仇恨继续保持；采集、自体/友方准备不制造战斗。生产增量编译、9文件reuse通过，已正常更新五服务并核对196运行文件/认证Ready/约定端口；新增功能和图形表现待集中测试，边界见[本批记录](../history/implementation/combat/player-combat-state-notification-20261018.md)。

[Buff属性刷新公共核对](../history/implementation/combat/buff-attribute-refresh-publication-20261018.md)统一Map观察者与共同完成的最终快照及发送基线，六轴、比例/平值、条件属性、技能组/等级和移速同组发布。后续[真实角色Buff与VIP矩阵](../history/validation/buff-vip-real-character-validation-20261018.md)又修复狂怒/资源三条局部Profile出口盖掉其他Buff的问题，现均读统一快照、发送成功后接纳同一缓存；两层叠加、卸装/重装、经验升级和四来源自然到期的9个完整属性阶段通过。2921专精经验独立于角色经验冻结和结算，VIP/祝福/御福周卡的真实角色与专精奖励增量相符，生活VIP2918缺消费者并拒绝且不扣物。必要生产/测试编译、8文件reuse、正常更新五服务与完整文件/认证Ready核对完成；真实角色2961最终epoch34 Confirmed释放，保留角色及进度。原失败、候选公式、原生会话与图形客户端边界见验证记录；未因此覆盖所有Buff或生活发奖系统。

[Buff移速被属性刷新覆盖](../history/implementation/combat/movement-buff-stats-overwrite-20261018.md)已修复：S8825写入基础移动值后，公共属性发布和共同完成组尾从最终快照重发S57191/key2，接受本地入队后才更新显示缓存。真实持久角色2807的提振精神113218仍有效，基础8、汇总16.24；原属性包把客户端写回8，而未变速度缓存阻止恢复。两处公共源码修复，完整生产增量编译/2文件reuse及真实数据只读核对通过；当前五服务Ready、运行完整依赖包含该修复。未新建夹具/测试身份、未改角色数据；客户端升级/换装/任务刷新后的持续速度与到期恢复待实机复测。

[追加技能名称串表修复](../history/implementation/combat/triggered-skill-result-namespace-20261018.md)保留1999真实C_Spell来源，经一次HP同步及S8941呈现，不再以同号C_Enchant名称显示追加伤害。已更新运行服，真实持久御神鞭2958对47941双烙印连招取得52997/52998实际伤害、准确烙印消费及本体加追加HP一致，正常Confirmed退出并保留业务数据；普通效果S45144定向检查保持。图形战斗日志/飘字仍待用户实机确认，旧分批协议通过不追认为旧呈现正确。


副本护血7022现按[实际运行时归属](../history/implementation/quests/quest-boss-scale-guard-20261018.md)参与源/目标技能资格，不改变技能等级/根时长；角色持113181不再因通用宏分类缺口拒绝全部技能。HealthFloorInstances随原效果实例安装/克隆/清理，RuntimeHealthFloorEffects随真实状态发布；无归属的外部护血声明仍拒绝，实际伤害锁血/End链保持。生产构建/reuse完成，无新夹具/功能测试；正常排空失败后用户选择保留现状，未上线，真实持久角色技能/伤害与跨服务标记待验。

[场景效果公式资格](../history/implementation/combat/scene-event-spell-formula-qualification-20261018.md)补已存在的SceneEvent公共家族：1076场景根、1077屏字、1078说话均要求同SourceSlot和精确typed输出，资格读取不重放Once、不修改技能等级/根时长。真实113298仍按2055的3秒NoMagic拒绝起手；最小复现已用2969的Confirmed保存副本确认到期前资源回调0、自然到期后才接纳，三类代表和15个负例通过。3537个当前原值效果为影响范围，不代表完整玩法通过；本批编译/reuse完成，尚未部署，正常战斗和GUI独立待验。

[圣剑当前档位验收](../history/validation/holy-current-tier-dummy-repair-20261021.md)补齐真实左系满圣能、材料与专项独审；材料审核明确原始日期，资源会计按完整源码/时钟及实际Core/Map服务包对登记独立能力。未改产品公式或放宽释放门，旧失败、低档替换和追击前置保留。

[圣剑低档剩余15项](../history/validation/holy-remaining15-dummy-acceptance-20261021.md)：额外保留真实角色只向上完成1/30档12项，3原键当前全档替换；公共补充名单与审核日期转发修复，原圣剑及业务数据保持，未改战斗公式/发布机制。

[手里剑逐项木桩验收](../history/validation/shuriken-dummy-acceptance-20261021.md)：本批新增17项通过、影沼子效果待复验；公共审核支持当前mode5/方向动作及准确单次权威落点。召唤协同模板/动作映射、1005/1121消费者保留诊断；未改战斗源码或部署，原角色85/60与业务数据保持。

## 职责与公共流程

Game拥有已学技能、装备/永久属性、资产/材料资格；Map拥有在线施法/CD、目标/距离、HP、临时Buff/职业资源和实时结算。普通无资产技能只在Map短提交；耗材、换装或任务道具联动走Game/Map固定提案与共同完成。Archive只保存固定结果，不计算随机伤害。

[魔枪资源与期限修复](../history/implementation/combat/lance-resource-clock-admission-20261018.md)已接同proposal准确实例消费，纯到期删除在完整无后继能力下独立推进，周期/End仍严格发现。当前真实左右分支已有组合输入、三红实际消费及四正式自身增益；击杀返印也取得原投影、延后End与蓝印增长的自然链。原003未消费及52925现场失败保留，不反推旧根因；精确系数、上限及全部组合仍见[六职业验收边界](../history/validation/six-profession-acceptance-boundaries-20261018.md)。

`server:four-profession:wire` 当前以四个不同账号的真实持久角色运行右60组队协议测试，`HXSY_PARTY_SETUP_ONLY=1` 可仅准备；凭据忽略路径、复跑补给及Confirmed释放后保留数据的约定见[账号模块](accounts.md)。[真实集中结果](../history/validation/four-profession-party-protocol-20261017.md#真实限缩诊断001与完整右60批次004通过)已确认限缩诊断001的33次输入、完整右60批次004的53次输入通过；004覆盖31个不同轮转键、全轮32个不同输入键，45次接纳、8次预期拒绝及四人并发/负例/复活/队外排除/重入、四角色真实Confirmed释放。事后五服务Ready/auth、47项依赖哈希、四端口和未决0通过，真实账号、库存及进度保留。

组队宠物关系包装按[原施法来源修复](../history/implementation/combat/scythe-party-summon-relay-source-20261018.md)保留真实根的ActorId/incarnation：完整纯定时7001/mode8包装经交换返回原施法者时仍归原施法者，避免最后一位队友覆盖周期宠物选择及治疗来源。早期001三宠实际恢复却被观察器误判、002选择重复请求超时及003展示身份冲突失败均保留。当前完整004已在52511独立保护原三宠后真实重召，队友S36124确认新三宠当前缺血和type204，再由2960施放52513分别恢复19993、19837、18193；施法者来源视图S53742/S219逐宠等额，两侧连续代及HP账严格通过，S219本身仍为source0。004完整矩阵通过不等于003具体Buff冲突已修复：[展示故障退休修复](../history/implementation/services/observer-fault-retirement-20261018.md)及诊断已发布，严格碰撞门保留，准确冲突根因仍未知；原异常Saved=false不改写。

[活宠退选/重入补充001](../history/validation/four-profession-party-protocol-20261017.md#活宠退选重入补充001完整通过)也已完整29输入PASS（21接纳/8拒绝、6轮转不同键/8全输入不同键），无父Miss重试/失败/取消、保留2结果Miss。三队友各见三旧宠移除和三新宠出生，共9 Remove/9 birth；2960正常epoch7→Confirmed7→新epoch8，首组三宠3221226341/342/343与后续治疗三宠3221226344/345/346严格分开。后组三宠52513正恢复18785/21102/20837，最终四角色Confirmed epoch12/7/8/10，账号数据保留；事后同五实例、47依赖/四端口与Pending/Unresolved0通过。下一步仅计划同四真实身份的五轮持续三宠与52504有界增强观测定位003，不记为已开始或通过，也不重复已过矩阵。后续不再新增或运行夹具，图形客户端及未列组合仍有独立边界。

装备、专精与冒险之路的公共事件来源跨Game/Map仅传来源/事件头和当前原始定义指纹，Map核对后重绑本地canonical编译Program；抽象执行命令与委托保留进程内。未重绑的传输来源不可执行。[跨服事件与清理安全门修复](../history/implementation/combat/event-source-wire-rebind-20261017.md)的生产/测试增量构建、2文件reuse、25项准入纯值往返/重绑/篡改拒绝及Road公共HP最小场景已通过，首次测试编译错误保留；PG安全门已实际验证拒绝active owner清理、保持原epoch/owner/保存基线，原Archive正常Release后才准确清理。新构建五服务已发布并核对健康/依赖哈希/端口；真实左60斧与Road50727镰刀均成功跨服准入，52875及准确52876子伤、52511/52512/52513严格通过并实际释放清理。旧2940被原夹具误删后未能正常排空，授权异常恢复的原identity和 `SafelyStopped=false / Saved=false` 保留，不视为原角色保存成功。四人进阶组队及最终批次状态另按中央报告收口。后续按[2026-10-18持久测试约定](../project/server-reference-policy.md#开发期推进与集中测试)复用真实身份、保留数据，既有夹具记录只作历史追溯。

自体2215除纯属性外，按[纯事件来源能力](../history/implementation/combat/self-spell-hit-event-source-20261017.md)支持无普通执行阶段的Kind1事件根：与真实parent同proposal按原顺序安装，未来命中沿公共事件、1999、冷却与到期执行；0x200只沿既有防重复生命周期候选资格化，未知头仍诊断。50750→51804/51845→51812的生产/测试增量构建、6文件reuse、独立事件focused及Whip/分类focused均已通过，覆盖准确四根同提案、真实51812 HP、频率/到期/不递归、回滚与撤源边界；11042只通过相同事件头的隔离资格，其普通2182/2214诊断和首次误断言失败保留。新构建已统一部署并核对；152057原生批次已确认本人51804/120512/51127/51845四根同SourceKey458及同活期fresh51802→准确51812正伤与负HP。该链是真实正例，整轮随后在51811停止，仅17次未完成前缀；不能改写为完整四职业进阶组队通过。

Map对每个实际接纳的职业统一登记主/副职业身份，普通职业与专用资源职业共用同一入口。该身份供1999等公共执行器选择玩家结算路径，不能因职业没有专用资源而漏登。真实Map初始化/退休最小复现已通过；原51506接纳但没有周期伤害的运行失败及身份修复依据见[斧镰公共链修复](../history/implementation/combat/axe-scythe-protocol-repair-20261017.md#更新后旋风零伤害与完整转移链)，更新后原生施法仍单独验收。

施法按当前类型、flags、宏图、职业资源和能力形成完整预检/执行计划，保留准备、出招、命中、周期、到期、移除等真实阶段。未知宏、条件/参数、目标/动作或资源不足须定位诊断，不能跳过某个效果伪成功或加技能ID白名单。

死亡撤销Buff与其End子图必须显式使用同一当前场景时间，再按该时间准备原生通知，不能沿用效果运行时旧观察时间。[47941测试及恢复记录](../history/validation/whip-native-47941-20261017.md)复现了51354撤销后52912过期发布导致场景线程停止，时钟修复已在用户授权异常恢复后完整部署，五服务恢复健康；该恢复不代表先前其它职业的未测项已通过。

## 数值与贡献

Map属性工厂、健康/装备预览及战斗计算共同消费`epochUtc+elapsed`这一已提交场景时点；资源回调经过真实UTC或独立Map推进的Buff过期边界后，原保留参与者内刷新完整属性帧，继续严格校验有效区间。[提交时点修复](../history/implementation/combat/map-attribute-phase-clock-20261018.md)的两种最小复现及过期帧拒绝通过；源于真实3251普攻故障，旧未知Install仍保留，实际部署与原生旅程重跑分别验收。

魔枪释放复用[公共子链与纯MaxHP持久门](../history/implementation/combat/lance-release-public-commands-20261018.md)：7003完整向量/目标按有限父时长候选执行公共子应用、到期和End；纯目标MaxHP且无攻击/吸血依赖的周期自效果不因附带SpellSource一概拒绝保存，其余上下文门保留。后续真实批次已超过旧002的consumer缺口，取得资源、HP/护盾、组合及返印代表链；当前C资料映射、本地候选算法和实际通过范围分别查[六职业边界](../history/validation/six-profession-acceptance-boundaries-20261018.md)，不将能力接通扩大成全部后续事件和精确时长已验。

剑盾与小竖琴共用完整被动来源、selector6音律、友方选择与公共HP路径；相关修复已随五服务发布，真实角色已取得音符消费/增长、队友正恢复、2075转伤、7014线阻挡和三阵换源/退出证据。2122从当前原槽映射`combat.threat-rate`，当前资料与本地候选算法分列。实际Boss51407受击后的转目标及原生根期限已观察到，但高仇恨对手的强制转移反事实、精确仇恨公式仍未隔离，见[专项独审](../history/validation/shield-taunt-cut16-001-threat-boundary-audit-20261018.md)。全部Road转换系数、期限和图形表现按[验收清单](../history/validation/six-profession-acceptance-boundaries-20261018.md)保留边界。

Game由等级/点数、装备/强化/品质/套装、被动等来源生成永久视图；Map按当前Buff/控制/护盾与目标状态构造不可变攻防帧。公共伤害请求统一处理命中/暴击、元素/技能组、增减伤、护盾及HP实际变化，不在多个消费者重复随机、扣盾或扣血。临时/条件贡献按来源版本撤销，旧保存ACK不能覆盖当前状态。

被动属性资格只接受`CanCalculateCombat`不可变帧中实际Passive贡献的`EffectId + SourceSlot + MacroKind`逐槽证明。属性工厂已消费的准确槽从资格投影移除，其余宏仍经公共命令编译与资格；只有marker、缺帧或槽/宏不匹配均不能放行。实际生命周期命令不因被动marker被跳过，也不在资格检查中重放被动或重复加技能等级。[双刀51807来源闭环](../history/validation/dual-blade-selector-matrix-20261017.md#51807真实触发来源资格与探针修复)的缺帧/marker-only拒绝已由纯场景验证；后续[部署后原生正例](../history/validation/dual-blade-child-root-miss-20261017.md#部署后原生51807与双刀尾段结果)同时取得本体伤害、本人恢复、准确51813子HP与气息消费。1999子攻击真实Miss/致死导致的正常无目标root只省略该root，保留父事务；只有冻结真Miss可发布零HP S45144，原flags0按当前Impact缓存转换得到Miss，普通未知零值仍拒绝。强制Miss/致死控制与本轮原生正命中分别登记。

当前字段布局与公式输入来自Impact；既有实现中源于V15的常数、精度、上下限、时间单位及特殊条件保留候选标记，不再据此扩展算法。C_Spell字段确认数、宏入口数和职业定义数不等于全部技能可用率；未确认字段继续按字典和原文诊断。

## 动作、时序与原生发布

有限命令事件投影复用[公共展示资格与准确End证据](../history/implementation/combat/lance-kill-end-projection-native-cut8-20261018.md)：无自身属性/控制/HP/周期等状态、仅有限自向子效果End的完整投影不重复占用原carrier的native槽，真实实例/clock/End保留。7002仍属End，接纳当次无ExecutedSpells不能单独判失败；后续CUT9已经取得真实自然击杀roll、原载体/投影、延后End及蓝印增长链，未触发概率另列。C7碰撞与C8当时待测记录保留，当前结论见[六职业边界](../history/validation/six-profession-acceptance-boundaries-20261018.md#魔枪)。

[条件纯一次HP投影](../history/implementation/combat/conditional-once-hp-event-presentation-cut13-20261018.md)已发布：完整有限、无持有状态的Once-HP包装可含已编译纯条件；FormulaHP和严格typed MaxHP即时恢复免额外native Buff槽，真实实例/条件/概率/CD/HP保持，未知及有状态效果仍受碰撞护栏。[C14反射三段独审](../history/validation/shield-reflection-cut14-001-independent-audit-20261018.md)已取得新受击基线、51370存续期间反伤和原根删除后新受击无反伤；精确倍率与条件治疗未隔离。C12碰撞失败及C13入场停止原件独立保留，不回填成功。

[入场HP一致投影](../history/validation/shield-reflection-cut13-001-admission-health-audit-20261018.md)统一最终永久profile、S4038、ready和Map seed的有界初始HP；原durable profile仍输入health checkpoint，0及低HP不增加、死亡复活资格不变。C15同时补齐已提交友疗的受益者本人HP/恢复展示。[真实高HP两代独审](../history/validation/shield-admission-health-cut15-001-high-hp-native-audit-20261018.md)已闭合法临时Max74908内实际恢复和正常保存74908、新代首原S4038夹至66331及最终保存66331，四代Confirmed及库存/Road一致。临时根随正常退休结束不冒称自然离线到期，旧首包超限失败保留。

动作使用当前模型KFM登记与Motion真实切片，不把sequence index当动作ID。显式动作可独立资格化，动态默认家族、无hit/end与回退各有边界。C31053普攻与C59811目标技能不同，客户端输入不含可信伤害。S219、S8941、S45144与S53742各有消费语义，不拿飘字代替权威HP。

准备/保持/蓄力、松开/中断、范围/弹跳和多段均复用能力与阶段状态。太刀我流停顿仍有样本研究边界；手里剑、圣剑、御神鞭、星天球等既有修复不推定所有组合已验收。命运选定准备、取消和资源账本分别记录。[原47941协议矩阵](../history/validation/starball-native-skill-probe-20261017.md)及030/031的11133拒绝保留；后续53319有限自体图的新批结果与53318周期失败见本页十一职业段，不回填旧批。原66..68语义未因服务端候选升级confirmed；完整附加根、来源期限与终端分别资格化，未列linked/biology路线继续诊断。

已接纳的有序技能切片遇真实效果参与者预约时保留原cast/cut等待，直接参与者可在随机前识别，子图间接依赖沿准确proposal阻塞门延后；同cut有界回放原随机决策并按最新HP/效果图重新资格化，成功后释放记录。暂时预约不发取消、不重复费用，真实stale及来源/目标/控制/过期门保留。152957四人并发失败、机制修复与聚焦入口见[有序切片预约等待](../history/implementation/combat/ordered-skill-reservation-defer-20261017.md)。修正keeping夹具后的五组最小复现、测试项目增量构建及6文件reuse已通过，原失败记录保留；现已随宠物来源修复完成生产构建和五服务正常发布、认证健康/依赖哈希/端口核对，真实持久四账号准备及后续分批并发已分别记录；该152957原时序的精确重放不由其他技能通过代替。

普通输入同样复用[C16参与者等待与重资格](../history/implementation/combat/ordinary-admission-pending-cut16-20261018.md)：只等待真实在途参与者任务，释放角色命令门后等待并重新取得，再完整核对原owner/lease、场景/视野、原目标incarnation、存活、装备及参与者集合；无真实pending或资格失效仍拒绝。真实双刀pending后已有本人正结果与Boss负HP，不据此反推C15 B006旧拒绝原因。两队场景隔离、原宠贡献、阶段机制、实际吸血和重复稳定性由[联合记录](../history/validation/ten-profession-eidolon-boss-20261018.md)逐批裁定。

有时限保持的selector0/key0由同一规范行的bit36与单个正时限共同资格化，作为持续时间传给Timing，职业资源增量为0；不能因变量非空误判为未知职业资源。[施放门](../history/implementation/combat/whip-keeping-admission-fix-20261017.md)、[首命中与收尾](../history/implementation/combat/whip-keeping-lifecycle-fix-20261017.md)和[血能生产链](../history/implementation/combat/whip-caster-resource-fix-20261017.md)先后修复了资格/有序执行上下文及1084→3032纯资源自身子链阶段，后续真实Map已观察到血能正常增加和上限；这些记录不能替代完整玩法验收。用户最新实机指出快鞭乱舞重复读条、空范围取消和单目标问题，[范围持续修正](../history/implementation/combat/whip-keeping-area-correction-20261017.md)已替换此前单目标耗尽即结束的候选：有界target4/shape16且程度为空的整类能力按当前定义距离/组12映射圆形范围，命中键重选所有合格目标、同轮缓存各目标伤害，追击锚点只负责一次施法者位移。原生bit36循环只起手一次，续轮和重复保持输入不再重发读条；空范围/选中目标消失继续原绝对期限，新进入者可参与后续键。松开/控制/死亡/不同技能/退场与到期仍走公共收尾，费用、冷却与血能不重复接纳。最新实机发现起手后立即取消，[首段资源锚点修复](../history/implementation/combat/whip-keeping-first-impact-anchor-fix-20261017.md)纠正资源回执后混用原选中敌人与施法者范围锚点的公共身份校验。原八个最小场景补入真实Map同类首命中资源回调后，修改前复现同因取消、修改后全部通过；必要增量编译/单文件reuse及五服务完整依赖/认证健康核对通过。原输入敌人身份和资源一次接纳保留。最新[正常结束提示修复](../history/implementation/combat/whip-keeping-quiet-end-20261017.md)区分bit36正常Completed与真实Cancelled：前者复用当前S63186/reason10活动保持清理且不产生取消文本，后者保留reason0。范围八例与生命周期五例故障最小复现、必要编译/五文件reuse及完整五服务发布核对通过；本聊天用户已确认当前快鞭乱舞能持续释放且动作无卡顿，限本次测试角色；[与我流的对照](../history/implementation/combat/whip-tachi-continuity-comparison-20261017.md)核对了bit36保持入口与只起手一次、我流逐轮完整起手的差异。最新[47941真实协议验证](../history/validation/whip-native-47941-20261017.md)确认三木桩持续群伤、121005叠层、每次施法血能一次增量、reason10自然收尾及重复施放；客户端自然结束/松开后的红字和特效仍须画面验收，其它体型及组合待集中测试。

[破风横扫父伤害与顺序修正](../history/implementation/combat/whip-wave-parent-damage-order-20261017.md)取代旧纯发生器候选。按kind18及关联无动作直线投射物资格，将当前动作前段辅助键映射为一次发波阶段，父正式EffectKey保留完整本体伤害预算；同一计划先完成一次首命中资源接纳、同时发各独立子cast/S47988，再在后段横扫键走公共有序效果、护盾/HP/奖励链。子波仍按自己的长度/宽/速度推进，父完整原生动作只起手一次；没有技能ID成功分支。当前四体型2194原0.26秒前键/约1.18秒正式hit，经既有十分秒候选调度为0.2秒/1.1秒。基础/变体、单波/多波与四体型16个故障最小场景通过；乱舞投影后拒绝下一技能也经公共规范宏匹配修复，相关八个最小场景通过，未重放位移或放开未知宏；最终必要生产编译、五文件reuse及完整五服务依赖/健康核对通过。最新47941真实协议中，左专精正常授予后乱舞→横扫两轮均未误挡，每轮三波/九子伤/三本体及121010增加，波发射早于本体HP命中；客户端动作起点、变体父空时长与子同根持续时间、移动/碰撞/PvP及其它关联组合仍待验证；[旧发波实现](../history/implementation/combat/whip-wave-launch-correction-20261017.md)和原失败保留追溯。

法书幽能链已发布并有真实生成/队尾消费：selector2读取当前行增量，达到50生成，阈值依据当前TextIndex5812；selector3沿准确队尾临时授予隐藏技能，继承登记控制器等级进入公共Formula，成功OnCast只消费一项，revision防止迟到输入消费新队尾，S37227独立发布。真实左系36请求32次生成覆盖六族，图腾/环绕及吸魂存续后的后继输入分别取得原生效果和HP证据。溢出归零、满队淘汰及随机权重的历史来源保留为候选；不继续以已停用V15补齐。全三槽LIFO、全部轨道/系数、主副武、中断/跨图和图形验收未因此通过。协议与原候选来源见[法书幽能与队列](../protocols/book-void.18.0.1.58.md)、[极意续查](../history/implementation/combat/book-void-mastery-generation-20261016.md)，最新有限范围见[六职业边界](../history/validation/six-profession-acceptance-boundaries-20261018.md#法书)。

1021怪物方向的[实际命中与共同HP修复](../history/implementation/combat/monster-siphon-actual-hit-direction-cut11-20261018.md)已发布：怪物从同一HP提案捕获实际切片损失，完整普通生物→存活内存玩家可在原批次恢复施法者，玩家→生物原方向保留；未知、owned/PVP及非内存受害者仍拒绝。真实恢复提交后写准确incarnation/cast/slice/effect预算定位行，不重复扣HP或补协议。45903的59119已在真实五人场次取得正伤、受害者本人负HP、typed实际恢复及Boss正HP闭合，见[C16 B002独审](../history/validation/boss-cut16-002-b-two-wins-recovery-audit-20261018.md)。[观察门](../history/implementation/combat/boss-siphon-native-observer-cut11-20261018.md)保持严格；Miss、致死skip、overheal0、Roam归巢和静态Gaps0均不能替代实际吸收。

生物效果来源资格按[期限安装账修复](../history/implementation/combat/biology-source-expiry-ownership-cut12-20261018.md)区分实际安装来源和当前有效数值。完整known堆叠、source/incarnation、ClockFault及核心门保持；未到期basic实例须有同owner/incarnation、Combat producer、instanceGuid的真实行及当前有效frame，已到期而未Cleanup的正式实例只以准确安装行证明来源，不恢复过期数值或提前推进其它owner。ReadSnapshot选择预编译时间帧，不Sweep安装账；无sink、异instance/代次/producer和diagnostic-only来源继续拒绝。共同周期HP拒绝带准确source及资格阶段，普通生物正HP提交诊断包含origin/HP前后/AI return/StepId，供区分真实恢复、归巢和显示校正。[C12发布](../history/deployments/ten-profession-native012-20261018.md)的期限前后及负例纯值回归通过；C10 B2死亡前owner2960故障原件保留，具体50435临界关联仍为推断。C16 B007四场范围内双日志时钟/发布故障门及正常释放后的batch-final门已通过，见[联合验收](../history/validation/ten-profession-eidolon-boss-20261018.md)；它不证明旧精确临界序列或全部时序组合已重放，也不宣称全Map零故障。

## 公用空中技能

已习得kind13/mask0、targetMode1、无伤害且根命令为单一滑翔或急降的能力，复用普通技能Formula/模型时间线、场景预约与提交、效果图和冷却出口；没有技能ID成功分支。翔天术/急降现已由原C41097自身施法入口接入，动作来自当前KFM/Motion；1809冲刺经过公共碰撞，1997/1996、2051移动贡献、1081疲惫子效果与2204冷却修饰沿现有公共效果生命周期执行。

滑翔先验证现存普通空中运动和新鲜高度报告，在真正接纳后把报告与当前租约、准确flight及本次施法绑定。当前651的hit约466ms，公共候选按tenths调度，不能在效果点重新要求250ms内报告。急降复用已有Jumping/Gliding，不要求新报告；重复滑翔、普通跳跃覆盖滑翔/急降、受控/失效来源均拒绝。自然估计落地、控制/死亡与退场清理共用来源移除，公用空中动作不触发武器攻击事件。

S47983按发送时刻投影当前高度/参数，活动快照补给已可呈现的实体，序号游标与状态标识避免每次观察重启物理。普通玩家完整外观/AOI仍是独立能力，未由空中快照补成完整多人实体呈现。当前水平碰撞与起跳支撑面估计继续作为边界，未恢复真实三维坡面/屋顶/水域落点；当前低等级时序准入不擅自扩成100级及以上冷却公式。源码、当前样本核对及待集中测试见[执行链闭环](../history/implementation/combat/player-glide-dive-execution-20261016.md)，未部署或实机验收。

## Buff、死亡与取消

Buff实例绑定来源、目标incarnation、周期/到期与贡献版本，移除/离场撤销准确来源。效果执行范围、观察缓存、恢复/过期发布和清场退休共用出口，不能留孤立计时器或因施法者离场无条件抹掉所有目标效果。AC生命周期对照中尚未实施的策略不写作本项目已实现。

永久被动同时含2301/2304授予与1823清理时，技能授予/替换继续归Game资产owner；Map通过显式`PassiveSourceLifecycle`投影执行真实移除。当前支持kind1、无周期/事件且仅含这两类能力的完整来源，复用既有被动根准入、来源实例与召唤依赖退休；相同来源不重放Once，撤销只退休该被动来源，重新接入才再次清理。普通整效的未映射2301诊断仍保留，不能把来源marker当作命令已执行。[镰刀专精来源清理](../history/implementation/combat/scythe-expert-source-removal-20261017.md)已在两个真实召唤owner间验证旧根/本人三宠清除、其他owner保留、重复/撤销/重入及新授予技能的公共施法；源准入时清理属于显式本地生命周期候选。

纯正向3032短包装若只有一份Once及相同周期副本、实际有限寿命不超过一个周期，资源按Once提交一次，最后周期不重复授予；原Buff/Clock/到期清理保留。长寿命正向生产、爆发负向周期费用和带其它能力的效果继续原公共执行。[血魂退款修复](../history/implementation/combat/whip-protocol-observation-repair-20261017.md#53000退款短包装重复提交修复)已用当前1–5魂退款节点及500ms/1000ms迟到帧验证退款总量、到期与不重放；正常授予53000后，2–5魂均取得准确Buff、真实正HP/S219恢复及资源提交的严格原生回执，其中2–4魂本次退款为N、5魂归零。当前原值、候选算法与官服算法边界保留，未列出的概率结果不由这些单次正例推定通过。

[死亡Buff清理时间基准](../history/implementation/combat/death-buff-cleanup-scene-clock-20261017.md)已修正：死亡移除提案显式使用当前场景`elapsed`，使End子效果创建与通知准备同帧，避免沿用Runtime旧时间触发过期新增异常并停止场景线程。施法者/死亡目标、0/0.1/1秒子效果六个专项机制场景通过，有限时长守卫和准确拥有者退休保留；独立必要编译及生产文件reuse通过。已有授权恢复记录包含该修正，本轮只读核对五服务Ready，没有重复启停/部署；完整技能、现场准确子实例和原生实机范围仍独立待验。

死亡、技能终态、控制/移动打断与恢复分别在Map处理，相关资产提交由Game共同确认。[怪物范围受击初始化门](../history/implementation/combat/monster-initializing-victims-20261018.md)已补公共源码：活initializing/退休身份不进入受击集合，已发布目标的正常预约保留切片等待；必要编译及圆/线最小组待同批执行。当前只把实际支持子集的原生表现标清，附近复活不能代表所有复活方式完成。异常双方故障与真实UI按具体构建验收。

自身targetMode1的准确2215来源可通过[纯属性附加公共入口](../history/implementation/combat/self-spell-hit-attribute-source-20261017.md)加入原根同一提案：原定义先按能力分类，事件、执行marker、资源时钟及其它能力不先送纯属性编译；仅对真正纯属性候选施加编译、冲突时长、来源帧与参考等级门，未知/缺失纯属性仍定位拒绝。本次输入根须确实Added/Refreshed且准确实例在staged终态存活，Added按Before、Refreshed按After解析，0/1血抑制、切换关闭和同批移除均不重挂附加。144535双刀51804被事件51845误拒绝的分类回归已修复；新focused确认真实右60完整来源、51804/120512/51127本人根图/type11804及51806本体一次提交，原Whip来源正反、0/1、toggle、End、普通发生器/爆发等时钟全部通过。64定义/八自体检查只证helper隔离，包含互斥未授予键，不代表同时授予或64次玩法验收。首个CS0411测试编译失败及夹具缺Map移动基线失败均保留，夹具现从真实profile按正常Map入口提供速度。新构建已部署核对，152057真实51804四根/51845来源及fresh51802→51812正例闭合，17次前缀不代表整轮完成；原Whip144214的121034新增/清理证据独立保留。

此前已部署的Whip修复经[144214原生补跑](../history/implementation/combat/self-spell-hit-attribute-source-20261017.md#修复后原生新增与清理)确认本人121034准确新增及同SourceKey449移除、End121103清理，两个主请求零拒绝/失败/取消，保持仅一动作和一次正常reason10。血能开启窗5→3、间隔自然扣到2、保持再2→0；五次52987准备经[公共冷却接收时钟修复](../history/validation/four-profession-native-cooldown-20261017.md)后均正常接纳并真实释放清理。该旧批通过与132745缺失、原Cooldown拒绝及144535未完成前缀分别保留，不代称本次进阶批次完成。图形属性/图标、官服算法及未列组合仍须各自证据。

## 撼魂弦、幻龙偶与攻击事件公共能力

两族当前定义共用selector10/27时，先按准确weapon mask与完整参数形状选择typed hook；多匹配明确诊断。撼魂弦的有序三音队列、隐藏释放的准确controller学习继承及消费已纳入原Runtime.Owner和共同提案，当前S51698按u16条数/u16音符走self-only初始同步及变化发布。三音FIFO和施法接纳产生时点为显式本地候选。

幻龙偶沿当前selector11..18/19..26与准确spell-group配对，普通/增强共用基技学习资格及CD。两翼先填充、下一次施法转换；量尺100由当前UI确认，每翼增量采用当前Parameter978原值的显式候选映射，未确认其业务语义，不硬编码缺失回退。下一击增强、比例/均衡、解印和冷却沿实际自持效果图，S39648按u16翼数/u8翼序列/u8粉/u8蓝发布；无独立资源数据库或冷却计时器。

7015指定技能禁用只由实际存活来源实例拥有，正常技能和内建跳跃共用入口，取消/到期/死亡清理沿公共生命周期。trigger16已统一永久事件Catalog、跨进程来源和攻击后自身出口。raw0x10仅为完整有限纯属性叠层及受控自身End子图提供typed暴击消费；critical回执在该攻击普通proc提交后读取实时准确实例，清除全部层并经公共Cleanup执行End。完整单层event的3104自身防重条件只观察活event实例，不把永久登记marker视作活Buff，其余subject语义保持原规则。

有限event view不再因自身7002重复生成永久来源生命周期，End由准确有限实例唯一拥有。未知raw0x4仅在当前完整受击/自身/单层/有限2034减伤能力下使用公共刷新与到期撤销；其它图仍拒绝。这两项为source-recheck002失败后修正，属于production008之后的下一节点，未由旧构建或源资格通过替代实打。

四族[资源原生矩阵与独立驱动](../findings/remaining-resource-native-matrix-20261019.md)强制实际public Catalog资格，使用正值controller/base与原生资源/活来源观察；隐藏请求标为protocol-driven candidate，不写永久登记。幻龙偶比例冷却按同类完整集合撤销；升龙棍隐藏定义沿当前BaseSkill原CD及共同owner。Linked无直接伤害的[自体根能力](../findings/remaining-linked-self-roots-20261019.md)按完整普通selector/目标/图处理，命中后共用准确caster提案和既有生命周期。上述公共源码/驱动已进入070b/071c新节点，实际效果仅按各独立新批范围验收，不能据node009或编译状态宣称已验。

撼魂弦[kind6生成终端](../findings/remaining-resonance-generated-sequences-20261019.md)通过实际1999来源在同一proposal补入当前完整三值FIFO，不授予普通kind6学习/施放资格；123/311与正常同色释放及文案的冲突保留，60001空参不借同组放行。[双枪逐来源复核](../findings/remaining-dual-pistol-native-audit-20261019.md)保留左trap51954资格失败、右实际trap周期HP及中心攻击的目标校正；后续3109中性资格只证明成功编译的完整typed条件，不改条件裁定，也不把后续源码当作011/013实打成果。

当前资源依据和候选见[本批记录](../findings/remaining-string-dragon-puppet-resources-20261019.md)，最新发布与实际结果按本页后段node180及182有限记录。此前[node047](../history/deployments/remaining-professions-public-node047-20261019.md)的固定Clock修复、完整产物与原枚举遗漏保留为其发布历史，不再用作当前运行版本；node034/040的[036–038](../history/validation/remaining-starball-source-cannon-native-036-038-20261019.md)拒绝不回填。继承子来源/期限、拥有者召唤阶段及2115按各自候选与真实新批分开验收。

[原生窗口/资源批次](../history/validation/remaining-professions-native-node011-20261019.md)保留实际接纳、伤害、冷却拒绝、间接资源输入及失败校正。[水晶019](../history/validation/remaining-cannon-held-clock-019-20261019.md)同属node014，实际准备至keyup1450.0171ms、准确owner水晶出生、施法者真实恢复+1711及约10秒未退场已观察；该恢复来自施法者图，空AI载体没有自动队友治疗技能，完整30秒及替换/死亡/离线退休未由该批通过。[源核炮021/022](../history/validation/remaining-source-cannon-finite-recheck-20261019.md)确认准确父/linked伤害与负HP、冰系前置消费及有限状态生灭；原021/022当时的2162子效果缺消费者、2163模式完整图拒绝以及2164数值因果未隔离，以及模式临时技能/施法材料/完整期限等边界继续保留。node023新阶段不补验019或021/022；[025/026有限复测](../history/validation/remaining-cannon-owned-lifetime-025-026-20261019.md)已由新批实际通过base先清旧后构造、有限父源跨短外层存活及自然撤源/载体退场；025炮塔17次AI cast产生119条结果1461313，与敌方HP−1461313闭合，026本人+1711及空闲水晶无虚构攻击/队友恢复AI分别保留。可见驻留29.6608988/30.6441868秒不证明出生后精确30秒；同slot替换、owner死亡、存活时自然离线退休及其它召唤仍未验，025他源112837→45926背景faulted也未闭合为全场景稳定通过。

[星天球030/031](../history/validation/remaining-starball-native-left-right-030-031-20261019.md)保留32实际输入的伤害/资源/准备与六解放11133拒绝，036保留−3子状态提交失败。node040的[042](../history/validation/remaining-starball-buff-left-042-20261019.md)仅确认七根加入；[044](../history/validation/remaining-starball-finite-lifetime-left-044-20261019.md)另批完整45秒窗口确认53319七根准确源480自然撤除及尾窗无重加，资源12→0→逐步12，不能当3036一次返还。[045](../history/validation/remaining-starball-periodic-failure-right-045-20261019.md)53318六根加入、初始HP+2883成立，但首周期及后续提交明确拒绝；node047修复继承子Clock固定父绝对期限；[049独立45秒复测](../history/validation/remaining-starball-fixed-clock-periodic-right-049-20261019.md)实际初始+2883及24组双支付（48条各+262）共+15459、未饱和，末组约半秒后支付、六根准确源447自然撤除及尾窗不重加成立。045仍为原失败，不能回填；HP双帧不编码效果GUID，不能据此硬分配每条根。11128条件、11133/11134终端、3036/3037、全部解放数值和NoBuff/refresh分支仍未补验。

[手里剑032/033](../history/validation/remaining-shuriken-native-left-right-032-033-20261019.md)已分开本体、分身、52750地场尾段与周期HP，52701为明确Miss；52709与52789各自首门拒绝。旧52704虽有伤害，原驱动未识别目标上下文准备且没有keyup，完整蓄力未验；37551遗漏不能推断资源0。三个分身出生首帧S8941缺额及第二分身完整寿命仍保留；[公共首帧发布源码修复](../findings/monster-skill-newborn-source-publication-20261019.md)未由旧批补验。

[源核炮037/038](../history/validation/remaining-starball-source-cannon-native-036-038-20261019.md)保留模式父2115拒绝/三子未发及六普通技1216953与HP闭合，2164状态生灭/2162加入不等于元素数值通过。node040的[043左模式](../history/validation/remaining-source-cannon-mode-left-043-20261019.md)父五根600t及真实正登记后三子准入，主165603+52427触发59635+120731的S45144周期12573=敌HP−237811；[046右模式](../history/validation/remaining-source-cannon-mode-right-046-20261019.md)父六根591t及三子真实正登记/准入，本体176193+52426触发60754+52431周期816286=−1053233，其中99556周期发生在父自体窗口，不能被receipt自体HP0忽略。[055/056完整尾窗](../history/validation/remaining-source-cannon-mode-lifetime-055-056-20261019.md)另批核实两路准确父源自然撤除、三临时键由正值登记变为完整LearnedSet缺席，原快捷栏尾段不变；资料600t的可见驻留约59.48/59.23秒，不称出生后精确60秒。右侧尾窗43条52431/负HP3314580闭合，撤源后约20秒无新HP或重加；左尾窗无HP。2115非零donor数值、切换替换、材料施法及完整条件仍待验。

[道路018汇总与独审](../history/validation/remaining-professions-road-native-union-018-20261019.md)已确认十一真实角色34配置覆盖630个职业/位置组合的原生学习和保存；含11自动中心、34次Learn及23次Reset各13000，输入前真实金币、选择、准确owner epoch与实际Confirmed逐配置相符。首次入场初始化及战弓精确重放均有原帧，旧013误判与015未入场不计通过；审计未fresh查询PG，重放也不证明整会话资产version不变。各配置依当前85级预算26合法连通，既有开放/预算的V15候选来源标签保留，不升级官服公式。来源与学习保存资格不升级为逐节点战斗效果；全部职业特性、技能、左右/通用专精、Road触发与三队装备/源神/Boss集中验证继续进行，源码和协议读取不能替代玩法或图形验收。

## 性能与验证

双手斧[公共修复](../history/implementation/combat/axe-scythe-protocol-repair-20261017.md)按原值区分无动作自身效果与直接攻击，保留旋风原element及周期子根；1999复用伤害、附加根和shape14地带执行器，2001按当前原值/说明映射HP上限平值，2002保持百分比。2001复用完整属性计划、同实例刷新和到期HP封顶，不隐含治疗；shape14周期/寿命仍为明确本地候选。实际场景已覆盖近远/新生目标、周期伤害、附加根、正常到期停伤及来源退出不转移给替换lease。准确self-cut保护保留自身NoMagic之后的公共施法门，嘲讽的准确caster/AI/期限仍由原生命周期拥有。[此前原生探测](../history/validation/axe-live-dummy-protocol-20261017.md)及后续接纳零周期伤害的失败原文保留；源码/离线机制修复不替代更新后native矩阵。52876连续次数、严重迟到后的周期预算延长及图形客户端仍有独立边界。

1999追加自体根另按完整能力区分纯属性与有限标记生命周期：后者仅接受当前Kind1、无周期/事件的已编译条件、本人End子根、条件标记子集及无宏叶子，闭包逐节点校验缺失、环、深度、有限时长与全部执行槽；外部目标、HP、位移、召唤、技能授予及未知宏仍拒绝。原生拳刃左027已实际接纳52836后因50553→51118的120884条件/End标记根被旧纯属性门中止，原失败保留。公共能力复用原ApplyRoot、Clock与End，资格正负门窄测试、必要构建及发布已完成；[修复029](../history/validation/skill-release-fist-public-fixes-20261020.md#52836原故障及公共1999修复)通过真实红1/蓝3准备，准确消费、追加伤害、本人有限根到期与红/蓝补回闭合，不把027红3/蓝1改称同一层数复验。原始66..68仍为未确认字段，本人执行阶段和概率/持续时间解释仅为显式本地候选；完整层数、倍率与次数机制另验。

持续技能的每个已开始周期统一等待`max(Motion End, LastHit)`后才正常结束或进入下周期；停止、目标丢失清理和最大期限尾段复用同一门，死亡/控制/移动等取消保持原有即时规则。`TryAdvance`自身校验End下界，期限后不再产生命中。keeping边界窄测试及必要构建/发布已完成；拳刃左030真实Stop、同cast/cycle的最后动作尾段、reason10和发包前时钟已闭合。旧028虽有伤害但缺End仍不通过，最大期限/资源耗尽等真实终止条件不由本次主动停止补验。

[四职业组队47941集中验证](../history/validation/four-profession-party-protocol-20261017.md)统一记录四人同场轮转、并行请求、死亡/复活、非法目标、离队新增益排除和退选重进的实际运行范围。GM队伍设置复用Game/Map共同完成及既有公共成员判定，仅在进程内有效，不表示玩家邀请或持久化队伍协议。御神鞭52551–52559基础技能、普通与正常豪饮授予后的2–5魂，以及两专精当前1/30/60档位合法技能/未授予拒绝边界已有[严格原生证据](../history/implementation/combat/whip-protocol-observation-repair-20261017.md#本轮最终原生范围)：左1/60、右30/60完整行通过，左30仅补唯一52982的最小三请求，右1由合法前缀与通用备料修复后的尾部共同覆盖，原整轮失败保留。[血能突破50486整节点](../history/implementation/combat/whip-protocol-observation-repair-20261017.md#血能突破正常授予五变种)经正常原生学习后，52987–52991五个准确本体正例及五个撤旧键明确拒绝也已严格通过并释放清理；这是永久道路替换，不依赖Form8临时登记。拒绝窗中的旧DOT按来源/技能另计，不能据共享负HP误报本技成功。攻击要求准确本体、全部必需子结果和对应HP，辅助要求准确来源Buff；[消费图观察器](../history/validation/whip-native-miss-observer-20261017.md)沿当前真实子根及Once/End图限制单次合法准备，禁止借Prior拼齐结果，最终统一构建与checker通过。上述不扩大为图形客户端UI/特效、官服算法、同角色两分支切换或未列出的概率/异常组合验收。

双刀的[公共链核对](../history/implementation/combat/dual-blade-public-chain-20261016.md)和[额外技能/层数续查](../history/implementation/combat/dual-blade-linked-back-stack-20261016.md)已接完整原始状态类型、施法者条件、周期组修正/闪躲上限、瞬影杀额外技能背后位移与产气共同提案、散华雪Reset旧ID层数条件和公共背击候选。当前参数与说明冲突分开记录。

[本次公共链续接](../history/implementation/combat/dual-blade-public-boundary-completion-20261016.md)按统一C/S边界采用bit45强制背击映射，既有倍率/取整源于历史V15参考，待当前依据复核，不再强追客户端裁定消费者。已确认的[原生背击表现](../history/research/impact/dual-blade-back-client-boundaries-20261016.md)保留：公共结果出口现在消费已结算BackAttack并发送0x400，保留普通橙色/暴击黄色优先、首段/后续Field57及已有伤害分片。迅影印记11109耗材复用Game/Map共同完成；队伍增益互斥、来源撤销与副武重置复用[公共职业效果生命周期](../history/implementation/combat/scythe-team-buff-lifecycle-20261016.md)，不再列作源码缺口。

[主武中心授予续查](../history/implementation/combat/dual-blade-center-grants-20261016.md)已从C_AdventureRoad原始key5/原7确认中心五项50368、50737、62343、51852、51854；修复普通被动2215投影缺失导致整节点挂起，AdventureRoad/WeaponExpert共用原解码与来源账本。头目攻防、印记替换51853、两技能组附加120517及51854→51855攻击叠层现已接公共链，不再列作缺生产/授予来源。当前附加参数7/7的既有概率/倍率解释源于历史V15参考，待复核，与说明5%保留差异；51853取闪躲3%/移动3%，51855按当前指定组5%/层、穿透100、五层/5秒/1.3秒冷却。来源撤销停止后续事件，已生成临时效果沿原寿命；没有按ID硬挂。该批Game/Map增量编译及三文件复用检查通过；数值、复杂时序与实机仍有独立边界，后续完整被动资格与真实触发闭环见上文。

[严格协议矩阵](../history/validation/dual-blade-selector-matrix-20261017.md#十一技能的最终原生覆盖)已覆盖双刀51801–51811：2907–2912提供51801–51806有效前缀，修复部署后的2919–2923五项补跑exit0并释放清理。攻击均有准确本体伤害与目标HP，辅助有当前有效根；51803另发布120538，51807本人恢复1490及准确51813子伤，51810真实120521前置、120523和51814子伤闭合。51810/51811均经原生分支选择与正值登记，选择前未授予及换另一支撤销后均明确拒绝无伤。早期[原生探测](../history/validation/dual-blade-native-skill-probe-20261017.md)及2913真实取消仍保留失败；十一项是跨批次有效结果组合，未把原失败整run改称exit0。原生本轮子链为正命中，强制Miss/致死来自纯场景；复杂数值、全部组合与图形客户端动画/图标/飘字仍有独立边界。

镰刀沿[公共技能链](../history/implementation/combat/scythe-skill-integration-20261016.md)支持主武根替换/继承、DOT、冰冻、次数盾、shape14、关系模式7/8、召唤物治疗、即时HP、受击次数与指定亡灵攻击；[六选三与死亡保护](../history/implementation/combat/scythe-selection-death-protection-20261016.md)复用当前选择资料、准确召唤来源、HP消费/恢复和统一保护生命周期。[队伍增益与副武清理](../history/implementation/combat/scythe-team-buff-lifecycle-20261016.md)继续按准确施法来源与旧受益者共同提交。当前3201嘲讽已有真实AI生命周期；公共资格识别同槽已编译嘲讽，只证明其不改变技能等级/持续时间，不重放命令。[52507有宠/无宠对照](../history/validation/axe-scythe-strict-probes-20261017.md#52507接纳无本体伤害的公共资格修复)已验证目标挂真实51339时仍有本体三段HP提交，宠物伤害不能冒充本体成功。无动作target4的[指定召唤攻击入口](../history/implementation/combat/scythe-target-command-entry-20261017.md)只按完整已编译纯命令能力接入即时公共提交，保留普通CD、准确owner/目标资格与明确失败Start，不造action0或本体伤害。真实三宠18米A/B离线对照及空宠、其他owner与失效目标/来源反例通过；随后独立native已确认空宠/非法目标明确拒绝、正常Start与冷却发布且无action0/本体伪伤害。本人实际52501攻击存活A后，三只准确owner宠仍各自以当前target4直接技能打B，最后才移除A确认普通选择；本次fixture已释放清理。原失败保留，完整观测窗HP不归因为命令本体，图形客户端与官服算法仍待各自证据。

镰刀专精混合授予/1823的公共修复见上文来源生命周期；左右分支的新技能与替换集已有当前Catalog和离线场景证据，真实native授予与完整施法仍按严格矩阵验收。[早期47941探测](../history/validation/scythe-native-dummy-probe-20261017.md)中的选择器诊断、S002异常和owner未释放记录保留为历史失败，不再作为3201消费者仍缺失的现行描述。出生字段/模板等级、来源离场策略、全部队伍受益与图形表现仍保留各自候选或待验边界。

百人混合战斗已执行限定主窗与精确资产/退休断言，但混合负载仍扩大无关角色延迟，公共计算/分配压力未解决。无关购买/保存不得阻挡实时战斗；真实耗材或版本依赖继续保序。后续验证以用户安排的战斗/移动混合场景为准，不以购买p95或编译宣告流畅。


[手里剑050](../history/validation/remaining-shuriken-held-left-050-20261019.md)按真实目标context的S40994起算持有1450.011ms，52704本体46489与clone286790合计333279闭合；本人旧52996准确撤除与新52995加入分别记录。[052/053](../history/validation/remaining-shuriken-left-right-052-053-20261019.md)两路普通实际结果、clone出生先于结果与HP来源已拆分，52702 Miss及被拒52791/52789的窗口负HP均不归本体。2144对已有重复Buff的合法不替换原被提升为attack提案故障；后续源码复用原正常拒绝分类作no-op，保留GUID/期限/stack，不按ID例外。该新源码和下面shape13均未用node047原批伪作修复后验收。

玩家关联放射子技能新增[完整 shape13 公共候选](../findings/linked-player-radial-shape13-20261019.md)：按当前父链接/同 mask、kind2/18、target4、action−1、完整根图和有限几何资格建立一组射线，复用方向飞行、障碍、准确 owner/目标及共同 HP/C_Spell 结果；S16863 传完整 XY 端点。原42控制射线几何，不乘伤害；原49未作 TTL；整组准确目标去重、宽度及服务器飞行/预算是本地候选。8文件复用/10文件差异检查与070b构建发布完成；[074–077新批](../history/validation/remaining-shuriken-radial-and-proc-074-077-20261019.md)另核074合法能量拒绝、右52789父65423/子52790有效Miss、左52791父72946/子41362与其余来源分账。两条79-byte S16863均完整5X/5Y、半径35/圆周间隔72°，实际扣能与当前marker/影武者存在；仅覆盖单目标重叠中心去重。077首次52800/source487加入70t后仍有三条正结果，无attack故障，只是首次proc后有限稳定，未证明第二次20%重复抽样。052/053原拒绝不回填；多目标/障碍/死亡/图形及2144重复、低级/冲突反例仍待验。

[战弓/太刀078–083](../history/validation/remaining-bow-tachi-native-078-083-20261019.md)继续按真实来源拆分：战弓两路8/9、7/9，成功蓄力均有实际S40994/keyup，52309三动作/18本体结果145552与其它效果分账；52301/52310当批分别被完整蓄力根/orbit门拒绝。太刀两路8/10、9/10，52421原1.5经整数前缀映射、实收1t准备；52424与08352406均是实际Miss。082短1秒窗第五步SkillPending且后两步未发，083合法六步后52409四动作/16本体120200加旧DOT12684与HP闭合，Map确认为release（原生StopReason0/receipt取消计数仍保留）。自体52304/52403回执跟本人为0，其窗旧周期敌HP−11712/−8535另记；52308/52408只计状态、正恢复未验。52879命中后关联飞行未由这些070b原件补验，后续node100的新批结果另列；全部效果与数值/多人/机制Boss范围仍待覆盖。

[node100修后102–104](../history/validation/remaining-bow-tachi-public-fixes-102-104-20261019.md)分别取得52301左/右本体70295/58532加唯一51135额外70501/64125，敌HP闭合140796/122657；实际满蓄15t与keyup都有原帧，Action先于keyup不强归因。52310父72927、52860五正一Miss合5559、54570五条36385=114871，有限三lap与准确父撤除/尾窗无晚发成立，定身和field退休时刻未实证。52879保留三键39108、单目标独立52880=31885，总HP70993；只验一波，未证明上限3、全Miss、退场或图形。三批实际Confirmed保留，旧078–081失败不回填。

当前十一职业公共入口已发布[node220](../history/deployments/remaining-professions-public-node220-20261019.md)：按完整当前数据资格修复右专精51000后续52748固定替身，并补原生移动中断准备/持续技能的typed取消原因；原node190精确零方向接触候选、180时钟代次、退休负向周期来源/NPC队列接线继续追溯。编译/发布与新批真实效果分开，普通非零方向战斗不代替精确同点分支；旧取消原文不因新增诊断回填。此前node100/130/150/160/170各批及旧062未知根按独立历史保留。[太刀121三目标](../history/validation/remaining-tachi-stagger-three-targets-121-20261019.md)实际9本体与3波/5子结果合HP286642，第四目标、全Miss、死亡/退出和几何算法仍未验。

[双枪132/132b](../history/validation/remaining-pistol-blackhole-native-132-132b-20261019.md)保留左侧零输入；右三目标HP296438、两条真实拉拽及短子根撤销成立，caster与中心同点未验独立锚点。[137](../history/validation/remaining-pistol-traps-fifo-left-137-20261019.md)两次FIFO队首消费/后缀/追加与黑炎18条周期113238成立，寒霜28次拒绝保留；[162](../history/validation/remaining-frost-trap-retirement-162-20261019.md)准确退休但敌伤0、[172](../history/validation/remaining-frost-trap-residual-172-20261019.md)仅首tick6291的失败也不回填。[182](../history/validation/remaining-frost-trap-residual-182-20261019.md)才确认原trap/sourceKey457、六条51208各6291与敌HP−37746闭合，末次先于状态Remove约2.4ms、余下34.27秒无额外结果；首条在Map退休后但observer Remove前，其余五条在Remove后。刷新、owner退出/死亡、分流与全部trap效果未覆盖。

[火炮110/134](../history/validation/remaining-cannon-grant-source-110-134-20261019.md)保留旧授技/required1取消；[153](../history/validation/remaining-cannon-assembly-153-20261019.md)新批实际52882 effect-only根、本人+1786与119条新机枪塔伤害1529724分别闭合，有限父撤除/停伤/载体退场成立，原图没有第二个水晶不得补造。[163](../history/validation/remaining-cannon-projectile-end-right-163-20261019.md)的52867/52869仅Catalog资格、零实际发射仍为原失败；[173/174](../history/validation/remaining-cannon-timed-vector-173-174-20261019.md)区分173未选敌无AI与174真实52101→52110选敌前置，后者完整两轮52866→52867→52869消费后才refill，后两技能各两次单次End正结果。召唤物伤害2735571与主人装备42620周期265026分开，合敌HP−3000597；不反推装备35%概率或把状态120874/400t当无限召唤物的寿命，旅行/碰撞及撤源尾窗未验。

[升龙棍108/109/133](../history/validation/remaining-dragon-staff-108-109-133-20261019.md)旧拒绝保留，133右十输入、122080在0档加入/撤销及主Miss后二跳/HP成立；[014/140/141](../history/validation/remaining-dragon-staff-hidden-014-140-141-20261019.md)另核正负两侧0→±5→±10→0→±5、准确平衡marker及合法隐藏正伤43832/42159，旧014真实Miss不回填，隐藏请求属于协议驱动候选，长marker到期和全部档位/数值未验。[手里剑139b](../history/validation/remaining-shuriken-radial-139b-20261019.md)实际父52789、子52790、52706周期及本人影武者52866共HP246772分账；只验一个受体，当前影武者AI引用与“重装毁灭者”技能说明冲突保留，不能改归旧炮塔。

[星天球154/155/156](../history/validation/remaining-starball-cleanup-held-154-155-156-20261019.md)新批分别通过左五根/右九根同source有限结束，右122623/122597短清理relay真实生灭及30秒尾窗不重加；135/136旧取消保留。两批资源2→0后逐步回12，不是11134一次返还。156是准确15t准备、1750ms真实keyup后才有53309 Action，未产生所选解放请求，不验GUI当前卡/轮替/选牌、11128/11133/11134数值或全部条件叶。

[幻龙偶105/106](../history/validation/remaining-puppet-resource-105-106-20261019.md)保留真实50/50平衡释放、解印/阻断结束后的再产翼；强化/阻断内攻击及长120333仍未验。[撼魂弦107](../history/validation/remaining-string-resource-107-20261019.md)222消费为Miss、333为状态及受控End，不是治疗/盾量证明。[源核炮111](../history/validation/remaining-source-cannon-self-111-20261019.md)本人+2621和120698状态成立，精确本次扣1仍未闭合；[055/056](../history/validation/remaining-source-cannon-mode-lifetime-055-056-20261019.md)有限父撤源/撤键与右周期尾窗继续有效，2115非零donor和1%恢复因果未隔离。[战弓102/103](../history/validation/remaining-bow-tachi-public-fixes-102-104-20261019.md)正伤不替代2051/NoMove语义或实际定身移动输入验收。

C/D/E的[073纯计划](../history/validation/remaining-cde-loadout-catalog-plan-064-073-20261019.md)与[164–166实际准备](../history/validation/remaining-cde-loadouts-actual-164-165-166-20261019.md)分列：十一原身份C4/D4/E3、99个真实独立装备实例、不同套装/饰品及11个Level80/Star1 Owned/slot0均与完整同一计划一致，保留其它库存与进度；准备本身不证明自然成长或战斗事件。[183真实补给](../history/validation/remaining-cde-boss-supplies-183-20261019.md)已在十一原角色各发14320×200、合2200，原132物品实例和容器对象保留，原生与准确Confirmed后库存一致；后续真实战斗按原库存逐次扣量，不重置为200。

[187](../history/validation/cde-boss-C-43680-repeat1-187-20261019.md)/[188](../history/validation/cde-boss-C-43680-repeat2-188-20261019.md)是C队对43680的两个独立外部repeat，各有本场准确Boss、四个本次原宠和新的owner代次。阶段后真实姿态/自动开关及正常选敌，Boss自然死亡、100%/90%机制与多人受击、四成员和四原宠独立贡献、观察生命期存活、真实药品消耗和准确Confirmed释放均有限通过；并发HP不独占归因，友方动作窗不算精确治疗，全部技能/GUI仍未验。[185](../history/validation/cde-boss-C-43680-repeat1-185-20261019.md)混合恢复炮塔越过阶段、[186](../history/validation/cde-boss-C-43680-repeat1-186-20261019.md)缺自动技能前置的失败均保留；后续驱动补合法前置，不回填旧批成功。

[189](../history/validation/cde-boss-C-43460-repeat1-189-20261019.md)原宠零方向cast无原窗结果、[192](../history/validation/cde-boss-C-43460-formation-failure-192-20261019.md)拉怪前八向队形拒绝、[195/196](../history/validation/cde-boss-C-43460-initial-phase-failure-196-20261019.md)原固定窗未得同cast双正伤均保留。190公共精确零方向身体接触候选已发布，[222](../history/validation/retained2974-zero-direction-movement-cancel-222-223-20261019.md)已另用精确同点新54010双hit/本人HP有限核准，仍不回填旧战斗；细角度搜索和四人近身是合法测试战术，不改碰撞、双正伤/HP、生命、来源或预算门，不称近点安全距离通过。

C队[200](../history/validation/cde-boss-C-43460-repeat1-200-20261019.md)/[202](../history/validation/cde-boss-C-43460-repeat2-202-20261019.md)完成43460两场独立自然胜利，分别有56176同cast两人/四人自己的正伤和负HP及100%/95%新阶段/定时动作；[203](../history/validation/cde-boss-C-45903-repeat1-203-20261019.md)/[204](../history/validation/cde-boss-C-45903-repeat2-204-20261019.md)另完成45903两场100%/90%/70%阶段、59114/59115多人受击和严格吸血。typed精确cast/slice/effect提交分别actualDamage6165→预算/实际heal308、7212→360；同cut受体自己负HP与Boss正HP另证，后者仍为匿名相关。四成员和各场本次四原宠精确来源贡献、全保存尾窗存活、正常准确释放成立，只按各技能原伤害/动作/未验边界接受。

C六场及[D205–208旧有限击杀](../history/validation/cde-boss-D-limited-205-208-20261019.md)保留原范围；[本批225–227](../history/validation/cde-boss-D-final-batch-225-227-20261019.md)自己的CLI均exit0、四原宠/全员存活/各四药及准确Confirmed成立，225/227本场有限门通过，226原52701请求因effect52748 source-spell-modifier-consumer-unavailable拒绝，未通过硬诊断门。按目标格10/18 driver、9/18硬诊断，重复战不抵D45903或E，亦非完整稳定验收。225未出生替身，不核准该修复；226实际替身仍带新消费者缺口。原205/206/209右专精51000拒绝（非饰品授予）及[209真实死亡](../history/validation/cde-boss-D-45903-death-209-20261019.md)不回填，210未跑；203/204药消费与回复观察取消、204/206旧未知取消继续保留。

[209后受控治疗](../findings/remaining-controlled-friendly-recovery-209-20261019.md)只改tests公共资格：药优先，仅完整纯友方正HP图可用于Sustain控制期，拒绝召唤/敌法/未知未展开图，实际登记/资源/真CD/HP/原阶段预算和贡献门不放宽。h221只读实际准入2977/52914后，新225/226首2977→2978分别本人+9453/+10967及同额S219、对应120497/产音；其它窗混药或HP净额，source0无施法者字段，原SourceQualifiedRecovery=false不改。227共14次含13队友/1self，不扩大为每窗独占来源或D45903策略已够用。

[222/223](../history/validation/retained2974-zero-direction-movement-cancel-222-223-20261019.md)有限核准精确同点54010与新准备期移动取消原因，未验保持型cause；[224次数门](../history/validation/remaining-knuckle-repeat-exhaustion-224-20261019.md)另核四次完整接纳/第四完整CD/原窗第五Cooldown拒绝/自然恢复，201未第5原失败保留，不造native Remaining字段。[最终停止位点](../history/validation/remaining-professions-pause-checkpoint-20261019.md)记录227结束、228–230未发、E零场及角色保留；按用户要求停止后不启动新批，目标未完成。

## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [unified-attribute-producers-20261011](../history/implementation/combat/unified-attribute-producers-20261011.md)
- [法书幽能与虚空队列公共链](../history/implementation/combat/book-void-public-chain-20261016.md)
- [虚空的极意生成条件、权重与公共资格边界](../history/implementation/combat/book-void-mastery-generation-20261016.md)
- [unified-damage-modifier-completion-20261011](../history/implementation/combat/unified-damage-modifier-completion-20261011.md)
- [combat-priority-fixes-20261013](../history/implementation/combat/combat-priority-fixes-20261013.md)
- [five-service-skill-reserved-qualification-20261015](../history/implementation/services/five-service-skill-reserved-qualification-20261015.md)
- [five-service-mixed-combat-concentrated-test-20261015](../history/validation/five-service-mixed-combat-concentrated-test-20261015.md)
- [starball-cast-disconnect-20261016](../history/implementation/combat/starball-cast-disconnect-20261016.md)
- [whip-skill-integration-20261014](../history/implementation/combat/whip-skill-integration-20261014.md)
- [azerothcore-buff-lifecycle-comparison-20261014](../history/research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md)

当前逐项验收已按用户要求[暂停于194通过，后三项待入表](../history/validation/skill-release-user-pause-after-holy121-20261020.md)；实际保存、已取证待入表和最新角色释放分别记录，等待用户恢复。
