# A队43460 CUT14连续两场独立原帧审计

仅审`work/logs/20261018/boss-ab43460-cut14-001/`已终态的A队原件。两轮分别76.4428526秒、83.0932018秒，自然Boss HP0、五观察者死亡包、五成员及同五只原宠贡献、各轮100%/95%新阶段机制与同cast双本人受击均有本轮原帧；没有借C10或另一轮填门。编写时B仍顺序执行，本文不宣布整批、两队或零故障稳定性完成。

只读解析脚本为`work/tmp/audit-boss-a43460-cut14-two-rounds-20261018.py`，逐项原hex结果`work/tmp/boss-a43460-cut14-two-rounds-independent-audit-20261018.json` SHA256 **B05CCA19CEA1536BD410A409CCDD8AA007FB36E08833C40CF72875F60DFCF9A8**，精简结果为同前缀`independent-summary-20261018.json`。共独解17630条保存帧，下列8份原件在审计前后长度/SHA相同。未读取滚动B文件、连接账号、调用运行API、构建、启停服务或写PG。

| 原件 | 字节数 | SHA256 |
| --- | ---: | --- |
| team-A.json | 5869281 | 2243F7FC809EB8808181B8C8D0D417D97A671BDCCD3A4EC49054B3D46AED912E |
| release-team-A.json | 964 | FD69070F3A51BB7F968C49E40508F3E3A4AA4A985146A974D6B9D2BDCBF5BB29 |
| run.json | 663 | 793E8E37ADE7D386DA731D5E6F7C29B1D75C2AD40AA2B6CA13889F18D01BED44 |
| sources.json | 5478 | 9BCDCB66FEF98C6F8253E3FE9CF1A45E5D6FC11F740B59118A0074EE61F6FF2B |
| rotation-A-1-43460.json | 162472 | 2D7F1C0802FBE13EC7F5514985B09417708DB87794754BA5216AA08E500946C9 |
| rotation-A-2-43460.json | 162472 | 2D7F1C0802FBE13EC7F5514985B09417708DB87794754BA5216AA08E500946C9 |
| map-append-team-A.raw.log | 1440055 | 856F6E4C09A7967DBE9A9D7886E3662DC526F376B9B52620DF383016A8E4AEE0 |
| map-append-team-A.raw.log.stderr | 0 | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |

## 运行来源、原宠与独立贡献

`run.json`固定Map38340/8259b98f-8acc-437e-981f-88e7dad3c7ef，Core `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`、Harness `155C4CF5F3B9EE50D7811DC94E4DEA84585A92E55F8BA17156941766F2222FCB`，同[C14发布](../deployments/ten-profession-native014-20261018.md)。`sources.json`当前Game样本`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、资源索引`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。Boss43460当前模板level65/AI3257/HP1037156；实际S36124 WireLevel1另记，不冒充模板等级。

两场Boss为**C0000350/3221226320**、**C0000351/3221226321**，各自出生HP=Max1037156。每只下列原宠在本人流仅有一次准确63500出生，owner/master、80级、picture与持久slot0绑定及出生HP相符；两轮期间没有该原宠Remove或替换。Star/Partner ID来自准确持久槽，wire只证明owner/model/level/HP，不证明星级或图形渲染。

| 主人/原宠 | pet actor | picture | 出生HP=Max | 原owner epoch |
| --- | --- | ---: | ---: | ---: |
| 2962/6 | C000034B | 951011 | 125385 | 30 |
| 2965/106 | C000034C | 661011 | 131654 | 21 |
| 2963/7 | C000034D | 979011 | 106577 | 30 |
| 2961/5 | C000034E | 790011 | 106577 | 19 |
| 2958/2 | C000034F | 610011 | 131654 | 22 |

本人贡献取准确本人source→本轮Boss的S219普通cut（animation65535），逐条与该本人所见Boss负HP配对。以下为串行贡献段合计，**不是整场伤害或后续职业技能body**。

| 本人 | 第一轮普通贡献/HP损失 | 第二轮普通贡献/HP损失 |
| --- | ---: | ---: |
| 2962 剑盾 | 75702 | 62272 |
| 2965 法书 | 39888 | 39888 |
| 2963 小竖琴 | 58711 | 55967 |
| 2961 双手斧 | 60326 | 60326 |
| 2958 御神鞭 | 22056 | 22056 |

逐宠取主人流的准确pet source、当前Boss target、真实S47988和正S8941，再配本人Boss HP。下表每格列一份足以建立贡献的实际切片；多段技能不因此全部验收，也不把相同全窗口Boss损失归给每个并发输入。

| 原宠/主人 | 第一轮cast/skill/实际正伤=HP损失 | 第二轮cast/skill/实际正伤=HP损失 |
| --- | --- | --- |
| 6/2962 | 16 / 54432 / 23976 | 49 / 54433 / 29637 |
| 106/2965 | 19 / 54019 / 28030 | 52 / 54019 / 25544 |
| 7/2963 | 22 / 41253 / 24551 | 55 / 41253 / 28665 |
| 5/2961 | 25 / 54010 / 34990 | 59 / 54010 / 28256 |
| 2/2958 | 30 / 54001 / 24890 | 62 / 54003 / 23570 |

本轮准确原宠→对应Boss的本人流没有Flags8/Value0的Miss结果；不由此推定命中率或修改随机。两轮`FullEidolonSkillAcceptance=false`、`FullProfessionAcceptance=false`保留，辅助技能、各三招全部效果与精确倍率不被贡献门替代。

## 每轮新阶段起手与同cast双本人受击

100%阶段独有56174，95%阶段独有56175，两阶段共享timed56176；StageEffectId均0。每轮100%阶段都真实见56174及56176，95%阶段必须晚于该轮真实负HP和低于阈值快照，再看到新的S50740准备→56176动作以及56175，不能借阈值、发送时间或旧同ID起手填门。

| 轮次 | 真实跨95%前→后HP | 保守阶段1下界 | 阶段0 timed准备→动作 | 阶段1新准备→动作 |
| --- | --- | ---: | --- | --- |
| 1 | 987095→961454 | At735187351120 | 735127090478→735147175596，cast10，2008.5118ms | 735212465991→735232536477，cast12，2007.0486ms |
| 2 | 1011515→974884 | At736086798002 | 735916020787→735936103600，cast42，2008.2813ms | 736096789286→736116944388，cast46，2015.5102ms |

第二轮阶段0的56176/cast42最初只一人受击，未硬充双目标。随后同阶段cast45同时取得斧/盾准确结果与本人负HP；95%后cast46虽是新的阶段timed，只有一名本人受击，也没有借用旧cast的第二名。下列每行各来自同一实际cast，两个受害者各用自己的原帧；还有第一轮cast12、24与第二轮cast54的额外双受害者证据在JSON。

| 实际范围动作 | 受害者1结果/本人HP | 受害者2结果/本人HP |
| --- | --- | --- |
| 第一轮56176/cast10 | 斧2961：7917 / -7917 | 盾2962：7785 / -7785 |
| 第二轮56176/cast45 | 斧2961：8543 / -8543 | 盾2962：6909 / -6909 |
| 第二轮56176/cast54 | 盾2962：5923 / -5923 | 琴2963：11543 / -11543 |

S8941没有castId，关联仍是准确Boss/source/skill、实际动作及当前资料hit700ms的有限时间窗政策，并受相邻同技动作边界约束；未声称协议具备不存在的cast字段。这里选出的本人负HP恰与显示结果等额，不将其它合并HP窗口普遍宣称等额或独占来源。

## Boss完整HP、Max变化和正HP检查

五名观察者分别独立重建本轮Boss的S53742/key0与S45144/key0账，两轮各自都为**1037156→0、净-1037156且正HP帧0**；不是把五个观察者合计成五次伤害。各有五份准确本轮Boss的S63709/Dead1。固定stdout正式kill trace分别给Boss incarnation `fdd0342b-19ca-4839-aaad-e94892874693`（killer2963）和`51b99bb6-aad1-4905-845b-0283b83a5d13`（killer2962）；native wire本身无GUID，不把sourcekey或actor数值冒充incarnation。

两轮每名观察者均有Boss **key6 -103716、+103716**一对，表示Max1037156→933440→1037156，净0；不是当前HP恢复，未重复计入伤害或治疗。队长第一轮这两帧At735780300044/735795354011，第二轮At736619447923/736639607292。当前HP仍独立全程负向，不从恢复Max推定补血，也没有把所有当前HP损失都分配为某招body或Max夹限。

固定Map stdout区间 **[142541,1582596)** 与同目录stderr **[0,0)**均与team内captured byte数及SHA一致。stdout首末实际时间06:52:36.1440114→06:55:52.6380477；捕获`biology recovery committed`、`biology hp publication correction`、`biology hp snapshot advance`和`siphon recovery committed`各0行。既然本轮Boss根本没有正HP，就不存在可逐条配对的恢复/归巢/显示校正；不把无正例称为这些诊断分支均实测通过。43460图的Required Siphon为空，不能替代45903吸收实测。

捕获内没有effect-clock-admission/ClockFault、observer failed、native identity collision或实际deferred/rejected诊断，stderr空，team/各encounter ScopedMapFaults均空。这只闭合本A固定窗口，不覆盖仍运行的B或C10 B2原故障时序，也不用发布时Ready替代窗口故障审计。

## 本人HP、真实恢复、失败与观察中止

五人整个保存窗口无本人Dead1。每轮结束即时`HpAfter.ToArray`的五值均与从本批真实初始基线累计的本人HP原帧相符；盾第一轮62942、第二轮61305，已不是旧C10首轮摘要读到次轮值的问题。

| 本人 | 第一轮末HP | 第二轮末HP |
| --- | ---: | ---: |
| 2962 | 62942 | 61305 |
| 2965 | 46115 | 46115 |
| 2963 | 51690 | 51690 |
| 2961 | 47267 | 47267 |
| 2958 | 46868 | 46868 |

两场间恢复helper仅0.2826ms，Before=After，全部已≥90%，**没有新增治疗输入**。战斗暂停段实际23次51703有真实接纳/动作及本人正HP窗口，但S219/S53742匿名恢复不因该窗口独占归于51703或宣称精确公式。最初唯一GM heal是盾入场55633→66331，发生在所有encounter之前；其余四人已满、没有该命令。两场间及战斗内不以GM补HP，依据保存输入和固定执行路径，原生帧不是全部管理命令的独立抓包。

共保存33次技能输入，逐份在本人原帧核到同skill S40994接受、无对应请求S1978、无非正常S63186取消：**33接纳、0拒绝、0取消**，包括51703×23与51401/51501/51701/52001/52551各2。最后每轮并发轮转各5份共10份`ObservationInterrupted=true`，都有动作；它们在自然Boss死亡后由battleStop结束观察，实际保存约2.6465秒/2.9508秒，小于原计划4500ms。原件及部分窗口保留，不冒充33份均完成完整计划观察窗，也不把该本地中止当服务器施法取消。相同全窗口-644036/-660975绝不分别归给五个输入各自body。

另保留**86条LocalFailures**，全部来自第二轮暂停治疗选择的同一前置门：`The sourced full recovery observation does not fit the remaining same-encounter budget; no shortened/unknown input is sent.` 对应代码在发送前拒绝新输入，没有86条新RequestSent，也不是86次职业/生产拒绝。因此不能将本轮写成“无任何失败”，亦不能从这些本地门推定职业治疗故障。

## 正常释放与本阶段边界

五角色正常Close/WaitReleased后，本次release Failure=null、Retained=true，全部OwnerPresent=false、LeaseUntilUtcMs=0：盾2962 epoch30/v294，书2965 epoch21/v223，琴2963 epoch30/v242，斧2961 epoch19/v91，鞭2958 epoch22/v125。根的正常释放流程核对同代Confirmed；本release JSON为终态快照，不冒充完整Archive回执正文。账号、角色与业务数据保留。

A两轮可分别确认上述自然胜利、机制、五人五原宠贡献、实际HP与准确终态，并在固定双日志窗口没有scope故障。B尚未终态时没有另发fleet状态查询，也没有更新整批稳定性PASS。C10 B2原故障、全部职业/十宠三十招、图形表现、精确倍率以及45903实际吸收继续保留独立验收边界。
