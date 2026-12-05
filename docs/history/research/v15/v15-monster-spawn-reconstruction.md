# V15 怪物出生、移除与刷新边界（B02）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](v15-mission-scene-events-b21-20261009.md)、[数量/补刷](v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

日期：2026-10-08。仅还原当前 MCP 打开的 V15 参考 ZoneServer；未执行旧端，未修改服务端、资料库或 IDB。

**已确认：**普通出生命令进入 ZoneServer 后，会选择并验证位置、创建带独立运行 ID 的怪物、登记节点与全服索引；死亡结算发送带生成点 handle 的跨服务报告，再注销实体。**尚未恢复：**外部服务如何减少生成点存活数、决定补充数量与重生时刻，以及生成器启停状态机。`UnRegMonster` 中减少的计数是节点怪物索引数量，不能作为上述算法已经恢复的证据。

当前 C# 的场景视野层可以保留，但“超出视野移除，再进入视野重新显示”不等同于死亡与重生。本报告给出 ZoneServer 已读到的实际消费者边界，不补写固定 N 秒刷怪规则。

## 样本与方法

| 项目 | 身份 |
| --- | --- |
| 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip` |
| ZIP SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 输入模块 | `ZoneServer`，ELF64，IDA image base `0x400000` |
| 模块 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact 客户端 | `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

使用项目 `ida:check` / `ida:read`，显式 `--port 13338`，端点 `http://127.0.0.1:13338/mcp`。本批独立身份核验在 `input-identity.json`；检查通过。包作者标注的 V15.001.01.16 仍不作为模块内独立版本证明。全部地址与偏移仅属于上表参考模块。

本报告的 raw 根目录为：

`work/exports/v15-server_ff7e039fe330/reconstruction/batch-02/spawn/`。

`response-integrity.json` 索引 28 份 MCP 响应及文件 SHA-256；均未出现 `_meta.ida_mcp.output_truncated`。三个反编译失败原样保留：`BornMonster` 在 `0xA4EB15`、重生命令在 `0x823AF6`、延迟出生事件在 `0xD058CC`。有关结论由明确范围的小段 MCP 汇编补证，未宣称整个大函数已恢复。延迟事件构造反编译存在额外虚假参数，按符号签名、实例偏移与实际调用核对，不直接使用反编译参数序号。

## 实际主链与函数

```text
外部出生决定（本批未恢复）
    → CNC_ZM_ZoneServerRebornMonster::Execute
    → CNode::BornMonster：模板 / 位置 / 实体 / AI / 索引
    → 战斗与死亡（B01）
    → CEventEradicateMonster::Execute：跨服务报告 / 奖励
    → CBiology::EradicateMonster
    → CNode::UnRegMonster + OnLeaveHere：索引 / grid / 可见关系清理
    → 外部生成器计数与排期（本批未恢复）
    → 下一次出生命令
```

上图两处“外部”之间尚无该服务消费者代码，因此不能称为完整刷新闭环。已闭合的是 ZoneServer 的普通出生、死亡上报与实体清理。

| 消费者 | VA | RVA | 主要 raw |
| --- | --- | --- | --- |
| `CNC_ZM_ZoneServerRebornMonster::Execute` | `0x8233C0` | `0x4233C0` | `birth-branch-pages.json`、`born-position-and-report-pages.json` |
| `CNode::BornMonster` | `0xA4DB20` | `0x64DB20` | `born-position-and-report-pages.json`、`spawn-index-retry-and-delay-loop.json` |
| `CNode::RegMonster` 包装 | `0xA4DAB0` | `0x64DAB0` | `node-reg-wrapper.json` |
| `RegMonster.part` 索引实现 | `0xA4D880` | `0x64D880` | `node-register-part.json` |
| `CEventEradicateMonster::Execute` | `0xD067F0` | `0x9067F0` | B01 `death-loot/eradicate-execute.json`；`0xD06810`位于函数内部 |
| `CBiology::EradicateMonster` | `0x949490` | `0x549490` | `eradicate-monster.json` |
| `CNode::UnRegMonster` | `0xA558B0` | `0x6558B0` | `node-unreg-monster.json` |
| `CNode::OnLeaveHere` | `0xA4B790` | `0x64B790` | `node-leave.json` |
| 死亡报告构造 | `0xA59250` | `0x659250` | `monster-die-report-ctor.json` |
| 同报告在 ZoneServer 的 Execute | `0x7D57A0` | `0x3D57A0` | `monster-die-report-execute-stub.json` |
| `CEventDelayBornMonster` 构造 / Execute | `0xD05680` / `0xD05810` | `0x905680` / `0x905810` | `delay-born-ctor.json`、`birth-branch-pages.json`、`spawn-index-retry-and-delay-loop.json` |
| 延迟出生调用者 `CBiology::SummonMonster` | `0x93E350` | `0x53E350` | `die-and-delay-ctor-callers.json`，仅确认调用位置 |
| `CNC_ZMis_ZoneServerRemoveRebornMonster::Execute` | `0x86D030` | `0x46D030` | `zone-remove-reborn-command.json` |

B01 raw 根为 `work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/`。死亡事件的更早阶段和奖励见[死亡结算报告](v15-death-loot-reconstruction.md)；Roam / Combat / Return 见[怪物 AI 报告](v15-monster-combat-ai-code.md)。

## 出生命令：生成点身份与单次创建

`0x8233D4` 读取命令 `+0x22` 的节点 ID，调用 `GetNodeByID`。常规分支在 `0x8233FA–0x823441` 传入：

| 命令偏移 | 本条调用中的用途 |
| --- | --- |
| `+0x24` | `handle`，生成点/重生定义关联身份，不是本次运行 actor ID |
| `+0x28/+0x2C/+0x30` | XY 与 Z 偏移 |
| `+0x34` | 怪物模板 ID，V15 为 ushort |
| `+0x38/+0x3C` | 出生范围 width / height |
| `+0x40` | 朝向 dir |
| `+0x44` | point_index，short |

这条调用固定 `report=true`、`type=-1`，其余 family / short 附加参数为 `-1`。名称与寄存器分别由保留符号/汇编及 `BornMonster` 存储位置交叉核对，不把 x86-64 反编译中被复用的寄存器别名当作当前值。

命令 `+0x4C` 非零时还检查 `IsAutoPVP`，不满足则返回。该门槛存在，但不能将它解释成普通生成器开关。首次调用返回一个实体或 null，不是按 placement 固定构造一组实体。

成功后，在 `0x82345E–0x8234AC` 用 handle 查 `CZoneServer` 的 `CRebornMonsterInfo` 索引。`info+0x44 > 0` 时设置怪物 `+0x7C4` 的 bit `2`，清 AI `+0x19C/+0x19D`，并在 `0x8234E0–0x8234F0` 写 `AI+0x114 = Timer.low32 + info+0x44`。这是新出生实体的 AI 时间状态；其完整到期消费者未读，不能把这个量命名为普通怪的重生等待时间。

另一已读分支在节点 `+0xD0/+0xD8` 的时刻未到时，排除模板类型 `4/11`，按节点 `+0xE0` 的正数循环额外调用出生（`0x8238AF–0x823940`），并传 `report=false`。这些字段的写入者和功能未恢复，只记录为附加数量分支，不将它提升为普通生成器最大存活数公式。组队从属怪、活动、玩家房间、特殊出生效果分支留后续。

节点不存在时，`0x823A20–0x823ABA` 构造另一跨服务命令，包含 server ID / node ID / handle，经 `MissionServerConnection` 发回。该响应类型和外部处理尚未展开。

## BornMonster：位置算法与登记

### 普通非负范围的候选位置

常量由 `position-constants.json` 核对：`10000.0`、`62831.854820251465`（约 `2π×10000`）、`0.5f`。在所读普通分支中：

```text
sampleOffset(width, height):
    if width == 0:
        return (0, 0)                  // 此分支也忽略 height
    if width != height and height != 0:
        dx = fmod(random(), width  * 10000) / 10000 - width  / 2
        dy = fmod(random(), height * 10000) / 10000 - height / 2
        return (dx, dy)
    angle  = fmod(random(), 62831.854820251465) / 10000
    radius = fmod(random(), width * 10000) / 10000
    return (cos(angle) * radius, sin(angle) * radius)

candidate = centerXY + sampleOffset(width, height)
validate candidate against node bounds, block data and dynamic/fake blocking
```

依据：形状条件 `0xA4DBE3–0xA4DC42`；矩形抽样 `0xA4E850–0xA4E943` 与 `0xA4DC77–0xA4DCCB`；圆形 `0xA4E788–0xA4E843`、`0xA4E950–0xA4E9C7`；固定点 `0xA4E5E8`。实际 `sincosf` 写入槽位与 XY 相加次序已核对。圆形使用线性随机半径，不能替换成均匀面积抽样的 `sqrt(U)` 并称为原算法。

边界、半格坐标/阻挡位与 `IsFakeBlock` 检查在 `0xA4DCF7–0xA4DE78`。非零范围的尝试编号从 1 开始，编号 `<=10` 的失败仍允许下一候选，编号 11 失败进入失败路径（`0xA4E5C8–0xA4E68B`）：普通分支最多 **11 个候选**。固定点直接使用结束编号，不按随机范围重复抽样。特殊天空塔标记路径有额外处理，本报告不合成其失败策略；负范围与浮点异常分支未恢复。

位置检查失败时不把怪物创建在阻挡点或玩家脚下。若连接存在、`report=true` 且 `handle!=-1`，`0xA4EA30–0xA4EA8F` 发送死亡报告，`reason=1`、`killer_id=0`，并带 point_index，随后返回 null。该报告是出生失败反馈，不是一次战斗死亡奖励。

### 实体与运行索引

模板按 ushort ID 查找（`0xA4DBC1`）。普通分支构造 `CBiology`；另有 `CDoor` 分支，不将门统一按普通怪处理。所读创建与登记路径包含：

1. 调用虚方法分配本次 actor ID，写 `mob+0x38`；绑定模板 `+0x688`。
2. 获取模板阵营、模型、AI 定义（`0xA4DEF9/0xA4DF0E/0xA4DF62`），保留 point_index。
3. 写当前坐标、返回/初始坐标字段和朝向；设置节点引用。
4. `0xA4E051` 调 `RegMonster`，`0xA4E07E` 加全服 actor ID 索引，`0xA4E12F` 调节点 `OnAddNewLife`。
5. `0xA4E482` 构造 `CAI`；关联掉落模板与技能列表；`0xA4E52D` 调 `OnAddNewLifeDone`。
6. `0xA4E4E2–0xA4E4FA` 按 report 参数决定 `mob+0x758` 保留 handle 还是写 `-1`，供后续死亡上报。该身份与运行 actor ID 分离。

虚表 `0x1132F80` 的 slot `+0x48/+0x50/+0x60/+0x78` 分别解析到 `OnAddNewLife@0xA48100`、`OnAddNewLifeDone@0xA55AD0`、`OnLeaveHere@0xA4B790`、`BroadCast@0xA47C30`，见 `node-vtables.json`。前两方法本批只确认调用与解析，未全量恢复出生通知细节。

`RegMonster` 要求实体非空、actor ID 按有符号值 `<-1`。内部 `node+0x1F8` 是 actor ID → biology 索引。类型 `11` 增加占格信息；模板 `IsZoneMonster` 为真则另外加入 `node+0x2E8` 并广播包含 actor / template / XY 的消息。其出生标记为 0，注销分支对应标记为 1。当前 Impact 线消息必须继续使用 .58 已确认编码，不能复制此旧端广播格式。

## 死亡上报、注销与外部刷新缺口

### 上报先于普通实体删除

B01 `CEventEradicateMonster::Execute` 的首次阶段：如果 `handle!=-1` 且 `MissionServerConnection` 存在，于 `0xD06867–0xD06952` 构造并发送报告。对象 vtable 与本批 `MonsterDieReport` 构造函数一致；不是仅凭函数名推断。

| 报告字段偏移 | 本批构造/消费证据 |
| --- | --- |
| `+0x22/+0x24` | server ID / node ID |
| `+0x28` | handle |
| `+0x2C` | reason |
| `+0x30` | killer ID |
| `+0x34` | point_index |

报告构造 `0xA59250` 及死亡事件具体写入共同支持上表。reason 的枚举全集尚未恢复。该事件的普通奖励后进入 `EradicateMonster`；Boss 可能保留尸体再延后清理，仍见 B01。不能假设跨服务生成点计数仅在对象析构时改变。

### 注销伪代码

```text
EradicateMonster(mob):
    end fighting / clear reciprocal target as applicable
    if node is not dummy:
        node.UnRegMonster(mob.actorId)
    erase global actor index
    remove seen relationships
    notify mob lifecycle; set removal marker
    node.OnLeaveHere(mob)
    release node reference; destroy mob

UnRegMonster(node, actorId):
    require signed actorId < -1
    entry = node.MobIDIndex.find(actorId)
    if absent: log assertion; return
    if entity type == 11:
        RemoveLifeSize(entity)
        if IsZoneMonster(template):
            erase node zone-monster index
            broadcast removal marker 1 with actor/template/XY
    if virtual predicate slot+0x130:
        erase node supplementary set at +0x318
    erase MobIDIndex entry
    decrement its index count at node+0x220
```

`0x949617` 调 `UnRegMonster`；全服索引、视野关系与引用清理在 `0x949536–0x949584`。注销函数 `0xA55971–0xA55992` 擦除 RB-tree 项并减少 `+0x220`。随后 `OnLeaveHere` 按实体虚谓词选择 `node+0xB0` 或 `node+0x90` 的 grid map 擦除实体，必要时继续节点 slot `+0x38` 通知；其实体标记 bit 1 会抑制该通知。未在这两个方法读到创建下一只怪或设置刷新时钟。

### 服务职责边界

在当前 ZoneServer 中，`CNC_ZM_MonsterServerMonsterDieReport::Execute@0x7D57A0` 为实际空实现；其他 MonsterServer 命令也存在空方法。它们不能作为外部服务真正消费者的算法。已经有跨服务发送和 incoming Reborn 实际调用证据，因此**外部刷新服务承担排期的判断有架构依据，但具体存活数、补充/重试/启停规则仍待打开对应模块验证**。本批依父任务边界停止在 ZoneServer，没有切换模块或读取未打开 IDB。

`ZoneServerRemoveRebornMonster@0x86D030` 的已读作用：从 RebornInfo 索引按来源范围筛选正 handle，再枚举匹配地图节点，为每个 handle 发送跨服务移除请求（`0x86D195–0x86D230`）；它没有直接执行 `UnRegMonster`。请求 `+0x2C` 参数及外部消费者未恢复，不能将这个入口总结为“把 Enabled 设 false 并取消所有 pending timers”。场景 `Event_RebornMonster` 宏的消费者本批未读，模式数 5/6/7/8 的启停含义仍不可据配置确认。

## 本地延迟出生：已恢复的召唤支路

`CEventDelayBornMonster` 的构造 xref 仅指向本模块 `CBiology::SummonMonster@0x93E350` 的 `0x93E506/0x93E5F7`，见 `die-and-delay-ctor-callers.json`。该事件不作为普通场景自动刷新计时器。

已确认算法：

```text
constructor:
    capture node reference, XY/Z, template and additional identities, amount
    retain node reference
    active = true
    event.deadline = base CUpdateEvent time + 500000 microseconds
    normalize seconds/microseconds

Execute:
    active = false
    if no node or amount <= 0: return
    for index in 0 .. amount-1:
        mob = BornMonster(handle=-1, center, width=height=0,
                          random direction, point_index=0, report=false)
        if mob is null: log as configured; return
        set mob flag bit 2
        if event.short_at_0x32 != -1:
            clear AI flags 0x19C/0x19D
            AI[0x114] = Timer.low32 + short_at_0x32
        continue target/boss ownership and drop linkage branches
```

`0xD0575F` 的 `500000` 与 `1000000` 规范化确认基础事件时间增加 **0.5 秒**；实际轮询到期执行器/调度延迟未展开。Execute `0xD0581D` 清 active，`0xD0582C` 检查 amount；`0xD05AB1–0xD05AB9` 按 amount 迭代。失败路径 `0xD05B77` 返回事件，不是自动重试这一数量。成功后还可将 mob 记入 boss 从属 ID 列表（`0xD05B19–0xD05B46`）。完整 summon 模板选择、战斗目标分支及销毁回调留后续，不把它们并成普通出生策略。

## 当前 Impact 数据与实现差距

本批先只读查询 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 `source_tables`、`source_layouts`、`field_dictionary`，输出 `current-source-metadata.json`。没有重新解包或建立并行运行资料源。

| 当前来源 | 布局 | 来源 SHA-256 |
| --- | --- | --- |
| `S002.ini` | biology 30 列/470 行，event 8 列/369 行，含 born_area、patrol 等分节 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| `C_Biology.ini` | V.11，71 列/27006 行 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| `C_Node.ini` | V.23，89 列/989 行 | `918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7` |

S002 实际 source 行 729/732 的 placement client_key 49/52 分别引用 biology 40338/20269，当前已确认的 XY 为 `(365.158,266.566)` / `(364.117,265.829)`。event 行 1315/1322 包含 `Event_If_Monster 49 3 0 → Event_RebornMonster 52 5 7` 与 `Event_If_Monster 52 3 0 → Event_RebornMonster 52 6 8`，本批从库重查在 `current-scene-example-rows.json`；文字列存在原始解码异常，命令串可读。

这些当前原文能证明引用关系和参数仍存在，不能证明模式含义或计时单位。字段字典中 S002 biology 第 1 列为 source_key，第 2–30 列仍标为 unverified；现有 .58 读取器证据支持模板/巡逻/XY 的有限映射，但字典尚未完整反映这些证据。后续应补同版本消费者证据和字典，而不是据 V15 的对象偏移直接给当前列命名。

实际 C# 调用与差距：

| 当前代码 | 已有功能 | 缺少的状态层 |
| --- | --- | --- |
| `Hosting/ZoneSession.cs:72` | 每个连接创建自己的 `ZoneSceneRuntime` | 按地图/线/实例共享的权威世界与运行实体集合 |
| `Persistence/ClientData/ClientSceneCatalog.cs:43–97` | 规范库读取模板 ID、XY、巡逻引用；保留全列 | 当前出生范围、数量、刷新、启停、失败策略的消费映射 |
| `Hosting/ZoneSceneRuntime.cs:34–49` | 每个 placement 建立一个本地条目与展示/交互信息 | 一个生成点到零/一/多运行实体的关系、每次出生生命周期 |
| `Domain/LocalSceneState.cs:45–59` | 固定分配 actor ID，entries 与 placement 对应 | 权威 Alive / Dying / Removed 状态、死亡提交身份、生成点关联 |
| `Domain/LocalSceneState.cs:73–111` | 巡逻插值、可见距离与上限、2 秒重新显示保护 | 权威出生/死亡/重生与玩家视图分别管理；死亡不因 observer 回来而复活 |
| `Hosting/ZoneSceneRuntime.cs:70–109` | 500ms 定时下发生成/移动/移除显示消息 | 生成器队列、碰撞位置采样、出生失败反馈、实体/AI 的注册注销 |

上述 2 秒是本地客户端淡出清理保护，500ms 是视野轮询策略，都不是官服刷新时间。现有常驻 entries 没有战斗 HP、死亡/奖励状态，也没有生成点存活数，因此不能在现有视野循环里直接“移除 actor，延迟后再 Spawn”来代替权威运行时。

### C# 适配接口建议（设计，未实现）

保留现有 `ClientSceneCatalog` / `ClientResourceCatalog` 读取和 `SceneEntityPackets` 当前版本编码。普通路径可拆成：

- `SceneWorld`：按地图/线/实例拥有权威 actor 索引、位置 grid 与生命周期；ZoneSession 只订阅自己的可见视图。
- `SpawnDefinitionCatalog`：从当前规范库返回有来源定位的 placement client_key、模板 client_id、已验证的位置/范围/模式参数；未知项不隐式解释。
- `SpawnRequest` / `SpawnOutcome`：独立 `SpawnHandle`、`PointIndex`、actor ID；成功/失败结果提供排期服务，不把 actor ID 或数据库自增 ID 当生成点身份。
- `SpawnPositionSampler` / `ISceneCollision`：实现本批普通候选算法和验证；当前范围/碰撞资料未映射前标明本地策略，不能以出生点附近随机偏移替代地图数据。
- `ActorLifecycle`：出生登记、死亡结算、可见关系清理和权威注销串行提交；一次死亡报告/奖励使用幂等身份。视野移除不改变 Alive 或生成点计数。
- `SpawnScheduler`：保留生成点 enabled、待出生项、活实体集合、失败与重试等设计位置；这些是所需接口，不是已恢复 V15 的具体调度算法。本地先行规则应单独标记并配置，等待外部消费者确认。

不要求拆分成和旧端一样的多个进程；C# 可以用同进程模块承担跨服务边界。需要保留职责与状态分离，不复制旧端通信编号、ushort 宽度或对象内存偏移。

## 剩余消费者与完成状态

本批状态：**V15 ZoneServer 普通出生/上报/注销已确认；普通自动补充与刷新时钟未恢复；Impact 新字段映射、本地接入、实机验收未做。**

具体后续入口：

1. 外部 `MonsterServerMonsterDieReport`、Reborn/Remove/Set 命令实际 Execute：生成点存活计数、等待与失败补充、取消及启停。
2. `CBiologyDBO::GetAllRebornMonsterInfo@0x880FA0` 与字段写入者：RebornInfo 的数量、等待、范围、附加效果与当前 scene biology 对应关系。
3. `Event_RebornMonster` 等宏消费者：模式 5/6/7/8、选择集合与实例作用域，不能只读宏配置。
4. `OnAddNewLife@0xA48100` / `OnAddNewLifeDone@0xA55AD0` / 节点通知 slot `+0x38`：视野登记、广播、出生动作与删除完整行为。
5. `CMonsterGroupBoss` / Slave、完整 `SummonMonster`、特殊节点附加出生分支：从属死亡、群体数量、Boss 召唤与副本事件；不混入普通生成器。

本报告未修改共享进度表或工程。文档格式检查不代表上述待接入算法已通过真实客户端测试。
