# 剑盾临时高 HP 正常退出后重入专项

日期：2026-10-18。入口：`FiveServiceLiveProtocolTests.ShieldAdmissionHealth()`。新增独立测试文件 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.ShieldAdmissionHealth.cs`，不改变生产、Reflection 或 Boss。独立文件先冻结，随后由总负责人登记Program/Task并统一必要编译，最新为C14 wire014。本文维护时真实专项由总负责人独占执行，尚不记录实际结果；本次文档维护没有构建、登录、调用运行API、启停服务或写PG。

## 当前依据与范围

本次补证 C14 的真实 `durable CurrentHp > fresh MaxHp` 分支。C12 反射专项中 66842 HP 在临时 74908 MaxHP 内合法；后续新入场出现原始 S4038 的 66842/66331，不属于本批解析器重复累加。C14 修复在同一准入中保留原 durable/checkpoint 基线，只以同一 bounded admission profile 生成原生状态和 Map seed，不改退场保存或 PG 默认读取。旧样本与诊断见 `docs/history/validation/shield-reflection-cut13-001-admission-health-audit-20261018.md`。

当前 `51404 → 51370` 完整图包含 ordinary `2002(15,0,0,0,0,0)`，可在没有 Boss、伤害或随机触发的场景提高实际 MaxHP。其 event3/50% 恢复与本次真实 51703 友方恢复分开记录。来源期限读取真实正式 Add、自然 Remove 及正常退出后的现有 `ReadSceneBuffs`，不使用固定 26 秒，不续来源。

当前公共 spell self applications 由 `CandidatePlayerSpellEffectRoots.CreateRegistered` 生成，默认不设置 `PersistSelfEffect`；只有显式持久资格进入 runtime 的 `PersistentInstances`。Map 正常 retirement 仅捕获该集合，然后 `DetachPlayer` 删除原 lease/owner 的普通运行时效果。因此 51370 不持久而原 owner 已正常 Confirmed，是合法的来源退场路径，不应当成为 HP 合同的额外失败条件；本专项不修改这一生产策略。

## 必需参数与真实前提

| 参数 | 要求 |
| --- | --- |
| `HXSY_SHIELD_ADMISSION_MAP_LOG` | 当前运行 Map 的准确 stdout 路径 |
| `HXSY_SHIELD_ADMISSION_MAP_STDERR` | 可省略；如提供，必须是上述同目录的 stderr.log |
| `HXSY_SHIELD_ADMISSION_ASSEMBLY_X/Y` | 两者同时提供有限坐标；实际 Move/ACK，距旧 511.0625/651.875 场地超过 100m |
| `HXSY_SHIELD_ADMISSION_WAIT_SECONDS` | 总预算 120..300 秒，默认 240；从首次连接前开始，第二次入场不重置 |
| `HXSY_SHIELD_ADMISSION_EVIDENCE` | 可选独立原件目录 |

复用 `six-profession-party-experts60` journal 中真实 2962/2963。两者必须自然存活、没有在线 owner、没有活动源神或召唤物；2962 原有左60经验，且实际 native 已授予 51404，2963 实际已授予 51703。可沿现有正常入口选择已有左分支与同队；不制造技能登记、经验、库存、临时 HP 或 owner。无 Boss、GM HP/damage/god、扣物、夹具或数据删除。

已登记 `Program.cs` 参数 `--live-shield-admission-health`，Task为 `server:shield:admission:health:wire`。Task默认调用当前build目录的测试DLL，执行时仍须核对matching built harness；本次准确冻结副本为 `work/build/ten-profession-cut14-wire014/Impact.Server.Tests.dll`，不能将可变build路径自动当作冻结版本。

## 证据与结果门

1. 第一代真实入场保存双方首个不可变原始 S4038。实际迁场，等旧有限来源自然退出；以原生 Max 与当前公共属性投影核永久基线。
2. 必要时仅以有限次数真实 51703 恢复永久满血。实际 51404 一次，记录正式 51370 sourceKey、期限、实际更高 Max、完整动作。再以真实 51703 将 Shield HP 恢复至永久 Max 以上且不超过实时 Max。
3. 同一正式来源仍有效且有保守正常释放余量时，正常 Close 并核同代 Confirmed。只读此时原始持久 CurrentHp；必须确实高于永久上限，并与关闭前安静窗口的真实 HP 一致。
4. 来源结束分两条路径保留：若正常保存的正式 51370 可读为有限来源且 `RestoreWithoutOnce` 为真，按该实际剩余期限等待自然离线到期，再确认公共读取已不含该来源；若准确同代原 Map 已 Confirmed 退场，且其后读取不含 51370，则记录“非持久来源随原 Map 正常退场结束”，再保守等待原始正式 Add 的实际广告期限加余量，保持离线读取无该来源。这一路径不宣称离线 expiry，也不改持久策略。残存无期限/未知来源或离线重新出现来源均不能放行。
5. 第二代真实重入，以首个 raw S4038 判 `Min(raw durableHP, actual new Max)`；要求本次确实进入 rawHP>newMax 分支、本人 HP 与独立 S8825 Max 一致且原来源未重装。第二代不施法、不恢复或战斗，再正常退出，以权威最终 Map HP checkpoint 核对原生值。该检查是正常退场权威链证据，不冒称直接读取 Map 内存。

任何实际伤害/敌对结果污染安静窗口、来源 TTL 不足、真实恢复不完整、来源结束路径未确定、持久来源尚未到期、非本分支或连接中断均保留原件；未完成不称玩法通过。双 Map stdout/stderr 固定起止字节、SHA、完整 scoped exception 与真实 transport 状态跟随证据保存。每代均正常 Close/Confirmed，Road 与库存最终一致；不清 owner、不改 PG HP、不用 GM 补满。

wire014在原source-labelled普通/技能伤害门之外增加安静窗口本人负HP门：实际51370 Add后，2962/2963本人流任意S53742/key0或S45144/key0负值均视为污染并保留原帧，不以“没有直接伤害结果”排除匿名DOT。该门只用于已构造临时来源后的安静段，第二代预期夹限必须发生在首S4038，不允许以解析器修正或后来HP增量替代。

本专项不证明 GUI、同行玩家外观、HP0 复活、低 HP 补满或孤立的 15% 公式；实际来源聚合与真实恢复单独记录。

## 冻结点

首版测试文件 SHA-256：`DBBD4A67A7D56A4026233135885722F81FA5F36067EE2015F46F802292632A6F`，其中把未持久来源额外判作未完成；经公共源/正常 retirement 链复核后，以双路径修订为 `FD569A078E8F805B9A77A39EEBFAC929E9FB239F26B488B72CEB0EE207D1A9AD`。这些旧冻结不回填新版本或实测结果。

首次统一编译的 `work/tmp/ten-profession-native014-harness013-build.log` 保留CS8602：该文件94:70的可空harp解引用，0警告/1错误、15.96秒。总负责人据现有Admit成功前置补明确可空标注后，`harness013-build-repair1.log`为0警告/0错误、9.37秒；没有变更HP算法或生产。

最终wire014又纳安静本人负HP门及Boss测试战术，`work/tmp/ten-profession-native014-harness014-build.log`为0/0、7.81秒；`harness014-build-review1.log`为0/0、6.79秒。准确清单 `work/tmp/ten-profession-cut14-wire014-checkpoint.json`：

- 本专项源码SHA256：`048F9012187375D2F32A1A9C44C67AAE5526E2A28C6C48C03F7CC3FA4443A40A`。
- 冻结测试DLL：`87670398AAAADD3367D678D67A2FFA3F526C9E1E91610480D8C32B9DE5BB7033`。
- 生产Core：`4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`；Game：`96E8A748F6456E40C175D3FCA6ABAE06B3B263E324FE6C0E6C28630417A897A7`。wire014没有生产变更。

必要编译与冻结不证明真实高HP分支已通过；首次两代原始S4038、真实来源退场、权威checkpoint和正常Confirmed均待本专项终态独立审计。
