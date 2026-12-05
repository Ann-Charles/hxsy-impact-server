# V15：共享技能冷却、施法门控与保存恢复

日期：2026-10-08，分批还原B02。状态：下述ZoneServer普通路径已确认；
DBAgent内部持久化及离线时间处理、Impact字段映射和本地接入仍待做。
本轮只读分析与文档记录，未修改服务端、业务库、资料库或IDA数据库。

B03续读了所选职业资源增加、OnCastDown能量提交、首次OnFly材料扣除以及部分打断清理，
见[施法资源与打断](v15-cast-resource-interruption-reconstruction.md)。
其中OnCast实际call索引核正独立门控调用为`0xAA4DA2`；反编译注址是邻近表达式窗口，
本报告状态/持久化结论不随该调用注址纠正而改变。

## 样本与证据

- V15模块：ELF64 `ZoneServer`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- V15 ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- Impact `game.bin` SHA-256：
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA-256
  `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 执行`uv run --frozen task ida:check -- --port 13338`通过后，显式经
  `http://127.0.0.1:13338/mcp`读取；`input-identity-recovery.json`再次核对模块和完整哈希。
- 下述地址均为该V15样本VA；RVA=VA−`0x400000`。偏移、负数分类和持久化键不是Impact协议。
- 原始结果目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-02/cast-state/`。
  公式及master基础状态接续[B01计时报告](v15-cast-cooldown-reconstruction.md)。

`SavePlayerCoolDown`、恢复/备份、显式ID写冷却和`OnBreak`的反编译失败均保留，
改读同MCP汇编。恢复/备份只读取相关分页，未声称恢复全部buff分支。
首次调用清单Python查询因局部变量作用域失败，保留原结果，显式循环重试成功。
`raw-evidence-validation.json`核对本报告的原始结果没有工具错误或MCP截断。

## 已确认：master与技能组是不同关系

`CCharacter::CheckInDownTime@0x9C5BD0`读取请求技能定义`+0xD8`所指master定义的首个u16 ID，
先找角色`+0xF00..+0xF08`向量，未找到再查`+0xEE8..+0xEF0`。
匹配master后，从其`+8..+16`技能定义向量取**第一个非空定义**作为检查参数，
不一定是请求技能。两个角色向量的完整业务分类本批不命名。

```text
CheckCharacterCooldown(requestedSpell):
    master = findMaster(requestedSpell.masterDefinition.id)
    if master missing: return -1
    probeSpell = first non-null definition in master.spells
    if probeSpell missing: return -1
    result = master.CheckInDownTime(character, probeSpell)
    if result == 1: return 1
    if result == 0 and requestedSpell.rawDownTime > 599:
        DeletePersistedCooldown(playerId, -3, Pack(requestedSpell.group, requestedSpell.id))
    if character.IsDisableSpell(requestedSpell): return 1
    return -1
```

汇编中的实际调用分别为`0x9C5CA3`，删除`0x9C5CD8`，禁用检查`0x9C5CE6`。
反编译表达式注址`0x9C5CA0/0x9C5CED`是准备参数/比较结果的窗口位置，不能当作真实call地址。
该角色包装器把“冷却中”和“技能被禁用”合并成1；不能把返回1统一显示为剩余冷却。
`CSpellMaster::CheckInDownTime`会查询probeSpell ID的实体时间记录；缺记录则保留master已有到期时间。
因此共享检查由**master关联、master状态和实体技能时间表共同决定**，
不是用`spell_group`直接查一个全局倒计时。

技能定义`+0x136`的signed short group用于公式kind10修正、保存键及通知；
它与`+0xD8`master ID不是同一字段。不能概括为“相同group的所有技能共享冷却”。
`GetSpellMasterBySpell@0x9CA240`也按定义master ID查两个向量，
且调用`CSpellMasterBase::GetSpell`确认该master真正包含指定技能。

## 已确认：角色施法间隔门控

`CCharacter::UpdateCastDownTime(float,bool)@0xAA5160`是另一层门控，
截止时间位于角色`+0xF78/+0xF80`，没有按技能ID查询。
反编译器生成的多余参数不可靠，以ELF签名`Efb`和完整104条汇编为准。

```text
UpdateCastGate(floatTicks100ms, check):
    now = CurrentTime()
    if check and now <= character.castGateExpiry: return false
    candidate = Normalize(now + lroundf(floatTicks100ms) * 100ms)
    if candidate > character.castGateExpiry:
        character.castGateExpiry = candidate
    return true
```

两个时间分量分别比较；`check=false`绕过准入检查，但不会缩短已有截止时间。
输入float先`lroundf`到整数tick，再换算秒/微秒，不能先乘100ms后保留小数tick。
原生实现计算两次相同`lroundf`分别用于秒与余数；C#候选可保存一次结果。
零输入快分支比较常数`0xF363AC`，MCP字节读取确认其值为0.0，见`cast-gate-zero-constant.json`。
这里严格要求`now>expiry`，恰好相等仍拒绝；master技能冷却在`now==expiry`时已经结束。

既有`ISpell::OnCast@0xAA47D0`的真实call`0xAA4DA2`调用本函数；
反编译表达式注址`0xAA4DA9`属于相邻窗口，B03调用库存再次核对了实际指令。
技能操作flags和检查bool有例外分支。它证明门控参与施法，
本批不把所有施法自动套入同一固定GCD时长。

## 已确认：冷却写入的副武与长时间保存

`CCharacter::PutInDownTime(SpellData*)@0x9DBCF0`的211条汇编由
B01首110条与B02尾101条完整覆盖：

1. 按技能定义的master关联查找状态。
2. 读取定义`+0x50`原始冷却；`IsSecondWeaponSpell`成立时先float乘**3.0**再转整数。
3. 经实体虚方法`GetCoolDownTime`计算修正，调用`0xAA5870`写master和实体时间表。
4. 特定类型16会查询关联角色及其master；存在时复制冷却到关联实体并通知。
5. 最终计算的冷却`>599`时向持久化层提交，存在关联角色时也提交其记录。

3.0来自`0xF363BC`实际float字节，不能作为当前Impact副武规则直接写死。
定义byte`+0x1E`的bit1另有计数/变量map分支，读取key0阈值和key2替代时长；
本批确认其控制流，但没有给未映射字段命名为当前充能规则或宣称恢复全部特殊技能。

保存入口`0x9DBE81/0x9DBED4`传入：playerId、effect分类**−3**、计算后的100ms tick、
`(signedGroup<<16)+u16SpellId`和字符串`"not"`。
`CSpellDBO::SavePlayerCoolDown@0x8B45C0`在`0x8B4637`构造命令，
`0x8B466C`交给`CDBAgent::Command`：

```text
InsertCoolDown effect_id = %d rest_time = %d id = %d sets = %s
```

删除入口`CSpellDBO::DeletePlayerCoolDown@0x8B4590`构造
`DeleteCoolDown effect_id= %d id= %d`后同样交给DBAgent。
这是**跨服务业务命令**，不是SQL；字符串`"not"`的DBAgent解释未读。
写入阈值比较最终时长，而上面的过期删除比较请求定义原始时长，二者不能合并成同一条件。

## 已确认：清理备份与重登消费契约

`CSpellMaster::GetDownTime@0xAA5B30`先用storedSpellId从实体时间表刷新master到期时间，
`now<expiry`时返回键和剩余tick，否则将键放进可选删除列表。
剩余tick按秒/微秒差归一化，等价于正剩余时长向下取整到100ms。
例如尚余50ms会返回0，但本次比较仍判为未到期；不能以tick==0反推已到期。

`CCharacter::BackupAllEnchants@0xA1CE60`在`0xA1D530..0xA1D54F`
只遍历本次已见的`+0xEE8..+0xEF0`master向量调用GetDownTime；
不能把它写成遍历角色所有技能组。到期键在`0xA1D57A`提交分类−3删除命令。
剩余项在`0xA1D620..0xA1D688`构造`SEnchantSave`并存进角色保存向量：

| V15记录位置 | 本路径的内容 |
| --- | --- |
| +0 / +4 | playerId / −3 |
| +8 / +0xC | 剩余100ms tick / 打包的group与spellId |
| +0x18 | 字符串`"0"`，字节读取确认；与即时长冷却提交的`"not"`不同 |
| +0x10、+0x20、+0x22、+0x24、+0x26、+0x28 | 原生默认值；不移植为当前SQLite列含义 |

该循环对GetDownTime返回项没有再次要求`>599`。
父入口`CCharacter::Clear@0xA1DBF0`调用BackupAllEnchants；
保存向量后续跨服务序列化、最终SQL及离线递减策略本批未读。

`CCharacter::RecoverAllEnchants@0xA18AC0`按保存记录`effect_id`分支，
`−2`进入物品冷却，`−3`在`0xA19050`进入技能冷却：

```text
RecoverSkillCooldown(record):
    spellId = low16(record.factor)
    group = signedHigh16(record.factor)
    spell = serverSpellDefinitions.find(spellId)
    if spell missing: skip
    master = findMaster(spell.masterDefinition.id)
    if master missing or not master.contains(spellId): skip
    master.PutInDownTime(character, spellId, group, record.restTicks100ms)
```

实际包含检查`0xA191AE`，恢复写入`0xA191D1`。
`PutInDownTime(life,u16,short,int)@0xAA59C0`完整75条汇编确认：
**以恢复时的now加上输入剩余tick**，更新master的skillId/group/expiry及实体时间表。
这个Zone入口直接消费剩余时长，−3分支没有按普通buff的时间flags再减离线时间。
DBAgent或载入生产者是否已经调整过rest_time仍未知，
不能据此判定旧端“离线暂停冷却”或“全局绝对截止时间”完整规则。

## 已确认：中断存在冷却与门控分支

`ISpell::OnBreak@0xA99360`完整114条汇编确认普通角色分支，不把所有中断概括成统一清零：

- 先按node和ID重取caster/target，更新效果引用。
- 角色类型7、技能byte`+0x1C`的bit4未置位、且角色byte`+0x103`的bit5成立时，
  `0xA99494`以skillId/group和**rest_time=0**调用角色显式ID冷却写入。
- 同一个技能bit置位的普通子分支会先发送本函数的虚方法通知，
  `0xA994C8`以定义float`+0x4C`和`check=false`调用施法门控，因而仍可能延长间隔。
  定义word`+0x26==0xFFA1`另有特殊事件分支，本批不命名其当前业务。
- 后续虚方法`+0x80`通知与`this+0x60`引用释放在已有控制状态分支执行。

技能/角色flag语义、各中断type结果及资源退款未恢复；
当前字段和中断消息必须另经Impact证据映射，不能复制这些旧偏移和bit。

## 当前实现差距与适配状态

本地`ZoneSession`短技能路径仍为跳跃；选目标只归档，尚无普通施法生命周期、
master共享状态、技能长冷却恢复或上述中断联动。
`ItemUseStore`的物品共享冷却和恢复日程是真实可复用事务，属于不同运行状态层。
当前`ClientSkillCatalog`仍是学习登记接口，不应被误当成完整施法定义。

已先读当前规范库来源/字典，沿用B01的`current-spell-dictionary-correct-source.json`：
`C_Spell.ini` V.16、87列，表SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
现有已确认kind/flags/职业/学习列不等于上述master、时间、group或具体bit已映射；
本批没有修改字段字典，也没有另建旧版运行资料源。

可参考的C#候选层是技能定义关联、角色施法门控、技能冷却状态及持久化服务；
外部字段/ID、当前冷却同步和失败回包继续按Impact实现。
当前SQLite能自行定义明确的截止/剩余时间策略，不需要照抄SEnchantSave结构或跨服务命令。
下一消费者为资源消耗/退款、全部中断资格、恢复记录生产者，以及当前master/时间/group字段映射。

## 原始结果索引

- 共享检查：`character-check-down-time.json`、`check-master-sharing-asm.json`、`get-master-by-spell.json`。
- 门控：`character-update-cast-down-time.json`、`update-cast-gate-asm.json`。
- 写入/保存：`character-put-cooldown-tail.json`、`second-weapon-multiplier.json`、
  `spell-dbo-save-cooldown-asm.json`、`spell-dbo-delete-cooldown.json`、`cooldown-save-command-format.json`。
- 备份/恢复：`master-remaining-time-asm.json`、`backup-skill-cooldowns-asm.json`、
  `backup-cooldown-sets-string.json`、`recover-enchants-head-asm.json`、
  `recover-enchants-skill-cooldown-asm.json`、`master-restore-cooldown-asm.json`。
- 中断：`spell-on-break-asm.json`；调用定位：`cooldown-recovery-xrefs.json`、
  `cooldown-persistence-xrefs.json`、`recover-backup-call-windows-retry.json`。

本地源码92份与审计结束清单复核一致：`batch-02/current-source-audit-recheck.json`。
研究结果不计作本地功能已接入；统一检查与整批文档状态见[分批进度](../../records/project/server-reconstruction-progress.md)。
