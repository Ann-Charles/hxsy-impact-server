# 双刀原生协议准入探测：47941木桩

2026-10-17，按用户“能用协议直接发起技能测试，看看哪个技能会被挡住”及指定怪物47941执行。本次仅诊断现有五服务；没有停止、复制构建、更新或重启服务，没有调用IDA、研究V15或修改规范静态库。测试角色的开发PG准备与清理由既有fixture完成。

结论：51810/51811明确被学习资格门拒绝；51801/51802已有伤害回执，51804/51808/51809接纳并发布效果；另四项因首轮出生竞争、复测场景故障而未得到有效执行结论。**这不是双刀全技能通过。复测真实暴露S002死亡Buff清理异常，Map降级且新角色入场失败；不能将它归为四个技能本身的拒绝。**

## 范围与环境身份

- 原生HTTP注册、RSA/RC4登录、World/Zone初始化、C59811目标技能/C41097自身技能；不使用兼容薄宿主或伪技能接口。
- 每个技能独立新建class1主武双刀、60级角色，当前资料驱动的低级双刀装备，GM无敌；51808另备当前C表要求的11109耗材。未主动选择/授予kind18专精分支，没有绕过学习门、CD或施法条件。
- GM生成47941，记录准确场景Actor ID。首轮只等GM辅助回复，复测改为同时等待同一Actor的原生出生包，然后发技能。单次观察窗4秒，不构成所有延迟效果/完整生命周期覆盖。
- 所选PG开发库及原运行实例复用；同场景另有其他测试者及效果，按准确角色/目标关联证据，不推导纯净数值、背击公式或无干扰性能。
- 静态库`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；PE SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；索引SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C资料不升级为准确S定义。
- Game构建`120e6aa5c64ddbef633275863522cbb7a382c1a52048bd9940ad0ad98d5b1e7a`，Map构建`6f1ca40e1c6a52e987bcbb0aca5f266ef2866c5220f223a38354462b81eb6f0a`。前/中/后管理快照的五服务实例、PID及构建身份相同；起始Ready，结束Map及Gateway为Degraded。Gateway保留原未解决路由隔离，不能把依赖场景故障当作全服务进程退出。测试项目编译输出未部署。

## 逐项结果

| 技能 | 有效观察 | 结论/边界 |
| --- | --- | --- |
| 51801 斩切 | 角色2815；目标0xC00001B0；S40994成功、S16863动作、4个S8941 | 当前场景已执行伤害，不代表整条附加链和实机飘字验收 |
| 51802 十字斩 | 首轮目标未可见；复测角色2831/目标0xC00001CC，成功开始及动作、5个S8941 | 主伤害已执行；同角色51850/120509效果发布可见，另有下述附加子链诊断 |
| 51803 散华雪 | 首轮角色2817/目标0xC00001B2：`target-not-live-visible-biology` | 出生竞争；复测角色2832未完成入场，尚无技能有效复测，不能声称二层封技已验证 |
| 51804 紫电疾走 | 角色2818；S40994成功、S16863；Map发布51127/51804/120512 | 自身效果接纳，无伤害包不归类拒绝；效果完整属性、到期及UI未验 |
| 51805 旋舞闪 | 首轮角色2820/目标0xC00001B5：`target-not-live-visible-biology` | 出生竞争，场景故障后未复测 |
| 51806 瞬影杀 | 首轮角色2821/目标0xC00001B7：`target-not-live-visible-biology` | 出生竞争，场景故障后未复测；位移/产气/背击未由本次确认 |
| 51807 蝶舞刃 | 首轮角色2822/目标0xC00001BA：`target-not-live-visible-biology` | 出生竞争，场景故障后未复测；回血未由本次确认 |
| 51808 迅影印记 | 角色2823；成功开始及动作，Map发布51853 | 已观察强化效果实例；未独立断言11109数量、防重、中心来源撤销或队伍互斥 |
| 51809 疾速空翻 | 角色2824；成功开始及动作，Map发布51809，后移除并发布51262 | 接纳且有后续效果；物理落点、原生动作和UI未验 |
| 51810 血影绝杀 | 角色2825/目标0xC00001C2；S40994失败；Map原因`skill-learning-NotRegistered` | 当前普通角色未注册/授予该kind18技能，被学习门拦下；不证明授予后仍失败 |
| 51811 幻影毒袭 | 角色2826/目标0xC00001C4；S40994失败；同一学习门原因 | 同上；未以60级代替专精资格 |

十字斩复测还记录：`skill=51802, source=0x00000B0F, reason=slot2: child51185: slot3: unqualified-passive-macro-selector`。主技能命中与可见产气效果不能抹掉该附加子链缺口；准确选择器/当前来源仍待单独核对。本轮没有为它添加成功例外。

## 中断：死亡清理使场景线程停止

复测十字斩后，执行器曾对本次准确目标0xC00001CC发送`gm killtarget`并收到回复。随后原Map日志出现：

```text
Map scene worker stopped: MapKey = S002, InstanceId = 0, Epoch = 1
System.ArgumentException: A past-due finite addition needs its separately mapped native duration branch.
CombatEffectBuffNotifications.Prepare (line 75)
SharedSceneInstance.PrepareCombatBuffPublication (line 36)
SharedSceneInstance.ClearDeadCombatBuffAttributes (line 408)
SharedSceneInstance.UpdateActorsCore (line 826)
MapRuntime.Dispatch (line 411)
```

后续角色2832在等待Zone的S12767入场确认时收到EOF，尚未发送散华雪。管理健康为`Degraded`，原因为相关场景/参与者保留恢复，其他合格场景仍可独立准入。五服务没有被本轮重启，端口/进程存活不代表S002继续推进。

源码定位显示：死亡清理调用`PrepareRemoval`时未显式传入当前`elapsed`，运行时默认使用`lastObservedTime`；本帧先清死亡Buff、后推进效果运行时。移除产生的子效果如果使用旧时刻，会在按当前场景时间准备通知时落入“过去的有限新增”拒绝。这是**待最小复现的时间基准候选**，现有日志没有记录抛错的具体效果ID/实例，尚不能裁定唯一根因，也不能断言是双刀独占、某个倍率或其他测试者导致。未修改生产源码、放宽通知守卫或继续往故障场景发技能。

该异常使原定五项复测只完成51802；没有将执行器首轮PASS或最后一次编译成功改写为复测通过。首轮与复测失败文件均保留。

## 执行器、清理与证据

测试入口`tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.DualBlade.cs`复用现有Role/Native/fixture。最终只由显式参数`--live-dual-blade-dummy`进入，不加入默认测试矩阵；`HXSY_DUAL_BLADE_PROBE_SKILLS`可限定逗号分隔技能号。`HXSY_FIVE_SERVICE_LIVE_EVIDENCE_DIRECTORY`指定证据目录。显式入口使用既有live方法异常返回，原始首轮/复测的group报告属于当时运行，未重写。

观察到死亡清理故障后，已删除执行器默认`killtarget`及旧目标批量清理逻辑，最终源码保留准确木桩ID供后续恢复处理。最终测试项目必要编译0警告/0错误；最后的执行器调整未再次运行live，生产源码未改。没有跑全量测试、回归、压力或其他模块功能组。

- 首轮`rg02cb498dc703`的11个账号/11角色，复测`rg87b1e94310e7`的2账号/2角色均已在关闭连接、等待真实归属释放后清理，未强清owner token。
- 共记录12个测试木桩Actor。首轮11个没有获得本轮清理回执；复测目标虽有killtarget回复，也不能以回复代替异常后的物理退休完成。没有清除全场或触碰其他测试者目标。剩余目标的恢复清理待场景故障处理后按准确记录执行。
- 原始安全收包、stdout、执行器结果、构建日志及五服务快照位于`work/exports/dual-blade-wire-20261017/`；有效重测收包为`recheck/dual-blade-wire.json`，首轮为`dual-blade-wire.json`。汇总`outcomes.json`、定向Map日志`map-scoped-evidence.log`及未确认清理目标`recorded-targets.json`均由原始证据生成。
- Map原日志：`work/logs/20261017/services/map/d9b206c4cd204c098358d6e6bc13aa9a/stdout.log`。Game原日志：`work/logs/20261017/services/game/56aae898454a40ee868b67ca9e29ab40/stdout.log`。未公开账号口令、连接字符串或认证数据。

待后续集中/故障专项验证：公共死亡清理时间基准最小复现与修复；恢复后的四个目标技能；两种专精的真实授予后正例；十字斩附加子链；散华雪二层、瞬影杀位移/产气、背击结算、主武中心来源、资源扣除和完整生命周期。原生飘字/动作/UI仍须当前客户端实机，不因本次收包升级。

在用正文改前版本保留于`docs/history/snapshots/20261017/dual-blade-wire/`。
