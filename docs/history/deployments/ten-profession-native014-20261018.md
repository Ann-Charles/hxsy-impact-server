# 入场HP一致投影第十四发布（2026-10-18）

C13 Reflection001在战斗前的入场检查停止：2962唯一初始S4038为HP66842/Max66331，SavedProfile同值，整批没有HP或伤害增量；没有生成Boss、拉怪或施放51404。原66842来自C12临时Max74908期间的合法最终HP，不能倒写为旧恢复超限。原帧、正常Confirmed与准确分账见[C13入场HP独审](../validation/shield-reflection-cut13-001-admission-health-audit-20261018.md)。本次修复入场投影并发布，C14真实重验另按原件验收。

## 唯一生产改动与必要检查

`LocalServer.PrepareMapSeedAsync`在永久属性资格完成后的最终捕获中保留原`durableProfile`，另以`min(CurrentHp,MaxHp)`生成一次入场profile，统一S4038、ready、actor projection和Map seed的初值。原位置`OpenRuntimeHealth`仍读取原durableProfile，保留原持久HP与有界内存HP的差异，供既有正常退休保存。Map asset projection本就不承载在线HP，Game owner永久属性与共同入场提案不被额外替换。0保持0、低HP保持原值；原dead-login复活资格和在线临时MaxHP生命周期不变。

唯一修改生产文件`src/server/Services/Impact.Game/Composition/LocalServer.MapBridge.cs` SHA256 `E85D528824BBAB5F1992245BCE476ACC24D2DF4CCF941CC799E7B8E200EEFC35`，修改文件reuse为1文件PASS。总负责人一次必要生产增量构建0警告/0错误、2.68秒；固定完整输出与11文件来源清单在`work/tmp/ten-profession-native014-{build-fixed,source-cut}.json`，原日志为`ten-profession-native014-{reuse,production-build}.log`。

新`Impact.Game.dll` SHA256 `96E8A748F6456E40C175D3FCA6ABAE06B3B263E324FE6C0E6C28630417A897A7`，发布后的真实Game依赖核对Match。`Impact.GameHost.dll`主宿主哈希仍为`DE5023E9A75AD65C753D0B163EF58D1EFF5E11C678F5353734D44E4E7D4D3C62`，不能仅凭宿主未变认为Game业务未更新。Core仍为C13的`4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`。

tests012仅同步必要引用，0警告/0错误、0.73秒，原日志`work/tmp/ten-profession-native014-harness012-build.log`。Tests SHA256仍为`155C4CF5F3B9EE50D7811DC94E4DEA84585A92E55F8BA17156941766F2222FCB`，Core同生产。C12来源期限/实际Siphon两项定向机制结果和C13纯一次HP展示单repro均因相关源码与机制未变直接复用，见[C12发布](ten-profession-native012-20261018.md)与[C13发布](ten-profession-native013-20261018.md)，没有重新运行或扩大测试范围。

## 正常发布和固定运行身份

总负责人执行`work/tmp/ten-profession-native014-deploy.ps1`，沿正常排空停止→停止后RefreshBuildPins→完整构建及依赖复制→启动→认证健康/端口核对。`ten-profession-native014-normal-down.log`保留C13五个原实例全部Drained、UnresolvedOperations0以及stopped=true/forced=false；没有异常终止或recover-crashed。原keys、PG目标、真实角色/源神、库存和进度保留。没有为该修复新增PG写入路径或执行手工数据修补、DDL、备份或全量测试。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 28044 | be283863-1f88-4778-ab04-371b1f5c565c |
| Login | 19240 | cc45bd93-0096-4a4d-adbe-1079a0ce067b |
| Game | 13652 | 8cf70531-6a43-43c9-a409-5ec554ad907c |
| Map | 38340 | 8259b98f-8acc-437e-981f-88e7dad3c7ef |
| Gateway | 33688 | da359058-48cb-47ca-8c12-586204c6fed0 |

`work/tmp/ten-profession-native014-deployed-{fleet,dependency-hashes,ports}.json`与`ten-profession-native014-deployed-verify.log`确认五服务running/Ready/authenticated，47项运行依赖全部Match，6545–6548由Gateway33688监听，各UnresolvedOperations0。Archive Pending1，其余0。Map双日志原路径为`work/logs/20261017/services/map/8259b98f8acc437e981f88e7dad3c7ef/{stdout,stderr}.log`。这些是发布时固定快照，不代替后续实际战斗窗口的双日志审计。

## 验收边界

C14源码、必要构建、单文件reuse和正常发布完成。Reflection cut14-001由总负责人独占执行，本文不预写通过；首S4038/Map初始HP同值、完整反射三段、准确反伤与BossHP、自然Remove及到期后对照、无scope故障与正常Confirmed仍按该轮原件另记。原C13入场失败、C12实际反伤335但整项碰撞失败、C10 B2来源故障均保留；实际Boss Siphon、同序列故障复测和零故障重复稳定性仍未由本次发布证明。
