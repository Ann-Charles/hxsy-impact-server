# V15普通角色经验阈值与潜力点消费者（B05）

日期：2026-10-08。本批接续[B04基础成长](v15-base-growth-reconstruction.md)及
[B03奖励资格](v15-reward-qualification-reconstruction.md)，聚焦经验修正、阈值装载和
攻击/防御潜力点（PP）取得、重算与保存。只读研究和文档，未修改业务代码、资料库、IDB或运行服务。

## 样本与范围

- ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块ZoneServer，ELF64，base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  本文VA/RVA/对象偏移仅属该样本，RVA=VA−0x400000。
- 开始执行`uv run --frozen task ida:check -- --port 13338`，只经显式项目
  `ida:read -- <job> --port 13338`小批查询。`input-identity.json`及`server-health.json`
  核对模块、基址、完整哈希和会话就绪；不使用绑定其他样本的工具。
- 本批raw：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-05/experience-points/`。
  下文短文件名相对此目录，复用B03/B04另注明来源。

当前规范库为`work/runtime/sqlite/impact_client_18_0_1_58.db`，查询URI mode=ro。
先查dataset、source_tables/source_layouts、field_dictionary及选定原键例子，
结果保存在`current-source-metadata.json`；没有创建运行资料副本或改字段字典。

| 当前来源 / SQL表 | 布局 / 行数 | 原文SHA-256 |
| --- | --- | --- |
| C_Level.ini / data_level | V.34 / 97列 / 150行 | ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5 |
| C_Parameter.ini / data_parameter | V.1 / 3列 / 976行 | d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831 |
| C_WeaponExpert.ini / data_weapon_expert | V.1 / 18列 / 66行 | 9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3 |

规范库绑定当前game SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`与packageindex SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
上表非键语义仍主要unverified，旧端消费不能直接登记为当前confirmed。

## ExpFinal已读部分与本批边界

B03已保存ExpFinal `0x98D0C0 / RVA 0x58D0C0`完整123条汇编；本批复用
`reconstruction/batch-03/reward-qualification/exp-final-asm-000.json`、`exp-final.json`及
`command-types-and-xp-width.json`，没有重发全量读取。
B03已经还原实际数值修正，未解释第二map触发的虚槽0x360消费者；本批另补此入口。

普通有限输入的真实数值算法是：

```text
A = effect.rate_map_A[exp_type]  // int32, absent key inserts 0
B = effect.rate_map_B[exp_type]  // int32, absent key inserts 0
percentage = f32(float(A) + float(B))
extra = lroundf(f32(f32(percentage * f32(exp64)) / 100))
result64 = max(0, exp64 + extra)
```

`0x98D0C2`的字节`f3 48 0f 2a c6`确认输入为signed int64转换float32；
反编译中的int32/指针形参显示不可靠。`lroundf`半值远离0；主经验仍以int64相加，
额外量经过float32并可能损失精度。此处不是直接把整个exp先转换成float再加百分比。
示例：exp=101、A+B=50时extra=51，结果152。

B非0且exp_type在0..2时调用owner虚槽0x360；本批读取原switch表
`0x1126C24`的三个signed short，依次为2、3、4。
exp_type=-1是map中的另一个int键，不在该无符号0..2条件内；SetLevel不能当普通怪物奖励类型。
本批不沿此处扩展武器熟练、生产、情侣等独立经验系统。

真实CCharacter虚槽0x360指向ClearOnceEnchant `0x9F0600 / RVA 0x5F0600`，
其34行反编译完整。它先调用尚未展开的ILifeEntity::ClearOnceEnchant，然后在type2/3/4分支
将effect第二map（+0x5D0）中键param的值写0：`0x9F069D`取项、`0x9F06AC`写回。
此调用传type=上述switch值、param=exp_type，第一map保持原值。因此第二map在本次计算中
参与百分比，随后被清0；不能把它与持续修正合并成一个永不消费的倍率。
清理发生在ExpFinal内，先于GainExp对final_exp<=0的后续拒绝；异常输入下也可能清理贡献。
基类消费者未读，不据此声称所有对应buff已完整回滚或发出当前Impact移除消息。
证据为`formula-and-threshold-binding.json`、`xp-consumer-slot-and-loading.json`、
`clear-once-enchant-000.json`。

## 经验进度分档与GetLevelPP

GainExp前半汇编复用B04 `growth/gain-exp-asm-000/100.json`，本批通过MCP读取
其`0xF363C0`常数，真实值为float32 **4.0**（`xp-consumer-slot-and-loading.json`）。
普通有效阈值下的分档计算为：

```text
old_bucket = trunc_int32(f32(f32(float32(old_exp) / float32(threshold)) * 4))
new_bucket = trunc_int32(f32(f32(float32(min(old_exp + final_exp, threshold))
                                / float32(threshold)) * 4))
for bucket in old_bucket+1 .. new_bucket:
    if attack_flags[level][bucket] > 0: GainAtkPP(1)
    if defence_flags[level][bucket] > 0: GainDefPP(1)
```

这是0/25/50/75/100%五个位置中的跨档奖励，不是每增加1%授点。
分子/分母都先转换float32，再除、乘4、向0截断，不能替换成无限精度整除。
实际旗标消费者在`0xA05AE8–0xA05B22`，每个通过档最多调用一次加1；
源列表怎样装进旗标向量由下文loader消费链决定。

GetLevelPP `0x9CB1D0 / RVA 0x5CB1D0`本批115行完整反编译，
读取累计已取得的攻击/防御总点数，而非六项已分配点数：

1. 两输出先清0。
2. 函数局部静态max_level第一次调用时从`lroundf(P@0x58)`初始化，之后不在此函数重取。
3. 角色基础word等级高于该cap时，**直接写回角色等级为cap**，不是只限制临时查询键。
4. 用等级精确查Zone的累计PP map，命中复制节点pair中的攻击/防御总点数。
5. 缺项AssertLog；等级>1时，回扫对应攻击/防御旗标向量index1..level−1，
   每个值**等于1**的元素各加1，作为 fallback 总量。

证据：`get-level-pp.json`；cap写回`0x9CB207–0x9CB212`，
累计pair复制`0x9CB25F/0x9CB264`，fallback旗标判断`0x9CB2EE/0x9CB32E`。
GetLevelPP调用本身有修改角色状态的副作用，本报告不把它包装成纯只读getter。
当前适配可以把“有效PP等级”和角色等级分离为明确政策，但不能声称旧端这么做。

本批尚未把P@0x58直接解释成当前client_id22；需要参数装载器证明索引，再分别核对当前值。
缺PP map项时fallback仍依赖旗标向量有效长度，已读函数没有为每个层级再做完整越界拒绝。

## 阈值装载与选行

InitWorld真实调用绑定在`formula-and-threshold-binding.json`：

| 字段位置（仅V15） | 装载调用VA | 装载器VA / RVA | 已确认来源 |
| --- | --- | --- | --- |
| Zone+0x940 | 0x61C21A | LoadLevelExp 0x89EF10 / 0x49EF10 | CLevelData+0x08，64位阈值 |
| Zone+0x958 | 0x61C226 | LoadSurvivalLevelExp 0x89F300 / 0x49F300 | CLevelData+0xD0，64位阈值 |
| Zone+0x9D0/+0x9E8/+0xA00 | 0x61C24C | LoadLevelPP 0x89F450 / 0x49F450 | 攻击旗标、防御旗标、累计PP表 |
| Zone+0xA30 | 0x61C258 | LoadFriendLevelExp 0x89F060 / 0x49F060 | 与上述两套经验向量分离 |

GainExp根据owner+0xB38是否非0选择+0x940或+0x958，普通已读分支检查值1；
第二个是SurvivalLevelExp，不能根据相邻函数名误写为FriendLevelExp。
本批没有进一步解释该标志或当前版本的模式切换。

LoadLevelExp和LoadSurvivalLevelExp各89条汇编完整，只有取定义值的位置不同：
`0x89EF99`取+0x08、`0x89F389`取+0xD0，再存入64位vector。
它们都从GameData取得同一等级map，用`lroundf(P@0x58)`调整vector长度：
新增位置初始化为0，缩小时更新尾指针；已有保留位置不清零。
逐map项读byte key，key非0时index=key−1，key0时index=0；
index小于vector长度才写，否则跳过该项并继续。不是按map迭代计数直接push。

```text
size = lroundf(P_at_0x58)
resize(thresholds, size, appended_value=0)
for level_key, definition in ordered_level_map:
    index = 0 if level_key == 0 else unsigned_byte(level_key - 1)
    if index < size:
        thresholds[index] = int64(definition.threshold_field)
// GainExp uses thresholds[character.level].
// Thus level L uses source key L+1; source key 1 at index 0 is not its next-level threshold.
```

普通loader消费+0x08，对应B04 Deserialize原ordinal2的写入位置；
本批证明其进入int64经验vector的职责，字段文本解析重载及溢出处理未展开。
Survival的+0xD0原ordinal尚未恢复，不按当前同位置字段推测。
两装载器没有在已读函数中拒绝0/负阈值，缺行新位置留0；
当前业务应提交前验证合法阈值。这是适配建议，不声称旧端具备该拒绝。

## PP列表装载、累计表与修复策略

LoadLevelPP完整329行，由`load-level-pp-000/130/260.json`三页覆盖。
它用`lroundf(f32(P@0x58 + 1.0))`调整两个vector<vector<int>>外层长度；
每个等级map项仍用key−1作为index，超过外层长度时直接return，后面等级不再处理。
每个有效内层调整至5个int，追加位置写0；已有位置保持，不先清空。

来源攻击列表是定义+0x30、防御列表是+0x48，B04已经读到原ordinal10/11
用分号拆正整数后存入这两个vector。普通新建容器的实际算法为：

```text
total_attack = total_defence = 0
for level_key, definition in ordered_level_map:
    index = 0 if level_key == 0 else unsigned_byte(level_key - 1)
    if index >= outer_size: return
    resize(attack_flags[index], 5, appended_value=0)
    resize(defence_flags[index], 5, appended_value=0)
    for progress in definition.attack_progress_list:
        attack_flags[index][trunc_toward_zero(progress / 25)] = 1
    for progress in definition.defence_progress_list:
        defence_flags[index][trunc_toward_zero(progress / 25)] = 1
    total_attack += length(definition.attack_progress_list)
    total_defence += length(definition.defence_progress_list)
    insert_if_absent(cumulative_pp, index + 1, (total_attack, total_defence))
```

旗标写入分别在`0x89F6BA/0x89F76B`；列表长度累加在`0x89F6CA/0x89F77B`；
累计节点key及pair写入`0x89F85F/0x89F863/0x89F86A`，插入`0x89F87C`。
等key已有节点会走LABEL_40跳过插入，没有覆盖旧pair；本报告算法限定新建容器的普通装载。
此处不验证progress/25在0..4，异常文本可能产生越界；重复值或落同档会合并旗标，
累计总量却仍按原列表长度计数。C#应在规范定义构建时拒绝非法档与重复档，不复制原生越界行为。

GetLevelPP(level=L)读取累计表key=L，即完成源key1..L的累计奖励；
GainExp在等级L的进度档读取index=L，对应源keyL+1的旗标。
这与上节阈值index=L的选行规则一致，不应把source_row或SQL自增id当level。

RecalculatePP `0x9CB410 / RVA 0x5CB410`反编译失败，已用完整145条汇编补证：
`recalculate-pp-asm-000/100.json`。攻击三项已分配点是owner+0xBCC/BD0/BD4，
防御三项是+0xBD8/BDC/BE0；剩余点在+0xBE4/BE8。

```text
correct_attack, correct_defence = GetLevelPP()
for side in (attack, defence):
    allocated = sum(its_three_allocated_points)
    now_total = allocated + remaining
    if now_total < correct_total:
        remaining = correct_total - allocated
        queue_db_update(remaining)
        notify_remaining_points(remaining)
    else if now_total > correct_total:
        AssertLog()  // does NOT subtract the excess or reset allocations
```

攻击写回/DB命令/通知为`0x9CB488/0x9CB4A0/0x9CB4E7`；
防御对应`0x9CB52A/0x9CB542/0x9CB589`。
多出攻击点走`0x9CB5FD`，多出防御点走`0x9CB5C9`日志，不回收多余点。
这是补不足策略，不是每次把总点无条件重设为表值。两个侧独立执行；
GetLevelPP还有前述等级钳制副作用，不能误认为仅校验无状态变化。

### 每次授点与保存

GainAtkPP `0x9CAFB0 / RVA 0x5CAFB0`、GainDefPP `0x9CB0C0 / RVA 0x5CB0C0`
各完整56条汇编（`gain-attack/defence-pp-asm.json`）。owner+0x102 bit0置位时返回；
否则对剩余int32做加法，写回后提交CDBAgent::Command，再NotifyClient。
它们自身没有正数量拒绝、点数cap或负值钳制；已确认普通跨档调用传1。
攻击写回/命令/通知为`0x9CAFF7/0x9CB014/0x9CB05B`，
防御为`0x9CB107/0x9CB124/0x9CB16B`。

旧DB文本命令分别是`PPAtkUpdate point = %hd`和`PPDefUpdate point = %hd`，
旧属性通知key为0x3EF和0x3F0。这只能证明旧端保存/通知职责，不是当前Impact消息字段证据。
已读函数先改内存再排DB命令，没有同步事务成功判定或失败回滚；
DBAgent和格式化下游未展开，不对其数据库事务/窄值处理作推断。
当前实现应把经验、等级、已分配与剩余PP、成长刷新和升级补满在SQLite事务内提交，
成功后更新共享权威状态并用当前已确认编码通知。

普通经验升级、一次调用至多升一级及余经验钳制、成长复制/属性刷新/HP补满和
SavePlayerCharacter/FlushAll顺序复用[B04](v15-base-growth-reconstruction.md)，没有重读生命周期。

## 当前资料候选与实现缺口

只读查询记录为`current-pp-candidate-validation.json`。当前C_Level 150行的候选
field_010/011只有25/50/75/100，无越界、非整档或重复档；
旧/当前同ordinal逐key相等的统计已在B04归档。
例如当前client_key59/source_row58，field_010=`50;100`、field_011=`25;50;75`；
若当前consumer确认同语义，则等级58跨两个攻击档和三个防御档各授1。
这仍是候选映射，未修改当前字段字典。

普通阈值候选field_002在key2/source_row1为543，key99/source_row98为2347674840，
key100/source_row99为2506089375，已超过signed int32。服务端经验及阈值不能因低级值小
就采用int32。当前key22/source_row9的Parameter数值120、key915/source_row485为100；
不能只凭0x58/4=22将前者认定为原生P槽来源。
LoadAllFormulaParas `0x8B0320 / RVA 0x4B0320`在`0x8B067B`反编译失败，
已保存`load-all-formula-parameters.json`；本批依收束边界未补全加载器。
因此参数vector的key/index转换、缺参数默认值和P@0xE4C门槛对应原键仍明确未确认。

当前业务代码尚未实现普通经验与PP取得/重算：

- `src/server/Impact.Server/Domain/CharacterInitialProfile.cs:36–49`保存固定派生字段，
  `:51`仍是一级创建基线，不能作为任意等级成长算法。
- `src/server/Impact.Server/Persistence/CharacterProgressStore.cs:8`只GetOrCreate和profile_json保存，
  没有经验来源、ExpFinal贡献消费、跨档授点或升级提交接口。
- 当前资料库只读catalog、profile持久化结构及已有HP/buff编码可保留；
  已确认的当前HUD/生命编码不应换为旧0x3EF/0x3F0协议。

接入顺序建议：建立当前等级/阈值/档位资料接口并记录未确认参数映射；
新增普通经验纯计算结果（64位经验、分阶段float32修正、季度档位）和事务提交层；
让升级后成长/装备/effect贡献统一重算，提交成功后广播。用户已选择先建设共享场景与战斗基础，
本批研究不等于经验或PP业务已经接入。

## 覆盖与待验证

`evidence-final.json`列出报告、所有已执行job、输出哈希、页范围与复用证据。
本批小页的`truncated=true`表示请求offset页，不等于工具全局截断；
已检查各响应`_meta.ida_mcp.output_truncated`，没有该全局截断。

| 消费者 | 本批覆盖 | 状态 |
| --- | --- | --- |
| ExpFinal 0x98D0C0 | 复用B03完整123条汇编 | 数值已还原；本批补switch消费 |
| GetLevelPP 0x9CB1D0 | 完整115行反编译 | 选行、cap副作用与fallback已还原 |
| RecalculatePP 0x9CB410 | 完整145条，两页汇编 | 不足补点、多余只日志；反编译失败保留 |
| GainAtkPP/GainDefPP | 各完整56条汇编 | 加法、DB命令、通知已还原；反编译失败保留 |
| ClearOnceEnchant 0x9F0600 | 完整34行 | CCharacter map清理已还原；基类未读 |
| LoadLevelExp/LoadSurvivalLevelExp | 各完整89条汇编 | 选key−1、64位阈值装载已还原 |
| LoadLevelPP 0x89F450 | 完整329行，offset0/130/260 | 普通新容器旗标和累计表已还原 |
| LoadAllFormulaParas 0x8B0320 | 无可用函数体；保留失败 | 原参数键到vector槽转换待查 |
| GainExp/CLevelQuery::Deserialize | 复用B04明确部分页及定向窗口 | 不声称全698条/1080行覆盖 |

本批未扩展特殊职业/武器/好友等经验系统、PP分配请求验证/重置费用、
DBAgent文本命令最终落库、原字段Survival阈值与当前模式来源、参数加载失败入口，
也未验证所有非法输入的整数溢出、非有限浮点或热重载行为。
这些缺口不影响已读普通链的责任结论，但不能把旧端当作当前全系统已完成。
