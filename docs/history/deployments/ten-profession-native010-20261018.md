# 十职业公共接近修复第十次发布 2026-10-18

A43680第九发布实际批次完成两阶段、双受害者及五成员／四源神贡献，最后一只保留源神在攻击距离边界停住、20秒无结果。公共移动终点的float舍入可产生“距边界略远、再次投影不变”的停滞。本次仅将追踪终点按实际世界坐标的最大ULP×4内缩；真实起手范围、碰撞、归属／代次及冷却不变，并增加无进展的准确身份和原因诊断。实现、原帧量化边界与纯数值复现见[源神接近记录](../implementation/character/eidolon-owned-approach-cut10-20261018.md)。不能从量化原帧反推现场完整float，也不因发布宣布该宠已恢复实战。

唯一生产文件`SharedSceneOwnedSummons.cs` SHA-256为`be9f346dfb67376973ad52ed80b472c04e2811db16ad7766259c1d5607ef5adc`。必要默认生产增量构建一次，0警告0错误、6.65秒；root通过现有Task完成1个修改文件reuse检查。隔离Core原构建和默认生产产物分别记录，不互换哈希。完整47项构建及源码固定在`work/tmp/ten-profession-native010-{build-fixed,source-cut}.json`，默认Core为`aa8039e357db7849a34dcfb8f37786ad724b65c25029adca918100c85ac0d084`。

两队最新实际批次均已准确Confirmed后，沿现有流程正常排空／停服，刷新pins，复制完整构建和依赖，再启动／核对；五个原服务均`forced=false`，Archive最后退出。没有异常终止、owner清理、回执伪造、DDL、夹具／账号清理、全库备份或全量测试。角色、装备、库存、源神拥有及进度继续保留。

| 服务 | PID | 实例 | 主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 34960 | aa1a2ac5-3d3f-4d5c-a63c-ce56ef01d0a6 | a1037b330c7c53cd8244a20d15c72007676327932a938b350106918fee3ce374 |
| Login | 40796 | 22a92af4-2fc5-48a2-b5ad-8d4c4559d9bb | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 34708 | 2ff625f1-a357-4eae-a5fd-e41c734e106e | d67cabb5c28badddeb0593df8abd1272178d11e43f09a65c8472013b62914f7e |
| Map | 17052 | 73f0d347-9c12-45aa-8cad-67aa37a2920d | 3f91fbeab7e2d4422ce63d7e1f25a21cc5720bc6f79d7fbe412dc8d38e4c3065 |
| Gateway | 37576 | cbe45ef9-57a8-451c-8781-61fa4fabef1f | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`work/tmp/ten-profession-native010-deployed-{fleet,dependency-hashes,ports}.json`及verify核五服务认证Ready、47依赖和完整构建相符、6545–6548为当前Gateway监听、未决0。快照Archive Pending1，其余0，未将其写成全部Pending0。新Map日志为`work/logs/20261017/services/map/73f0d3479c1245aa8cad67aa37a2920d/`；旧Map原件仍保留，后续专项必须绑定新路径。

B43680旧批的三个选择窗口实际落在同一54028多段施法的六个Miss上，不是三次独立施法或六次独立概率样本。对应测试独立尝试窗口正在单独修复，不是本次生产接近修复的验收。下一步仍需同持久源神的真实重放、两队机制Boss自然死亡与稳定性；发布和健康均不替代这些结果。
