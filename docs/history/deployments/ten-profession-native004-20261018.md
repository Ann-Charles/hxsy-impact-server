# 十职业公共修复第四次发布 2026-10-18

本次按本目标既有常规更新及用户“后续全部授权”执行。先结束法书36轮和剑盾三套真实Road批次，核各角色准确Confirmed释放；随后必要增量生产构建一次，正常原根排空、完整复制、刷新pins与启动。没有异常终止、恢复、DDL、夹具或全量测试。

`work/tmp/ten-profession-native004-production-build.log`为0警告0错误，5.82秒。`normal-down/configure/copy/start`原件保留，按停服后`-RefreshBuildPins`固定本次构建，五服务均正常停止、forced=false，Archive最后；没有因部署重跑已有效的玩法验证。

| 服务 | PID | 实例 | 主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 9828 | b33ce41e-50bf-4d53-97c8-cd6638c2eac0 | 058b7d14f2299b307bf4d20af3f1e8e5bce9f6d4d430da397188ef2fbb0f3a63 |
| Login | 43480 | d621e131-d420-4b7f-ae74-ad7ca8c8fec1 | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 33432 | 2971e261-fa33-48ea-9843-0768b6bb68c6 | 70a226509243e94902ffa24ff21d9aa7ee4c5900c05f389d526f3b87d1fc8653 |
| Map | 24800 | acbcdb4c-555a-42ff-8452-c12aab7acb78 | 81eacb85b9a33cbcfe5485f47b122a95f30f447a3d4c13d63ad9e5b9efd762f7 |
| Gateway | 29812 | 3b7c8fd5-9c9d-47be-b56f-a36f35320f76 | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`work/tmp/ten-profession-native004-deployed-{fleet,dependency-hashes,ports}.json`及verify日志确认认证Ready、47项完整依赖与实际构建一致、Gateway6545–6548准确监听、UnresolvedOperations=0。该快照Archive Pending=1，其余0；不把瞬时Pending说成0。角色保存成功使用各自同代Confirmed证据。

本次实际包含[2075双HP共同完成](../implementation/combat/damage-transfer2075-common-health-20261018.md)、[法书触发关联图与Siphon留根资格](../implementation/combat/book-emitter-linked-and-siphon-source-fix004-20261018.md)、[击杀事件12与2107上限候选](../implementation/combat/lance-kill-event-cap-candidates-20261018.md)。2107采用当前Parameter439既有公共rate-limit基准上的独立百分点加值；有限期完整属性事件对原0x10000作显式本地生命周期映射，原字段未升级confirmed，不冒充官服算法。

测试源码用已固定本次生产引用作一次`BuildProjectReferences=false`增量编译0/0，完整输出复制到独立`work/build/ten-profession-cut4-wire/`，hash清单`ten-profession-native004-harness-hashes.json`。此举不编译或吸入下一cut在途7014，未执行测试套件。

发布后`book-emitter-cut4-001`已真实接纳52007、正常Confirmed和fleet核对；仍只有本人本体123722。每秒51216进一步遇`effect51203: effect-event-header-flags-unqualified/raw0x260/unsupported0x40`，没有图腾独立伤害。保留新拒绝，不把外层准入、出生、编译或本体伤害当图腾周期通过。线性阻挡7014与此新事件头正在下一cut处理；其余真实道路及公共双HP/Boss另行验证。
