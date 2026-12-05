# V15 Enchant 通用运行时还原（B01）

日期：2026-10-08。范围是普通实体效果的添加、来源匹配、叠层/互斥、刷新、计时与移除。
**主路径已恢复到分支和算法，仍未恢复全部宏处理器；当前 Impact 资料字段不能直接套 V15 偏移。**
本轮只读 MCP 与本地源码/规范资料库，没有修改源码、业务/资料数据库或 IDB，也没有运行旧包程序。

## 样本与证据范围

- 旧参考 ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，
  SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
  发布者的 V15.001.01.16 标签未从包内独立证明。
- 模块：`ZoneServer`，ELF64，基址 `0x400000`，
  SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  本页全部 VA/RVA、字段偏移和标志值绑定这个旧模块。
- 本轮先执行 `uv run --frozen task ida:check -- --port 13338`，握手成功，
  核对根任务 `work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/survey.json`。
  实际查询全部通过项目 `ida:read -- <job> --port 13338`；未使用默认绑定工具。
- 本轮原始目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/enchant/`。
  下文短文件名均指此目录；上轮证据另明确注明目录。
- `raw-validation-and-source-hashes.json` 检查 54 份归档输出：无 `isError`、stderr 或
  `_meta.ida_mcp.output_truncated`；反编译失败 5 份保留原样。
  MCP 汇编小页完整覆盖 CheckSameEnchant 271 条、Reset 245 条、Add 547 条指令，无页间缺口。
  本轮没有因反编译失败改 IDB 类型或用直接读库绕过 MCP。

当前资料仍以 `work/runtime/sqlite/impact_client_18_0_1_58.db` 为唯一来源，按 client_id/client_key 查询。
game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
先查 source_tables、source_layouts 与 field_dictionary，归档为 `current-definition-metadata.json`：

| 当前来源 | 格式/条数 | 原文 SHA-256 |
| --- | --- | --- |
| C_Enchant.ini | V.3，63 列，68,061 条 | a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |
| C_ItemMallEnchant.ini | V.3，63 列，4,025 条 | 6fa01074acda2ecbfdf741b365c498b87b36eebd3d10fe4de4e437ce3b59c280 |
| T_Enchant_cn.ini | V.3，6 列，67,286 条 | 757a3c1debe9446e3e436b97df070b439e170594c20ef8ccd685db8300fda6f3 |

两张定义表字典目前均为首列 source_key、其余 62 列 unverified。
这表示全局语义尚未在字典里确认；已有 HP 家族的局部消费者证据见当前 Catalog/协议，不能把它扩展成所有效果字段已确认。
本轮只输出研究证据，未新增 CSV/JSON 运行时资料源。

## 主要地址与实际调用链

| 函数 | VA / RVA | 已确认作用、原始证据 |
| --- | --- | --- |
| ILifeEntity::AddEnchant | 0xA37F60 / 0x637F60 | 上轮 `implementation-audit/items/enchant-equip-use-windows.json`：A37FB3 调管理器，A37FCB 重启事件 |
| CEnchantMgr::Add(定义) | 0xB52290 / 0x752290 | `add-definition-asm-*.json`：匹配旧实例、互斥、构造与保存 |
| CheckSameEnchant | 0xB51D20 / 0x751D20 | `check-same-asm-*.json`：等级/增减层/时长处理，B51EDD 调 Reset |
| Reset | 0xB51930 / 0x751930 | `reset-asm-*.json`：拆索引/日程、更新来源参数、重执行与再排期 |
| CEnchant 实例构造 | 0xB49DF0 / 0x749DF0 | `enchant-constructor.json`、`constructor-add-schedule-windows.json` |
| CEnchantMgr::Add(实例) | 0xB4D290 / 0x74D290 | `manager-add-instance.json`：增层、Once/Start、入容器/时间桶 |
| CalculerNextTime | 0xB46B60 / 0x746B60 | `calculate-next-time.json`：具体剩余时长/周期算法 |
| RestarupEvent（原符号拼写） | 0xB4A6E0 / 0x74A6E0 | `manager-restart-event.json`：撤旧事件，按最早时间建 CEventEnchant |
| CEventEnchant::Init / Execute | 0xD063E0 / 0x9063E0；0xD062E0 / 0x9062E0 | `event-init.json`、`event-execute.json`：实体定位与到期桶处理 |
| OnExecuteCommands | 0xB51160 / 0x751160 | `manager-on-execute.json`：取出最早桶、执行/移除/再入桶 |
| RemoveByEnchant | 0xB4E240 / 0x74E240 | `remove-find-asm.json`：按效果键及对象身份移除，条件化通知 |
| Remove / Remove.part | 0xB4E1B0 / 0x74E1B0；0xB4E0E0 / 0x74E0E0 | `remove.json`、`remove-part.json`：一次性保护、清索引/回滚/End |
| Over / RollBackStartCommands | 0xB481E0 / 0x7481E0；0xB48100 / 0x748100 | `over.json`、`rollback-start.json`：停活与撤销起始效果 |

调用闭环已确认：AddEnchant → Add(定义) → 新建或 CheckSameEnchant/Reset → AddToContainers/
AddNextTime → RestarupEvent → CEventEnchant::Execute → ILifeEntity::OnExecuteCommands →
CEnchantMgr::OnExecuteCommands → 执行或 Over/RemoveByEnchant → Remove。
两个实体包装函数 `0xA35300/0xA35310` 实际读取 owner+0x438 管理器，不是仅凭名称连线。

## 实例和参数：可命名的最小状态

构造器 `0xB49DF0` 及其 `0xB5282E` 调用点明确：caster、victim、SEffectData、Duration、
factor（构造器类型名 HurtType）、CEnchantSets、level、target_id。
失败反编译里的临时变量/局部类型不作为参数语义，已用构造器汇编补证。

| V15 偏移 | 状态/证据边界 |
| --- | --- |
| instance+0x10 | 定义指针；定义首 DWORD 是 effect ID，GetEffectKey 0xB470D0 确认 |
| +0x18 / +0x20 | caster ID / victim 指针；来源从 caster+0x38 拷贝 |
| +0x28 | CTime 秒/微秒，调度后是下一次执行/到期时间 |
| +0x38 | Duration 剩余预算，100 ms 为一单位；-2 特殊永久哨兵 |
| +0x3C | counter/活跃门槛，构造为 1；<=0 不再活跃，不等同“剩余 tick 次数” |
| +0x40 | factor/HurtType 位集；0x300 参与 IsRealDuration，完整含义未恢复 |
| +0x44 | 运行态 flags；移除保护0x10、起始回滚保护0x800等，非定义 flags |
| +0x48 | 有符号 short 层数，构造为0，Add/Reset 按增减量修改 |
| +0x4C | CEnchantSets；保存/通知时使用，所有位语义未恢复 |
| +0x50 | 特殊计时覆盖，初始0；无周期有限效果的计时分支会读它 |
| +0x54 / +0x56 | level / target_id；后者非0走 Elf 命令族，不应当成普通战斗目标 ID |
| +0x88 | tick 周期 short，初始取 def+0x2D8，-1 表示不执行周期命令 |

def+0x14 是定义 flags；def+0x2DA 是冲突类型/组，def+0x2DC 是优先级，def+0x302 是层数上限。
这些名字来自下面的实际消费者，**未映射为当前 C_Enchant 源列号**。
SEffectToLifeArg 的 +0x10=caster、+0x18=factor、+0x28=Damage、+0x30=level、
+0x38=Reset 是否立即执行周期命令的布尔参数、+0x3C=有符号层数增减量。
通用参数的所有位和调用来源仍未恢复，不应将 +0x38 解释为统一“首次 tick”规则。

## 同效果、来源与冲突：已恢复的算法

以下标志名仅是消费者局部别名，具体数值属于 V15 样本。

1. Add 校验参数、caster、定义指针；特殊类型2还会先 CheckSpecificType。
2. 定义 flags 含 `0x100000`：FindById(effect_id,care_over=true) 收集候选，
   `0xB523BE/0xB523DC` 再比较 candidate.caster_id 与本次 caster ID；同来源才复用。
   无此位时 `0xB52634` 直接从 effect ID 索引找候选；可更新已有实例的来源。
3. 同效果候选活跃且定义 flags 含 `0x200` 时拒绝重复，不进入 Reset。
   无此位时进入 CheckSameEnchant；其返回值是“已处理/无需新建”，而不是“必然成功施加”。
   返回 true 且实例引用为空表示本次无效果，不能当作新建成功。
4. 没有可复用候选后按冲突组查找。
   FindByType `0xB4BD60` 的键是 `(uint16(target_id)<<16)|uint16(def+0x2DA)`，活跃筛选读 counter>0。
   无多来源位的普通路径比较优先级；新效果优先级低则拒绝，优先级相同且新等级低也拒绝，
   否则将旧 effect/caster 对加入待移除列表。
5. 多来源路径遇到不同 effect 且不同 caster 会进入移除列表；相同 caster 的不同 effect 仍比较优先级和等级。
   同 effect 的其他来源计数，代码 `0xB52B3C` 在数量>9时将最低等级候选加入移除列表。
   这是该分支的具体容器限制，不能据此定义所有 buff 最多10层/10个。
6. 待移除项加运行态 flag0x40 后经 RemoveAllEnchantIDs 移除。
   对某些 owner 类型还调用 RemoveSpecificType；特殊类型枚举、免疫/驱散整套规则本轮未展开。
7. ConvertDurTime、构造实例、Add(instance,First=true)、BuffAddTrigger；活跃与保存条件满足后保存。

具体证据：Add 的 `0xB52329/0xB5238F/0xB523BE`、`0xB52665/0xB52690`、
`0xB52555–0xB52567`、`0xB52910–0xB52920`、`0xB52754`、`0xB5282E/0xB52890/0xB529BB`。
`remove-find-asm.json` 还完整确认 FindById 的 effect/caster/活跃筛选和 FindByType 的键，不依赖 Add 名称猜测。

### CheckSameEnchant 与 Reset

```text
check_same(existing, arg, duration, target_id):
    if arg.level < existing.level and arg.level != 0 and not(def.flags & 0x8000):
        return Handled(null)                    // 保留旧效果，本次拒绝
    if def.max_stack <= 1 and arg.level > existing.level:
        remove existing by effect+caster
        return RetryCreate                      // 不是原地提高等级
    delta = arg.stack_delta
    if def.max_stack <= 1:
        delta = delta < 0 ? -1 : min(delta, 1)
    if existing.stack + delta > def.max_stack:
        delta = def.max_stack - existing.stack
    else if existing.stack + delta < 0:
        delta = -existing.stack
    arg.stack_delta = delta
    if not def.CheckConditioniCmds(caster, victim, null):
        return Handled(null)
    pre_caster_id = existing.caster_id
    if arg.factor & 0x400:
        duration += existing.GetRestTime()       // 实际累加分支；特殊哨兵组合未定政策
    if duration == -2 and existing.duration != -2:
        remove old time bucket
    if not(def.flags & (0x400 | 0x2000000)):
        existing.duration = duration            // 日界类不走这个覆盖
        if def.command_flags & 0x8:
            notify effect-time change
    if not Reset(existing, arg, CasterID=0, target_id):
        remove existing
        return Handled(null)
    if delta >= 0: BuffAddTrigger(caster, victim, existing)
    if existing.counter <= 0: return Handled(null)
    save existing when owner/save flags permit
    return Handled(existing)
```

等级与 delta 的依据为 `0xB51D6E–0xB51D99`、`0xB51F80–0xB51FAB`、`0xB52070`、
`0xB52118`；累加/覆盖/特殊日界依据为 `0xB52080`、`0xB520A8`、`0xB51E95–0xB51FD7`。
`0xB51DB5` 的条件检查发生在时长/Reset 之前。

Reset 先 RemoveFromContainers、RemoveNextTime、必要时 RemoveForState，
再 SetCasterID/NotifyCaster，更新 factor、level、target_id。
普通 target_id=0 的正 delta 路径先检查 Start/Periodic/Once，再执行 Once；
arg+0x38 为真才立即 ExecuteCommands，然后加层并 ExecuteStartCommands(delta)、RegOPFlag。
零 delta 只执行 Once；负 delta 用负增量执行 Start 并检查最终层数>0。
成功再清理对应主索引项、AddToContainers、AddNextTime(bCheckDaily=true)。
失败由 CheckSameEnchant 调 RemoveByEnchant，不能假定旧起始属性和图标仍有效。

新建实例路径也限制层数：max_stack<=1时将正 delta 限为1；
上限不足时截断增量，未提供正增量可直接返回false。
普通 First=true 经 Once 和 RegOPFlag，再执行 Start；counter<=0时回滚 Start 并不入容器。
成功 `0xB4D36C` 入容器、`0xB4D377` 调 AddNextTime 的 constprop 克隆。
克隆 `0xB4C1B0` **无条件调用 CalculerNextTime**；反编译中的 bCheckDaily 临时参数不能作为首次跳过计时的依据。
普通 CEnchant::IsPauseEnchant `0xB499C0` 实际恒false；保留了 Pause/Elf 相关入口，不等于普通暂停算法已经恢复。

## 时间桶与普通 tick/到期闭环

### 时间算法（直接由 CalculerNextTime 压缩）

```text
calculate_next(instance, now):                 // duration、period、override 均为 100 ms 单位
    if period == -1:
        if duration != -2:
            next = now + (override > 0 ? override : duration) * 100 ms
        return
    if duration == -2:
        next = now + period * 100 ms          // 永久，但仍周期执行
    else if duration >= period:
        next = now + period * 100 ms
        duration -= period
    else:
        next = now + duration * 100 ms        // 最后一个不足完整周期的尾段
        duration = 0

get_next(instance):
    return null if duration == -2 and definition.period == -1
    otherwise return instance.next

get_remaining(instance, now):
    if duration == -2: return -2
    result = 10 * (next.seconds - now.seconds)
           + trunc((next.microseconds - now.microseconds) / 100000)
    return result + duration if period != -1 else result
```

`calculate-next-time.json` 161行完整；`rest-time.json`、`next-time.json`核实相同单位及哨兵。
GetNextTime 的永久判定读定义周期，而计算/剩余读实例周期；实例周期还可按施法者某属性改写
（Add `0xB52A26–0xB52A74`，最小1），该属性身份本轮未确认。
不能将旧 def+0x2D8 直接当当前资料的周期字段，也不能用 UI 的剩余时间单位证明所有源列单位。

按该公式，普通有限效果 duration=25、period=10 会安排 1.0s、2.0s、2.5s 三次命令，
最后一次执行后才移除。它并非简单 floor(duration/period) 次。
这是静态算法推演，特殊命令提前停活/条件失败可以改变结果。
首次 Add 普通周期路径不立即调用 ExecuteCommands；刷新则由 arg+0x38 决定是否额外立即执行。

### 事件推进与结束

AddNextTime 维护 `map<CTime,set<AutoPtr<CEnchant>>>`，相同截止时间合入一个桶。
RemoveNextTime 从对应桶移除实例，桶空即删除。
GetNextTime `0xB4A6B0` 返回最早桶；RestarupEvent 在非执行中时撤旧事件，构造并 Init 新事件，
交给 owner 虚调用+0x80；执行中的 +0x4AA 保护避免回调重入时重置当前事件。
事件 Init 写 owner ID、节点 TID 和最早时间。

Execute 重新按 owner ID 找实体；按 `next_time <= event.time` 循环调用实体包装器，
直到没有时间或下一桶晚于事件本次时间；随后更新自身截止时间。
OnExecuteCommands 将最早桶的集合 swap 到局部并先删原桶，然后逐实例处理，
避免命令触发增加/移除效果时破坏正在遍历的时间树：

```text
for effect in detached_earliest_bucket:
    if effect.counter <= 0: continue
    if definition.period == -1:
        Over(effect); RemoveByEnchant(effect); continue
    ok = CanExecuteCommands(effect) and ExecuteCommands(effect)  // target_id=0 普通路径
    if not ok and not two_special_owner_state_conditions:
        Over(effect); RemoveByEnchant(effect); continue
    if effect.counter > 0 and effect.duration != 0:
        AddNextTime(effect)                     // 重新以现在时间计算
    else:
        Over(effect); RemoveByEnchant(effect)
```

依据 `0xB51312/0xB51460` 的无周期到期分支、`0xB51240/0xB514F5` 的普通命令，
`0xB51352–0xB5135F` 的再入桶、`0xB513D8–0xB513F9` 的最终移除。
执行失败仍保留的两条特殊条件是 owner节点对象虚调用+0x20 为真或 owner+0x102 signed byte<0；
具体玩法身份未确认，伪代码保留原边界，未改称“死亡免疫”等名称。
特殊 target_id 非0走 Elf 命令族，本轮未还原。

重新排期从当前 now 开始；这里没有当前 C# Advance 的按遗漏间隔一次性补算算法。
CEventEnchant 处理多个已经落在本事件截止前的桶，不代表离线补发所有漏掉的 tick。
日界 flags `0x400/0x2000000` 另有 ConvertDurTime，分别计算午夜或06:00边界，
AddNextTime 的 bCheckDaily 参数会影响是否重新计算；只确认代码分支，未定义离线/时区业务政策。

## 命令执行与撤销：属性不是图标

定义至少有四组命令 vector：Start(+0x20/+0x28)、Periodic(+0x38/+0x40)、
Once(+0x50/+0x58)、End(+0x68/+0x70)。
相应 CanExecute 函数逐条走 CEffectFactory::CanExecute，执行函数逐条走 CEffectFactory::Execute。
后者 `0x45F810` 实际依次调用 command vtable+0x18 检查、+0x20 执行；
RollBack `0x45F870` 调 vtable+0x28。
这里已确认分派和失败返回，未恢复每个 command 类型的数值计算。

ExecuteStartCommands 失败时回滚已执行部分，并用层数增减撤销既有起始效果，最终将层数清零。
RollBackStartCommands 以运行态0x800防止重复撤销，再遍历 Start 的 RollBack 并清层数。
Over 将 counter置0后调用 RollBackStartCommands。
Remove(0xB4E1B0) 以运行态0x10保护只清理一次；真正清理(0xB4E0E0)按顺序：
RemoveFromContainers、RemoveNextTime、RemoveForState、条件化 CleanPlayerEnchant、
回滚 Start、条件化 ExecuteEndCommands、NotifyCaster。
普通 End 要求 CanExecuteEndCommands 且运行态不含0x8。
因此到期不仅删图标，还必须撤销已施加的属性/状态，并处理结束命令。

RemoveByEnchant 根据 effect key 获取候选，再比较**实例指针身份**，不是删除所有相同 ID。
其 `0xB4E2C8/0xB4E2D2` 分支仅在运行态无0x200且定义 command_flags含0x10时 SendEnchantRemove。
SendEnchantRemove `0xA33900` 写 effect、caster、target_id、sets与 byte revision，
`0xA3399A` NotifyClient、`0xA339E3` BroadCastToCanSee（此旧调用半径48.0）。
上轮 AddEnchant 也有自身通知和可见范围广播；不能假定每种隐藏/状态效果都发送相同普通图标。

普通角色的保存分支消费 caster、effect、剩余时间、factor、counter、sets、stack、level、target_id；
IsRealDuration 判断 factor&0x300 非零时，保存参数转换为 now_seconds+remaining/10。
本轮确认 SavePlayerEnchant/CleanPlayerEnchant 的实际调用及参数，不恢复旧数据库 schema、重登 Load 或完整离线时间策略。

## 与当前实现的具体差距、可保留部分

当前实现源码 SHA-256 见 `raw-validation-and-source-hashes.json`，实际入口参见
[上一轮审计](v15-implementation-audit-items.md)。

| 项目 | 当前实际实现 | 对照 V15 已恢复路径的缺口 |
| --- | --- | --- |
| 静态定义 | [ClientItemUseCatalog.cs:116](F:/AI/hxsy/src/server/Impact.Server/Persistence/ClientData/ClientItemUseCatalog.cs:116) 从当前只读 Catalog 查63列 | 只接受固定 HP宏3002的局部家族；尚无通用四组命令、周期、flags、组/优先级/上限映射 |
| 实例身份 | [ItemUseStore.cs:107](F:/AI/hxsy/src/server/Impact.Server/Persistence/ItemUseStore.cs:107) 以 character/effect 唯一键覆盖 | 多 caster、level、stack、sets、触发来源、普通/Elf域无法表示 |
| 重复施加 | 同 effect 替换恢复次数/时间 | 没有等级拒绝/替换、时长累加、delta叠减、互斥优先级、命令重执行 |
| 执行/到期 | [ItemUseStore.cs:142](F:/AI/hxsy/src/server/Impact.Server/Persistence/ItemUseStore.cs:142) HP恢复、按漏掉间隔补算、写回 SQLite | 不执行通用 Start/Once/Periodic/End，不撤销属性/控制状态；离线补算是当前本地政策 |
| 表现 | [ZoneSession.cs:507](F:/AI/hxsy/src/server/Impact.Server/Hosting/ZoneSession.cs:507) 自身 effectId缓存、actorId来源 | 只同步自身，尚无任意实体来源实例与兴趣广播；不能用图标缓存作权威状态 |
| 线格式 | [BuffPackets.cs:16](../../../../src/server/Shared/Impact.Client.Protocol/Codecs/BuffPackets.cs#L16) Impact S17501/S28356、stack1/group0、有限期限 | 当前格式可保留；层数、其他域、永久哨兵、隐藏通知条件和来源映射尚未接通 |

**可以保留**现有 ItemUseStore 的所有权、扣物、共享冷却和 SQLite 原子事务；
保留已确认固定回血处理器、HP飘字及当前 buff codec。
新引擎应提供按实体管理的 effect instance/匹配索引/冲突组/时间桶、带可逆 Start 的命令接口、
Once/Periodic/End执行、属性/控制状态刷新及提交后通知；现有恢复日程可以作为一个明确处理器接入。
无需因为 V15 是多进程/旧数据库架构而推翻当前 SQLite 事务。

V15 的匹配、剩余预算和尾段 tick 算法可作为实现参考；具体 flags、周期、层数/来源字段必须由当前资料/消费者映射。
Current BuffWnd 已确认 sourceKey参与多来源身份、add/remove必须匹配，见[当前 buff 协议](../../snapshots/20261016/protocols/buffs.md)；
这不足以直接证明旧 caster_id 的全部编码语义、sets/group、Elf域和当前服务端状态字段一一对应。

## 明确保留的剩余消费者

- 各效果宏的具体数值、随机范围、属性加算/乘算、控制/免疫/驱散和失败回滚语义。
- Elf/源神/附着目标命令族，specific_type分组清除、状态与触发类容器的完整索引规则。
- OnAttack/Hit/Hurt/Kill/Move/BuffAdd/Cure等触发型消费者；本轮只确认它们存在，未恢复概率/冷却/递归限制。
- 日界/真实时间保存、Load重登、临时/永久效果的全部持久化条件及离线业务政策。
- 当前 Impact C_Enchant四组命令、flags、period、priority、max_stack的精确字段映射及静态定义一致性校准。
- 当前 Impact多个来源/层数/隐藏效果/特殊域的完整消息消费条件和其他玩家广播表现。

本轮文档检查不等于实际游戏运行验收；未启动本地服或客户端，也未新增战斗/buff运行代码。
