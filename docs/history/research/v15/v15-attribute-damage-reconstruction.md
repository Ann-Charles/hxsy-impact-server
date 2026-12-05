# V15 技能属性修正与随机伤害下限

日期：2026-10-08。本报告补齐 [战斗计算研究](v15-combat-calculation-code.md)
中普通技能基础伤害之后的属性辅助函数。结论为 **V15参考算法**；当前Impact字段、
效果累计属性及对外协议仍须使用当前版本证据映射。本轮只读研究，没有修改服务端、数据库或IDB。

## 样本与证据边界

- 包：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`；SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 实际输入：`ZoneServer`；SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；image base `0x400000`。
- 只通过 `http://127.0.0.1:13338/mcp`，执行
  `uv run --frozen task ida:check -- --port 13338` 成功后使用项目 `ida:read`。
  同端点 `input-identity-calls.json` 对模块、base及完整输入SHA作实际断言。
- 原始新证据目录：
  `work/exports/v15-server_ff7e039fe330/reconstruction/batch-06/attribute-damage/`。
  本文下文短文件名均指该目录，`.cpp.txt` / `.parsed.json` 仅为原始MCP JSON的离线可读导出。
- 复用前轮 `combat-code/damage/magic-skill-damage.json`、`biology-skill-damage.json`
  的完整反编译；新增调用清单核对实际 `call` 指令，避免将反编译注释地址误记成调用入口。

| 函数 | VA / RVA | 读取与边界 |
| --- | --- | --- |
| `CalculateMagicAttributeSkillDamage` | `0x985E60` / `0x585E60` | `magic-attribute-skill-damage.json`，221行完整反编译 |
| `CalculateMagicAttributeDefenceReduce` | `0x986890` / `0x586890` | `magic-attribute-defence-reduce.json`，76行完整反编译 |
| `CalculatePVPDamageReduce` 包装层 | `0x986CE0` / `0x586CE0` | `pvp-damage-reduce.json`，7行；非实际完整修正式 |
| `CalculatePVPDamageReduce` 实际克隆 | `0x97EA40` / `0x57EA40` | `pvp-damage-reduce-clone.json`，59行完整反编译 |
| `IsSpellAttributeMatchEquip` | `0x985D70` / `0x585D70` | `spell-attribute-match-equip.json`，47行完整反编译 |
| `GetShortRand(short)` 实际技能克隆 | `0x97E9F0` / `0x57E9F0` | `short-rand-symbols-assembly.json`，20条完整汇编 |
| `GetShortRand(short)` 通用入口 | `0x5D3030` / `0x1D3030` | 同上，22条完整汇编；另有Bound=0分支 |

`#3338` 等为MCP返回中未渲染的原生类型编号，不据此重建或修改IDB类型。
原生对象偏移、实体类型值及元素1–6均只用于该样本的证据定位。

## 已确认：普通技能实际顺序

通用技能 `CalculateMagicSkillDamage@0x9878D0` 的实际调用顺序为：

```text
基础伤害、技能组修正
  → 0x987B9E: CalculateMagicAttributeSkillDamage(attacker, defender, spell, D, attribute)
  → 0x987BAE: CalculateMagicAttributeDefenceReduce(defender, spell, D1, attribute)
  → D2 != 0 时 0x987EF8: CalculatePVPDamageReduce 的 .part.85 克隆 @0x97EA40
  → 角色的匹配武器效果倍率与 lroundf
  → 最终结果 <= 4 时 0x987D77: GetShortRand 的克隆 @0x97E9F0，随后 +1
```

生物重载 `0x987130` 同样使用属性辅助函数（调用点 `0x9873B4`、`0x9873C4`），
非零结果在 `0x987588` 调用同一PVP克隆，下限调用点为 `0x9873DD`。
因此 `0x986CE0` 包装层不能代表实际伤害修正；其反编译中看似同名递归的调用须按实际克隆入口区分。

下限仅是这条**已进入伤害计算的技能路径**的最终保底。前段命中失败已将伤害置零，
不能把此规则用于所有未命中、免疫、治疗或所有HP提交。

## 已确认：属性增伤由多个独立阶段构成

来源：`magic-attribute-skill-damage.json`。以下 `A`、`T` 分别为攻击方及目标，
`E(X)=qword[X+0x170]` 是本样本累计效果属性对象；名称只作抽象，不将它当作Impact结构。
`s16(E+offset)` 表示读取有符号16位属性。`P[n]` 为 `AllFormulaParas[n]` 的float32值。

输入为整数伤害 `D`、技能定义指针和有符号短整数属性覆盖 `a`。
当覆盖为 `-1`，有技能时改读原生技能 `+0xA0`；无技能时直接返回原整数D。
其余路径先将D转为float32，最后统一调用 `lroundf`；不能把无修正分支普遍优化成整数原样返回。

伪代码记录运算顺序，`f32` 表示每个原生单精度阶段，不是代数化简后的等价值：

```text
if a == -1:
    if spell == null: return D
    a = spell.Attribute

x = f32(D)
validSpellElement = uint16(a - 1) <= 5

if validSpellElement:
    if attacker matches the spell element via the native equipment/type gate:
        n = 99 + a                      // switch实际值100..105
        x = f32(f32(f32(x * P[n]) / 100f) + x)
    selfRate = s16(E(A) + 0x1AC + 2*(a - 1))
    x = f32(f32(f32(f32(selfRate) * x) / 100f) + x)

t = native target-element extraction
attackVsTargetRate = valid(t) ? s16(E(A) + 0x20E + 2*(t - 1)) : 0
if f32(attackVsTargetRate) > cachedLimitFromP440:
    attackVsTargetRate = int16(trunc(cachedLimitFromP440))
targetSpellRate = validSpellElement ? s16(E(T) + 0x21A + 2*(a - 1)) : 0
percentExtra = (attackVsTargetRate | targetSpellRate) != 0
    ? f32(f32(f32(attackVsTargetRate + targetSpellRate) * x) / 100f) : 0f
attackVsTargetFixed = valid(t) ? s16(E(A) + 0x1B8 + 4*(t - 1)) : 0
targetSpellFixed = validSpellElement ? s16(E(T) + 0x1D0 + 4*(a - 1)) : 0
return lroundf(f32(f32(f32(percentExtra + x) + f32(attackVsTargetFixed))
                  + f32(targetSpellFixed)))
```

关键位置：自身元素率 `0x986084–0x9860B6`；目标元素对应率 `0x9862FE`；
目标对技能元素率 `0x986120`；最后比例 `0x985F35–0x985F4F`；两个固定加值
`0x9861A0`、`0x9861B5`；返回调用 `lroundf` 指令 `0x985FAA`。
固定值字段虽然以4字节步长索引，读取本身是word；不能擅自按int32整槽读取。

### 匹配、目标属性与上限的边界

攻击方类型7通过 `IsSpellAttributeMatchEquip@0x985D70`，分别传入 `(equipmentLocation=5, true, a)`
和 `(equipmentLocation=6, true, a)`；类型1291通过其原生定义的元素与a比较。未匹配时跳过参数加成，
仍应用自身元素效果率。这里不能仅凭location数值称为当前Impact的主/副武装备槽。

helper实际先依据角色 `+0xC98` 选择原生容器0、4、5，再调用
`GetItemFromEquipment(container, equipmentLocation)`；其他值或空装备返回false。
`is_weapon=true` 且技能非空、技能 `+0x28` 武器掩码非零时，还要求装备模板虚槽 `+0x18`
的类型值减7落在0–17，并且对应bit在技能掩码中；否则返回false。
技能为空或掩码0时只跳过这个武器类型检查，最终仍比较实例word `+0xC0` 与属性a。
`is_weapon=false` 不做武器掩码检查。上述装备查询的两个参数不能交换。

`attribute-switch-literals-call-windows.json` 实际读取只读表 `0x1126C18` 的6个s16值，
依次为100、101、102、103、104、105；不是按文字日志猜测的加成索引。

目标类型11从 `target+0x688` 对象的 `+0x310` 指针，再读该定义 `+0xC0` 元素；
缺指针则按没有可用目标元素处理。类型1291沿 `target+0x8C0 → +0x48 → +0x1B4`。
目标类型7按原生 `+0xC98` 值0、4、5选择 `GetItemFromEquipment(container, 2)`；
未支持的值或空装备同样按没有目标元素处理。没有证据将这些值通用映射成Impact职业或形态枚举。

攻击方对目标元素的率有独立上限：函数首次使用时从 `P[440]` 转整数，再存为float32的
函数局部静态 `resist_damage_limit`。仅在该率大于上限时替换，没有这里独立的下限钳制。
上限不覆盖 `targetSpellRate`、自身元素率或固定加值；也不是所有元素伤害的统一百分比上限。
原生静态初始化有 `__cxa_guard_acquire/release`，不是每次伤害重新读取P440。
汇编 `0x986166–0x98616E` 确認首次缓存使用 `cvttss2si → cvtsi2ss`，即先向零截断。
触发上限替换后，后续 `0x985F3B` 仍只对 `r14w` 作符号扩展；伪代码保留了该s16重解释，
不将任意极端上限当作不受位宽限制的C#整数。普通合理参数范围外的溢出不是本批保证。

## 已确认：同元素防御是先取整扣除，再返回剩余值

来源：`magic-attribute-defence-reduce.json`。属性 `-1` 及无技能的早退同样保持原伤害；
否则先判定目标原生属性匹配：

- 类型11须具备定义对象，调用 `CBiology::GetAttrType@0x93F1C0` 与属性比较。
- 类型1291须具备两级定义指针并匹配 `+0x1B4` 属性。
- 类型7通过 `IsSpellAttributeMatchEquip(target, spell, 2, false, attribute)`。
- 其余类型、无定义或不匹配时直接返回D。

匹配且属性1–6时，参数索引依次为106–111：

```text
removed = lroundf(f32(f32(f32(D) * P[105 + attribute]) / 100f))
return D - removed
```

这是对扣除量调用 `lroundf`，不是对最终 `D*(1-P/100)` 取整。
例如D=5、参数50时，扣除量2.5取整3，剩余2；合并后对2.5取整会得到3。
函数没有另行钳制剩余D到0；最终低伤害处理发生在外层技能函数，不能在此凭空新增截断。
实际调用点 `0x9869DC / 0x986A03 / 0x986A2A / 0x986A51 / 0x986A78 / 0x986A9F`
分别对应属性6到1的 `lroundf`，不是函数入口。

## 已确认：普通怪路径不应用PVP保留比例

实际算法为 `.part.85@0x97EA40`，并非包装层中的同名递归。
包装层在 `attacker==null || victim==null || damage==0` 时返回D，否则tail-jump到该克隆；
两条技能入口已经检查D2非零后直接调用克隆。其实体类型判断如下，保留掩码表达式，
不将其中的所有实体称为当前玩家或宠物：

| 攻击方类型 | 目标类型 | 本样本参数key |
| --- | --- | --- |
| 7 | 7 | 151 |
| 7 | `(type & 0x40B) == 0x40B` | 152 |
| `(type & 0x40B) == 0x40B` | 7 | 153 |
| `(type & 0x40B) == 0x40B` | `(type & 0x40B) == 0x40B` | 154 |
| 任一端不属于上述集合 | 任意 | 直接返回D |

普通生物类型11不满足掩码。因此角色7打普通生物11、普通生物11打角色7，
以及攻击方为普通生物11的其他目标组合，都由此helper原值早退。
这个结论来自实际类型比较，不是从函数名推定所有非PVP地图都无修正。

对表中匹配组合，P表示选定的参数：

```text
if P < 0f: return D                    // 负值为原值早退，不是归零
if P > 100f: P = 100f
else if P < 0f: P = 0f                 // 正常有限数路径被前一早退覆盖
return lroundf(f32(f32(D) * f32(P / 100f)))
```

`P` 是**保留的比例**，不是从100中减去的减伤率。
参数0会生成0，随后外层成功技能计算可能进入1–5的保底；负值则不修改D。
函数没有额外检查地图PVP标记，普通路径之外的身份、效果及地图规则不得由此擅自补名。
PVP克隆本轮是完整反编译，未补独立汇编；NaN及极端越界转换未作为普通算法保证。

## 已确认：随机下限的上界为5

真实消费者为 `.part.3_0@0x97E9F0`，完整20条汇编读取了当前随机状态，必要时调用
`__setstate`，随后调用 `__random`。Bound通过 `movsx rsi,bp` 保留有符号16位语义；
`idiv Bound` 后返回余数EDX，未在内部对Bound加1。

```text
GetShortRand(generator, positiveBound) = random() % positiveBound
skill minimum = GetShortRand(currentGenerator, 5) + 1 = 1..5
```

通用入口 `0x5D3030` 另有 `Bound==0 → 0`，实际技能调用的克隆不含该分支，
由调用者固定传5保证非零。这里不宣称模运算完全均匀，也不将PRNG状态复用方式当作C#生产随机方案。
普通技能可注入服务端随机源并使用等价的整数范围规则；没有必要模拟旧全局状态指针。

## 精度、普通路径与特殊分支

**已确认：**属性增伤路径以float32累积，只在末尾 `lroundf`；防御扣量独立 `lroundf`
后作整数减法。`lroundf` 的半值远离零语义应保留，不能用C#默认银行家舍入代替。
在有效整型范围内还须区分浮点到整数截断与这类取整调用，不能在所有阶段套一个统一Round。

无元素属性、双方累计效果全0、没有目标元素匹配且P440非负（不把0率替换为负上限）时，
增伤阶段仍为 `lroundf(float32(D))`；
在 `|D| <= 2^24` 的普通范围内保持D，而D=16,777,217会先变成16,777,216。
因此“无效果”不是任意int32输入逐位不变的证明。
跨越int32可表示范围、NaN/无穷和极端参数的转换行为未作为本批普通算法保证。

属性0不会应用自身元素率及同元素防御参数，但仍可能受**目标元素**对应的攻击率/固定值影响；
还须双方相关累计字段为0、上限不引入修正时，才可称该属性阶段无效果。
属性不匹配也不会跳过函数所有后续效果。

**已闭合的普通边界：**上述属性两阶段、原生装备/元素匹配、普通生物PVP早退和
成功技能1–5保底均有实际消费者证据。基础伤害、防御/等级、命中/暴击及效果来源
仍分别遵循相邻报告，不把本分项称为完整战斗系统。
遗留项为这些累计率/固定值各自对应的效果宏消费者、角色/特殊实体形态来源、
装备定义的属性生成/覆盖规则、PVP地图上层政策以及极端参数转换；本批没有进一步展开。

本批参数索引已可称为**V15原Parameter key**：根代理归档的
`rates-parameters/load-formula-asm-128.json` 中 `0x8B04F8–0x8B0526` 从key0遍历到1199，
以同一key调用虚槽 `+0x338`，将返回float存入 `vector[key]`，没有减1。
复用同样本B03 `reconstruction/batch-03/attributes/game-data-attribute-slots.json`
将该槽对应到 `QueryParameter@0xC24BF0`（不是本批的Life actor level槽表）；
本批 `rates-parameters/query-parameter.json` 确认返回定义 `+4` 的float，缺key返回0。
`parameter-deserialize.json/parameter-deserialize-asm.json` 中 `0xCC0AF0` 将原列1解析到
定义keyDWORD、列2解析到float `+4`、列3解析到字符串 `+8`。
因此本报告P100–111、151–154、440是旧端原key；这仍不证明当前Impact消费者使用同一key与算法。

## 当前Impact资料与适配缺口

开始MCP前从规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 以 `mode=ro`
读取 `source_tables`、`source_layouts`、`field_dictionary`、`dataset`，
结果见 `current-db-source-probe.json`，精简摘要见 `current-db-source-summary.json`。
规范库绑定 `game.bin` SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` 与资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 当前来源 | 版本 / 行数 / 列数 | 来源SHA-256 |
| --- | --- | --- |
| `C_Spell.ini` | V.16 / 18135 / 87 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |
| `C_SpellFormula.ini` | V.4 / 180 / 22 | `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc` |
| `C_Enchant.ini` | V.3 / 68061 / 63 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| `C_Parameter.ini` | V.1 / 976 / 3 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| `C_Biology.ini` | V.11 / 27006 / 71 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |

本轮字典中C_Spell已标注kind、flags、武器掩码及学习等级等字段，但未登记本文原生
`Attribute`、元素累计率/固定值到当前效果模型的对应；C_Parameter及C_SpellFormula
仍保留原列和原client_key，不能把自增id或本文P数组偏移当作当前资料ID。
资料存在与消费者字段已经映射是两件事。

可复用结构为：`ElementDamageStage`（属性及匹配上下文、独立单精度运算）、
`SameElementDefenceStage`（匹配后按参数先取整扣量）、`MinimumSkillDamagePolicy`
（外层成功伤害路径的1–5随机保底）。装备匹配和目标属性提取应由当前领域模型提供，
累计buff属性先形成权威快照再输入计算器。旧指针与偏移不进入当前C#业务模型。
本报告未把这些阶段接入当前成功施法、未改变现有SQLite事务，也未完成当前Impact元素/效果/参数映射。

## 原始结果完整性

两批共12项MCP结果均无 `isError`、无 `_meta.ida_mcp.output_truncated`；五条反编译
`line_count==total_lines`、`truncated=false`、`cursor.done=true`。
属性增伤汇编3页为128+128+64=320条，与总数320一致，地址无重复，最后页 `cursor.done=true`。
GetShortRand检索的10个入口中每个读取条数等于指令总数，实际技能clone为20/20。
离线校验及结果SHA见 `response-integrity.json`。
`entry-job.json/log`、`followup-job.json/log` 保存任务及执行记录；该短py_eval的
`flt_/dbl_` 命名筛选未命中字面量（返回空 `literals`），不拿这部分作为独立常量字节证明。
100f来自完整反编译及对应单精度除法的数据流，不宣称本批另行归档了该字面量的原始字节。
