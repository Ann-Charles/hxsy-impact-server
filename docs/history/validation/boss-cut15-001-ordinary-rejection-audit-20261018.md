# CUT15 Boss首A普通攻击拒绝独审

本批`work/logs/20261018/boss-ab43460-45903-cut15-001/`首A/43460第一轮以真实C31053拒绝终止；没有自动重试，不能记为Boss胜利、两Boss覆盖或稳定性通过。证据支持**警戒圈仍有效时，靠近步骤保留了原安全点，而随后普通输入没有实际近战距离保证**。这比“ready和send之间被一次新后台移动推走”的假设更具体；不据此宣称双手斧职业回归。

详细独审JSON `work/tmp/boss-cut15-001-ordinary-rejection-audit-20261018.json` SHA256 **8298F65912E68C067CC98779A2BC41FD4756C588782588E686C19844E97C53E0**。只读解析原帧、固定Map区间和既有post文件；未运行账号/API、PG探针、构建、启停或修改测试/生产/中央/status。下列11份终态原件在审计前后长度与SHA一致。

| 原件 | 字节数 | SHA256 |
| --- | ---: | --- |
| work/logs/20261018/boss-ab43460-45903-cut15-001/failure-team-A.json | 2807 | 47F74FE6CCBE9AAA29E4F46D58DD96E44FDDF77B09160A2A72D169999D61986D |
| work/logs/20261018/boss-ab43460-45903-cut15-001/map-append-team-A.raw.log | 329345 | B539A2FD6A5ABC7400DECA19969FD28A6CF7CE25D688C4B43E68542F50F3F149 |
| work/logs/20261018/boss-ab43460-45903-cut15-001/map-append-team-A.raw.log.stderr | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| work/logs/20261018/boss-ab43460-45903-cut15-001/release-team-A.json | 3842 | 6A3602CB1712AAD5F16E6072416C522784848A6DEDA9D52A6B4E3B9DC552F8FE |
| work/logs/20261018/boss-ab43460-45903-cut15-001/run.json | 2475 | 5D35405FC6E0801AC91E4D06F7CB4222FE762EA7D26A9F21867629835CE7524A |
| work/logs/20261018/boss-ab43460-45903-cut15-001/sources.json | 8498 | C9CC03D8BD6457338EFEA7A2CAC297ED5B6C28835C6D97CE31B78B307E3E37E0 |
| work/logs/20261018/boss-ab43460-45903-cut15-001/team-A.json | 1769871 | 3C3FEDCB7091898F681655FA406CB1A3915E5E3A9B0E636953B1CCE7CA76374F |
| work/tmp/boss-ab43460-45903-cut15-001-console.log | 16219 | 045943B63751037D59DEFADA1D68A1D11372FE2914F7C2BD380FB6D354FCEE79 |
| work/tmp/boss-ab43460-45903-cut15-001-post-fleet.json | 12797 | 76F0A60E92098610FC7C8A08CFD93AE352539C0C96A3724498C3757163012D9B |
| work/tmp/boss-ab43460-45903-cut15-001-post-dependency-hashes.json | 8523 | 32A47D5283201604E47DC92F62C1CEE2DC0D025385B17163832EAF6F0ACDD0F5 |
| work/tmp/boss-ab43460-45903-cut15-001-post-ports.json | 293 | F854A9088BC45B4B03890C0857B431C2A1EFDE8D5F5C48728FA07C24B6D9DDB5 |

## 真实拒绝与时钟边界

冻结执行目录`work/build/ten-profession-cut15-wire015`，Tests `A7A40E3CAE2656D30FEBB76970D1AED9944E2ED844033641FAF262BD23032B74`、Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`；Map23020/29779e2c-493b-4923-bf9d-dd559bda6190。目标为实际S36124出生的Boss C000034F/3221226319、模板43460；当前斧2961是首个失败输入源。

真实请求`4D794F0300C000`（C31053/目标Boss/mode0）记录SentAt **753398879479**。其本人流At **753398897596**收到S1978 `BA074D79000000000000`，其中原请求消息为31053；仅晚**1.8117ms**。该普通输入没有S219 Started/切片结果，Engagement ActualResults=[]、本窗口目标HP0变化。失败原文与release内失败均原样保留；没有把本次拒绝当成Miss、accepted、action-only或已扣后未回包。

此人WaitOrdReady RequestedAt753398877835→ReadyAt753398879457，仅**0.1622ms**；最新S8825当前攻击间隔20t，PreviousStarted=null、ConservativeNotBefore=null。没有此前普通Started需要等待，不能把本次失败归为重试过快。此前Shield/Book/Harp的真实普通伤害及宠贡献属于其他输入，不能补给斧这一输入。

## 最后位置、三次躲圈与靠近空操作

按项目现有协议读取S65238/浮点本人XY；Boss S44113仅读取source XY的1/16坐标，不拿可选target XY当实际位置。

| 证据 | At | 实际位置/意义 |
| --- | ---: | --- |
| 斧最后本人S65238 | 753310079613 | (598.928955,307.178925)，hex `D6FE910B000074BB1544E7969943` |
| 斧流最后Boss S44113 | 753294817227 | (603.5,314.25)，mode108，hex `51AC4F0300C0B825A4136C000000000000001E000000000000000000000000000000` |
| 第三次真实S50740 | 753359031681 | 56176，aim(606,314.25)，radius6、prep2000ms、End2333.328ms |
| 第三次躲圈完成 | 753359534075 | AllNativeArrivalsObserved=true；只Shield产生新ACK，斧原点已经安全 |
| 斧普通输入 | 753398879479 | 警戒圈保守deadline753407364961尚余**848.5482ms** |

三次躲圈分别Sent/End为753138358450/753138383010、753248663561/753248676674、753359509428/753359534075，全部实际到达。每次先有本场先前56176/cast3对2962、2961的独立本人正伤和本人负HP证明，后续才躲；不得抹去首次必要双受击，三次到达也不代替斧普通输入准入。

斧最后本人ACK到输入相隔**8879.9866ms**，期间没有自己的新S65238或S44113。最新原生两点相距**8.4198907米**；斧距警戒aim约**9.9999892米**，是安全点。按公共贡献站位候选，当前Boss旁的near点为(606,315.25)，距警戒aim只有1米，仍在radius6+body1.5的圈内。

公共`AvoidCircles`对这种形状会把“不安全的请求near点”换成“当前已安全的位置”；`RefreshCore`随后可能因moving.Length==0直接返回，不生成新的移动记录。`EnterContribution`已返回不能推导“当前实际已靠近”。本批没有斧member-real-approach移动记录/新本人ACK，与此路径吻合。随后WaitOrdReady只核普通时钟，不验证这一步的实际range；原调用在该返回后直接发送。因此需要协调的不只是send瞬间后台移动，还包括“圈内near请求被降为保留safe点”的成功返回。

这些是最新原生观测位置，并非精确到Map准入瞬间的同帧内存快照。拒绝后下一Boss S44113在753400209340才到达，不能用其后的位置回写发送前。原件也没有记录本次普通profile的权威MaximumRange数值，故这里不编造确定的服务端距离枚举。

## Map拒因能与不能证明的部分

固定stdout `[10434,339779)` 共329345字节，SHA `B539A2FD6A5ABC7400DECA19969FD28A6CF7CE25D688C4B43E68542F50F3F149`；stderr `[0,0)`，0字节。两保存raw文件均与运行原路径准确固定区间逐字节相同。ScopedMapFaults=[]，没有本scope ClockFault/observer failed/native collision；保留地图事件条件等普通诊断，不把它们称为本次普通拒因。

本固定Map区间**没有具名ordinary/preflight拒绝原因行**。现有`MapRuntime.HandleOrdinaryAsync`将可见性/资料/预约失败及所有`PreflightMapOrdinary`非null枚举都折为同S1978；预检复用`TryBeginPlayerOrdinaryAttack`，其有真实distance>profile.MaximumRange拒绝门。故最新位置、有效圈及空靠近足以指出测试协调缺口，**OutOfRange只是高度吻合的空间推断，未取得该次实际enum日志**；不能把无具名日志写成已经直接证实，也没有资料支持声明职业或生产公共算法故障。

root正独立修改测试移动协调；审阅时工作树已有新SendOrdinaryContribution/ordinaryContributionOwner，不能把后来代码反写成冻结wire015已执行。本报告未修改任何这类源码。

## 释放与后续验收边界

release保存全部5人的OwnerPresent=false、LeaseUntilUtcMs0：2962 epoch34/v307，2965 epoch22/v227，2963 epoch34/v253，2961 epoch20/v94，2958 epoch23/v128；Retained=true、原Failure不为空。本紧凑release文件没有嵌完整Archive回执hex；父任务已完成实际正常释放核对，本独审不追加PG探针或伪回执。真实账号、角色、库存与进度保留。

既有post显示五实例均Ready、UnresolvedOperations0，47依赖全部Match，6545–6548均监听；Archive Pending1如实保留。它们证明这次退出后的运行基线，不抹除原输入失败，也不扩成“无所有业务诊断”或Boss稳定性。

公共下一步应在原encounter预算内等已证明警戒圈完整结束（等待中保留合法治疗），将时钟ready、最终实际Boss位置靠近与一次send放入同一移动协调边界，检查原生到达与实际距离；仅原owner的短首结果/明确拒绝窗口暂停战术移动，所有终态释放该边界。真实拒绝仍原样失败，不自动重放未知结果、不改变Boss概率/伤害/HP或原最终5+5/phase/双本人受击/死亡门。修订、编译和新实测另记；本批尚未建立斧/后续鞭的本场贡献、全员轮转、Boss死亡或45903吸收验收。
