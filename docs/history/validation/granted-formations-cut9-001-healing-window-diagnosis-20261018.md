# 三阵 CUT9-001：51703观察窗与匿名恢复出口诊断

原批 `work/logs/20261018/granted-formations-cut9-001/` 在三个已接纳输入（52357、51410、52358）之后，对小竖琴2963的一次51703使用2300ms观察窗。保存receipt为Accepted=true、Rejected=false、Actions0、Buffs2、HP0、Failures0、Cancellations0，随后 `RequireCast` 抛 `actionless`。**完整原帧证明动作和恢复在该窗结束之后到达；不是生产治疗缺失或原生拒绝。** 此诊断不回填该旧receipt，不把退出中的夹限当作尚未执行的蛇阵验收。

## 原生时序

一次真实51703请求 `A3E9F7C9930B00000000`，SendAt `669752854067`、UTC `2026-10-17T21:04:17.3825237Z`；receipt EndAt `669775856293`，即约2300.2226ms。本人原帧如下，所有偏移都从这一次输入计算：

| 偏移ms | 原 At | 实际事件 |
| --- | --- | --- |
| 21.5397 | 669753069464 | S40994，51703，准备20t，actor2963，接纳 |
| 22.6318 / 22.6393 | 669753080385 / 669753080460 | 本人51225／51757 add，两者source506 |
| 2404.0429 | 669776894496 | 完整39字节S16863，cast62、target2963、skill51703 |
| 2905.5042 | 669781909109 | 本人S53742 key0，+8581 |
| 2905.5187 | 669781909254 | S219 source0、target2963、8581、flags8200、animationFFFF |
| 2905.8779 | 669781912846 | 本人S53742 key0，+36029 |
| 2905.8813 | 669781912880 | S219 source0、target2963、36029、flags8200、animationFFFF |
| 2905.9004 | 669781913071 | 本人S53742 key0，-6203；重门源撤除后的MaxHP夹限 |

原S16863为 `DF413E000000930B0000F7C90600000000C4004400F82244000000001908000000000000000000`。它本来就是通用 `PartyAction` 能解析的 `SkillCastPackets.ActionMessage`，并不要求走NPC/宠物的S47988；0动作只是它比旧窗晚103.8203ms到达。后续这些帧的保存 `Phase=formations/normal-release`，反映harness已经进入finally；不能根据此phase标签把它们抹掉，也不能把迟到治疗补进已冻结的2300ms receipt。

治疗前本人HP13283，旧Max51690，重门新Max57893。两次正HP合计44610，13283+44610=57893；随后-6203回到51690。Map追加原件先记录实际重门移除，本次没有继续发52359蛇阵，因此这次夹限只能归于退出/源清理，不能算后续阵法替换通过。原聊天提示分别是“治疗共鸣”8581和“治疗音符”36029；其文本是辅助表现，HP数值与S219才是实际状态/显示配对依据。

## 协议来源边界与最小harness修改

`SkillCastPackets.ActionMessage` 的S16863包含cast/target/skill，没有独立source actor字段；本人连接上下文限定此次自己施法，但不能重解出不存在的source字段。`HealingPackets.HpRecovery` 明确使用source0的S219、flags `RecoveryFlag|SuppressDefaultHitEffectFlag=8200`、animationFFFF；恢复另以S53742改变HP。此公共出口不要求S8941精确技能结果，也不要求S45144的伤害/来源字段。不能为满足原test的 `SourceQualified` 门而捏造来源或把匿名source0改写成2963。

仅修改 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.GrantedFormations.cs`：

- 用实际2963原生registered值及真实appearance选取当前Catalog定义、KFM模型/动作、完整Motion hit/end、公共hit展开、真实准备时长和独立cast gate。观察总窗为 `PreparationMs + max(LastHitMs, EndMs, CastGateMs) + 1500ms`，完整来源SHA/原生registered值和分项值存入observations；1500ms是显式本地出口余量，不冒称官服时序。时间超30s则拒绝该探针，不用固定2300ms或数值fallback缩窗。
- 每次只发一个真实51703、保留原receipt；要求接纳、完整动作、无拒绝/取消，并在本人的准确请求窗中看到唯一完整S16863（非零cast、准确self target/skill），随后有source0／FFFF／8200的正恢复S219与本人同值正S53742在250ms配对余量内，最终本人HP实际上涨。HP只取本人S53742，避免再把展示包累加为第二次恢复。
- 精确S8941/S45144来源若存在仍另记 `ExactWireSkillSourceQualified`，不把它当匿名恢复的硬门。结果明确标记 `native-action-plus-positive-own-HP-with-anonymous-heal-source-boundary`：它证明本专项自然恢复到旧Max以上的前提，不能唯一归因每一笔HP到51703、隔离治疗系数或官服公式，也不把“治疗共鸣”计为本体精确恢复。
- 未观察到已完成正恢复就立即失败，不重发未知结果；只有上一次已经完整动作＋恢复＋HP上涨，且仍未超过旧Max时，才按已有真实原生CD等待再发下一次，总计仍最多8次。无GM HP、无宠物、无新增生产trace。原三阵互斥、普通族共存、实际金币/号角、MaxHP、蛇阵夹限、出入范围与源退出门均保留。

修改文件冻结SHA256：`fa82fefa02546d6858df8cf8c1f9b07c507e12dc56d8fa491ea30b2d586b0e66`。仅源码核对及空白检查；按root要求没有build、live、部署或新DB操作，**新harness编译及真实重放待root统一执行**。本次不是生产修复，旧原件与原失败不覆盖。

## 释放和不可变原件

原release记录 `Confirmed=true`：2962同epoch20/v240、2963同epoch20/v213，双方OwnerPresent=false、LeaseUntilUtcMs=0，数据保留。这里只引用已有释放原件，没有追加数据库查询。事后fleet核对由root保存，不能用本次只读诊断代替其健康证据。

| 原件 | SHA256 |
| --- | --- |
| receipts.json | 7ae75d3ba3040ebdc983eb4225e5a3d8edbd09509ef8bd912f28afc843504e9d |
| frames.json | 737eaf5cd1d1a788011f9dd3c5ba89da25d39d2c2d69a7e71f530689037bcfc5 |
| observations.json | 1e49af81907a1358a9d355d7cbccde2fc4504637e65cca5df5d4927c16335747 |
| map-observed.log | 31f15ab84da020e8dd8d6048e039165e6f0b63996cf5809c8c79ada4ae8dda54 |
| release.json | 45983ad6fe18df6888bedc5d786cac14e8797c8e417d776cfdfce49203c7498c |
| failure.json | 8e0a86cd206b1c7cad41ae1b9770eca2e717334be55dfb8a9ab07f9dbb7e5c9e |
