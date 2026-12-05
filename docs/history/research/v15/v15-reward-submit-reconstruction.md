# V15 普通死亡金币、DKP、生产经验与积分提交（B04）

日期：2026-10-08。本批只读参考 ZoneServer，未运行旧端、修改业务代码、资料库、字段字典、IDB 或服务。

**已确认：**四个死亡收益入口分别处理自己的门槛。金币有归属／同队倍率与随机加成，最终直接入账；超过金币余额上限时整笔拒绝。DKP 是两种币种的整数计算，再分别调用币种与友好经验消费者。生产经验还有生产等级与角色状态门槛；HeroIntegral 则发送跨服务命令，本批未确认外部积分入账。

本报告延续[B03 奖励资格](v15-reward-qualification-reconstruction.md)的 `full/xpOnly` 区分：只有 full 集合在奖励 bit 开启时调用上述四项，xpOnly 只调用 GiveExp。full 的一次调用资格、每项消费者接受与实际数据库提交是不同结果。

## 样本、访问与完整性

| 对象 | 身份 |
| --- | --- |
| 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip` |
| ZIP SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 模块 / base | `ZoneServer`，ELF64，`0x400000` |
| 模块 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact game.bin | `18.0.1.58`，`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

作者标签 V15.001.01.16 不是模块内独立版本证明。本文 VA、RVA、结构偏移、枚举数值均仅属于上述参考模块；RVA = VA − `0x400000`。

开始前阅读 README、layout、reference-policy 与 B01/B03 奖励报告，执行 `uv run --frozen task ida:check -- --port 13338`。`input-identity.json` 经显式 `http://127.0.0.1:13338/mcp` 核对模块、base、完整 SHA。随后一次 `ida:read` 在握手阶段超时，没有执行该批反编译；已通知并停止查询，原失败保留于 `entry-job.log`。根节点恢复预检后重新检查，分配短查询窗口继续；重试保留为 `entry-job-retry.log`，没有覆盖失败日志或改用其他 IDA 访问方式。

raw 根目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-04/reward-submit/`。
`response-integrity.json` 保存 21 份 MCP 响应的文件 SHA-256、大小、错误、页数与截断状态；没有 `output_truncated`，分页实际行数与报告指令数相同。
5 项反编译失败原样保留：GiveGold 在 `0x93DC6D`、GiveDKP 在 `0x940151`、GiveProduceExp 在 `0x93DE82`、GainGold 核心在 `0x9DF1AB`、GainProduceExp 在 `0x9EDD8A`。未改类型，失败由同 MCP 汇编补证或明确保留未读边界。

| 函数 | VA | RVA | 本批实际覆盖 |
| --- | --- | --- | --- |
| `CBiology::GiveGold` | `0x93DA80` | `0x53DA80` | 完整 134 条汇编 |
| `CBiology::GiveDKP` | `0x93FD80` | `0x53FD80` | 完整 290 条汇编 |
| `CBiology::GiveProduceExp` | `0x93DD80` | `0x53DD80` | 完整 68 条汇编 |
| `CBiology::GiveHeroIntegral` | `0x93F7F0` | `0x53F7F0` | 完整 75 条汇编与反编译校正 |
| `CCharacter::GainGold` 日志包装 | `0x9DF320` | `0x5DF320` | 完整 34 条汇编与反编译校正 |
| `CCharacter::GainGold(int,bool,bool,int,int)` | `0x9DEFD0` | `0x5DEFD0` | 完整 177 条汇编 |
| `CCharacter::GainProduceExp` | `0x9EDA10` | `0x5EDA10` | 入口 128 / 436 条，未读完升级／保存 |
| `CCharFormula::DkpForCarryRate` | `0x982240` | `0x582240` | 实际调用目标已定位；公式未读 |
| `CCharacter::GainCoins` | `0xA000F0` | `0x6000F0` | 实际调用目标与实参已定位；内部未读 |
| `CCharacter::GainFriendExp` | `0x9E8FF0` | `0x5E8FF0` | 实际调用目标与实参已定位；内部未读 |

## 当前规范资料库先查

只读 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的来源、布局与字段字典，记录为 `current_probe.py/current-db-source-probe.json`，节点补查为 `current-node-source-probe.json`。

| 当前来源 | 版本 / 列数 / 记录数 | 语义边界与完整源表 SHA-256 |
| --- | --- | --- |
| `C_Biology.ini` | V.11 / 71 / 27,006 | 68 列未验证；`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| `C_Node.ini` | V.23 / 89 / 989 | 86 列未验证；`918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7` |
| `C_Level.ini` | V.34 / 97 / 150 | 96 列未验证；`ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| `C_Produce.ini` | V.5 / 28 / 694 | 27 列未验证；`e7717a8c4267d7d7441a001eecd4739c8c2c1d2641bb529542c75b4833a7bc9d` |
| `C_ProduceRank.ini` | V.4 / 12 / 185 | 11 列未验证；`3b57cb23d6db33cb6fb435d22742ee3a9ad62a2b42929768caeacab6562d0ffe` |

同次查询包括 BiologyList、中文生产等级与若干 Formula 来源，没有按 Gold/DKP/Hero/Integral 命名的来源记录；不据此宣布当前版本缺少这些功能。`C_Produce` 名称也不能证明它就是旧端此生物→产出定义查询的对应表。
后续复用只读 `ClientResourceCatalog` 与业务目录，按原始 `client_id/client_key` 查询；旧内存偏移不能直接登记为当前源列。本批未修改字典或另建运行资料副本。

## 金币：生成候选金额后直接入账

### GiveGold 的概率、金额与系数

入口要求运行掉落表 `mob+0x840` 非空。在 `0x93DAA8–0x93DAC9` 调 `GetIntRand(Bound=100000000)`，仅当 `dropTable.int4 > randomResult` 时继续；等于随机结果也拒绝。
数量以 `dropTable.int8` 为中心、`intC` 为幅度，调用参数为幅度的两倍。随机 helper 本身未在本批展开，下式保留真实调用，适用于这些参数的普通有效范围：

```text
center = dropTable.int8
spread = dropTable.intC
draw = 0 if int32(2 * spread) == 0 else GetIntRand(int32(2 * spread))
sample32 = int32(center - spread + draw)

ownerFactorF = 1.0f if ch.id == rewardID or ch.IsMyTeam(rewardID)
               else 0.30000001192092896f
bonusF = 0.0f
if ch.effect.float498 != 0.0f:
    if sign16(GetShortRand(100)) < ch.effect.int45c:
        bonusF = min(ch.effect.float498, 5.0f)  // 仅上限，未读到下限

nodeF = float32(mob.node.config.float130 * 0.009999999776482582f)
multiplierF = float32(float32(nodeF + 1.0f) + bonusF)
valueF = float32(float32(float32(sample32) * ownerFactorF) * multiplierF)
amount = max(0, int32(lroundf(valueF)))
ch.GainGold(amount, 描述, itemState=5, goldType=1,
            mustNegative=false, goldLimit=true, gotText=14, padText=95)
```

归属／队伍分支为 `0x93DB17–0x93DB44/0x93DC88`；额外加成条件与 `min(attr,5.0f)` 为 `0x93DCA0–0x93DD10`；最终 float32 算术、`lroundf` 和低 32 位截负为 `0x93DB64–0x93DBA7`。常量复用 B01 `death-loot/reward-dispatch-constants.json` 的实际字节：1.0、0.01f、5.0；0.3f 由 B03 常量原始结果补证。

系数与加成不是整数百分比计算。`lroundf` 返回值在这里只取 EAX，再按 32 位符号选择非负值；超出普通数值范围时不能将其等同任意精度金额计算。当前 Impact 的属性键、概率、幅度、模板掉落表与节点修正仍需映射。

本入口不构造金币地面对象或调用 DropTreasure，实际是 `0x93DC6D` 调角色 GainGold。它与物品生成／落地链分开；本入口也没有将候选金币平均分给队伍，每个 full 接收者各自执行概率与金额计算。

### GainGold：余额上限、写回与保存顺序

日志包装在 `0x9DF367` 转入核心，以汇编核对参数；反编译重复出现的尾部参数不是第二套 goldLimit/message 参数。
核心普通算法为：

```text
if amount == 0:
    return true                         // 没有金币写回或通知
wasPositive = amount > 0
if mustNegative and wasPositive:
    AssertLog(...)                      // 本函数仍继续，未在这里拒绝

maxValue = CCoins.GetMaxValue(type=1)
old = ch.int2714
if amount > int32(maxValue - old):
    发送错误虚调用(type=27, code=-105)
    return false                        // 整笔拒绝，不截为余额剩余额度
next = int32(old + amount)
if next < 0:
    发送错误虚调用(type=17, code=-105)
    return false

if goldLimit:
    ch.int1b44 = int32(ch.int1b44 + amount)
ch.int2714 = next
NotifyClient(属性编号1，新的32位金币值)
if wasPositive:
    SetGainCoinActivity(1, amount)
    NotifyClient(gotText, 金额格式化文字)
else if amount < 0:
    NotifyClient(padText, 金额格式化文字)

SavePlayerCharacter("gold gold_limit" if goldLimit and wasPositive else "gold")
return true
```

上限／负余额判定与写回在 `0x9DF018–0x9DF045`，拒绝分支为 `0x9DF248/0x9DF2C0`；属性通知 `0x9DF08D`、正数活动 `0x9DF0A5`、文字通知 `0x9DF103`，保存调用为 `0x9DF125/0x9DF166`。
`goldLimit` 在这个核心中决定额外计数字段与保存字段；没有读到在 `+0x1B44` 上比较每日限额的判定。`GetMaxValue(1)` 的实际上限来源／配置消费者未展开，不能自行命名其数值或认为所有金币生产者都只经过这些门槛。

死亡金币传 `mustNegative=false/goldLimit=true`，所以正数成功时同时保存两字段；余额不足的负操作和正数超上限均先返回，不写回。该核心没有 HP 或死亡 bit 门槛，不能套用 GainExp 的拒绝条件。

**日志不是提交成功凭据：**`0x9DF373` 保存核心返回值后，`0x9DF37F` 无条件调用 ItemLog，日志金额仍是包装收到的原始 amount。核心拒绝或 amount=0 也可以进入这个日志调用。外层 GiveGold 没有检查其返回值，失败不会因此取消 DKP／生产经验等后续奖励。金币写回、通知、保存与日志有明确顺序，但未证明它们组成跨服务事务或可抵御重试的幂等提交。

## DKP：两个币种分支与整数修正

此入口未使用 rewardID 做归属／同队 0.3 系数。读取模板 int `+0x34/+0x38`：优先 `+0x34`；仅 `+0x34==0` 且 `+0x38!=0` 时选择后者并设置备用分支。所选 base 非正即返回。

### 共用队伍修正

FunctionSwitch `0x1A > 0` 且接收角色有队伍时，`0x93FDE4–0x93FF24` 调 `GetLocalMembers(ch.node.ID)`，遍历非空成员：

- 将接收角色基础等级 `ch.wordB28` 减成员虚 GetLevel，低 16 位有符号传 `DkpForCarryRate@0x982240`，累加返回 int。
- 以成员 ID 查接收角色的 `+0x1E30` 索引，命中后用记录 byte `+0x24` 调 GameData 虚槽 `+0x268`，非空定义的 int `+0xFC` 累加为另一项修正。索引正式含义和查询目标消费者未展开，不将它写成已还原的友好等级公式。

这里用接收者当前节点，区别于 B03 构造 xpOnly 时的怪物节点；循环没有排除接收者自身，也没有统一 IsAlive／距离检查。GetLocalMembers 的类型／节点条件复用 B03；DkpForCarryRate 内部仍是下一消费者。
没有队伍／switch 不满足或结果为空时，两项累积修正置零。

### 普通与备用币种

| 分支 | base 来源 | 角色固定 / 百分比字段 | 额外 gate | 实际提交参数 |
| --- | --- | --- | --- | --- |
| 普通 | 模板 int `+0x34` | effect int `+0x468/+0x46C` | 无本分支额外 switch | GainCoins `coinType=11` |
| 备用 | 模板 int `+0x38` | effect int `+0x470/+0x474` | FunctionSwitch `0x47 > 0` | GainCoins `coinType=18` |

每条路径使用相同整数算法：

```text
pct32 = min(500, int32(rolePct + carrySum + indexedSum)) // 只有上限
product32 = int32(base * pct32)
quotient32 = truncTowardZero(product32 / 100)
rounded = int32(quotient32 + (product32 != int32(quotient32 * 100) ? 1 : 0))
gain32 = int32(base + roleFlat + rounded)
if gain32 > 0:
    GainCoins(coinType, gain32, ..., logType=0, goldType=1,
              mustNegative=false, goldLimit=false, gotText=14, padText=95,
              blockDKPAccum=false)
    GainFriendExp(signExtend64(gain32))
    AttribLog(gain32)
else:
    不提交币种／友好经验
    部分类别4/11且gain恰为0时仅记录零收益日志
```

普通计算在 `0x9400BC–0x940114`，备用计算在 `0x93FF56–0x93FFB0`。非负 product 的除法余数修正相当于向上取整；负数仍执行同样的“非零余数加一”，不能统称为所有输入的数学 ceiling。乘法、相加均为 32 位，普通无溢出范围与当前实现选择的整数精度要分开。

实际 GainCoins 调用为 `0x940195/0x94002F`，友好经验紧跟为 `0x9401A0/0x94003A`，没有根据 GainCoins 返回值跳过 GainFriendExp。它们不是已证明的同一成功提交。
GainCoins 与 GainFriendExp 的内部余额上限、状态门槛、通知／保存、增长公式及失败行为本批未读，故这里只闭合 DKP 的候选计算与提交调用契约，不宣称币种／友好经验完整入账。币种 11/18 的当前 Impact 名称与协议仍待映射。

## 生产经验：生物入口与部分最终消费者

GiveProduceExp 的入口 `0x93DD96–0x93DDD7` 要求模板 AI byte `+0x5D bit0x40`；以模板 ushort ID 调 GameData 虚槽 `+0x508`，无对应定义返回。该查询的真正表名／当前资源对应尚未确认。

```text
rank = ch.FindProduceRankLevel(type=3, flag=true)
limit = definition.word54
if sign16(rank) > sign16(limit) and limit != 0:
    candidateExp = 0
else:
    minExp = definition.int5c
    span16 = sign16(int32(definition.int58 + 1 - minExp))
    candidateExp = minExp
    if span16 > 0:
        candidateExp = int32(minExp + sign16(GetShortRand(span16)))
if candidateExp > 0:
    ch.GainProduceExp(type=3, candidateExp)
随后记录候选经验日志
```

等级比较、界限零值例外与采样分别在 `0x93DDEC–0x93DE2F`；实际调用 `0x93DE3F`。
采样界限先计算 int32 再用有符号 short 检查和传参，不得直接换成无限范围均匀抽样。type=3 的正式职业／当前消息语义及 FindProduceRankLevel 的完整 flag 生产者未恢复。
日志使用 candidateExp；高于 limit、候选非正或下游拒绝都不等于日志记录的经验已到账。

GainProduceExp 首页已确认：

1. `0x9EDA40/0x9EDA49` 拒绝角色死亡 bit `+0x102 & 1` 与 `wordB38==1`。
2. `0x9EDA5F` 调 ProduceRankExpFinal，返回 int 非正则退出；type 仅允许 1..8。此效果修正式本批未读。
3. 查角色 `+0x1FD0` 的 SProduceRank 索引；无记录跳入未读分支。已存在记录路径在 `0x9EDB01` 查询 type 的限制值，要求限制严格大于记录 word `+0x24`，且 word `+0x24/+0x26` 相等；不满足时日志后退出。
4. `0x9EDBCB` 查下一等级定义。已读普通路径在 `0x9EDBDD–0x9EDBF1` 将最终经验以 32 位加入记录 int `+0x28`，按无符号比较对照下一等级定义 int `+0x18`；达到阈值跳未读升级路径，未到阈值继续构造文字消息。

入口只覆盖 128 / 436 条：后续升级循环、记录缺省创建、账号层同步、真正通知与保存尚未全部读取。本批确认了生产经验的额外拒绝和内存写回，没有把它称为完整持久化提交。这里也不能照抄普通角色 GainExp 的等级向量或金币事务。

## HeroIntegral：跨服务请求，Zone 不是最终计分消费者

入口要求模板 AI byte `+0x5E bit0x10`（`0x93F814`）。修正 rate 初始为 0（`0x93F825` 的 `xor r12d,r12d`）；仅角色 effect float `+0x4A0 > 0` 时截断为 int32，并先调角色虚槽 `+0x360(10,0)`。该虚槽具体状态效果未恢复。
FunctionSwitch 102 非正则停止。正值时调用 `__random`，汇编运算为随机返回值 `%998 + 1`，之后传给格式化命令的低 16 位有符号值；角色修正同样取 low16 有符号值。

文本为 `GetHeroIntegralScore herointegral_score = %d killed = %d rate = %d`，参数分别是上述候选分数、模板 ushort ID、角色修正。`0x93F8E3` 构造 `CNC_DBA_AgentDBACommand(ch.id, command, ...)`，`0x93F911` 通过 MissionServerConnection ComposeOutput 交接。

反编译给 `random` 附会的 FunctionSwitch 参数不作为真实数据流；`0x93F86D–0x93F8BB` 的汇编校正了抽样与 short 截断。函数没有用 rewardID 加归属倍率，也没有在 Zone 写角色积分或执行金币式保存。
MissionServerConnection 不存在时不发送；此前角色虚槽动作与随机／文本生成已经执行。外部 GetHeroIntegralScore、积分接受条件、实际数据库更新及回传消息本批未读，不能将这条命令称为已到账积分或原子效果消费。

## 调用结果与可接入边界

| 收益 | full 调用后的额外条件 | 本批提交程度 |
| --- | --- | --- |
| 金币 | 概率、随机数量、归属系数、可选加成；核心余额范围 | 普通正向金币写回→通知→保存已闭合；上限来源、事务／幂等未读 |
| DKP | 模板基础、备用 switch、队伍修正、最终金额正值 | 两种币种与友好经验调用已确认；下游接受／保存未读 |
| 生产经验 | AI、映射定义、生产等级、角色状态、效果修正、rank gate | 普通记录内存经验写回已确认；完整升级／持久化未读 |
| HeroIntegral | AI、角色修正、switch、跨服务连接 | 实际请求交接已确认；外部计分提交未读 |

旧端这些入口各自计算，不能把 full 变成“一个统一倍率、统一死亡状态、一个成功标志”的业务事务。C# 可保留当前资料目录、金币／背包 SQLite 事务，并把候选计算、消费者接受、持久化与协议通知分层；日志至少区分 requested、accepted、committed。
Gold 的 cap 拒绝与整数／float32 精度作为已确认 V15 候选策略，完成当前字段／上限来源／消息映射后再接入。DKP 的 coinType11/18、生产 type3、Hero 文本与旧偏移不能直接成为当前协议或静态列定义。

下一消费者明确保留为：GainCoins／GainFriendExp、DkpForCarryRate 和成员索引贡献来源、ProduceRankExpFinal／GainProduceExp 剩余分支、Gold GetMaxValue 和计数字段完整政策、Hero 跨服务计分。CoupleExp@0x93C690 本批未新增查询；沿 B03 实际配对资格记录留下一批，不按函数名补全收益。

## 原始索引与验证

| 内容 | B04 私有原始文件 |
| --- | --- |
| 身份／来源字段 | `input-identity.json`、`current-db-source-probe.json`、`current-node-source-probe.json` |
| 四入口失败／反编译 | `give-gold.json`、`give-dkp.json`、`give-produce-exp.json`、`give-hero-integral.json` |
| 完整四入口汇编 | `give-gold-asm-000/128.json`、`give-dkp-asm-000/128/256.json`、`give-produce-exp-asm-000.json`、`give-hero-integral-asm-000.json` |
| 调用地址／目标 | `reward-entry-call-inventory.json`、`reward-submit-symbols.json` |
| Gold 包装与核心 | `gain-gold-wrapper.json`、`gain-gold-wrapper-asm-000.json`、`gain-gold-core.json`、`gain-gold-core-asm-000/128.json` |
| 生产经验部分最终消费者 | `gain-produce-exp.json`、`gain-produce-exp-asm-000.json` |
| 完整性与握手失败保留 | `response-integrity.json`、`entry-job.log`、`entry-job-retry.log`；其余 job/log 同目录 |

复用 B01 常量与 B03 队伍／归属证据仅来自同完整哈希的既有 MCP 归档，未新增默认绑定 IDA 查询。本批报告单独 pre-commit，统一工程检查由根任务汇总；这些验证不等于算法已接入或实机收益已验收。
