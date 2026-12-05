# V15手里剑能量恢复与虚无队列使用还原（B04）

日期：2026-10-08。本批闭合手里剑恢复事件的周期、增加、停止和通知，以及虚无队列的请求资格与消费阶段。
结论分为V15代码已确认、Impact适配候选和待验证；本批没有修改源码、业务库、资料库或IDA数据库。

## 样本与验证

- 参考包SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：ELF64 x64 `ZoneServer`；完整SHA-256：
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；imagebase `0x400000`。
- 本批先执行`uv run --frozen task ida:check -- --port 13338`，握手成功；
  `preflight-job.json`经同一显式MCP端点取得`server-health.json`与`input-identity.json`，核对模块、完整哈希和基址。
- 原始输出目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-04/profession-resource/`。
  本文地址均为该样本VA，RVA=VA−`0x400000`，不适用于Impact PE。
- 根节点后来报告13338握手超时；本代理停止新增IDA查询，以已完成并归档的结果收束。
  最后一批`completion-job.json`已完成，停止时没有在途请求；没有改用其他端点、UI或直接读取IDB。
  根节点重新预检成功后其他分项按短批顺序继续；本分项没有新增查询，也没有将临时超时当作样本变化。

当前Impact客户端SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
先以SQLite只读模式查询当前规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`的来源、布局、字段字典，
结果保存为`current-source-metadata.json`，没有新建运行资料副本。

| 当前来源 | 版本 / 列数 | 原始来源SHA-256 |
| --- | --- | --- |
| `C_Spell.ini` | V.16 / 87 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |
| `C_SpellFormula.ini` | V.4 / 22 | `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc` |
| `C_Enchant.ini` | V.3 / 63 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| `T_Spell_cn.ini` | V.16 / 6 | `47fe82202e0b5d35cef9e08c9591860ca2531e34de52b3c570f100fa580daaef` |

以上来源版本以本批元数据为准。当前已确认的普通技能字段为kind、flags、职业mask、主/副武学习等级等；
尚未把本批旧端selector、职业状态bit、公式槽、队列或能量消息映射到当前字段。
当前资料存在相似信息，不能自动证明相同内存布局或运行契约。

## 实际消费者索引

| 入口 | VA / RVA | 实际作用与证据 |
| --- | --- | --- |
| `CEventShurikenEnergyChargeTime`构造器 | `0xD0DDE0 / 0x90DDE0` | signed short周期转100ms时间增量；完整反编译及汇编 |
| 同类`Execute` | `0xD0DC50 / 0x90DC50` | 角色ID重查、+1、达到5停止、按原deadline续期；完整反编译及汇编 |
| `CCharacter::AddShurikenEnergy` | `0x9D2CA0 / 0x5D2CA0` | ushort能量0..4时增加1并通知 |
| `CCharacter::SetShurikenEnergyChargeEvent` | `0x9D2D00 / 0x5D2D00` | 移除kind24后尝试重新创建；完整反编译及汇编 |
| `CEC_ShurikenEnergyCharge::CanExecute` | `0xB2A6E0 / 0x72A6E0` | 参数类型、施法者、状态bit与负数充足检查 |
| 同类`Execute / Init / RollBack` | `0xB2A770 / 0x72A770`、`0xB2A930 / 0x72A930`、`0xB2AA00 / 0x72AA00` | 修改/停启恢复/通知、解析delta、空回滚 |
| `CCharacter::GetVoidSpell` | `0x9D18B0 / 0x5D18B0` | 空队列返回0，非空返回最后一项 |
| `CSpellFactory::CheckCanCast` | `0x5EE350 / 0x1EE350` | selector3资格分支比对请求与队尾，并设置使用标志 |
| `CUpdateEvent`构造器 | `0xBBF760 / 0x7BF760` | 调用实时事件构造器并设置active=1 |
| `CRealTimeEvent`构造器 | `0xD1F1A0 / 0x91F1A0` | 将当前Timer秒/微秒复制到deadline |
| `ICurrentTime::Update` | `0xD1AD00 / 0x91AD00` | 向Timer调用`gettimeofday`；反编译失败，完整汇编补证 |

`character-event-vslots.json`读取`CCharacter`主虚表，确认本批调用槽：
`+0x80 → AddUpdateEvent@9D6430`、`+0x88 → RemoveUpdateEvent@9D9380`、
`+0x98 → GetUpdateEvent@9C4FF0`。这些消费者的内部容器/释放实现本批未展开，
以下“移除”指实际调用`RemoveUpdateEvent(24)`，不额外推定其持久化或调度队列释放细节。

## 已确认：恢复周期是100ms tick，续期保留原时间轴

构造器将角色`+0x38`的int ID保存为事件`+0x24`，并将输入signed short符号扩展为事件`+0x28`的int周期。
初始deadline来自基类构造器的当前Timer。`ICurrentTime::Update`在`D1AD28`向Timer指针调用`gettimeofday`，
配合后续以`1000000`归一化微秒，确认Timer的秒/微秒量纲，不依赖函数名字猜测。

事件中的时间增量等价于：

```text
AddChargeTicks(deadline, signedTicks):
    secPart = signedTicks / 10              // C++整数除法，向0截断
    tickRemainder = signedTicks % 10
    mixedUsec = deadline.usec + tickRemainder * 100000
    nextSec = deadline.sec + secPart + mixedUsec / 1000000
    nextUsec = mixedUsec % 1000000
    if nextUsec < 0:
        nextUsec += 1000000
        nextSec -= 1
    return (nextSec, nextUsec)
```

初次构造在`D0DE18–D0DEA7`完成；续期在`D0DCB1–D0DD31`完成。
例如正常参数10代表1秒，15代表1.5秒。本批没有读取旧公式的实际配置值，不能称实际恢复固定为这些示例周期。
构造器没有拒绝0或负周期；不会因本地偏好把它们在描述中自动改为正数。

关键区别：`Execute`续期使用事件已有`+0x10/+0x18`，**没有重新获取now后加周期**。
这保留原deadline时间轴；当调度延迟时如何补执行、是否每轮只执行一次、0/负周期如何处理，
必须继续查事件调度器，本批不能承诺精确频率或按丢失周期自动恢复多点。

## 已确认：一次恢复与停止状态机

角色能量位于`+0x22D8`，为ushort。`AddShurikenEnergy`读取原值后做无符号`<=4`检查，
符合时写入`old+1`并发当前能量通知；`old>=5`不修改，也不通知。
这并不是对任意损坏值强制归一为5的函数。

`Execute`完整普通路径：

```text
if event.active(+0x22) == 0:
    return
character = ZoneServer.GetCharacterAll(event.characterId)
if character is absent:
    event.active = 0
    return

character.AddShurikenEnergy()           // 正常状态增加1并通知
if character.energyU16 > 4:
    event.active = 0
    character.RemoveUpdateEvent(24)
else:
    event.active = 1
    event.deadline = AddChargeTicks(event.deadline, event.savedPeriodI32)
```

由此，正常能量4在这一轮变5，通知后立即停止；0在连续4轮后仍继续，变5的那轮停止。
已满5时，Add没有通知，但事件仍停用并调用移除kind24。
找不到角色时只写active=0，不会因为名字猜测而声称同样调用了角色移除函数。

该事件按全局角色ID重查，不保存角色指针，也不在本入口重查地图、职业mask、存活或武器状态。
这些外围生命周期条件可能由调用者、角色查询或事件管理器处理，本批没有宣称不存在。
参数周期在创建时保存；本入口续期不重新读公式或角色`+0x1D21`状态。

通知创建点和载荷写回可直接对照：
`AddShurikenEnergy@9D2CF1`、效果命令`B2A857`均将当前能量写入命令`+8`的word，
使用相同`off_FEA638 / off_FEA6B8`虚表并调用`NotifyClient(...,true)`。
这是V15的16位能量载荷证据；没有将旧消息编号当成当前Impact RMI编号。

## 已确认：恢复事件的三个创建入口

1. 已在[B03资源与打断](v15-cast-resource-interruption-reconstruction.md)恢复的`UseShurikenEnergy@9D2DF0`：
   kind24不存在且调用前能量无符号`<=5`时先创建，再扣能量、通知。
2. `SetShurikenEnergyChargeEvent@9D2D00`：先调用`RemoveUpdateEvent(24)`，
   再查`GetUpdateEvent(24)`，若仍存在就返回，否则创建新事件；本函数不检查当前能量是否已经满5。
3. `CEC_ShurikenEnergyCharge::Execute@B2A770`：修改后能量0..4且kind24不存在时创建；达到5时尝试移除现有事件。

三个入口共同的正常周期生成方式为：
从`AllFormulaParas+0xC84`读取float，以`cvttss2si`向0截断为int；
角色`+0x1D21` bit5非零时乘3；实际调用构造器前以signed低16位传参。
本批恢复了单位和取整、宽度，**没有给这个bit或公式槽命名为当前Impact字段**。

`resource-helper-callers.json`确认`SetShurikenEnergyChargeEvent`还被
`ChangeWeaponBuff@9D95F0`的`9D99D1`和`OnMigrationDone@A19690`的`A19C87`调用。
这些是实际调用关系；外围进入条件未展开，不能仅据符号名概括成每次换武器、每次迁移都必然重置周期。

## 已确认：效果命令的增加、扣除与拒绝

`CEC_ShurikenEnergyCharge::Init`解析一个int delta，只接受`-5..-1`或`1..5`；0、低于-5或高于5都初始化失败。
`CanExecute`要求非空、type0效果参数，caster来自args`+0x10`且type7；
角色`+0x1D1D` bit5或`+0x1D21` bit5至少一个置位。
delta<0时按int计算`(unsigned energy)+delta`，小于0即拒绝。
这是扣除前的充足检查，不能因另一职业资源用了clamp而改称这里会允许过量扣除后归零。

`Execute`也有args/type与caster/type7检查，但非法args支路在`B2A7D8`清零指针后跳回
`B2A79F`解引用`+0x10`，不能把它概括成对所有非法输入安全返回false；本批普通链按有效效果参数还原。
它**没有重新执行CanExecute的状态bit和负数充足检查**。
实际写回是word相加：`B2A7E7 add ax,[command+0x10]`，结果低16位保存到能量。
之后按unsigned word比较：

```text
nextU16 = low16(oldU16 + delta)
if nextU16 > 4:
    energy = 5
    if GetUpdateEvent(24) exists:
        RemoveUpdateEvent(24)
else:
    energy = nextU16
    if GetUpdateEvent(24) absent:
        create charge event using saved-formula contract
notify current energy
return true
```

正常0..5状态、且调用者先通过CanExecute时，这是足额扣除或增加后上限5的提交；
直接绕过资格执行负数会出现word回绕后被设5，不能把Execute本体写成通用双边clamp。
具体效果工厂是否每次调用该CanExecute，需结合通用效果链，本批不扩大承诺。
`RollBack@B2AA00`为空，因此这个命令自身不会在效果移除时把能量反加；整个技能是否另有补偿另查。

## 已确认：虚无技能按队尾资格检查，在成功普通OnCast消费

不重复读取已归档的GetVoid、三项队列和Pop实现，见[B03](v15-cast-resource-interruption-reconstruction.md)。
本批新增`GetVoidSpell@9D18B0`完整反编译：begin/end相等返回0，否则返回vector<int>最后一项，
与Pop删除最后一项对应。它不扫描任意选定槽，也不随机选择。

`CheckCanCast`先以请求ushort ID查技能定义。定义`+0x20==3`时，
`5EE3D7–5EE3DB`跳到`5EE7C0`，实际资格路径为：

```text
if spellData.selectorI32 == 3:
    if caster.IsA() != 7:
        return false
    requestedU16 = request.spellId
    queuedI32 = caster.GetVoidSpell()
    if zeroExtend(requestedU16) != queuedI32:
        return false
    caster.byte(+0x3A01) = 1
continue original CheckCanCast validation
```

比较在`5EE7DC`用32位寄存器完成，请求零扩展为32位，队尾完整int没有先截断为ushort。
selector3不是B03产生虚无值的selector2；两者职责不同，均不能直接视作当前职业或技能kind。
空队列返回0，但能否出现ID0且selector3定义属于静态定义约束，本批不能脱离定义查找简单称“空队列总被某独立判空拒绝”。

接受队尾匹配时只设置标志`5EE7E1`，**不在此Pop**，然后跳`5EE3E1`继续执行原有检查。
例如普通flag分支在`5EE4AF–5EE4B7`还可因角色状态`+0x103` bit6进入false返回；
这种后续失败在已读函数内没有同时清该使用标志。

B03已确认的正常成功`OnCast`先通过CastTest，再GetVoid；
随后`AA5072`检查角色`+0x3A01`，非零则`AA5083 PopVoidSpell`、`AA5088`清零。
因此可确认的是资格阶段标记与成功普通施法阶段消费，不能改成收到网络请求立即删队列。
特殊flag快速路径可能进入其他阶段，不能把此消费位置泛化为所有OnCast路径。

本批通过MCP `find_imm(0x3A01)`取得的直接常数位移访问中，代码点为：
`5EE7E1`置1、角色初始化`A0DE88`清0、`AA5072`读与`AA5088`清0。
非代码段命中不作为业务访问；该搜索不覆盖间接计算偏移或批量清零，不能证明所有可能写入者均已枚举。
已读正常OnCast在Pop前不重新比对原请求ID，失败后标志如何防止关联到下一次施法、队列状态是否跨重登恢复，
仍需进一步查请求调用契约和初始化/保存消费者。本批不把这个范围缺口解释为已确认漏洞或完整事务语义。

## 当前Impact接入状态与建议

本地源码的`PlayerSkillDefinition`和`ClientSkillCatalog`仍主要承载已确认职业面板/学习定义及初始登记：
前者没有本批职业能量或队列字段，后者保持只读当前资源接口。
`ZoneSession`目前的短技能行为包含本地跳跃，不等于已接入上述职业资源状态机。
本批没有新增实现、当前RMI注解或实机验证。

适配候选职责为：

- 定义只读接口继续按当前`client_id/client_key`取技能与效果，新增资源规则须先确认当前字段。
- 角色业务状态单独表示能量、恢复事件的周期/deadline，以及虚无队列；不要把旧对象偏移作为C#模型字段名。
- 明确预检查、资格标记、成功提交和通知阶段；虚无使用最好记录本次施法关联的候选项，
  避免用不关联请求的全局布尔值自行推导事务保证。此处为本地设计建议，不是声称V15已有该关联对象。
- 恢复调度保留“原deadline加周期”的候选规则，并明确处理服务暂停、迟到、迁移、断线和无效周期；
  上限5、100ms单位、三项队列目前仅为V15已确认/Impact候选，集中适配后再实机核对。
- `CanExecute`和`Execute`契约保持区分，未知当前技能/效果应拒绝，不按具体ID散落分支。

继续待验证的消费者：`RemoveUpdateEvent/GetUpdateEvent/AddUpdateEvent`内部释放与调度机制，
换武器和迁移入口的实际条件、角色能量初值/保存、虚无队列保存/恢复、失败施法的使用标志收束，
以及当前Impact资源通知/技能类别/职业状态字段。本批未扩展全部职业资源。

## 原始证据索引

以下文件均在本批`profession-resource/`目录，job逐项限定只读MCP查询；对应read.log保留批次输出。

- `current-source-metadata.json`：当前规范库来源、布局和178个字段字典条目，SQLite只读查询。
- `preflight-job.json`：健康状态、输入模块、完整哈希和imagebase。
- `discovery-job.json`：资源符号、事件构造器、Timer失败反编译、`+0x3A01`直接访问索引。
- `core-job.json`：事件Execute、增加/重设恢复、队尾读取、基类构造、Timer完整汇编和使用标志附近代码。
- `state-job.json`：事件/构造/重设完整汇编，实际调用者、虚无资格入口及效果命令四入口。
- `completion-job.json`：实时事件构造、效果命令Execute/CanExecute完整汇编、角色事件虚槽、标志设置后的检查路径。
- B03复用：`batch-03/skill-consumption/character-use-shuriken-energy.json`及`-asm.json`，
  `on-cast-resource-window-205.json`，`character-pop-void-spell.json`，`character-add-void-spell.json`及尾页。

本批各完整汇编返回`cursor.done=true`且无`_meta.ida_mcp.output_truncated`；没有据仅计数完成推定正文完整。
唯一新反编译失败为`timer-update.json`，已保留错误并由同一MCP `timer-update-asm.json`的完整43条汇编补证。
搜索输出均明确区分真实代码点和数据段命中。没有直接读取ELF、IDB或运行参考包程序。
