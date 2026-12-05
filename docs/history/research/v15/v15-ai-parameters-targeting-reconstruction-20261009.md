# V15 普通 AI 参数、主动资格与选敌入口（B11）

日期：2026-10-09。本批只读。V15 的普通漫游、主动扫描、战斗候选加入和被攻击后的仇恨选敌已经读清，可作为 C# 候选控制流程；当前 Impact 的资料原列、类型和值由同版本 MCP 与规范 SQLite 独立验证。尚未证明当前客户端使用 V15 的全部算法。

最直接的修正边界是：**可被攻击不等于主动索敌**。V15 的初始扫描由 AI 第 5 原列控制；本轮当前 S002 的 53 个基础 type5 放置该列全部为 0。应保留被攻击后建立战斗关系的入口，不把这些实体统一设为主动怪。普通视野进入回调本身也不自动把敌人加入仇恨表。

## 样本与证据

| 对象 | 身份 |
| --- | --- |
| V15 参考包 | SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 本轮 MCP 模块 | `ZoneServer`，基址 `0x400000`，端口 **13338** |
| 实际 ZoneServer 输入 | SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前 Impact 18.0.1.58 | game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，只读原始 `client_id/client_key` |

开始前重新执行 `uv run --frozen task ida:check -- --port 13338`，握手成功；随后 `ida:read -- <job.json> --port 13338` 得到 `identity.json` 的完整模块、基址与输入哈希。本批没有读取 IDB 文件或改用 UI，也没有改变 13338 的数据库。下文 V15 地址均为该 ZoneServer 的 VA；RVA = VA − `0x400000`。旧对象偏移不能代替当前内存布局或当前资料原列证据。

新原始证据目录：`work/exports/v15-server_ff7e039fe330/ai-runtime-parameters-20261009/`。`evidence-audit.json` 登记哈希和分页覆盖；`v15-ai-field-layout.json` 是研究用原列索引，未成为运行资料源。

| 函数 | VA / RVA | 覆盖与目的 |
| --- | --- | --- |
| `CAiQuery::Deserialize` | `0xC548F0 / 0x8548F0` | 386/386 行反编译、832/832 条汇编，全部 44 原列 |
| `GetAllMonsterTemplate` | `0x882F60 / 0x482F60` | 复用 B10 完整 671 行及加载器汇编，字段到模板 |
| `RoamAIFSM::Update` | `0xA85670 / 0x685670` | 复用 B10 全 602 条汇编，本次反编译失败原样保留 |
| `SetNewGoalNormal` | `0xA84160 / 0x684160` | 完整 130 行，普通无路线随机目标 |
| `DoSeekEnemy` / `SeekEnemy` | `0xA79350 / 0x679350`、`0xA79950 / 0x679950` | 完整 251/31 行，初始扫描与休眠返回语义 |
| `CanBeEnemy` | `0xA75A00 / 0x675A00` | Hex-Rays 失败，使用完整 195 条汇编 |
| `SetEventAction` | `0xA75770 / 0x675770` | 完整 85 行、145 条汇编，实际候选加入者 |
| `ProcessMessage` | `0xA778D0 / 0x6778D0` | Hex-Rays 失败，完整 821 条汇编；重点展开消息 301 与援助入口 |
| `SelectEnemy` | `0xA851B0 / 0x6851B0` | 复用 246 行与本次完整 256 条汇编；核对实际传入敌我谓词的对象 |
| `CheckKeepDistance` | `0xA727B0 / 0x6727B0` | 完整反编译与 99 条汇编 |
| `InAttackRange` | `0xA71D40 / 0x671D40` | 完整 43 行，二维攻击距离与实体尺寸 |
| `CBiology::CanSee` | `0x94AF90 / 0x54AF90` | 完整 41 行，感知距离与可见状态 |
| `CBiology::OnSee / OnSeeMyEnemy` | `0x94AD90 / 0x54AD90`、`0x94B0B0 / 0x54B0B0` | 前者完整，后者用汇编证明非空目标直接返回 |

`ai-parameter-targeting-symbols.json` 的空结果和 `roam-message-and-getters-symbols.json` 的 Python 语法错误均保留，由带 `fixed` 的新响应替代；不以失败探测证明符号不存在。反编译失败是函数恢复限制，MCP 包装调用成功，已有对应完整汇编。完整读取 `ProcessMessage` 不代表已解释全部消息类型。

## V15 原列和 CAIData 布局

V15 原始来源 `combat/S_Ai.ini` 的头为 **V.1 / 44 列**，SHA-256 `f5f7ad9a0b8726f28eb63dce5c16ed8eadbda6df0ac63bd7caff53d18f016082`。不能把当前 **V.3 / 48 列**套给旧表。下表 offset 是旧 CAIData 十进制字节偏移。

| 原列 | 读取类型 / offset | 已确认旧用途及消费者 |
| --- | --- | --- |
| 1 | u32 / 0 | 原始 AI key，`0xC5492B` |
| 2 | byte / 4 | 普通漫游概率；`0xA85CC7` 以 signed byte 读，正值且 `chance >= random()%100` 才选目标 |
| 3 | u16 / 6 | 普通漫游范围；`0x8833A2` 转为模板 float+328，`SetNewGoalNormal@0xA84160` 消费 |
| 4 | float / 8 | walk speed，加载器 `0x883380` →模板+320，B10 已闭合 |
| 5 | byte / 12 | 初始扫描概率；`DoSeekEnemy@0xA79350` 先零值退出，再以 signed byte 比较 `>= GetShortRand(100)` |
| 6 | byte / 13 | 感知／搜索半径；`0x883391` 无符号转 float→模板+324，`CanSee` 与主动圆形网格搜索消费 |
| 7 | float / 16 | run speed，`0x883372` →模板+316，B10 已闭合 |
| 8 | float / 372 | guard/leash 半径，`0x8833B3` →模板+332；0 使用普通／Boss 参数回退 |
| 9 | byte / 20 | 保持距离概率，`CheckKeepDistance@0xA727B0` 以 signed byte 读，严格 `chance > random()%100` |
| 10 | byte / 21 | 受警觉消息时呼援概率，`ProcessMessage@0xA781F2` 以 signed byte 读，严格 `chance > random()%100` |

第 2/5 列的非严格比较与第 9/10 列的严格比较应分别保留；不能用统一概率 helper 消去差异。byte 存储和消费者 signed 解释也应区分，不能据资料类型断言所有 0–255 都有效。

接下来有 3 组，每组 **9 个原列**。令 i=0,1,2，组对象 base=`24+112*i`：

| 原列 | 类型 | 组内 offset | 写入地址 |
| --- | --- | --- | --- |
| 11+9i | byte | 0 | `0xC54A78` |
| 12+9i | int32 | 4 | `0xC54AA2` |
| 13+9i | int32 | 8 | `0xC54ACC` |
| 14+9i | byte | 12 | `0xC54AF6` |
| 15+9i | int32 | 16 | `0xC54B20` |
| 16+9i | int32 | 104 | `0xC54B4A` |
| 17+9i | u16 | 20 | `0xC54B7F` |
| 18+9i | `;` 分隔的 u16 deque | 24…104 | `0xC54B92` 读 string，`StrToken(';')` 后非空段 `strtol` 截至 u16，按序添加 |
| 19+9i | int32 | 108 | `0xC54CA7` |

第 16 组内字段确实先于 u16/deque 读取，尽管存储位于容器之后；没有证据可称为当前版本新增列。deque 保留重复值和顺序。本批只闭合这些组的原列、类型与 offset，未给全部业务字段强命名。

尾部原列 38…44 依次为 `byte+366、byte+361、u16+362、byte+364、byte+365、byte+366、u16+368`。38 和 43 写入同一 offset366，最终 43 覆盖 38（`0xC54D36 / 0xC54E18`）。第 44 列 flags 的 mask0x08 选择扫描的 float-key 有序容器分支，mask0x10 选择随机打乱候选，mask0x01 在 `DetermineAttackMode@0xA767A0` 被读；其余字段功能未在本批全面闭合。本文 mask 均为数值掩码，bitN 则表示从0开始的位索引。

加载器同时澄清一个对象身份：**MonsterTemplate+784 是 C_BiologyData 指针**（`0x883025`），owner+1680 才是 CAIData 指针；owner+1672 是 MonsterTemplate。较早报告出现“template AI 对象+88”称谓时，实际这条静态位读取应归于 BiologyData，不能把字节偏移拼到 C_Ai 原列。

## 普通漫游、感知和主动扫描

无路线的 `SetNewGoalNormal` 使用第 3 列范围，在当前位置周围随机取 XY，随后按 attackStart+128 的每轴 ±range 和节点宽高边界截取。这条算法区别于 B10 已读的 16 点源槽路线选择，不应替换现有路线模式。

普通主动扫描的已确认链为：

```text
Roam.Update → SeekEnemy → DoSeekEnemy
  → 扫描周期与 AI 第5列概率门
  → 两个网格 CircularRangeSearch(radius = template+324)
  → type&3 == 3、CheckOutOfGuardArea、CanBeEnemy
  → SetEventAction(in_battle=true, triggerID)
  → 同一节点 GetLifeEntity(triggerID)
  → BecomeFightingCandicate(owner, target)
  → PushMessage(ToActionAIFSM，GetID=301)
  → ProcessMessage 的受警觉/呼援与 ToHunt 消息
```

`DoSeekEnemy` 在路线模式4尚未走完、event-action deadline+344 非零、AI+313 非零、col5=0、特殊 type9227 或 `IsNoAttack` 时退出。普通 period 为逻辑秒 `lastSeek+2`，概率门是 signed byte `>= GetShortRand(100)`。尚未到周期与概率未命中的分支可以返回 true，表示活动／休眠决策，**不是“已经选中敌人”**；扫描没有合适对象才返回 false。第 44 列 flags mask0x08 的 float-key 顺序来源，本批未进一步恢复网格容器键的计算，不能直接强称“最近优先”；mask0x10 分支实际 `random_shuffle`。

`CanBeEnemy` 要求 owner 的 `IsMyEnemy(target)`、`CanSee(target)`、目标+464 的模板免疫等级区间检查及 `CanSeekSneak` 等条件通过，并保留宠物旁支。静态 BiologyData+89 mask0x01 决定初始警觉 action33/34 的分支；不能只按名称把它命名成当前“主动位”。`SetEventAction` 在非 compulsive 且 owner 状态+260 mask0x04 设置、又非 Return 时会拒绝动作分支；普通 `in_battle=true` 才经 `0xA7583A/0xA7584B` 解 triggerID 并建关系。若已处 Return，会先清关系而不是走普通加入分支。

`CanBeEnemy` 调用前栈参数 `in_battle=true` 已经汇编复核，不能按 Hex-Rays 的 `v26` 自动别名忽略。候选加入发生在消息之前；消息301还有 deadline+344=0 的门控，不能宣称所有警觉动作当天立刻无等待进入 Hunt。301 可重置 attackStart、设置 AI 唤醒/延迟状态，col10 概率成功时以 **template+324（col6）** 呼援，再压入 ToHunt。

普通 `CBiology::CanSee` 排除自己、非生命类型、目标隐藏/不可见状态及 `CanBeSeen` 门；特殊虚谓词可绕过距离，普通距离是 `abs(dx)<=searchRange && abs(dy)<=searchRange` 的 XY 方框。主动网格查询则是圆形。二者共享 col6，不能合并成同一距离形状。

`OnSee@0x94AD90` 对 type&3==3 且 IsMyEnemy 成立的目标调用虚槽+912。实际 CBiology vtable address-point `0x11212B0` 对应该槽 `OnSeeMyEnemy@0x94B0B0`：**非空目标立即返回**，空指针才断言；最终 OnSee 仍通知对方 `OnSeen(this)`。因此此普通回调没有候选表插入。派生类可能另有覆盖，不扩大成全部实体都无作用。

`IsNoAttack@0x93C900` 读取 BiologyData+89 mask0x02 或 `ILifeEntity::IsNoAttack@0xA33360` 的效果属性 word+410>0；`CanSeekSneak@0xA72990` 还消费 BiologyData+88 mask0x08、int+100、目标状态和等级等。[Hunt／Return 来源补证](v15-hunt-return-runtime-reconstruction-20261009.md) 已闭合旧 Biology原12列 u64→Data+88，所以旧静态禁攻击是完整 u64 mask0x200（bit9）。当前原12列 native64 类型已独立确认，可按参考政策在当前资料 profile 中登记这一旧语义候选，不能把原资料 flags 复制为当前 runtime actor flags；动态效果禁攻击门仍是独立输入。

## 被攻击后的最小关系与选敌流程

复用 [B02 仇恨／归属报告](v15-hate-ownership-reconstruction.md) 的完整函数与汇编，不重复导出：`GetHurt@0x9441F0 → CanAddHate@0xA36BA0 → AddHateToLife@0x582A30 → HookFightingRelation@0x93C6F0 → BecomeFightingCandicate@0xA3A100`。敌我资格的普通角色／生物和矩阵分支见 [B04 目标关系报告](v15-target-relation-reconstruction.md)。

1. 实际受伤提交后，`hurt_type&0x10` 仅允许已有候选增加仇恨，其余类型可建立候选。普通入口排除自身，检查双方活性、场景物件与 `caster.IsMyEnemy(defender)`；当前服务不能让视觉 NPC/物件进入这条普通攻击关系。
2. Hook 双方关系的新节点 hate 初始化为 **signed int64 的 0**；当前目标为空才设置首个对方。奖励归属是独立字段，不能用最高仇恨或最后一击替代。主动扫描使用同一加入者，也从 0 开始；它不伪造一次伤害。
3. 普通受伤分支调用 `CCharFormula::AddHate@0x98C100` 得到 int32 增量，符号扩展后加 int64 旧值，负结果置0。当前技能、效果及公式输入没有全部映射；若先用处理后 damage 作候选增量，必须明确记录为本地候选政策，不能称为旧公式完全复现。
4. Roam 的 `SelectEnemy@0xA851B0` 从已建关系表选择；并非扫描器。普通旧候选过滤 alive、guard、IsMyEnemy，没有当前目标时随机选合格候选，有目标时先保留。汇编 `0xA8526F` 把节点对象传入 RSI，`0xA8527A` 调 +0x110，纠正反编译漏掉 IsMyEnemy 第二实参的问题。

`Think@0xA73CF0` 的普通主目标切换按以下候选算法复用（指定目标、宠物等旁支另列）：

```text
if currentTarget.alive and candidateTable.contains(currentTarget):
    baseline = float32(currentTarget.hate64)
else:
    baseline = -1

for each alive candidate in old pointer-key order:
    h = float32(candidate.hate64)
    d2 = dx*dx + dy*dy
    if d2 < 2:
        score = double(h)/1.1       # 此比较保留 double
        replace = score > double(baseline)
    else:
        score = float32(double(h)/1.3)
        replace = score > baseline
    if replace:
        best = candidate
        baseline = float32(score)

if best != currentTarget and owner.IsMyEnemy(best):
    currentTarget = best
```

当前目标尚存但缺关系节点时，旧函数先 `BecomeFightingCandicate` 并返回；候选为空、指定目标等提前分支必须保留。近远分界 **距离平方 <2**，来自 `InitAIFSM@0x608290` 的实际写入，不是看全局初值猜的常量。严格超过才替换；最后最佳者敌我失败时不回退次优者。普通 loop 不逐个用 guard 谓词过滤，不能把 SelectEnemy 与 Think 合成一个“取最高仇恨”helper。C# 若用 actorID 稳定顺序替代旧进程指针顺序，是明确的本地同分政策；不能保证同分目标与旧进程一致。

旧 AddHate 对 damage/cure、玩家效果倍率/附加值、技能 hateRate、spellGroupRate/Flat 有独立舍入与整数除法。旧 `AllFormulaParas+0x48/+0x4C` 属于原参数键18/19的旧布局候选，不以相同 key 为当前语义证明。本批不重新把旧参数或技能数值变成当前硬编码。

## 攻击范围、保持距离及 guard

`CBiology::GetAttackRange@0x93C6C0` 返回模板+376 最小值和 `CCharFormula::AttackRange@0x981CB0` 最大值。B10 已追踪旧 Biology 第15列→模板+70、效果输入及最小参数回退。`InAttackRange@0xA71D40` 使用 offender/defender 的 GetSize 虚槽+48，加攻击最大值及 tolerance 后平方，与二维 dx²+dy² 比较；此入口没有使用 min，也不使用 Z。当前 Biology 第15原列 float 的原生读取可做映射候选，尺寸和当前公式参数仍应独立落实。

`CheckKeepDistance` 仅普通 IsA11、有当前目标、距离平方不大于 `(.5*attackMax*.95)^2`、body+1988 mask0x01 未设、col9 signed值>0且 now>body+1996+3 时尝试随机门。成功才生成远离目标、发送移动并设 body+1988 mask0x01。Hunt 的实际模式执行读取这个 runtime bit，不能把 col9 本身当当前模型移动标志。

guard 半径 oldcol8=0 不是关闭 leash：`CheckOutOfGuardArea@0xA71E20` 会走普通／Boss AllFormulaParas+236/+240 回退；BiologyData+88 mask0x04 能单独禁用，+92 mask0x08 在 birth 和 attackStart 锚点间选择，路线 mode6 使用当前位置；特殊宠物25半径分支不能给普通怪使用。完整 Hunt/Return、flags来源与原参数回退由 [B11 Hunt／Return 报告](v15-hunt-return-runtime-reconstruction-20261009.md) 登记：旧P59=45、P60=75，当前 C_Parameter 原键59/60缺记录，所以该值只可作为明确的旧候选回退；不能把 currentcol8 空当全图无限追击。旧 guard 两个静态条件对应完整原12列 u64 mask0x04（bit2）与 mask0x800000000（bit35），当前资料 profile 使用时保留候选标记。

## 当前映射与实现边界

当前 `C_Ai.ini` source_id16，V.3/48×5,119，来源 SHA-256 `bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`；当前 `C_Biology.ini` source_id17，V.11/71×27,006，SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`。来源、字段字典先查规范库，当前 MCP parser `0x141238660` 完整321行、loader `0x141238E80` 独立确认以下类型，不借旧 offset；原始当前证据与来源审计见 [Impact AI 字段报告](../impact/impact-ai-runtime-fields-20261009.md)。

| 当前 AI 原列 | 当前读取类型 / offset | V15 业务候选 |
| --- | --- | --- |
| 1…10 | u32+0、byte+4、float+8、float+12、byte+16、float+20、float+24、float+236、byte+28、byte+29 | prefix 原列位置对应；3和6已由旧整数变当前 float，保留当前类型 |
| 每组11+10i…20+10i | byte+0、int+4、int+8、byte+12、int+16、int+48、u16+20、u16vector+24…48、int+52、int+56，base32+64i | 前9列结构对应旧9列，末列20为额外 int 候选；不是原16新增 |
| tail41…47 | byte+230、byte+225、u16+226、byte+228、byte+229、byte+230、u16+232 | 对旧38…44的结构候选；46覆盖41 |
| 48 | Skip(1) | 没有实体字段赋值，不能强命名 |

同版本当前小范围核对为 53 个基础 type5、22个 Biology、10个 AI key：col5=0×53；col2=80×32/100×2/0×19；col3=8×32/15×3/10×18；col6=8×32/12×3/20×18；col8原文空×53；col9=0×53；col10=0×51/100×2。这是针对基础放置的审计，不代表所有当前 AI 或事件放置。当前 Biology第12列是 **unsigned64** 原生解析，子集存在高于2^48的置位，必须保留 ulong，不能压为32位或照搬 runtimeflags。

可以先接入且可审计的候选：当前资料 prefix 的原列 typed值、0概率禁止普通主动扫描、受攻击后普通候选0初值/累计/距离权重、无路线普通 roam 范围，以及已经映射的 walk/run 速度。需要后续字段或消费者闭合的部分：当前敌我阵营/静态 flag 对应位、Boss/guard参数回退来源、隐身感知、尺寸和攻击最大值公式、技能与效果仇恨输入、AI 组/尾部完整技能选择政策。不能因 type5 可攻击就绕过这些门控实现全体主动敌人。

本报告和 raw 不修改生产代码、规范数据库、旧 B09/B10 原始材料、当前 RMI 或服务进程。当前候选控制流程接入和实机差异应在运行业务报告中单独登记；原生客户端抵达/停止/开窗的实机回归仍由运行验证确认。
