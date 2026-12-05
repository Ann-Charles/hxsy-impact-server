# V15 普通巡逻控制与 Impact 候选接入（B10）

日期：2026-10-09。本报告闭合 V15 普通 `Roam` 路线选择、移动积分、到达与休息；
不把旧对象偏移、资料列或 RMI 属性键直接登记为 Impact 已确认语义。
本批只读研究，没有修改生产源码、资料字典或原始规范 SQLite。

后续用户授权的mode0..6候选实现已接入，新增特殊模式MCP补读、行为表与独立缺口见
[全模式巡逻接入](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)。下文保留B10原研究范围。

## 样本与验证

| 项目 | 样本/证据 |
| --- | --- |
| V15 输入 | `ZoneServer`，image base `0x400000` |
| 完整 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 原参考压缩包 | `hxsy.zip`，SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| MCP | `http://127.0.0.1:13338/mcp`；本轮 `ida:check -- --port 13338` 成功，并通过 `py_eval` 实际核对模块/哈希 |
| 当前 Impact 对照 | `game.bin` 18.0.1.58，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；当前字段证据由并行 B10 当前端研究提供 |
| 本批 raw | `work/exports/v15-server_ff7e039fe330/patrol-runtime-20261009/` |

所有地址为本 V15 样本 VA；RVA 等于 VA 减 `0x400000`。函数名仅用于定位，
控制分支、字段读取和时间/速度结论使用实际汇编与消费者验证。
本批 raw SHA-256、查询结果及完整分页检查存于 `final-proof-index.json`：
Roam Update 602条、路线loader 673条、CAI Update 470条均已逐页读完且累计覆盖完整函数。

## 核心结论

- 普通 mode 3 按槽顺序前进并回绕；选择器没有随机选点调用。随机数影响普通休息和 AI 的漫游概率。
- 初始 `cursor=0`、`arrived=true`；普通新实例首次选择先处理槽 0 的事件，再选择槽 1。
  这项结论以尚未被其他分支改写、路线至少两点且实例已经被唤醒为前提。
- `SleepTime` 是 `CAI` 静态值，来自旧 `S_Parameter` 原 key 70，本参考包为 **2 秒**。
  正常到达后休息 2 秒；目标相同/已经非常近的普通槽休息 `2+5+rand()%5`，即 7–11 秒。
- 移动距离为实际速度乘实际经过秒；旧事件单位是 15 帧/秒，但调度会按可见实体数降频。
- 旧路线 col5/col6 是本 loader 跳过的字段，不能把它们命名为怪物停留秒或 AI 资格。
  col7 是事件，col8 是走/跑模式。重复坐标不去重，重复槽会改变休息及事件提交行为。
- 走/跑基速来自旧 `S_Ai` col4/col7；旧 `S_Biology` col15 的实际消费者是 **攻击范围**，不能据 3/4 等值推成移速。
- 存在路线不等于启用 AI。普通 mode 3 的 `Init` 不独立启动定时事件；外部唤醒路径没有在本批完整展开。

## 路线资料读取：GetAllMobPatrolPoint

入口 `CBiologyDBO::GetAllMobPatrolPoint@0x882310 / RVA 0x482310`。
本轮完整读取 673 条汇编，raw 为 `patrol-loader-asm-000/256/512.json`。
旧反编译在日志调用 `0x882DBF` 失败，本结论没有使用失败函数体填补字段。

读取每个地图模型的 `Data/scene/<model>.ini`，`[globe_data]` 第四字段 `Vn` 决定版本，缺省版本为 1；
`[mob_patrol_mode]` 的路线 ID 使用原第一列，转换为 u16 后与 `nodeId << 16` 合并。
固定扫描 **16 个源槽**，每槽的坐标/事件只有 XY 合法时才进入向量。

V5 及以上、带事件的完整七列槽，其一基源列如下：

| 源列（i=0..15） | V15 loader 实际使用 |
| --- | --- |
| `2 + 7*i` | X：`strtod` 后转 float32 |
| `3 + 7*i` | Y：`strtod` 后转 float32 |
| `4 + 7*i` | Z：`Atoi` 后转 float32；V1–V4 此项为 0，索引采用对应旧格式 |
| `5 + 7*i` | 跳过，没有本 loader 的停留/资格消费 |
| `6 + 7*i` | 跳过，没有本 loader 的停留/资格消费 |
| `7 + 7*i` | 事件：`Atoi`，非 0 截为 u16 后合并 node 前缀，否则 0 |
| `8 + 7*i` | Walk/Run 模式 int32；V1 默认为 0 |
| `114` | 16 槽之后的路线 mode，截为 byte |

索引寄存器不能只看 IDA 自动别名：`0x882708 lea ebp,[r13+2]` 与
`0x88291F lea ebp,[r13+3]` 的真实寄存器与编码见 `loader-index-decode.json`，
因此两个跳过字段之后依次是事件和走/跑模式。loader 还按 token 向量长度决定是否存在事件列，
本批不把七列解释套用到缺少事件的早期格式。

XY 接受条件为 X/Y 各自都不等于 0 或 -1；没有 XY 去重。
事件随有效坐标压缩，速度模式却每个源槽都追加，故速度向量原始部分始终有 16 项。
当无效槽出现在中间时，旧坐标/event 的压缩索引与速度源槽可能错位。
这是旧实现的确切结构行为，不是要求 C# 重现这种向量错配；当前适配应保留源槽身份并明确记录映射策略。

mode 1 在 loader 中向坐标及速度向量追加原点列的逆序内部点 `N-2 .. 1`，形成往返路径；
事件向量没有对应追加。mode 2/3 跳过 `mob_patrol_points` map，所有 mode 都写入
`all_mob_patrol_points` map。不能从第一张 map 的过滤断言 mode 3 不会用于怪物：
实际路线由出生资料的 `CRebornMonsterInfo` 连接至 AI。

## 初始状态与选择下一点

核心函数及原始证据：

| 函数 | VA / RVA | 已读原始范围 |
| --- | --- | --- |
| CAI constructor | `0xA744E0 / 0x6744E0` | B08 `spawn-patrol/ai-constructor-000/190.cpp.txt`，完整 267 行；本轮 `ai-constructor-source-asm-128/256.json` |
| CAI::Init | `0xA73A80 / 0x673A80` | `scene-ai-20261009/ai-enable-control.json`，完整 96 行 |
| ChangePartol（原拼写） | `0xA72F70 / 0x672F70` | 本轮 `change-patrol-asm.json` 完整；失败反编译保留 |
| SetNewGoalPatrol | `0xA844D0 / 0x6844D0` | B08 `spawn-patrol/roam-patrol-asm-000/128/256.asm.txt`，完整 265 条 |

这里的字段只表示旧对象，不表示当前对象结构：

| 旧字段 | 职责 |
| --- | --- |
| AI+0x18 / +0x1A | 睡眠 flag / 待延迟帧数 short |
| AI+0x60/+0x64/+0x68 | 当前目标 XYZ |
| AI+0x80/+0x88，+0xA0/+0xA8 | 本段起点/上次成功目标坐标 |
| AI+0x92 | phase：0 选目标/等待；1 移动 |
| AI+0x96 | 移动预算 short |
| AI+0x99 | 是否实际到达上个选择目标 |
| AI+0x110 | 秒级绝对 deadline，int32 |
| AI+0x124 | 移动行为 kind，1 为路线巡逻 |
| AI+0x130 / +0x138 | 路线对象 / 当前 byte cursor |
| AI+0x139 | 一次移动无敌状态，不能把它当普通 AI 启用位 |
| AI+0x140/+0x148 / +0x150 | 上次积分 timeval / 实际 delta 秒 float32 |

constructor `0xA74885` 写 arrived=1，`0xA7495A` 写 cursor=0，
`0xA749EC` 写 deadline=当前 `Timer.tv_sec`。`Init` 绑定路线时不重置 cursor/arrived。
`Init` 只接受旧虚类型 11/3083/1099/1291/9227/139/16395，其余保留 Idle；
`SetNewGoalPatrol` 进一步仅允许旧虚类型 11/139。
`Init` 的路线 mode 2/3 分支不调 Wakeup；constructor 已经睡眠且 event=null，
所以随后 `Sleep(75)` 在该路径也直接返回。不能声称 mode 3 固定等待 5 秒后自行开跑。

`ChangePartol` 成功换路线时 cursor=0、kind=1、deadline=当前秒、arrived=0，
Wakeup(0) 并排入 Roam 消息；这是另一种起始状态，不能与新实例 arrived=1 混同。

普通 mode 3 的选择器伪代码：

```text
SelectNextPatrol(ai):
  require route != null and owner virtualType in {11,139}
  oldCursor = ai.cursor
  if ai.arrived and oldCursor within route.events:
    if event[oldCursor] != 0 and MissionServerConnection != null:
      enqueue map event(kind=8, event[oldCursor], node identity)
  ai.cursor = byte(oldCursor + 1)
  if cursor >= route.coordinateCount: ai.cursor = 0
  ai.goal = route.coordinate[cursor]
  ai.goal.z = node.GetZValue(goal.x,goal.y) + body heightOffset
  ai.segmentStart = ai.lastSuccessfulGoal
  ai.arrived = false
  speedMode = route.speedModes[cursor] if within range
  if speedMode == 0 and owner.running: StateRun(false); ChangeSpeed(GetMovement())
  if speedMode == 1 and !owner.running: StateRun(true); ChangeSpeed(GetMovement())
  // other speedMode values cause no speed-state change
  return true
```

旧边界比较是 byte 的有符号比较，正常最多 16 点没有问题；C# 应采用安全的显式索引，
不用复现越界或溢出细节。事件在下一次选择前提交，且初始 arrived=1 会提交槽0事件；
不是选择目标时马上提交目标事件。

mode 4 的终点会处理联动物件与一次无敌取消；mode 5 到尾后 cursor=count、返回 false；
mode 6 把尾部 cursor 留在 count-1，未到达时不前进。它们的停留规则也不同。
若适配器仅支持普通mode3，4/5/6必须保留不支持诊断，不能共用普通回绕。后续本地适配已扩为mode0..6，
见[全模式候选](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)；路线事件、联动物件及导航仍未随同完成。

## Update：到达、休息与移动

`CAIFSMRoam::Update@0xA85670 / RVA 0x685670` 完整 602 条汇编，
raw `update-asm-000/256/512.json`。进入巡逻分支前还有找敌、警戒范围、召唤与施法检查；
这些检查可转 Hunt/Return 或进入 Sleep，本报告没有把它们省略成已实现战斗 FSM。

普通 kind=1、mode3 的可实现核心如下；秒、帧和预算次数分开保存：

```text
RoamUpdate(ai, nowSec):
  if transition-to-Hunt/Return was selected: return
  if phase == 0:
    if deadline > nowSec:
      Sleep((deadline-nowSec)*15)
      return
    if AI flag requires staying to cast, or positive roamChance misses random()%100:
      CheckUseSpell()
      Sleep(SleepTime*15)
      deadline = nowSec + SleepTime
      return
    budget = 900                       // update次数；mode6另为150
    oldGoal = goal
    selected = SelectNextPatrol(ai)
    if !selected: oldGoal = body.currentPosition  // 不覆盖actual goal
    if oldGoal == goal or XYDistance(body,goal) <= 0.1:
      delay = SleepTime + 5 + random()%5
      if delay != 0:
        Sleep(delay*15)
        deadline = nowSec + delay
      // 普通mode3不在此分支把 arrived 改成true
      return
    BroadcastMove(goal)
    segmentOffset = goal - currentPosition
    phase = 1
    return
  if phase == 1:
    if activationMode == 2: return
    result = TryMoveCloseToGoal(pathFinding=true, fakeBlock=true, ignoreBlock=false)
    if budget > 0 and (result & ~2) != 1:
      bodySchedulingDebt += 3
      budget--
      return
    if result == 1:
      arrived = true
      lastSuccessfulGoal = goal
    if budget <= 0 and result != 1:
      AIGoto(goal.x,goal.y)             // 检查node阻挡；失败时广播原位置
    BroadcastMove(body.currentPosition)
    if ownerType != 139 and !oneMoveInvulnerable and SleepTime != 0:
      Sleep(SleepTime*15)
      deadline = nowSec + SleepTime
    phase = 0
    budget--
```

`TryMoveCloseToGoal@0xA7DD20` 完整 140 行在 `try-move-close-goal.json`：
XY 距离严格小于 float32 0.1 时返回到达；步长=`owner.GetMovement()*deltaSeconds`，
步长<=0 或禁止移动返回3；未到终点先按步长归一化偏移，继续移动返回0；
成功到目标返回1。旧 helper 还有碰撞侧移等分支，不能把全部3当作到达。
`CloseEnough@0xA2DD70` 用 XY 距离平方 `<=0.1²`，见 `close-enough-asm.json`。
`AIGoto@0xA723A0` 先查节点阻挡，再调用实体移动虚槽，见 `ai-goto-asm.json`；
该虚槽本批没有继续展开，不能写成无条件 teleport。

重复点保留尤其重要：普通 mode3 选择重复坐标后 arrived=false；
目标相同分支产生 7–11 秒休息，下一次选择不会发送该重复槽事件。
这与真正移动到达后的 arrived=true、2秒休息及随后事件提交不同。

## 时间调度与 SleepTime 来源

`CAI::Update@0xA78990` 完整 470 条在 `ai-update-asm-000/256.json`。
`0xA78AA2–0xA78AD6` 计算：

```text
deltaSeconds = float(nowSec-lastSec) + float(nowUsec-lastUsec)/1_000_000
```

`CEventAIUpdate::Execute@0xA71520` 调 AI Update；`Continue@0xA71530` 检查事件 active。
`DelayByFrames@0xA71920` 的完整汇编/反编译为 `event-delay-frames-asm.json` /
`event-ai-delay-frames.json`，明确 `frames/15` 秒及 `remainder*1_000_000/15` 微秒。
因此 **15帧/秒已确认**，但不是所有 AI 固定每 1/15 秒更新：
无对应脚本/有效组的降频路径额外加 `floor(seenCount/50)` 帧，seenCount=0 时再加7帧。

`Sleep@0xA717B0` 只在当前未睡眠时置睡眠flag；正 delay 截为 short 保存，非正值停止现有事件。
它没有逐帧倒数。CAI Update 的共同尾部先消费 body schedulingDebt：
大于2时一次延迟 debt-2 帧并留2；1/2时延迟1帧并减1。
随后如果睡眠且 pendingFrames>0，整个延迟一次调度并清pending；
下一次事件仍处于睡眠但 pending=0，调 `Wakeup(0)` 创建新事件并返回。
`Wakeup@0xA71BA0` 清flag/pending、取消旧事件、新建active event并排入队列。
这套调度与业务 deadline 相互补足，不应实现成每个 tick 无条件 cursor++。

SleepTime 来源：constructor `0xA74A79–0xA74A85` 取
`AllFormulaParas[70]` float32，以 `cvttss2si` 截断后写 **short** 静态变量。
`LoadAllFormulaParas@0x8B0320` 完整232条（`formula-loader-asm-000.json`）
按原 key 0..1199 调 `CGameData::QueryParameter@0xC24BF0`，写 `[base+key*4]`；
后者返回 `CParameterData+4` float，缺行返回0。

本包 `hxsy/Data/db/S_Parameter.ini` 原 key70 为 `70|2|...`，Big5描述为
“怪物掃描下一個位移點的間隔時間秒數。”；原文 SHA-256
`1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`，
只读解压副本 `patrol-runtime-20261009/S_Parameter.ini`。
2秒可以集中作为有来源的 **Impact候选默认**，不宣称当前资源库同key已确认。
预算900是移动 Update 的次数；受调度债和降频影响，不能直接把它宣称为60秒超时。

## 速度配置与通知

`CBiology::GetMovement@0x94AE30` 跳入 `CCharFormula::Movement@0x9814E0`，
完整消费者在 `biology-movement-formula.json` 与 `biology-movement-formula-asm.json`。
普通buff计算：

```text
q = int32(effect[17] * effect[20]) / 100      // 整数截断
rate = clamp(q/100.0, 0.5, 50.0)
base = running ? monsterTemplate.runSpeed : monsterTemplate.roamSpeed
speed = max(0.5*base, rate*base)
```

forced `effect[264] != 0` 时取 clamp(forced/100,0.5,99.99)，始终乘 runSpeed，结果至少0。
普通基速本身是地图单位/秒，rate 是比例；不能把 S_Ai 的绝对值统一叫倍率。

`GetAllMonsterTemplate@0x882F60` 完整671行已读，
`0x88336C–0x883380` 将 `CAiData+0x10` 写 template+0x13C（run），
`CAiData+8` 写 template+0x140（roam/walk）。
`CAiQuery::Deserialize@0xC548F0` 初始实际读取链见 `ai-speed-source-asm-000.json`：
**旧 S_Ai col4 float -> +8，col7 float -> +0x10**。
旧 key1 Walk=2、Run=4，key2 Walk=4、Run=14；原文 S_Ai SHA-256
`f5f7ad9a0b8726f28eb63dce5c16ed8eadbda6df0ac63bd7caff53d18f016082`。

特别排除旧 S_Biology col15：`CBiologyQuery::Deserialize@0xBD2278` 将此float写+0x9C；
loader `0x883228–0x88323C` 写 template+0x70=trunc(col15*100)。
**实际消费者 `CCharFormula::AttackRange@0x981CBE`** 返回
`max((effect+0x34 + template+0x70)/100, AllFormulaParas[85])`。
原日志虽然有 `attack speed` 字样，不能覆盖实际消费者证明的攻击范围用途。
该链见 `biology-source-asm-000/256.json`、`monster-template-loader-asm-000.json`、
`biology-attack-range-formula.json`；当前同源列3/4等值不足以命名基础移速。

路线0/1变化时 `ILifeEntity::StateRun@0xA334D0` 改 running flag、增加revision并通知状态控制器；
随后 `CAI::ChangeSpeed@0xA74D90` 同次向可见观察者广播：

| V15 消息 | Serialize VA | 旧线负载 |
| --- | --- | --- |
| CNC_CZ_ClientFlagModify | `0x67BA90` | actor u32、flags原4字节、revision byte |
| CNC_CZ_ClientUpdateAttr | `0x5A5240` | actor u32、attribute short、value int32 |

第二条由该 producer 写 old attribute=3、value=trunc(speed*100)。Serialize真实重载宽度
由 `flag-modify-serialize-asm.json`、`update-attr-serialize-asm.json` 核实，
不采用 HexRays 将short/char伪显示成unsigned int的类型。
这只提供“变速需要同步移动显示”的旧业务职责；当前属性键/消息必须由 Impact 独立消费链确定。

## Impact 接入边界与独立回归建议

当前端同版本 B10 已证 patrol V5 每槽原 col2/3 为XY，col4暂存未copy到point+8，
col5/6/7分别到float字段+12/+16/+20，col8到int+24，后续mode与string独立。
这是当前布局证据；旧字段用途可在集中策略中作为明确候选，而不是覆盖当前字典confirmed语义。

普通 mode3 可以采用独立 actor 状态：cursor、arrived、phase、deadline、lastIntegration、
goal、selectedSourceSlot、speedMode、moveBudget。保留路线顺序及重复点；
只有明确启用、有效生成的 actor 推进FSM，木箱、土堆及常规NPC没有这项资格。
事件不支持时记录待处理event并保持脚本隔离，不能执行未知条件/效果。
特殊mode、缺基速/当前映射、无效坐标应有诊断，不借普通闭环隐式执行。

建议两组有意义的独立回归：

1. 路线 `[A,B,B,C]`：初始cursor0/arrived=true 首选B；成功到达后下一次处理B事件；
   重复B槽只触发候选7–11秒休息，下一次不提交该重复槽event；验证未去重。
2. actor 在等待/移动时不同 tick 周期推进：距离只随实际elapsed变化，deadline前不选下一点；
   static actor即使有同一条路线也保持不动；用假时钟/可控随机源避免wall-clock测试。

仍未闭合：普通mode3外部首次唤醒/按可见性休眠的全部调用方；
当前 C_Ai 走/跑字段到规范资料模型的最终映射；当前绝对变速通知；
当前全局停留参数是否存在；节点碰撞/高度、Hunt/Return、路线事件执行器。
这些缺口不影响上述旧普通选择/计时链已确认，但限制本地候选实现的精度。

反编译失败保留：`ai-update-timing.json`（A79202日志）、`change-patrol.json`、
`formula-params-loader.json`、`biology-deserialize.json`；以上相关结论均以同MCP补读汇编建立。
早期 `update-speed-symbols.json` 的宽泛名称查询未产生预期筛选输出，不用于本报告证据。
