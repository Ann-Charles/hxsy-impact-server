# V15 普通怪死亡、经验与掉落代码还原（B01）

日期：2026-10-08。范围：只读研究参考 ZoneServer 的普通怪路径；本轮未修改服务端、业务数据库、字段字典或 IDB，未运行参考包程序。

## 已确认的结论与适用边界

本轮已闭合普通怪死亡的两阶段调用、保留奖励归属 ID 的回退规则、实际经验公式、普通物品累计权重抽选，以及生成宝物后“落地／自动拾取失败再落地”的分支。死亡后的任务相关调用与 MissionServer 输出也确实存在，但具体任务宏消费者、客户端通知 RMI、物品事务及普通怪重生算法尚未展开。

这些是 **V15 样本代码证据**。Impact 当前库中同 ID 的原值与结构可以对照；不能把旧版地址、内存偏移、公式参数、抽选边界直接认作 Impact 官服规则。尤其不能把当前 `C_DropItem.field_003` 当成抽选次数：本次查到的 V15 读取器跳过源列 2／3，次数来自后续组头。

## 样本与验证方式

| 对象 | 来源与完整 SHA-256 |
| --- | --- |
| V15 参考包 | `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`；`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| V15 ZoneServer | 基址 `0x400000`；`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact game.bin | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前 Impact PackageIndex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前规范资料库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SQLite URI `mode=ro` |

参考包版本“V15.001.01.16”为作者标签，非包内独立确认的当前版本。沿用 [野外怪配置比较](v15-wild-monsters-reference.md) 中的包内路径及来源登记。

本轮先执行 `uv run --frozen task ida:check -- --port 13338` 并成功握手，之后仅通过项目 `ida:read -- <job.json> --port 13338` 的显式 MCP 端点读取。该端口为此参考样本研究的授权端点；当前客户端研究仍按工作区默认 13336。独立查询再次核验模块名与完整哈希，归档于下述 `identity-killedby-calls2.json`；未使用绑定到其他数据库的内置工具。

本文地址均为该 ZoneServer 的 VA；RVA = VA − `0x400000`。下述 `+0x...` 均为此样本内存偏移，非数据库源列。

| 实际函数 | VA | RVA | 本轮证据 |
| --- | --- | --- | --- |
| CBiology::KilledBy | 0x940280 | 0x540280 | 全 398 条汇编，4 页 |
| CBiology::Die | 0x946620 | 0x546620 | 完整反编译 |
| ILifeEntity::Die | 0xA3B270 | 0x63B270 | 完整反编译 |
| CEventEradicateMonster 构造 | 0xD06D00 | 0x906D00 | 完整反编译 |
| CEventEradicateMonster::Execute | 0xD067F0 | 0x9067F0 | 完整反编译 |
| CBiology::GiveReward | 0x942AB0 | 0x542AB0 | 调用摘要、入口与选定汇编窗口；未完整恢复所有筛选 |
| CBiology::GiveExp | 0x946D20 | 0x546D20 | 全 312 条汇编，2 页 |
| CCharFormula::ExpDeclineRate | 0x981CE0 | 0x581CE0 | 完整反编译；从内部地址查询后核验实际入口 |
| CCharFormula::ExpForTeamRate | 0x981ED0 | 0x581ED0 | 完整反编译 |
| CBiology::GiveItem | 0x948AB0 | 0x548AB0 | 调用摘要与实际分支汇编窗口 |
| CDropItemQuery::Deserialize | 0xC843E0 | 0x8843E0 | 全 102 条汇编 |
| CDropItemQuery::GetValue | 0xC83F80 | 0x883F80 | 完整反编译 |
| CBiologyDBO::SetDropItemDataFromDB | 0x87FFC0 | 0x47FFC0 | 完整反编译 |
| CItemFactory::GenerateDrop | 0x4BFF50 | 0x0BFF50 | 全 227 条汇编，2 页 |
| CItemFactory::ReBuildNormalDropTable | 0x4BF620 | 0x0BF620 | 重叠分页合成完整反编译 |
| CItemFactory::DropTreasure（biology 重载） | 0x4CD660 | 0x0CD660 | 全 236 条汇编，2 页 |
| CBiology::EradicateMonster | 0x949490 | 0x549490 | 完整反编译 |

## 普通死亡状态与延迟结算

### KilledBy → Die

`KilledBy@0x940280` 在 `0x9402AB` 先调用 `LifeEntityCanDo@0x573CA0(action=0)`，失败即返回。普通路径执行：

1. 解析传入 killer：非空通常使用实体 ID `+0x38`；满足宠物类型掩码 `0x40B` 且主人指针存在时换成主人；空 killer 且 fallback ID 为正时尝试按 ID 取实体。这里只确认解析后的 ID，未恢复归属字段的全部写入者。
2. `0x940348` 调用 `DeadTrigger@0x573710`，随后 `0x940358` 调用 `SummonMonster@0x93E350(type=2,killerID)`。这两个真实调用存在；本轮未还原其脚本／召唤消费者，不能据名称补造规则。
3. `0x94059F` 经虚槽 `+0x178` 调用 `CBiology::Die@0x946620`。
4. 构造 `CEventEradicateMonster@0xD06D00` 并在 `0x940600` 经实际虚槽 `+0x80` 调用 `AddUpdateEvent@0x93D5A0`；随后写 `mob+0x474=1`。该字节保持偏移名，未命名为跨版本状态字段。

`CBiology::Die` 会取消当前 AI 更新事件、构造并广播死亡指令（`0x946805`），再调用 `ILifeEntity::Die@0xA3B270`（`0x946815`）。后者实际执行 `LifeEntityDo(action=0)`、移除更新事件类型 47、`StopFightingDueToUnconscious`，以及节点回调。因此它包含服务器状态切换与停战，并非仅发客户端动画。action 0 的正式枚举名尚未单独恢复。

Die 还构造候选 ID 集合 `mob+0x408`：一个模板类别分支直接加入 killer；其余分支在相关 AI 标记允许时遍历战斗关系容器，取 `IsA()==7` 且关系值为正的角色 ID 加入集合。关系值的写入者未追，不能把“正值”直接命名为伤害量或仇恨量。特殊宠物、浮空、PVP、竞技场等旁支不在本轮普通规则中混用。

### 延迟事件与一次执行的阶段门控

事件构造函数记录怪物 ID、killer ID、节点、server ID、handle／reason；`0xD06D84` 将事件时间的微秒部分加 `500000`，以 `1000000` 商／余数规范化，即相对其基础事件时间加 **0.5 秒**。基础实时事件取时实现本轮未展开。

`Execute@0xD067F0` 先按 ID／节点寻找怪物，并使用 `event+0x40` 阶段值：

```text
若怪物不存在：记录并返回
若事件阶段已经非 0：
    移除更新事件 type 36
    EradicateMonster
    返回

事件阶段 = 1
若有 MissionServer 且 handle 有效：
    ComposeOutput(死亡相关报告字段)

若 event.killer_id != 0 且 mob.IsA() == 11：
    reward_id = mob[+0x75C]
    若 reward_id == 0：
        reward_id = event.killer_id
        mob[+0x75C] = reward_id
    mob.GiveReward(reward_id)

普通非 Boss 分支：
    移除更新事件 type 36
    EradicateMonster
```

核心归属证据在 `0xD06AF3–0xD06B0D`：**已有奖励 ID 优先，仅为零时回填 killer ID**。因此不能概括为“最后一击总是获得全部奖励”。`+0x75C` 的第一写入者／完整归属策略仍待后续批查证。

阶段值避免同一事件的再次 Execute 重复奖励，但本轮没有证明全局可抵御所有重复构造／跨进程重试；C# 实现仍应独立设计死亡提交与结算幂等键。Boss 分支保留事件并延迟约 30 秒属于特殊分支，本轮不移植。

## 奖励候选、实际分派与任务交接

`GiveReward@0x942AB0` 入口解析奖励 ID，宠物分支会取主人；随后遍历 Die 留下的 ID 集合并尝试 `GetCharacter(id,node)`，用集合去重，同时收集队伍。代码中确有 `GetLocalMembers`，以及将归属角色插入奖励集合的 `0x943965–0x943982`。但该大函数反编译失败，本轮仅恢复必要窗口，**未完全恢复全部距离、队伍、节点标记与资格条件**。

在 `0x9430F5`，`mob+0x7C4` 的 `0x08` 位为真才进入此组物质／经验奖励调用；逐一经虚表核验实际消费者：

| 调用点 | 虚槽 | 实际消费者 |
| --- | --- | --- |
| 0x943114 | +0x3F8 | GiveExp@0x946D20 |
| 0x943127 | +0x400 | GiveItem@0x948AB0 |
| 0x94313A | +0x408 | GiveGold@0x93DA80 |
| 0x94314D | +0x410 | GiveDKP@0x93FD80 |
| 0x943160 | +0x418 | GiveProduceExp@0x93DD80 |
| 0x943173 | +0x428 | GiveHeroIntegral@0x93F7F0 |

另有经验专用候选集合在 `0x9435AB` 调用 GiveExp。本文仅确认调用和传参，不声称金币、DKP 等公式已经恢复。

奖励后，实际执行 `SetMonsterKillActivity`（`0x943468`）、`SetMonsterCoupleMission`（`0x94353C`）、`CCharacter::HandleREKillMonster`（`0x943559`）；`0x9436F1` 将含 server／node／monster 模板 ID、坐标和角色 ID 向量的命令交给 MissionServer 的 ComposeOutput。这证明任务／活动交接存在；具体命令消费者、任务条件与奖励事务未读，不能按方法名认作完整任务机制已还原。

## 实际经验算法

### 等级差衰减与队伍加成

`GiveExp@0x946D20` 取 `monsterTemplate+0x24` 的正整数作为基础经验，非正值返回；以角色与怪物等级调用 `ExpDeclineRate@0x981CE0`。该公式已完整恢复，下面 p52／p56／p60／p64 表示旧样本 `AllFormulaParas` 的**十进制字节偏移**，尚未查取参数值及当前 Impact 对应来源：

```text
若 chLevel == mobLevel：
    decline = 1
若 chLevel > mobLevel：
    penalty = signed_short(lroundf((chLevel - (mobLevel + p52)) * p56))
否则：
    penalty = signed_short(lroundf((mobLevel - (chLevel + p60)) * p56))
decline = (100 - clamp(penalty, 0, 100)) / 100.0
```

若角色有队伍，`0x946D9B` 调用 `GetLocalNodeSize(nodeID,exclude_id=当前角色,count_unconscious=true)`，然后 `ExpForTeamRate@0x981ED0` 返回 `members*p64/100.0`；未看到除以人数分摊基础经验。

### 两种经验与归属系数

完整汇编确认归属系数：角色 ID 等于 reward ID 或 `IsMyTeam(rewardID)` 为真时为 1；其余为常量 **0.3**（实际 float `0.3000000119`）。这只是已经入选的接收者的倍率，不意味着任意路人都自动获得经验。

令：

- `base = templateBaseExp * decline`。
- `nodeBonus = nodeConfig[+0x12C] * 0.01`。
- `teamBonus` 为上述队伍公式。
- `sharedBonus` 为 FunctionSwitch 26 打开时，队伍关系／等级资料路径加出的修正；完整字段映射待验证。
- `A` 为角色属性对象 `+0x49C` 的条件修正；`B` 为 `+0x490` 的条件修正；`C` 为 `+0x488` 修正，非零分支上限 1。这些旧偏移本轮不命名为当前属性字段。
- A／B 分支分别有概率门控，调用 `GetShortRand(100)`，通过后修正上限 5；随机生成器的精确边界／均匀性未独立展开。

实际两组 `lroundf` 计算为：

```text
expertExp = lroundf(base * (1 + min(5, nodeBonus+A+teamBonus+sharedBonus)) * creditFactor)
normalExp = lroundf(base * (1 + min(5, nodeBonus+B+C+teamBonus+sharedBonus)) * creditFactor)
```

证据：`0x947003–0x94702F` 第一组累加／舍入，`0x947062–0x94709C` 第二组。代码先调用击杀／时间／副本时间记忆方法；仅 normalExp > 0 时调用 `GainExp(normalExp,0)@0x9470E6` 和 `GainWeaponExpertExp(expertExp,0)@0x9470F8`。当前经验等级表入库并不等于上述参数与修正语义已确认，不应在当前服务端直接硬编码 0.3／上限 5。

## 掉落资料读取与运行累计表

### 旧读取器恢复出的源列

`Deserialize@0xC843E0` 读取 ID 后实际推进一列再 `Skip(2)`，即源列 2／3 被此消费者跳过。后续读取列 4 的 double，以 `value*1,000,000+0.5` 截断为整数，随后读取列 5／6。正式字段意义尚未逐个消费验证。

`GetValue@0xC83F80` 的随后组头／记录结构如下。列号仅为按该旧读取器推进得到的 1-based ordinal：

| 源列 | 旧样本消费者确认 | 当前 Impact 状态 |
| --- | --- | --- |
| 1 | ID | client_key/client_id 查询已确认 |
| 2／3 | 此读取器跳过 | 保留原值；列 3 不能据此称抽选次数 |
| 4 | double→整数百万刻度，Data+0x04 | 未确认完整业务用途 |
| 5／6 | integer→Data+0x08／+0x0C | 用途待验证 |
| 7 | byte→Data+0x10，后由 SetDropItemDataFromDB 写运行 count | 当前同 ordinal 语义待当前版读取器核验 |
| 8 | 跳过 | 待验证 |
| 9 | double→整数百万刻度，Data+0x14 | 完整用途待验证 |
| 10+4k／12+4k／13+4k，k=0..29 | 30 组普通 itemID／quantity／weight；每组第二列跳过 | 当前结构与非空值相容；语义候选 |
| 130+4k／132+4k／133+4k，k=0..4 | 5 组额外 itemID／quantity／weight | 当前语义及额外算法待验证 |

记录 ID 会走实际资料查询，无效 ID 跳过其余三列；有效非零 ID 才加入列表。权重按 `int(value*1,000,000+0.5)` 转换。当前存在大于 ushort 的道具 ID（例如 40727 行中 130102），而旧查询会截为 ushort；因此不能把旧版类型宽度原封不动用于当前资料。

`SetDropItemDataFromDB@0x87FFC0` 将每个非零权重加入 running total，再以累计值作 std::map 的 key，存 itemID、quantity、原权重及 item 元数据。关键累计与插入在 `0x88006B–0x880094`。运行 count 从输入 `Data+0x10` 拷贝；这与当前列 3 原值不是同一证据。

完整 `GetAllMonsterDrops` 初始化消费者未恢复，尚不确定某些空 count 的默认覆盖、表关联及额外分组填充；本轮未修改当前库字典。

### 普通抽选算法已恢复

`GenerateDrop@0x4BFF50` 的标准累计表路径（特殊重建路径另述）：

```text
group = table[eDropType]
count = fixed_count > 0 ? fixed_count : group.count
若 count <= 0：返回

range = max(group.totalWeight, max(0, trunc_float((1-add_drop_rate)*100000000)))
重复 count 次：
    roll = range == 0 ? 1 : 1 + random() % range
    若 roll > group.totalWeight：本次空掉落，继续
    node = group.cumulativeMap.upper_bound(roll)   // 严格 key > roll
    若 node 不存在：本次空掉落，继续
    查 item 模板；无效模板则记录并跳过
    若特定 FunctionSwitch／元数据条件禁止该物：跳过
    将模板与 quantity 加入输出组
```

对应代码：分母修正在 `0x4BFFCD` 起；取随机数／余数在 `0x4C0029–0x4C0035`；总重空区间在 `0x4C003D`；树比较 `0x4C006C–0x4C006F` 使用严格 greater-than 搜索。**不能悄悄改成 key >= roll 的常见轮盘实现**：roll 恰好等于某累计边界时会进入下一个区间，等于末尾累计总重时找不到节点。

每次抽选后未移除候选或修改权重，因此可重复抽到相同道具。低于修正分母的总权重保留空掉落概率；不是先把所有权重重新归一到 100%。FunctionSwitch 17 与选中项元数据 8012／8013 的禁止分支也存在，但这两个值并非从 itemID 槽取出，语义待查。

例如权重 17／17／17／16／16／17 会形成百万刻度累计 17M／34M／51M／67M／83M／100M。该例说明算法如何使用输入，不证明当前服务器应抽几次或沿用上述边界。

### 每物品修正表与普通 GiveItem 入口

FunctionSwitch 53 非零时会调用 `ReBuildNormalDropTable@0x4BF620`；已恢复其重建算法，但 GenerateDrop 中复制表的完整生命周期与该开关启用配置未全恢复：

- 按 itemID 查角色属性中的修正表，把数量修正加到 quantity，把权重修正加到 weight。
- 有权重修正的正权重项单独组成修改组，其余组成普通组。
- 修改组总权重 A > 100M：按 100M/A 缩放修改组，舍弃普通组；A == 100M 同样舍弃普通组。
- 0 < A < 100M 且 A+B > 100M：普通组按 (100M-A)/B 缩放；否则保留。
- 按修改组再普通组顺序重建累计表。此算法不是无条件归一化所有组。

普通 `GiveItem@0x948AB0` 的实际入口在 `0x948C79` 调用 GenerateDrop：eDropType=0、table=`mob+0x840`、fixed_count=0；killer 参数使用 `GetCharacterAll(rewardID)` 查到的归属角色，接收者是另一参数，因此不能把“影响权重的角色”与“本次收取者”自动等同。

add_drop_rate 取本次接收角色属性 `+0x494`，加节点配置 `+0x134*0.01`；不属同队的非归属接收者，在部分模板类别以外再加 -2；最后仅限上限 0.5。具体字段、模板类别与当前 Impact 适配仍待验证。额外次数／额外掉落调用存在，本轮不宣称全部已还原。

## 宝物生成、自动拾取与落地

`GiveItem` 迭代输出，`0x948E37` 调用 DropItemQuality，`0x948E52` 调用 biology 重载 `DropTreasure@0x4CD660`。后者的 236 条汇编已全部分页查看：

1. `0x4CD687` 从模板 Clone，设置品质／组合／数量等实例信息。
2. 读取怪物 AI 配置一个 bit（旧调试名 `bMonsterTreasureDropGround`，配置位语义仅属旧样本）；`0x4CD79B` 创建带 owner 的 Treasure。
3. ground 位真：取怪物坐标／`DropTreasureOnFloorPos@0x48C450`，再 `CTreasure::DropOnFloor@0xA8FA00`。
4. ground 位假：`0x4CD965` 调用 `PlayerPickUpTreasure@0x4CB9C0`，参数 elf_pet=null、is_test_distance=false、notify_players=true。成功返回 true；失败后 `0x4CD979` 起也走取落地点、DropOnFloor。
5. 因此“怪物掉落总是只生成地面物品”与“总是直接塞背包”都不覆盖这段旧代码实际分支。

本轮只追到实际拾取入口和通知参数，未恢复 PlayerPickUpTreasure 的背包事务、容量失败码、归属验证、客户端 RMI 序列、宝物寿命与地面可拾取规则。函数返回 false 也可能表示成功落地而未自动拾取，不能把 DropTreasure 的 bool 直接命名为“是否产生掉落”。

## 清理与重生边界

`EradicateMonster@0x949490` 会清战斗关系，按节点分支调用 `CNode::UnRegMonster`（`0x949617`），从 Zone 的 ID→monster 容器移除（`0x949536`），调用 `IGameObj::RemvoeSeenListFromAll`（`0x94953E`），节点回调／释放并销毁实体。

这证明死亡结算后有服务端对象清理与可见列表移除，**没有证明普通刷新点自动创建下一只怪的时间与状态机**。UnRegMonster 后生成器／场景事件的具体消费者留待下一批；不按常见 MMO 模式补写“固定 N 秒重生”。PVP、宠物、Boss、精英、活动与副本回调也未合成统一普通规则。

## 当前规范库对照与最小接入建议

先读取 source_tables、source_layouts、field_dictionary 再按 client_key 查询，原始审计见 `current-static-probe.json`；未把自增 id 当客户端 ID。

| 当前来源 | 版本／记录／列数 | 来源 SHA-256 |
| --- | --- | --- |
| C_Biology.ini | V.11／27006／71 | 10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450 |
| C_DropItem.ini | V.2／10370／149 | bf28599c23b05c30a749f4d02979ca37198db581000fc402d30026f1f088daa6 |
| C_Level.ini | V.34／150／97 | ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5 |
| C_Mission.ini | V.3／3391／30 | 47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0 |

当前 C_DropItem 除 ID 来源标记外，多数字段仍 unverified。三个核验例：

- 40323：field_003=3，30 个普通候选槽均为空；不能为其发明初始掉落，更不能从“3”推三次抽选。
- 41071：field_003=1；候选 10067–10072、数量 1、权重 17／17／17／16／16／17。field_007 为空；旧读取器证据不能直接确定当前抽选次数。
- 40727：field_003=30；非空候选可按四列结构对应，含 130102 等当前高位 ID；类型宽度需按当前资源与读取器适配。

旧包 S_DropItem 来源 SHA 为 `26b240ab6ebb019249357e869408bc0ec92885726b1f456e3c2d77c15fe9df9d`，配置比较已在 [野外报告](v15-wild-monsters-reference.md) 登记；本轮不重新导入成并行运行资料。

当前实现已有可保留基础：`ClientDataCatalog.cs:9–12` 的按客户端 ID 查询、`ClientResourceCatalog` 的原资源接口，以及 `InventoryStore.cs:233–254` 的容量／堆叠逻辑与 SQLite 事务。当前 `LocalSceneState.cs:13` 场景对象仅身份／坐标，没有这条死亡结算链，见 [世界实现差距审计](v15-implementation-audit-world.md)。

最小补齐顺序建议：

1. 在共享场景实体加入权威 HP／存活／死亡阶段、奖励归属与参与候选快照，死亡提交后统一排结算事件；用死亡序号作为幂等键，先验证单怪不会重复发奖。
2. 从当前规范库建立只读掉落业务接口，保留 client_id 与 source ordinal。先核验当前 count／百万刻度／普通池字段再接抽选；将随机源注入算法，覆盖空池、边界、重复抽选、高位 ID。XP 参数从当前来源确认后再接，不能把旧常量散写成物品个案。
3. 复用现有背包堆叠与事务基础，建立成功入包／容量失败回落地两种结果；击杀事件只给确认过的当前任务消费者。具体通知 RMI、地面拾取与重生消费者继续由后续批恢复，尚未确认时明示能力缺口。

## 原始证据索引与完整性

本轮全部 job、日志、辅助只读脚本及 MCP 原始结果独占：

`work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/death-loot/`

| 证据组 | 原始结果文件 |
| --- | --- |
| 身份／当前库 | identity-killedby-calls2.json；current_probe.py；current-static-probe.json |
| KilledBy 全汇编 | killedby-disasm-000.json／120.json／240.json／360.json |
| 死亡／延迟事件 | biology-die.json；life-die.json；eradicate-ctor.json；eradicate-execute.json；update-event-ctor.json |
| 实际虚槽／奖励窗口 | reward-drop-calls.json；reward-dispatch-constants.json；give-reward-disasm-000.json |
| XP | give-exp-disasm-000.json／160.json；candidate-exp-formula.json；exp-team-rate.json |
| 资料读取／累计 | drop-deserialize-disasm.json；drop-query-getvalue.json；drop-from-db.json |
| 抽选／修正 | generate-drop-disasm-000.json／160.json；rebuild-normal-drop.json；rebuild-normal-drop-tail.json；drop-rate-constants.json |
| 物品调用／落地 | give-item-gold-calls.json；give-item-entry-windows.json；drop-treasure-disasm-000.json／130.json |
| 对象移除 | eradicate-monster.json |

KilledBy／GiveReward／GiveExp／GenerateDrop／GiveItem／DropTreasure 等若反编译失败，失败输出原样保留，使用 MCP 分页汇编补证；未用更改类型或 IDB 修复。GetValue 的反编译参数签名明显有噪声，仅以实际流推进与调用参数解释列位。选定汇编窗口保留实际地址，未将调用摘要当作完整函数控制流。

分页输出检查了 MCP 顶层 `_meta.ida_mcp.output_truncated`；全文采用小页。ReBuildNormalDropTable 的工具本体 `truncated:true` 与 cursor.done 不能等同全文，已用 offset 195 尾页与前页重叠覆盖至总 296 行；GiveReward 仍只作局部还原并明确其限制。完整掉落通知／金币公式／任务宏执行／普通刷新生成器尚未恢复，不以符号名替代算法证明。

## B02后续补读

[仇恨与归属](v15-hate-ownership-reconstruction.md)补足`mob+0x75C`普通受伤路径的首次写入，
并从写入者确认关系节点`+0x30`是累计仇恨值；死亡时的正值角色集合仍只算奖励候选，
完整GiveReward资格尚未恢复，不能归纳成最后一击或固定归属独占。
[出生与刷新边界](v15-monster-spawn-reconstruction.md)补读死亡跨服务报告、实体注销和出生命令；
外部生成点计数/刷新时钟仍未恢复。本页保留B01证据范围，新研究没有接入本地服。
