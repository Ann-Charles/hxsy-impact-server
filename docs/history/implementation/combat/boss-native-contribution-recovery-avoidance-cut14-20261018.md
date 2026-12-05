# C14 Boss 原生贡献等待治疗与准备圆形规避

日期：2026-10-18。本批只改变真实协议测试的战术调度，没有修改生产、Boss AI、HP、伤害、冷却、概率或验收门。总负责人统一必要编译后冻结 `work/build/ten-profession-cut14-wire014`；本文维护时新战术尚未完成真实 Boss 重放，不能由编译宣布存活或稳定性通过。本文未运行构建、账号、服务或 PG 操作，中央 findings/status 不改。

## 先前实际结果与本次触发原因

实际自然胜利按独立场次累计为九场：

| 原件批次 | 实际自然胜利 | 保留边界 |
| --- | ---: | --- |
| C10 A43680、B43680第三批 | 各1，共2 | [A独审](../../validation/boss-a43680-cut10-001-independent-audit-20261018.md)、[B独审](../../validation/boss-b43680-cut10-003-independent-audit-20261018.md)；B前两批死亡/观测失败原件保留，第三批不回填前两批 |
| C10 AB43460 | A/B各2，共4 | [A独审](../../validation/boss-a43460-cut10-two-rounds-independent-audit-20261018.md)、[B独审](../../validation/boss-b43460-cut10-two-rounds-independent-audit-20261018.md)；自然死亡和同序列来源/退出时钟故障分别记录，不冒充四场零故障稳定性 |
| C14 AB43460 | A2+B首轮1，共3 | [A独审](../../validation/boss-a43460-cut14-two-rounds-independent-audit-20261018.md)、[B首轮独审](../../validation/boss-b43460-cut14-round1-independent-audit-20261018.md)；B第二轮真实死亡失败，不借首轮贡献补齐 |

九场均是已有原件中的本场自然 Boss HP0/死亡与五名本人、同五只原宠贡献，不能扩为所有源神三招、全部职业技能或尚未完成的 Boss 类别。新战术不改变或增加这九场结果。

[C14 B第二轮死亡独审](../../validation/boss-b43460-cut14-001-death-independent-audit-20261018.md)确认：Scythe2960 Max81634，最后纯正HP在06:58:37.143，11.048秒后归零。06:58:46.179为4275，47.186为1826，48.191真实HP0/Dead1；末尾普通S219是Miss0，匿名负HP与56176当前3%MaxHP周期候选一致，不能由wire独占反推最后effect实例。Boss仍915065HP，之后实际Roam归巢，不是死亡或Siphon。全队同代Confirmed，scope双日志无该类clock/observer/collision诊断，故不能用C10旧故障解释本次死亡。

当前56176完整图为target5圆形R6，准备2秒、Hit+700ms，80t来源/period10t与3024(-3,-3)。Staff51604是以施法者为中心的R25恢复；末次实际Staff至front约10m，五人都在reach内，不能称超范围。其原生最终CD为228t，Holy宠选择比ready早15.548ms，随后等待没有补发恢复。即使ready立即发，已有request→根Add约603.9ms再约1秒至首HOT，仍长于ready→死亡1392.7ms；本修复不宣称“最后一刻补发必救”。

## 贡献等待期间的真实恢复

范围为 `TwoBossTeams.Contributions.cs`、`TwoBossTeams.Healing.cs` 及主入口必要 delegate：

- 原有65%停攻恢复策略从一次查询改为持续重验。没有ready选项的一次返回不再被视为已恢复；实际CD、HP和同一整场预算持续推进，不新设战斗数值或另加时间。
- 普通时钟、普通首结果、宠物新cast/首结果等待中，最多推进一条独立真实恢复Task。主观测仍按10ms检查原输入；普通原有拒绝/clock/首结果算法保持，宠物仍要求本次新cast及同source/skill/hit/end窗口，不能用旧cast算新attempt。
- `PartyCast`会选择治疗者自己的友方目标，所以**完整排除当前普通/宠物贡献owner作为治疗施法者**。仅其他真实已授予、native gate/CD ready、当前实际友方范围内的角色可恢复；治疗者自己的selection变化不冒充保护了其原贡献目标，也不恢复或伪造原选择。
- 该模式不调用Formation.Refresh、不向全队发Stop。首结果到达后立即只停止当前贡献owner，并把该时刻作为贡献proof截止，再完成同一真实治疗的有界观察，最后才走既有全队停攻和实际安全返回。已提交的后续切片仍是原cast证据，另按原后续观察规则保留。
- 原20秒首结果期限不重置；恢复窗口至多为已有10秒、该20秒剩余和整场剩余三者的最小值。不够完整当前时序时不发新治疗，不截短伪造动作完成。宠物前一cast完整End/CD等待继续重验真实恢复。
- `Check`同时传播 `formation.ThrowIfAvoidanceFaulted()`。死亡、未ready、取消、Miss和未观察仍保留；没有GM恢复、原owner目标绕过、自动重试或放宽五人/五原宠贡献。

## 已取得真实双本人受击之后的圆形规避

总负责人新增 `TwoBossTeams.Formation.Avoidance.cs`，与普通Formation移动共用串行movement gate。只在实际pull后的同一300秒内运行，停止时正常取消/等待该任务，不使故障成为后台漏报：

1. 使用本次准确Boss的真实S50740 skill/source/固定aim，且必须有当前完整、有限Preparation/End、非零半径的已映射圆形shape0/2。未知shape、线、无准备或不完整图不猜测。
2. 每次准备只捕获一次其先前同场同技能cast的实际双受害者证据；必须各自本人S8941和本人负HP已存在。没有此前真实双人证据时不回避首次必验施法，不把其稍后的结果倒写为当时已有资格。阶段unique/timed/stage门及原同cast双本人受击门不变。
3. 对危险固定aim采用当前公共圆形/角色body判定，选择当前Collision合法位置，发送真实Move并等待本人位置ACK。请求坐标、安全几何、没被打中均不自行等于技能通过；记录每次原始warn、先前双人proof、移动前后位置、requested/ACK及边界。
4. hazard绝对deadline固定为本次原S50740时间加Preparation+End+500ms，不由循环或后续移动续期。实际异步移动和普通Refresh都取**整场原期限、所有当前hazard最早期限、已有45秒移动上限**的最小值；普通Refresh也不再重新要求角色进入仍施放中的已证明危险圆。
5. 真正移动可能取消该角色正在施放的技能；原取消、未完整动作或未命中保留，不因躲圈将其记为已完成语义。其它角色的native范围/HP、后续phase动作与最终死亡仍由独立原帧裁定。

该战术只能减少取得必需证据后的重复承伤；首次真Miss可迫使继续暴露等待下一次双命中，原有DOT也不会因移动被删除。是否能在真实治疗CD和原总预算内存活并完成全部贡献，仍待新批。

## 构建与冻结

权威清单：`work/tmp/ten-profession-cut14-wire014-checkpoint.json`。`ten-profession-native014-harness014-build.log`为0警告/0错误、7.81秒；最终review1为0/0、6.79秒。冻结测试DLL SHA256 `87670398AAAADD3367D678D67A2FFA3F526C9E1E91610480D8C32B9DE5BB7033`。生产Core仍 `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`、Game仍 `96E8A748F6456E40C175D3FCA6ABAE06B3B263E324FE6C0E6C28630417A897A7`；不是本次测试战术的生产更新。

| 冻结测试源码 | SHA256 |
| --- | --- |
| TwoBossTeams.cs | 11CB89DB79B51ED7C2E0B4DD0667D0D4CA1FDA8F5D2010BBE040100625ED4A6A |
| TwoBossTeams.Healing.cs | BED4E2B168157853067A755D33C164DC149350E75A83A1EBDB76E36A4AACDB83 |
| TwoBossTeams.Contributions.cs | 61344773C1675A8849AE7F0CEDC0F009D737FE916E61F8DDDFB7E2EA15CE332A |
| TwoBossTeams.Formation.cs | 9568D04DA4A98A0812EC32A7FD56E146D4636DFBC9A770AA182DD886C7AB4D18 |
| TwoBossTeams.Formation.Avoidance.cs | 7561D4116A654BC450051C3836DC190B341C0923516695B7CC4FE4CF0D4E9A7C |

此冻结只证明测试源码可编译及版本可追溯；新战术真实效果、两队重复稳定性和故障边界由后续独立验证文档记录。
