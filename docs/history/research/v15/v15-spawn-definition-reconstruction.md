# V15 生成点定义与实体寿命消费者（B03）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](v15-mission-scene-events-b21-20261009.md)、[数量/补刷](v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

日期：2026-10-08。仅研究授权的参考 ZoneServer；未执行旧端，未改服务端源码、数据库、IDB 或运行服务。

**已确认：**`CBiologyDBO::GetAllRebornMonsterInfo` 从场景文件读取生成点定义；普通 V8 行的第 4/5 列分别写入 `info+0x6/+0x8`，二进制日志明确命名为 `MaxAmount/RebornSeconds`。第 13 列写入另一字段 `info+0x44`，正值在出生后转换为 AI 的存活期限；到期进入 `KilledBy(null, false, 0)` 死亡链。

**尚未恢复：**生成点最大存活数的实际限制、死亡后如何补充、刷新等待的起算点与重试策略。定义读取器没有实现这些排期。实体寿命与刷新等待必须作为两个状态处理，不能把 `AI+0x114` 当普通重生时钟。

## 样本与证据范围

| 项目 | 身份 |
| --- | --- |
| 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip` |
| ZIP SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 模块 / image base | `ZoneServer`，ELF64，`0x400000` |
| 模块 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact `game.bin` | `18.0.1.58`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

本批先执行 `uv run --frozen task ida:check -- --port 13338`，再通过项目 `ida:read` 显式访问 `http://127.0.0.1:13338/mcp`。`input-identity.json` 独立核对模块、base 和完整哈希。包作者标注的 V15.001.01.16 仍非模块内独立版本证明；以下地址、偏移、字段宽度仅属于该参考样本。

本批 raw 根目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-03/spawn-definition/`。
`response-integrity.json` 保存 20 份 MCP 响应的 SHA-256、大小、错误与 `_meta`；均未出现 `output_truncated`。
反编译失败原样保留：读取器在 `0x88222D`、AI Update 在 `0xA79202`、时间更新在 `0xD1AD82`。
结论由同端点分页汇编补证，没有修改类型或跳过 MCP。

读取器共 1052 条指令，本批读取前 700 条及少量关联窗口，覆盖普通标量、版本分支、列表和索引赋值。
AI Update 读取前 350 条及到期、虚调用目标等小窗口，未宣称恢复其全部 AI 分支。

| 消费者 | VA | RVA | 主要 raw |
| --- | --- | --- | --- |
| `CBiologyDBO::GetAllRebornMonsterInfo` | `0x880FA0` | `0x480FA0` | `loader-asm-000/175/350/525.json` |
| `CGameData::GetAllNodes`，已核对虚调用目标 | `0xC23030` | `0x823030` | `deadline-virtual-target-and-loader-log.json` |
| `CGameData::QueryBiology`，已核对虚调用目标 | `0xC243F0` | `0x8243F0` | 同上 |
| `CNC_ZM_ZoneServerRebornMonster::Execute` | `0x8233C0` | `0x4233C0` | `time-source-and-born-deadline-proof.json`；B02 出生报告 |
| `CAI::CAI` | `0xA744E0` | `0x6744E0` | `ai-deadline-init-and-loader-version-default.json`、`time-source-and-born-deadline-proof.json` |
| `CAI::Update` | `0xA78990` | `0x678990` | `ai-update-asm-000/175.json`、`ai-deadline-special-branches.json` |
| `CPlayerFactory::LifeEntityCanDo` | `0x573CA0` | `0x173CA0` | `life-entity-can-do-wrapper.json` |
| `CBiology::KilledBy`，已核对虚调用目标 | `0x940280` | `0x540280` | `deadline-virtual-target-and-loader-log.json`；B01 死亡报告 |
| `ICurrentTime::Update` | `0xD1AD00` | `0x91AD00` | `time-source-and-born-deadline-proof.json` |

本报告延续[B02 出生与刷新边界](v15-monster-spawn-reconstruction.md)，不重复固定点、矩形/圆形位置抽样与索引注销。
死亡后续见[B01 死亡结算](v15-death-loot-reconstruction.md)。

## 定义读取：来源、身份与筛选

`GetAllRebornMonsterInfo` 通过 GameData 虚表 `+0x70` 获取节点集合，读取节点 `+0x8` 的 short 地图 ID 与 `+0x50` 的场景名称，拼成 `..//Data//scene//%s.ini` 并只读打开（`0x88105A/0x88106C`）。空场景名称或不能打开的文件跳过。

版本变量默认 1；`[globe_data]` 按逗号拆分，第四项以 `V` 开头时，将后缀交给 `Atoi` 作为版本（`0x8817AC`、`0x881980–0x8819C1`）。生物定义来自 `[biology]` 或 `[reborn_monsters]`，不是独立关系数据库查询。

行的第二列转为 V15 ushort 模板 ID，经 GameData 虚表 `+0x288` 查询模板（`0x88118B`）。模板缺失或 `CanBorn(CGlobalInfoLocate)` 不满足时跳过；另有 `RDLimit/IsRdLimit` 筛选。模板的限制规则没有在本批展开，不能据此定义当前 Impact 的地区或活动条件。

通过筛选后分配 `0xA0` 字节的 `CRebornMonsterInfo`：

```text
map16       = 节点地图 ID 的低 16 位
placement16 = Atoi(col1) 的低 16 位
patrol16    = Atoi(col3) 的低 16 位
info.handle = (map16 << 16) | placement16
info.patrolKey = (map16 << 16) | patrol16
info.patrol = ZoneServer 巡逻索引中对应指针，未找到则 null
info.field18 = 0
info.field1c = 0
填入以下版本对应字段与列表
ZoneServer 的 RebornInfo 索引[info.handle] = info
```

身份写入见 `0x881223/0x881260`，巡逻指针写入/置空见 `0x8812E6/0x8819E8`，索引插入/赋值见 `0x88166F/0x881674`。既有相同 key 的索引值也可被赋值；没有读到“发现重复即拒绝”校验。

生成点 handle、模板 ID、每次出生的运行 actor ID 仍是三种身份。V15 的 16 位打包是本样本的索引契约，不能直接作为当前 C# 或 Impact 高位模板 ID 的字段宽度。

## 普通完整 V8 行的字段契约

下表列号为逗号拆分后的 **1 起算**，适用于字段齐全的普通 V8 行。赋值偏移以 `CRebornMonsterInfo` 对象起点为准。
名称只在日志或消费者足够明确时使用；读到整数赋值不等于已知该整数的业务枚举。

| 源列 | 目标偏移 / 存储 | 本批证据与语义边界 |
| --- | --- | --- |
| 1 | `+0x0` int32，地图/placement 打包 | 生成点 handle；`0x881223` |
| 2 | `+0x4` ushort | 生物模板 ID；`0x88122D` |
| 3 | `+0x20` int32，另查 `+0x28` 指针 | 地图/巡逻 key 与指针；`0x881260/0x8812E6` |
| 4 | `+0x6` signed short | **MaxAmount**；`0x8812FB`，日志明确命名，数量限制消费者未读 |
| 5 | `+0x8` int32 | **RebornSeconds**；`0x881310`，日志明确命名，实际排期消费者未读 |
| 6 | `+0xC` float | X；`0x881338` |
| 7 | `+0x10` float | Y；`0x881352` |
| 8 | `+0x14` float | Z 偏移；仅版本 `>4` 读取，`0x881A50` |
| 9 | `+0x30` float | 朝向；`0x8813E4` |
| 10 | `+0x34` int32 | 原值，未恢复业务消费者；`0x8813F2` |
| 11 | `+0x38` int32 | 原值，未恢复业务消费者；`0x88140E` |
| 12 | `+0x40` int32 | 原值，未恢复业务消费者；`0x881427` |
| 13 | `+0x44` int32 | **实体存活期限秒数**，正值在出生时使用；`0x881440`，详见下一节 |
| 14 | `+0x48` byte | `Atoi(col14) != 0`；业务含义未恢复，`0x881460` |
| 15、16 | 本普通分支未读 | 不根据当前 `M001` 文本补造生成规则 |
| 17 | `+0x4C` int32 | 原值；`0x881479` |
| 18 | `+0x50` int32 | 仅版本 `>5` 读取；`0x88149A` |
| 19 | `+0x54` int32 | 原值；`0x8814B6` |
| 20 | `+0x58` int32 | 原值；`0x8814CE` |
| 21 | `+0x5C` short | 原值；`0x8814E6` |
| 22 | `+0x60` int32 | 原值；`0x8814FF` |
| 23–26 | `+0x68` 的 ushort vector | 每项 `Atoi` 后取低 16 位，非零才加入；用途未恢复 |
| 27 | `+0x3C` int32 | `0x8815FB`；AI 构造读取它后写 `AI+0x33`，后续意义未恢复 |
| 28 | `+0x80` 的 int32 vector | 版本 `>3` 时按分号拆分再 `Atoi`，此处未读到统一过滤零值 |
| 29 | `+0x98` int32 | 版本 `>3` 分支；`0x881B95`，用途未恢复 |
| 30 | `+0x9C` int32 | 仅版本 `>7`；`0x881C17`，用途未恢复 |

`0x11013C0` 的日志字串为 `GetAllRebornMonsterInfo[DB]:Handle=%d,MonsterTID=%hd,MaxAmount=%hd,RebornSeconds=%d,value=%d,%p`。
`0x8816B4–0x8816CB` 的调用参数分别读取 `+0x8/+0x6/+0x4/+0x0`，因此第 4/5 列的名称来自代码证据，不只是对配置数字的猜测。
原始字串、虚表和寄存器别名核对保存在 `deadline-virtual-target-and-loader-log.json`。

版本 `<=4` 不读第 8 列的 Z，后续列移位；版本 `>5` 再插入 `+0x50` 的列。
列表尾部另有源字段数检查。短行跳过列表项时的计数路径与完整行不同，不能把上表用于任意不完整旧文件。
本批没有完整恢复所有历史版本的缺省值或坏行处理；当前解析器应先校验版本与字段数，再进入相应适配。

读取器初始化的 `+0x18/+0x1C` 均为零（`0x88121C/0x881226`），普通行未给它们赋出生范围。
B02 出生命令的 width/height 是命令 `+0x38/+0x3C`，不能把 source 第 8/9 列改名为出生范围。
以上向量、布尔和其他整数的赋值已确认，但尚无足够消费者证据将它们称为波次、从属怪、刷新模式或事件条件。

## 第 13 列：出生后的寿命与到期死亡

### 写入者与真实时间单位

在 `CNC_ZM_ZoneServerRebornMonster::Execute` 的成功出生分支，`0x8234BC–0x8234F0`：

```text
if info.field44 > 0:
    monster.flags7c4 |= 0x02
    ai = monster.ai360
    ai.byte19c = 0
    ai.byte19d = 0
    ai.deadline114 = int32(low32(Timer.tv_sec) + info.field44)
```

`ICurrentTime::Update` 在 `0xD1AD28` 将 `Timer` 直接传给 `gettimeofday`，其 `+0` 为秒、`+8` 为微秒。
写入者对 `Timer+0` 做 32 位加法；到期消费者将 `AI+0x114` sign-extend 后与 64 位 `Timer.tv_sec` 比较。
因此本分支单位确为 **墙上时间的整秒**，不是 AI 帧数、100ms tick 或出生延迟。
`DelayByFrames(1)` 是随后 AI 事件的帧调度，不能解释成一秒的寿命或刷新间隔。

AI 构造中也写 `deadline114 = low32(now.tv_sec) + 0x278D00`（2,592,000 秒，即 30 天；`0xA74A0A/0xA74A0F`）。
这是字段缺省值，期限检查还有类型、状态和标志门槛，不能据此断言全部普通怪一定 30 天死亡。

### 普通类型分支的算法

已读到实体虚调用 `+0x10` 返回 `11` 的分支（`0xA78C32`）。代码可表达为：

```text
// 省略此前 AI 更新门槛、其他类型与特殊状态
if entityTypeQuery() == 11:
    checkDeadline = ((monster.flags7c4 & 0x02) != 0
                     and (monster.flags104 & 0x04) == 0)
                    or ai.byte19c != 0
    if checkDeadline and int64(int32(ai.deadline114)) < now.tv_sec:
        if PlayerFactory.LifeEntityCanDo(monster, action=0, out reason):
            AIUpdateEvent.DelayByFrames(1)
            AI.BroadCastMove(monster.currentPosition)
            monster.KilledBy(killer=null, flag=false, value=0)
            return 此次 AI 更新
    继续当前消息 / FSM 更新
```

门槛见 `0xA78C3B–0xA78C65` 与 `0xA78E90–0xA78E97`，到期 permission 见 `0xA78F30–0xA78F52`，死亡调用见 `0xA78E50–0xA78E84`。
`LifeEntityCanDo` 的 19 字节包装转到 `CStateController::CanDo(entity+0x110, action, reason)`；本批未给 `action=0` 的枚举值强行赋业务名称。
permission 失败时仍走消息/FSM，未读到清除 deadline 的操作。

`CBiology` 虚表 VA `0x11212A0` 按 vptr 起点核对 `+0x170` 为 `KilledBy@0x940280`；实际调用将 `rsi/edx/ecx` 全部置零，符合 `KilledBy(ILifeEntity*, bool, int)` 的 `null/false/0`。
这会进入已有死亡与后续清理链，**没有在本到期分支直接补刷一只怪，也没有直接抹除内存实体**。

期限比较严格为 `deadline < now.tv_sec`；相等时该检查尚未到期。整秒精度和实际 AI 事件运行时刻共同影响触发时刻，未恢复统一轮询周期。
此旧 32 位期限算法也不应直接决定新的 C# 时间类型或当前协议宽度。

### 保留的特殊路径

- `AI+0x19D != 0` 时，在 `0xA78A5C–0xA78A66` 检查同一期限，permission 后也进入上述死亡动作；该标志的完整生产者/模式含义未恢复。
- `IsNPC` 路径经 `0xA79108–0xA79155` 进入相同 permission 与 `KilledBy`；虚表 `+0x130` 已核对为 `IsNPC@0x94AB30`。其他前置筛选未完整恢复，不能推广到全部 NPC。
- `flags7c4` 的 `0x20` 另使用 `AI+0x100/+0x108` 与公式参数 `+0x148` 计算时间，含微秒归一化与比较。用途及配置映射尚未恢复，本报告不将它命名为普通刷新模式。

`ai-born-deadline-accesses.json` 的名称/偏移搜索还命中过其他对象 `+0x114` 和栈 `rsp+0x114`；这些不是本 AI 时钟。结论以实际写入者与分支读取为准。

## 当前 Impact 资料：已能对应的形状与未验证语义

先只读规范数据库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 `source_tables/source_layouts/field_dictionary` 与场景行。
本批查询脚本、结果在 `current_metadata.py`、`current-source-and-field-probe.json`；没有另建长期运行 CSV/JSON 数据源。

| 当前来源 | 版本 / 记录数 | 完整源表 SHA-256 |
| --- | --- | --- |
| `S002.ini`，resource hash `24679f16d884470a` | `[globe_data]` 声明 V8；场景总 1580 行 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| `C_Biology.ini`，resource hash `ff79b814adfad478` | V.11 / 27,006 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| `C_Node.ini`，resource hash `effc657538a4d43b` | V.23 / 989 | `918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7` |

S002 的 `[globe_data]` 源行 1 为 `S002.fsm,896,896,V8,S002.smp,`。两个实际完整 30 列行：

| 原始 client_key / 源行 | 模板 / 巡逻 | col4 | col5 | col13 | 依据 V15 契约的候选解释 |
| --- | --- | --- | --- | --- | --- |
| `49` / 729 | `40338` / `20` | 1 | 5 | 0 | MaxAmount=1、刷新参数=5 秒、未要求正值限时死亡 |
| `52` / 732 | `20269` / `25` | 1 | 3600 | 5 | MaxAmount=1、刷新参数=3600 秒、出生后寿命=5 秒 |

这是**当前原值已确认、跨版本语义待验证**的映射候选。当前 S002 的字段字典第 1 列为源 key，第 2–30 列仍未全部建立语义证据；V8 与 30 列形状一致不等于已读取当前 `game.bin` 的刷新/寿命消费者。
示例的 col10 为 601/701，不能只凭数值把它们认作已经完成解码的事件 ID。
按来源名查询未找到 `reborn/generator` 命名表，也不能据此宣布当前客户端没有其他生成资料。

后续实现应复用 `ClientResourceCatalog` / `ClientSceneCatalog`，按 scene 与原始 `client_key/client_id` 读取完整源字段；自增行 ID `869/872` 不是上述 placement ID。
当前字段需经规定的 Impact MCP 13336 读取实际消费者后再补证据入库，本次未改字典。

## 场景宏与外部刷新边界

对 `Event_RebornMonster/Event_If_Monster` 的字符串与相关函数名做了有限查询，`scene-macro-strings.json` 返回 0 项；函数查询没有定位到实际场景宏消费者。
查到的 `TC_SetRebornMonster@0x902720`、`TC_SetRebornMonsterDetail@0x91ADE0`、`TC_RemoveRebornMonster@0x90A620`、`TC_ReloadRebornMonster@0x90AC70` 是控制命令名称，不能直接当作副本宏入口证据。

B02 已确认死亡报告向独立服务发送生成点 handle，Zone 中部分相关跨服务 Execute 是空入口；本批只补到了 Zone 的定义读取与寿命消费。
**不能由搜索未命中推导全部场景宏都在外部服务。**本会话没有打开独立 MonsterServer/其他事件服务，生成点存活计数、死亡报告消费与刷新排期停在边界，不切换或关闭现有 IDB。

## 可复用的 C# 契约与下一消费者

以下为待适配接口设计，不是已提交的新功能：

1. `SpawnDefinition` 维护原始地图/placement key、模板、巡逻、位置、朝向，另存 `MaxAmount/RebornSeconds/TimedLifetimeSeconds` 的映射状态与来源版本。未知整数/列表保留来源字段，不先构造枚举。
2. 生成点调度状态与运行 actor 状态分开。前者需要活体集合、补充计划、启停与失败状态；这些算法仍待外部消费者恢复。不能只凭 `RebornSeconds` 就决定“死亡后固定等待 N 秒”。
3. `ActorLifetime` 属于已出生实体；正值期限经统一 authority 进入 permission 与死亡链，复用奖励、注销、可见关系清理，避免绕过它们直接删除。C# 可选的时间表示/时钟策略需明确为本地设计，不称为 V15 原算法。
4. 场景视野重入与生成点补充分别处理，保持[B02 当前实现差距](v15-monster-spawn-reconstruction.md)的共享世界/连接兴趣层区分。既有只读目录和 SQLite 事务无需推翻。

下一批优先读取独立生成服务的 `MaxAmount/RebornSeconds` 实际消费者：创建成功/失败、死亡报告、存活数量与计划更新，然后再恢复场景宏如何改变这些状态。
本批剩余 Zone 消费者为未命名字段、两组列表、`AI+0x33`、特殊期限标志及 `0x20` 时间分支；不能将这些未读路径补写为已经支持的副本波次或刷新模式。
