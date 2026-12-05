# Map609场景计数、世界特效与电影回报闭包

2026-10-18，当前真实新号新手村至圣城旅程的直接相关公共修复。规范库索引SHA-256为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，Impact game.bin为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base`0x140000000`。只使用当前规范资料及当前Impact MCP；没有新增V15研究或移植。

## 原始链及共享阻断

`S609.ini` source919，SHA-256`88976cde65acfe3ce862628a58625b581849e97466e4b9530020eaddfd276fb9`。601先播放`Newcutscene_609_01 13 0`，再注册`Event_AddClientTriggerEvent 13 0 613`并关闭601。613恢复战斗人口14并清理表演人口，614让14仇恨原玩家。真实40331/40332分别由13/14出生，死亡事件同为702：首分支须两者当前人口均0且变量702至少1才排621/631，随后分支执行`Event_Variable 702 9 1`。不是首次杀死即跳入下一阶段。

621→629从表演人口15变为真实40333人口16，704再播放`Newcutscene_609_02`并注册661，661才恢复NPC22/23及同伴演出。没有预出生目标NPC替代这些原来源。702后的变量、世界特效、效果移除和脚本人群缺口会阻断整段，单独放宽传送不能完成3255/3256。

当前同族原文计数为IfVariable11736、RanDomVariable3750、Variable2654。宏原大小写为`Event_RanDomVariable`。当前例S002/883的9加1、890的9加50，S003/561的9加1与563的10减1；S009/304用10减999清计数。业务采用明确本地候选：无值从0开始，9为无符号饱和加，10为减至最小0，随机区间含两端；不宣称已恢复官服溢出或随机算法。

S609/626唯一当前selector16原值为`Event_GiveBuff 16 15 45107 1`，前622给予同一人口15的45107，后627继续演出。本地候选将该原族解释为撤销目标既有效果；typed动作保留`SourceSelector=16`和`SourceDuration=1`，不按45107或任务ID设成功例外。其他未映射参数继续诊断。

## 公共实现及事务边界

- `SceneVariableCondition/SceneVariableAction`接入原比较1..4、公共图编译及Map节点/原玩家评价。Map共同操作使用既有键预约，随机Before/After按operation只冻结一次；Abort不发布，重复动作身份改变拒绝，共同Release一次应用。场景生命周期持有变量，不加SQL、轮询或定时器。
- `SceneWorldVisualAction`从同一规范`position`取XYZ和原token，从`ClientPresentationBrowseCatalog.GetActorEffect`取精确effect.ini key；缺失、多义、坐标或token不合格拒绝。当前631/632为位置1/2、token631/632；640删除它们并播放位置3。未据此将未知源字段升级为confirmed或重命名。
- 复用场景快照维护有界2048世界FX和实际场景时钟。原token重复创建不重启；已有token改位置/效果诊断，先删除后允许新建。节点和共同操作同一入口；Map预检投影容量与原token预约，共同Release才发布。当前view差量发送新增/删除，晚view只同步还存活的效果；600000ms后由原场景期限统一删除，晚view不延长该期限。没有假actor或玩家强移包。
- 当前显式Reborn且合格SpawnDefinition、非offensive的脚本人群从原type3扩至type3/4。实际缺失者为人口15、20257、type4、patrol15 mode1。普通固定NPC仍须原明确人口控制引用才参与，原出生Enabled/Born和incarnation保留，不授予攻击、掉落或击杀奖励。
- RebornDialog增加原self13受众并保留准确Viewer；HateTarget13只允许当前原玩家租约及实际AI来源。初始未出生等待原来源；节点钩子或巡逻到达没有玩家上下文时拒绝，不能选附近玩家。MonsterAction0只在有实际对白时允许，不发动作0。自玩家声音使用原13/0。
- 新脚本Patrol明确要求原演员WalkSpeed/RunSpeed均为正有限值，无AI固定演员不能回退默认速度成功。
- `SceneClientTriggerRegistration(Selector,SourceMode,EventId)`仅准当前13/0。Catalog收集实际callback完整闭包、保留循环/64定义/64动作/1024扇出预算，但不把注册变为普通TriggerEvent执行。callback边按零延迟保守裁定，不能借电影回报制造未受限环。实际单槽注册/原生回传由现代Map/Game公共来源负责，另记生命周期与协议验证。

## 当前Impact世界FX证据

同批远程`192.168.1.9:13336`预检/完整模块身份已核，原件`work/exports/quest-holy-city-completion-20261018/world-script-job1..6.json`及对应结果；日志为`ida-world-script-preflight.log`、`ida-world-script-job1..6.log`。没有切换端点。

S18972 reader`0x141137F00`→consumer`0x1404245D0`：无actor的世界分支读取对象+32/+36/+40的float XYZ、+56非空资源key、+88 token，+92为0创建；空key且+92为1删除相同token。已存在token不重建。创建路径`0x14041B050`→SceneEffect虚表32的`0x140497090`，提供key直接查effect.ini；空key时才按`s%05d`/`s%d`格式生成。原生创建后600000ms清理。发送体为3个float原位DWORD、三个0、string、u32 token、u8 remove；未复用attached actor分支。

电影单次回报的当前原生依据与双向codec另由同批原生研究记录维护。S8155电影先于S37838注册；后者只保存当前player一个u16 armed槽，电影mode1结束/原生Stop后回C30079并清。不能将未知mode73照搬mode0，也不能仅因Catalog注册成功就宣称影片已完成。

## 验证和运行边界

必要Core增量`scene609-core-build1.log`零警告零错误。`scene609-tests-build1..4.log`中成功构建均零警告零错误；state2/3原失败保留，真实双死亡组件暴露人口15没有controller，依据显式脚本type4族修复后`scene609-state4.log`通过。组件先纯读真实2969身份并关闭PG，之后在分离规范世界执行，不创建/清理账号夹具、不登录或写PG。

通过范围：变量Abort、同operation动作替换拒绝、双Confirm不重加、随机1..4；两个实际公共终结HP切口产生独立40331/40332死亡及702来源，第一死变量1且不排621，第二死变量2才排621；selector16准确移除45107；实际Refresh发送世界FX、重复不重发、晚view仅活体同步、原10min两view删除、明确删除幂等。终结HP切口验证死亡生产机制，不冒充正常技能伤害、完整副本战斗或GUI验收。

最终正常依赖`scene609-tests-build6.log`零警告零错误，`scene609-state6.log`及相邻`scene609-state-proposal.json`通过：增加601→613、704→661完整电影callback闭包、不提前排callback及无源速度Patrol负例，保留前述同组全部断言。`scene609-tests-build5.log`的Core/Game/Map通过，测试编译被并行新增的SceneGatewayBoundary测试`ScenePoint+ScenePoint`错误阻断，原记录保留。19选定生产文件`reuse-scene609-state.log`轻静态通过。只顺带执行总负责人新增gateway入口的`gateway-boundary1.log`暴露独立原旗标资格问题，原失败交其处理，没有因此重跑已通过本组。

源码收口时尚未部署，build8只有此前Viewer等小批。后续第五批build10已完整复制并启动，196文件一致、五服务authenticated/Ready，包含这里完整609链及独立电影单槽Map/Game接线；身份和DDL见[运行记录](../../deployments/quest-holy-city-completion-20261018.md#第五批电影回报609后段和战斗时点更新)。角色实际电影回报、正常战斗到661/NPC及最终交付仍由旅程另验，不以预检、组件或运行Ready替代。

同批离开区域公共修复补入原始gateway kind1：仅已实际进入者可以在离开时产生边沿，待共同Confirm后消费，Abort保留且持续在外不重复触发，新一轮进入才重新装备。kind0/1配对原值到进入/离开的映射是显式本地候选，未知SQL列未升级为confirmed；不改变原生C22457仅kind0的确认门。609六个规范leave记录5/7/10/12/14/16均进入定义，原`gateway-boundary1`失败保留，修复后`gateway-boundary2`六项组件通过；最终三个修改源轻静态通过。其组件没有登录、写PG或代替真实影片/战斗。

生产主要范围：`SceneScriptVariables`、`SceneScriptWorldVisuals`、`SceneWorldVisualPackets`、`ZoneSceneRuntime.WorldVisuals`，以及Catalog动作/闭包、SceneEventProgram/GraphQualification、SharedScene共同步骤/状态/节点动作/快照、脚本人群资格及Game action白名单。没有DDL。
