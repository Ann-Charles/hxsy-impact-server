# 192 阵形采样修复与 195 同 cast 双受击边界

本技术子批只处理测试战术的合法场地搜索与原机制观察，未修改产品、伤害、碰撞、HP 或验收门。真实失败独审由对应 validation 记录负责，195/192 不回填为胜利。

## 阵形采样的有限修复

192 在实际 Boss 原点 `(460.33026,643.64276)`、front2.5/safe10/body1.5/partner2972 下，原 8 个 45° 候选无解。只读调用现有 harness191 Catalog 的 S003 原碰撞（含 3 dynamic patches）得 360 个方向 20 解、720 个方向 39 解；48° 是首个完整合法初始阵形。fix005 保留原 8 优先，仅失败时增加最多 712 个半度候选；原点位、距离、碰撞/坐标资格及真实 Move/arrival 不变。新增有限搜索诊断仅表示静态候选，不是实际到达或机制成功。

仅测试文件 `FiveServiceLiveProtocolTests.TwoBossTeams.Formation.cs` 修改，SHA-256=`6F7EBD263F7C3E104E630841142FBA4BC3A707510FD02D66563B7424438EACDF`；冻结 `work/tmp/remaining-boss-formation192-source-fix005-stable.json`。192 原静态推导 `remaining-formation192-collision-derived.json` SHA=`31AF29927F35D060C1A51F759C1CE747AF017114A232968E8B629CCFA0B6E7AB`。同原点 full-safe 的零解仅为那个静态时点的边界，补充 `remaining-formation192-collision-safe-tail-derived.json`；不能由此预测自然追击后的实际 Boss 位置。

总负责人随后完成必要 harness194 构建，195 实际选择 48°，四人原 Move/arrival 门通过；实际位置为前排2973 `(462.00308,645.5006)`、2971 `(461.47974,655.4869)`、近身 partner2972 `(463.34134,646.9869)`、2974 `(462.52643,635.51434)`。真实 pull/AI 已执行。此有限证据证明修复解决原 192 的当前场地前置，不能代替后续战斗完成。

## 195 缺失的是同次双正伤

195 在 phase0 的固定 45 秒观察窗内，required actions 56174 与 timed56176 都实际出现；56174 有 6 次 cast（4 正伤、2 Miss）。56176 有 4 个准确 cast，各自都完整选择了原前排2973和partner2972，两条结果分别来自各自的原生流，没有少选目标或遗漏另一受击流：

| 56176 cast | 2973 own S8941 | 2972 own S8941 | 原验收结论 |
| --- | --- | --- | --- |
| 1 | 9695 / flags1 | 0 / flags8 | 仅2973正伤及own负HP |
| 4 | 0 / flags8 | 8948 / flags1 | 仅2972正伤及own负HP |
| 7 | 0 / flags8 | 10091 / flags257 | 仅2972正伤及own负HP |
| 9 | 0 / flags8 | 7990 / flags1 | 仅2972正伤及own负HP |

只读调用实际编译的原 `ObserveBossAreaCasts` 得这四次 HpLossTargets 各恰 1 人，与失败门一致。原点选敌、碰撞或 NoMove 不解释另一人缺少正伤：另一人实际有明确 value0/flags8 的已知 Miss，而非无结果、未知或延期。LocalFailures、ScopedMapFaults、EidolonControlFailures 均空；保存 Map append 未见相关 fault/deferred/blocked 诊断。本结论限该失败原因，不宣称全场景全部路径无故障。

正伤侧 own S53742 分别为−9695、−8948、−7871、−7990。cast7显示10091而附近own变化为−7871，保留原合并 HP 观测，不把显示伤害等同合并净变化；原门只要求准确原生正伤及自己的同期负HP，未更改此定义。真实 Miss 是既有结果，不能跨 cast 合并两个不同人的正伤，也不能延长原窗或强制 RNG。允许准确释放后，以同配置另开独立场次自然复测。

技术原件推导 `work/tmp/remaining-boss195-mechanism-derived.json` 保存当前 Catalog 定义、原 S47988 cast/aim 和受击者自己的 S8941，以及原 helper 返回的有限关联；`remaining-boss195-own-hp-derived.json` 保存对应 own S53742。只读脚本 `audit-remaining-boss195-mechanism.ps1` 没有调用业务执行器、native、PG或服务，也没有构建。

195 没有完成控制阶段和原宠贡献，因此仍未覆盖公共零方向修复。后续场次必须按每只原宠准确首个新 cast 的实际 Origin/Aim 和对应结果单独判断，不能以整场任一同技能正伤或非零方向正例替代。
