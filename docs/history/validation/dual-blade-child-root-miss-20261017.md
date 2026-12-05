# 双刀51807原生取消与公共1999子Miss/致死根处理

2026-10-17，四职业集中协议测试的定向修复。本专项作者没有启停、部署五服务或运行新live；根负责人完成后续部署与定向原生补跑，本文经只读核对其完整回执更新。原已通过的51801–51806前缀保持原范围，不因本修复要求重打；纯场景与原生各自边界见末节。

## 原运行证据

完整矩阵控制台`work/tmp/four-profession-final-20261017-123735-dual-all.log`中，角色2913先通过51802真实生成51850，再通过权威HP屏障将12713降至1；随后51807有S40994接纳、S16863动作、S63186取消，无本体S8941、无自身回血。目标HP的-12304全部来自旧51354四条S45144，不计作本技能成功。原帧与准备记录实际位于默认`work/tmp/five-service-concentrated-tests-20261015/`的`lifecycle-2913-51807.json`、`hp-fence-2913-51807-main.json`、`dual-blade-wire.json`，不应误写成此前113758目录。

Map实例a658144737f14d76883c3c067c7ec3da的`stdout.log`第3454–3461行：20:39:59.867生成51850/51855/120509；20:40:04.879移除短51855；20:40:05.991明确记录cast22/51807、source0x00000B61、target0xC00001B6，`reason=spell-root-refused-before-roll`。51850剩余197tenths，主技能仍在有效期内。主窗口第8ms的28336是51855延迟刷新，不是缺失51850或主技能新控制根。

故障不再归为旧`triggered-spell-source-modifiers-unqualified`；现有真实owner、来源资格和准确目标已进入公共子图。此次事务回滚前的具体随机数未单独留存，不能声称还原了原运行的完整RNG轨迹。下面用真实资料、公共准入与可控RNG精确复现相同故障，并保留51855真实过期对照。

## 公共机制与修复

1999显式子攻击及centered子攻击先冻结自己的准确伤害结果。当子技Miss或本次子伤害将目标降至0，代码有意将该子技目标root的`BeforeRollEligible`设为false；它表示不应向未命中或已死目标执行root。原遍历却只允许概率拒绝与AfterRoll拒绝，将这个已知BeforeRoll拒绝当Gap，回滚整个父效果事务，导致主技能伤害/回血/来源消费也消失。

`CandidateCombatEffectRuntime.cs`仅在上述两个1999子攻击区域，且冻结的准确子攻击确为Miss或HpAfter=0时，将对应`spell-root-refused-before-roll`视为正常无root结果。未知效果、缺owner、缺资格、未解析命令或其它拒绝继续返回可定位失败；不泛化所有拒绝。没有按51807/51813或任何职业ID增加成功分支。

第二个公共缺口是正常子Miss的原生结果：原公共HP提交只入队非零HP变化，导致已冻结的零伤害Miss丢失。`CurrentEffectDamagePresentation`增加可选`ResolvedOutcome`，只由已冻结的`CandidateEffectResolvedHealthChange.CommittedAttack`传递真实Outcome；精确Miss即使HP不变也进入同一效果事件队列。`EffectDamagePackets`仅额外允许该明确Miss、零伤害/零治疗、前后HP相等、原flags0的组合；普通未知零值、Hit零值、矛盾HP变化或把raw flags直接写8仍拒绝。现有ZoneSceneRuntime按同一准确source/target/incarnation发布，不补扣HP、不重复算伤害或扣费。

## 当前Impact的原生零值转换

当前样本game.bin SHA256=`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资料索引SHA256=`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。

依据[当前S45144结果缓存研究](../implementation/combat/ordinary-attack-result-cache-b16-20261009.md)第91–108行的同样本ASM`0x1404D46B2..0x1404D46F8`、`0x1404D4E07..0x1404D4E18`：raw flags低位会被重建；rawValue为0且rawFlags.bit0未置时，缓存表现flags成为0x8。不能把S8941的8直接作为S45144原flags发送，也不能把raw0/flags0误读成缺失。

新增公共`MeleeAttributeResultPackets.IsSingleZeroMiss`，严格识别单项0且bit0未置。实际生产只为已裁定Miss发送准确Field40/HP属性的`[0]/rawFlags0`。Dual原生receipt保留原Flags/RawValues并增加`NativeMiss`；原始frames完整保留。Whip观察器由其当前负责人按同一公共转换修正，并保留RawFlags，不在本专项覆写其消费图。

## 最小复现与通过边界

新增独立`--dual-blade-butterfly-repro`入口，仍被双刀pure机制组复用。所有场景使用当前完整主武器/属性计划、真实50368主武被动、51802生成51850、2米47941几何、真实51855过期与HP1准备。

- 命中正例：51807自身准确伤害、51103准确回血、51813准确伤害、真实呼吸消费通过；回血事件和impact资源各一次。
- 准确child Miss：修复前复现同一`spell-root-refused-before-roll`及父技能无伤害；修复后父伤/回血/消费只提交一次，子51813保留一次准确source/target/Outcome=Miss/零HP事件，实际编码S45144 raw0/flags0并按当前转换得到Miss，不向目标施该root。
- 子技真正致死：目标HP设为已观测首个父切片伤害+1；断言父切片AfterHp>0，child.BeforeHp等于该值，child.AfterHp=0，子伤害/死亡提交，无死目标root。没有把父先致死当子技致死。
- 父技先致死：另设HP1，准确父切片死亡一次；不生成51813、目标root或回血，不消费未执行的呼吸效果图，没有技能fault。
- 未知合法效果ID900799：精确`missing-or-ambiguous-current-effect`拒绝，不产生WorldActions、不回血、不消费51850。marker-only/缺完整被动源的旧负例保留。
- codec检查：已冻结Miss可编码；raw0/flags1、非零值、空vector不能由单项零Miss规则通过；普通零HP、Hit零HP和误用rawFlags8拒绝。

纯场景修复前准确失败记录为`work/tmp/dual-child-miss-before2.log`。致死夹具初版在目标已退休后使用Single而失败，后改为准确parent/child HP事件及原事务root变化判定，没有据此修改生产。其余在途编译失败原日志均保留于同前缀work/tmp文件，不改写为通过。

最终隔离构建0警告0错误：`work/tmp/dual-child-miss-complete-build.log`；四场景与codec全部PASS：`work/tmp/dual-child-miss-complete.log`。实际入口：

```powershell
dotnet work/build/scythe-primary-repro/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll --dual-blade-butterfly-repro
```

5个修改生产文件的`server:reuse:check --files`通过，`work/tmp/dual-child-miss-reuse2.log`；第一次因进程TEMP仍指系统受限目录失败，原失败保留`dual-child-miss-reuse.log`，改用本进程work/tmp后通过。定向`git diff --check`通过。没有全量回归；源码/纯场景通过与下面实际部署后回执分别登记，图形客户端未由本专项验收。

## 部署后原生51807与双刀尾段结果

根负责人部署修复后，串行执行`HXSY_DUAL_BLADE_PROBE_SKILLS=51807,51808,51809,51810,51811`。准确控制台为`work/tmp/four-profession-final-20261017-125618-dual-tail.log`，driver为`work/tmp/four-profession-child-miss-dual-tail-driver.log`；`four-profession-final-20261017-125618-results.json`明确ExitCode=0。角色2919–2923均正常关闭、等待owner释放并清理，实际清理5账号/5角色，准确木桩逐只清理。

2919在map2的准确目标0xC00001B0：先真实51802生成51850，HP栅栏观察12713→1、revision1→2（105.0226ms）；51807接纳、无失败/无取消，9条准确本体S8941合计20050。本人S53742为+1490，S219恢复同为1490；准确source2919/target0xC00001B0/Field40=51813/key0的S45144为-13124，rawFlags0、NativeMiss=false。51850有原生28356移除及后续28336，真实气息消费闭合。整个目标HP窗口-45478由本体20050、子技13124及旧51354四次3076构成，不能全部记成本技能本体或子技伤害。

原始`hp-fence-2919-51807-main.json`、`lifecycle-2919-51807.json`与最新`dual-blade-wire.json`仍在默认`work/tmp/five-service-concentrated-tests-20261015/`。该wire聚合文件随批次更新；2913原失败仍以123735控制台及其独立lifecycle/HP fence保留，不能用新聚合结果覆盖历史结论。

同批51808准确自身根51853、51809自身根51809/51262通过。2922通过原生branch0选择与正值63登记51810，先用51801取得120521；51810本体62655、51814准确子HP37155合计目标HP99810，并发布120523。2923通过branch1选择与正值60登记51811，本体18798等于目标HP减少。两项均在选择前、切至另一实际分支后明确拒绝，无动作/伤害/HP变化；12字节S41655和完整原生登记证据保留。

与123735批次角色2907–2912的51801–51806已通过有效前缀组合，当前51801–51811十一项均有合法正例，专精另有未授予及来源撤销负例。123735整run仍因2913失败而失败，不能改称单次十一项整run exit0；后续五项补跑才是完整exit0批次。

本次原生51813取得的是正命中，未强制出现child Miss或致死；它证明部署后本体、恢复、准确子HP和消费闭环。真实child Miss、子技致死、父技先致死及零值原生编码的定向证明仍来自上述纯场景/codec控制，不升级为原生随机分支或图形客户端已验收。
