# C14入场HP专项001预备恢复失败独审

本批`work/logs/20261018/shield-admission-health-cut14-001/`停在**临时上限施放前的恢复呈现门**，原分类`observation-incomplete`保留。真实51703已接纳、出招并完成观察；剑盾本人HP61305→66331，准确正HP+5026；但两观察者全部1177帧均没有S219。未施放51404、未产生51370、未保存高于新上限的退出HP、未进行第二次入场。因此本批没有覆盖`raw持久HP>新Max`分支，既不能宣告该分支通过，也不能把这次恢复呈现缺口当成C14入场HP夹限修复失效。

独立只读脚本`work/tmp/audit-shield-admission-health-cut14-001-20261018.py`，逐hex结果`work/tmp/shield-admission-health-cut14-001-independent-audit-20261018.json` SHA256 **2158AB6EED6ED22AD5B25ED25D60FB829CB613A24613C0023A9085A3099D8E01**。以下7份目录原件及console/冻结checkpoint共9份，审计前后长度与SHA不变；没有修改生产/测试/中央/status、构建、连接角色、调用运行API、启停服务或写PG。

| 原件 | 字节数 | SHA256 |
| --- | ---: | --- |
| evidence.json | 309964 | D711D6769EE5C62AE765367A0467BE8F45EDA4ACA95730E773C853DC1AC28C83 |
| failure.json | 773 | 803BE23EF9B7F21FF7044CD61D2159FA729972E96AF76FFB318B7DF2A5042053 |
| map-append.raw.log | 4038 | 2DD100BE2BDF37B6BE1A4F4A6AC961930C830290E48DD3B72C4B7F81399F2CA9 |
| map-stderr-append.raw.log | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |
| release.json | 46604 | 69F06E844A9F9228363C15898EA3057BCEB8EFE530819B2AC9B11912ADC90F91 |
| run.json | 2442 | 10A46070025BA350883FC922ADB986DAD622988EAA847B9AC4B3CE726D1EAB22 |
| sources.json | 72713 | 4035833B42F3727A54996489D0A033B952ABB2BC51D0186AB3A4169FA903C35E |

另`work/tmp/shield-admission-health-cut14-001-console.log`2376字节/SHA `2D8140E5D180ED5E69443D9C4E242366CBB4EB8AB95A23AF4D9ECA8257B320C6`；`work/tmp/ten-profession-cut14-wire014-checkpoint.json`1938字节/SHA `002847C9B55B419C20AD4DE06CE293E1FBB7E3554A0E3E61A74C0BEBC0C8EF1A`。没有把后来变化的工作树源码哈希反写为本次执行源码。

## 实际运行版与首个原始状态

本轮冻结目录`work/build/ten-profession-cut14-wire014`，Tests `87670398AAAADD3367D678D67A2FFA3F526C9E1E91610480D8C32B9DE5BB7033`，Core `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`，Game `96E8A748F6456E40C175D3FCA6ABAE06B3B263E324FE6C0E6C28630417A897A7`。生产仍为[C14](../deployments/ten-profession-native014-20261018.md) Map38340/8259b98f-8acc-437e-981f-88e7dad3c7ef；执行时AdmissionHealth源码冻结SHA为`048F9012187375D2F32A1A9C44C67AAE5526E2A28C6C48C03F7CC3FA4443A40A`，不是最初QA稿或后来观察门修订。

本人原帧分布为剑盾2962共586帧、小竖琴2963共591帧。各自只有一份最初S4038，按三个变长字符串后的当前布局独立读取，不按固定角色名长度或经校正后的观察器摘要替代：

| 本人 | 首S4038 At | level | 初始HP/Max | HP原包偏移 |
| --- | ---: | ---: | --- | ---: |
| 2962 | 746973288917 | 85 | 61305/66331 | 35 |
| 2963 | 747017638139 | 85 | 51690/51690 | 38 |

两人的独立S8825 Max与上述值相同。真实移动ACK后位置为563.107/527.633，进入无Boss战斗/无GM HP的恢复准备。剑盾此时是普通缺血，尚无新51370；此批没有人为制造、修补持久高HP或靠GM补满。

## 唯一51703输入、本人正HP与缺失呈现

真实C59811请求hex为`A3E9F7C9920B00000000`，目标2962，RequestSent At747027783737（07:13:04.8754906）。该本人流实际S40994接受At747027934452；S16863为cast94/51703、target2962，At747048203730，距输入2041.9993ms。准确接受原hex `22A0F7C914000000920B00000101`，出招hex `DF415E000000920B0000F7C906000000D9C60C4483E80344000000001908000000000000000000`。

唯一HP增量在**受治疗者2962自己的流**：At747054030330，S53742/key0 **+5026**，原hex `EED1920B00000000A2130000`。由最初61305直接得到66331，余后没有第二份HP增量，最终正常保存也为66331。它发生在本次实际出招之后、结束观察之前；不是从Harp的`TargetHpDelta=0`推断“未治疗”，也不是把显示数字当HP提交。

完整观察结束At747080067191，实际5228.3454ms，计划5229ms，`Complete=true`、`ObservationInterrupted=false`，未在出招/最后hit之前截断；源码当前g模型动作2073为prep2000ms、lastHit564ms、End1667ms，完整原生时序门另见原console。收件1次Accept/1次Action、0拒绝/失败/取消；不是技能准入拒绝。

关键缺口是双方**全部**1177帧的S219数均0，S45144和S8941也均0；`ActualRecoveryPresentations=[]`、`SourceQualified=false`准确保留。S53742本身没有source/skill/effect，故+5026只能按真实本人HP及本次quiet恢复窗口记录，不冒称完整技能来源或精确公式。原测试从Harp观察S219有接收者选择边界，但本轮连2962流也不存在该包：**只切换observer不足以修好原失败**。根已安排生产跨玩家恢复呈现公共出口修复及recipient-own观察门；源码变化、发布和后续实测必须另记，原件不回填。

## 截断门和未到达范围

`failure.json`明确在`admission/real-pre-source-recovery`报：`The real Harp input lacks complete action, victim-own positive HP or its native recovery presentation.` 这是联合门文本，独审已分别证明其中完整动作与本人正HP存在，未满足的是实际恢复呈现。不能将联合文本重述为三项全缺失。

`ActualSource=null`，没有任何51370 Add/Remove，`FirstExitNative`、`FirstRawCheckpoint`、`SecondRawCheckpoint`均null，`FirstSavedAboveBase=false`、`ExpiryReads=[]`，只有Round1两份初始状态、没有第二代入场，也没有`complete.json`。故本轮没有进入临时MaxHP生成、合法高HP保存、原来源结束/离线到期、高于新Max的原始持久值重入或第二次有界退休验收。C13入场原失败和[C14修复边界](../validation/shield-reflection-cut13-001-admission-health-audit-20261018.md)各自保持，不因本轮未覆盖而改写。

## 固定双日志与正常释放

Map stdout固定区间 **[1715893,1719931)**、4038字节；同一实例stderr **[0,0)**、0字节，与原Map proof的长度/SHA逐项相符。scope为2962/2963，`ScopedFaultBlocks=[]`；固定原文没有ClockFault、effect-clock-admission、observer failed或native identity collision。另有两条`Event_If_ScreenMessage 4 20007 17`地图事件条件保留诊断，以及37358非攻击事件抽签`Roll98/Probability5/chance-miss`，均原样保存，不说成无任何诊断或本次治疗/入场成功。未发生Boss战斗、伤害/负HP或人工proc。

最终release `Confirmed=true`、`RoadMatched=true`、`InventoryMatched=true`、`Cleanup=null`；本独审额外逐结构比较sources原库存与release最终库存完全相同、Road排序相同。剑盾2962从epoch30/v294到**epoch31/v297**，琴2963从epoch30/v242到**epoch31/v245**，两者OwnerPresent=false/LeaseUntilUtcMs0；每份release都有`HasActualConfirmedReceipt=true`，各仅一次真实admission。最终HP分别66331/66331、51690/51690，正常Close没有清owner或伪回执，真实账号/角色/库存/进度保留。

最终Transport中的route absent、两个accept=false观察通道`ChannelClosedException`是在上述主动Close后采集的终态，不是此前观察器崩溃证据；固定stderr无相应故障，正常释放与原业务失败分列。本轮结论是**已接纳恢复和本人正HP真实、原生恢复呈现缺失令专项提前停止、正常释放完成；高HP重入分支仍待真实覆盖**。
