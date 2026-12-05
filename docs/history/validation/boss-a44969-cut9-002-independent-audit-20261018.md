# Boss A44969 CUT9 第二批实战诊断独立原帧审计

本轮 `boss-a44969-cut9-002` 实际完成五个真实玩家聚集、两次剑盾普通伤害及 Boss phase0 的37533动作与受伤。下一普通输入收到原生 S1978，旧测试等待器仍等待首个伤害结果，随后有界断言退出。**这是未完成的实战诊断，不是 Boss 胜利，也没有本轮生产故障结论。** 首批001的战前可见性超时及原件保留，不以本轮覆盖。

## 原件和审计方法

读取 `work/logs/20261018/boss-a44969-cut9-002/` 的4份原始 JSON（没有 `setup.json` 或 `complete.json`）、console及post四份原件，共9份；2813条接收帧按当前协议重解。只在每个玩家本人观察流计算其受伤，在队长本人流计算 Boss HP，避免五个观察者把一次伤害累计五遍。没有运行账号、服务、构建、测试或数据库探针。

派生审计：`work/exports/20261018/boss-a44969-cut9-002-independent-audit.json`，SHA256 `9179c12d3d47b073cbd9deddadc6edd40443e601bebb35bedda6d39be6577dbb`；只读计算脚本为 `work/tmp/boss-a44969-cut9-002-independent-audit.py`。派生 JSON 保存各项原帧、完整 SHA、重算账和反向边界，不是新增游戏静态资料源。

原 `sources.json` 绑定 game SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、index SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；当前44969计划为 template level70、MaxHP10815188、AI8187。原生出生的 WireLevel1另记，不改称template level1。实际交战 actor 为 `C0000347`，与001相同；本轮没有另一个44969出生证据，不宣称 fresh actor 或新 incarnation。原件未导出权威 incarnation GUID／owner token，不从数值 actor 或 epoch补造。

## 五人移动、五宠绑定与可见边界

入场五个角色为剑盾2962、法书2965、小竖琴2963、双手斧2961、御神鞭2958。全部 `SetupHealth.Command=already-full-no-command`，起始均为各自满HP，本轮没有执行该可选战前GM治疗，不能当职业治疗通过。

原 `Formations` 记录移动前与后；各角色本人 S65238 长14字节重解到 `(511.0625,651.875)`，actor均为自己：2963/2961/2965/2962/2958对应 At `662682975440/662682976549/662682976566/662682979167/662682979326`。法书与双手斧从52.5m外、小琴从5m外、御神鞭从约351.7001m外实际到达；队长原在中心，自己的移动确认没有非零位移。最后一条本人移动确认早于初始pull输入383.5785ms。五人的 `Formations.After` 同位置、同起始HP，不能只从聚集推断命中。

四个近处成员在入场时已有 Boss 出生；2958在到达后于 At `662686622619` 收到准确 `C0000347/44969` 出生，HP=MaxHP10815188。001缺少远处成员可见性的前置在本轮已越过。

每人原生 S62569 槽0、S2962 level80/status1、S554 active1及特殊模板63500的 S36124重新核对，绑定如下。出生包确认 Picture、level、HP和 master；源神ID、star1与资源模型来自保存的持久/当前Catalog计划，没有把它们说成出生包直接携带的字段，也没有独立保存C13189出站字节或图形渲染验收。

| 主人 | 保留源神ID | 实际宠 actor | Picture / 模型 | HP=MaxHP | 绑定→释放，同 epoch |
| --- | --- | --- | --- | --- | --- |
| 2962 | 6 | C0000350 | 951011 / m951 | 125385 | epoch17，v224→226 |
| 2965 | 106 | C0000351 | 661011 / m661 | 131654 | epoch16，v203→205 |
| 2963 | 7 | C0000352 | 979011 / m979 | 106577 | epoch17，v202→204 |
| 2961 | 5 | C0000353 | 790011 / m790 | 106577 | epoch14，v72→74 |
| 2958 | 2 | C0000354 | 610011 / m610 | 131654 | epoch17，v106→109 |

重要限制：2958本人在 At `662686622480` 收到 `S34024 C0000354`，早于pull输入19.2631ms；保存帧没有该宠重新出生。这里只证明自己的宠物视图移除，不据此宣称真实死亡、收起或归属释放。所有观察者中，以上五宠作为 source 的 S219/S8941/S47988均0，故五宠出战出生不能升级为宠物攻击、治疗或15招技能通过。原 `EidolonNativeCaptureSummary.Boss=0` 是捕获摘要，各宠 `ActualActionAndDamageWithHpObserved=false`、`FullSkillAcceptance=false`；不能把它当某个 Boss encounter 的通过证明。

## 初始拉怪、phase0与首轮pulse的准确账

以下 At 是原始单调计时值，频率10000000 ticks/s，不是UTC。以首个pull `SentAt=662686815111` 为相对0ms。两个原 `Engagements` 均保存出站 `C31053` 字节 `4D79470300C000`，即 target `C0000347`、mode0；不是职业技能结果。

| 事件 | 原 At | 相对pull ms | 实际证据 |
| --- | --- | --- | --- |
| 初始输入 | 662686815111 | 0 | 原Engagements[0].SentAt和RequestHex |
| 初始Started | 662688838482 | 202.3371 | S219 source2962→Boss，animation1220 |
| 初始切片HP | 662701377090 | 1456.1979 | Boss S53742 key0，-22675 |
| 初始切片结果 | 662701588024 | 1477.2913 | S219 source2962→Boss，22675，animationFFFF |
| phase0动作 | 662721754767 | 3493.9656 | S47988 cast1，sourceBoss，skill37533，target2962 |
| 首轮pulse输入 | 662722047367 | 3523.2256 | 原Engagements[1]的新C31053 |
| pulse Started | 662722102532 | 3528.7421 | S219 source2962→Boss，animation1220 |
| Boss首击本人HP | 662726764175 | 3994.9064 | 2962本人 S53742 -6794 |
| Boss首击结果 | 662726774682 | 3995.9571 | S8941 skill37533，Boss→2962，6794 |
| pulse切片HP | 662731779945 | 4496.4834 | Boss S53742 key0，-23809 |
| pulse切片结果 | 662731794009 | 4497.8898 | S219 source2962→Boss，23809，animationFFFF |
| 下一普通拒绝 | 662732842299 | 4602.7188 | 2962本人 S1978，echo31053、code0 |

S219 Started内虽带amount，也只作开始展示；只有FFFF切片和其对应HP入伤害账。两次22675+23809=46484，与Boss实际两个负HP精确相等，最后观察HP10768704，仍约99.570197%。没有到80%阶段，没有37534动作，也没有Boss HP0/死亡/奖励或胜利证据。

37533不只出现动作。队长流有cast1/2/3的三个真实S47988；分别始于 At `662721754767/662761923826/662802082037`。每次所有五人本人流均有 source `C0000347`、skill37533 的结果，四人正伤精确对应本人S53742，御神鞭三次均amount0、flags8（Miss），本人无负HP。以下每一列只计其自己的接收帧：

| 玩家 | 起始HP | 三次37533实际amount | 另计Boss普通实际切片 | 本人总HP变化 | 窗口最后观察HP |
| --- | --- | --- | --- | --- | --- |
| 2962 | 66331 | 6794 / 7268 / 6998 | 4410 / 4410，另一次Miss0 | -29880 | 36451 |
| 2965 | 46115 | 11893 / 13038 / 12151 | 无 | -37082 | 9033 |
| 2963 | 51690 | 13962 / 12175 / 12821 | 无 | -38958 | 12732 |
| 2961 | 47267 | 8353 / 7990 / 8517 | 无 | -24860 | 22407 |
| 2958 | 46868 | 0 / 0 / 0，均Miss | 无 | 0 | 46868 |

2962所受Boss普通Started可显示5513，实际FFFF切片与本人HP为4410，不能用Started金额代替最终伤害。本轮没有观察到本人正HP变化或职业恢复输入。后三次37533中的后两次发生在等待下一普通结果期间，属于同一未结束场景的继续AI推进，不是第三次玩家普通输入接纳或新阶段证明。该表是窗口在线HP账，不冒充持久HP保存证明。

## 下一C31053拒绝与测试节奏边界

唯一原生拒绝为 `BA074D79000000000000`：S1978、原请求31053、code0。它距前一真实Started为1073.9767ms，距前一FFFF切片104.829ms。原件没有保存这一第三输入的出站SendAt/字节或第三个Engagement记录，不能伪造精确第三次发送时间；明确拒绝31053由原生回执本身证明。

该角色已保存的四份 S8825 原生攻击clock均18t，即1800ms；最后一份早于pulse Started。当前公共实现 `SharedScenePlayerOrdinaryCombat.TryBeginPlayerOrdinaryAttack` 保留既有 `short(int(clock*.8))` 的准入deadline，因此本clock对应14t=1400ms；`CancelPlayerOrdinaryAttack`（mode2）仅撤剩余切片，不清deadline。以上是现有源码的本地实现说明，保留已有来源标签，不新增旧版本参考，也不称官服算法。1073.9767ms的拒绝时序与仍处准入期限一致。**S1978 code0为通用拒绝，未编码具体Cooldown枚举，原件也未导出服务端该次deadline或具体Preflight错误，故不把时间关联升级为一条不存在的精确服务器原因日志。**

原failure/console为 `A serial ordinary probe produced no first native outcome; it was not turned into an unbounded damage loop.`：旧等待器没有把已出现的拒绝作为终态，等伤害结果超时后按有界断言退出。原 `Casts/CastObservations/Encounters/ContributionPacing/SkippedInputs/LocalFailures` 都为空。当前harness后来新增原生clock等待和S1978即时终态处理，不在本轮原件内，不能回填成本轮已执行或已通过；没有为审计另跑账号验证。

## 正常释放与事后运行范围

五人按 `Close`／`WaitReleased` 原入口退出，`LocalFailures=[]`，最终 `Retained=true`。保存的释放快照均 OwnerPresent=false、LeaseUntilUtcMs=0，epoch与上述绑定一致。helper要求同账号角色、当前owner epoch的 `cold/ReleaseOwner` 已 `confirmed_utc_ms` 且结果status为Confirmed，不能只凭owner NULL算完成；原件没有逐份回执正文，因此不宣称重解了所有回执字段。准确终态为2962 epoch17/v226、2965 epoch16/v205、2963 epoch17/v204、2961 epoch14/v74、2958 epoch17/v109，保留角色和业务数据。

post原件五服务都 running/ready/authenticated，runtime主DLL=health BuildHash=当时build hash，47依赖（11+6+13+10+7）全部Match；四个6545–6548端口均由Gateway43264监听。Map PID37336/instance `d04d3418-7d7a-4235-b87a-deee75b88e04`，DLL SHA `18dbd85b9211ee4c25636a0a0dc334081986c2834c074d6f08fa44cf2bade45e`。五服务UnresolvedOperations均0，Archive Pending1如实保留，其余Pending0；不把Ready/未决0写成全队宠物、后续阶段、击杀或稳定性验收，也没有全图stdout/stderr无异常的审计结论。

## 原件SHA256

审计前后9份长度和SHA未改变。下表短名称在批次目录或 `work/tmp/` 中唯一对应本轮前缀：

| 原件 | SHA256 |
| --- | --- |
| failure-team-A.json | 0c797bec4f3175cc8401241ea9b14202cc1a1c7f35897c3382ab0b8d2fb47782 |
| release-team-A.json | 5b81167b97b3cdcb9ff8373fc4413987ba23777fca26183353dc9f4dbaa942eb |
| sources.json | ce7f799b157980ee1132753153c66e9960071e0586be9e475abdd38b3d47a90d |
| team-A.json | 85771fae5809864e1a218bf491ba3a06dfb064e3f072ed88bc0de42c06e0f086 |
| console.log | 414051d4b60885a09634a6a6b08de9fac625654eddaff9f8a7f92eef5f314a69 |
| post-dependency-hashes.json | f78f8c3f9841a3664ad17a4fbe6e39cd6d2b80868489c97e70307726d9083888 |
| post-fleet.json | e4b7806cea9a938f4dbceb9b548692ac38838e936a195d102eb1cdbea63777f2 |
| post-ports.json | b66b4af7fe48f5f058dfd40a6b0dce173475088b6ee562b9f278595953d5807d |
| post-verify.log | 8fc5e2422ca645930559552a859d69a4d2a419529bb0f5d9feb736b4ee4d5598 |

下一批需实际重新证明合法普通节奏、五成员贡献、五准确宠物在场动作及来源HP、80%阶段37534和自然击杀/释放；其他机制Boss与第二队、反复战斗和死亡复活仍独立待验收。此次审计不修改生产或测试，不增加新回归范围。
