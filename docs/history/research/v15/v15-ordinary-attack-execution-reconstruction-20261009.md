# V15 普通攻击执行、计时与返程恢复（B12）

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

日期：2026-10-09。**已确认：普通生物到达攻击范围后先进入 Combat，按独立 deadline
调用 Attack；Attack 只算结果、建立动作切片事件并广播起手，真正 HP 提交在切片事件到期后。**
攻击间隔有属性修正，不能只按资料原第17列定时扣血。当前可准备 typed 基础攻防/间隔输入，
以及共享实例中的返程 HP 恢复；完整普攻还需要命中/伤害输入与当前模型动作消费映射。

本报告对应的IDA研究阶段只读旧端代码并保存证据，未修改生产源码、运行数据库或前批报告。
随后获授权的最小返程HP接入单列于[返程HP候选适配](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md)。
旧端算法按[参考适配约定](../../snapshots/20261016/project/server-reference-policy.md)可作为 C# 候选逻辑；
当前协议、资料读取和原始 ID 必须继续依据 Impact。

## 样本与完整性

- V15 ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 实际模块 `ZoneServer`，image base `0x400000`，完整输入 SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  下文均为该样本 VA；RVA=VA−`0x400000`，偏移不用于当前对象布局。
- 开始前执行 `uv run --frozen task ida:check -- --port 13338` 并通过；新 `identity.json`
  断言实际模块、基址和完整哈希。所有新查询显式使用 `task ida:read -- <job> --port 13338`。
  没有切换模块、修改/保存 IDB、直接读取 IDB 文件或绕过 MCP。
- 新 raw：`work/exports/v15-server_ff7e039fe330/ordinary-attack-runtime-20261009/`。
  `evidence-index.json` 登记48份 MCP响应的哈希、完整性与复用文件；离线检查确认
  Attack 两页覆盖362个唯一汇编条目，CBiology::Attack全部193条、AttackResult全部226条、
  DelayDamageCut构造全部176条、Execute全部129条、Combat Update全部241条。
- Attack 反编译在 `A808F1`、CBiology::Attack在 `93D912` 失败，保留响应并用上述同 MCP
  完整汇编闭合。DelayDamageCut构造器的反编译参数列表失真，真实寄存器/栈参数以汇编为准；
  基类 KFM fallback 有局部变量分配警告，另核全部52条汇编。
- `A82C00`探针实际是 Idle Update，不用于普通攻击结论；常量探针 `A80826` 的第二操作数
  是寄存器而非地址，输出不作为常量证据。有效常量为 `A8098A→F043B0 float1`、
  `A8082A→F994C0 float10`、`646BD7→F04490 float100`。这些限制也记入索引。

前批已完整读取的 Hunt/Return、属性和 HP 消费链直接复用：
[Hunt / Return](v15-hunt-return-runtime-reconstruction-20261009.md)、
[生物属性](v15-biology-attribute-reconstruction.md)、
[HP 提交](v15-hp-damage-healing-reconstruction.md)、
[命中/防御参数](v15-combat-rate-parameters-reconstruction.md)、
[实时事件](v15-update-event-scheduling-reconstruction.md)。本批不把重复导出算成新算法。

## 基础参数：原列到模板与实际 getter

旧 `combat/S_Biology.ini` 为 V.9/69列，SHA-256
`df297bc86f0febf1c1df14d1675d6b6b768136e0383aacd31aa7ecfaa39b610b`。
`CBiologyData` reader `BD1A80` 的前1000条保存汇编足够闭合下表前缀，不称全部2313条已在本批复原。
旧 `GetAllMonsterTemplate@882F60` 已保存完整671行；新 `template-return-hunt-windows.json`
另核 `883210..88329B` 的类型与复制指令。

| 旧原列 / 读取 | BiologyData | CMonsterTemplate 写入 / VA | 实际用途 |
| --- | --- | --- | --- |
| 17，strtol后存word，`BD22DB` | `+164` u16 | `+104` DWORD，`883215/88321F` 零扩展 | AttackSpeed基础间隔单位，旧消费者0.1秒 |
| 18，strtol后存DWORD，`BD230B` | `+168` i32 | `+60` i32，`883260` | GetTemplateAttack `94AC60` |
| 19，`BD233A` | `+172` i32 | `+64`，`883269` | 本表仅登记相邻属性来源，未补完整 Recover 配置语义 |
| 20，`BD2369` | `+176` i32 | `+68`，`883272` | 本表仅登记相邻属性来源，未据此映射当前暴击列 |
| 21，`BD2398` | `+148` i32 | `+72` i32，`88327B` | GetTemplateMaxHp `94AC50` |
| 22，`BD23C7` | `+180` i32 | `+76` i32，`883284` | GetTemplateDefence `94AC70` |
| 23，`BD23F6` | `+184` i32 | `+80`，`88328D` | 保留未知相邻属性，不叫攻击或防御 |

因此**旧攻击源是原18、防御原22**；不能凭当前原22/23数值量级给它们命名。
当前独立 parser 布局与候选字段见[当前攻防输入](../../implementation/scene/biology-attack-defence-inputs-20261009.md)。
当前 V.11/71列的相同 ordinal 并不自行证明同义；当前 source/layout 已独立映射，
业务意义与间隔换算仍须明确引用此旧端候选来源。

`GetAttack@94AF70→Attack@980CA0(this,true)`；
`GetDefence@94AF20→Defence@97FE50(this,true)`；
`GetMeleeDamage@94AEC0→MeleeDamage@982600(this,true)→Attack`。
普通装备 getter 恒0，攻击和防御先按各自 effect rate 做单精度比例修正、lroundf和平加，
随后加入已启用的属性互转；Attack夹0..99,999,999，Defence夹0..99,999。
MeleeDamage不再把攻击 buff 乘一次。精度/互转完整表复用 B07，当前不能把原18直接叫最终普攻伤害。

### 实际攻击间隔

`CalcAttackSpeed@94AE40` 调 `CCharFormula::AttackSpeed@981A50`，写 actor `+1404`；
`GetAttackSpeed@94AAF0` 直接返回该int32。公式完整32条汇编为：

```text
speedEffect = clamp(effect.float@132, -50, 9999)
intervalTenths = max(5, lroundf(float32(template.i32@104)
                  * float32(float32(100 - GetRecoverRate()) - speedEffect) / 100))
```

`GetRecoverRate@94AEE0→RecoverRate@986F90`完整98条汇编：普通对象按等级低byte查 Level，
结合Level `+346`/旧parameter915门、DemandParam fallback及GetRecover，最后夹0..50%。
其等级行来源和恢复数值仍是实际依赖；**无buff不意味着 GetRecoverRate=0**。
模板日志 `883937` 显示基础单位×0.1；真实计时 `A8054B..A805DC` 更直接证明
取 getter 低16位有符号值，除10加秒、余数×100000加微秒，正规化后写 `AI+256/+264`。
低16位为负时 `A806AB` 记录日志并改用3；这不是普通合法值的默认间隔。
当前原17合法值及单位不能只靠旧日志推断，候选输入应保留 raw 值、当前 source 元数据和 policy 来源。

## Hunt → Combat → Attack 调度

Hunt无selectedSpell普通phase0先拒绝NoMelee/NoAttack；在含双方size的攻击范围内，
`A829F9..A82A57`在 `now >= attackDeadline` 时先广播当前位置再发 ToCombat。
范围/追击边缘规则复用 B11，不把旧frame budget 10/150当固定攻击间隔。

Combat `A809F0` 完整187行/241条：目标缺失或守卫越界进入Return；技能执行优先，
`CheckUseSpell`返回真就不走本轮普攻。无技能时NoMelee也不能进入Attack。
首次Combat Update的范围容差为0.5，随后为0；范围内 `A80E79..A80E9A`要求 **now严格大于deadline**
才调用Attack，范围外通常返回Hunt。普通type11的SummonMonster调用不是普攻伤害提交。
构造器 `A749A3..A749C1`把deadline初始化为当时now，不是出生后先等一整段攻击间隔。

`GetCurrentTimingSpellCountDown@A72E10`基于HP比例选阶段和runtime覆盖/AI资料块，
要求该块技能列表非空，返回块 `+20` u16；无适用列表返回0。
Hunt用 `5*返回值`做重评预算，不用于普通Attack的deadline。它不能代替GetAttackSpeed。

Attack入口 `A802F0`：目标不存在只记录；目标已死转Roam/Return。普通type11先检查IsMyEnemy，
模板基础间隔为0拒绝攻击；再检查动态/静态NoAttack及CanAttackFloat。
双方OnTriggerBefore、TargetTrigger、AttackTrigger可能改变存活/目标，需要再次核对。
普通未取消路径调用 owner 虚 `+328`，真实表指向 `CBiology::Attack@93D700`。
这一步计算结果，**没有写目标HP**。

完成/取消后的共同尾部执行OnTriggerAfter、战斗事件/计时检查，并以当前now重置下一攻击deadline，
随后 `A805EA`增加owner schedulingDebt **20帧**、清攻击标志、DetermineAttackMode。
15帧/秒及消费方式已在[巡逻计时](v15-patrol-runtime-reconstruction-20261009.md)确认：
AI Update会先消费delay债并受无人可见降频影响，所以实际再执行时点是deadline和调度机会共同决定。
晚tick不补算多次普攻，不能把20帧当20秒，也不能称每1/15秒一定攻击一次。

## 结果裁定与模型动作切片

### CBiology::Attack：不是恒命中

193条完整汇编显示：初始化damage/result=0；先要求目标 `LifeEntityCanDo(action0)`，
特殊状态门返回result `0x20`；目标朝向改变也有模板flag条件。
普通路径 `93D7D9`用 `CalculateHitRate(attacker,defender,nullptr)`，RNG为GetShortRand(10000)。
`93D804/93D808`按**signed16阈值 >= signed16随机数**接受；失败只写result8、damage0。
这一边界不同于已读技能HitMagic的严格>，不能共用一个未经区分的比较。
觉醒等级额外闪避有独立 `ExtraDodgeByAwakenLv`/random()%100分支，result `0x800`。

命中后 `93D9A6`调用 `CalculatePhysicalDamage(CBiology*,target)@988230`，result带1；
随后 `CalculatePhysicalCriticalRate@985320`接受阈值>=random()%10000，
`CalculatePhysicalCriticalDamage@97FC40`返回正值才附加result2。
物理伤害依赖最终MeleeDamage、模板浮动、DefenceReduce、双方等级、元素及PVP修正，
结果<=4时走random(4)+1。完整旧公式与特殊参数仍复用既有战斗资料；
当前仅17/18/22三列不足以冒充所有命中、暴击、元素与玩家最终防御输入。

### KFM 决定什么时候提交与分几次提交

Attack `A80782`调用所选actor KFM虚+24；真实MonsterKfm表为
`CMonsterKfm::GetAttackIDCut@56A160`，完整101条汇编。
它按可用攻击motion数组随机选项，读motion对应的24byte TextKey列表。
令 `budget=max(5, endTimeInput-4)`，输入为GetAttackSpeed；所选motion固有末时间大于budget时，
每个key的time和相邻整数字段乘 `float(budget)/motionEnd` 后截断。
没有有效keys/末时间时调用基类fallback，明确motion1020和一个time=endTimeInput的key；
这属于旧端fallback，不授权当前随意发动画1020。

```text
flyTenths = validPositiveShort(DefaultFlySpeed)
              ? lroundf(distanceXYZ(attacker,target) / thatSpeed * 10) : 0
delayTime = selectedKfm.GetHitDelayTime(motion)   # 旧Monster实现566E20恒0
rate = motionEndTime>0 ? float(GetAttackSpeed())/motionEndTime : 1.0
```

`CKfm::GetMotionEndTime@5675A0`按motion查map项+8整数；缺项返回0。
起手事件构造 `A808F1`传入双方ID、已算damage/result、hurtType1、keys、flyTenths、delayTime、rate，
通过真实虚+128 `CBiology::AddUpdateEvent@93D5A0`加入实体事件容器。
`A80974`向可见范围广播旧ClientMeleeAttack起手，含source/target、damage、result、正motion、opaque0。
起手广播并未替代伤害提交。

## DelayDamageCut 到期提交

构造器 `646B30`保存双方actor ID、结果、hurtType、keys及节点ID，不持有直接目标指针。
result带8且keys数>1时只保留首key。把总damage按实际key数均分，余数放最后一个；
keys为空会失去有效除数，当前适配必须显式验证，不复刻原生异常除法。
首deadline是 `CUpdateEvent`构造的now加 **首key.time+flyTenths，单位0.1秒**。
rate存为 `trunc(float(rate)*100)`，delayTime与累计delay分别保存；这不是attackDeadline。

Execute `646660`：重查双方实体，缺失/死亡则取消/从owner容器移除；未在此重查距离或重新裁定随机命中。
对当前key调owner虚+336，真实为 `CBiology::AttackResult@943A70`，传本切片damage、预算result、hurtType、
first=(index==0)、总damage和key+16反应参数。若最后切片或任一方死亡则移除，不再续期。
否则要求下一key.time严格增长，deadline在**原deadline**上增加差值。
汇编 `6467A4..6467DB`还加累计delay×rate100×rate100微秒；旧Monster delay=0时该项为0。
这份真实算术不简化为“全部动画时间再乘rate一次”，极端int溢出仍不当作C#安全政策。

事件IsValid/Continue使用标准CUpdateEvent active标志；实际调度器每轮对Continue续期对象最多Execute一次，
晚到事件不在同轮补完所有keys。实体Add/Remove与队列active的闭环复用B05，不能在每个会话重复调度。
当前需用共享实体generation/player lease取消过期pending事件；这是本地更明确的身份约束，
不称V15原事件已携带Guid lease。

### AttackResult 才进入 HP 提交

`943AB8`再次检查目标LifeEntityCanDo(action0)，通过后 `943B55`调目标虚+344 GetHurt。
普通生物为 `9441F0`，玩家为 `9C8E80→A3D4A0`：实际伤害引用可被吸收/保护改变，HP写回后返回死亡bool。
`943B88`死亡时result加4；构造目标HP属性通知和motionFFFF的最终MeleeAttack结果，
`943CAD`广播后 `943E23`调目标KilledBy，first切片还控制Hit/Miss触发一次。
修正伤害与实际HP减少不同，过量伤害不保证引用damage已夹到旧HP；当前共享健康结果应分别保留它们。

## Return 恢复消费者与可接入边界

Return到达后的流程复用B11全部965条。`A83593`先按实际保留谓词移除enchant；
随后 `A835AA`检查旧Biology原12的u64 mask `0x4000000000000`（bit50）。
未设时 `A83C95`调GetMaxHP `94AF40→MaxHP@980940(this,true)`写body+320；
`A83CAC`调GetMaxBloodArmor `94AF30→MaxBloodArmor`写body+344。
这是HP与BloodArmor，**不是SP恢复**。同时清另一int→CTime容器与状态，不能概括为清所有技能冷却。
`ClearAllDownTime@93E340`本样本完整函数为空。

后续分别构造旧HP key0及BloodArmor key29通知，清关系/目标/owner、重置anchor、通知组并ToRoam。
恢复触发在完成返程时，DoReturn本身只清flag，开始Return时不回血；死亡或未知返程能力不应触发恢复。
当前可依据已完成的候选SkipReturnRecovery、共享MaxHp和ReturnCompletions，在共享实例完成时
仅提交已支持HP恢复，再发当前S53742的实际增量。BloodArmor当前没有完整字段/协议映射，保留缺口。
这不能称已复刻旧buff移除、最大HP动态重算、BloodArmor或全部冷却清理。

## 当前 typed 接口与最小闭环

当前样本 `game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；
静态读取继续使用规范SQLite和原client_id。当前原列类型/来源由本轮独立当前报告核对，
controller不读旧偏移、RawFields或另一份硬编码资料。

| 层 | 可以实施 / 需要 typed 输入 | 当前缺项或政策 |
| --- | --- | --- |
| 基础资料准备 | 原17 interval units、18 base attack、22 base defence，raw-empty/source/evidence | 最终语义与0.1秒换算明确V15候选；无实际攻击消费者的当前闭合 |
| 返程HP | 已存活biology、一次ReturnCompletions、候选skip flag、共享MaxHp | 只恢复HP，不猜BloodArmor/动态enchant/冷却 |
| 普攻计划 | 同共享实例双方identity/alive/current位置、资格、NoAttack/NoMelee、双方radius/range；final间隔、时钟与执行能力 | 已有Hunt几何可复用；final间隔需RecoverRate/effect贡献，不能默认恒等raw17 |
| 结果计算 | 服务端命中/暴击阈值、受支持物理伤害公式/元素/防御/等级输入、服务端RNG | 当前三列不足以闭合；技能参数和玩家最终属性不可伪造 |
| 动作与切片 | 已选当前模型的攻击motion、递增keys、末时间、flight参数、明确fallback能力 | 当前起手到模型text key消费已独立补读；规范KFM/key资料、普通结果缓存生产与服务端切片时间仍缺，禁止复制旧motion1020 |
| 到期执行 | instance key、source generation、target player lease/generation、immutable plan、deadline/index | alive/lease改变取消；不能由AOI连接次数倍增；late tick不任意补跑多次 |
| HP与持久化 | 共享gate下再次校验双方身份，事务成功后提交actual HP/死亡一次；随后transport | 现TryDamage是player→biology内部入口；不能直接用于mob→player或绕过SQLite事务 |

可以把计算器输出作为不可变 `ResolvedOrdinaryAttack` 输入调度模块：source/target identity、
resolved damage/result、受支持motion与keys、下一attackDeadline；调度器不从客户端收伤害量。
HP提交返回 requested/resolved/actual、before/after、版本和一次死亡事件，表现由事务成功后发送。
这属于接口建议，本批没有新增此类型或授权虚构固定命中/周期扣血。

当前已确认[S219直接结果](../../implementation/combat/healing-presentation.md) body18：source u32、target u32、signed value4、
flags u16、motion u16、Field48 u16；FFFF在 `1404235E0→1404DD950`走直接结果。
官服已有flags1/3/5/8实例，与旧ClientMeleeAttack仍登记为业务候选。
当前非FFFF起手、模型text key和hit回调已由[普通攻击表现报告](../../implementation/combat/melee-action-presentation-20261009.md)
独立闭合；正常amount到结果缓存的生产，以及服务端可用的typed动作切片时间仍待映射。
当前[S53742](../../implementation/combat/combat-rejection-and-nonplayer-hp.md)负责独立权威HP增量，AOI重入使用共享现值；
[S8941](../../snapshots/20261016/protocols/ordinary-skill-results.md)是需要技能定义的技能结果，不能代替未知普通动作。
已映射协议不等于已完成普攻数值/动画时序；当前客户端真实攻击、返程回血表现仍待实机复测。

## 原始证据索引

新目录的 `*-job.json` 与 `*-cli.log` 保留调用、端点和失败结果，`*.cpp.txt/*.asm.txt`仅为可读派生：

- `symbols-and-vtable.json`、`core-symbols.json`、`commit-symbols-and-slots.json`：普通实体实际虚槽。
- `combat-attack-asm-000/256.json`、`biology-attack-asm-000.json`、`combat-update-asm-000.json`：执行与计时。
- `get-attack-speed.json`、`calc-attack-speed.json`、`attack-speed-formula-asm.json`、
  `recover-rate-formula.json`及汇编：实际间隔属性依赖。
- `monster-kfm-attack-cut.json`及汇编、`kfm-vtables.json`、`monster-kfm-hit-delay.json`、
  `base-kfm-attack-cut-asm.json`、`kfm-motion-end.json`：动作选择/缩放/fallback。
- `delay-damage-constructor*.json`、`delay-damage-execute*.json`、`delay-event-and-command-vtables.json`：切片调度。
- `biology-attack-result*.json`、`client-melee-serialize*.json`：提交、通知及旧协议证据；旧协议不直接生产。
- `template-return-hunt-windows.json`、`biology-max-hp-getter.json`、`biology-max-blood-armor.json`、
  `biology-clear-all-downtime.json`：源列写入与返程资源消费者。
- `evidence-index.json`：每份响应与26份旧证据哈希、完整性、未采用探针；`audit-evidence.py`可离线重算。
