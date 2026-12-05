# 剑盾 7014 线性阻挡公共候选 2026-10-18

本批属于下一次 CUT5 源码；CUT4 已固定的构建及真实验证继续复用。本模块未启停服务、未运行真实账号、未改测试 Program/Task，也没有创建场景/账号夹具。下文分别记录当前资料、显式本地策略及必要纯值检查；不能据此宣布 51406 或 Boss 战斗通过。

## 实际拒绝与当前资料

真实原件保留于 `work/logs/20261018/six-shield-road1-native-001/`：剑盾2962左60、26个原生道路节点，51406 被拒绝。该轮 `release-2962.json` 为 Confirmed、epoch6/version64、owner=false、lease=0；完整诊断批次结束并不等于职业验收。CUT3 Map `6278500b-b586-4757-a2fe-9658040fa5f3` 的 stdout 原第2846–2847行：

```text
effect participant graph refused: caster=0x00000B92, reason=effect-friendly-participant-source/51123: slot2: command-7014-consumer-unavailable
targeted skill refused: skill=51406, target=0x00000B92, field24=0, reason=self-skill-effect-graph-unavailable
```

原51410的2075拒绝属于另一已交付 CUT4 公共双HP修复，不能与这次7014混算。原日志、该轮 receipts/frames/sources/road/release 的SHA及字节数收在 `work/tmp/shield-linear-block-checkpoint.json`；旧失败原件不改写。

资料均直接来自只读规范 SQLite `impact_client_18_0_1_58_idx_f6ca849d0efe.db`，按原 `client_key` 查询，先核 source_tables/source_layouts/field_dictionary。当前Game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、PackageIndex SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，T_Enchant_cn SHA `24a608d6edfc000c0db238602b92dfeafb21c59a195cc3aeb999e74d7bdb32ee`。本批没有字段确认/SQL迁移；Kind/Flags/持续字段等原匿名列的字典状态保留。

| 当前原始源 | 原值/说明 | 资格边界 |
| --- | --- | --- |
| 51406根 | 1081(100,51123,200)、2048(-100)、2034(-10,-10) | 原始子图完整保留，不跳过51123 |
| 51123「盾墙．绝界」 | Kind1；3101(212)、slot2=7014(0,0,0,0,0,0)、2034(-10,-10)；“降低受到的伤害10%，可将线性的技能伤害阻挡下来，守护后方队友” | 原条件/减伤与新阻挡共同编译、共同正式生命周期 |
| 113977「坚实盾墙」 | 7014零参、2051(-15)；“你可以阻挡投射物，移动速度-15%，唯一” | 同类支持线性投射物用途；不据此给所有视觉子弹附加新效果 |
| 47374「双刃格挡」等 | P1=1；说明也有阻挡线性技能 | 非零参数模式尚不清楚，保留 `linear-block-kind-or-mode-unqualified`；不能当成全族已通过 |

当前17条7014及全部槽、原文、来源/布局/字典状态导出为 `work/exports/20261018/shield-linear-block-current-raw.json`（只读审计输出，不是运行时并行定义）。本批公共decoder只接 Kind1/2、六参数全零；现行数据中14条满足该形状且完整程序无Gap，另3条P1=1拒绝。14/17是编译能力统计，不是14条实际施放或后代战斗验收。

## 公共实现与显式本地算法

- `CandidateEffectLinearBlockCommand` 保留源槽；`CandidateCombatEffectProgram.LinearBlocks` 不是属性marker。Factory按宏类别注册7014并严格核完整形状，不使用技能/怪物ID例外。
- Runtime只在正式 Added/Refreshed 实例登记能力，Fork/SameOwner/共同提案、冲突替换、End/移除/到期及cleanup均保留该集合；查询要求准确owner incarnation、instance、原caster、实际stack和 `ExpiresAt>now`。直接duration=-1不能装入无生命周期阻挡。仅已知stack或外部7014没有正式实例会有定位拒绝，不猜它的caster。
- 来源公式资格新增精确 `RuntimeLinearBlockEffects` 证明以及匹配的源槽编译命令。纯属性、纯modifier、caster resource、零时长event、直接item与追加根等入口显式排除这项能力，避免“Gaps=0”把新世界能力带进旧的纯属性许可。
- 本地形状策略为当前shape1的有限矩形直线与圆形body相交。宽度使用当前 `AreaShapeExtent`、长度使用当前 `MaximumRange/ForwardRange`、body使用现有角色/怪物半径，不回退固定样本数值。取最早前交点；同距离按owner actor和正式instance稳定排序。零/非法宽度、距离、方向、非有限坐标有明确门。
- 最近阻挡实例截断本条直线的后段；阻挡者本身继续正常受击、减伤、shield/2075等公共伤害链，前方不受额外保护。其它真正接触直线且前交点在阻挡者后方的目标，在HP、root、procs、rewardHealth提案前排除。没有添加“无伤害成功”假Hit或空阻挡注册。
- 普通Boss/NPC的shape1目标选择从原先按primary圆选改为真实施法起点、固定aim、宽度和距离；shape0/其它旧分支不借7014扩大资格。玩家shape1使用已经发布的 `DirectionalVisualEnd` 方向，选取和阻挡采用同一个圆形body接触函数，避免直线末端外角被不同算法一边选中、一边漏挡。
- 玩家ordered多目标、普通legacy cut、线性linked projectile、普通biology→player、owned summon及scripted biology公共切片均在伤害前消费。普通多段动作保留既有第一次目标集合与incarnation钉住策略；阻挡查询每次实际派发重新看位置/TTL。普通biology和owned area同次切片的几何视图先确定，不能因为先处理的阻挡者在该次切片死亡就让同次后方穿透；下一次派发重新取正式来源。
- projectile仅查询尚未飞过且当前front已经到达的最近阻挡点，先正常处理前方/阻挡者，随后停掉该field；不让已飞过的区域新增阻挡追溯命中。范围外、侧方、源自身、友方出射源的同侧单位不会借7014变成敌对受击者。
- 忙碌的最近阻挡owner/原caster走既有 `effect-participant-reservation-deferred`，不吞失败、不放宽共同HP预留；无关后方阻挡的预留不抢占最近已经足够的截断。准确source死去、离场或同号换incarnation不提供旧能力。实际clock fault有诊断，不当作正常零效果。

上述截断算法、body接触、阻挡者自身仍受击及跨切片策略是有当前文本依据的显式本地候选，不宣称恢复了官服几何、优先级或全部参数模式。未知P1=1和未知事件/区域/世界后代仍拒绝，不改原raw/confirmed状态。

成功排除或投射停止会输出 `linear skill blocked`：skill/cast/slice、owner actor/incarnation、effect/slot/instance、原caster actor/incarnation、expires、接触距离、排除actor列表、projectileStopped。排除目标不生成HP/rewardHealth记录；需要联合目标当前实际HP来验收，不能仅看这条log计PASS。

## 必要检查与实战边界

隔离目录 `work/build/shield-linear-block/` 的 Map增量最终 `work/tmp/shield-linear-block-build003.log` 为0警告0错误；只对修改29个server文件执行reuse，`...-reuse003.log`为PASS，`git diff --check`通过。源码清单及SHA见checkpoint；没有默认work/build输出，没有全量测试。

独立 `work/tmp/shield-linear-block-value-audit/` 只读当前Catalog并调用纯几何值函数，没有Scene、假actor、runtime owner、PG身份或native输入。`...-pure-build002.log`0/0，`...-pure-run002.log`PASS：真实51123完整程序0Gap且仅slot2装入typed能力；47374非零模式拒绝；仅有51123 knownStack准确拒绝 `linear-block-runtime-owner-unavailable`；前/后、宽度切线、距离切线、圆形body末端外角、零方向/宽度和NaN均达到预期，旋转接触结果一致。纯值输出SHA `a1dde73cdf6de225d38461f9df9a042f0d505bde5a544387d1a32b45b1b9816e`，隔离Core SHA `3c518eebd96a9a77c9869e579ddd508aaaef6f84c7cab2ee68221b8f1be1965a`。这些不证明正式实例真实生灭或战斗无伤。

后续真实最小验收：

1. 剑盾仍复用2962左60原native授予，实际51406本人施放，核51406/51123正式源、condition成立、200tenths源期限和减伤；不能人工注册51123。
2. 同队正常血量玩家在已确认shape1 Boss技能方向前/阻挡者/后/侧方排布；同一cast切片中，前与阻挡者有实际伤害/HP，后方无HP/root/2075转伤且有准确实例排除证据，侧方原本不应被line选取。再自然到期/主动移除/源离场后重做合法攻击，后方应恢复受击。
3. 同类线性projectile必须记录真实launch、front、stop以及目标HP；普通圆/锥形和未经过body的直线照原选取，不因附近有盾墙改变。
4. 多个实际阻挡者验证最近者/同点稳定规则；自然移动进出线路、阻挡者在同切片死亡、预留暂缓及随后释放都需保留完整来源与HP，未跑不能写稳定性通过。
5. 14条零参编译不代表当前14条业务来源已获授予；每条仍须从真实上游取得。3条P1=1模式继续pending，不能在Boss总验收表写“全部7014模式支持”。
