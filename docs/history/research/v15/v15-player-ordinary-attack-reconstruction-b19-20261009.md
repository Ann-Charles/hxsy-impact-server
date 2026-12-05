# V15 玩家对普通怪物的普攻裁定与时序（B19）

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

日期：2026-10-09。本批只读闭合玩家专用普通攻击入口、命中/暴击比较、物理伤害重载、
冷却、武器动作切片与耐久职责。**不能把已实现的生物攻击玩家公式反向使用：玩家命中和
暴击均严格 `>`，伤害的等级差系数及下限分支不同，请求冷却还有独立 0.8 倍截断。**
可以据此设计纯 C# 候选模块，但当前目标 Dodge、玩家最终武器伤害选择、EQ 波动与玩家
动作时序仍需映射；本报告不授权把未知输入设零后开启玩家伤害。

## 样本、范围与完整性

- 实际 MCP：`http://127.0.0.1:13338/mcp`。开始前 `ida:check -- --port 13338` 通过，
  随后真实身份查询确认模块 `ZoneServer`、image base `0x400000`、完整输入 SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  以下地址均为该样本 VA，RVA=VA−`0x400000`；旧偏移、类型及消息 ID 不用于当前布局。
- V15 ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 新 raw：`work/exports/v15-server_ff7e039fe330/player-ordinary-attack-b19-20261009/`。
  55 份新 MCP 响应全部保留：25 份完整反编译、10 页汇编、14 份身份/符号/引用/真实
  虚表及常量支持查询、6 份反编译失败。支持查询不单独证明函数业务。
- 10 页汇编覆盖 7 个完整函数、1762 个唯一条目：玩家工厂 MeleeAttack 508、
  Character Attack 315、Character AttackResult 326、玩家物理伤害 212、
  AwakenCoefficient 125、请求 Execute 165、命中阈值 111。分页地址无重叠、缺页，
  尾游标 done 且唯一条目数等于实际 total。
- Character Attack/AttackResult、MeleeAttack、玩家物理伤害、AwakenCoefficient 的
  失败反编译均由上述完整汇编替代。`CBiology::GetHurt@9441F0` 仍反编译失败，本批
  **未完整恢复其巨大函数**；只确认玩家结果函数到该实际虚入口，不称全部保护/归属分支
  已清。请求 Execute 的 Hex-Rays 有局部变量警告，控制流以完整165条汇编为准。
- 没有查询当前13336、切换/保存 IDB、修改生产/测试/运行数据库或启动服务。
  当前客户端进攻属性由独立[当前面板研究](../../implementation/character/player-offensive-attributes-b19-20261009.md)负责。
  本批证据索引为 raw 目录下 `evidence-index.json`，登记复用链、响应角色与文件哈希。

规范 SQLite 通过 `mode=ro` 先读 dataset、source_tables、source_layouts 和 field_dictionary，
再查原 client_key。前后 SHA-256 均为
`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
当前 game SHA-256 为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
定向来源诊断 `source-input-boundary-v2.json` 仅作证据，不是运行资料副本。

## 实际入口与资格顺序

```text
CNE_CZ_ZoneServerMeleeAttack.Execute 764600
  → CPlayerFactory.MeleeAttack(player, target, range=false) 57C370
  → CCharacter.CanAttack 9CCA40
  → player virtual+328 = CCharacter.Attack 9C6390
  → CalculatePhysicalDamage(CCharacter*, target, range) 9899D0
  → CCharKfm.GetAttackIDCut 56A2D0
  → CEventDelayDamageCut.Ctor / Execute 646B30 / 646660
  → player virtual+336 = CCharacter.AttackResult 9E6A80
  → ordinary mob virtual+344 = CBiology.GetHurt 9441F0
```

请求入口要求有效连接、连接尚未断开、实际来源类型7。按来源节点查询请求目标，并比较
目标节点与玩家节点；无目标或不同节点退出。请求 byte+40 的值1是非法攻击上报分支，
2是状态控制分支，不能都当作一次普通伤害请求。普通路径使用 `range=false`。
玩家 `+3092` 为零只记录 IllegalLog 后继续；汇编 `7646A2..7646CE/764780..764796`
**没有比较保存目标 ID 与请求目标 ID 并据此拒绝**，不能由错误反编译补出目标绑定门。
这不替代当前服务端应有的 actor/generation/player lease 校验。

工厂在普通分支有下列顺序：

1. 处理旧状态/骑乘侧效应，并对 runtime `player+648`、`+1368==1` 退出；本批保留中性
   偏移，不给这两项未知业务名称。取得 `GetAttackSpeed` 的完整 int32。
2. 目标类型11时读其 Biology 原 flags：`0x40000` 直接拒绝，`0x20000` 进入独立
   simpleAttack 路径。后者可算 `targetHP+1`，且绕过普通冷却，**不在普通候选范围**。
3. 普通分支检查迁移无敌、目标死亡，先尝试写普通攻击冷却，失败则退出。
4. `CanAttack` 检查来源 `CanDo(action1)`、NoAttack、CoRiding、目标死亡、友方、
   节点 Peaceful、来源 byte+260 mask0x40 对类型11、目标原 flag `0x400` 的不可受伤门，
   以及 `CanAttackFloat`。失败返回错误码；非零错误不执行普通 Attack。
5. 范围通过后处理旧关联实体、`LifeEntityDo(action21)`、UnderAttackedBy 和
   OnTriggerBefore / TargetTrigger / AttackTrigger；触发点后再次检查双方死亡。
   这些触发器可改变状态，不能把“低等级”当作自动空效果证明。
6. 普通 Attack 计算结果，再建立事件、广播动作起手，最后执行双方 OnTriggerAfter。

`CanAttack` 普通范围为 `AttackRange.max + self.GetSize() + target.GetSize() + 1.5`，
min 来自 AttackRange；HowClose 返回2时拒绝为535。来源 `GetAttackRange` 的普通分支
优先 runtime override，否则读取主武器/默认 TwoHand 属性并除100；当前模型半径可用
独立 bounds 资料，但旧武器范围、默认 TwoHand 常量不能直接填入当前请求校验。
类型7/11仅是此 V15 样本身份，不等于当前客户端 type5 的数值。

## 冷却、速度与武器资源

`57C551..57C568` 以 double 将完整 AttackSpeed 乘 `0.8`，`cvttsd2si` 向零截断，
传给 `UpdateAttackDownTime@5AA130` 时再按低16位有符号数解释。
常量 `FAB1E8` 原bits=`3FE999999999999A`。函数以真实秒/微秒时间比较：

```text
cooldownTenths = signed16(trunc_to_int32(double(attackSpeedTenths) * 0.8))
if now <= savedAttackDeadline: reject
savedAttackDeadline = now + cooldownTenths * 0.1 seconds
```

它发生在 `CanAttack`、距离与友敌判定**之前**，因此普通请求可能先消费冷却后被拒绝。
动作 key budget 使用完整 AttackSpeed，不用上述0.8倍值。不能将请求门、动画末时间、
切片 deadline 合成一个 interval。负值/窄化溢出应由本地候选显式拒绝，不称旧端已有拒绝。

旧玩家 `AttackSpeed@981970` 的普通公式：

```text
base = EQAttr[11] + (mainWeapon ? mainWeapon.attr[11] : CWeapon.TwoHand.defaultInterval)
effect = clamp(E.float@132, -50, 9999)
attackSpeedTenths = max(5, lroundf(float32(base)
    * float32(float32(100 - GetRecoverRate() - effect) / 100)))
```

GetRecoverRate 不是“无 buff 就为0”。当前面板的“速度”缓存不能直接当作此 tenths
间隔；武器间隔、EQ贡献、换算职责须独立映射。

普通直接链没有进入 SpellCard/UseSkill 的 SP 或技能冷却流程，但仍有武器耐久消费：
`Character.Attack@9C64EA` 在命中随机数之前，对非玩家目标调用
`DecreaseWeaponDurability@57D740`。`CheckDecWeaponDurability@981AF0` 用
`signed16(trunc(P20)) > Random(100)`；通过后主武器模板 word+452 非零、当前 signed16
耐久>0时扣1并通知。降至0可刷新装备及最终属性。**miss 也已经过此资源门**。
无主武器或模板不支持耐久才是显式 no-op；未知耐久资格不能称无资源攻击。

| 原参数 key / 来源 | V15原列2 | 当前同key原列2 | 接入意义 |
| --- | --- | --- | --- |
| 10 / 原row9 | 130 | 130 / row6 | 玩家 CriticalDamage 基础公式旁证；不是全套最终值 |
| 11 / 原row10 | 0 | 0 / row7 | 玩家 HitRate 基础项 |
| 12 / 原row11 | 100 | 缺键 | 候选基础命中100须标 V15 策略来源 |
| 20 / 原row19 | 3 | 缺键 | 当前武器耐久概率缺口，不默认为0 |
| 834 / 原row833 | 5 | 5 / row425 | 防御第一层额外上限 |
| 835 / 原row834 | 3.5 | 3.5 / row426 | 防御溢出步长 |
| 915 / 原row914 | 100 | 100 / row485 | 本批有限低等级范围依据 |

V15 `S_Parameter.ini` member=`hxsy/Data/db/S_Parameter.ini`，V.1/3列，SHA-256
`1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`。
当前 `C_Parameter.ini` SHA-256
`d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。
原key到槽的装载证据复用[参数报告](v15-combat-rate-parameters-reconstruction.md)，
同键值相同不证明当前消费者算法相同。

## 玩家专用命中与暴击

有限普通候选要求双方实际等级1..100、源正常玩家形态、目标普通非浮空生物、空已知
CombatEffects/元素/武器修正，不能仅因等级低便跳过未知修正。令 `F32` 表示每步单精度，
`Round` 是 lroundf 的半值远离0，`Short` 是低16位有符号解释：

```text
L = min(playerLevel, mobLevel)
q = min(280, max(0, F32(F32(F32(L)*F32(L) + 30) / 20)))
dodgeRate = clamp(F32(mobFinalDodge / q), 0, 95)
hitThreshold = Round(F32(max(5, F32(F32(P12 + playerHitRate)
                                  - dodgeRate + signed16(HitRateExt))) * 100))
hit = Short(hitThreshold) > Short(Random(10000))
criticalThreshold = clamp(Round(F32(clamp(F32(playerCritical / q),0,100) * 100)),0,10000)
critical = Short(criticalThreshold) > Short(Random(10000))
```

完整 `CalculateHitRate@985B80` 实际从玩家 `+6544` 读 HitRateExt；player→mob 的普通
命中后清零。miss 后加10只在目标类型7分支，不能给玩家打怪也累加这项。
源最终 HitRate `97F550` 先 Round(P11+effect+EQAttr[6])，普通下限−50、上限75，
效果可改上限且限100；与生物 HitRate 下限0不同。阈值没有10000上限，极端值需明确
本地有限值/Short窄化策略，不能把比较改成生物 `>=` 或悄悄删除旧窄化。

Critical/Dodge/Defence 三条通用函数都含真实 player7→mob11 的 min等级分支；
Critical/Dodge 查询原攻击方等级低byte的 Level 行，Defence 查询调整后的min等级行。
本批双方≤P915时实际使用上述 /20 分母，不需要未知觉醒分母字段；更高等级拒绝或另研究。
完整有效果的防御双层溢出与闪避效果职责复用[参数报告](v15-combat-rate-parameters-reconstruction.md)。

## 玩家专用物理伤害

`GetMeleeDamage` 的实际玩家虚槽+664为 `A1FF20`，普通形态明确调
`MeleeDamage(player, equipmentSlot5, convertAttributes=true)@9822B0`：主武器 Attack
与 EQ Attack 合成参数，再进入玩家最终 Attack。**不是无装备参数的 GetAttack()**。
关联生物变身走另一重载，不属于本批普通候选。

`CalculatePhysicalDamage(CCharacter*,target,range)@9899D0` 的完整212条指令确认：

```text
levelOffset = clamp(F32((playerLevel - targetValidLevel) * 0.25), -10, 10)
R = DefenceReduce(player, mob)        # min等级，普通75%及P834/P835第一层仍有效
W = F32(playerEQWave)
I = W==0 ? 0 : F32(doubleRandomRemainder(W*10000) / 10000)
B = F32(F32(F32(F32(2*I + 100) - W) * playerFinalMeleeDamage) / 100)
factor = F32(F32(100 - R) + F32(levelOffset + levelOffset))
damage = Round(F32(F32(F32(factor * B) * 100) / 10000))
damage = PhysicalAttributeDamage(player, mob, damage)   # source7/target11实际原值返回
damage = PvPDamageReduce(player, mob, damage)           # source7/target11实际原值返回
damage = Round(F32(F32(damage) * F32((100 + weaponDamageEffect) / 100)))
if damage <= 4: damage = Random(4) + 1
damage = Round(F32(F32(damage) * AwakenCoefficient(player,mob)))
```

Wave 非零的实际 random 后用 double / x87 FPREM 取余；本地首个纯模块可以只接受
显式已知 Wave0，不能把未知 EQWave 默认0。Wave0也保留 `100*MeleeDamage/100`
的单精度阶段，不随意化简以保证舍入次序。
**该玩家重载没有生物重载的 `max(25,100-R+2L)` 下限**；等级差为0.25并夹−10..10。
物理属性原值返回由旧 `982760` 全117条汇编证明，PVP原值返回由本批 `97EA40` 全59行证明。
AwakenCoefficient `989790` 完整125条显示双方等级均低于P915、或任一等于P915时返回1；
超过该范围的分支不能沿用此简式。

命中且暴击判定通过，`CalculatePhysicalCriticalDamage@97FC40` 再改写 damage。
空已知效果、无武器额外暴伤、无觉醒额外时，乘数是 `clamp(playerFinalCritDamage,100,300)`；
相乘先 signed64，转float后除100并 lroundf。只有返回damage>0才置旧critical标志。
完整特殊效果式与signed64乘法证据复用前批，不能把最终 CriticalDamage 属性本身强改到100。

旧目标 Dodge 原来源可闭合：Biology原23→Data+184→MonsterTemplate+80
（B12 reader `BD23F6` / template `88328D`），getter `94ACA0`，真实生物虚槽+968；
`94AF10→Dodge9810B0` 调该getter、EquipAttr5及 effects，最终夹0..99999。
普通 Equip0/空已知 effects 下保留 templateDodge；当前C_Biology原23虽有值及原字段布局，
尚缺当前语义映射，不因旧同ordinal升级为当前 Dodge。

## 玩家动作与延期 HP 职责

真实 CCharKfm vtable `F99400` address point+16：+24→`56A2D0`，+64→`566DB0`。
前者先按主武器模板type查动作 vector，取**第一项**及其末时间，再按 action 查 TextKey。
缺 key 则取默认动作 vector 第一项；仍缺 key/末时间才进旧 CKfm fallback。
关联Kfm可委托另一个实例；这不是生物动作数组的随机3:1选择，也不证明当前玩家可直接
使用怪物1020/1120。`566DB0` 全25行所有分支把 hitDelayTime 写0。

输入完整 AttackSpeed，`budget=max(5, attackSpeedTenths-4)`；若 budget<所选固有末时间，
每个24byte key 的 time与相邻整数按 `F32(budget/end)` 乘后向零截断。末时间查
`5675A0`；工厂同时算 `rate=AttackSpeed/end`（end<=0则1）。只有主武器模板byte+644
标记且 DefaultFlySpeed>0时计算 `lroundf(distanceXYZ/flySpeed*10)`，否则 flyTenths0。
这些武器字段、玩家 KFM registry/武器type→action关联在当前仍是独立缺口。

事件构造 `646B30` 和执行 `646660` 复用并实际读清完整176/129条：

- 保存原双方 ID、节点 ID、总damage/result、hurtType和keys。miss仅保留首key；总damage
  均分到实际key数、余数放最后一项。空keys需要本地拒绝；旧构造未提供安全空列表处理。
- 首deadline=事件构造now+(首key.time+flyTenths)/10秒；后续在旧deadline上加key差。
  下一key.time<=前key.time即取消，不同于当前候选可选择等时按顺序处理的本地策略。
  rate100与累计delay的旧乘算保持前批职责；普通玩家hitDelay0时该额外项为0。
- 到期重查双方实体、死亡/缺失即取消。没有重查距离、重抽命中或攻击随机结果。
  当前 generation/lease/范围取消可以更严格，但应标本地政策，不能写成V15原生字段。
- 到期调用玩家 `AttackResult9E6A80`，而非生物 `943A70`。它先检查目标CanDo(action0)，
  调真正目标GetHurt，由其修正damage引用/HP/死亡，再发absolute HP、BloodArmor及
  motionFFFF的per-cut结果，死亡再调KilledBy。first只执行一次 Hit/Miss触发。
- 正action起手包含预先总damage/result，但没有提交目标HP；当前线格式/标志继续用
  当前已读协议，不能复制旧字段、`0x04`死亡位或BloodArmor29键。

本批确认 `AttackResult→CBiology.GetHurt` 的真实分派与切片职责，**没有把GetHurt的
全部吸收、无敌、ownership、damage-ref修正恢复成普通数学减法**。最小本地共享HP候选
可采用已存在 CommitHealth/lease/journal 契约；特殊保护/效果应hold，而非假称原生完整。

## 可实现 typed 候选与当前门槛

建议纯模块将玩家链与生物攻击模块分开，输入不含旧对象偏移或原消息 ID：

```text
PlayerMeleeInputs:
  SourceLevel, FinalMeleeDamage, FinalCritical, FinalCriticalDamage,
  FinalHitRate, HitRateExt, KnownEQWave, AttackSpeedTenths,
  WeaponRange, WeaponType, KnownDurabilityPolicy, ExplicitEmptyCombatEffects
MobMeleeTargetInputs:
  TargetLevel, FinalDefence, FinalDodge, Radius,
  Alive, AttackAllowed, DamageProtectionKnownEmpty
PlayerAttackClock:
  savedAttackDeadline, current actual seconds
PlayerAttackPresentation:
  current explicit action, validated current keys/end, known flight policy
Result:
  rejected reason / miss / hit / critical, total damage,
  source-timed cuts and cooldown / resource intent
```

冷却接受函数与纯裁定函数可先按上述 V15顺序独立实现，随机数由调用方注入；当前适配
校验应拒绝非有限、负值、未知修正、未证明动作或溢出，不冒充旧端的窄化/包裹行为。
资源意图、HP journal和网络通知不能在纯函数里执行，最终提交复用共享实例身份检查。

| 当前已有事实 | 可用程度 / 本批不补出的缺口 |
| --- | --- |
| Class4/Level1本地初始profile | 是已有策略对象，不是canonical内一条最终战斗公式；初始wire字段需当前真实getter映射 |
| 当前防御/闪躲缓存PlayerData+36/+40 | 玩家作防守方的缓存业务已闭合；不能给目标怪物填这两值 |
| 当前玩家主/副伤害、Critical、速度、爆伤/命中float | 独立B19面板报告正在闭合；即便标签闭合，也不自动选主武器或证明当前战斗直接读面板 |
| 当前规范C_Biology17/18/22与已接typed final属性 | 支持已登记生物候选interval/Attack/Defence；玩家反向公式仍独立 |
| 当前C_Biology原23 | 数据可读，例如40323/41071为10、48365为764；当前Dodge业务尚未闭合，保持未知 |
| 当前参数P10/P11/P834/P835/P915 | 原key存在、来源哈希已核；作为V15候选取值需要策略标签 |
| 当前P12/P20 | 缺key。不能默认为0、更不能把旧S表导入当前库替代当前证据 |
| 当前canonical已有8份生物KFM及32自动生物候选 | 不等于玩家KFM/武器动作资料已存在，不沿用怪物action默认/备用family |
| C59811当前解析与wire字段 | 由root/当前代理单独研究，本报告不读取13336或给旧请求字段当前名称 |

本批交付是只读参考与明确实现接口。玩家普通伤害保持未开启；活动NPC阶段及Mission
生成资格不受本研究改变。后续优先补当前怪物Dodge、主武器最终伤害与玩家动作链，再
决定有来源标签的有限候选入口；不因请求已解析就对共享怪物扣血。
