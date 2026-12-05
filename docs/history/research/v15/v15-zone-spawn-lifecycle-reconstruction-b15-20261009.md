# V15 Zone 出生位置、回程锚点与实体生命周期（B15）

日期：2026-10-09。本批只读 V15 Zone MCP、当前规范 SQLite 与已有证据；未修改生产源码、测试、公共索引、规范资料库、运行副本或 IDB。

**可直接参考的 Zone 控制流已经足够支撑固定位置出生身份、实际出生锚点、普通死亡终态与延后注销。** 矩形/圆形抽样也已读清，但当前尚无生成范围与碰撞图的 typed 适配，不能据此让多数量布置自动散点生成。`pointIndex` 从入站命令传入；本批没有找到 Zone 分配普通生成点索引的证据。

**死亡清理可以独立接入；普通补刷仍停在 Mission 边界。** 原 col4 最大数量、col5 刷新参数不会被本地死亡队列消费。14 条当前正寿命行全部 col14=0，接限时死亡算法不能解除活动启用门控。

## 身份、方法与覆盖

| 对象 | 本批核对的身份 |
| --- | --- |
| V15 参考包 SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 实际 MCP 输入 | `ZoneServer`，ELF64，image base `0x400000` |
| Zone 完整输入 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact `game.bin` | 18.0.1.58，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前只读规范库 SHA-256 | `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`，查询前后相同 |

先阅读 README、layout、server-reference-policy，再执行 `uv run --frozen task ida:check -- --port 13338`；预检成功。之后全部查询经 `task ida:read -- <job.json> --port 13338` 到 `http://127.0.0.1:13338/mcp`，`identity.json` 以实际模块、基址和完整输入哈希断言身份。不访问或推测 Mission 端点，不切换现有模块。

新 raw：`work/exports/v15-server_ff7e039fe330/zone-spawn-lifecycle-b15-20261009/`。响应、失败、覆盖、复用文件与 SHA-256 见 `evidence-index.json`。`OnAddNewLife` 反编译在日志调用 `0xA4822B` 失败，保留响应，由同端点完整 95 条汇编补足。虚表查询第一次因脚本引用不存在的 `ida_bytes.BADADDR` 失败；保留原响应，随后使用 `idaapi.BADADDR` 的新 job/new output 修正。两者不是 MCP 握手失败，没有绕开 MCP。

本批完整新读 `OnAddNewLifeDone`187行、`OnStandHere`55行、`SetOccupation`55行、格子`Insert`37行、Biology `OnEnterNode`17行与 `OnEnterNodeDone`30行。出生主函数和入站 Reborn 使用同哈希 B02 的限定汇编窗口，不把这些窗口称为全函数。定义和寿命复用[B03](v15-spawn-definition-reconstruction.md)，死亡队列与注销复用[B12](v15-death-spawn-runtime-reconstruction-20261009.md)，普通生成资格复用[B13](../../implementation/scene/generator-eligibility-b13-20261009.md)。

以下旧地址均为上表 ZoneServer VA；RVA=VA−`0x400000`。旧字段偏移和协议宽度不能直接当作当前 Impact 证据。

## 先纠正两个查询地址的身份

本批 `birth-functions-signature.json` 通过实际函数边界确认：

- `0x823890` 位于 `CNC_ZM_ZoneServerRebornMonster::Execute@0x8233C0–0x824834` 内，甚至不是一条独立指令的起点；不能将它列为独立创建函数。真实出生函数为 `CNode::BornMonster@0xA4DB20`。
- `0x6FFAF0` 位于 `SNC_CZ_ZI<67>` 的构造 `0x6FFA60–0x6FFB86` 内，不能据此前查询标签叫 `Configure`。对 Reborn/Info+Configure 的符号限定查询无命中；仅能记录本次符号查询结果，不能据此断言所有生成器配置行为不存在。

没有因此重查 Mission 空 Execute。生产落地仍依据已读入站参数、定义读取器和真实出生消费者。

## 入站位置与 pointIndex 的生产边界

普通 `Reborn::Execute@0x8233C0` 经 command+`0x22` 的 node runtime ID 查节点，在 `0x8233FA–0x823441` 将以下值传给 BornMonster：

| 入站对象槽 | 真实实参 |
| --- | --- |
| `+0x24` int32 | 生成点 handle，独立于 actorId |
| `+0x28/+0x2C` float | 中心 X/Y，实际 XMM0/XMM1 |
| `+0x30` float | Z delta，实际 XMM2 |
| `+0x34` ushort | 旧模板 ID |
| `+0x38/+0x3C` float | width/height，实际 XMM4/XMM5 |
| `+0x40` float | direction，实际 XMM3 |
| `+0x44` signed short | pointIndex，sign-extend 后传 ECX |
| 常量 | type=-1、report=true、familyId=-1、shortPara=-1 |

此普通路径调用一次 BornMonster，得到一个 actor 或 null。当前可借鉴生成点、pointIndex、actorId 的身份分离，不能沿用旧 ushort 模板宽度。**普通 pointIndex 的分配者在外部入站生产侧，不是巡逻 SourceSlot，也不是 BornMonster 随机抽样的 attempt 序号。**

`0x823893–0x823940` 的特殊额外循环排除模板类别4/11，读取 node+`0xE0` 的正 short 数量；每次仍从同一 command+`0x44` 读取相同 pointIndex，并以 report=false 创建。其上游资格/数量写入未闭合；它没有读取 RebornInfo.MaxAmount，不能当静态生成器补满入口。

显式召唤的 `CEventDelayBornMonster` amount 则来自 SummonMonster 调用链；本批不把该 amount 换成 scene col4。

## XY 抽样与地形校验

BornMonster `0xA4DB20` 先解析模板；位置阶段把中心、width/height保存到独立栈槽。IDA 的寄存器别名有错位，以下依据实际入站加载与保存，而非反编译参数注释。

形状在 `0xA4DBE3–0xA4DC42` 判定：

```text
if width == 0:
    offsetXY = (0, 0)             // height 不改变此分支，只尝试中心一次
else if width != height && height != 0:
    offsetX = RectangleSample(width)
    offsetY = RectangleSample(height)
else:
    angle = CircleAngleSample()
    radius = RadiusSample(width)
    offsetXY = (cosf(angle)*radius, sinf(angle)*radius)
```

矩形是完整 width/height 的中心区间；圆形的 width 是半径，不是矩形全宽的同一含义。圆形半径按长度线性抽样，没有 sqrt，不是圆盘面积均匀分布。

新 `birth-sampler-constants.json` 核对了：

- `0xF043A8` double=`10000.0`。
- `0xFAB1E0` double=`62831.854820251465`，角度模数；除10000再窄为float。
- `0xF363B0` float=`0.5`，矩形减半宽。

旧抽样窗口使用 `__random` 的整数转double、x87 `FPREM` 循环和float窄化：

```text
RectangleSample(size) =
    float(FPREM(double(random()), double(size)*10000) / 10000)
    - float(size*0.5)
RadiusSample(width) =
    float(FPREM(double(random()), double(width)*10000) / 10000)
CircleAngleSample() =
    float(FPREM(double(random()), 62831.854820251465) / 10000)
```

这闭合了正常有限正范围的采样变换，没有闭合原 PRNG 种子/所有跨调用序列，也不把任意 C# `Random` 叫同一随机流。候选实现若接入，应明确输入非负有限、随机源策略与 float32 窄化；负范围、NaN及旧日志异常路径不能默认为合法出生。

候选 X/Y 以 float32 加中心，保存于栈+`0x78/+0x84`。检查包含 nodeInfo 的 signed-short 下界、ushort 上界、坐标截断后的边界、半格细分阻挡 bit 图和 optional `IsFakeBlock`。从旧窗口可知它会拒绝受阻点，但当前 `.smp` 资源到 typed 阻挡/动态 FakeBlock 还未适配。不能只做 `0<=XY<896` 就声称复现该合法性判断。

非零范围最多尝试11个候选：attempt 从1起，失败时若当前attempt<=10便递增回采样；固定 width0把内部attempt设11，因此失败后直接结束。失败且 report=true、handle有效、Mission连接存在时发送 reason1/killer0/原 pointIndex，然后返回null；没有先登记actor，也没有在此处补刷或产出战斗死亡奖励。

当前普通定义读取器 `GetAllRebornMonsterInfo@0x880FA0` 初始化 info+`0x18/+0x1C` 为零，普通完整行不给它们赋生成范围。当前 scene 原 col8/9独立映射为 float+28/+32，对应旧 Z/direction 候选；**不能改成 width/height**。这支持继续现有单次固定 XY 适配，不能支持自行扩散多数量实体。

## 实际出生点与回程锚点

成功后，在 `0xA4DEB4–0xA4E07E` 独立分配运行 actorId并注册。关键数据流：

| 赋值 | 证据 |
| --- | --- |
| actor+`0x698`=入站pointIndex的低16位 | `0xA4DFC2` |
| current X/Y+`0xF0/+0xF4`=实际通过检查的候选XY | `0xA4DFD6/0xA4DFEA` |
| current Z+`0xF8`=`0.0f+incoming deltaZ`，同时保留deltaZ+`0x834` | `0xA4DFDE–0xA4E007` |
| direction+`0x134`=入站direction | `0xA4E01F` |
| birth anchor+`0x730/+0x738`复制实际当前坐标 | `0xA4E027/0xA4E035` |
| 另一坐标+`0x120/+0x128`复制同点 | `0xA4E02E/0xA4E03C` |
| 挂node、RegMonster、全局actor索引 | `0xA4E043–0xA4E07E` |

birth anchor 是抽样并验过的实际出生点，不能保存成未采样中心或巡逻第一槽。B11已读 Guard 使用 birth anchor或attackStart，Return按group/return policy选择；见[Hunt/Return](v15-hunt-return-runtime-reconstruction-20261009.md)。本地当前 groupNone/baseBirth 候选也应保持每次 incarnation 自己的出生锚点。

### 落地回调的真实边界

新虚表解析确认 CNode实际vptr`0x1132F90`：`+0x48→OnAddNewLife@0xA48100`、`+0x50→OnAddNewLifeDone@0xA55AD0`、`+0x58→OnStandHere@0xA4B680`、`+0x30→SetOccupation@0xA565A0`。Biology实际vptr`0x11212B0`：`+0xE0→OnEnterNode@0x93CB00`、`+0xE8→OnEnterNodeDone@0x93CBB0`。

调用 `OnAddNewLife` 前 `0xA4E11C` 把deltaZ装入 **XMM0**；完整body在 `0xA48128–0xA48130` 加常量`0xF363AC=0.0f`再写currentZ。IDA现存usercall签名标XMM1，真实ASM纠正它；本批未改IDB类型。

OnStandHere 和 GridCoordMap.Insert按XY/8登记格子；SetOccupation读取coord的前两个float、记录occupation与占格链表，没有取高度或修改传入XYZ。OnEnterNode只按旧Biology flag广播；OnEnterNodeDone另对旧特殊模板10045复制XY到节点状态，不推广普通。OnAddNewLifeDone还做state移除、环境/ZoneMonster/animation terrain资料通知，完整187行没有将此actorZ改成地形高度。

**已确认的窄结论：**所读出生位置写入及上述默认节点/普通Biology回调没有进行地形高度采样，Z来自deltaZ加0。此结论不等于整个客户端/所有派生节点都没有贴地逻辑，也不等于已恢复 `.smp` 阻挡或animation terrain业务。当前客户端表现应独立沿当前原生getter/RMI验证，不能把名字OnAddNewLife自动解释成RayCast。

## 寿命与死亡清理是两段独立流程

旧 col13→RebornInfo int32+`0x44`，正值在出生成功后设置 actor mask`0x02`、清AI+`0x19C/+0x19D`并写deadline+`0x114`。普通类型11到期路径还有actor state/flag和 `CanDo(action0)`资格，比较严格为 `signExtend(int32(deadline)) < Timer.tv_sec`；相等不触发。

到期调用 `KilledBy(null,false,0)`，走真实Die与type36清理。AI构造缺省30天不是所有怪物30天删除规则，因为到期消费仍有资格门。

死亡流程已由B12完整闭合：

```text
FirstAliveToDead:
    stop AI/combat; capture dead incarnation + final coordinate/HP
    enqueue one type36 event, phase0, deadline = constructionNow + 0.5 seconds

DuePhase0:
    lookup captured actor/node; absent -> finish
    phase = 1
    if valid handle && Mission connection: send old reason0/pointIndex report
    perform existing qualified reward branch   // 当前奖励未实现
    if template.IsBoss(): deadline = actualPhase0ExecutionNow + 30 seconds
    else: EradicateMonster()

DuePhase1:
    EradicateMonster()                        // 不重复报告/奖励
```

队列按截止<=now执行，只在Continue=true时重入，重新加入在本轮due循环后完成。普通注销清全部事件、战斗/seen关系、node/global索引与占格；node实体数不是generator liveCount。没有调用BornMonster，不读取MaxAmount/RebornSeconds。Boss由旧Template类别4/11判定；current类别原7的native int32布局已独立读取，跨版本IsBoss含义仍标V15候选。

## 当前资料足够的部分与实际缺口

本批查询先读dataset、source_tables、source_layouts、field_dictionary与SQL layout，随后仅取S002寿命14行、9个位置样本和已资格53type5的22个原模板。第7列SQL名为`category_raw`、客户端身份`client_key`，没有拿自增ID当client ID。查询脚本/SQL/快照在新raw目录，不作运行时并行资料。

| 当前事实 | 本批结果与来源 |
| --- | --- |
| S002来源 | source193，`data/scene/S002.ini`，hash `24679f16d884470a`，1580总行 |
| S002完整源SHA | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| biology布局 | 470原行，全部30列；V8 |
| 当前普通资格 | 53Basic type5、22原模板；复用B13逐源行资格hash，非重新从名字分类 |
| 当前原Biology col7 | 20定义值2、2定义值4；两份值4可作V15 candidateBoss输入，其他范围未知不强行命名 |
| 当前正寿命 | 14行全部activation0；寿命5×8、6×5、10×1，仍抑制 |
| 普通数量 | 391Basic的一次出生；63多数量原col4合计不能变为574自动补满 |

当前字典部分原字段业务仍unverified；本批不升级为Impact官方语义。当前scene reader `0x1411FE550` 的原列/native布局已映射；typed SpawnDefinition继续按原key/source/version/hash保存qty/reborn/lifetime/activation与unsupported字段。并行[当前B15事件消费者研究](../../implementation/quests/scene-event-consumers-b15-20261009.md)新增的 `0x1403CDFC0/0x140CDA950` 只读Transport目的地用于XY查询/地图列表，没有闭合Born选择、怪物生成或事件phase；不能补作pointIndex生产证据。

| 可落地职责 | 输入已足够 | 尚缺 / 本地边界 |
| --- | --- | --- |
| 一次固定XY出生身份与实际birth anchor | 当前原6/7 float XY、模板、原placement/source identity；已有current actor协议 | current合法地形/阻挡尚未接，不声称官方选点；新生需新actorId/incarnation/controller/HP |
| 普通死亡终态、取消威胁/攻击与注销 | 当前权威HP/live状态、current类型资格；旧0.5s/type36/清关系已读清 | .NET单调clock/phase journal是本地适配；reward/Mission delivery未接 |
| Boss候选尸体保留 | current原category7布局 + V15类别4/11 + actualPhase0执行时刻 | 不对type2/NPC/未知当前类型自动套30秒 |
| 已允许实体的限时死亡 | current原col13及已读旧普通期限 | 当前14行无启用资格；旧整秒严格小于与.NET策略须明示；不能放行全部NPC |
| 随机范围出生 | 旧完整普通sampler、真实attempt和actualbirth写入 | current范围输入与collision/FakeBlock typed API缺；不能拿Z/dir替代 |
| 一个placement维持N活体、补刷/失败重试 | 仅有定义和旧报告契约 | Mission live/pending/pointIndex/初次补满/起算/取消非空消费者缺 |
| 任务活动NPC启停 | 当前宏原文、parser/布局已读 | 参数枚举、作用域及执行缺；411/432不可仅凭事件引用默认禁生 |

建议当前C#生命周期形状（设计，不是新生产源码）：

```text
SpawnIdentity = (worldInstance, sourceTable/sourceKey, incarnation, actorId)
BirthAnchor   = the actual qualified XY chosen for this incarnation
DeathIdentity = (incarnation, deathSequence)
DeathRecord   = finalActorSnapshot, cause/killer, phase0ReadyAt?, removedAt?
GeneratorRef  = optional separately typed source + pointIndex, not Patrol.SourceSlot
```

有限instance可保留终态snapshot/tombstone到instance结束；可见性并不控制权威删除。每个观察者用自己的游标和最后HP/位置，在alive→dead后发送现有S53742实际增量，必要S44113 Stop，再Remove。普通注销不能因慢AOI而丢最终HP0/Stop；新观察者不能通过tombstone重新Spawn死实体。没有连接时也执行authority期限，实际执行发生在下一次共享clock推进，不能伪造固定tick准时执行。

## 对本轮根代理死亡终态接入方案的只读资格评审

根代理计划“第一次alive→0安排0.5秒；Phase0记录单次终态通知，非Boss注销；Boss首次实际执行再+30秒；不补刷、不放行activation0正寿命、不复制Mission协议”。**资格与旧Zone控制流一致，可作为限定普通type5的本地候选。** 必须保留：

1. 初始SpawnEligible与普通current类型资格在创建world时成立；type2物件、type3 NPC和未映射类型不因可受击而得到普通清理profile。当前category布局只是输入，4/11语义仍注明V15候选。
2. 清理任务绑定incarnation、第一次死亡sequence和最后snapshot；同实体重复观察/伤害不得重新起0.5秒或重复phase0。死亡同步freeze/controller与撤销pendingattack，不能再推进旧运动段。
3. Boss30秒从首次实际phase0执行时刻起算；粗clock一次跨越death+0.5与30秒不能把两阶段压到同次观察里提前注销。
4. ready journal游标不能跨过更早尚未ready的记录再永远遗漏它；若资格/延迟分组保证所有有profile的phase0同一延迟按死亡顺序可ready，需在API契约中保持该不变量。unsupported死亡不自动进入ready游标。
5. 保留final snapshot供慢视图按HP→Stop→Remove消费；已Remove观察者不可重复发，同clock读取不增新业务版本或死亡sequence。当前消息沿已确认codec，不新增旧内部死亡报告RMI。
6. 该phase0只是本地通知ready，不能命名为Mission已送达/奖励完成；清actor也不更新一个尚不存在的generator liveCount。

本批已独立只读完整复核根代理新增 `SharedSceneBiologyLifecycle.cs`、`SharedSceneInstance.cs`、`LocalSceneState.cs`、`ZoneSceneRuntime.cs`，以及 `SharedSceneBiologyLifecycleTests.cs` 和 `ZoneSceneRuntimeTests.VerifyLateDeathCleanup`。没有发现本次接入的阻断问题：

- `CommitHealth` 仅首次alive→0发death sequence并在同步Dead/freeze后保存不可变final actor；任务捕获incarnation。profile仅由已允许placement的普通type5/可用当前category产生，物件/NPC/未知模板无默认清理。
- `AdvanceBiologyCleanup` 在共享gate和共享clock下执行；首期ready只写一次，Boss用实际执行elapsed再加30秒并`continue`，同轮不会跳过尸体保留。ordinary从live registry移除并保存retired snapshot，后续读不复活/不重复业务增量。
- 当前所有qualified首期使用同一不可变500ms policy，死亡elapsed与sequence单调，保证ready按死亡顺序出现；不具备profile的死亡永不ready，Boss第二期不发新ready。`afterSequence`不会漏掉一个本来将在后来ready的更早qualified死亡。
- Runtime把当前biology与retired snapshots合并供最后HP差计算；LocalSceneState只将alive live registry作为Spawn候选。移除前按final位置发必要Stop，之后Remove并清sentHp/position/motion/speed。已经移除的连接不会因retired再次发HP；新连接不会Spawn或给未见过的死actor发HP。
- 既有TCP测试源码分别让观察者立即看到死亡、另一观察者晚5秒越过注销窗口，仍要求最终HP→Stop→Remove一次；新连接要求0包。其他新测试覆盖500ms边界、断开不推迟期限、Boss粗clock100秒首次执行再30秒、并发仅一death、unknown/player隔离与快照不可变。

以上为本代理源码/测试阅读结论，不冒充本代理实际测试执行。本代理未运行fullcheck或重启服务。根代理随后提供了统一验证结果，另见[根代理B15适配报告](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md)：

- `work/logs/20261009/scene-death-cleanup-b15-check-first.log` 实际exit0，67个注册测试组通过；本代理只读检查日志，SHA-256=`962cc97545dce2f7cf00acc6e7991437bd5b6adf5d15d581a45054cd78707cf4`。
- 生产场景审计exit0，死亡资格53、candidateBoss2，原391/68/338static/42AI保持；正寿命activation0仍未放行。
- 根代理更新独立运行副本PID20804，ready且6545–6548监听、stderr空；DLL SHA-256=`aee08a9793881c03e111b31746454128684e4cdc5537c5ea6faae599b97f18bd`。本代理未执行启动/停止，也未新增实机验证。

新索引记录本次读到的源码快照与统一check日志hash；根代理最终manifest仍是最终source/runtime事实的汇总来源。

## 精确下一消费者

1. **Mission非空消费者**：`MonsterDieReport`注册/Execute、Set/Modify/Remove生成器、初次Reborn生产者。已知旧serializer `0x7D6120` 写server/node/handle/reason/killer/pointIndex，但Zone同名Execute为空，不提供数量维护。此端点尚缺，本批不猜地址/切模块。
2. **当前范围与碰撞**：当前原生出生命令/资料的width/height生产者、SMP地图边界/半格阻挡及dynamic fake-block布局到typed catalog。V15 sampler完整不替代这些当前读取证据。
3. **真正pointIndex生产者**：普通生成点如何分配/回收、失败reason1如何影响pending、死亡reason0何时起reborn clock。Zone现存普通消费者只是保存外部index。
4. **任务启停执行**：current Event_RebornMonster/If_Monster/If_RebornMonster解码枚举及scope，写col14或existing actor/generator状态的消费者。已知411/432初始1不能在执行缺口下人为关掉。

完成状态：位置消费者/actualbirth anchor/default落地回调与Zone死亡清理已闭合；固定点和终态注销具备候选实现依据。随机地形适配、数量补刷、生成器索引与NPC事件启停仍保留具体跨服务/当前资料缺口。
