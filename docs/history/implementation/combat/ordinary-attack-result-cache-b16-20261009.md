# 当前普通命中共用属性结果缓存：B16

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](four-request-chain-b23-20261009.md)及[B28战斗修复](combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。当前 **S45144 的 wire reader、目标属性更新、按来源建立的命中结果缓存及两条消费路径已闭合**；新增独立编解码。普通 S219 的 amount 生产资格、动作与结果关联、Field40 的完整业务分类、普通 flags 的选择仍未闭合。本批没有开启自动攻击或自动扣血。

## 样本和范围

Impact `18.0.1.58`，实际模块 `game.bin`，base `0x140000000`，完整 SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
开始前阅读 README、layout、参考政策、[起手/模型命中链](melee-action-presentation-20261009.md)与[普通技能结果](../../snapshots/20261016/protocols/ordinary-skill-results.md)，执行默认 `uv run --frozen task ida:check`，再经 13336 MCP 核实模块、基址、完整输入哈希。仅沿实际缓存池、桥接 singleton 和虚槽引用分析，没有重新扫描 RMI 全表。

规范资料库仍为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。本批的问题是运行缓存/消息生产链，不需要另行提取静态资料；没有修改规范库或建立替代资料源。

新原始证据目录：`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-result-cache-b16-20261009/`。
其中 `manifest.json` 记录每个 job/原始响应、复用证据、源码、报告、检查日志的具体路径及 SHA-256。函数 `0x1404D4670` 为 574 行，本批只归档索引与明确范围的窗口，不称为完整函数阅读；bridge、实际 reader、构造器与相关小函数归档全文。所有新增 py_eval 的 stdout 必须完整解析为 JSON。

## 实际注册消息是 S45144

从命中消费者 `0x1404D5D00` 已确认的结果池 `0x14172CDC8/0x14172CDD0/0x14172CDD8` 反查，在这些对象的静态直接引用中，取出池记录并填充结果的函数为 `0x1404D4670`。它的唯一直接代码调用者是 `0x140435570`。

真实绑定链：

```text
current Zone registration ordinal443
 → descriptor ctor14109E450 / descriptor vtable14158BB10
 → factory1410D5250
 → reader adjuster1404D397C → body reader1404D3990
 → message dispatch141168630
 → singleton141F5E000 / vptr1414C69C0 / slot80
 → bridge140435570
 → target.virtual344(attributeKey, rawValue) for each array entry
 → cache producer1404D4670(target, sourceID, Field40, attributeKey, values, flags)
```

`0x140314FB0` 调用 `0x140435530` 构造该 singleton，真实 vptr 指向 `0x1414C69C0`，其 +80 为 `0x140435570`。dispatcher `0x141168630` 还要求连接状态对象 +8 非零且 vector 非空；本批没有将此状态字段命名成通用游戏状态。

现有当前 RMI 原始表的 Zone ordinal443 给出 wireID45144；本批补读注册窗口，`0x14115190A` 的请求 ID 为 `0xB058`，`0x141151919` 注册、`0x141151923` 保存返回值到 `word_14174CBEC`。注册结果仍按当前已核实空表模拟表识别；IDB 中该全局的静态初值 `0xFFFF` 不是消息编号。`0x1404DD600` 是返回该全局编号的小 getter，不是 body reader。

## 当前 wire 布局

所有 body 偏移不含两字节消息 ID。正文 `20+4N` 字节，整包 payload `22+4N` 字节。

| body 偏移 | 主对象偏移 | wire 类型 | 当前结论 |
| --- | --- | --- | --- |
| 0 | +32 | u32 | 来源 actor 实例编号；cache producer 用其查来源、建立目标树 key |
| 4 | +36 | u32 | 目标 actor 实例编号；bridge 首先按此值查目标 |
| 8 | +40 | i32 原始位 | 保留 `Field40`；经资源 manager 虚槽 +864 查定义，不是本条结果 amount |
| 12 | +44 | u16 原始位 | `AttributeKey`；bridge 以 signed16 扩展后传目标属性增量方法 |
| 14 | 临时变量 | i16 | 读取循环仅接受 `N>0`；当前编码接口支持 1..32767 |
| 16 | vector +48..64 | N × i32 | 有符号目标属性增量，依原始数组顺序保留 |
| 16+4N | +72 | u32 | 原始 flags；随后转换成缓存表现 flags，二者不等价 |

actual reader `0x1404D3990` 的输入是主对象 +88，所以伪代码 `a1-56/-52/-48/-44/-40/-16` 分别对应以上 +32/+36/+40/+44/vector/+72。factory 的 vbtable 为 `[-24,64,80]`，其 +16 调用 reader adjuster；不是按相邻虚槽猜出的字段布局。

ASM `0x1404D39E7` 用 `jle` 跳过非正 count，`0x1404D3A36` 用 `jg` 继续循环。wire 存的是两字节原始位，但有意义的 vector count 上界是 signed16；`0x8000/0xFFFF` 不能作为合法大数组长度。

原生 reader 能读零 count 并继续读 flags，随后 dispatcher 因 vector 空不调用 bridge。新增业务 codec 明确拒绝这种不执行结果的空包；这项严格资格与原生 reader 的全部容错行为有区别。

## 目标属性先更新，缓存随后填充

bridge `0x140435570` 按对象 +36 查目标，逐项调用目标虚槽 +344；`0x140435628` 对 key 使用 `movsx edx, word ptr [message+44]`，`0x14043562C` 读取 i32 原值，`0x14043562F` 执行虚调用。所有数组项完成属性更新后，`0x14043572B` 才调用 cache producer。

已核实实际 actor 类型：

| 真实 vptr / slot | 当前方法 | 属性处理 |
| --- | --- | --- |
| Player `0x1414C27D0` +344 | `0x1403CD660` | key<33 转 `0x1403ECF60`；另有1000..1356的玩家扩展属性数组 |
| Biology `0x1414C7AE8` +344 | `0x1403ECF60` | 普通属性增量 |

`0x1403ECF60` 的 key0 在 `actorData+8` 执行 signed 增量并将负 HP 夹到0；key2 在 actorData+16 加 `raw*0.01`，key12 在 +56 加 `raw*0.1`，其它 key<33 对应 DWORD 数组增量。这里只明确已经读到的目标更新语义，不为任意 key 值提供业务资格。

因此 **S45144(key0) 本身提交当前客户端目标 HP 增量**；若同一结算再发送相同 S53742(key0) 会再改变一次客户端 HP。HP 权威仍由服务端先提交，S45144 不能被服务端当作独立的重复扣血事务。

source 存在时，producer 使用 `target+112` 的树，以 source 实例编号为 key；树 value 是含 `{localDeadline, resultPointer}` 的16字节项 FIFO。每个 raw 增量生成一个40字节池记录：

| 记录偏移 | 当前写入 |
| --- | --- |
| +0 | sourceActorID |
| +4 | `-rawValue` 的32位机器结果；不是 wire 原值，`INT_MIN` 也不能用无溢出的数学反号代替 |
| +8 | 转换后的缓存表现 flags |
| +12 | AttributeKey 原始 word |
| +16 / +24 | 本路径清0；完整跨路径语义未命名 |
| +32 | 本路径 bit 字节为7或15；后者受已读当前 Biology 模板/实例状态分支影响，完整业务语义保留未知 |

入队保持原始数组顺序。同源目标已存在的队列继续追加，不携带 wire sequence、attack token 或动作编号。Field40 也不能擅自称为 sequence。

source 不存在时，producer 使用相同的局部记录直接调用反应/结果显示；池耗尽也有即时局部记录 fallback。target 不存在时 bridge 不执行属性更新或缓存。这些是当前客户端容错路径，不代表本地服务端应主动发送缺失实体。

## flags 转换与消费时机

当前 producer 前缀 ASM `0x1404D46B2..0x1404D46F8` 与字段写入 `0x1404D4E07..0x1404D4E18` 确认以下转换。这里仅用数值掩码，不复制 V15 的 hit/miss/critical 名称：

```text
if rawFlags.bit0 and rawFlags.bit4 and firstRawValue == 0:
    return from cache/presentation producer
    # bridge此前已经逐项更新属性
baseFlags = rawFlags & 0xFFFFFF00
if not rawFlags.bit0 and rawFlags.bit4:
    baseFlags |= 0x80000000
if rawFlags & 0x04000000:
    baseFlags |= 0x2
for rawValue in values:
    cacheFlags = 0x8 if rawValue == 0 and not rawFlags.bit0 else baseFlags
```

可见 S219/S8941 的表现 masks 不能原样用作 S45144 flags 的生产政策；例如这里 bit0 被分支消费，缓存低位会被重建。rawFlags 高位还有资源 lookup 与本地排期的门控，本批不为所有组合定义服务端业务。

Field40 以 signed32 使用：rawFlags.bit31 未置位时，经资源 manager `0x141F5F388` 的虚槽 +864 查定义；`Field40<=-1000` 会反号后查询，否则使用原值。本期未闭合该资源类型及 ordinary attack 的合法选择，字段继续叫 Field40。

已读的缓存消费有两个实际路径：

1. [既有模型 textkey 链](melee-action-presentation-20261009.md)的 `0x1404D5D00`，按来源 manager 的目标列表遍历，在目标树中按 sourceID 取一项 FIFO，执行 `0x1404D3C40` 反应和 `0x1404E1DD0` 数字显示，回收池记录；不再次改 HP。
2. 目标更新 `0x1403F1A10` 在 `0x1403F1D73` 调用 `0x1404E4410`；该方法比较本地 float clock `0x1417470F8` 与队首 deadline，到期同样取走、按当前控制标记决定反应/显示并回收。producer 首项 offset 为0，rawFlags `0x02000000` 置位时从0.25开始，其后每项增加0.25。这里确认本地 clock 数值偏移，不将其当 wire 延迟或普通攻击的权威伤害时间。

两条路径都删除已取的记录，不能将它们实现成两次 HP 事务。存在 deadline fallback 意味着缓存不保证一直等到对应 hit textkey；动作/结果的精确服务端排期仍需独立资格。

## 官服样本与普通攻击边界

复用私有官服 `official-initialization-222611-609/decryption/stream-2477-packets.jsonl`，完整文件 SHA-256：
`ce2abe42db3bed5ce976f013470ece61ea801caa0baf9cb23f5e0a540ab7b777`。新 `official-s45144-metadata-safe.json` 只保存结果字段和 actor 别名，不公开账号、票据、密钥或载荷原文。

该 stream 的8条 S45144 全部为 Field40=51245、key0、count1、flags0，原值为 -1..-5。它们同源/同目标且有前序 action1020、flags1 的非 FFFF S219；但8条结果只有3条这样的前序起手，S219 amount192 与这些 HP 增量不同。**这只能支持属性增量/缓存的实际使用，不能确认这8条都是普通单次近战，也不能把192直接当该缓存的伤害。**

S8941 的已确认消费者是技能结果链；本批 cache producer 的静态直接调用链来自 S45144。跳跃、自指 S8941 与 FFFF 的 S219 直接呈现分支没有被用于证明普通攻击成功。S219 普通 command 的 amount 在已读 Start 中不被消费，Force/Flush 方法另有直接呈现；其服务端选择和正常触发时机仍见旧报告的限制。

## 本批接入与验证

新增 `src/server/Impact.Server/Protocol/MeleeAttributeResultPackets.cs`：

- `Result(sourceActorId,targetActorId,Field40,AttributeKey,rawValues,flags)` 编码当前 S45144。
- `Parse(body)`/`Parse(PacketReader)` 严格检查正 count、完整数组、flags 后位置及剩余长度。
- 保留 i32 的原始符号/位，保留完整 u32 actorID、u16 key、未知 Field40/flags；不默认普通 flags，不推断动作/目标业务资格。
- decoder 返回只读数组；不接场景自动攻击，不改 HP、数据库、旧协议或 RMI v6 归档。

新增独立 `MeleeAttributeResultProtocolTests`：固定 reader-derived 非同源目标 fixture、负值/零值/INT_MIN/MAX、高位 ID、显式尾 flags、count32767边界、零/负 count、截断与多余字节。固定 fixture 是布局验证，未冒充官服普通成功攻击。

**count32767 是原生读取资格上限，并非单帧传输上限。** 当前 `GameConnection.MaximumPayload=65535`，包括两字节消息 ID；该 transport 单帧最多容纳16378项（payload65534字节）。codec 的32767项构造结果为131090字节，不能直接在现有 GameConnection 单帧发送；调用侧应独立约束发送规模，不能凭 codec 上限声称合法发送。

仅这两个文件完成 whitespace format，隔离 `work/tmp/rmi-b16-codec-only/` 项目编译为0警告/0错误，专门执行该测试组 PASS；最终归档验证以 `validation-result.json`、`codec-build.log`、`codec-test.log` 和 manifest 为准。测试注册和全量 check 由根代理负责，本报告不提前声称全量套件通过，也没有启动游戏或重启服务。

后续最小接入应先由权威场景确认结果，明确普通动作、Field40/flags 的资格，再选择一次 HP 同步与呈现组合；本期无需改动数据库就已能严格编码/解析 S45144。普通 S219 amount 的来源与 flags 政策没有因共用缓存链闭合而自动完成。
