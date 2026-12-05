# V15 普通 Hunt / Return 控制流重建（B11）

日期：2026-10-09。状态：V15 服务端普通分支已确认；下述状态机可作为当前 C# 候选业务参考。
当前 Impact 的资料字段、协议和特殊规则必须使用同版本独立映射；本文没有修改生产代码或数据库。

## 样本、端点和完整性

| 项目 | 本轮绑定 |
| --- | --- |
| 模块 / 基址 | `ZoneServer` / `0x400000` |
| SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 ZIP SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| MCP | `http://127.0.0.1:13338/mcp` |
| 当前 Impact 另端点 | `13336`，SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；本文没有把 V15 偏移当作当前布局 |
| 原始证据目录 | `work/exports/v15-server_ff7e039fe330/ai-hunt-return-20261009/` |

开始时执行 `uv run --frozen task ida:check -- --port 13338`，随后 `identity-job.json` 通过同端点
实际核对模块、基址与完整输入哈希。其后查询均使用 `task ida:read -- <job.json> --port 13338`。
复用了此前 [AI 初读报告](v15-monster-combat-ai-code.md)、[普通巡逻报告](v15-patrol-runtime-reconstruction-20261009.md)，
但本批实际读完以下函数，不以原先局部窗口代替完整分支。

| 函数 | VA / RVA | 本轮覆盖 |
| --- | --- | --- |
| `CAIFSMHunt::Update` | `0xA81610 / 0x681610` | 全部 840 行；head 0..499，tail 480..839，有 20 行重叠 |
| `CAIFSMReturn::Update` | `0xA82D50 / 0x682D50` | decompile 在 `0xA83C80` 失败；同 MCP 五页覆盖唯一函数区间 `A82D50..A84073` 全部 965 个带地址条目，含 align |
| `CAI::CheckOutOfGuardArea` | `0xA71E20 / 0x671E20` | 全部 78 行 |
| `CAI::ResetAttackStartCoord` | `0xA73080 / 0x673080` | 全部 27 行，补 ctor 初始化窗口 |
| `CMonsterGroup::GetReturnGoal` | `0xA45410 / 0x645410` | 全部 4 行 |
| `CAI::InAttackRange` | `0xA71D40 / 0x671D40` | 全部 31 行，以实际 GetSize / GetAttackRange 槽核对 |
| `CAI::DetermineAttackMode` | `0xA767A0 / 0x6767A0` | 全部 125 行 |
| `TryMoveCloseToEnemy` | `0xA7EC60 / 0x67EC60` | 全部 213 行，并补 Hunt 真实 XMM0 参数汇编 |
| `CBiology::CheckInDownTime` | `0x941FF0 / 0x541FF0` | 全部 72 行，补调用前 RSI=selectedSpell |
| 返程 enchant 筛选器 | `0xA84090 / 0x684090` | 全部 28 行，实际虚表身份和谓词 |

tail 的 `truncated=true` 表示该页不是整函数；其 `cursor.done=true`、`line_count=360`。
已核对合并恰好 840 行。终端输出长度限制不影响磁盘保存的 MCP 原始 JSON。
`goal-range-asm-and-anchor-init.json` 保留一次 py_eval 局部变量错误；有效重读为
`goal-range-asm-and-anchor-init-retry.json`，没有换端点或绕过 MCP。

## 运行字段：只属于本 V15 对象

| 字段 | 已确认职责 |
| --- | --- |
| `owner+872 (0x368)` | 当前战斗关系目标指针；不是技能临时目标 ID |
| `AI+176 (0xB0)` / `AI+184 (0xB8)` | 技能临时目标 ID / 当前选定技能定义指针 |
| `AI+96 (0x60)` | 本阶段移动目标坐标 |
| `AI+112 (0x70)` | 当前接近方向/位移缓存，通常忽略 Z |
| `AI+128 (0x80)` | 进入战斗坐标 / leash anchor；构造时取当前实体位置 |
| `AI+160 (0xA0)` | 上次巡逻目标坐标；构造时取 birth |
| `owner+1840 (0x730)` | birth 坐标 |
| `AI+146 (0x92)` | 主状态子阶段；进入 Hunt / Return / Roam 写 0 |
| `AI+150 (0x96)` | 重评/移动预算，按实际 Update 次数递减，不能直接视为毫秒 |
| `AI+256/264 (0x100/0x108)` | 攻击计时 deadline 的 seconds/useconds |
| `owner+858 (0x35A)` | 更新延迟债务；许多等待/移动分支加 3 |
| `owner+260 (0x104)` bit 4 | Walk / Run 标志；`StateRun(bool)` 实际写入 |
| `owner+1672 (0x688)` | MonsterTemplate；其 `+784 (0x310)` 指向原 C_BiologyData，不是 AIData |
| `owner+1680 (0x690)` | AIData 指针 |

### 进入战斗锚点与警戒范围

`ResetAttackStartCoord@A73080` 并非每次无条件覆盖锚点：

```text
if attackStart XYZ == birth XYZ
   or route.mode in {5,6}
   or (route.mode == 4 and attackStart XYZ == lastPatrolGoal XYZ):
    attackStart = owner.currentXYZ
```

普通 mode3 由此首次记录巡逻中实际进入战斗的位置，后续持续 Hunt 不会随着怪物位置漂移锚点。
`GetReturnGoal@A45410` 直接返回 `mob.AI+128`，没有读取组中心或随机出生点。
Return 完成后在 `A839EB..A83A00` 把此锚点重置为 birth。

`CheckOutOfGuardArea(offset)` 的普通计算为：

```text
if owner/template absent: false
if biologyFlags(byte+88) & 4: false       // 该配置禁用警戒越界检查
anchor = (biologyFlags(byte+92) & 8) ? birth : attackStart
if route.mode == 6: anchor.XY = owner.currentXY
radius = template+332(float)
if radius == 0:
    radius = IsBoss ? P60(+240) : P59(+236)
candidateXY = owner.currentXY + offset.XY
return distanceSquared(candidateXY, anchor.XY) > radius*radius
```

旧 loader 已有独立同端点字段证据：S_Ai 原 col8 → CAIData+372 → MonsterTemplate+332
（loader `0x8833B3`），因此 radius 是配置半径；默认值由参数 59/60 提供，不能编造常量。
Hunt 首先用 `enemy.position-owner.position` 作 offset，实际检查锁定目标的位置；移动辅助函数
还会用预期位移再次检查。这里仅 `radius == 0` 才读取默认值，不是 `radius <= 0`；
非零负数也会直接平方。当前业务接口可将负数作为资料无效暂缓，须明确这比旧端多了一项验证。

特殊 `(owner.IsA() & 0x40B)==0x40B` 分支仅 type1291 且有 owner 时，按 owner 位置与目标关系
检查 `25^2=625`；其余该类直接 false。Hunt 中 `3600=60^2` 是另一宠物主人距离分支。
**625、3600 均不能用作全部普通怪物的警戒半径。**

### 默认半径、原始旗标与首领来源补证

旧 `S_Parameter.ini` 为参考 ZIP 内 `hxsy/Data/db/S_Parameter.ini`，V.1/3列，SHA-256
`1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`。
实际原键59第2列为 **45**，原键60第2列为 **75**；原键70为2。
`LoadAllFormulaParas@8B0320` 的 `8B04F8..8B0526` 已确认 `AllFormulaParas[key]`，
所以236/240字节分别是原键59/60，没有减1或使用source_row。
完整装载契约见[V15参数装载](v15-combat-rate-parameters-reconstruction.md)。
数值由原文ASCII键/值核对，旁注文本不代替函数消费者证明。

当前规范库 dataset 与完整game/资源索引哈希已复核。`C_Parameter.ini` source85 为V.1/3列，
SHA-256 `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`；
按原 `client_id` 查询59、60、70均无记录，58有值10。**45/75只能作为注明来源的
V15候选策略，不能称为当前资料库值或当前官方默认。** 定向SQL及来源/字段字典结果保存为
`guard-defaults-and-current-source.json`，没有改库或建立运行参数副本。

旧 `CBiologyQuery::Deserialize@BD1A80` decompile失败后，本轮读取同MCP完整prefix到
`BD2213`：原列7经 `strtol` 写 `BiologyData+100`（`BD2179`）；原列12通过
`CInTextStream::operator>>(unsigned long long&)@C167A0` 写 `BiologyData+88`
（`BD2200..BD2213`）。前面每次推进原文指针/读取器均已实际计数，未根据值形状猜列号。
`C167A0` 完整130条汇编进一步确认 `C16941` 将输出地址传RSI，`C16944` 调
`std::istream::_M_extract<unsigned long long>`；反编译丢失的第二参数不用于推导其他字段。

| 本 V15 消费者 | 原列12的完整u64掩码 | 已确认业务 |
| --- | --- | --- |
| `CheckOutOfGuardArea@A71E89`，byte+88 &4 | `0x4`，bit2 | 禁用普通越界检查 |
| `CheckOutOfGuardArea@A71E9A`，byte+92 &8 | `0x800000000`，bit35 | 使用birth作警戒锚点，否则attackStart |
| Return `A835AA`，byte+94 &4 | `0x4000000000000`，bit50 | 设位时跳过返回HP/BloodArmor恢复及相邻状态清理 |
| `CBiology::IsNoAttack@93C900`，byte+89 &2 | `0x200`，bit9 | 静态禁攻击；还OR动态StateController禁攻击计数 |
| `CBiology::IsNoMeleeAttack@93BF40` | `0x8000000000`，bit39 | 禁普通近战攻击 |

上述bit均来自同一原列12；当前71列解析器须独立核对该列u64目的及空值转换后，才能在业务
profile里采用V15候选含义。不能把旧 `+88/+92/+94` 作为当前对象地址，也不能只用静态bit9
取代当前将来接入的动态眩晕/禁攻击状态。

`CMonsterTemplate::IsBoss@93E210` 全4行确认 `template ushort+48 == 4 || == 11`。
`GetAllMonsterTemplate@883070` 将上述 `BiologyData int+100` 写入template ushort+48，
所以本V15首领判断来源是 **Biology原列7类别4/11**，不是名字、ID范围或某个AI参数。
当前同列的类别读取可独立对应，类别4/11的首领业务仍明确标为V15候选。

### AI+292是运行来源模式，不是AI表或巡逻模式列

| 实际写入 | 值 / 来源 |
| --- | --- |
| `CAI(body)` ctor `A74944` | 0，默认普通运行来源 |
| `CAI::Init@A73B7C` | 1，找到RebornInfo中非空route后；route.mode3也属于这一值 |
| `CAI::Init@A73CB0` | 2，旧虚类型1099/1291/9227的主人跟随分支 |
| `CAI::ChangePartol@A72FEA` | 1，按传入patrol ID找到route后；并把cursor清0 |
| `CMonsterGroupBoss::BornSlave@A4551A` | 3，BornMonster返回slave后，经 `slave+0x360` 取AI再写入 |

`ChangePartol` decompile失败，完整64条汇编已读取；`BornSlave` 同样失败，完整71条汇编
确认先安装slave关系对象 `slave+0x808`，再写AI+292=3。全模块立即byte+0x124写入扫描用于
发现这些写入，包含其他类同偏移的假阳性，逐个以实际对象链过滤；扫描不是所有间接别名写入
不存在的证明。Return仅比较这一运行byte==3，不从S_Ai列号或route.mode推导它。
本地无MonsterGroup业务的普通actor可明确使用groupNone、运行来源0或已绑路线1候选；
这两值的普通Return均回birth。特殊首领slave来源3须暂缓或接入真实组业务，不能统一套birth。

## Hunt：普通 owner type11，无当前选定技能的核心

消息名称沿用前批 RTTI 证据：ToHunt `off_11368B0`、ToCombat `off_1128FF0`、
ToReturn `off_1136930`、ToRoam `off_1128FB0`。普通生物虚表地址点 `0x11212B0`
实际核对 `+48=GetSize@94ABB0`、`+736=GetAttackRange@93C6C0`、
`+784=IsNoAttack@93C900`、`+904=IsNoMeleeAttack@93BF40`。

```text
if currentEnemy == null:
    if owner+928 != null or (specific biology flag and owner+976 != null): ToRoam
    else: ToReturn
    return
apply separately guarded water / bewitch / pet-friend checks
if CheckOutOfGuardArea(enemy.position - self.position):
    BroadcastMove(self.position); ToReturn; return

if phase not 0 or 1: return
if phase == 0:
    clear AI+152; CombatShouted()
    if attackModeNotDetermined: DetermineAttackMode()
    if changed attack-mode branch requires waiting: addDebt(3); return
    if keep-distance flag: phase = 1; continue
    if selectedSpell != null: use separate skill-target path below
    if IsNoMeleeAttack() or IsNoAttack():
        clear attackModeDetermined; addDebt(3); return
    if InAttackRange(self, enemy, tolerance=0) or special biology flag:
        if now >= attackDeadline: BroadcastMove(self.position); ToCombat
        else: addDebt(3)
        return
    goal = point before enemy at sizeSelf + sizeEnemy + adjustedMaxRange
    adjustedMaxRange = maxRange > .5 ? maxRange-.5 : maxRange
    BroadcastMove(goal); phase=1; movement field=20
    reevaluateBudget = templateCategory==4 ? 10 :
        (5*GetCurrentTimingSpellCountDown()>0 ? thatValue : 150)

refresh current time; apply guarded pet shutdown / owner-distance checks
if enemy was cleared: ToReturn or ToRoam as above
if ordinary type11: SummonMonster(1,0)    // separate spawn/config rules, not unconditional C# summoning
resolve selectedSpell/target, else normal attack-range pair

normal ranges:
    minRange = configuredMin > 0 ? configuredMin+sizeSelf+sizeEnemy : 0
    maxRange = sizeSelf+sizeEnemy+(configuredMax>.5 ? configuredMax-.5 : configuredMax)
    distance = XY distance(self,enemy)

if keep-distance flag:
    use separate TryMoveAwayFromEnemy2 path, broadcast current and clear flag
else if distance <= maxRange:
    if minRange>0 and noLineOfSight(.4,2.2) and no special bypass flag:
        TryMoveAroundEnemy(); budget--; possibly phase=0; return
    if now >= attackDeadline or selectedSpell != null:
        ToCombat; BroadcastMove(self.position); return
    addDebt(3); return
else:
    result = TryMoveCloseToEnemy(distance-maxRange)
    result==3: guarded relationship removal; ToReturn; addDebt(3); return
    result==2: BroadcastMove(self.position); ToReturn
    result==4: if now>=attackDeadline or selectedSpell!=null:
                   ToCombat; BroadcastMove(self.position)
    other results: addDebt(3)
    budget--
    if budget<=0:
        DetermineAttackMode()
        if phase still1: reset budget to category/timing value above
```

`InAttackRange@A71D40` 确认用
`(sizeSelf + sizeEnemy + maxAttackRange + tolerance)^2 >= XYDistanceSquared`；Z 不参与。
GetSize 返回 `body+2128` 的 float；GetAttackRange 的 min 为 template+376，max 走
`CCharFormula::AttackRange@981CB0`，不是把 maxRange 配置直接当裸中心距离。

`CBiology` ctor `9499B0` 将此size初值设为float1。普通 `CNode::BornMonster` 在
`A4DF0E` 调 `GetModelData(false)`，`A4DF1A..A4DF1F` 将选定modelData+4写入body+2128；
modelData+16的scale另写body+2132，不能用缩放比例替代size。`GetModelData@93E130`
decompile失败后完整34条汇编确认，false时 `random()%modelCount` 选24字节model记录，
true时取首条；应出生时选一次，不在每个追击tick重选尺寸。

旧 `GetAllMonsterSize@87F990` 全238行读取 `..//Data//db//BoundInfo.ini`，逗号token0是
m/n模型名，去首字符取数字；n前缀加1000000；token7（原第8列）`strtod` 转float按模型ID存map。
`GetAllMonsterTemplate@8830D0` 默认model size1；命中此map时 `883119` 覆盖，再随24字节
model记录保存。没有证据让所有怪物使用size0。旧普通玩家 `CCharacter::GetSize@9C4950`
全11行在没有特殊跟随实体/变身等分支时返回1.5；特殊分支用另一实体虚槽+48或body float+1352。

当前规范库已有 `BoundInfo.ini`：source3、`config_bound_info/preamble`、ini/9列/6554行、
SHA-256 `de22c2a1e9cab8e05c2b8b5673e92a2995e6d31ee0447ac6abbc7b68e2088a20`。
当前第2..9列字典仍unverified，不能仅凭同名把旧第8列升级为当前已确认radius。
资料来源与字典保存在 `current-size-source-gap.json`（初查文件名保留，结果实际找到来源）。
当前模型ID选定、尺寸消费者及玩家尺寸仍需同版本独立读取；采用点实体0或参考默认1/1.5，
都必须明确其本地候选来源，不能称为已恢复的当前范围算法。

移动 goal 的真实形式为 `self * (range/distance) + enemy * ((distance-range)/distance)`。
`goal-range-asm-and-anchor-init-retry.json` 确认目标/自身 `GetSize` 实际返回 XMM0；
反编译误把此前距离平方寄存器沿用为 size，不据此引入平方距离相加。
`hunt-close-callsite-asm.json` 确认 `A82107..A82113` 真实 float 参数为 `distance-maxRange`，
而不是反编译函数签名中的额外浮点参数。

### 实际位移与失败码

`TryMoveCloseToEnemy@A7EC60` 使用 `AI.actualDeltaSeconds * owner.GetMovement()`，
clamp 步长到剩余中心距离余量；方向为当前敌人，goal 重算和最后广播点会考虑双方 size。
源方向变化/目标变化超过平方距离 1 才广播新的大目标；实际位置每次由服务端推进。
无移动速度或 IsNoMove 时，若 guard 越界返回 2，否则返回 1；剩余余量 `<.1` 返回 4。
有效位移进入 `TryMoveCloseToEnemyBySide`，临时标记附近阻挡对象，检查预计位置 guard，
实际调用 owner 虚槽 +264 移位并恢复阻挡标记。

这里已闭合调用方对结果码的控制分派；`BySide`、绕行、地形、碰撞内部算法没有作为本批
通用直线算法复原。当前 C# 采用线性追击应标候选，不能把旧寻路失败码伪装为已实现。
20/10/150 等是更新预算或运动参数，不是固定毫秒；前批已确认调度包含 15Hz 帧换算与延迟债务，
不能将“150次”一律换成10秒。

### 临时技能目标与锁定战斗目标

AI+176/184 是技能子系统：phase0 根据临时目标另算技能 range 并广播接近；缺目标时清除整组
selectedSpell 字段，再恢复普通锁定目标的范围。phase1 对 selectedSpell 调
`CheckInDownTime(spell)`：真实返回 `-1` 为可尝试，`1` 为技能 cooldown/disable，`2` 为全局 deadline。
其非负结果使临时目标不作为当前接近对象；失效技能会按具体分支清理，不直接替换 owner+872。
临时目标远处接近超过4整数秒有清理路径（`HuntFSM+8` 计时），但该计时不是永久仇恨锁。
技能 type3 且 range+84 为0时可用+92，另加 SpellGroup(type11) 与双方 size。

普通 owner type11 还有 template category11/4、AIData+368 mask0x447 的召回目标分支；
它在攻击 deadline+5秒和 AI+272+5秒双重条件后调用 `SummonCurrentEnemy`。
这不能翻译为“所有怪物五秒追不上就把玩家拉过来”。
水中玩家 type7、魅惑、type3083即时Combat、type1291主人/友好关系、keep-distance、
主动技能/阶段技能均必须保留专门分支；当前没有能力时应留诊断，不借普通 core 执行。

## Return：两阶段、目标选择与清理顺序

入口先检查 `owner+858 > 2`，有未消化更新债务就返回。
phase0 调 `CBiology::DoReturn@93F140`，其仅清 `owner+1988 bit0x40`，本身不回血。

### phase0 返程 goal

| 条件与顺序 | 实际选择 |
| --- | --- |
| `(owner.IsA() & 0x40B)==0x40B` | 特殊宠物清理后 ToRoam；没有普通返程位移 |
| route.mode6 | 清关系/目标/选定技能，goal=current，直接 ToRoam |
| 有 MonsterGroup | `GetReturnGoal(mob)`，即 AI.attackStart |
| 无 group，AI+292 byte ==3 | AI.attackStart；该 byte 不是巡逻 route.mode |
| 无 group，其余且 route.mode4/5 | AI.lastPatrolGoal |
| 无 group，其余普通 | birth，并把 lastPatrolGoal 同步 birth |

普通移动前对 action7 检查/启动 `LifeEntityCanDo/Do`；日志失败分支仍继续。
随后 `BroadcastMove(goal)`，phase=1，`AI+144=40`，预算250，方向=goal-self，`StateRun(true)`。
action7 的全业务含义未在本批展开，不直接声称“返程无敌”。

```text
if phase == 1:
    result = TryMoveCloseToGoal(pathFinding=true, fakeBlock=false, ignoreBlock=false)
    if budget>0 and (result & ~2) != 1:
        addDebt(3); budget--; return
    if result==3 or budget<=0:
        AIGoto(route.mode==5 ? lastPatrolGoal : goal)
    BroadcastMove(self.currentPosition)
    if not special biology action7 bypass flag: LifeEntityRemoveDo(action7,true)
    finishReturn()
```

result1 是普通抵达；result3 和预算到期走 fallback，但 `AIGoto@A723A0` 仍有 node block 检查，
受阻时仅广播当前位置，因此不能声称无条件瞬移必到 goal。
这里没有普通巡逻的2秒抵达休息：完成后直接执行以下清理并 ToRoam。

### finishReturn：不是无条件移除全部 buff 或重置所有属性

1. 收集 template 固定 enchant、额外 enchant、node/template类别、RebornInfo、node附加列表，
   生成需要保留/重新补充的 ID 资料。
2. `RemoveAllEnchants(CCheckExceptFromMissionServerAndIDs,false)`。
   实际谓词 `A84090`：保留 ID 列表非空时，命中 ID 或 enchant.byte+68 bit0x20 时不移除；
   **列表为空时直接 true**。不能仅凭类名声称所有 mission enchant 都一定保留。
3. 仅在 BiologyData.byte+94 mask `0x04` **未设** 时，body+320 写 `GetMaxHP`，
   body+344 写 `GetMaxBloodArmor`，清理 body+1768 的另一份int→CTime map及一字节状态；
   mask `0x04` 设置则跳过这些恢复。`+592` 实际是 BloodArmor，不能命名为 SP。
4. 按保留资料补充缺失 enchant（duration=-2），构造旧 ClientUpdateAttr key0/key29 同步；
   本批没有映射当前 HP/BloodArmor全部对应编码，因此禁止复制旧 key。
5. 清 selectedSpell / target / cast context 等 AI字段。若 RebornInfo 存在还恢复其 float+48
   到 owner+308并构造一条另同步，具体属性语义未推广。
6. `UnhookAllFightingRelation()`；attackStart=birth；存在条件 owner ID时 `ChangeOwner(...,0)`；
   清 owner 的额外状态，当前战斗目标=null，清 owner+2008的 int→int map。
7. 清多个 AI阶段/攻击标志，通知 MonsterGroup虚+24，然后 ToRoam。
8. 配置 AI+400非零或 body+340标志时启动3秒 event action（分别action53/action3），
   不能当所有普通 Return 固定停留。广播收集到的同步命令，调用 `ClearAllDownTime()`。

补读 `CBiology::ClearAllDownTime@93E340` 全4行确认它在此样本是空函数；不据函数名声称
返程重置全部技能CD。上面的map+1768与 `CheckInDownTime` 读取的spell map+1720不同，
后者key为ushort，前者key为int；本批不把两个容器混命名或清理当前不对应的冷却资料。

ToRoam 不清 route.cursor+312 或 lastPatrolGoal；C# 不应每次返程后重新构造 cursor0 的巡逻器
并称原流程一致。可保留 cursor，在实际 Roam 恢复时按前批普通 selector选择下一槽。

## Walk / Run 切换与广播

本批补读 `CAI::ProcessMessage@A778D0` 对三种状态消息的完整相关汇编区域及后继块。
`StateRun@A334D0` 只改 body+260 bit4、递增 revision并通知 StateController；速度广播是另一调用。

| 迁移 | 实际速度处理 |
| --- | --- |
| ToHunt | 非 type139 时 StateRun(true)；原 state是Roam才 GetMovement→ChangeSpeed；phase0/Hunt |
| ToReturn | 非 type139时 StateRun(true)；原 state是Roam才 GetMovement→ChangeSpeed；phase0/Return |
| ToRoam | StateRun(false)；原 state非Roam才 GetMovement→ChangeSpeed；phase0/Roam |

ToReturn 还包含已配置的 MissionServer 通知；不能把旧跨服 RMI加入当前本地网络。
旧 `ChangeSpeed@A74D90` 的属性键/整数线格式见前批；当前编码必须使用
[Impact 速度协议](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md) 已确认的 S57191 key2 float(speed*100)，
出生 S36124 则直接 float(speed)。停止目标的当前消费限制由当前端点独立研究。

## 当前可接入范围与仍需显式候选的地方

当前字段映射完成后，可维护每 actor 的 `Roam/Hunt/Return`、战斗目标、首次engage坐标、返程目标、
独立预算/deadline、移动goal及speed revision。攻击范围要明确是中心距离还是含双方size的边缘距离。
保持逐 actor 状态，AOI连接只订阅，死亡使追击/返程停止；当前目标死亡/离图处理应使用当前注册表关系，
不能只依据客户端可见集合决定是否仍活着。

必须记录候选边界：没有恢复旧 navmesh/LOS/绕行算法时，直线位移不等价；原宠物/技能/召回/eventaction
分支不借普通闭环执行；当前 flag/默认 guard/size/range 映射不足时不能按全怪统一半径或无条件回血。
Guard anchor不得每次Hunt tick刷新；返程抵达不要强行追加巡逻的2秒rest；不要以birth统一替代已记录engage点。
当前没有可执行攻击工厂时，只能明确停在技能/普攻尚未实现的状态，不能以播放动作等同真实命中。

### 普通无技能候选控制器的最小接口

```csharp
// 输入须已经过当前资料消费者验证；null 表示缺消费者，而非数值0。
OrdinaryAiInput(
    ActorSnapshot Self, ActorSnapshot? LockedEnemy, // 都来自共享注册表，包括Alive/地图/位置
    float WalkSpeed, float RunSpeed,
    float SelfRadius, float EnemyRadius, float MinAttackRange, float MaxAttackRange,
    float? ConfigGuardRadius, float? DefaultGuardRadius, // Config==0取default，不能把0当关闭
    bool? DisableLeash, bool? LeashFromBirth, bool? AllowMelee,
    bool HasGroupReturnGoal, bool HasSelectedSkill,
    ScenePatrolRoute? Route, double NowSeconds, double ActualDeltaSeconds);

OrdinaryAiState(
    RoamOrHuntOrCombatOrReturn State, int Phase, uint? EnemyId,
    ScenePoint Birth, ScenePoint AttackStart, ScenePoint ReturnGoal,
    int PatrolCursor, ScenePoint LastPatrolGoal,
    double AttackDeadlineSeconds, int ReevaluateBudget,
    ScenePatrolMotion Motion, bool IsAlive);
```

上述是接口建议，不是已编译源类型。`HasGroupReturnGoal` 是当前服务端的组业务能力输入，
不从 NPC 名字或客户端 BiologyId猜出。未建MonsterGroup但统一回attackStart时，应明确标本地策略。
`DisableLeash/LeashFromBirth/AllowMelee` 无映射时应记录缺口，不能默认为旧旗标已确认。

```text
on first engage while Roam:
    validate enemy belongs to current shared instance and is alive
    if ordinary route3 and AttackStart==Birth: AttackStart=Self.Position
    keep PatrolCursor and LastPatrolGoal
    enter Hunt; RunSpeed; Phase=0

Hunt tick:
    if Self dead: cancel motion/AI; return
    if enemy absent/dead/left current instance: enter Return; return
        // 旧owner目标靠关系移除清空；当前按注册表Alive/lease做显式等价适配
    resolve guard: Config!=0 ? Config : Default
    if required guard/flag/range consumer unknown: hold, diagnose; return
    if leash enabled and Enemy.Position outside anchor circle: enter Return; return
    if HasSelectedSkill: hold unsupported skill path; return
    centerAttackRadius = SelfRadius + EnemyRadius + MaxAttackRange
    if XY distance <= centerAttackRadius:
        stop prior motion with CURRENT mapped stop protocol
        if Now >= AttackDeadline: enter CombatAwaitExecution
        return
    goalEdgeRadius = SelfRadius + EnemyRadius + (MaxAttackRange>.5 ? MaxAttackRange-.5 : MaxAttackRange)
    goal = Enemy.Position - normalize(Enemy.Position-Self.Position)*goalEdgeRadius
    integrate RunSpeed*ActualDeltaSeconds toward goal; retain shared authority
    publish motion goal revision only when native target/source condition requires it
        // direct segment and absence of navmesh/LOS are explicit local candidates

enter Return:
    preserve PatrolCursor and LastPatrolGoal
    choose ReturnGoal from actual group/AI-mode/route condition table
    stop any old pursuit goal; set independent return goal at RunSpeed; Phase=0

Return tick:
    if Self dead: cancel motion/AI; return
    integrate toward ReturnGoal by actual delta
    if not arrived: continue
    clear fighting relations, EnemyId and skill context
    reset AttackStart=Birth
    apply mapped conditional health/enchant reset, otherwise retain explicit missing-consumer diagnosis
    enter Roam; WalkSpeed; Phase=0; keep cursor and LastPatrolGoal
    let ordinary Roam selector choose next slot; do not reconstruct cursor0
```

最后一段刻意没有将技能、碰撞失败、无条件回满、主人脱离等特殊行为伪装为普通能力。
到达攻击距离只进入待执行攻击状态；实际攻击要设置/推进独立 deadline并进入权威命中流水线。
当前Impact止动另由当前端点闭合：S44113 mode101进入 `140421F40` case101取消模型移动、
清全部movement队列并设置权威XY；可用于明确的状态迁移止动。此当前证据由主代理归档，
不来自V15同名函数。仅更新服务端 `IsMoving=false` 不能声称客户端已停止上一条目标。

### 接入现有共享场景的具体边界

建议 `SceneOrdinaryAiController` 的配置编译与运行状态分开。配置结果含
`Ready/HoldReasons`、walk/run、当前尺寸/攻击范围、原guard值及RawWasEmpty、类别与候选Boss资格、
原u64flags及已支持语义、`GroupNone/Managed/Unknown`、`Ordinary/Route/PetFollow/BossSlave`运行来源。
每项保留来源列、原键和候选标签，不把null转0。已映射数值guard0取45/75候选默认；显式非零guard
不依赖Boss来选择默认；半径负值/非有限值应有资料无效原因。当前字典没有数值本身的消费语义时，
即使SQL查询成功仍保留候选状态。

| 缺项或不支持条件 | 建议行为 |
| --- | --- |
| 生物u64目的/值解析未闭合 | 暂缓Hunt启用，保留已支持Roam；不得假设DisableLeash/NoMelee/Return恢复为false |
| guard0且Boss分类未闭合 | 暂缓Hunt，原因DefaultGuardClassUnknown；不能全怪统一45或75 |
| 当前尺寸/范围未闭合 | 使用显式可配置fallback并标候选，或暂缓Hunt；不能把旧字段当当前值 |
| group未知或BossSlave运行来源未实现 | 暂缓普通Hunt/Return配置，避免追出后无法选择合法返回目标 |
| 本地world明确没有组管理 | 可编译groupNone候选；普通无路线来源0/绑路线来源1均回birth，不称旧动态组已实现 |
| selectedSkill、主人跟随、特殊route/event/召回/保持距离分支未实现 | 独立不支持原因；不借普通直线追击误执行 |
| 禁攻击/禁近战flag已设 | 不进入普攻Combat；诊断或等待已有技能业务，不能以追击动画代替攻击 |
| 主动ScanChance=0 | 保持被动目标获取；type5/可受击资格本身不启动主动扫描 |

在进入Hunt前校验其Return能力，不能等追击过程中发现缺项才猜返程目标。
已进入的AI若动态能力失效，要先停止旧移动目标，再进入明确的暂缓状态；不要发未经验证的攻击。
攻击未接入时CombatAwaitExecution只承担停留/等待，权威命中与deadline由独立战斗处理器提交。

共享实例锁内推进一个稳定目标快照，目标引用包含actor身份和注册代次；玩家同actorId重新注册时，
旧lease或代次目标失效，不因新快照同ID又Alive就自动继承旧战斗关系。AOI不用于判定目标死亡/离图。
transport只发送最终motion/health变化，不能在锁内await网络或调用重新入锁的场景查询。

现有 `ScenePatrolController.Advance` 使用scene绝对elapsed。Hunt期间仅停调用、随后直接传当前elapsed，
会补跑整段追击时间；必须暂停巡逻时钟并在恢复时从真实位置重建下一段。
可提供 `Pause/ResumeAt(now,currentPosition)` 或独立累计Roam秒数，保存cursor、previousGoal、random状态，
按V15的Roam phase0选下一槽。不得新建cursor0，也不能沿用追击前segmentStart而跳回旧位置。
整个actor生命周期使用单调motion revision；切换控制器不能让revision碰撞连接已有目标缓存。

后续实现的有意义回归应覆盖：巡逻中途受击→Hunt→Return→保留cursor恢复且无补跑；
出生锚点与engage锚点flag切换；Guard0普通/首领分别45/75而当前缺键仍报告候选；
目标死亡/注销/同ID新lease使旧目标失效；禁普攻bit和未知group不会发错误攻击/返回目标；
停止消息在前、变速在移动前，静态NPC/物件全过程无移动。

## 原始证据索引

所有 VA / 旧对象位移只绑定页首 V15 hash。关键文件：

- `identity.json`、`symbol-discovery.json`；
- `hunt-update-head.json`、`hunt-update-tail.json`、合并可读 `hunt-update-full.cpp.txt`；
- `return-update-failure-or-head.json`、`return-inventory.json`、`return-asm-{000,200,400,600,800}.json`；
- `guard-area.json`、`reset-attack-start.json`、`monster-group-return-goal.json`；
- `biology-virtual-helper-symbols.json`、`in-attack-range.json`、`biology-size.json`、`biology-attack-range.json`；
- `try-close-enemy.json`、`hunt-close-callsite-asm.json`、`determine-attack-mode.json`；
- `biology-check-cooldown.json`、`anchor-cooldown-confirm.json`；
- `state-transitions-asm-predicate.json`、`state-run.json`、`return-enchant-predicate.json`；
- `goal-range-asm-and-anchor-init-retry.json`；
- `evidence-index.json` 包含覆盖断言与原始文件 SHA-256。

辅助导出/整理脚本也保存在同目录，只处理已保存的 MCP输出；不直接读取 IDB或样本来替代 MCP。
