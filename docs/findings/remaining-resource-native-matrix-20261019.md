# 剩余职业资源原生验证准备（2026-10-19）

本记录交付只读来源矩阵与真实账号驱动，不把驱动完成、来源资格或资源通知当作玩法验收。完整计划与当前原值快照位于 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/remaining-profession-resource-matrix-011.json`，状态为 `prepared-not-executed`。它是本轮证据，不是服务端第二份静态配置。

当前规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。Game SHA-256 为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；C_Spell/C_Enchant/C_Parameter 的布局、来源行、资源hash与完整SHA均由该库 `source_tables` 直接写入矩阵。原值与当前说明、公共业务映射、本地候选和真实行为分别记录，没有新增V15依据。

## 驱动接线与输入边界

独立源码为 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.RemainingResources.cs`，仅扩展原 `FiveServiceLiveProtocolTests` partial。它不拥有账号准备、服务更新或执行入口；总入口继续使用 `server:remaining-professions:wire` / `--live-remaining-professions`。

1. 用 `ReadRemainingResourceProbeOptions()` 读取一次选项。
2. 在该角色已有 `onZoneOpened` 中、Zone admission之前，执行 `probe = role.ObserveRemainingResources(wire)`。同一回调的原登记/场景/冷却观察器继续保留；重入前先Dispose旧probe。
3. 以真实 `partyLearned`、当前等级与Catalog调用 `PlanRemainingResourceInput`。隐藏释放只借当前完整controller/base关系的实际正值父技，驱动不写登记、不造临时marker、不填资源。
4. 对显式有序步骤逐条调用 `CastRemainingResourceInput`，或使用 `RunRemainingResourceSequence`。每条立即保存证据，并核对原真实owner仍成立。正例前置未成立、拒绝、错误或帧预算丢失应保留原行并停止依赖后续步骤。
5. 保存probe完整原帧、最新资源和实际Buff source，再正常断线并核 `Confirmed`、owner退休。账号、角色、库存、进度保留。

驱动只允许双枪16、撼魂弦32768、幻龙偶65536、升龙棍262144。四族的未独立登记输入均标为 `planned-indirect-input`；输入路径是基于当前controller/base完整关系的 `protocol-driven candidate`。服务端借用父技资格与图形客户端会展示或发出该隐藏请求，是不同验收面。

原生资源包为 S49261（双枪：u16数量/u32载弹ID/float经过秒）、S51698（弦：u16数量/u16音符）、S39648（偶：u16翼数/u8翼序列/u8粉/u8蓝）、S8034（棍：mask262144/有符号dword）。缺失初始包记unknown，不能在驱动中补0。实际Buff前置保留actor、effect、sourceKey、层数与原生剩余时间；服务端仍负责准确caster/incarnation资格。

## 环境选项

| 名称 | 作用与约束 |
| --- | --- |
| `HXSY_REMAINING_PROFESSION` | 选一个现有真实角色的职业名或当前key。 |
| `HXSY_REMAINING_BRANCH` | 当前合法左右分支0/1。 |
| `HXSY_REMAINING_PROFESSION_EVIDENCE` | 本批独立证据目录；不能覆盖旧失败记录。 |
| `HXSY_REMAINING_RESOURCE_PROBE=1` | 启用初始/变化原生资源及效果观察。 |
| `HXSY_REMAINING_RESOURCE_ONLY=1` | 仅显式资源序列；要求已启probe、非空序列、一个准确真实资源职业，避免先跑普通循环改变起点。 |
| `HXSY_REMAINING_RESOURCE_SEQUENCE` | 逗号或分号有序技能ID，保留重复；`!ID`为显式反例；仅`!ID:nowait`允许跳过CD等待。不能绕过实际父技登记。 |
| `HXSY_REMAINING_RESOURCE_OBSERVE_MS` | 每输入观察100..30000毫秒，默认2500。观察窗不是效果寿命或CD必已结束的证明。 |

例如弦111队列使用 `52911,52911,52911,52919`。所有示例ID都必须先与当前原生正值登记及专精替换核对；换成同typed token/group的实际当前键，不能复活已撤销旧键。普通输入覆盖与资源序列的requested/attempted/sent/blocked统计分开，输入已发送不能自动改写为成功。

## 首批最短序列与实际消费者

| 家族 | 从已观测合法起点的候选序列 | 必须一起记录的效果 |
| --- | --- | --- |
| 弦111 | `52911,52911,52911,52919`，父controller52918正值 | 原生队列111→空；准确52919结果和目标HP；120150真实子图。 |
| 弦错序 | `52911,52912,52913,!52919` | 队列123保持、准确拒绝、没有本次release新根/伤害；旧DOT单列。 |
| 偶同翼 | `52929,52929,52929` | 两翼11后准确120272；第三个普通请求实际选52941；空翼/粉40；基技/增强根与HP，撤marker及End另计。炮对向52930三次对应52944/蓝40。 |
| 偶均衡满 | `52929,52930,52929`重复三组，再52939，共10输入 | 当前候选20/20→40/40→50/50；准确满/均衡marker、释放0/0及实际伤害。容量100为当前UI事实，每翼Parameter978原20仍是业务候选。 |
| 偶解印 | 实际炮9次至蓝100，再52938、52930 | 当前120283/120292/120340等来源；窗口内实际52944伤害但不生翼；窗口和120293冷却各自真实结束后恢复生翼。7015/62005是地面跳跃反例。 |
| 棍满暗 | `51550,51553,51552,51559` | 有符号+5/+10/0/+5；准确122027及实际属性；隐藏51559与正值父51550、目标伤害/122018等子根。 |
| 棍满冰 | `51551,51554,51552,51563` | -5/-10/0/-5；准确122031、隐藏51563及122025实际目标贡献。 |
| 双枪 | 已观测实际S49261头弹后一次正值51901 | FIFO仅消费一头；准确51901伤害/HP、所见头弹的scope、同icon wrapper与子图；不能由载弹通知证明属性已生效。 |

棍共享CD反例可在已持marker并成功51559后紧随 `!51550:nowait`，配短观察窗如100毫秒并保留真实CD截止、动作和请求时间。先前产生/平衡链常已超过51550的2.5秒原CD，不能对链末任意请求硬判必须拒绝。反向基技→隐藏也须实际marker尚在且CD仍活。资源不足、动作锁和CD拒绝应分别解释。

双枪六种随机头弹完整原值及目标图已纳矩阵 `bulletFamilies`。51256→51250看本次技能组伤害；51257→51251看scope内120596/120597的暴击/范围消费；51258→51252看自身51270；51259→51253看真实损血后的51271恢复；51260→51254看目标51272后续实际攻击；51261→51255看51273周期HP与120598后续伤害贡献。51271原duration1t与period10t分别保留，不能用文字臆造整次tick。共同120867叠层图须准确持50400及真实专精分支，装弹本身不执行消费图；没有该被动时抑制属于合法边界。36次上限只能报告实际观察到的随机子集。

矩阵另列火炮、拳刃、战弓、太刀、手里剑、星天球、源核炮七族的实际效果/持有时钟序列，不能统一按S8034通知裁定。蓄力/持续输入继续借原 `RemainingInputs` 合法驱动，本partial拒绝代发未实现的hold形状。

## 本轮源资格与生命周期修正

幻龙偶lazy Catalog曾把比例冷却1823误要求为单个均衡marker，而当前原向量为 `[120277,120275,120276,0,0,0]`。现先从同flags2215完整家族提取三种比例carrier，要求撤销向量非零成员恰好为该完整集合，拒绝重复、缺项、额外值；未按某个技能/效果ID放行。原始资料可通过但lazy Catalog失败的旧边界保留。

`RemainingPreparation.Inspect`新增四族public getter实际访问，列出每条selector、普通面板定义、controller/配对、markers、policy与诊断。内部空参数别名及不独立可学记录继续保留，不把“资料有行”变成“玩家能独立施放”。

升龙棍selector32现在从当前BaseSkill取原CD后再经过原技能时长修饰，基技/隐藏共享BaseSkill或当前spell-group的CD owner，覆盖完整selector家族。这不是只给51559填CD。以上源改均在node009之后，旧Ready/来源检查不回填新运行通过。

源核炮本轮真实左006另外暴露linked自体根拒绝，详见[自体linked公共修正](remaining-linked-self-roots-20261019.md)。四族helper不因此扩成永久登记或fixture入口。

## 验收与交付界限

每条至少区分资格阻塞、接纳、动作、Miss、准确效果、实际本体/子技伤害或治疗、结束撤销与未测试。结果namespace、目标和sourceKey须准确：S8941为技能；S45144为效果伤害；S53742 key0为真实HP变化。同一窗可有其他actor治疗、父技/子技/周期效果，必须逐目标、逐来源解释，不能总和后宣称成功。

本准备工作仅只读当前SQLite与既有日志，新增helper、矩阵和文档；未写业务PG、未运行fixture、未启停服务或独立执行构建/实打。helper/Preparation由根代理纳集中harness构建，服务端由其统一更新，实际验证以对应新manifest和保留的真实账号批次为准。Boss、队伍与图形客户端仍有独立验收边界。

## 原生057–062的有限核对

后续实际批次由根负责人使用node047/harness054执行，本负责人只读审计原件，正式记录见[太刀057与弦058–060有限实测](../history/validation/remaining-tachi-string-resource-057-060-20261019.md)。最初矩阵JSON仍保留`prepared-not-executed`的创建时状态，不改写原计划或旧失败。

| 批次 | 已观察结果 | 仍保留的边界 |
|---|---|---|
| 057太刀短放 | 真实stage0、Action1、S8941 Value0/Flags8的Miss、HP0；S8034 mask1024实际0→20，epoch6/v160真实Confirmed | 短放正伤害未验；不据无短carrier可见Buff推断资源缺失；full+40/完整寿命另批 |
| 058弦旧键 | 52911被真实52911→53181替换、登记0；首步blocked且未发送，epoch5/v183 Confirmed | 没有服务端请求/拒绝或产音验证，保持原blocked记录 |
| 059弦111 | 53181×3均实际伤害/HP闭合；S51698空→1→11→111→空，52919两段50958合计101916与HP−101916，epoch6/v187 Confirmed | 隐藏释放借真实controller52918；UI未验，其他和弦、完整控制/位移/寿命未验 |
| 060弦123 | 三次当前键产音123及伤害/HP闭合；反例52919明确note-pattern拒绝、0Action/0HP、队列保持，epoch7/v192 Confirmed | 不扩大为所有不足/顺序反例；旧120149撤销不是新release成功 |
| 061偶短窗 | 首cast真实Action，普通伤害迟到在首观察窗外；第二CastGate拒绝，一翼保持，epoch4/v142 Confirmed | 第二窗−7388是旧120289周期HP，不能据其称被拒cast成功；第三依赖未发送 |
| 062偶增强故障 | 两次52929各正本体伤害24560/24079，分别与120322、120289的独立S45144 HP组成−72482/−74972；翼空→1→11 | 第三52941无Action/结果，未转换空翼/粉40；清理EOS、旧epoch5未Confirmed，恢复另批 |

S8941/C_Spell结果与S45144/C_Enchant HP增量明确分开，receipt.HpFrames本来已合并S53742与S45144，不能再加一次效果值。各input.Frames可累计旧帧，按真实发送/观察时戳归因。完整原件SHA、资源slots、逐输入精确命名空间和Map原629–712行固定前缀保存在报告所链的派生JSON。

062故障/063 owner5-v143仍存在及恢复事实只在[统一公共报告](remaining-puppet-062-retained-finalize-recovery-20261019.md)维护；本处不补造旧Confirmed，不将后续070/070b源码或构建回填这些旧native结果。
