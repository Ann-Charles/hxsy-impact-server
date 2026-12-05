# 195/196 机制受击观察与可选真实暴露人数

两场实际仍失败，不把完整已知 Miss 改成正伤，不延长窗口或重置预算。195 的 timed56176 cast1/4/7/9 每次恰一人正伤；196 的 cast11/14 为2973 Miss、2972正8623/8436，cast16/19则两人均明确 value0/flags8。196 反例不支持“每次强制恰一命中”的推测，失败的原生结果完整保留。

## 已核当前实现与参数边界

公共怪物路径每个新 cast 创建新的 `PendingMonsterSkill`；`SelectMonsterVictims` 为每个准确角色 lease 创建独立 `MonsterVictim`。`victim.Result` 仅在该对象内首次结算时计算并缓存，之后原提交或重试复用该准确结果；`Result` 不从前一角色或旧 cast 借用。整个调度在场景 gate 内，伤害入口直接使用 scene `combatRandom`。现代 `LocalSceneRegistry` 构造没有注入测试 RNG，默认 `SystemCombatRandom.Next` 调用 `Random.Shared.Next`。玩家 ordered/additional effect 的 replay 容器不用于这条命中分支。源码审阅未找到按 cast/目标顺序共享同一个 staged 命中值的依据。

当前 Catalog 的 Boss43460 是 level65，FinalHitRatePercent=0、HitRateExtension=0；56176 HitRateRevision=0。角色的原 S4038 / 本场 `OrdinaryGeometry.NativeLevel` 都是85；80是源神等级，不能混为角色等级。195/196 的 own S8825 Dodge rating 保持：2971=10834、2972=4429、2973=15793、2974=6655。

仅按现有候选 demand=min((85²+30)/20,280)=280、无额外隐藏通道的面板基线，四人的命中 threshold/10000 分别约为6131、8418、4360、7623。这不是各个实际 hit 时刻的完整概率：原生面板不公开额外 DodgeRate/overflow 通道，保存包也不带实际 hitRoll、内部 attribute revision 或随机 nonce；不以面板推造精确运行快照，也不把两人的命中假设成50%。只读参数和原始帧见 `work/tmp/remaining-boss-hit-195-196-derived.json`。

未发现产品 bug 后，停止继续追未公开随机参数。用户目标允许调整真实队伍战术，但产品命中率、角色属性、原生命和所有验收门保留。

## fix006：机制待证期间可选更多原成员近身

仅 `FiveServiceLiveProtocolTests.TwoBossTeams.Formation.cs` 增加测试配置 `HXSY_BOSS_EXPOSE_MEMBERS`，默认2，合法范围2..本场真实成员数。没有新增角色、替换身份或来源：本目标C/D选4、E选3，使用各自原队成员。

阶段仍缺实际 AoE 证明时，保留原 front 距 Boss2.5 和原 partner 在 front+(2,0) 的点；额外选中的原成员分散至 front+(1,+1.5)、front+(1,−1.5) 等小跨度近点。原 `validPosition` 同时核 wire 坐标与当前地图碰撞；实际仍发送正常 Move 并等待原 own native arrival。几何只给出战术意图，不能产生正伤或替代受击证据。

默认2完全保留此前阵形。所需 AoE 实际通过后仍回到原 safe 位，没有改安全半径或放宽碰撞。若后续准确位置无合法 safe 位，继续保留真实失败，不用复杂路径或GM移动兜底。战斗仍要求同一准确 cast 至少两名实际受体各自有原 source/skill 的正伤和自己的同期负HP；药品、死亡、阶段、原总预算及固定窗口全部不变，不强迫 RNG。

移动诊断增加 `RequestedExposedMembers`，只标记当前战术人数，不冒称这些角色已经受击。源 SHA-256=`866A1240E0605A1BEC68C488A38468C9F98EF816DA9FD91C6BA9D785811E0F5A`，16843字节；产品文件0、测试文件1，固定于 `work/tmp/remaining-boss-mechanism-exposure196-source-fix006-stable.json`。显式 UTF-8、冲突和尾空白源码扫描通过。本实现子批未构建、运行测试/native、操作PG或启停服务；必要测试宿主构建与真实新场验收由总负责人另批执行。

## fix007：可选证明后继续承伤近点

195/196 四个观察者的 Boss actor3221226309 记录均没有 S44113 移动帧；原出生仍为 `(460.33026,643.64276)`。没有以“预期会自然追击”当作它真的移位。在该准确原点，full-safe 720 方向无解仍是已知战术边界。006 的四人近点在原8候选的0°方向已全部通过原碰撞；只读原始位置和有限碰撞推导保存于 `work/tmp/remaining-boss195-196-origin-derived.json`。

root 选择最小合法承伤策略后，007在同一测试文件增加 `HXSY_BOSS_HOLD_NEAR_FORMATION`（默认false，输入严格0/1）。值1表示实际机制通过后继续配置人数的原近点，正常承受伤害、按原流程用药及躲避预警；原 `PreparedCircleAvoidance` 未改变。没有 GM 改 Boss HP、移动、删除，或改玩家生命/命中/闪避数值，也没有新增角色或源目标。

诊断明确保存 `HoldNearAfterProof`、`NearFormationRequested`、`RequestedExposedMembers` 与 `SafeDistanceApplied`；`PartnerExposureRequired` 仅表示机制仍待证。故不能把主动近身承伤叙述成安全距离已验。关闭hold开关时沿用006及原safe策略，关闭两开关时恢复原默认2人战术。所有碰撞、实际Move/arrival、HP、药品、死亡、同cast双正伤和各原宠贡献门、固定窗口与原总预算不变。

最终007源 SHA-256=`F063AA1E32FD00DFDB116EAA6AB17560858C1622EA2AD3641DEC798A3BD32B35`，17565字节；冻结于 `work/tmp/remaining-boss-hold-near196-source-fix007-stable.json`。本子批停写后交总负责人合并一次必要测试宿主构建，不触发产品构建或五服务重启。实际承伤可持续性、预警躲避、阶段完成和源神零方向结算仍待后续原生证据。
