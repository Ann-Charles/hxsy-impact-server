# 强化贡献接入主武与战斗资源事务（B23）

日期：2026-10-09。此模块接入独立的
[强化实例与整套属性接口](strengthening-attribute-adaptation-20261009.md)，
未修改其源码、Session/Program/SharedScene、库存 codec 或 RMI 台账。
当前完整支持2085六属性比例与2091命中比例的投影；尚未映射的宏不能当作空效果参与战斗。
公共主武/技能/普攻路径已有适配器接线；后续[B26](../combat/quality-combo-combat-adaptation-b26-20261009.md)
补齐真实六品质与已映射四槽词条消费。自动验证与客户端实机验收分开记录。

## 组合入口与数据边界

新增 `ClientMainWeaponStrengtheningAdapter` 实现 `IPlayerEquipmentContributionAdapter`，
后者扩展原 `IMainWeaponContributionAdapter`，单件接口仍保留完整六属性、命中与效果原件。
整套接口调用独立 catalog 的 `BuildItem/Rebuild` 做来源、格位、实例、阶数、潜力及六档效果资格，
然后生成全部攻防缓存与百分比前的攻击基数。

初始化只需：

```csharp
var weapons = new ClientMainWeaponCatalog(resources,
    new ClientMainWeaponStrengtheningAdapter(resources, items.GetItem));
var weaponResources = new PlayerWeaponResourceStore(databasePath, weapons);
```

adapter 内部有独立的 definition-only 主武 catalog，不回调其自身的重建，避免构造或计算循环。
未配置整套 adapter 的旧 plain 主武路径仍可独立工作，不以空 adapter 豁免强化实例。

当前仍限定正常 class4/level1、本地已记录基线、已映射 type9/part9 主手及三件初始防具。
阶数0..30、潜力、实例持久化倍率、六档累积2085/2091、耐久零移除贡献均沿用独立 catalog。
装备等级仍是真实模板条件，不能为初始等级跨级装备增加豁免。
本文不扩展其他职业、等级、套装、附加加工、成长装备或副武。

静态资料仍只经当前规范库与 `ClientResourceCatalog/ClientItemCatalog`；
模块/hash、原字段/实例布局证据沿用
[主武映射](main-weapon-combat-adaptation-b23-20261009.md) 和独立强化报告。
没有新建并行运行时定义表，没有修改规范库或真实账号。

## 强化与 Fury 共同重算

每次从既有初始 profile 和当前模板 anchor 校准本地核心，再合全部当前装备的单件贡献。
不把持久化的最终属性当作新基础。主武单件强化增量已经由独立 catalog 取整，
永久装备2085百分比与当前 active Fury百分比相加，随后对同一 pre-percent 基数只取整一次。

例如无词条、六品质基准100的10002 +1、倍率1.02的单件攻击为145，主攻击缓存为335。
+30、倍率1.6的单件攻击为227，主攻击百分比前基数为417。
该基数、全部永久百分比和显式 active百分比保存在 `PlayerSkillAttackComposition`；
`ComposeSkillAttacker(capability)` 直接消费它，额外参数只表示额外增量，不能再传入已捕获的 Fury总值。

HP/防御/闪躲同样消费完整2085比例；2091进入当前 `DerivedField52` 与实际攻击输入。
重算不会回血；只有最终 MaxHP 下降才钳当前 HP，未变时保留既有初始 HP观测差异。
旧有 local float32百分比顺序及半值远离0策略保留，不称已复刻当前官方成长/装备预算公式。

## 未消费效果与双向战斗资格

`receipt.EquipmentProjection` 与 `capability.EquipmentContributions/UnappliedEffects`
保留未消费宏的 instance、effect ID、macro ID和六参数。
初始三件防具未强化时只有2085 HP比例，没有未消费宏；防具+5就出现2044，
更高档还出现2123等。实际+30组合短检同时保留2044/2123，未将它们删掉。

存在未消费宏时：

- `TryRebuildEquipment` 仍能生成完整已支持属性投影与明确 pending 列表，供显示和后续接入。
- `TryCreate`、`TryCreateUnarmed` 的战斗资格失败，reason列出 instance/effect/macro。
- `ComposeSkillAttacker`、技能/普通攻击资源提交也拒绝旁路使用该能力。
- `MainWeaponCombatCapability.CanResolveOutgoingCombat/CanResolveIncomingCombat` 都要求 pending为空。

调用方需将相同 incoming资格同步到共享场景，不能只拒玩家攻击而让怪物以空效果结算伤害。
未映射宏的消费完成前，本页不称这些档位完整可战斗。

`TryCreateUnarmed` 已提供完整无主武资格：真实 Profile、攻防缓存、Attacker、action1020、
当前P85射程、pre-percent组合与完整装备元数据。
这支持已资格的强化防具与 Fury，不再要求旧 exact初始防具实例状态。
当前测试用+4三件防具与空主武得到防御61、Fury5%攻击199；
同组合提高到+5出现2044时真实资格失败。

## 原子事务与提交前验证

`PlayerWeaponResourceStore.RecalculateInTransaction(connection,transaction,accountId,characterId,activePercentages)`
提供可参加外层事务的接口：实例与金币先写，再完整重建所有HP/攻防/比例字段，最后由调用者提交。
JSON路径更新保留金币、进度与未知未来字段；不会用重算前的整份 profile 再覆盖保存。
无参独立 `Recalculate` 仍用于登录/恢复。

截至本次源码核对，kind7强化生产路径尚未使用这个同事务接口：
`ZoneSession.HandleStrengtheningAsync → StrengtheningStore.Strengthen`先提交消耗/实例/审计，
通知库存、金币及结果后再`RefreshWeaponAttributesAsync → PlayerWeaponResourceStore.Recalculate`独立提交属性。
后者失败不能撤销前一事务消耗。此跨模块原子接线缺口已交主负责人协调，不能把接口回滚短检当作强化生产路径已原子化。

`CommitSkill(accountId,characterId,expected,activePercentages,requiredWeaponMask)` 是 cast前验证事务：
所有权、当前攻防/MaxHP缓存、完整group0装备记录、实际 master武器mask与重算组合均验证成功后才commit。
它不扣耐久、不写属性。第5参建议传当前 definition.WeaponMask；省略时只验证已资格武器自身mask。
CurrentHP取fresh值，不将expected旧值回写。

`CommitUnarmed(accountId,characterId,expected,activePercentages)` 同样先完整验证再commit，
没有耐久扣除，返回 `receipt.UnarmedCapability` 的真实攻击输入。
绑定位、潜力、倍率、六品质、品质码或四槽组合只变元数据也会使旧gear receipt失效；不能以攻击缓存恰好相同放过。

普通攻击 `ValidateOrdinary(accountId,characterId,expected,activePercentages)` 使用只读 deferred事务，
与 `CommitOrdinary` 共用完全相同的 source/实例/完整gear/攻防缓存重建验证，不写SQL、不抽耐久随机。
耐久零的真实武器仍可资格到action1020，不套用要求正耐久的技能武器条件。
该入口用于 Fury触发前的验证；仅当 Fury之后双方仍alive，实际Character.Attack阶段再调用 `CommitOrdinary`。
V15普通 `57C9F0/57C9F9/57CA00` 检查双方alive，`57CA8D` 才进入Character.Attack及内部 `9C64EA` wear；
原件沿用 `player-axe-skill-chain-b20-20261009/v15-fury-finish-routing.json`。

普通攻击 `CommitOrdinary` 已追加同一完整 gear/防御/MaxHP资格验证。
耐久更新和完整属性缓存仍在同一 SQLite事务，最后一点归零时移除所有武器贡献，
保留当前强化防具与显式 Fury效果。

## V15：技能首个 hit 的耐久

V15 `ISpell::HitMagicSkill@0xA9A0F5` first-hit分支经 `0xA9A33E/0xA9A3AD`
调用 `DecreaseWeaponDurability(range=false,skill=true,parry=false)`，
有目标类型/技能flags前置条件，不能把cast成功直接当作已经命中。

本阶段重新执行13338 MCP检查并在查询内断言真实 `ZoneServer`、基址0x400000、SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
完整 `0x981AF0..0x981B20` 的11条实际汇编确认：skill参数寄存器在0x981AF9被随机器指针覆写，
没有skill布尔分支；0x981B0C只读 `AllFormulaParas+0x50`（P20），
`cvttss2si → cmp dx,ax → setnle` 比较 signed-short值与random100。
因此本样本技能和普攻确实使用同一概率参数，不是未经调查借用普攻值。
当前P20缺失仍是已有的明确 V15候选3，不能称已恢复当前版本参数。

新增首cut专用：

```text
CommitSkillHit(accountId, characterId, expectedWeapon, random,
               activePercentages, requiredWeaponMask)
```

所有资格在随机/写入之前验证，返回包含耐久、全套缓存与 HP变化的原子 receipt。
caller须根据原生前置条件每个cast最多调用一次，安排在首hit，不能在cast时提前扣。
此Store不替调用方决定已解析技能伤害是否重算。
V15原件：`player-weapon-chain-b23-20261009/v15-skill-durability-check-asm.json`；
调用者原件：`player-axe-skill-chain-b20-20261009/v15-fury-skill-durability-call.json`。

强化武器归零还可能降低 MaxHP：共享场景必须同步 receipt的新HP/MaxHP并记录健康事件，
再接受新的攻防缓存，不能把新profile与旧actor MaxHP比较后在 SQLite提交之后才拒绝。
该共用 planner/transport消费由主负责人处理，本适配器不编辑SharedScene。

## 验证与交付

`MainWeaponStrengtheningIntegrationTests.Run()` 检查真实规范库、+1/潜力、完整+30属性与未消费宏、
已支持档位的 Fury共用组合、无主武强化防具资格、重复重建幂等、隔离业务库持久化与外层回滚。
另验证cast及普攻前置纯验证不扣耐久、broken普通资格、前置验证后仅实际attack抽一次wear随机，
错误账号/武器mask/旧装备元数据在提交前拒绝、
首hit最后一点耐久原子移除贡献、旧首hit receipt失效、空手完整验证及未来JSON字段/金币/HP保留。
只使用 `work/tmp/tests/` 新建合成账号，未打开真实业务账号。

独立短检日志：`work/logs/20261009/main-weapon-strength-b23-check.log`。
新增测试注册交主负责人，未越过分工修改统一 runner。
初版 server-only build0警告/0错误；最终合入后的共用链检查由主负责人统一执行。
未进行客户端实机验收，未更新RMI完成计数。
