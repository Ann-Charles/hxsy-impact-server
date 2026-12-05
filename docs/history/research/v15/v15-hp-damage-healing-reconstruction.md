# V15 HP损伤与治疗提交

日期：2026-10-08，B05。状态：下列普通HP提交及调用关系已确认；特殊护盾、PVP和濒死保护的完整配置语义待验证。
本报告是参考样本算法记录，不是当前Impact协议或已经接入的战斗功能。

2026-10-11补证：[在线HP与存档命令分离](../../implementation/services/player-health-checkpoint-20261011.md#v15已确认的处理方式)。已核查断线完整保存、复活hp/flags保存及DBAgent网络命令；后端实际落库周期仍未确认。当前生产HP内存接受／合并保存见该记录，不再使用逐次SQLite保存作为战斗HP权威。

## 样本与证据

模块`ZoneServer`，ELF64，image base `0x400000`；输入SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
包SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
原始结果位于`work/exports/v15-server_ff7e039fe330/reconstruction/batch-05/hp-commit/`。
每次窗口通过13338显式MCP预检；`discovery`核对模块和完整哈希。
未修改IDA数据库、业务代码或运行数据库。下表地址为VA，RVA为VA减`0x400000`。

| 消费者 | VA / RVA | 覆盖 |
| --- | --- | --- |
| `CCharacter::GetCure` | `0x9C4590` / `0x5C4590` | 187条汇编，0/128两页 |
| `CBiology::GetCure` | `0x93C0C0` / `0x53C0C0` | 196条汇编，0/128两页 |
| `CCharacter::GetHurt` | `0x9C8E80` / `0x5C8E80` | 413条汇编，0/128/256/384四页 |
| `ILifeEntity::GetHurt` | `0xA3D4A0` / `0x63D4A0` | 467条汇编，0/128/256/384四页 |
| `CCharacter::GetHealRate` | `0x9C4220` / `0x5C4220` | 完整短反编译 |

四个GetCure/GetHurt的反编译失败响应保留在`core-job.json`所列输出；上述汇编为同MCP补读。
各末页`cursor.done=true`，没有服务端`output_truncated`标记；命令行显示截断不等于归档JSON截断。
生物GetHurt的既有普通扣血证据另见[伤害计算](v15-combat-calculation-code.md)，本批未重复读取整个生物特殊分支。

## 治疗：先修正，再按上限改写引用参数

角色与生物都经实际虚表`vptr+0x160`进入各自GetCure。
`hp-actual-virtual-slots.json`核对两份真实虚表；`vptr+0x248`为MaxHP。
基类ILifeEntity的GetCure槽是pure virtual，不能把某个具备符号的基类函数视为所有子类必然使用。

普通非PVP分支的共同契约如下；整数类型保留为该样本的signed int32：

```text
GetCure(offender, ref cure, ..., flags, hateMode):
    # 特殊平衡路径可能先改写cure，普通路径不进入这些修正。
    cure = max(cure, 0)
    maximum = virtual MaxHP()
    oldHP = this.HP
    if oldHP + cure > maximum:
        cure = maximum - oldHP
    this.HP = min(maximum, oldHP + cure)
    if this已处于战斗 and hateMode允许:
        AddHateToEnemysOfLife(..., -cure, ...)
    return true
```

角色负值夹零位于`0x9C472C`，上限与HP字段`+0x140`写回链为`0x9C4629–0x9C465A`；生物为`0x93C150–0x93C18C`。
因此正常`0≤oldHP≤maximum`时，引用参数返回实际恢复量，而不是请求的原始数值。
若旧HP已大于上限，后置的`maximum−oldHP`可为负；初始负值夹零不能保证最终cure永远非负。
signed int32加法的异常溢出不是安全C#算式，应在本地用宽整数和合法状态约束处理。

本函数没有独立检查死亡状态，也没有自身NotifyClient或SQL保存步骤；不能称为完整的复活接口。
图标、表现和HP同步由上游处理，见[效果命令](v15-effect-command-reconstruction.md)与
[伤害提交链](v15-combat-calculation-code.md)。治疗返回true也不是“目标已死亡”的bool语义。

战斗状态`+0x104`的bit2和hateMode 1/2控制后续治疗仇恨。
mode2还有角色伴侣在同节点的查找和仇恨分支，不能简化为所有治疗无条件只给治疗者记仇恨。
flags以及`vptr+0xC0/+0xC8`还控制特殊平衡分支；本报告不为未核实的第二槽编造当前模式名称。
`GetHealRate`按`+0xBEC`的signed word状态与bit1选择角色公式`0x97F760`，
另一支若`+0x1648`关联生物存在则调用生物公式`0x97F970`，否则返回0。
该对象状态不能仅按名字当作当前职业字段。

## 伤害：角色前处理后尾调用基类实际HP消费者

角色GetHurt将负请求置零；正值可取消退出，并经增强、平衡、吸收、方向修正、仇恨和特殊地图流程。
普通吸收回调`ILifeEntity::OnAbsorbDamage`位于`0x9C933D`；其条件含hurt_type bit4和NoReboundFlag。
角色最后在`0x9C917B` **尾调用** `ILifeEntity::GetHurt`，并非只凭相同函数名推测复用。
角色实际`vptr+0x158`是`0x9C8E80`，而基类虚表此槽为pure virtual；上述直接尾调用证明这条共用实现确实被消费。

基类先把负damage置零，处理两层DamageShield容器，随后进入HP算术。
普通无护盾/保护分支可写为：

```text
resolvedDamage = max(ref damage, 0)
newHP = oldHP - resolvedDamage
HP = max(newHP, 0)
if newHP <= 0:
    同时清理若干资源字段
return HP == 0
```

`0xA3D9C2–0xA3D9D9`写回HP并返回死亡bool；`0xA3DAA0`起把HP夹零并清理`+0x148`及效果属性中的若干字段。
`ref damage`经过护盾等修正，但普通过量伤害**没有**夹成旧HP：例如旧HP10、修正伤害100，返回HP0、damage仍可为100。
“修正伤害”和“实际HP减少”是不同量；上游数字表现使用哪个量须按对应消费者验证。
此返回也不自动保证死亡只执行一次，重复死亡的门控在更外层，不应把本函数bool当作幂等键。
KilledBy、通知和可见广播的普通交接已在[伤害提交链](v15-combat-calculation-code.md)确认。

## 护盾与保护：已读边界

`ILifeEntity::GetHurt`的全函数汇编证明它有独立于普通OnAbsorbDamage回调的DamageShield处理。
容器节点含type `+0x24`、capacity `+0x28`、priority `+0x2C`、数值`+0x30`、本轮标记`+0x34`。
type `0x815`有优先筛选和按次数减少capacity的支路；其余类型有按百分比算吸收量、扣容量、
容量耗尽后RemoveEnchantByID再继续扫描的支路，不能将全部护盾合并为单个可加减的HP池。
优先级、数值和容量参与择优；精确tie-break与所有type的配置含义仍待和生产者对应。

属性`+0x40C`为保护剩余次数，`+0x410`参与最大HP百分比计算，另有保护效果/持续字段。
`0xA3D874`分支使用严格`oldHP < remainingDamage`，不能写成所有致命伤害`>=`均触发。
保护可能把HP提高到计算出的值、把damage置零并发ClientEffectReport；
这里的完整配置和当前技能来源没有映射，不作为本地通用回血规则。

## 当前Impact映射与改造用途

当前客户端`game.bin` SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
先从规范只读库`impact_client_18_0_1_58.db`核对C_Biology/C_Enchant/C_Spell/C_SpellFormula/C_Parameter来源、布局与246项字典记录，
结果保存为`current-hp-source-metadata.json`。本批未把旧偏移或宏自动写成当前字段字典。

当前自身HP增量S53742 key0与绿色回血S219已有独立当前证据，见
[战斗职责](../../implementation/combat/combat-client-server-authority.md)与[回血表现](../../implementation/combat/healing-presentation.md)。
NPC目标路由、通用伤害结果flags、动态怪物属性和技能公式仍须当前映射；不得直接复制V15包布局。

用户已选择下一阶段改造共享场景与战斗基础：统一实体HP与位置、串行提交、返回请求量/修正量/实际变化，
死亡转换只产生一次业务事件；各连接只管理视野和发送记录。
这是本地实现契约，可参考本报告的处理顺序，但不宣称逐位复刻V15异常状态或已经闭合所有护盾/奖励。
