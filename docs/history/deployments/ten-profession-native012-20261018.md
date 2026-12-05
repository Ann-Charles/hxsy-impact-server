# 十职业公共来源与吸收第十二发布（2026-10-18）

C10两队43460各两轮取得自然死亡与真实角色释放，但B2在Boss死亡前出现owner2960的 `periodic-health-biology-effect-sources-unqualified`、faulted=True；原批次胜利、原BatchPassed与这个稳定性缺口分别保留，见[B队独审](../validation/boss-b43460-cut10-two-rounds-independent-audit-20261018.md)。C11仅完成[staging构建和必要失败定位](../validation/boss-native-siphon-gate-staging-20261018.md)，没有作为运行版本发布。本次正常从原C10更新到C12，不将C11重命名成已发布，也不因更新抹掉原故障。

## 实现与必要检查

本次包含[实际怪物命中与Siphon共同HP方向](../implementation/combat/monster-siphon-actual-hit-direction-cut11-20261018.md)、[准确提交与原生观察门](../implementation/combat/boss-siphon-native-observer-cut11-20261018.md)及[生物来源期限安装账资格](../implementation/combat/biology-source-expiry-ownership-cut12-20261018.md)。准确owner/incarnation、完整KnownEnchants/堆叠、ClockFault及当前核心门保持；到期实例只证明其真实安装行，不恢复过期属性或提前推进另一owner。普通生物正HP的公共提交诊断保留真实actor/incarnation、HP前后/Max、origin、elapsed、AI phase/return计数、StepId和version；既有发布器在实际发送正HP后另记correction或snapshot advance及准确观察者/基线，区分实际提交与显示校正。它们不执行或更改HP、不改变发送内容或协议，不能倒推旧C10正HP唯一来源；原说明见[staging诊断边界](../validation/boss-native-siphon-gate-staging-20261018.md)。

9个生产文件的reuse通过；一次必要 `services:build` 0警告/0错误、7.53秒，完整产物47项固定于 `work/tmp/ten-profession-native012-build-fixed.json`，源码九文件固定于 `work/tmp/ten-profession-native012-source-cut.json`。Core SHA256为 `F9018367B56E34992712989A6D0A4921ACA7F2CD2E151E9ED345FEAA712BBB06`。必要tests009编译0/0、6.07秒，冻结目录 `work/build/ten-profession-cut12-wire009`；Tests SHA256为 `52CD7B70B38200183972CBE6ECB6DECF848BE13AAF09E4ACD465F703D26B57EF`，Core与生产一致，完整清单 `work/tmp/ten-profession-cut12-wire009-checkpoint.json`。

仅定向运行两个必要复现，均exit0：

- `--biology-effect-source-ownership-repro`：当前finite2034投影的期限前/正好deadline/之后、ReadSnapshot不Sweep正式行、准确instance/incarnation/producer以及移除与diagnostic-only sink负例。原件 `work/tmp/biology-source-cut12-wire009-repro.log`，SHA256 `C62424303A08F42BC85841D0BF1964121EDCE9DF24A77CA99E6B830D06FE0A8D`。
- `--monster-siphon-actual-hit-repro`：ActualDamage100、budget5、victim900和source60→65；致死ActualDamage5/AfterHp0时无吸收恢复，普通ReturnCompletions1/满HP恢复另记；非memory、旧lease及重复dispatch边界保持。原件 `work/tmp/monster-siphon-cut12-wire009-repro.log`，SHA256 `BF3B15C98286B3DD33535F7537E2D4B42426984FC8A9DE1939E34FC64C306FD6`。C11 tests006/007原provider范围与致死分账失败保留，不用本次PASS覆盖。

两个用例是纯机制检查，没有账号或原生Boss战斗；构建、纯值和发布结果不能证明实际59119吸收或C10来源故障已复测通过。

## 正常更新与准确运行身份

总负责人执行 `work/tmp/ten-profession-native012-deploy.ps1` 正常退出0：检查固定构建→现有 `services:down` 原根排空→停止后RefreshBuildPins→完整构建与依赖复制→启动→认证健康/依赖/端口核对。旧C10五服务均 `stopped=true/forced=false`，原drain各UnresolvedOperations0；Archive最后正常退出。配置保留原keys和PG目标，完整复制不是全量测试；没有DDL、PG备份、账号/角色或业务数据清理，也没有owner强清或伪回执。

| 服务 | PID | 实例 | 主DLL SHA256 |
| --- | --- | --- | --- |
| Archive | 38228 | 23668126-6e01-4fae-a057-8571a2b866fa | 636f94c71a9b2b299f87883544a2784c17276bd05b8e6294bc4b9b180ed66a3a |
| Login | 15064 | 6ca0b483-863c-4292-b11a-9dd2b618d105 | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 19268 | 39735f52-f25a-4ef7-a67d-b862ca02068c | bff90d4ec9b20f56df01cf291d3d58c751add854afe1d1b177ba9a7e31695382 |
| Map | 9328 | 6aec8975-00bd-4481-bb71-549793c98bb9 | c65e4731018a01917dab4638cb3ff6b8dba8db216ef13ed2e2fe1403a3726e1f |
| Gateway | 25872 | ddb09f32-5b60-479d-bfb5-040699889531 | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`work/tmp/ten-profession-native012-deployed-{fleet,dependency-hashes,ports}.json`及verify原件确认5个实例running/Ready/authenticated、47项依赖全部Match、6545–6548由当前Gateway PID25872监听、各服务UnresolvedOperations0。快照Archive Pending1，其余0，不能写成全部Pending0。新Map准确原件路径为 `work/logs/20261017/services/map/6aec897500bd4481bb71549793c98bb9/{stdout,stderr}.log`；后续专项须绑定此实例和固定C12Core。

## 当前边界

C12发布与两项定向机制通过。Reflection原生专项、双队Boss复测、实际非致死Siphon的准确source/cast/slice/预算/正恢复、C10 owner故障同序列重放及零故障重复稳定性仍待总负责人实际批次另记。原C10 B1不同观察者正HP来源尚未被旧日志独占定因，新正HP诊断不能倒推旧结果。原账号、角色、装备、库存、源神及进度继续保留，不宣布全部职业、十宠三十招或整个目标完成。
