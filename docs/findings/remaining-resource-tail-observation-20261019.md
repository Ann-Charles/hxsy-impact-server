# 资源专项原生尾窗与独立后置输入

本节点只增加原生测试驱动的可选观察能力，不改服务器、不构造资源/登记/owner，不运行构建、native、业务PG或服务操作。改动为`FiveServiceLiveProtocolTests.RemainingTail.cs`、新增`RemainingResourceTail.cs`及`SixProfessionBatch.cs`对应功能小区。共享SixBatch保留在途targetCount、目标生成与每目标证据，旧ordered尾窗资格、默认行为和独立计数保留。

## 配置与准入

| 环境项 | 默认/范围 | 行为 |
| --- | --- | --- |
| `HXSY_REMAINING_RESOURCE_TAIL_OBSERVE_MS` | 0禁用；1..90000ms | 全部资源序列完成后，连接关闭和清理目标前观察原生帧 |
| `HXSY_REMAINING_RESOURCE_AFTER_TAIL_SKILL` | 不设；单个正ushort | 完整尾窗后通过现有资源输入入口发送一次真实技能，另记证据 |

仅允许单个保留角色、启用RESOURCE_PROBE及RESOURCE_ONLY、明确非空资源序列，而且所有步骤均为正向并等待真实CD。不能合并ordered、repeat-window或旧ordered tail；配置不合格在入场前拒绝。后置技能必须同时启用资源尾窗，无`:nowait`或负向配置，不存在职业/技能ID白名单。

尾窗开始前逐步检查计划顺序与实际请求：步数必须完整、Requested对应、真实ParentRegisteredValue大于0、CanSend=true、非NegativeProbe、Error=null、drop0、Receipt Accepted=true/Rejected=false、Action大于0、Failure/Cancel为0，且实际请求的timestamp与hex吻合receipt。没有receipt、未接纳、未知结果、少步骤或空序列不能靠`All`空集结果进入尾窗。源观察器必须属于同一Role与当前wire，且已有真实资源帧；否则写blocked，无开始时间、无伪造快照或等待。

## 复用观察与独立计数

旧ordered尾窗在保留原资格判断后调用抽出的同一个`ObserveRemainingNativeTail`只读核心。资源尾窗也调用该核心，继续保留全局Role原生观察器。每次等待最多500ms，记录真实开始/结束timestamp与UTC、caster状态、各实际目标HP/MaxHP、登记快照、全窗原包、opcode计数、观察和丢弃数量。最多保存16384帧，资源观察器原4096帧预算不变；任一预算溢出都会中止并保留不完整原因。

连接结束、换wire、原生Failure或资源观察器丢帧均阻止完整结论；`ReadAsync`同时监控连接，不以无数据的已断线窗口冒充等待完成。活连接的安静窗口可记为`elapsed-native-observation-only`，这只表示观察时间经过，不证明冷却、Buff移除、资源消费或先前技能效果成功。

资源尾窗额外保留资源/来源Buff前后快照，资源值携带最后真实包自己的timestamp，不改成采集时间。OwnEffects按原观察器已声明期限过滤，不能据其列表消失宣称收到真实Remove；生命周期仍须准确Add/Remove、namespace/source key、Map或实际后续行为证明。快照之间不是原子服务端视图。

可选后置技能只有在尾窗实际完整、前后快照存在、drop0且同一wire时才进入现有`CastRemainingResourceInput`，再次等真实CD、核当前正值登记/源图/资源门后发送一次。它不重放原序列，不修改partyLearned，也不加入原resourceInputs、普通receipts或直接技能覆盖计数。即使后置请求已接纳，状态名仍为`post-tail-native-input-admitted-only`，资源增长和HP等需另核。

前序异常保留原错误，并写blocked尾窗/后置输入记录后沿原finally清理、正常关闭和权威释放。尾窗中断时先记录独立证据，后置输入blocked；正常诊断结束的complete中也保留各自Outcome，而非将blocked计作实际观察或施放。

新增产物为：

- `resource-tail-observation-<character>.json`：完整观察核心与资源/来源前后快照。
- `resource-after-tail-input-<character>-<skill>.json`：可选单次请求或blocked的独立证据。
- `resource-observation-after-tail-<character>.json`：截至观察及可选后置请求的实际累计资源原帧。
- setup中的`ResourceTail`，complete中的`ResourceTailObservation`与`ResourceAfterTailInput`；原`ResourceSequence`计数不变。

## 幻龙偶106使用边界

既有RESOURCE_ONLY正向序列可继续用`(52929,52930,52929)×3→52938`、单步观察4500ms。附加`HXSY_REMAINING_RESOURCE_TAIL_OBSERVE_MS=65000`和`HXSY_REMAINING_RESOURCE_AFTER_TAIL_SKILL=52929`，无需把全部十个步骤都观察30秒。此处ID仅为使用示例，驱动没有这些成功例外。

在当前候选下，65000ms尾窗从原序列最后一步观察结束后才开始，覆盖解印约30秒、随后实际冷却，再独立请求自然产翼。应准确核120283增强载体、120292及End条件分支、120293真实Add/Remove和后置52929的实际Action/伤害/新翼；存在11063时冷却分支不同，不能按经过65秒倒推人人30秒冷却。没有实际End、撤销或新翼帧就保留未验。

本节点仅完成源码和轻检，未构建或运行。105平衡释放、107撼魂弦及其他旧批沿各自冻结版本，不能回填本新尾窗能力。文件hash与轻检范围见`work/tmp/remaining-resource-tail-source-stable.json`；集中运行后还需核完整序列、早退blocked、实际EOF/丢帧、不完整尾窗禁止后置输入、原ordered路径及实际退出终态。本节点不增加故障注入或全量回归。
