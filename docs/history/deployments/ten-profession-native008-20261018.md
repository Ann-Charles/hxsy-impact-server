# 十职业公共修复第八次发布 2026-10-18

本次合并三项公共修复：无自有状态的有限End事件投影不再占用载体已有的原生Buff槽，但保留准确实例、时钟和End子效果；友方玩家按当前Map玩家业务interest、准确lease、同队及技能范围资格，复用本人Preparing/Started出口，不伪造玩家外观；通用注册不急切索取仅weapon加成需要的group。11生产文件身份固定在`work/tmp/ten-profession-native008-source-cut.json`，完整47项构建固定在`...-build-fixed.json`。

先保留CUT7已提交但未能发布的原共同根，经真实原生输出退休、原根续完、Archive Confirmed和owner自然释放后才更新。此恢复没有停止或替换旧实例、丢弃内存共同根、清owner或伪造回执，详见[独立审计](../validation/shield-common-release-whisper-cut7-001-audit-20261018.md)。恢复后五实例Ready、未决0；本次随后按正常排空、停服后刷新pins、完整复制依赖、启动和核对执行，原五根均forced=false、Archive最后。无DDL或全量测试。

一次生产增量`...-production-build.log`0警告0错误、6.23秒；必要测试入口增量`...-harness-build.log`0/0、5.05秒。完整输出另存`work/build/ten-profession-cut8-wire/`；其Core与运行Map一致，SHA-256为`f8a561ebe2103073e9da1c5e90bfb9139c3671c43d969362121448fea02fc68e`。LanceKill两阶段诊断门最终声明在首版PDB后微调，另作必要test-only增量并保留`...-harness002-build.log`、`...cut8-wire002/`，不覆盖旧批。

| 服务 | PID | 实例 | 主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 18368 | b7b6523f-b8fc-4c87-8b92-9abcad8f66f1 | 724a6242b967c645428fa317e6d343fd9a50c1e8dc31fd29b352d430295750d3 |
| Login | 19232 | 6b3ac37e-92e9-48ad-a972-eb7225a09c80 | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 4556 | bd4093ee-ab65-42a4-b305-0a4a24dd66a3 | c822beba8f9688a69b36b0aa943077b6e52811e20d46ec224e14ed8d9159441b |
| Map | 31352 | bfec34d2-2ff3-4040-866c-1ef2fd836cce | 86d0d0247d34ecfdd925fff7aee6ef4df9e8d2d0c6f3e6c30bea12868afd7c26 |
| Gateway | 33380 | 46d75154-d60a-44c6-bc60-43c24dba0a61 | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`work/tmp/ten-profession-native008-deployed-{fleet,dependency-hashes,ports}.json`及verify原件确认五服务认证Ready、47依赖与构建一致、Gateway6545–6548准确PID监听、UnresolvedOperations=0。部署快照Archive Pending=1、其它0，未将瞬时Pending写成全0。

首先重放真实剑盾Road4：原生reset/18节点learn取得准确S52112、三次指定输入均接受、0取消；51401/51407有结果和HP，51408仅有Buff、窗口HP=0，不能由接受宣称其恢复效果通过。epoch14/version216实际Confirmed，owner=false、lease=0，18节点持久Matched，后置fleet仍健康。角色、库存、金币/道路进度保留；下一步验证返印、友方治疗和盾墙。三项源码修复、纯值复现及正常发布均不代替上述待验玩法，也不构成五人Boss或稳定性验收。
