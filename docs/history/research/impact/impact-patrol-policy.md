# Impact 场景巡逻资料与本地策略边界

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09，B08。**已确认的 mode3 消费者用于查找生物位置及玩家地图导航，
不构成怪物按资料顺序循环巡逻的证明。** 当前本地读点未将末尾模式号误当坐标，
但顺序循环、统一速率和所有有路线存活实体的自动推进仍为本地策略。

## 样本、资料与验证

模块 `game.bin`，Impact `18.0.1.58`，基址 `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本轮 `uv run --frozen task ida:check` 通过，显式项目 MCP 端点为
`http://127.0.0.1:13336/mcp`；随后 identity 查询核对完整哈希与基址。
3 个 job 共 8 项只读查询，均成功；未改 IDB、业务代码、运行状态或 SQLite。

先通过 `mode=ro` 查询规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的
`source_tables`、`source_layouts`、`field_dictionary` 和原始场景行。
`S002.ini` 为 source_id193，资源键 `24679f16d884470a`，原文 SHA-256：
`7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。
其 `mob_patrol_mode` 分节有 455 行、115 列，`biology` 有 470 行、30 列。
这里的 source_id 是库内主键，具体布置和巡逻仍按原始 client_key 关联。
巡逻字段字典当前仅保留原始序号，除 source_key 外仍标 unverified；本轮未更新它。

`C_Biology.ini` 为 source_id17、V.11、71 列、27,006 行，原文 SHA-256：
`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。
以下执行语义仅来自当前 Impact 消费链；没有引用 V15 的模式或时间单位。

| 函数 VA | RVA | 本轮用途 |
| --- | --- | --- |
| `0x1411FDDF0` | `0x11FDDF0` | mob_patrol_mode 读取器，复用已归档代码并补点结构汇编 |
| `0x1403C0650` | `0x3C0650` | 比较布置距离、随机选可用点、输出位置 |
| `0x1403C5C70` | `0x3C5C70` | 生物位置查找与布置XY回退 |
| `0x1403D7160` | `0x3D7160` | 玩家查位、调用导航、ZoneMapUI事件313 |
| `0x1403C63E0` | `0x3C63E0` | 玩家地图导航状态与路径候选消费，部分上下文 |
| `0x1403CB020` | `0x3CB020` | 用同一查位结果构建玩家的地图相关列表 |

## 读取布局：没有独立 point count 字段

`0x1411FDDF0` 先读取列1为整数记录键，在 scene+224 的 map 登记该键。
随后固定循环 16 次，再读末尾模式和字符串。
当前 V5 布局每槽为 6 个 float32 加 1 个整数；槽序号 i 从0到15：

| 原列 | 读取／写入 | 已确认语义或缺口 |
| --- | --- | --- |
| `2+7i` | float32 → point+0，写入 `0x1411FDF74` | 本查位路径的绝对X |
| `3+7i` | float32 → point+4，写入 `0x1411FDF7D` | 本查位路径的绝对Y |
| `4+7i` | V>=5 才读至临时+8，调用 `0x1411FDEF7` | 后续 point 写入没有复制+8，不能登记为高度 |
| `5+7i` | float32 → point+12，写入 `0x1411FDF87` | 未读到消费者，不能称秒数、时长或等待 |
| `6+7i` | float32 → point+16，写入 `0x1411FDF91` | 查位时仅以非零筛选；不是已证实概率权重 |
| `7+7i` | float32 → point+20，写入 `0x1411FDF9B` | 语义与单位未知 |
| `8+7i` | V>=2 才读整数 → point+24，写入 `0x1411FDFA3` | 语义与单位未知 |
| 114 | 整数 → record+32，写入 `0x1411FE004` | 模式值；已读查位分支只在值3时选点 |
| 115 | 字符串 → record+40，调用 `0x1411FDFFF` | 未恢复其消费者 |

点结构分配 28 字节。读取器在 `0x1411FDF45..0x1411FDF57` 仅当
`X>0 || Y>0` 才加入指针vector；因此 point count 是该vector的实际长度，
最多16，不是从某个标量列读出。第3个float的临时读取与未写入由本轮汇编交叉确认，
仅说明这条结构写入缺少它，不推断其它版本或服务端如何使用该原列。

## mode3实际选择算法：随机查位，不是顺序循环

完整的 `0x1403C0650` 以当前 actor 位置 P 和 biology 布置 entry+20/+24 的 XY
先计算 float32 距离量：

```text
d = (P.x - placement.x)^2 + (P.y - placement.y)^2 + P.z^2
if d >= suppliedBestDistance: return false

record = scene.patrolMap[placement.patrolKey]
if record exists and record.mode == 3:
    candidates = copy(record.parsedPointPointers)
    if candidates.count > 1:
        repeat:
            j = rand() % candidates.count
            point = candidates[j]
            remove this pointer from candidates
            if point.float16 != 0: break
        until candidates empty
        if an eligible point was selected:
            outputXY = point.XY
            d = (P.x - outputXY.x)^2 + (P.y - outputXY.y)^2 + P.z^2

suppliedBestDistance = d
return true
```

调用中的 `P.z^2` 是代码实际行为，未将其改写为通常的二维距离或推测的地面高度差。
最初比较的是布置坐标距离；选点后更新距离，没有在此处再次筛选是否比原 best 更近。
record缺失、模式非3、解析点数不足、所有gate为0，都可保持输出XY未写而仍返回true。
上层 `0x1403C5C70` 在输出XY均为0时，从所选布置 entry+20/+24 回退。
因此不能用返回true等同“巡逻点已找到”或“生物应开始移动”。

本轮汇编 `0x1403C0800..0x1403C0847` 实际执行 rand、除以剩余指针个数取余、
移除该候选，再测试 point+16。它没有把该float的大小乘到随机阈值，也未累计权重。
应描述为**对记录槽进行取余随机抽取，再按非零gate过滤**；不保证无取余偏差。
重复坐标槽仍是不同指针，可能重复占用候选份额。此路径没有 `Distinct`。

**计数边界更正**：客户端要求的是两个以上已解析XY槽，再寻找至少一个gate非零槽，
不是“至少两个gate非零槽”，更不是两个不同XY。
本地 `ReadPoints` 要求两个不同且gate非零的点，是循环路线的额外策略。

## 绝对XY、关联与玩家导航链

`0x1403C084B/0x1403C0858` 直接把 point+0 的float写到输出X，
`0x1403C085C/0x1403C0861` 直接写输出Y；`0x1403C0871/0x1403C087B`
随后把它们从 actor 世界坐标相减。没有在已读路径加上布置中心或玩家出生点。
这确认**本查位路径把槽XY当绝对坐标**，不称所有未知模式的服务端解释已确认。

场景 biology 原列2写 entry+4并用于查 `C_Biology` 原ID；原列3写 entry+8，
`0x1403C06E8` 用它查 scene+224 的 patrol map。这条键关联可继续保留。
是否生成、是否启用AI、战斗后是否回巢、事件如何换路线均未由该关联决定。
特别是 biology 原列14仍不能据本轮命名为初始生成开关。

本轮 `anchored-xrefs` 返回 `0x1403C0650` 的3条直接代码xref，
全部在 `0x1403C5C70` 的 `0x1403C5F39/0x1403C60A4/0x1403C6211`。
另3条非代码xref是异常函数表，不作为业务调用。
上层查位可能按具体生物定义、关联列表或定义字段选择布置；这些选择不等同怪物AI调度。
至少一条普通链已经闭合：

```text
player 0x1403D7160
    -> 0x1403C5C70 : query biology/map location
        -> 0x1403C0650 : placement / mode3 point choice
    -> 0x1403C63E0 : player's map navigation state
    -> ZoneMapUI event313 : map ID and XY
```

`0x1403D7224/0x1403D72AD` 查询位置，`0x1403D72F5/0x1403D7356` 调导航，
`0x1403D732F/0x1403D7389` 发送 ZoneMapUI事件313。
`0x1403C63E0` 本轮选读上下文还在 `0x1403C65F2` 发同类地图UI事件，
`0x1403C6622` 将输入XY加入全局路径候选，并有跨地图／传送位置查询。
它使用玩家对象及其+2768组件；不能把这条玩家导航路径改称怪物自行运动消费者。
其后路径辅助、最终玩家移动提交未全量恢复；本轮也没有找到巡逻记录直接进入
生物 `S44113` 运动命令的连接。该消息本身的速率／坐标消费仍见
[场景实体协议](../../snapshots/20261016/protocols/scene-entities.md)。

**模式0/1/2/4的结论仅为：当前已读查位函数不使用它们的候选点，依上层回退。**
这不能证明这些模式的怪物静止，也不能证明可以按mode3方式随机或循环移动。
等待、时长、速率单位没有恢复；不能把原列5的示例值2直接变成等待2秒。

## S002资料例子与当前实现差异

统计来自当前规范库，具体行保留在 `point-data-summary.json`，并非新的运行数据源：

| 原模式 | 巡逻记录数 | 引用它的biology行数 | 当前ReadPoints可形成的候选循环数 |
| --- | ---: | ---: | ---: |
| 0 | 4 | 4 | 0 |
| 1 | 20 | 20 | 0 |
| 2 | 293 | 292 | 0 |
| 3 | 111 | 111 | 70 |
| 4 | 27 | 27 | 0 |
| 缺巡逻记录 | — | 16 | 0 |

mode3的111条中41条只有一个已解析点，故不进入本地循环。
这是全体原biology行的引用统计，含之后因缺模板等原因不进入本地场景的行，
不是最终生成或可攻击实例计数。

跳跳兔 `C_Biology` 原ID40323 的布置key29（source_row711）引用patrol key2
（source_row247），固定XY为 `(384.952,362.236)`，模式3、5个解析且可用点。
其前两槽为 `(365.3,366.909,0,2,1,0,0)`、
`(363.528,351.735,0,2,1,0,0)`；X/Y在客户端以float32保存。
布置key59/60/211分别引用patrol32/3/210，同为5点模式3。
兔老大原ID41071的布置key200（source_row872）引用patrol199（source_row414），
模式0、4个解析槽但仅1个gate非零；当前ReadPoints保持静态，官服AI行为仍未知。

当前源码可保留的部分：

- `ClientSceneCatalog.cs` 按原始键关联资料，保留全部字段，检查歧义与版本哈希。
- `LocalScenePatrol.cs:21..29` 使用115列、末尾mode3、每槽7列及正确的XY/gate位置，
  没有把末尾mode或槽整数列误读成坐标。
- `ShouldSendMovement` 与共享时钟、位置快照及原生运动codec的职责可继续保留。

当前实现不能视为客户端／官服巡逻算法的部分：

- `LocalScenePatrol.cs:31..32` 去重并要求两个不同可用点，区别于查位消费者的槽计数门槛。
  B07基线第18行注释“至少两个eligible槽”也不是该客户端门槛的精确描述。
  B08归档已更正该注释并注明玩家查位用途，本地去重与循环门槛未改变。
- `LocalScenePatrolPosition.cs` 先走固定落点到首点，再按原序闭环、按距离插值。
  客户端查位随机选一个候选，两者用途不同。
- `SharedSceneInstance.cs:250..255` 对所有有placement的存活实体按
  `elapsed.TotalSeconds * policy.PatrolSpeed` 自动推进，没有事件启停、候选等待、
  怪物／NPC状态或追击后回巢条件。
- `ZoneSceneRuntime.CreateSharedScene` 对所有符合模型等过滤的布置提供候选点，
  没有从本轮证据确认“初始应该行走”的服务端状态。

## 接入建议与未读入口

本轮可确认并复用的是槽读取布局、绝对XY查位、原始键关联以及mode3的随机候选查位规则。
不要据此把随机选点替换成本地怪物AI，或登记循环、等待2秒为官方行为。
如继续提供当前顺序循环，应明确标为本地场景演示策略，并和将来AI状态机分开。
将来恢复服务端巡逻应保留原始模式、槽序与未知成员，不靠去重后的XY丢弃候选信息。

必要后续补证按职责区分：

1. 当前静态资料的其它模式消费者及 point+12/+20/+24、record+40 的实际读取者。
   目前没有证明其时间单位；无需重读mode3和gate。
2. 怪物实际AI启停、选择下一点、等待、战斗中断／回巢等执行链，可参考用户授权V15逻辑，
   但仍需当前资料字段映射，不能将旧列直接登记为Impact语义。
3. 当前 biology生成／事件启停条件独立恢复；原列14不由本轮直接确认。

## 证据覆盖与归档

原始目录：
`work/exports/18.0.1.58_21b311448cd9/scene-placement-20261009/patrol/`。
`evidence-final.json` 索引3个job／8项实际查询、哈希和复用源；
`db-context.json` 保存只读来源、字典及S002原行；`point-data-summary.json` 为离线统计。
这些文件只供研究，不参与服务端运行查询。

- 复用 `scene-roster-patrol-reader.json`：190/200行，尾部10行未读；
  读取、结构写入、mode和map登记均在已有范围，本轮补关键56条汇编。
- 复用 `scene-roster-patrol-consumer.json`：136/136行完整。
  本轮 `point-structure-and-selection-asm.json` 再补随机选择47条及上层回退21条汇编。
- `0x1403C5C70` 的复用首210/377行和另一份166/371尾页依VA核对，
  两次生成的伪代码行总数不同，不声称按行号拼成同一次完整反编译。
  模式候选、随机布置、回退出口的关键VA均已覆盖。
- 复用 `scene-roster-biology-map-consumer.json`：`0x1403D7160` 73/73行完整。
- 新 `player-navigation-consumer.json`：`0x1403C63E0` 只取0..209/948行；
  `player-navigation-coordinate-contexts.json` 是948行中的243行定向上下文，
  全匹配及全ctree调用条目返回，不称整个导航函数已恢复。
- 新 `biology-location-player-consumer.json`：`0x1403CB020` 84/84行完整。
- `anchored-xrefs.json`、`navigation-callers.json` 的指定目标xref均全量返回；
  它们不证明间接调用或全局所有未知读者都已排除。

8项新响应无错误、无全局 output_truncated；分页和选择性上下文单独记覆盖范围。
MCP窗口已释放，未新增全库扫描或继续扩批。
