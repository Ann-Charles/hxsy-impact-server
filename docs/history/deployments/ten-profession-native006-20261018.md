# 十职业公共修复第六次发布 2026-10-18

CUT5真实图腾的睡眠显示碰撞已保留原件、角色准确Confirmed后停止依赖实时批次。本次沿原授权完成修复及必要检查，再正常更新；没有强杀、owner清理、回执伪造、DDL、夹具或全量测试。

生产增量一次`work/tmp/ten-profession-native006-production-build.log`为0警告0错误，6.11秒。26相关源码身份固定在`...-source-cut.json`，完整47构建输出固定在`...-build-fixed.json`。部署脚本核固定输出，再正常排空原五根、停止后刷新pins、完整复制及启动；原`normal-down/configure/copy/start`原件保留，五原根均forced=false、Archive最后。

| 服务 | PID | 实例 | 主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 12064 | 9438e3f2-a6d4-4f76-b052-76c83ac113ea | ca2c8f6283966b68755d30bad95f03c6db617434c9b360f336e86436ff1a37e4 |
| Login | 31968 | fefa6097-943e-4f98-9948-d973ab83fc17 | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 42860 | ed43b8a8-2246-4264-bcad-64ae0604eea9 | 86f718c80f8fa28a8e989250f986774d7218df015af9b1e3990ddae52d53103d |
| Map | 18808 | fd2974c3-014d-49a1-85e5-d49174c96d52 | 5642c958a991acac7e9ee2afb62dbfb32134ddf3d802f6abf8af68eb252b2725 |
| Gateway | 33668 | 2f3bc002-c7ba-462f-8ae3-0299e096ec43 | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`work/tmp/ten-profession-native006-deployed-{fleet,dependency-hashes,ports}.json`与verify原件确认五服务认证Ready、47项构建/运行依赖一致、Gateway6545–6548为准确PID监听、UnresolvedOperations均0。Archive该快照Pending=1，其余0；不将瞬时Pending归零。

运行包含[环绕/固定发射体及睡眠交接](../implementation/combat/book-orbit-fixed-emitter-and-sleep-handoff-cut6-20261018.md)、[owned效果准确来源发布](../implementation/combat/owned-effect-source-publication-20261018.md)。普通Buff不会替换基础OffensiveCache，因此不会因正常命中增益截断环绕；真正基础装备/来源缓存变更仍退出其旧提案。源/目标incarnation、真实owner lease、单次HP与未知提交结果保留。

测试项目只引用本次固定生产输出作必要增量，`...-harness-build.log`0/0、5.37秒；完整测试输出另存`work/build/ten-profession-cut6-wire/`，Core与当前Map一致。新增真实7014专项只注册入口，未运行全套测试。先执行52007真实故障重放，随后其它专项及Boss；编译、静态闭包和发布均不代替玩法验收。
