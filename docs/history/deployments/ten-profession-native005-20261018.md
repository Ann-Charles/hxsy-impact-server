# 十职业公共修复第五次发布 2026-10-18

本次沿目标和用户“后续全部授权”执行。2075两次真实诊断均已正常释放并核对原五实例后，生产仅必要增量构建一次：`work/tmp/ten-profession-native005-production-build.log`，0警告0错误，6.30秒。没有全量测试、DDL、夹具或异常终止。

本次完整47输出在停服前固定SHA，见`work/tmp/ten-profession-native005-build-fixed.json`；相关42份源码身份见`...-source-cut.json`。之后新shape11/固定发射体源码属于未来CUT6，使用独立构建，不混入本次发布或实际结论。

`ten-profession-native005-deploy.ps1`先核固定输出未改变，再正常原根排空、刷新停止中五宿主pins、完整复制、启动及核对。原件`...-normal-down/configure/copy/start/deployed-verify.log`保留；五原根forced=false、Archive最后正常停止。

| 服务 | PID | 实例 | 主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 2932 | 661161d5-0464-4762-a5ec-7fb0eb6cbe54 | 67370a6cc5b1e7160639b3f948c103a0c6b6216b83c3214d1e12b49a3e92cf49 |
| Login | 30416 | 774c8c11-089a-433a-a2f9-612800812ec9 | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 38700 | 4bbdbb0b-da23-49c1-a23e-8b4932014a09 | 28b00c67ebac3b9695b57e09628de750b863b12a3dc6c1c9c2327169e6a3090e |
| Map | 27836 | 54026763-cd12-4263-b3ef-502ce364607e | ef4c5b632966a0f69dfcfaccd18c5bc676a06b515eaa34247dcc0821abbcb364 |
| Gateway | 37172 | e0360289-0426-4e3c-b86d-5695e511bd1a | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`...-deployed-{fleet,dependency-hashes,ports}.json`证明五服务认证Ready、47项构建/运行完整依赖一致、Gateway6545–6548为准确PID监听、UnresolvedOperations均0。Archive该快照Pending=1，其余0；不把Pending概括成0。

本次发布包含[7014公共线性阻挡](../implementation/combat/shield-linear-block-current-candidate-20261018.md)、法书睡眠事件0x40的完整source-instance替换及WholeGraph后代资格、[被动presence统一聚合](../implementation/combat/passive-presence-aggregation-20261018.md)，以及通用击杀/nonattack的提交后诊断。后者保留真实死亡/击杀者/正式source、原一次概率抽签和共同提交提案/变化，不额外抽签、不让queued冒充committed。四文件reuse通过，原件`work/tmp/ten-profession-cut5-nonattack-reuse.log`；其它源码检查沿对应模块checkpoint复用。

这些是运行发布事实。51406真实阻挡、52007图腾独立伤害和睡眠结束免疫、event12真实击杀、presence原失败道路均待本次实际补测；2075前两轮部分有效/测试门失败保留，不以部署回填为完整通过。两支五人队Boss和稳定性仍未完成。
