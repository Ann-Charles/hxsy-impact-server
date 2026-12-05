# V15：施法时间与技能冷却算法还原

> 2026-10-09 文档校正：旧端施法/CD控制链是V15候选参考；本批Impact未映射范围已有[目标技能时间适配](../../implementation/combat/player-skill-timing-adaptation-b23-20261009.md)子集，不代表所有类别、效果与资源状态都已恢复。

日期：2026-10-08，分批还原B01。状态：下述公式、技能冷却写入及检查普通路径已确认；
当前Impact字段、速度属性合成及共享冷却完整入口待映射。本轮仅分析和记录，未修改服务端实现。

## 样本与验证方式

- 模块：ELF64 `ZoneServer`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 参考ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 当前Impact `game.bin` SHA-256：
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 当前资源索引SHA-256：
  `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- V15端点：`http://127.0.0.1:13338/mcp`，执行`task ida:check -- --port 13338`后查询，
  通过同端点读取模块和完整输入哈希。未改类型、虚表、样本或IDA数据库。
- 本文均为V15 VA，RVA=VA−`0x400000`；对象偏移不等于当前客户端布局。
- 原始结果：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/`。
  反编译、汇编及常数读取分别归档，结果无MCP截断；失败反编译保留原样。
  survey初始响应被MCP截断，已从同端点提供的`/output/`取得完整`survey-full.json`，
  再次核对模块与SHA-256；分析统计不作为版本标识。归档检查见`root-cooldown-raw-validation.json`。

`CoolDownTime.part.88`反编译将虚调用的float返回值误作无效变量；实际公式以
`cooldown-formula-asm.json`的xmm寄存器数据流为准。三个`PutInDownTime`重载反编译失败，
本轮用完整25/76/75条汇编还原，不把失败的伪代码当作算法。

## 已确认：取值接口与地址

| 入口 | VA | 本轮确认的职责 |
| --- | --- | --- |
| CCharFormula::CastTime | `0x981EF0` | 施法时间加成、速度修正及例外 |
| CCharFormula::CoolDownTime | `0x981FC0` | 零值/flag绕过，否则调用内部计算 |
| CoolDownTime.part.88 | `0x97EC00` | 速度、效果修正、技能组kind10与取整 |
| CCharFormula::RecoverRate | `0x986F90` | 从速度数值及等级需求取得0–50的比例 |
| CSpellMaster::CheckInDownTime | `0xAA5740` | 查询实体技能冷却，比较绝对到期时间 |
| PutInDownTime(life, SpellData, int) | `0xAA5870` | 时间转换、记录技能/组、写入实体冷却 |
| PutInDownTime(life, u16, short, int) | `0xAA59C0` | 以显式ID/组写同样的到期时间 |
| PutInDownTime(life, otherMaster) | `0xAA5810` | 复制ID、组与到期时间至另一个实体 |
| ILifeEntity::GetSpellCoolDownTime | `0xA354A0` | 查找按技能ID索引的CTime，不存在时保留输出 |
| ILifeEntity::SetSpellCoolDownTime | `0xA39800` | map[spell_id]覆盖写入两个时间分量 |
| ILifeEntity::RemoveSpellCoolDownTime | `0xA35600` | 移除该技能ID的时间记录 |
| ILifeEntity::GetSpellGroupData | `0xA36C80` | kind对应map查询group，未找到返回0 |

V15角色虚表符号`0x112FC60`、生物虚表符号`0x11212A0`的运行时地址点为符号+`0x10`。
vptr槽`+0x280`分别指向`CCharacter::GetRecoverRate@0x9C4BE0`、
`CBiology::GetRecoverRate@0x94AEE0`；二者走`RecoverRate`，部分角色状态会改用关联实体或返回0。
角色槽`+0x240`为`GetRecover@0xA1FE30`，`+0x218`为`GetLevel@0x9C3FE0`。
所以这里的RecoverRate是施法/技能冷却使用的速度比例，不能凭英语名字当作HP恢复倍率。
实际游戏面板字段映射仍须当前样本证据。

## 已确认：施法时间

定义下列V15参考量，不赋予未知字段一个当前版本业务名：

- `B`：输入signed short casting_time。
- `A`：实体`+0x170`指针所指对象的float `+0x90`。
- `R`：实体虚方法`GetRecoverRate()`。
- `F`：SpellData byte `+0x1B`的bit3；在已有u64操作flags `+0x18`内对应bit27。
- `T`：SpellData dword `+0x20`。

```text
CastTime(life, B, spell):
    if spell exists and T == 8:
        return B
    adjusted = B + lroundf(float(B) * A / 100)
    if spell exists and F is clear:
        adjusted = lroundf(float(adjusted) * (100 - R) / 100)
    return max(0, adjusted)
```

加成和速度阶段各自取整；不能合并成一次乘法后取整。`T==8`直接返回输入，
甚至绕过最后的非负夹取；空spell只计算A、不调用R。F置位保留A阶段而绕过R阶段。
原始汇编分别见`0x981F12–0x981F19`、`0x981F29–0x981F44`、`0x981F67–0x981F91`。
本函数返回输入时间的计量单位；施法事件的所有特殊时长消费者尚未在本批统一核对，
不要仅因技能冷却使用100ms便给所有施法字段写入同一个单位。

## 已确认：技能冷却公式

- `B`：输入signed int down_time。
- `E`：同一实体`+0x170`指针目标的float `+0xAC`。
- `G`：`GetSpellGroupData(10, signed short spell_group)`；group读SpellData `+0x136`。
- `R`：上面的`GetRecoverRate()`。

```text
CoolDownTime(life, B, spell):
    if B == 0 or (spell exists and F is set):
        return B
    groupValue = G if spell exists else 0
    effectRate = clamp(E / 10, -50, 9999)
    normalRate = clamp(R + effectRate, 0, 50)
    combinedRate = normalRate - groupValue
    result = lroundf(float(B) * (100 - combinedRate) / 100)
    return max(0, result)
```

`0x97EC1F–0x97EC30`取技能组值并翻转符号；`0x97EC3E`虚调用结果在xmm0；
`0x97EC50–0x97EC8F`先合并速度/效果并夹取，然后加入负的groupValue；
`0x97ECA2–0x97ECBA`乘算、`lroundf`、夹到0。
常数10、9999、−50、50、100通过同端点读取float字节，见`cooldown-float-constants.json`。

50%上限只作用于`normalRate`，不包含之后的技能组修正；不能把公式简化为
“全部技能冷却最低原值的一半”。例如B=100、R=40、E=0时，G=10得到70，G=−10得到50。
这些是代码公式示例，不是当前Impact技能数值或该技能组flag的正式命名。
计算采用float，`lroundf`按半值远离0取整；C#候选实现须避免默认银行家舍入。

`RecoverRate@0x986F90`末尾为`clamp(float(GetRecover()) / demand, 0, 50)`。
等级需求主路径查对应等级资料`+0x15A`；部分等级采用`(level²+30)/该值`，
其他分支采用`min(280, max(0,(level²+30)/20))`，缺资料调用`DemandParam(level,0)`。
它还有源神有效等级、公式参数阈值和实体状态例外；本批只确认调用和读取，
未完成当前等级资料映射、GetRecover属性合成及DemandParam内部还原。

## 已确认：100ms计量与服务器到期状态

`PutInDownTime@0xAA5870`把rest_time拆为`rest_time/10`秒和
`(rest_time%10)*100000`微秒，加到ICurrentTime::Timer的两个signed int64分量。
其中`0xAA58E5`乘`0x186A0`，`0xAA590A`按`0xF4240`归一化；
负余数分支将秒减1、微秒加1000000。因此该入口的一个整数单位为100ms。
显式ID重载`0xAA59C0`执行相同换算。该结论有运算证据，并非从参数名猜测。

```text
PutCooldown(life, spellId, spellGroup, restTicks100ms):
    if clock is not continuously updated: UpdateClock()
    expiry = NormalizeSecondsAndMicroseconds(now + restTicks100ms * 100ms)
    master.coolingSpellId = spellId          // V15 +0x28
    master.spellGroup = spellGroup          // V15 +0x42
    master.expiry = expiry                  // V15 +0x30 / +0x38
    life.cooldowns[spellId] = expiry

CheckCooldown(life, spell):
    if master.coolingSpellId == 0xFFFF: return -1
    update clock if needed
    if life.cooldowns has spell.id: master.expiry = life.cooldowns[spell.id]
    if now < master.expiry: return 1
    master.coolingSpellId = 0xFFFF
    remove life.cooldowns[spell.id]
    return 0
```

比较按秒、相等再按微秒，使用严格小于；等于到期时间即结束冷却。
map没有技能时读取函数不修改传入时间，检查继续用master已有expiry。
`−1`为该master未设置coolingSpellId的返回值，不能把它和“仍在冷却”混为一个bool。
kind10参数map用于修正比例；本批确认的expiry map按技能ID查询。
虽然master存spellGroup，仍不能据此断言同group的所有技能已经自动共享冷却。

已有成功施法链在`CSpellFactory::CastToLife@0x5F04E4–0x5F04EF`调用PutInDownTime，
内部触发flag有绕过分支。角色普通路径`CCharacter::PutInDownTime@0x9DBCF0`
读取SpellData `+0x50`原值，经vptr`+0x2E8`的GetCoolDownTime后，
`0x9DBDD4`调用上述写入；大于599的特定路径在`0x9DBE81`调用SavePlayerCoolDown。
保存键含`(group << 16) + spellId`。副武、特殊类型16、另一个flag及伙伴复制分支尚未完整展开，
故不把普通路径当作所有技能、离线冷却或共享冷却的完整实现。

## 当前Impact映射与本地缺口

先只读查询规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`的来源和字段字典，
见`current-spell-dictionary-correct-source.json`。实际表名为`C_Spell.ini`，source_id107，
V.16、87列、18135行，表SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
最初按`C_Spell`查询为空，已保留该结果并用库内source_id补查，不把空结果当作资料缺失。

当前已确认字段含kind29、flags31、职业mask34、主/副武等级70/71、登记上限73；
施法/冷却值、技能组及A/E对应的当前字段不在这份已确认字典中。
flags31映射当前u64定义`+368`，不能套用V15的`+0x18`或仅因都叫flags就迁移bit27语义。
62005/62006只用于核对现有跳跃登记；未把它们当作普通技能冷却的实现证据。

本地`PlayerSkillDefinition`和`ClientSkillCatalog`目前是学习登记接口，
`ZoneSession`短技能路径主要实现跳跃，未接普通战斗请求和通用技能冷却状态。
现有`ItemUseStore`的物品共享冷却事务可继续保留，它不能直接替代服务器技能冷却。
后续可以独立实现`CastTimingCalculator`、`SpellCooldownState`等C#业务组件，
在当前字段映射完成后将本批公式作为集中管理的V15候选策略；对外消息继续用Impact协议。

下一入口：当前客户端施法/冷却字段消费者；V15`DemandParam`与GetRecover合成，
`CCharacter::CheckInDownTime`的group/master选择，PutInDownTime剩余分支，
SavePlayerCoolDown读取与重登恢复，以及施法中断和消耗提交。
本批未声称这些消费者已经还原或新增普通战斗实机功能。

## 证据索引

- 公式：`cast-time.json`、`cast-formula-asm.json`、`cooldown-time-wrapper.json`、
  `cooldown-time-formula.json`、`cooldown-formula-asm.json`、`cooldown-float-constants.json`。
- 接口：`cooldown-rate-vtables.json`、`cooldown-types-and-slots.json`、
  `character-recover-rate.json`、`biology-recover-rate.json`、`recover-rate-formula.json`。
  数字类型ordinal读取未得到结构成员，本报告未据此给未知偏移赋名。
- 状态：`master-*-cooldown-asm.json`、`check-spell-cooldown-time-asm.json`、
  `get-spell-cooldown-time.json`、`set-spell-cooldown-time.json`、`remove-spell-cooldown-time.json`、
  `spell-group-data.json`、`character-put-cooldown-head.json`。
- 既有主链：[战斗职责](v15-combat-server-authority.md)。本地缺口：
  [战斗审计](v15-implementation-audit-combat.md)。

## B02后续补读

共享master选择、独立施法间隔门控、副武倍率、长冷却命令、备份与恢复入口，
以及普通中断的部分冷却分支已在[B02状态与持久化报告](v15-cast-state-persistence-reconstruction.md)补读。
恢复入口消费剩余100ms tick；DBAgent离线调整仍未读，不能据此确定整个离线冷却规则。
本页保留B01证据范围，当前字段映射与本地接入仍单独登记。
