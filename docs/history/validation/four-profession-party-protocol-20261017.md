# 四职业组队47941协议集中验证（2026-10-17）

用户授权通过当前客户端协议模拟御神鞭、双刀、镰刀、双手斧组队战斗，逐项修复释放问题。按2026-10-18最新要求，后续测试直接使用当前开发PG真实持久账号/角色，每个账号分配不同职业，保留账号、角色、库存与进度，不再使用临时或内存夹具测试，也不执行测试数据删除。既有验证与失败原件仅保留历史，不逆称早先已删数据仍在。不创建额外schema、不做全量回归或备份，不连接V15。

## 当前状态与证据边界

本轮已分批取得64个职业主动键（含互斥替换）的合法来源正例，完整基础四人45请求通过；后续改用四个真实持久账号/角色，保留账号、库存和进度。当前真实限缩诊断001的33次输入及完整右60批次004的53次输入均已通过独立审计；004含31个不同轮转键、全轮32个不同输入键，45次接纳与8次预期拒绝，覆盖四人并发、非法目标、死亡/复活、队外排除、重入、52513三宠恢复与四角色同代Confirmed释放。活宠退选/重入补充001也已完整通过29次输入、三队友旧宠移除/新宠出生及owner正常换代，另组三宠恢复和四角色Confirmed通过；事后同五实例Ready/auth、47项依赖哈希、Gateway四端口、Pending/Unresolved均0。持久001/002/003原失败及异常退出Saved=false边界保留；展示故障阻断退休的公共修复及诊断已发布，003具体Buff身份冲突根因仍未知，后续通过不等于该冲突已修复。后续仅计划同四真实数据的五轮持续三宠与52504有界增强观测定位，不记为已执行或通过。源码、运行协议与图形客户端分别记证。

| 职业 | 分批累计合法主动键 | 主要已验机制 |
| --- | --- | --- |
| 御神鞭 | 23：52551–52561、52981–52983、52987–52992、52884/52885、53000 | 普通/豪饮各魂档、左右1/30/60、双品牌追加、五变种与旧键撤销、血能/爆发/121034加成及耗尽End清理 |
| 双刀 | 11：51801–51811 | 产气/层数、恢复与51813追加、左右授予及改选撤销；真实子Miss/致死另有公共机制定向证明 |
| 镰刀 | 16：52501–52513、52845–52847 | 六选三出生/自动攻击、52509独立指令、强化地带、三宠保护、合法50727替换及52513盾根/三宠恢复 |
| 双手斧 | 14：51501–51511、52873–52875 | 基础/两系、连招、旋风周期与51515自动派生、52876子结果及左60事件传输 |

上述是多批、多个合法来源角色累计，不是一个角色同时持有互斥64键；620xx共有/源神键及内部子技不计入主动键。辅助/召唤命令按准确效果验收，不要求虚构本体伤害。完整原帧位置与个别候选边界见下文。

当前样本game.bin SHA256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA256：`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；资料库通过`ClientResourceIdentity.DatabasePath`选择同一规范库。C表保留原值与布局，以下服务端算法属于本地映射/候选，不证明官服算法。

## 实现范围

- [御神鞭观测修复](../implementation/combat/whip-protocol-observation-repair-20261017.md)：修正S41655/61419/26144观测与正常授予同步；2002、零距离和53000合法来源专项。
- [双刀选择器与矩阵](dual-blade-selector-matrix-20261017.md)：2217当前真实技能原75归一；2202保留未知原键诊断，合法组正常投影；正常授予/撤销、层数、产气/治疗与追加链。
- [斧/镰公共修复](../implementation/combat/axe-scythe-protocol-repair-20261017.md)：无动作自身效果、周期范围1999、51520原附加根、2039受治疗桶、3201强制目标及召唤物mode0范围/定时队列。
- 通用`/gm team 队伍ID`，0离队。沿原生GM→Game规划→Map原命令/角色校验→两参与者共同完成→Map安装→Game社交投影；复用既有`PlayerTeamMemberships`和公共友方筛选。设置仅在进程内有效；退选/重进由Game seed重装，Game重启不承诺恢复。此管理入口不冒充玩家邀请、队伍窗口或持久化社交协议。

## 可执行入口与断言

当前`uv run --frozen task server:four-profession:wire`显式构建并执行真实持久四账号矩阵，不启停服务。固定右专精60（默认及`HXSY_PARTY_BRANCH=1`），`HXSY_PARTY_SKILLS`限缩定位，`HXSY_PARTY_EVIDENCE`指定忽略的证据目录；`HXSY_PARTY_SETUP_ONLY=1`仅准备/补足真实持久数据。账号凭据仅存`work/runtime/four-profession-party-right60.local.json`，报告只记非秘密身份。此前未选/左分支及职业单项入口的夹具路径和既有记录保留为历史，本次不再调用；不得用这些旧入口绕过2026-10-18真实数据要求。

四人入口按以下流程执行：HTTP认证、RSA/RC4 Login/World/Zone、真实选角进图、GM权威组队、队伍聊天及镰刀六选三准备。47941原始HP为1999999999；三只准确临时actor必须对所有成员可见且存活。协议施法记录成功/拒绝、按当前技能/本人来源/准确目标限定的S8941、独立公共HP变化、准确Buff actor/effect/sourceKey、动作cast与时间，以及精确opcode失败和对应skill取消。旧地带、召唤物、其它队员伤害不计为本招直接伤害。

组队矩阵包含安全的队伍连续轮转、四请求并行攻击同木桩、非法目标明确拒绝、死亡明确拒绝、复活回原木桩后继续战斗、近距离离队成员不获新队伍根、恢复入队和退选重进后继续战斗。团队根必须实落预期成员并排除近距外人；正常reason10保持结束不计取消。基础完整矩阵及下文004右60矩阵均已通过，但四个右60角色不同时持有累计64个互斥技能；活宠退选/重入补充场景另行记证。

任一失败保存原帧/回执并定位后复测；finally尽力退出GM队伍并清理准确临时木桩，关闭连接后等待真实owner同代Confirmed释放。账号、角色、库存和进度保留，不执行数据删除；断线/释放失败使本轮失败，不直接清owner或伪造回执。

## 构建与定向结果

证据位于`work/tmp/four-profession-*.log`及`work/logs/20261017/`对应运行目录。初轮构建和五文件复用检查通过；御神鞭机制、斧镰原值/时序机制及死亡Buff六个场景已通过。双刀旧夹具依次暴露未绑定场景、缺50368前提、未资格化属性baseline，修复为当前资料生成的完整基线、真实中心与公共场景后`--dual-blade-mechanism-repro`通过，见`four-profession-dual-blade-qualified.log`；未伪造来源或放宽生产门。共享修正的旧资源哈希/2034旧断言已按现有独立阶段适配并通过，见`four-profession-modifier-results.json`。首次失败证据保留，不能把旧夹具失败归因本轮生产变更。

最终`four-profession-final-test-build.log`与`four-profession-final-production-build.log`均为0警告0错误。`four-profession-final-whip.log`、`final-dual-blade.log`、`final-axe-scythe.log`及`final-shared-results.json`记录直接相关机制全部通过；斧镰场景含嘲讽完整生命周期、两旋风实际周期/新生目标/51585/正常帧到期停伤，以及三亡灵出生与定时近远伤害。公共self-cut增加准确正在提交身份保护，避免自身NoMagic错误中断自己的原子根；其它控制与后续技能资格继续保留。

相关公共工厂大组通过保持/资源/范围部分后，仍在51212→51201的1999旧断言处失败，见`four-profession-final-factory-results.json`。当前规范库51201为kind2/classMask0/mode0/原63根51201，未在本轮四职业已授予主动清单内，内部目标继承语义仍无本轮资格依据；保留可定位拒绝，未为通过旧断言臆造目标模式，该大组不宣布通过。

## 当前运行版本基线

更新前使用同一原生入口复测：`work/logs/20261017/whip-native-105618/`中52559鞭策接纳，有1动作及1准确自身Buff；`work/logs/20261017/axe-dummy-105710/`中51506旋风斩被拒绝、无动作/伤害/HP变化。对应控制台原件为`work/tmp/four-profession-baseline-whip.log`及`four-profession-baseline-axe.log`。两个fixture真实owner均释放并清理；之后五服务仍鉴权Ready。运行旧版的鞭策缺口已消除，不能把旧报告的2002拒绝继续当作当前运行事实。

随后在相同未更新服务上逐项取得御神鞭基础52551–52559的正例：攻击有准确本技/当前子技结果与实际木桩HP减少，保持有单次动作和reason10，辅助有准确根Buff。原包及回执保存在`whip-native-110440/`、`110946/`、`111404/`，这些过程的三项严格失败均是测试问题，原失败保留：准备hppct50的-12479迟到包与+771恢复混算；只1血在当前根首笔扣费后耗尽而不注册Form8；52559未套主武中心121009→121030的有效根。对应修正分别加入真实HP屏障/正HP与S219独立统计、明确0/1/2血边界、完整当前属性来源根替换；不通过修改生产数值消除这些失败。

`whip-native-111925/`在修正后严格通过52559有效121030自身Buff，并严格通过未授予52561、53000的明确拒绝且无损伤/消费。`whip-native-112045/`进一步经原生冒险之路学习41/42/43/52/53，实际移除52553并授予53000；正常攻击准备2血、缺血屏障后，53000接纳，血2→0、准确分支Buff与+853 HP/S219恢复一致，严格正例通过。仅验证该1血魂档，未宣称2–5魂和全部专精通过。两次fixture均已真实释放并清理，未启停服务。

## 更新后的原生协议轮次

`axe-dummy-112618/`在施法前正确拒绝把未授予的51511当作基础正例；该轮不记为战斗失败。随后`axe-dummy-112656/`严格通过51501–51505的本体伤害及目标HP，但51506仅接纳/生成根Buff，没有51107周期伤害，整轮失败。实际Map的职业身份初始化漏登斧/双刀/镰刀，和纯场景显式登记职业的前提不同；已定位后交由公共Map初始化修复，尚需发布后复测。120711/2001子链诊断同时保留并按当前资料核对。

`scythe-dummy-112846/`严格通过52501–52506；52503包含三种准确亡灵出生及各自对木桩的真实伤害。52507仅接纳/出招，没有准确本角色本技能伤害；该窗口的负HP均有亡灵来源，不能算作本体正例，整轮失败并继续定位。

`four-profession-party-113208/`真实四人组队完成22个请求：四职业各一基础招式、同一木桩并行攻击、各自非法目标/死亡明确拒绝、四人复活后实际恢复伤害、近距离队者不获新52559队伍根及重新入队聊天均有证据。最后51501退选重进后的回包为接纳且准确`value=0/flags=8`的Miss，整轮仍记失败；补充只在真实Miss且无拒绝/取消时最多三次遵守当前CD重试，保留`PriorMisses`完整原帧，不把无回包/无伤害当作Miss重试。四个fixture owner均真实释放并清理。此轮限缩基础招式，不等同完整四职业/专精矩阵。

御神鞭121111–121115的短包装3032在实际场景机制中确认Once和最终Periodic各退款N，造成应退一半变成全退；公共短寿命纯正向资源包装已修复为只结算Once，保留寿命/Buff/到期，负扣和长周期增长对照通过。证据为`work/logs/20261017/whip-refund-before.log`、`whip-refund-after.log`；尚需发布后多魂原生协议验证。

第二次完整增量构建和测试构建均0警告0错误（`four-profession-repair-production-build.log`、`four-profession-repair-test-final-build.log`）。正常停服首次在Game退出校验处中止，原日志`four-profession-repair-deploy.log`保留；同一Game真实状态为Stopped/SafelyStopped=true，继续原管理流程完成剩余停服、完整复制及启动，见`four-profession-repair-deploy-resume.log`。该次异常不改写为首次顺利完成。`four-profession-repaired-fleet.json`及`repaired-dependency-hashes.json`确认五服务Ready/鉴权、主DLL及对应Core/Map/Game依赖一致、unresolved=0和外部四端口正常。

更新后`axe-dummy-115427/`严格通过51506：根Buff真实出现、准确本人/木桩/Field40=51107的S45144周期负HP，目标合计-123589且根正常到期。该公共分支使用S45144，不要求S8941；观察器保留准确EffectResults而非把其它来源的HP当作本技能。该正例消除本轮更新后旋风零伤害故障；其它变体与矩阵继续运行。

`scythe-dummy-115523/`在相同修复版本严格通过52501–52508；52507在三亡灵状态下有准确自身三段S8941。52509则收到明确失败Start=0，Map日志原因为`invalid-current-skill-action`，不能拿同窗口的亡灵自动伤害算作命令成功；该无动作召唤命令另沿公共能力入口修复，并准备隔离诱饵/命令目标的协议证明。

`dual-blade-repaired-120021/`严格通过51807、51810、51811。51807第一次为准确本体Miss，守CD重发后本体正伤、本人HP+1550、准确本人/木桩/Field40=51813的S45144负HP及气息消耗完整；51810真实斩切产血后出现120523与准确51814，51810/51811各自经历未授予拒绝、原生分支选择/正值登记、实际伤害、改选另一分支后撤销拒绝。三个fixture均真实释放并清理。

旋风强化说明与当前120711 EventKind2另确认：周围攻击应产生狂野风暴。1999玩家周期HP提交原来没有投递既有出手事件，单测手工投递掩盖该生产入口差异；后续补通用提交后事件与冻结来源/技能/层级，保留50370及50778两个门，并防止派生场再次产生同类场。该项完成前不把51515离线手工事件成功扩大为实际旋风自动派生通过。

## 第三批构建、异常退出恢复与启动隔离

`four-profession-final-command-storm-production-build.log`为必要完整增量构建，0警告0错误，包含52509无动作指令、提交后攻击事件及精确Passive授予/替换槽证明。首次正常部署在任何本轮drain之前失败，安全诊断`service-manager/failure-1216447654519-34a81f08e150452e80fd4848821c54a9.json`准确记录`ConfirmAlreadyStopped: Previous shutdown is unresolved`；失败现场五个原进程均已不存在，但仍为Active且无正常Stopped凭据。不能按正常停服处理，也没有强停、清除角色owner或改写原状态。

沿既有`recover-crashed all`核对五个准确原实例并同时取得全部operation/runtime独占lease后，写入保留原state/hash的crash-retirement记录；这不宣称丢失的内存结果已保存。`four-profession-final-command-storm-crash-retirement.log`及`deploy-resume.log`记录随后正常完整复制/启动。`four-profession-command-storm-fleet.json`与`command-storm-dependency-hashes.json`确认五服务Ready/鉴权、unresolved=0、主DLL及可比Impact依赖哈希一致，6545–6548由同一Gateway监听。

只读Windows API进一步确认当前工具进程job的LimitFlags=0x2800，含KILL_ON_JOB_CLOSE和BREAKAWAY_OK，当前五个后台host也处于job中；现有`CreateNoWindow`不解除该生命周期归属。旧五进程缺少退出码，工具job关闭为有依据候选，不能唯一确认旧故障根因。正在补公共Windows后台启动隔离及自有子进程验证，不能因本次Ready宣称已解决长期存活。强化旋风完整来源的最后到期资格检查也仍在收尾，未宣布全矩阵通过。

`scythe-order-121957/`已通过独立原生52509指令证明：角色2896正常登记/召唤三只38807/38808/38809；A/B相隔18米，空宠及非法目标负例有准确拒绝。本人52501实际攻击仍存活A后，三只准确亡灵分别以当前target4技能51337、51339、51342直接命中B；B完整观测窗权威HP减少2394407，含其它宠技能/DOT及尾部效果，不作为这三笔直接结果之和或52509本体伤害。本人动作、持续范围伤害和DOT不替代各宠直接结果。末尾无ID的killtarget补证选择A，三宠命令B的正例发生于A存活时。准确帧、三宠source/skill/target与前置在该目录；控制台`four-profession-final-scythe-order.log`记录PASS及真实owner释放后1账号/1角色夹具清理。此证明仅属52509专属原生路径，未扩大为其它职业矩阵通过。

御神鞭普通2–5魂四行均已原生严格通过：`whip-native-122205/`、`122256/`、`122336/`、`122422/`。血能以正常52551准备到4/6/8/10，52553分别真实扣至0，准确分支121095/121096/121097/121098及恢复1542/2313/3084/3856（正HP与恢复S219）符合当前候选实现；每行未授予53000明确拒绝且无资源消费。准备过程准确Miss仍真实产血的情况保留全部原帧，不再误作施法失败，也不将其算作攻击正伤害。四个fixture均真实释放并各清理1账号/1角色，控制台与结构化结果为`four-profession-whip-normal2-final-driver.log`、`normal345-final-driver.log`、`normal2-results.json`、`normal345-results.json`。豪饮2–5魂与专精仍待后续执行。

最终生命周期补丁为明确staged事务预览不提前按墙钟过滤仍由该图Cleanup管理的Buff贡献；普通提交/Read保留原到期。完整50370/50778/50781源的自动51511场景连续两次通过（51520正周期20、51515真实场切12、同时场峰值2），并通过精确Passive槽证明、marker/无帧/活动Buff负例、deadline预览、普通出手和派生受击盾对照。Windows启动隔离独立父job关闭存活、继承负对照、拒绝脱离和准确参数/cwd验证通过，见[管理器报告](service-manager-windows-job-start-20261017.md)。

`four-profession-final-lifetime-production-build.log`及`final-native-matrix-frozen-test-build.log`均0警告0错误。`four-profession-final-lifetime-deploy.log`这次正常drain/准确退出码/Stopped凭据、完整复制与启动全部完成，没有再次crash-retirement。管理器调用已真实exit0后，`final-lifetime-fleet.json`和`final-lifetime-dependency-hashes.json`仍确认五服务Ready/鉴权、主DLL及Impact依赖哈希一致、unresolved=0和四端口；后续原生矩阵使用此运行批次。该运行事实不代替未执行的职业矩阵和图形客户端验收。

`axe-dummy-122615/`在此新批次严格通过branch1 level60九项51501–51505、51507–51509、51511，均单次接纳，无失败。51511准确S45144/51520、目标51585及120712/51515根存在；51515以本人/准确木桩S8941于约0.95/1.96/2.97秒产生23617/26089/25432三笔正伤害，完整窗口HP合计-219915，满足自动派生场强断言。51508为实际辅助根，不要求虚构伤害。九条完整原帧另按后续增强观察规则复核：无本技Start0、无S1978、无本人本技真实S63186取消，七个直接技能均有准确本体正伤及HP；因此复用该有效结果，不因测试观察器增强重复执行。角色2901真实释放并清理，控制台`four-profession-final-axe-high-driver.log`。

## 完整基础组队场景通过

`four-profession-party-122857/`在最终生命周期构建上完整通过45次请求：26次四职业安全轮转、1次双刀真实产气准备、4次同时攻击同一木桩、每职业各1次非法目标/死亡拒绝和复活后正伤、1次离队者排除、1次退选重进后正伤；同时验证入队/重新入队聊天。51506准确51107周期伤害、51807本人恢复及51813附加、三亡灵实际出生、52559对三成员生效且排除近距第四人均保留强断言。四个角色2902–2905真实owner全部释放后清理4账号/4角色，控制台`four-profession-final-party-base-driver.log`记录`complete=True/released=True/casts=45`。

后续观察器只收紧接纳与拒绝/真实取消不能混合、仅完整本体全Miss才重发，并复用已有纯checker；`four-profession-party-base-final-audit.json`按新规则复核该批37条正例均接纳且无拒绝/失败/取消，8条负例均明确拒绝且无本体伤害，无任何Miss重试。故复用该有效完整场景，不为观察器收紧重复施放。`four-profession-final-party-qualification-test-build.log`为后续矩阵所用测试源码必要增量构建，0警告0错误。基础组队场景不替代仍在补充的专精、冒险路及豪饮档位专项，也不证明玩家邀请界面或图形客户端动画。

## 右系组合的有效前缀与备料失败

`whip-native-123525/`经原生选择右系level1，正常登记52561；52552/52557分别产生准确121078/121079，52561本体、两品牌移除及52993/52994子伤害通过。52884、52560未授予负例明确拒绝；ALL_REGISTERED追加基础招式还取得5血→1血的2魂52553等有效结果。末尾52558已接纳并实际派生52562，但52559收到Start0，整轮仍失败，不将前缀扩大为全行通过。

先核实际时序/预约，再从当前资料确认52559需要耗材22060；夹具原先只按显式选择的五项准备物品，ALL_REGISTERED在其后追加52559，因而缺该耗材。补按整个当前职业定义准备真实耗材，沿原成本准入拒绝门处理，不按22060或52559硬编码成功，不靠延长固定等待掩盖。原失败原件与释放清理记录保留；最小尾部复测及后续两档ALL_REGISTERED结果另记，当前不宣称此行完成。

`whip-native-124504/`以同右系level1、相同4秒观察最小复测52558→52559，两次均严格通过，证明无需延长派生场等待；初始背包原S8383与结构化`inventory-preparation.json`保留真实22060×10准备，源自当前技能cost字段。角色2914真实释放清理。该最小尾部与123525合法前缀共同覆盖该右1技能组，之后right30/right60的ALL_REGISTERED还将核对通用追加备料路径，原失败仍保留。

## 追加攻击Miss公共故障

最终运行版完整双刀重测中，角色2907–2912严格通过51801–51806（含51803第二层、紫电前提）；2913的51807虽有接纳动作却真实取消，整轮失败并已释放清理7账号/7角色。Map准确原因为`spell-root-refused-before-roll`。定位到1999对真实子Miss/致死明确设置BeforeRollEligible=false，但错误把正常“不施目标root”作为Gap回滚整招；同时旧HP出口不发布零HP，导致子Miss只能看成缺失。正按当前Impact既有S45144缓存转换证据修复正常Miss的事务/呈现，保留真实未解析root/参与者/资格错误。后续最小51807及剩余双刀正例另记，不为此重打已有效的51801–51806。

修复后的命中、真实子Miss、追加致死、父招先致死四个场景及未知root负例通过；只允许带已冻结真实Miss的零HP事件，S45144按当前原ASM的HP single0/rawFlags.bit0清零映射Miss，未把S8941的8直接写进raw flags。详见[公共Miss修复](dual-blade-child-root-miss-20261017.md)。消费型观察器递归真实1999子根/移除和状态条件，禁止跨准备拼子结果；统一新测试构建0警告0错误，`four-profession-whip-consumptive-observer.log`的新checker全部通过。

豪饮2–5魂四行`whip-native-125203/`、`125241/`、`125326/`、`125413/`全部严格通过：原生学习41/42/43/52/53后实际撤52553、授53000；4/6/8血分别至2/3/4并恢复2076/3114/4152，10血至0并恢复5190，5魂的121074/121075/121076/121077/121073特殊根完整。各行准确效果/正HP/S219一致，旧52553明确拒绝且不消费，全部角色释放清理。该结果在Miss修复部署前取得，仅涉及恢复/扣能图，修复不改其实现，按范围复用。

`four-profession-child-miss-production-build.log`和`child-miss-test-build.log`均0警告0错误，新测试目录`work/build/four-profession-final-miss-wire/`；`child-miss-deploy.log`沿正常完整部署完成。`child-miss-fleet.json`和`child-miss-dependency-hashes.json`确认五服务Ready/鉴权、主DLL/Impact依赖一致、unresolved=0、6545–6548同一Gateway。最小尾段51807–51811五项全部严格通过，角色2919–2923全部真实释放清理；51807取得本体正伤、1490本人恢复和准确51813追加且无取消，51810/51811包含未授予拒绝、原生授予后正例及改选撤销拒绝。与已有效51801–51806共同覆盖双刀11项，见[双刀报告](dual-blade-child-root-miss-20261017.md)。本次原生51813为正命中，强制子Miss/致死属独立纯场景证据，不混称原生随机Miss已重现。完整45次基础组队及不受影响前缀不重复跑。

## 连招与剩余独特专精

`axe-dummy-125914/`角色2924首次尝试严格通过同目标51503→51501连招：前技本体与目标51545、后技本体与51547均准确，追加51514以准确本人/目标/Field40的S45144负HP证明；不将Once追加误称周期。控制台`four-profession-final-axe-brand-driver.log`及准确角色释放清理记录保留。

`four-profession-final-20261017-130011-results.json`中前六组全部严格通过并释放清理：斧左1的51510/52873、左30的52874、左60的52875均取得当前已授予技能正例，三个5287x均要求准确52876子结果及权威HP；镰刀左1的52510/52845、左30的52846、左60的52847均通过，原53对应52848/52849/52850准确本人场地根与至少两次周期伤害。52876当前原值2/3/4采用既有本地最大中心候选，本批单目标只证明真实子输出及配置，不证明满2/3/4中心饱和。

第七组`scythe-dummy-130331/`角色2931在学习冒险路50727时收到`adventure-road-event-program-unavailable`，尚未施放52511/52512/52513，整轮按前置失败保留，角色已真实释放并清理。当前原值为6024第6参30、7004触发50730及普通2304替换52503→52512；公共6024尚不支持HP阈值，事件资格还错误混入普通2304的Gap。修复沿公共条件/来源投影推进，不为50727跳过学习门或按技能加成功例外。该三项和进阶组队仍待修复部署后验证。

真实Road场景随后继续暴露来源接线问题：事件/技能授予使用同一marker却有不同聚合定义，以及Road/Expert事件只有marker、没有完整进入属性BuildPlan的公共事件列表。修复统一公共来源marker，并在整节点/来源资格成功后发布真实Events及BuildPlan；来源撤销随同计划替换，不以marker存在冒充事件已触发。中间失败原件保留在`scythe-road-event-failed-marker.log`及后续定向日志，最终结果另记。

御神鞭左1、左60、右30及右60完整行分别在`whip-native-130443/`、`130609/`、`130732/`、`130900/`严格通过：含全部实际登记基础招式、专精正例及未授予负例，左系真实替换52981/52983有本体正伤和HP。四行首尝试分别得到52563、52999、52995/52996、52997/52998全部必需子结果；右60准确主伤与两个S45144追加合计HP减少474731，无拒绝/失败/取消。准确本体Miss的基础52551按当前CD重试原帧保留，未消费组合的子结果不跨准备拼接。结构化汇总`four-profession-whip-remaining-experts-results.json`及`four-profession-whip-experts-audit.json`保留。

覆盖核对另补唯一未覆盖左30替换52982：`whip-native-131035/`严格通过本技正伤/HP减少70019及血能0→2，同时未登记52981/52983均明确拒绝、无资源消费。该最小三请求不重复已过基础项。上述五个夹具全部真实释放并清理。新增消费图/S45144 checker已经在统一`final-miss-wire`构建通过，日志`four-profession-whip-consumptive-observer.log`；此结果不替代剩余镰刀冒险路与进阶组队。

三种血舞鞭虽未配置linked必需门，原件再次按各自setup中的本人actor、准确木桩及当前child审计：52981→52984有4次正结果、52982→52985有5次、52983→52986有4次，准确父招/HP和无失败/取消均满足；子技真实Miss仍保留，不以其它来源补齐。汇总`four-profession-whip-blood-dance-children-audit.json`证明已有对应子输出，故不为补断言重复发包。

独立覆盖复核确认冒险路50486和同节点113920可整体正常学习，五个52987–52991为永久2304替换，当前required-form均0，不需先开Form8。旧`whip-native-104001/`已有五项出招记录，本轮另用当前严格观察器最小闭合：`whip-native-132156/`角色2937原生学习41/42/51/60/69/78后，五个变种全部准确本体正伤/HP通过；五个撤销旧键52551/52552/52555/52556/52557均明确拒绝、无本体伤害/动作、血能6→6。旧52551负例窗口仍有准确残余DOT导致目标HP减少6064，不将它误称该拒绝输入的新伤害。10请求、5接纳5拒绝，`four-profession-whip-road-energy-results.json`和driver记录exit0及真实释放后1账号/1角色清理。该50486/113920图不进入本批新增event、6024、负3024、mode7路径，按不受影响范围复用；Form8的121061条件附加分支不据这组非burst正例宣称覆盖。

`whip-native-132745/`角色2938另以真实52987准备5血，原生52554后Form0→128、血5→3；紧接52989在Form128内开始，准确121040与121061各有本人/木桩S45144负HP，父招HP窗口合计-534029。保持中血3→0、Form128→0，121018/121028于该窗口约2863ms移除，121103同刻增加并于约3418ms移除；后续本体正伤仍存在，单次动作、单次reason10、无拒绝/失败/取消。`four-profession-whip-road-burst-keeping-results.json`与driver记录PASS及真实释放清理。

该强窗口同时确认另一真实缺口：52554只添加121018/121028，缺50486槽1的2215(52554,121034,-2)。121034当前说明为爆发期间暴伤/上限/穿透加成，121103又显式清理它，已有攻击路径合并同组2215，自体提交入口未合并。正在补公共资格来源的自体附加根，与原根同一proposal且保留原执行顺序；不按52554或121034加成功例外，尚待构建/部署后的准确新增及清理复测。

## 最终公共修复构建与运行恢复

Road50727的最终公共规则和原值边界见[斧镰报告](../implementation/combat/axe-scythe-protocol-repair-20261017.md#road50727合法来源公共事件与支付恢复收口)。统一`final-road-wire`产物运行`HXSY_AXE_SCYTHE_ROAD_ONLY=1 --axe-scythe-mechanism-repro`已exit0，日志`four-profession-final-road-mechanism-repro.log`：24组真实来源、30%上下界、三宠满血与致死成本、反转注册/出生顺序、来源撤销与后续不复发，以及同一HP提案先成本后恢复均通过。旧Runtime已有marker事件扫描；本批新事件队列归属明确去重，不能将旧BuildPlan缺Events扩大成完全不触发。

自体2215附加只接纳完整资格的纯属性根；2031/2037/2144/2149执行标记和3036资源时钟不冒充纯属性。它与原根同批，必须对应本次真实安装/刷新且仍在staged终态中的同实例。第一次统一用例发现Added实例放在Before而非After，修正为仅Added/Refreshed取After??Before，保留零/单血耗尽、切换关闭、同批新增后移除不装加成的门；随后ordinary对照发现测试夹具漏接生产PlayerSkillWhipHook，已按相同公共入口补齐，未改生产发生器。原失败`four-profession-final-road-self-initial-binding-failed.log`、`four-profession-final-road-self-binding-fixed-repro.log`保留。

最终`four-profession-final-self-qualified-test-build.log`与`production-build.log`均0警告0错误；`four-profession-final-self-qualified-repro.log`实际exit0，覆盖能力负例、真实来源正/反、准确三属性、0/1/5血、一次初扣/回调、重复dispatch、toggle、同batch清理、自然End、普通攻击，以及开启爆发后攻击对比同时间轴空跑（合法血4→2、父根/附加根实例和时间不变）。原生新增与同SourceKey清理仍由接下来的fixed轮证明。

22:21部署前权威检查发现旧五进程均不存在，角色端口无监听但生命周期仍Active，没有正常Stopped凭据；本机启动时间10:28，排除本轮系统重启。原服务最后业务记录为21:28夹具释放，未取得可唯一归因的退出码，不将此次退出直接归为Windows job或宣称启动隔离完全解决。`four-profession-pre-final-deploy-fleet.json`保留现场，沿既有`recover-crashed all`核对准确旧实例和独占lease后退休，`four-profession-final-road-crash-retirement.log`准确保留safelyStopped=false及原身份；没有强停、清角色owner或声称丢失内存已保存。

其后复用最新完整构建按既有管理流程复制/启动，`four-profession-final-road-deploy.log`exit0；`four-profession-final-road-fleet.json`、`dependency-hashes.json`及`ports.json`确认五服务Ready/鉴权、主DLL与全部可比Impact依赖一致、unresolved=0、6545–6548同一Gateway。此时PID为Archive17948/Login32072/Game39696/Map17400/Gateway44600。正在执行自体附加、52875新事件路由、合法Road后的52511/52512/52513和进阶四人原生复测，不以该健康状态代替战斗验收。

## 原生冷却观察器的准备失败

最新部署后的第一轮fixed复测`whip-native-142320/`尚未执行52554：角色2939第一次52987有接纳与血能0→1，第二次52987收到Start0且血能1→1；同一Map日志明确`phase=preflight; reason=Cooldown`。该轮真实owner释放后清理1账号/1角色，控制台`four-profession-final-self-native-driver.log`保留失败，不把未执行的自体附加记为通过。

模拟器原`WaitNativeProbeCooldown`按发包前时刻和静态CD估计；冷目录首次接纳较迟，造成第二次准备请求早于真实CD。后续改为通用Zone连接观察当前S40994接纳与S3857实际剩余冷却，并在同组键上等待实际期限；不放宽生产冷却、正例拒绝或取消断言，也不以失败后盲重发替代准入证据。修复后本轮还需重新取得自体加成的准确新增与耗尽清理。

## 最终准入复测暴露的故障

`axe-dummy-142831/`角色2940已准备合法左60授予52875，但没有Zone接纳、施法回执或战斗原帧。`four-profession-final-20261017-142830-axe-0-60.log`在finally等待Archive owner释放时超时，驱动停止，镰刀组尚未执行；不把这轮记为52875正例。原始Map持续保留`MapActorReserve/NotSupportedException`，Game后续准确角色释放仍在恢复。五个准确宿主实例及主DLL哈希一致，未见构建pin漂移。

外层通用开发夹具却在释放超时后打印清理1账号/1角色，随后Archive准确报2940已不存在。这是需要修复的夹具安全缺口，不能把该清理输出当作已真实释放。`four-profession-final-admission-failure-fleet.json`保存当时Gateway Ready=false、unresolved=2，以及Game保留请求的现场；其余服务Ready和主DLL一致不能掩盖该状态。正在定位最初准入异常并补充夹具owner保护，未通过重启、清owner或跳过失败将其改为成功。

### 公共来源传输与清理保护的收口

已用同批旧DLL独立复现51521/51522/51523/51524及50727在`$.program.once[0]`反序列化抽象执行命令失败，不连接PG；`four-profession-event-wire-before-repro.log`保存完整外层异常路径。现在内部事件仅传纯值来源/事件头/原始定义指纹，由Map验证后绑定同规范Catalog的本地Program，未重绑时禁止执行。原始C字段、客户端RMI与候选战斗数值均未改，见[事件传输报告](../implementation/combat/event-source-wire-rebind-20261017.md)。

`four-profession-final-event-wire-production-build.log`0警告0错误，`final-event-wire-reuse.log`两生产文件检查通过。测试首次只在新安全门用例的BusinessDataReader.GetGuid处编译失败，原件`final-cooldown-event-test-build.log`保留；改用已有GetFieldValue<Guid>后`final-cooldown-event-test-build-fixed.log`0警告0错误。`final-event-road-repro.log`完整exit0，含四职业两系三档24个真实来源和50727实际MapReserveActorRequest往返、未重绑拒绝、canonical重绑及指纹篡改拒绝；并复验原Road阈值、三宠成本/恢复、顺序、撤销和不复发。25项不以纯JSON成功替代后续原生进图。

`final-native-cooldown-repro.log`exit0，原包与可控时钟证明接纳5000ms后同组CD直到7100ms，覆盖实际S3857缩短/延长/清零、拒绝不启动、旧Zone隔离及畸形帧故障，见[冷却报告](four-profession-native-cooldown-20261017.md)。`final-fixture-owner-repro.log`exit0：准确角色2941/rg2031e2d4c99d由真实Archive.Load取得epoch1，Dispose被拒绝且原行/租约/版本不变，经原Archive.Release后才按准确prefix清理；没有手工清token。该安全门不逆称旧2940已安全释放。

### 旧批次异常退休

`four-profession-final-road-runtime-role-scope-audit.json`和执行前刷新日志确认旧批只有2939（已真实释放）及2940（未完成准入且PG已被旧夹具误删），无第三个World连接/选角。`final-admission-normal-drain.log`实际正常排空返回Game RecoveryRequired；Login和Map另经原操作根正常停止，准确exit0/Stopped凭据见`final-admission-login-normal-stop.log`与`map-normal-stop.log`。

旧Game/Gateway准入任务无法通过旧代码热收口，Archive也不能越过它们正常停服。按本轮用户明确的后续必要部署/重启授权，主任务核对剩余Gateway44600/Game39696/Archive17948的原实例、PID启动时间、保留进程句柄、准确runtime DLL与完整账号范围，并持有全部管理lease后异常终止这三个准确旧进程。`final-admission-abnormal-intent.json`、各角色原state/drain、`exits.json`及`abnormal-retire.log`保留现场，三个ExitCode=-1、SafelyStopped=false、Saved=false；没有改写正常停服围栏、清owner或伪造保存。

五个旧进程均真实不存在后，既有`recover-crashed all`取得全部operation/runtime lease并登记三个异常原实例，见`final-admission-crash-retirement.log`，Login/Map保留其正常停止凭据。随后复用已验证完整构建刷新pin/复制全部依赖/按序启动，原件`final-event-wire-configure.log`、`copy.log`与`start.log`；新批健康及后续战斗另记，旧失败不改写为正常部署首次成功。

### 修复后的原生收口

`four-profession-final-event-wire-fleet.json`、`dependency-hashes.json`、`ports.json`实际确认新五服务Ready/鉴权、主DLL及全部可比Impact依赖哈希一致、未决操作0，6545–6548由Gateway8068监听。新PID为Archive19956/Login16228/Game33352/Map42304/Gateway8068。

`whip-native-144214/`角色2942在新观察器下以5次实际52987正常准备血0→5，没有第二次冷却拒绝；52554接纳、血5→3，约1403ms准确新增121018/121028/121034且同SourceKey449。间隔中真实资源时钟使血至2，再52989在Form128开始，血2→0、Form128→0，准确121040/121061追加和目标HP合计-452922；约3004.60ms三父/加成根均同449移除，121103同449于约3004.62ms新增/3418.87ms移除。两个主请求均无拒绝/失败/真实取消，保持单动作/单reason10。`final-self-native-fixed-driver.log`及`results.json`实际exit0、真实释放后准确清理1账号/1角色，不将旧142320失败覆盖成成功。

`axe-dummy-144318/`角色2943已在同修复批次实际入图，合法左60授予52875并撤51505；52875接纳、1动作、2准确结果及目标HP-154111，严格断言通过，真实释放后清理。此轮跨服实际进入非空左系事件计划，补足142831失败时尚未进行的运行证明。

`scythe-dummy-144351/`角色2944原生学习50727实际替换52503→52512，同角色依次取得召唤准备52512、52511、再52512、52513四行严格正例，均接纳且无失败/取消。52511本人根及准确三只自宠120625同SourceKey482；重召后旧宠对应保护移除。第二次52512新宠3221226322/6323/6324分别为38807/38808/38809，准确owner2944，出生HP均209641、最大HP283015/324944/251569，确有缺血；52513窗口三宠分别收到准确S53742正20176/20969/19721及同值S219恢复，本人52513盾根同482真实出现。瞬时51325不发布Buff或正S45144，来源按当前52513→7001mode8→51325配置与精确施法窗口归因，回包本身不携51325字段；不捏造该字段或称已原生承受三次攻击。角色真实释放后清理1账号/1角色，`final-remaining-skills-fixed-driver.log`及`final-20261017-144318-results.json`两组exit0。进阶四人组队仍待最后运行终态。

### 进阶组队的自体能力分类回归

`four-profession-party-144535/`角色2945–2948已正常进图/组队，并取得11个有效正例前缀，含同一次52552→52557→52885组合及准确附加链。第12次双刀2946/51804原生Start0，Map准确原因为`self-spell-hit-effect51845: effect-event-header-owner-unavailable`；窗口HP-18410由旧51803五笔3682 DOT精确解释，不冒充51804结果。`final-party-right-driver.log`及独立`final-party-right-audit-failed-20261017-144535.json`保留整轮失败。四角色全部真实释放后清理4账号/4角色，后续轮转、并行/死亡复活/离队/重进尚未执行。

新自体2215分支在判定纯属性能力前先编译全部同组child，51845的另一类事件头因此错误拒绝原本合法自体技能；该新增筛选不能占用非属性事件/执行能力。正在按当前原定义和宏能力分类收窄，保留缺定义/未知及真正纯属性候选的编译诊断，补真实右60来源与其它合法自体键对照后再部署复测，不按51804/51845白名单跳过。

51845进一步确认是50750槽2授予的30秒攻击事件根，事件头0x1200含已有公共生命周期处理的0x200防重复候选；仅绕过纯属性编译不能证明其功能完成。本批追加纯事件能力，与原根同proposal/原次序/最终存活实例绑定，未来命中沿既有公共事件→51812场与HP入口，不在安装时伪造攻击，不按职业ID特判。当前C表21行含该位、13行同0x1200；只是原值/同类说明及本地候选，不升级字段confirmed，见[事件根报告](../implementation/combat/self-spell-hit-event-source-20261017.md)。

`final-self-event-production-build.log`0警告0错误，`final-self-event-reuse.log`六文件通过。测试首次CS0411键类型推断修正为uint，原`final-self-event-test-build.log`保留；新Dual夹具又在真实紫电2051移动贡献处暴露缺Map基线，原`final-self-capability-repro.log`保留，按Map同公共CandidatePlayerMovement.Speed(profile.DerivedField64*.01f,0)补测试输入，没有改生产门。事件首轮还错误把11042整程序Gaps0当同事件头支持，其独立2182/2214缺口仍保留，仅隔离当前原始头资格；`final-self-event-repro.log`保留，未修改生产迁就无关样本。

最终`final-self-event-test-build-baseline-fixed.log`0警告0错误；`final-self-capability-baseline-fixed-repro.log`与`final-self-event-qualified-repro.log`两入口实际exit0：纯/事件能力隔离、缺/未知纯候选诊断、64定义/8自体helper不阻断（不等于同时授予或64全施放）、真实双刀右60四根/紫电后续、御神鞭全部源/0/1/toggle/End/普通攻击对照均通过；事件同批四根/回滚、实际51812准确source/target正HP、0x200重入、3秒节流/再触发、0.1秒projection与30秒源到期/场清理、不递归及撤源不新装/不刷新均通过。已授予计时实例保留原deadline至到期，不宣称撤专精立即删除旧buff。

### 退出后的奖励/退休健康缺口

更新前`four-profession-final-self-event-predeploy-fleet.json`实际显示该旧批Game/Map/Gateway各1未决、Map保留46请求，三个服务Ready=false。Game保留2945/NaturalReward操作48fe8704d7bb23fa83e64a227807beac的Map准备冲突/稍后重试线索；仅一条Retryable拒绝不等于根因。四测试角色虽已真实Archive释放并清理，也不证明Map全部退休。当前保留原服务和完整来源，正在核奖励归属/尾刀身份、共同完成回执与退休链；没有用健康旧快照或重启替代该故障的定位与修复。

进一步核对Archive持续错误为准确2943的`ReleaseOwner`，在`Cold→RequireOwner→LockCharacter`报角色不存在。原实现先要求可变角色行、后查持久回执，因此已经真实释放且被夹具删除的角色，也会阻断原operation的Resolve/Confirm。快照真实写入时间23:06:59.687配合Game/Map最老年龄反推约22:43:47.36/22:43:47.33（含采集偏差），与2943 World关闭22:43:47.269几乎一致，早于2945首次入场约2分19秒。现有证据将最早未决定位为2943释放确认竞态；不能把2945那次准备冲突冒充本次退休根因。准确原请求/持久回执仍在开发库核对，公共修复和必要复现进行中。

只读managed-stack采样因目标Diagnostics IPC ACL返回`UnauthorizedAccessException`未获得调用栈，原件`four-profession-retirement-game-managed-stacks.log`保留；没有改权限、生成dump或推定采样成功。任何旧实例恢复仅凭原始真实durable回执，不能以owner为空代替保存证明。

### 原回执恢复、公共修复与正常更新

准确PG只读原件`four-profession-2943-pg-readonly.json`确认原2943/account5497的ReleaseOwner操作`589e6b14-eee3-4ae7-b8ca-0e17a62cda4a`、hash`994380af86e6609c933a164ddacc38a5a41b54bb053704af76ea746afcdca3f9`、Game实例`677e19a6-cf0e-4503-bd50-f1f9dd26b0b7`一致；原epoch1/version4/sequence4，外层Committed、内层Released、lease0，22:43:49.020真实提交而confirmed为空。不是根据owner为空或角色删除臆造保存。

经两次独立审阅，主任务只重建原account5497和character2943两行最小身份元数据，login/name/slot0/class4/32零外观由本轮固定prefix与夹具创建规则复原；原created_utc未知，本次用新DEFAULT时间并明确不称原样恢复。没有重建凭据/资产/owner/state/batch，也没有写原回执。事务重验原root/完整请求/hash/producer/原结果并钉住原三个服务实例后才插入。原运行服务随后自行将该真实回执确认，`final-retirement-restored-fleet.json`实际五服务Ready、pending0、unresolved0；以原回执Confirmed和同五服务实际零未决为门，再准确删除两行重建元数据。apply/cleanup均实际exit0，证据为`four-profession-2943-identity-{apply,cleanup}-committed.json`及各before/staged原件。此轮没有强停或伪造Saved；随后`final-self-event-normal-down.log`正常down all实际exit0。

公共Cold现为同root串行后先读取原持久回执，仅fresh Execute才要求活角色；变body/producer仍严格拒绝。原生WaitReleased改等当前epoch原ReleaseOwner的真实Confirmed，缺角色不能算释放完成；该门只证明Archive闭合，Map/route另以真实fleet终态核对。独立Map自然来源资格修复为准确retained recipient admission，允许A首刀奖励与B尾刀任务分源，TaskOnly及无首刀fallback仍核准确killer incarnation；该独立问题不冒充旧2943根因，见[公共回执报告](../implementation/services/cold-receipt-after-role-removal-20261017.md)。

`final-retirement-production-build.log`和`test-build.log`均0警告0错误，`final-retirement-reuse.log`三生产文件通过。`final-retirement-cold-repro.log`实际exit0，以真实PG Load/Reserve/Release、同root并发串行、释放后删夹具再Resolve/Confirm/旧墓碑重放、变body/producer拒绝、fresh缺角色拒绝复现公共门；`final-retirement-natural-repro.log`实际exit0，以真实公共场景A首刀/B尾刀生成双自然来源，验证双方准确admission及错owner/actor/scene/killer负例。没有跑全量测试或新建schema。

`final-self-event-configure.log`、`copy.log`及`start.log`均实际exit0；`final-self-event-deployed-{fleet,dependency-hashes,ports}.json`与`verify.log`确认新五服务Ready/鉴权、主DLL与全部可比Impact依赖一致、未决0，四外部端口同Gateway40116。新PID为Archive39048/Login40780/Game32360/Map35800/Gateway40116；包括自体属性/事件及公共回执/自然资格修复。进阶原生新轮`four-profession-party-152057/`角色2950–2953/team2950已真实入图和原生右60选择，完整矩阵运行中，不以发布健康替代最终战斗和退场证明。

### 新原生自体事件通过与位移准备失败

`four-profession-party-152057/`实际完成17请求：前16个有效正例包含御神鞭同次品牌终结、双刀51804及fresh51802事件追加。2951/51804准确自身51127/51804/51845/120512四根全部SourceKey458，约1302.65ms新增、剩296tenths；本准备窗无伪造51812攻击。约7.004秒后fresh51802准确本人/同木桩3221226303的51812 S8941正29344，另有同source/target的S45144负HP；`dual-self-event-chain.json`保存Outcome=hit和完整原件。51804辅助窗的共享旧DOT HP不算本招直接伤害。

第17次2951/51811幻影毒袭收到Start0，无动作/伤害/HP/失败/取消；Map原日志准确`phase=preflight; reason=OutOfRange`，前一51809疾速空翻已正常接纳。模拟器原安全轮转没有处理位移后重新进射程的前提，不能放宽生产门或把拒绝当正例重试。该轮`complete=False/released=True/casts=17`，准确4账号/4角色在真实Confirmed释放后清理，driver保留非0终态；后续镰刀/双手斧轮转及安全阶段仍未执行。`final-self-event-party-failed-after-{fleet,dependency-hashes,ports}.json`再次实际确认同批五服务Ready/鉴权、依赖一致和未决0；本次未留下原2943式退出悬挂，也没有为测试失败再启停服务。

原失败帧未保留位移pose，不能从原frames量出越距米数。后续仅改公共组队测试：每成员按当前S36124真实木桩出生XY及S44113实际source XY维护准确actor位置；正例每次等真实CD后发送原生C46982，再等本人S65238实际到达，不依赖可能被技能移动作废的缓存坐标或各角色未初始化的Whip spawn点。不存在/非有限坐标明确拒绝，无硬编码回退。逐输入/逐ack的hex、时刻及actual存`positions-{character}.json`，receipt保留PositionPreparation；非法目标、死亡施法明确不做正例回位，已有Miss-only规则保留。该修正不改变生产射程门、不重试拒绝技能，也不触发服务更新；后续完整原生轮次另记。

`final-party-position-test-build.log`实际0警告0错误。冻结测试文件SHA256为`de5e8740b4fc33db497f8980f27e8db9ea83d939150225c46e277ec042e4de78`，独立审查核对三种位置包与当前生产factory一致，S65238为实际qualified position，不是请求目标回显；未新增镜像测试或重编译/重启生产。新完整轮`four-profession-party-152957/`角色2954–2957/team2954/prefix`rg6727ce6e320b`已在同运行批次执行，终态另记。

### 回位后的进阶轮转通过与并发取消

`four-profession-party-152957/`完整进阶轮转34行均通过，包括2955/51809之后实际C46982/S65238回位再51811接纳、18条准确本技正伤和目标HP-113709；51804四根及fresh51812同SourceKey486追加、御神鞭同次双品牌终结、52511准确三宠保护、52513本人根及51511/51515派生均通过原强断言。双刀51803和后续并发斧51501各有真实全Miss后守CD重发，保留PriorMisses；不称全轮无Miss。

随后四人并行攻击同一木桩3221226317，2955/51801虽Start接纳且1动作，却在约338.2396ms收到本人本技S63186/reason0真实取消，无准确本技伤害；共享HP-1550913来自同窗其它实际来源，不能算取消技能成功。其余三职业最终均有准确正伤、无拒绝/失败/取消。整轮保持`complete=False/released=True/casts=38`，4账号/4角色经Confirmed释放后清理，`final-party-position-right-driver.log`及`final-20261017-152956-party-right.log`保留非0终态，后续非法目标/死亡复活/离队/重进阶段未执行。`final-party-position-failed-after-{fleet,dependency-hashes,ports}.json`实际同批五服务Ready/鉴权、依赖一致且未决0；正在定位公共并发取消源，没有放宽取消断言或对真实取消重试。

后续Map原日志明确该技能/cast113报`skill-effect-proposal-stale`，不是射程、冷却或移动取消；真实四个首发间隔最大约0.4341ms。本人C46982输入、S65238 actual到达在发招前完成，之后近窗没有本人移动输入/pose或新控制Buff，唯一移动actor属于无关NPC。准确`positions-2955.json`、`four-profession-party-152957-position-timeline.json`和原frames保留，不用无关actor的移动解释本人取消。

### 公共有序切片保留冲突修复

当前51801走OrderedEffects；相同`skill-effect-proposal-stale`字符串不能仅归普通Effects分支。该实际路径Seal已校验revision、到CanCommit之间无await或回调，accepted未使用图因真实参与者storage reservation而不可提交，却被当作失效取消。公共修复只对真实保留冲突延后原cast/原cut，来源/目标/控制和真正CAS过期门继续保留；直接参与者先验保留时不抽随机，深层间接图则按主受体ActorId+Incarnation保留有界随机流，按当前HP重新准备，释放后仅提交一次。切片、保持周期、空目标和链跳推进统一清记录，容量4096且随机域变化有诊断。该scope只覆盖主受体及其当前inline子图，不冒称所有嵌套世界动作或scene combatRandom均有独立语义键，见[有序技能保留修复](../implementation/combat/ordered-skill-reservation-defer-20261017.md)。

初版`final-reservation-repro.log`四组exit0，后续独立审查补空cut/跨cut和受体身份边界。新keeping夹具首次错误要求整cast从未提交任何cut，忽略当前52555早于EffectKey的合法伤害键，`final-reservation-identity-repro.log`保留该失败；改为按实际pending找到真正被间接保留的EffectKey，再严格验证同slice/cycle无新cut/HP/Buff/抽样后，`final-reservation-identity-qualified-repro.log`实际exit0：直接保留零抽样、间接重复等待不重抽/不重扣/不提前发布、无关目标继续、释放后读新HP且原次仅提交一次、真实保持最后目标离开后空cut清理/新受体同cast新抽样，以及真正CAS失效拒绝、受体重排/新incarnation/域/容量对照均通过。六生产文件修改复用检查通过，新增规则尚未部署，不以此代替最终四人原生并发复测。

同轮52513原生只证明本人盾根，三宠恢复仍沿既有144351独立正例，不冒称152957同样恢复。正在新增当前右60/无50727的1/2/4同队实际HP/MaxHp/type204与mode8子图对照；首次测试编译204泛型键改为uint后0警告0错误，原`final-reservation-scythe-test-build.log`保留。首次新场景停在测试登记遗漏专精授予，`four-profession-scythe-party-shield-registration-before.json`和`final-scythe-party-shield-repro.log`保留，尚未据此认定生产恢复失败。

## 图形客户端与候选算法边界

用户已明确授权本轮后续自行部署重启。首次更新按正常停服、刷新身份pin、完整复制构建及依赖、顺序启动执行，原件为`work/tmp/four-profession-authorized-deploy.log`；`four-profession-deployed-fleet.json`确认五服务Ready且鉴权通过、主DLL运行/构建哈希一致、UnresolvedOperations均为0，外部6545–6548由同一Gateway监听。没有额外全量测试、备份或结构迁移。

原生图形客户端的动作、红字、窗口/图标、手动操作和官服数值仍有独立边界。52876 shape9连续次数及部分当前原值的候选映射以专项报告为准，不因出招/字段支持升级为官方确认。

## 2026-10-18真实持久账号与修复发布

按用户最新要求，FourProfessionParty不再引用Fixture创建/销毁入口。PersistentCombatRoster通过所选开发PG及现有账号、角色、成长、库存和GM发物公共存储入口准备真实数据；忽略的本机凭据清单保存身份意图，复跑验证相同账号/角色/职业，未知同名不接管。只补等级85、右分支60及缺少的职业武器、有效背包耗材，保留已有更高进度、经验、分配、装备和地点。专精实际选择仍由原生输入完成，准备结果的ActualSelectedBranch=-1不冒称已切换。

| 账号 | 账号ID | 角色 | 角色ID | 职业 |
| --- | --- | --- | --- | --- |
| combatwhipr60 | 5526 | 组测御神鞭 | 2958 | 御神鞭 / 131072 |
| combatdualr60 | 5527 | 组测双刀 | 2959 | 双刀 / 1 |
| combatscyther60 | 5528 | 组测镰刀 | 2960 | 镰刀 / 2048 |
| combataxer60 | 5529 | 组测双手斧 | 2961 | 双手斧 / 4 |

真实准备运行`work/logs/20261018/four-profession-persistent-preparation/`，控制台`work/tmp/four-profession-persistent-preparation.log`实际exit0，casts0、complete/released/retained均true；setup/preparation列出公共发物requestId、非秘密身份及当前来源。四账号/角色保留，不执行DELETE或owner清除。当前没有入场的owner epoch不伪造Release回执；以后已入场身份须同代实际Confirmed才能离线准备。finally证据IO失败仍关闭连接并等待真实释放，关闭或释放失败使本轮失败。

生产增量构建`work/tmp/four-profession-persistent-relay-production-build.log`为0警告/0错误，统一包含Ordered预约等待与纯定时宠关系包装来源修复；`persistent-relay-normal-down/configure/copy/start.log`均实际exit0，正常停服后完整复制构建及依赖，再按顺序启动。`work/tmp/four-profession-persistent-relay-deployed-{fleet,dependency-hashes,ports}.json`及verify.log核对五服务Ready/auth、主DLL及47个按角色构建的依赖、Gateway6545–6548与未决0。该次运行实例Archive41192/fa0f8020、Login28520/c6eeb87d、Game44824/2628e3ab、Map32532/ecd2aff9、Gateway33452/bf328e2d；完整身份及哈希以上述JSON为准。这是早期发布记录；后续观察任务修复发布及真实战斗终态分别见下文，不以准备或健康检查代替战斗结果。

### 首轮真实账号001：治疗已发生，展示观察者误判，整轮未通过

`work/logs/20261018/four-profession-persistent-party-001/`实际exit=-532462766。26个顶层收据、28次真实输入全部接纳，双刀51803和镰刀52501各一次本体真Miss后按实际冷却重试；无failure/真正取消，两个reason10为正常保持结束。已通过御神鞭品牌终结、双刀51804本次四根与51812追加、51809位移后的51811回位正例，以及镰刀52511准确三宠保护。未达到斧轮转、四人并发、8负例、复活、外人排除与最终重入，整轮明确失败。

为取得当前宠物最大HP，真实重召后由非owner队友2958退选/重进刷新S36124，镰刀2960及三宠始终在Map。三宠3221226320/321/322的准确HP为210621→231229/229322/231236，分别恢复20608/18701/20615；刷新时最大HP284338/326463/252745，缺血、type204和两侧实际HP账成立。最初helper误要求peer2958也收到S219，未考虑本地公共发送链的source-view门。原生frames确有owner2960在00:19:00.358收到三条等额S219（source0、flags0x8200、animationFFFF）；peer只收公共HP同步。不是恢复丢失，也不把此失败写成整轮通过。

准确发送链为ZoneSceneRuntime的effectJournal在`item.Source==observerLease`时调用EffectDamagePackets.CommittedHealth，向施法者发布53742/219，其他观察者只同步最终53742。仅修测试观察者：peer当前S36124给出Max/HP资格，send-fence同时记录施法者的三宠视图，S219与其本人同代53742配对，并要求peer正HP多重集相同、两侧各自连续代和完整HP账。保留三宠强断言，不更改生产、不猜S219携带施法者ID。独立审计`work/tmp/four-profession-persistent-party-001-independent-audit-failed.json`再次从原hex核出三个金额。

本轮retained/closed/released均true，账号5526–5529/角色2958–2961及真实库存进度保留。`persistent-party-001-after-{fleet,dependency-hashes,ports}.json`与verify.log通过：同五PID/instance/build，Ready/auth、47项角色依赖哈希、Gateway端口及未决0。测试观察器必要增量构建`persistent-recovery-view-test-build.log`0警告0错误，原失败JSON/log不覆盖；后续002复用同四真实身份完整重跑，未因测试观察器修改重启服务。

### 复跑002：已持久召唤选择的重复请求等待超时

`work/logs/20261018/four-profession-persistent-party-002/`实际exit=-532462766，casts0，尚未任何战斗；四账号/角色保持同身份，准备记录ActualSelectedBranch均为1，并仅对首轮实际消耗的三种材料各通过公共GM补1。镰刀入场已真实恢复51292/51293/51294三条17501（00:21:39.24663–.24667），旧SelectScytheSummons却再次请求已有51292并等待新增Add。公共PrepareSummonSelection对重复项明确拒绝，Map只记诊断，不重发Add，所以观察器超时。初始“toggle取消”推测已被当前源码和没有Remove的原包否定，原三项未取消，不能写成业务丢失。

修正测试入口为真实当前选择的确保操作：已有准确目标项不重复请求；缺项使用当前协议selected+Extra原子替换非目标选择，等待相应Add/Remove并核准确三项，不写库绕选择、不清持久效果、不更改生产。独立审计`work/tmp/four-profession-persistent-party-002-independent-audit-failed.json`和被否定的初始候选原件保留。retained/closed/released均true，postfleet同五实例/构建Ready/auth、47依赖哈希、端口与未决0通过；002不是完整战斗通过。下一批继续复用相同真实身份。

### 真实003：展示身份冲突及异常退出恢复

003的23顶层/24实际输入全部有40994接纳，最后是2960/52508（00:28:46.8197478）；只有2958/52556一次本体真Miss，未发52511/52513。观察发布先后停止，finally aggregate Released=false覆盖了原主异常；不能据此断言四个角色均未释放。独立审计`work/tmp/four-profession-persistent-party-003-independent-audit-failed.json`保留原帧与最后观察时间。Map stderr在BuffDisplayLifecycle第80行严格native身份碰撞门抛出，faulted ticking被StopObserving/MapRouteClose反复等待，route.Closing缓存失败Task，Map/Gateway各Unresolved1；原binary没有观察任务复位控制入口。不是已经证明的type204、52513或计时故障，具体effect尚待新诊断。

[展示故障退休公共修复](../implementation/services/observer-fault-retirement-20261018.md)保留严格碰撞门，补准确owner/effect/caster/instance/eventProjection/TTL/stack/source有界诊断；观察任务故障终止原连接，后续实际权威退休/存档仍经原公共链，不再永久等待同一展示Task。主测试另保存failure.json及逐角色释放原件，finally不再掩盖主异常。两次必要增量构建（基础与补完整实例诊断）均0警告/0错误，两生产文件reuse通过；没有夹具复跑。

旧fleet正常down实际失败（`persistent-party-003-normal-down-attempt.log`），Map为RecoveryRequired；Login随后manager stop真实正常退出forced=false。其余4个精确旧PID/instance/runtimeSHA/command/management listener/StartTicks经检查后异常终止，明确Saved=false/SafelyStopped=false。首次脚本在Archive Pending1安全门处暂停，未终止Archive；另一次核对所有peer实际已停止、Archive Pending0/Unresolved0及同一实际进程后才终止Archive。`party-003-exceptional-stop-{before,verified-identities,results,archive-final-check}.json`及两脚本log保留完整边界。四进程真实停止后，manager `recover-crashed all`实际exit0；没有将崩溃登记伪作正常保存，也未清owner/改回执。旧内存中未保存进度不声称保存成功。

完整构建/依赖重新部署并启动，`observer-retirement-deployed-*`健康、47项角色依赖哈希与Gateway端口通过。恢复专用入口`HXSY_PARTY_RECOVERY_ONLY=1`只读加载同4既有身份，跳过Prepare/补给/GM/组队/选择/技能；Archive公共CharacterLoad在旧lease自然到期后实际取得新epoch，不把过期本身当作Released。`work/logs/20261018/four-profession-real-owner-recovery-001/`实际exit0，casts0、complete/released/retained均true。角色2958为epoch4→5，2959/2960/2961为3→4；每人入场After.OwnerPresent=true，正常退出后同代OwnerPresent=false、Lease0且实际Confirmed=true。2961入场前仍有旧owner，公共Acquire以最后Committed AssetVersion9加载为9，退出后的Version11来自正常新代业务/最终捕获，未手工恢复旧快照。账号、角色与库存保留，postfleet同新5实例Ready/auth、依赖/端口及未决0。

临时Python只读故障探针因缺psycopg在连接前停止，没有SQL结果，也不作存档证据；以上以既有C#存储与实际native入场/退出原件为准。随后限缩真实14key诊断仅为定位具体展示碰撞，不把旧003或恢复阶段记为完整战斗通过。

### 真实限缩诊断001与完整右60批次004通过

两轮均复用账号5526–5529及角色2958–2961，不创建夹具、不删除账号、角色、库存或进度。独立审计分别为 `work/tmp/four-profession-real-buff-diagnostic-001-independent-audit-passed.json` 与 `work/tmp/four-profession-persistent-party-004-independent-audit-passed.json`，原生目录分别为 `work/logs/20261018/four-profession-real-buff-diagnostic-001/` 与 `work/logs/20261018/four-profession-persistent-party-004/`。

| 真实批次 | 实际输入 / S40994 | 接纳 / 预期拒绝 | 终态与范围 |
| --- | --- | --- | --- |
| real-buff-diagnostic-001 | 33 / 33 | 25 / 8 | 限缩诊断PASS，complete/released/retained均true |
| persistent-party-004 | 53 / 53 | 45 / 8 | 完整右60矩阵PASS，complete/released/retained均true |

004的31个不同轮转键为御神鞭6、双刀8、镰刀8、双手斧9；准备步骤另实际输入52557，使全轮不同输入键为32。53次输入没有本体真Miss重试，但全部结果仍保留10个真实Miss帧；两条停止均为正常reason10，没有失败包或真正取消。不能把这些统计写成全部结果正伤，也不能将31/32与跨互斥来源累计64键混算。

完整场景已闭合：四职业各自轮转的准确本体/子结果或辅助根、51804四本人根及fresh51802→51812、御神鞭品牌终结、斧51511公共周期/51515、四请求并发、每人非法目标与死亡共8次明确拒绝、四人正常复活后继续战斗、近距队外成员排除、重新入队及退选重进后的准确本技正例。拒绝窗口中的其他来源/旧DOT仍按原包单列，不把共享负HP归成本次被拒技能伤害。

52511首先对原三宠3221226326/327/328独立确认120625保护。随后真实重召生成3221226329/330/331，不把旧保护宠冒充本次被治疗的宠；队友2958返图S36124刷新当时Max/HP，镰刀2960和三宠留在Map。实际52513发送前，三宠当前HP均210621，Max依次284338、326463、252745，type204来源52566/67/68均有效；本次分别正恢复19993、19837、18193，施法后HP230614、230458、228814。`scythe-52513-three-pet-healing.json`的Qualified/Passed及三项Complete、双方连续代/HP账均true：来源视图2960的S53742与S219逐宠等额，队友正HP多重集相同，S219仍为source0/0x8200/FFFF，不伪造wire施法者字段。

004最终四个角色均正常关闭并取得真实同代Confirmed，OwnerPresent=false、Lease=0；审计记录epoch依次9/6/6/8、AssetVersion依次50/31/44/29，`retained-roster.json`及逐角色释放原件保留。事后五实例/构建身份保持一致，五服务Ready/auth、47项角色依赖哈希、Gateway6545–6548和UnresolvedOperations=0全部通过；未把瞬时普通Pending计为未决业务。

上述通过没有复现003的具体Buff冲突。已发布修复针对“展示异常永久阻断观察任务收口/正常权威退休”，严格native身份碰撞门仍保留；003的准确actor/effect冲突根因尚未确认，异常退出的Saved=false不因新代Confirmed或后续战斗通过而改写。活宠退选/重入的独立补充批次见下文，不纳入004的53次输入。图形客户端、官服算法、PVP及未列组合仍按各自证据边界处理。

### 活宠退选/重入补充001完整通过

`work/logs/20261018/four-profession-active-pet-reentry-001/` 已完整终态PASS，29个收据/29次真实输入/S40994一一对应，21次接纳、8次预期拒绝；6个不同轮转键、全轮8个不同输入键。没有父本体Miss重试、失败包或取消，保留2个真实结果Miss帧，不宣称所有结果均正伤。独立审计原件为 `work/tmp/four-profession-active-pet-reentry-001-independent-audit-passed.json` 与 `four-profession-active-pet-reentry-001-lifecycle-independent-audit-passed.json`，两份Checks全部通过；本批为活宠生命周期的限缩补充，不替代或重算004完整矩阵。

镰刀2960原owner epoch7、三只活宠3221226338/339/340在场时正常退选。队友2958、2959、2961各收到准确三个S34024，共9条旧宠移除；原epoch7真实Confirmed后才原生重进取得epoch8，首次新召唤为3221226341/342/343，三队友各见三个准确S36124，共9条新宠出生。旧宠身份没有当作新代存活宠复用，释放、重入和出生均来自公共native路径，没有清owner或伪造回执。

其后52511保护独立验收，恢复准备再次真实重召，52513治疗的是另一组三宠3221226344/345/346。施法前HP均207769，当前Max分别280488、322042、249323；本次正恢复18785、21102、20837，施法后HP226554、228871、228606。队友刷新基线、当前type204、准确owner、双方各自可见性代、施法者S53742/S219等额配对和两侧HP账全部通过，不把首次重入三宠或出生差额冒充本次被治疗状态。

最终角色2958/2959/2960/2961分别以epoch12/7/8/10取得实际同代Confirmed，均OwnerPresent=false、Lease=0；complete/closed/released/retained均true，原四账号/角色、库存和进度保留。事后同五服务实例/构建Ready/auth、47项依赖哈希、Gateway6545–6548全部通过，五服务Pending及UnresolvedOperations均0。

003的具体Buff冲突仍未复现或定位；本批通过不扩大为该根因已修复。下一步仅计划复用同四真实身份，进行五轮持续三宠与52504的有界增强观测以定位该问题，不重复已通过的完整矩阵；本次记录不宣称该计划已开始或通过。
