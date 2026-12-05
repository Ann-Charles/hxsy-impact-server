# 十职业第十五次正常发布：友方恢复受益者原生展示

日期：2026-10-18。依据当前常规部署授权与本聊天“后续全部授权”。本次唯一生产修改是公共 `ZoneSceneRuntime` 的已提交正恢复出口；不改变治疗值、职业/技能数据、HP 提交、原生玩家 AOI 或持久策略。

## 触发与修复

[C14 HP 专项失败](../validation/shield-admission-health-cut14-001-independent-audit-20261018.md)中，51703 完整接纳/动作，剑盾真实 HP 61305→66331，但双方1177帧均无 S219；尚未施放51404或进入高HP重入分支。跨玩家已提交治疗原本进入共同 effect journal，却因来源本人及原生已知目标门而未发送恢复展示；受益者仅获得最终匿名 HP 同步。不能把它改写为观察者筛错或入场 min 修复失败。

[公共修复](../implementation/combat/friendly-recovery-recipient-publication-cut15-20261018.md)允许准确受益者本人的正 `ActualHealing` 重放已提交 HP 与 source0 恢复展示，继续使用来源/目标 incarnation、Before 校正、cursor 与 sentPlayerHp；没有给未初始化 peer 伪造 biology，也没有打开新伤害入口。

生产源 `src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/ZoneSceneRuntime.cs` SHA256：`476AA152A066FD0254679B4C761C5EE4D1DF85847232ACF2312352DC1CD85343`。

## 必要检查与发布

- 单次生产增量构建7.66秒，0警告/0错误；单文件 `server:reuse:check` 通过，没有字段确认或数据库迁移。
- 必要测试构建7.06秒，0/0；冻结 `work/build/ten-profession-cut15-wire015`，清单 `work/tmp/ten-profession-cut15-wire015-checkpoint.json`。
- `--friendly-recovery-presentation-repro` 实际 exit0：当前规范资料、纯内存场景及 loopback，受益者准确 +10HP 与 S219 一次、重复 Refresh 无重发、源与目标换代 fence、负伤害不进入新增类别。10HP 是明确机制算术输入，未连接业务 PG，不冒真实51703数值或角色验收。附加 `T_Enchant_cn.ini` 名称缺失诊断保留，恢复文本名称未验收。
- 正常排空原五服务均 `forced=false`，刷新 pins，复制固定完整构建及依赖，再启动认证核对。未执行全量测试、全库审计或重复结构升级；未使用异常退休。

新 Core SHA256：`1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`。随依赖重建的 Game：`13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`。测试：`A7A40E3CAE2656D30FEBB76970D1AED9944E2ED844033641FAF262BD23032B74`。完整47项构建哈希固定在 `work/tmp/ten-profession-native015-build-fixed.json`。

| 服务 | PID | Instance |
| --- | --- | --- |
| Archive | 2852 | e731ef42-bd78-4792-a890-42c4212b5836 |
| Login | 21232 | dbec43d8-2992-4cff-b899-30a952dd4147 |
| Game | 30032 | 52b5c386-076a-48c6-86fe-fd7f6bfb9ea8 |
| Map | 23020 | 29779e2c-493b-4923-bf9d-dd559bda6190 |
| Gateway | 26708 | 40cfcd95-908e-419d-b3a1-05ebd67ecc9d |

`work/tmp/ten-profession-native015-deployed-{fleet,dependency-hashes,ports}.json`确认五服务 running/Ready/authenticated、47项运行依赖一致、6545–6548由新 Gateway 监听、未决0。Map双日志为 `work/logs/20261017/services/map/29779e2c493b4923bf9ddd559bda6190/{stdout,stderr}.log`。旧仍活受控 Boss 随正常 Map 退休，不计击杀或胜利，业务账号与角色数据保留。

## 实际边界

上述是源码、定向机制复现与正常发布证据。真实高HP两代入场、第二队双轮、45903吸血、重门event4及仇恨专项仍分别等待新原件；不以健康或纯内存结果替代真实账号战斗。C14反射及此前九次自然胜利按原范围保留，C14第二队死亡与C10 effect-clock故障不改写。
