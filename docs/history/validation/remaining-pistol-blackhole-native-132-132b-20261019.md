# 双枪黑洞三目标真实记录132/132b

2026-10-19，production130 / harness131b，保留角色2971。132误选左侧，51910实际登记0，零施放；132b换右侧后实际正登记88、1次Accepted、1 Action、0 Failure/Cancel，并有三目标本体伤害、两条真实拉拽和有限子根撤销。此处仅验证该完整当前图的一次三目标行为，不把同点caster/anchor验成两个独立中心，也不覆盖全职业、视觉或Boss验收。

## 身份、原件与失败保留

| 批次 | 原件目录 | 实际终态 |
| --- | --- | --- |
| 132 | `work/logs/20261019/remaining-pistol-blackhole-three-targets-left-132/` | 根负责人确认runner exit1；complete中的Casts0、UnsubmittedRequested保留51910。planner形状支持但正登记缺失，没有请求/Action/伤害，不算通过或服务端anchor失败。Confirmed epoch6/v167、owner absent。 |
| 132b | `work/logs/20261019/remaining-pistol-blackhole-three-targets-right-132b/` | 根负责人确认runner exit0；真实branch1、正登记88，单C59811请求51910→C000034B。complete/release均存在，Confirmed epoch7/v171、owner absent，角色与业务数据保留。 |

独立派生：`work/tmp/remaining-pistol-blackhole-132-132b-derived.json`，SHA-256 `c463dedd45a04b32dd3fc819668c08ca918483ffbf463b995fe577634c16eeea`；脚本 `work/tmp/derive-pistol-blackhole-132-132b.py`。派生保存两批23个原文件的大小/哈希、完整原输入/施放帧、真实几何、逐目标HP与来源分组、部署/驱动冻结manifest指纹。审计没有更改原件或新发请求，没有PG/journal、构建或服务操作。

Map instance为 `6869ede3-4825-4e81-8eeb-863262c28c3b`；只固定原stdout截至本批本人presentation retired的前133行，`work/tmp/remaining-node130-map-prefix-pistol-132-132b.log`，16472字节、SHA-256 `9207f6d66b2940dc08ecb6d1407efabf96927d5e78b69e33f6d67d5262dfcdba`。原服务日志后续继续追加，不称整文件固定。132b范围行81–133未见faulted、clock admission、commit/publication rejected、SkillAborted或skill refused。测试/部署记录分别见[本次完整能力](../../findings/remaining-linked-target-anchor-candidate-20261019.md)与[node130](../deployments/remaining-professions-public-node130-20261019.md)。旧right007未发送和132未登记仍独立保留。

## 原生三目标位移

3个原GM返回的47941 biology有原生出生和实际分散布局证据，布局DroppedFrames0。主目标C000034B为 `(461.1875,653.375)`，原incarnation `cd02a9e2-e167-4dcc-adf5-401d95887580`；Map queued保留该身份、真实source2971和命中位置，随后同一anchor committed recipients3。

当前协议符号 `SceneEntityPackets.MoveMessage` 实际wire是**44113 / 0xAC51**。此前协作消息的37551是名称口误；本次测试改的是符号常量，所以实际捕获正确44113，没有以37551硬编码代替。普通mode7带额外目标XY与强制mode102无目标XY的帧分别解析，附近无关NPC的101/7帧不计本次pull。

| 实际受体 | 请求前XY | 观察后XY | 到命中中心的距离 | 真实44113 |
| --- | --- | --- | --- | --- |
| C000034B | 461.1875 / 653.375 | 同前 | 0→0 | 无本次102；中心目标合法空位移。 |
| C000034C | 458.5625 / 654.875 | 459.8125 / 654.1875 | 3.02335→1.59712 | 请求后3061.7760ms，action102、speed100。 |
| C000034D | 458.5625 / 651.875 | 459.8125 / 652.5625 | 3.02335→1.59712 | 请求后3061.7795ms，action102、speed100。 |

两条34字节原帧分别为 `51AC4C0300C0BD1CE328660000000000000064000000000000000000000000000000` 与 `51AC4D0300C0BD1CC928660000000000000064000000000000000000000000000000`。实际输入前后几何与解包结果相符，证实两个非中心敌方真实向中心靠拢，不能仅由queued/committed日志得出此结论。

驱动在target4请求前通过公共PreparePartyPosition原生移动到主目标，因此caster同为 `(461.1875,653.375)`。本批能证明分散目标拉拽，**不能区分锚点中心与caster中心**。范围外/友方、非同点caster、Miss、目标离场或身份替换、NoMove/浮空、障碍和未知Install恢复均未实际触发；不能由本次正常完成补称这些边界通过。

## HP按原命名空间闭合

| 真实目标 | C_Spell51910 / S8941本体 | C_Enchant51910 / S45144周期 | 魔弹51273 / S45144周期 | 真实HP减少 |
| --- | ---: | ---: | ---: | ---: |
| C000034B | 55128 | 4×5391＝21564 | 4×5139＝20556 | 97248 |
| C000034C | 54124 | 21564 | 20556 | 96244 |
| C000034D | 60826 | 21564 | 20556 | 102946 |
| 合计 | 170078 | 64692 | 61668 | **296438** |

本体三条S8941均Flags257、正值；源为实际2971。周期约在请求后4.069/5.072/6.076/7.081秒分次出现，按C_Enchant命名空间和准确受害者独立分账。每个原生HP变化及before/after差额均闭合，不把主目标receipt的−97248当全三目标总额，不把同名51910的周期算入C_Spell本体。52883/54580是本批零直接伤害relay/pull图，没有本次独立S8941正伤记录。

本次原生magazine消费51261，自身准确source475的carrier Add→Remove与目标51273/475的独立有限周期图同时存在；仅是一种弹的一次实际来源，不证明全部六弹、随机分布或完整FIFO多次消费。

## 子根有限生命周期

| 效果 / 受体 / nativeSource | 首Add剩余 | 请求后Add→Remove | 实际可见驻留 |
| --- | ---: | --- | ---: |
| 52883 / C000034B / 475 | 10t | 3060.7913→4069.5592ms | 1008.7679ms |
| 54580 / C000034B / 475 | 1t | 3060.7945→3563.2458ms | 502.4513ms |
| 54580 / C000034C / 475 | 1t | 3060.8231→3563.2579ms | 502.4348ms |
| 54580 / C000034D / 475 | 1t | 3061.7135→3563.2637ms | 501.5502ms |

原Add为S17501，准确撤销为S28356；Map后续S28336延刷属于同次移除的展示刷新，不算再次Add。1t定义没有被改成500ms；可见撤销受到现有场景推进/发布粒度影响，以上仅记录实际帧驻留，不宣称精确官服生命周期。末52883撤销后至8秒观察结束约3930ms未再加该scope。本体51910/魔弹51273首99t，8秒窗未覆盖其全部约10秒寿命，清理目标的gm kill发生在观察后，不能算技能造成的致死或自然DOT期限通过。

结论限定为：130/131b上右侧真实正输入通过，当前完整relay图三目标准入、两受体原生位移、HP来源闭合及短有限子根自然撤销成立。原第三值1、敌方锚点relay与1807几何仍明确为本地候选；独立中心、排除/取消异常及客户端图形仍待后续验证。
