# C15 B006：双刀普通请求拒绝与正常收尾独立审计

日期：2026-10-18。唯一对象为 `work/logs/20261018/boss-b45903-43460-cut15-006/`、对应console/run及已保存C15 post核验。原批首场45903在并行贡献阶段因真实拒绝结束，`Encounters=[]`，**新增自然胜利0**。本报告不混入C16的实现、部署或后续运行结果，不补写拒绝原因。

## 原生拒绝与实际站位

| 事件 | 原Timestamp（10MHz） | 原Hex |
| --- | ---: | --- |
| 双刀2959本人Move到达ACK | 786974914883 | `D6FE8F0B000096040D44C6AA0344` |
| 发往当前Boss C000036E的C31053/mode0 | 786974921466 | `4D796E0300C000` |
| 双刀本人S1978 | **786974956229** | **`BA074D79000000000000`** |

ACK至请求0.6583ms，请求至拒绝**3.4763ms**。3825个原帧中只有这一条S1978；没有双刀2959→该Boss的S219 Started、最终普通结果或准确扣血贡献。S1978的原请求字段为31053，剩余零字段没有导出具体server enum。它证明本次实际请求被拒绝，不证明OutOfRange、Cooldown、AttackPending、参与者预约或某个成本原因。不能将其改写为丢包、Miss或已接受。

当次 `actual-safe-ordinary-source-admission-point` 记录：Before `(570.55676,522.6832)`，请求及到达点 `(564.07166,526.66833)`；Boss前后点均 `(563.107,527.633)`。ACK原float32为 `(564.0716552734375,526.6683349609375)`；JSON点距约**1.3642423m**。与该观察者原生Boss出生float `(563.1069946289062,527.6329956054688)`另算为1.3642362m，差异仅作坐标精度核对，不把旧出生位置替代发送前实际Boss位置。

原候选范围为 `2 + player1.5 + Boss0.707044 + publicPadding1.5 = 5.707044m`，减本地0.25余量仍5.457044m；原 `EligibleAtObservedPoint=true`，当时捕获的准备圆为空。因此不能继续仅凭这组距离将本次命名为“超距”。该范围来自实际捕获的入场资料边界，不是对Map全部最终offensive/effect资格的权威快照，也不证明经过路线或碰撞全部安全。

资料边界原样保留：owner2959、assetVersion88、inventorySHA `95FABB73038CB81EB64770EC1E9858B16B4751F9AFBE2DA884BEFAF6DFC5CA7A`，主手实例1119738/模板17386/容器1/slot5/耐久99，nativeLevel85；default/base/entry/conservative均2。原provenance中的历史候选标签不改名为当前官服公式。本人S8825攻击钟13t，旧Ready记录无previousStarted；该本地门仍不能反推server时钟或具体拒绝原因。

## 首错之前已发输入，首错之后停止与排空

| owner | 原输入 | SentAt | 原观察EndedAt |
| --- | --- | ---: | ---: |
| 2960 | 原宠selection | 786974770957 | 786975109429 |
| 2967 | C31053 | 786974830131 | 786975050380 |
| 2964 | C31053 | 786974850524 | 786975069665 |
| 2966 | C31053 | 786974871374 | 786975088499 |
| 2959 | C31053 | 786974921466 | 786975020057 |

以上五次都早于S1978。原23条Engagements及两次51604请求中，没有记录首错之后的新输入；不是把一个失败请求偷偷重试至成功。原聚合异常保留“一次双刀明确拒绝＋五次首错停止门”，`LocalFailures=[]`，无停止发送或正常释放错误。

SHA匹配的冻结021 Parallel/helper在首错后置停止新输入标记，每个原任务finally走其owner的selection0与普通mode2，主流程等待全部原任务及治疗worker后再次停止全队；main最终正常Close并WaitReleased。**表中EndedAt在StopOwner调用前采样，不能冒充服务端停止确认时间**；原件没有逐个停止请求的专用回执。局部任务终态、没有新send记录与最后真实Confirmed释放分别作为各自证据，不将它们混成未知事务已被任意清理。

在途魔枪请求 `SentAt786974871374` 随后仍发布Started：At**786976090940**，`DB00960B00006E0300C0385D000001004E1D0000`。它来自首错前的原请求，不是首错后新增输入；普通动画非FFFF只是起手，不能当最终伤害或成功贡献。圣剑与杖也保留起手原帧；原贡献摘要仍false，未补造五人五宠通过。

## 五本人HP、存活与释放

只用每个受益者本人的初始S4038和本人S53742/key0逐点累计；本批本人S45144为0，不双计S219起手或展示。全部S63709均为入场flags0，没有Dead1。

| 角色 | 初始S4038 HP/Max | 全部正HP | 全部负HP | 末次本人HP | 最终epoch/assetVersion |
| --- | --- | ---: | ---: | ---: | --- |
| 2967 | 46768/46768 | +0 | −0 | **46768** | 16/v216 |
| 2964 | 53273/53273 | +0 | −0 | **53273** | 14/v189 |
| 2966 | 51129/52942 | +18309 | −29029 | **40409** | 25/v261 |
| 2960 | 1/81634 | +95861 | −48119 | **47743** | 17/v124 |
| 2959 | 39144/39144 | +0 | −0 | **39144** | 16/v91 |

镰刀初始HP1并非本场死亡：唯一开战前setup恢复+81633；魔枪开战前setup+1813，另三人已满没有GM命令。表内正HP包含这两条准备值；扣除它们后，镰刀战斗正HP14228、魔枪16496，其余为0。不将这些全流窗口总额唯一归给某个HOT或本体公式。两次51604均真实接纳/动作1/0取消，末尾原HOT仍可随正常释放过程继续恢复；不能因首错后还有正HP就写成新治疗重试。

末次本人流保持五人存活；该表不是新PG读取的最终保存HP，也不拿不同角色的Close时刻冒充同一时间快照。原release逐角色为Holy2967 **16/v216**、Staff2964 **14/v189**、Lance2966 **25/v261**、Scythe2960 **17/v124**、Dual2959 **16/v91**，全部 `OwnerPresent=false, LeaseUntilUtcMs=0`。原正常收尾通过WaitReleased/HasConfirmedArchiveRelease后才写这些owner记录，没有normal-release LocalFailure。该helper要求Archive Confirmed而非只看owner空；本报告没有重新连接PG查询或制造回执。release文件本身没有额外独立Confirmed布尔值或每人receipt ID，不虚构这些字段。

## 固定Map、0新增胜利与边界

C15 Map仍是PID23020/`29779e2c-493b-4923-bf9d-dd559bda6190`。只核原固定stdout `[7197626,7214054)`、16428 bytes，SHA `7CCF4A9AE3F59DB49928A3D6E582EB6328535A136FD6838E392A2C88EBE3E477`；stderr `[0,0)`，SHA `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855`。保存原片段与当前旧日志对应字节完全相同。`SceneInterference=[]`、`ScopedMapFaults=[]`，固定双片段没有clock/observer/native collision故障。**这不补出普通拒绝enum，也不延伸为其他批次或整个Map永远无故障。**

此前27条Pacing和1条SiphonWait已保留机制观察；typed59119/cast328/slice0的真实5962伤、budget298、Boss1204665→1204963并不使未完成Encounter变成胜利。停止后 `UpdateActorsCore / Roam / returns=2` 的564663恢复将同一Boss补回1769626，归巢另计，不是第二次Siphon、玩家伤害或死亡。没有BossHP0或native死亡，43460及第二轮未推进，原失败与零新增胜利不改写。

原存post证据为C15五服务Ready、Unresolved0，47依赖匹配、四端口由原Gateway26708监听；只读取这些固定旧记录，未运行verifier或探测当前C16服务。原始run冻结为wire021/Test `4290C8B5D6657AC20976F715CFF44D55D7CD11D7B0B95828CA13E3659A5BF996`，Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`、Game `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`，实读三个冻结文件均相符。与原run SHA一致的main/Parallel/OrdinaryGeometry只作本次证据结构解释；不以C16生产源码反写本次原因。

## 不变原件

14份原件审计前后SHA相同，逐帧索引/Hex、范围资料、全部本人HP、release及固定Map边界见 [JSON](../../../work/tmp/boss-cut15-006-ordinary-rejection-audit-20261018.json)。本次仅写指定两份独审文件，没有源码、中央/status、build/live/服务或PG操作。

| 原件 | Bytes | SHA-256 |
| --- | ---: | --- |
| `failure-team-B.json` | 11093 | `D7B6B3658C95D30D56EB1A618831C0573BF8C788C228AF3013A8153274CAAF79` |
| `map-append-team-B.raw.log` | 16428 | `7CCF4A9AE3F59DB49928A3D6E582EB6328535A136FD6838E392A2C88EBE3E477` |
| `map-append-team-B.raw.log.stderr` | 0 | `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855` |
| `release-team-B.json` | 12128 | `7B6F6943860FC542E2365314F30F6BEB7DA7B207018FFA3203F3269B55A12EC9` |
| `run.json` | 3597 | `01B45780A4D35F53CD9264F267A2C2F635D5B61CC073AC5E733910C782A56C0A` |
| `sources.json` | 8897 | `8D25D2D5107B3D2F0583F2D5191584A95E864CCBAC5C1595910DFFFD399635DA` |
| `team-B.json` | 1242942 | `4463B361372608838963353D0B6958FC27C5D67832C6D90C567ECBEEB04D8B50` |
| `boss-b45903-43460-cut15-006-console.log` | 20469 | `7BD0F030226E59A10CEC8D20BE5C2CB26C81B127D02C4AEAC17CCE5F7439BED3` |
| `boss-b45903-43460-cut15-006-post-dependency-hashes.json` | 8523 | `32A47D5283201604E47DC92F62C1CEE2DC0D025385B17163832EAF6F0ACDD0F5` |
| `boss-b45903-43460-cut15-006-post-fleet.json` | 12797 | `76F0A60E92098610FC7C8A08CFD93AE352539C0C96A3724498C3757163012D9B` |
| `boss-b45903-43460-cut15-006-post-ports.json` | 293 | `F854A9088BC45B4B03890C0857B431C2A1EFDE8D5F5C48728FA07C24B6D9DDB5` |
| `boss-b45903-43460-cut15-006-post-verify.log` | 610 | `34505398895378CC95F4E6C408FF460F19E081CF443EBADFFC5C5325CA845974` |
| `boss-b45903-43460-cut15-006-run.ps1` | 2214 | `8D03916F5679EFE1CAABC79CAC546B530B3E8D4715257EA9A35AEA57DC43493E` |
| `ten-profession-cut15-wire021-checkpoint.json` | 2664 | `3A8C915141C58DE307F5EB8181A5D9CA192ED895F1122F64ADE0C35D250DE2DA` |
