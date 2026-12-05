# B队43460 CUT14首轮自然胜利独立审计

仅验收`work/logs/20261018/boss-ab43460-cut14-001/`的**Team B、Round1、Boss C0000357/3221226327**。该场真实pull后33.183168秒自然HP0，五成员和原五宠贡献、两阶段新准备/动作、同cast双本人受击及五死亡包均由本轮原帧闭合。第二轮确有成员死亡失败，本文不将首轮胜利改写为双轮稳定通过；B2原因由其独立审计处理。

`team-B.json.Encounters`累计包含A两轮，不能取数组前两项当B；Map raw同样从A阶段开始累计。只读脚本`work/tmp/audit-boss-b43460-cut14-round1-20261018.py`按Team/Round/actor筛选，重解8112条本队保存帧；完整逐hex结果`work/tmp/boss-b43460-cut14-round1-independent-audit-20261018.json` SHA256 **8A8A4DD3EE32584FAFE108690B03B33FDFCB1242426D1356C070FF6BE797374C**，精简结果为同前缀`independent-summary-20261018.json`。8份原件审计前后长度/SHA不变。未修改生产/测试/中央/status，未构建、连接账号、调用运行API、启停服务或写PG。

| 原件 | 字节数 | SHA256 |
| --- | ---: | --- |
| team-B.json | 2657561 | 821609913236D1BE97B036D9E9BE8DF2327596B3EA6549AE98F9A5B73CBE6E12 |
| release-team-B.json | 2935 | 9245146306E2F38C9465DDADB442CE987CABE2AA57C209609A431B0DF27C41D5 |
| run.json | 663 | 793E8E37ADE7D386DA731D5E6F7C29B1D75C2AD40AA2B6CA13889F18D01BED44 |
| sources.json | 5478 | 9BCDCB66FEF98C6F8253E3FE9CF1A45E5D6FC11F740B59118A0074EE61F6FF2B |
| rotation-B-1-43460.json | 159478 | 1FF42C6D3C87F0840A68FACAFF4750E9520C0AF134F966263D4F7DE69CD6AC1C |
| failure-team-B.json | 1900 | 9A69844A60932BF28143A11061BE30C8FAD32DCDE8B1759DC682C9386238C380 |
| map-append-team-B.raw.log | 1573352 | 5634EE887EBB9A14910A3FD4F4110D40C14B8DF62F4D38DAEA62F4766F20723B |
| map-append-team-B.raw.log.stderr | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |

## 本轮来源和五名本人贡献

`run.json`为C14 Map38340/8259b98f-8acc-437e-981f-88e7dad3c7ef，Core `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`、Harness `155C4CF5F3B9EE50D7811DC94E4DEA84585A92E55F8BA17156941766F2222FCB`；发布身份见[C14记录](../deployments/ten-profession-native014-20261018.md)。当前Game样本`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、资源索引`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。Boss43460模板level65/AI3257/HP1037156，实际出生WireLevel1另记。

本轮NativeEngagement的实际leader/front是**镰刀2960**，不是Members原始列表首项圣剑2967。真实普通pull19054与本人所见Boss负HP等额；逐成员串行段均有准确本人source→本场Boss的S219普通cut（animation65535）及相邻本人Boss HP。下表不是全场技能body或全部输出。

| 本人/职业 | 串行普通正伤=本人所见HP损失 |
| --- | ---: |
| 2960 镰刀 | 57162 |
| 2967 圣剑 | 28957 |
| 2964 双手杖 | 24179 |
| 2966 魔枪 | 42552 |
| 2959 双刀 | 35524 |

## 同五只原宠的真实贡献

各宠主人流只有一次准确63500出生，master/owner、80级、picture和HP与真实持久slot0绑定相符；B1存活期没有这些原actor的Remove或换宠补门。partner/star通过准确持久槽关联，wire自身只提供owner/model/level/HP，不因此宣称图形渲染、守护/连携或全部三招通过。

| 主人/原宠 | pet actor | picture / 出生HP=Max | 实际cast/skill/正伤=HP损失 |
| --- | --- | --- | --- |
| 2960/4 | C0000352 | 730011 / 131654 | 77 / 54007 / 22444 |
| 2967/112 | C0000353 | 721011 / 119116 | 78 / 54028 / 23775 |
| 2964/103 | C0000354 | 651011 / 119116 | 80 / 54055 / 27304 |
| 2966/109 | C0000355 | 711011 / 131654 | 82 / 54064 / 28781 |
| 2959/3 | C0000356 | 670011 / 106577 | 83 / 54004 / 45518 |

每项用该宠主人流准确source/本场target的S47988、正S8941和Boss HP配对；表列首个充分正伤cut，多段招不被拆为多次独立随机样本。B1这些准确原宠→Boss本人流未见Flags8/Value0的Miss结果，不能推成命中率结论。原`FullProfessionAcceptance=false`、`FullEidolonSkillAcceptance=false`保持。

## 两阶段新prep与同次双本人HP

100%阶段实际56174/cast72、73与56176/cast74。准确HP由999048→979994跨95%，原负HP At737211032744、保守新阶段下界At737211074278；随后另有新的S50740准备→共享56176/cast75，并有阶段1独有56175/cast76。未借A、另一轮或阈值前的同ID旧起手填门。

| 阶段 | 准备At→动作At | cast | 准备至动作 |
| --- | --- | ---: | ---: |
| 0 | 737170894930→737190960698 | 74 | 2006.5768ms |
| 1 | 737221079948→737241170427 | 75 | 2009.0479ms |

cast74为同一次56176范围动作：镰刀2960本人S8941正伤9474、本人S53742 -9474；魔枪2966本人正伤16376、本人HP -16376。各用真实victim本人流，未借另一个观察者代替。cast75只一名本人受击，没有拼用cast74的第二个目标。S8941无castId，仍保留准确Boss/source/skill、实际动作与hit700ms有限窗口及相邻同技End边界的本地关联，不臆造wire字段。

## Boss死亡、正HP和固定双日志

五个观察者分别从各自出生HP1037156累计S53742/key0及S45144/key0，均为**净-1037156、HP0、正HP帧0**，不是把五份传输相加。B1没有Boss key6 MaxHP变化。五份准确C0000357的S63709/Dead1到齐于At737397197789，首份At737392515105；B1期间五成员无本人Dead1。

固定stdout累计区间为**[142541,1715893)**，stderr **[0,0)**，长度/SHA与team MapLog完全一致。其line9170于06:57:01.3431442记录准确B1 Boss incarnation `48ce8147-8c81-4a03-8c9e-e09de1cce623`、自然kill序列3、killer2966/incarnation `3131cd71-66ed-4cc1-b1cb-d37d557a8e19`。wire没有GUID，正式实例证明来自该日志，不从actor或sourcekey臆造。

整个固定双日志范围没有effect-clock-admission/ClockFault、observer failed或native identity collision，stderr空；B1 ScopedMapFaults空。此累计范围另有1条`biology recovery committed`与3条snapshot advance，**均属于后续B2的C0000358**：06:58:50.4793967，915065→1037156、+122091、UpdateActorsCore/Roam/returns1；不能计入B1或称吸收。本轮C0000357既无正HP，也没有对应恢复/校正/advance trace。43460 Required Siphon为空，B1不是45903吸收验收。

## 本人HP时点、输入与最终释放

| 本人 | B1五死亡包到齐时HP | 本轮即时HpAfter |
| --- | ---: | ---: |
| 2960 | 26177 | 27269 |
| 2967 | 46768 | 46768 |
| 2964 | 53273 | 53273 |
| 2966 | 33690 | 34782 |
| 2959 | 39144 | 39144 |

两个1092差额有真实后来本人正HP帧：镰刀At737401771179、魔枪At737402192828，均为原hex `S53742/key0 +1092`。这些帧发生在五死亡包到齐后、即时摘要取值前；是两个实际时间点，不能据差额宣称lazy HpAfter再现，也不能用摘要较高值充死亡时HP。恢复帧自身匿名，未将1092独占归给某技能或公式。

B1保存7个真实技能输入：51604两次，以及52601/52888/52501/51801/51601各一次。逐份本人流核S40994接受，7接纳/0拒绝/0取消，LocalFailures0。末5个并发输入均在Boss自然死亡后结束观察，保留`ObservationInterrupted=true`及约1.82–1.83秒实际窗口，不冒充完整4500ms观察或各自精确body；两次51604观察窗约3026ms完成，正HP窗口与匿名归源边界保留。初始公开GM heal只在B1前为镰刀19691→81634、魔枪51906→52942建立基线，其余已满，没有战斗内GM补血/改伤依据。

最后正常Close/WaitReleased释放的是整个B会话，不能将其`Failure`改为空：原字段保留B2成员死亡导致的战术失败。五角色仍均OwnerPresent=false/LeaseUntilUtcMs0，根的原正常流程完成同代Confirmed：圣剑2967 epoch14/v210，杖2964 epoch12/v181，枪2966 epoch23/v253，镰2960 epoch15/v118，双刀2959 epoch14/v85，真实角色/进度/库存保留。release JSON是终态快照，不冒充完整Archive回执正文。

本文结论仅为B1自然胜利和上述逐门证据。B2失败、实际重复稳定性、C10原故障、全职业/十宠三十招与精确倍率继续分列；未因B1或正常释放而宣布整批PASS。
