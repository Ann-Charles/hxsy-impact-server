# V15 币种、好友经验与生产经验最终消费者（B05）

日期：2026-10-08。只读参考研究；没有运行旧端或修改业务代码、数据库、字段字典、IDB、运行服务。本报告补[B04 候选奖励与提交入口](v15-reward-submit-reconstruction.md)的下游，不重复死亡名单或 GiveDKP 等候选计算。

**已确认：**普通币种正数增加按剩余额度截量；好友经验按已有两份好友索引逐个更新，一次最多升一级；生产经验补齐了记录创建、升一级或资格阻断、通知及数据库代理请求。这里的“成功”最多证明 Zone 接受、内存变化和请求已调用，不能证明外部数据库已经提交。

## 样本、访问和原始覆盖

| 对象 | 身份 |
| --- | --- |
| 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip` |
| ZIP SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 模块 / base | `ZoneServer`，ELF64，`0x400000` |
| 模块完整 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact game.bin | 18.0.1.58，`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前 PackageIndex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |

作者 V15.001.01.16 标签未由包内独立证实。下列 VA/RVA、偏移、类型值和旧通知结构只属于该模块，RVA = VA − `0x400000`；不作为当前 Impact 协议证据。

开始前阅读 README、layout、server-reference-policy 与 B04，查询当前规范 SQLite 的来源和字段字典。每个 MCP 窗口先执行 `uv run --frozen task ida:check -- --port 13338`，再用项目 `ida:read` 显式同端点查询。`input-identity-call-inventory.json` 核对完整哈希、module 和 base。没有切换、关闭或修改数据库，也没有用其他 IDA 访问方式。

私有 raw：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-05/reward-consumers/`。
GainCoins/GainFriendExp 的失败反编译分别位于 `0xA00588/0x9E9282`，原响应保留，通过同 MCP 汇编补证。ProduceRankExpFinal 反编译有局部变量分配警告，126 条汇编校正 float32 寄存器与返回值。

| 消费者 | VA | RVA | 覆盖 |
| --- | --- | --- | --- |
| `CCharacter::GainCoins` | `0xA000F0` | `0x6000F0` | 完整 466 条汇编 |
| `CCharacter::GainFriendExp` | `0x9E8FF0` | `0x5E8FF0` | 完整 276 条汇编 |
| `CCharacter::GainProduceExp` | `0x9EDA10` | `0x5EDA10` | 完整 436 条；首页复用 B04 同哈希原始响应 |
| `CCharFormula::ProduceRankExpFinal` | `0x98CEC0` | `0x58CEC0` | 完整 126 条汇编与反编译校正 |
| `CCharacterDBO::UpdateCoins` | `0x88E620` | `0x48E620` | 完整反编译，实际 DBA 命令调用 |
| `CCharacterDBO::UpdateProduceRank` | `0x88E830` | `0x48E830` | 完整反编译，实际 DBA 命令调用 |
| `CCoins::GetMaxValue` | `0x98D7D0` | `0x58D7D0` | 完整返回反编译；带局部变量分配警告，未追加逐分支汇编 |
| `CCharacter::CheckProduceRank` | `0x9DCB40` | `0x5DCB40` | 完整 89 条汇编与反编译 |
| `CCharacter::AccumulateDKP` | `0x9DF5E0` | `0x5DF5E0` | 调用/实参已定位；内部未读 |
| `CForceTeam::GetLocalMembersID` | `0x9C0800` | `0x5C0800` | 节点参数及调用已定位；内部未展开 |

## 当前规范资料库的对应边界

`current-db-source-probe.json` 为 `mode=ro` 查 Coins/Produce/Rank/Level/Parameter/Friend/Formula 的来源、布局及字段字典。没有 Coins/Friend 命名来源，不据此断言当前版没有币种或好友经验。

| 来源 | 版本 / 列 / 行 | 未验证列 | 原表完整 SHA-256 |
| --- | --- | --- | --- | --- |
| C_Parameter.ini | V.1 / 3 / 976 | 2 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| C_Level.ini | V.34 / 97 / 150 | 96 | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| C_Produce.ini | V.5 / 28 / 694 | 27 | `e7717a8c4267d7d7441a001eecd4739c8c2c1d2641bb529542c75b4833a7bc9d` |
| C_ProduceRank.ini | V.4 / 12 / 185 | 11 | `3b57cb23d6db33cb6fb435d22742ee3a9ad62a2b42929768caeacab6562d0ffe` |

来源中还包含 EudemonRank、RankAward、SpellFormula、中文生产等级等。名称相近、生产 rank 旧偏移或旧 type=3 均不足以确定当前原始列。后续复用 `ClientResourceCatalog`，按 `client_id/client_key` 读取并核对版本；本批不复制一套运行 JSON/CSV 或修改字段字典。

## GainCoins：接受量与原请求量分开

### 普通余额路径

正常类型区间为 1..201；实际机器码检查 `uint16(type-1)<=200`，普通范围之外的高位截断不是可复用的合法 ID 规则。有效类型 count=0 在 `0xA00350` 返回 true，没有余额、通知、DB 或币种日志调用。
`must_negative && count>0` 在 `0xA00598–0xA005E3` 只 AssertLog 后继续分派；不能作为拒绝 gate。

角色普通币种索引为 `ch+0x1028`，`std::map<short,SCoinsData>::operator[]` 会建立缺省记录，余额为记录首 int32。`0xA001EE–0xA001FF` 的普通算法：

```text
old32 = coinRecord.value
max32 = CCoins.GetMaxValue(sign16(type))
accepted32 = count32
if count32 > 0:
    accepted32 = min(count32, int32(max32 - old32))
next32 = int32(old32 + accepted32)
if next32 < 0:
    通知负余额错误(type文本索引0x1C5)
    return false
发送增加/减少文字（accepted32=0跳过）
coinRecord.value = next32
NotifyClient(币种短ID与新int32余额)
UpdateCoins(ch, type, next32)
if accepted32 > 0:
    SetGainCoinActivity(type, accepted32)
CoinsLog(type, old32, accepted32, next32, logType, description)
return true
```

在有效旧余额范围内，超过最大余额的普通增加会缩为剩余额度，而非 B04 Gold 的整笔拒绝。已满时可接受量为 0，仍走余额通知、DB 请求和 accepted=0 的币种日志，并返回 true。整数差、加法与符号检查均为 32 位；不推广为无溢出任意精度算法。

GetMaxValue 返回反编译显示：type1 上限为 99,999,999（`0x98DA48`）；11/18 分别把 `CFormula::AllFormulaParas` byte offset `1532/3136` 的 float 转为 int（`0x98D97F/0x98D8C0`），默认读 offset352，其余类型还有各自分支。该输出带局部变量分配警告，本轮没有逐分支汇编补证；数值/偏移先作为反编译证据记录，运行数组填值与当前字段映射未读，不将 byte offset/4 自动写成当前参数 ID。

写回为 `0xA00280`，通知 `0xA002C1`，DBO `0xA002DC`，活动 `0xA002EE`，币种日志 `0xA00316`。普通 gotMessage=14/padMessage=95 分别改用文字索引 `0x1C3/0x1C4`，另有 gotMessage=`0x53E` 特例及其他虚槽文字分派；这些是旧版本消息内容，不直接移植编号。

### 分派与 DKP 累积顺序

| type | 已确认分支 |
| --- | --- |
| 1 | `0xA00588` 委托 B04 GainGold，沿金币的整笔拒绝/日志规则 |
| 5 | `0xA00634` 委托 Family GainFamilyGold；无 family 返回 false，内部未读 |
| 9、21、22 | 正数超过剩余额度先拒绝并发 `0x1C6`，不是普通截量策略；负数回普通检查 |
| 11 | 正数且 blockDKPAccum=false 时先 `AccumulateDKP(requestedCount,11)`，再普通截量/余额路径 |
| 18 | FunctionSwitch `0x47<=0` 拒绝；`0x61>0` 才有与11同样的条件累积，`0x61<=0` 回普通路径 |
| 201 | family/Mission 交接，读取描述是否为 GM；本批不展开外部金币，发送后此函数仍返回 false |
| 其余有效类型 | 普通余额路径 |

11/18 的累积调用分别为 `0xA008BE/0xA00917`，发生在 `max-old` 截量之前，参数是原请求 count，以 uint 形式传入。AccumulateDKP 内部状态、上限和保存本批未读，不把它叫作另一笔币种已到账。

B04 GiveDKP 传 blockDKPAccum=false，币种受限后仍调用 GainFriendExp 原候选值：币种日志记录 accepted 量，好友增加与累积请求可使用更大的 requested 量。C# 不能从 Coin 返回 true 推导候选全部已入账或统一截缩所有奖励。

### 数据库保存是请求

UpdateCoins 在 `0x88E647` 格式化 `UpdateCoins Type %hd = %d`，`0x88E659` 以角色 ID 调 `CDBAgent::Command`，保存参数是新余额，随后可写系统日志。
这里没有 SQL 执行或提交确认返回；GainCoins 的 true 也没有等待 DBA 确认。本批未恢复数据库代理接收、持久化重试、顺序与幂等。

## GainFriendExp：两个索引、一次一级与一包更新

### 接受资格和实际状态

FunctionSwitch `0x1A==0` 或 signed int64 exp<=0 直接返回（`0x9E901B–0x9E902A`）；入口不是 `switch<=0`。没有队伍则清理返回。
`0x9E90FE` 调 `GetLocalMembersID(ch.node.ID)`，这里只确认参数是接收角色当前节点，helper 内部成员资格、在线类型和距离规则未展开；不能仅凭名字补出距离 gate。

每个返回成员 ID 查角色两份索引：`+0x1E30` 的 level 与 `+0x1E60` 的 exp，二者都存在才继续。level 为节点 word `+0x24`，exp 为节点 int64 `+0x28`。没有主动建立好友记录、排除自己或测试 HP/死亡 bit。
阈值数组位于 ZoneServer `+0xA30`，按当前 level 读取 int64；签扩 short level 转 unsigned 的范围检查同时拒绝负值和越界，没有独立的最大等级分支。

```text
for id in GetLocalMembersID(ch.node.ID):
    if levelMap[id]不存在 or expMap[id]不存在:
        continue
    level = sign16(levelMap[id])
    if uint64(level) >= thresholdCount:
        continue
    threshold64 = thresholds[level]
    old64 = expMap[id]
    next64 = int64(old64 + requestedExp64)
    expMap[id] = next64
    if next64 >= threshold64:       // signed int64比较
        levelMap[id] = int16(level + 1)
        expMap[id] = int64(next64 - threshold64)
        记录升级日志
    DBA更新此好友的level与剩余exp
    push(id, 新short level, 新int64 exp)
    记录增加日志
NotifyClient(三份结果向量)
```

`0x9E9236–0x9E9299` 只执行一次阈值比较和一次减法，余经验不夹到下一阈值以下、不循环升多级。输入与经验相加为 64 位，不经过 float 或 lround；普通范围外的溢出仍需 C# 提交前校验。
同一个请求可以只更新部分好友；不存在两份记录或阈值越界的成员被跳过。队伍返回空列表时 `0x9E94D3` 仍转构造一包空结果；没有队伍则不发该包。

每个接受成员在 `0x9E92BB` 发 `CDBAgent::Command` 请求，文本为 `Update Friend ID = %d Level = %d Exp = %lld`，参数是此成员 ID、新等级及剩余经验；字符串位于 `0x112BFB8`，经 `reward-consumer-literals.json` 补证。所有成员处理后 `0x9E93D0/0x9E93F0` 构造并通知 ClientUpdateFriendsLevelExp 三向量（int ID、short level、int64 exp）。DB 更新是外部请求，本函数不等待确认、未自动同步另一角色反向关系，消息不是持久化成功证据。

## GainProduceExp：补齐最终修正、一级和阻断

### 最终经验精度和回调

ProduceRankExpFinal 读取角色效果对象 `ch+0x170` 两个 `map<int,int>`：`+0x600/+0x630`，以 sign16 produceType 为键。不存在的键会插入 0；这是被还原函数的行为，MCP 查询没有执行该游戏函数。
`0x98CF8C–0x98CFB8` 的实际算术为：

```text
aF = float32(effect.map600[type])
bF = float32(effect.map630[type])
pctF = float32(aF + bF)
bonusF = float32(float32(pctF * float32(inputExp32)) / 100.0f)
bonus32 = int32(lroundf(bonusF))
final32 = max(0, int32(inputExp32 + bonus32))
if effect.map630[type] != 0 and type in 1..7 and callbackTable[type-1] != 0:
    ch.virtual360(callbackTable[type-1], type)
return final32
```

取整先作用于增量，再加原经验；不是先合成 `exp*(1+pct/100)` 后统一取整。每步 SSE 单精度保留，lroundf 返回只取 EAX 后做 int32 加法和负数截零。100.0f 的 `0xF04490` 字节为 `0000c842`。回调在最终结果返回前，因而下游因 final<=0、rank等拒绝时，回调也可能已经发生；具体虚槽行为没有在本批补读，不能仅据此宣布 buff 已原子消费。
MCP 的名字查找没有找到反编译合成标签 `CSWTCH_2892`，`reward-consumer-literals.json` 明确保留 BADADDR/null；已读汇编确认 type1..7 的 short 表选择和非零条件，但七项表值未恢复，伪代码只保留符号契约。

### 普通记录与升级路径

入口死亡 bit/wordB38、修正后正数与 type1..8 门槛复用 B04 实際首页。`+0x1FD0` 的记录缺失时，`0x9EDD94–0x9EDDEC` 插入 `(type,rankA=1,rankB=1,exp=0)`，再查记录继续。
GameData 虚槽 `+0x118` 返回最大 rank，只有 signed short `max>rankA` 且 `rankA==rankB` 接受经验；`rankA` 是 DBO 参数命名 account_rank 的记录，另一 rank 的完整生产者语义未展开。
虚槽 `+0x110(type,rankA+1)` 查下一等级定义，缺定义日志退出，经验尚未写回。

```text
oldExp32 = record.exp
sum32 = int32(oldExp32 + finalExp32)
record.exp = sum32
threshold32 = nextDefinition.int18
leveled = false
if uint32(sum32) < uint32(threshold32):
    通知最终经验文字
else:
    allowed = CheckProduceRank(type, int16(rankA+1))
    if type == 7 and GetPlayerRoom(ch.roomID)不存在:
        allowed = false
    if allowed:
        rankA = int16(rankA + 1)
        rankB = int16(rankB + 1)
        record.exp = 0 if maxRank<=rankA else int32(sum32-threshold32)
        RefreshProduceRankAttr()
        if nextDefinition.int24 != 0: AddAppellation(nextDefinition.int24)
        通知经验与升级文字
        leveled = true
    else:
        record.exp = int32(threshold32 - 1)
        若与oldExp有差额，则通知夹紧后的差额
UpdateProduceRank(ch, type, rankA, record.exp)
NotifyClient(当前生产rank索引整表，notify_update_buff=leveled)
if leveled:
    ProduceRankLevelUpUpdate(type)
    if type==7: RoomExtend(ch,rankA)
```

经验相加及阈值比较 `0x9EDBDD–0x9EDBF1`；CheckProduceRank `0x9EDE07`、rank双字段增加与剩余经验 `0x9EDE25–0x9EDE53`；阻断夹紧 `0x9EE011–0x9EE033`。本次只升一级，升级后直接转共同保存／通知段，没有重新比较第二个阈值。

UpdateProduceRank 的调用为 `0x9EDCD0`；整表通知 `0x9EDCEE/0x9EDD0F`，仅升级时 `0x9EDD23` 调 LevelUpUpdate。升级属性刷新 `0x9EDE5F`、称号 `0x9EE141`、type7房屋存在/扩展的外围消费者仅确认调用，完整效果/账号传播规则留后续。

`UpdateProduceRank` 对 type1..8 在 `0x88E876` 格式化 `UpdateProduceRank Type= %hd Rank= %hd Exp= %d`，`0x88E888` 以角色 ID 调 DBA Command。此请求保存 rankA 与 exp，不能从命令参数擅自推导角色／账号 SQL 结构；rankB 的跨角色或账号同步消费者仍未读。

### CheckProduceRank 的普通资格门槛

89 条完整汇编补清了阻断原因（`check-produce-rank-asm-000.json`）：先要求 requestedRank 为正、且不高于 GameData 虚槽 `+0x118(type)` 的最大等级。rank=1 直接 true；其他 rank 必须有 `+0x110(type,rank)` 定义，缺定义 false。

| 定义 word+6 条件类型 | 实际检查 |
| --- | --- |
| 1 | `IsAchievementExist(definition.int8)`，该 helper 内部未读 |
| 2 | 查 `ch+0x13D0` 的 ushort mission 索引，key 为 definition.int8 的低16位；有记录时只接受 value==1，没有记录才查历史 bit 集合 |
| 3 | definition.int8 <= sign16(ch.wordB28)，即角色基础等级门槛 |
| 其他值 | 本参考函数直接 true，不等于当前未知类型自动获得支持 |

条件2的后备历史索引取 definition.word0C，有效非负索引按 index/8 与 index%8 查 `ch+0x1460` 字节向量；越界错误日志后 false。机器码保留 signed short 的商/余数运算，不把异常负索引推广为正常资料。value1 的完整任务状态语义、定义的条件字段映射和历史 bit 的填值消费者本批未读。
调用者在此 bool 外还追加 type7 房屋存在 gate；不能把 CheckProduceRank=true 当作所有生产等级均可立即升级。

## 本地接入契约与明确缺口

| 层 | 可重建的候选算法 | 不可直接复制的内容 |
| --- | --- | --- |
| 候选奖励 | 沿 B04 Give 的精度与独立门槛 | 当前静态列/类型/倍率尚未映射 |
| 币种接受 | 分币种 cap 策略、accepted量、正负检查、请求累積在截量前 | 旧11/18/201等类型、消息编号、内部累积政策 |
| 好友经验 | 双索引资格、int64阈值、最多一级、按接受成员结果通知 | 当前好友定义/阈值、队伍helper资格和反向同步 |
| 生产经验 | 双rank门控、修正精度、最多一级或threshold-1夹紧、成就/任务/等级资格、状态通知 | 当前type/字段/阈值与资格helper/属性刷新消费者 |
| 持久化 | 按真实接受结果原子保存本地状态，再通知 | 旧 DBA 文本协议、异步成功假设和失败不回滚行为 |

本地保留现有 SQLite 事务与 `ClientResourceCatalog`。当前 Gold 操作位于 StrengtheningStore 的 ExtendedProperties key1，不能用未经当前客户端验证的旧币种通知替换。币种、好友双索引与生产rank需要各自业务模型；接受结果至少带 requested/accepted/newState，而不只返回 bool。记录 DB requested/committed/error，避免把发送命令和日志称为已持久化。

剩余入口明确保留：AccumulateDKP@0x9DF5E0；GetLocalMembersID@0x9C0800 的内部资格；好友阈值数组填值、关系建立及反向同步；生产回调表值/虚槽、IsAchievementExist与任务历史状态生产者；ProduceRankLevelUpUpdate@0x9D1B80、RefreshProduceRankAttr@0x9E3B20、AddAppellation与房屋扩展；GetMaxValue 逐分支汇编/数组来源；CDBAgent::Command@0x87EBC0 后的实际数据库接受／确认。Family/201等外部币种没有扩展；不进入 B06 或修改服务实现。

## 原始索引与验证

| 证据 | 私有文件 |
| --- | --- |
| 健康、身份、实际调用清单 | server-health.json、input-identity-call-inventory.json |
| 当前来源与字段字典 | current-db-source-probe.json、current_probe.py |
| Coin 失败与完整汇编 | gain-coins.json、gain-coins-asm-000/128/256/384.json |
| Friend 失败与完整汇编 | gain-friend-exp.json、gain-friend-exp-asm-000/128/256.json |
| Produce 页128之后 | gain-produce-exp-asm-128/256/384.json；页0为 B04 reward-submit/gain-produce-exp-asm-000.json |
| Produce修正与保存请求 | produce-rank-exp-final.json、produce-rank-exp-final-asm-000.json、update-coins.json、update-produce-rank.json |
| 最后普通门槛/字节与查找缺口 | coins-get-max-value.json、check-produce-rank.json、check-produce-rank-asm-000.json、reward-consumer-literals.json |
| 完整性 | response-integrity.json，含响应 SHA-256、meta、错误与分页计数；job/log同目录 |

**本批分析已完成，MCP 查询停止。**完整性清单共22份响应，无工具 isError、服务输出截断或实际行数不符；2份失败反编译与2份局部变量警告保留。名字查找 BADADDR/null 是明确未恢复表值，不算查得常量。原始记录与研究报告不表示上述消费者已接入或实机验收；报告单文档 pre-commit 后冻结，统一工程检查由根任务执行。
