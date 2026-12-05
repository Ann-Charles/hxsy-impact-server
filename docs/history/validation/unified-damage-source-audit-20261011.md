# 装备、被动与 Buff 增减伤统一链路检查

后续：用户已授权实现本页三处整合，最新代码与定向验证见[公共入口整合记录](../implementation/combat/unified-damage-modifier-completion-20261011.md)。本页以下内容保留为改造前审计快照。

日期：2026-10-11。范围：当前 Impact 服务端源码及对应模块定向验证；没有修改业务实现、迁移数据库或更新运行服，没有使用 IDA，也没有运行全量检查。

## 结论

**已确认：玩家常规装备、已接入的被动和普通属性 Buff 汇入同一属性工厂，常规普攻、技能及玩家受伤由公共伤害入口消费。尚不能说全部增减伤已经统一。** 目标元素受伤属性、技能组减伤仍有效果 Runtime 专属账本；持续伤害使用专用公式入口，部分常规增减伤尚未接入并会明确拒绝执行。

按来源有不同的采集和生命周期处理是正常分工：装备跟随穿卸，被动跟随节点选择，Buff 跟随叠层和到期。问题在于特定属性家族还没有全部发布到公共快照，而不是三种来源各写了一套常规伤害公式。

## 已统一的来源与消费链

以下文件均位于 `src/server/Impact.Server/`。

| 来源 | 属性生产入口 | 共用部分 |
| --- | --- | --- |
| 装备 | `Persistence/ClientData/ClientStrengtheningAttributeCatalog.cs` 的 `BuildPlan`；每件装备独立来源 | `PlayerAttributeMacroFactory.Project` 解析宏，再随 BuildPlan 发布 |
| 冒险之路被动 | `Persistence/ClientData/ClientAdventureRoadEffectCatalog.cs` 的 `Project`；按职业与节点保留来源 | 同一宏投影，使用同一上限参数；未知语义保留资格诊断 |
| 普通属性 Buff | `Domain/SharedSceneBuffAttributes.cs` 的 `ProjectCombatBuffAttributes` | 同一宏投影；按实际实例叠层，桥接到 `PlayerAttributeFactory.ApplyBatch` |
| Fury | 同文件的 `ProjectFuryBuffAttributes` | 专用来源适配生成攻击倍率及受伤贡献，再进入同一工厂和战斗快照 |

公共核心由 `PlayerAttributeBuildPlan.CompileCore/Compose` 编译，`PlayerBattleAttributeSnapshot` 同时保存核心属性、贡献、条件战斗属性和来源。`PlayerConditionalCombatSnapshot` 在发布与到期时预编译条件选择；战斗消费者不重新从装备、被动、Buff 列表汇总倍率。

`CombatDamageCalculator` 是正式常规计算入口：

- 玩家普攻：`SharedScenePlayerOrdinaryCombat` → `PlayerMeleeDamageRequest`。
- 玩家技能：`SharedScenePlayerTargetSkill` → `PrepareSpell` → 已标记的技能输入 → `Resolve`。已经准备的输入不再重复选择来源倍率。
- 有序技能子效果：`SharedScenePlayerOrderedEffects` 使用事务暂存快照调用同一入口。
- Fury 范围伤害：`SharedScenePlayerFury` → `EffectDamageRequest`，读取玩家公共快照。
- 怪物普攻对玩家：`SharedSceneAutomaticCombat` → 怪物输出计算 → 每段 `ReceivedMeleeDamageRequest`，传入目标公共快照。
- 怪物技能对玩家：`SharedSceneMonsterSkills` → `BiologySkillDamageRequest`，传入目标公共快照。

基础 Buff 与非 Buff 输入在核心中仍保留原生计算阶段需要的分组，主副手攻击也分别处理。这些都在公共编译器中执行，不是另建一套 Buff 最终公式。

Fury 的持久面板重算通过 `ClientMainWeaponStrengtheningAdapter` 构造临时来源，再调用同一 BuildPlan 发布算法。正式战斗读取场景公共快照，没有发现正常调用链在公共结果之外再乘一次 Fury 倍率。`CombatDamageCalculator.ResolveReceived` 仍保留属性快照为空时的旧 Fury 减伤回退，但当前正式普攻调用明确传入快照；这是应清理的兼容入口，不构成目前正常链路重复扣减的证据。

## 尚未完全统一的家族

| 家族 | 现有路径 | 判断与影响 |
| --- | --- | --- |
| 目标元素受伤倍率 | `Hosting/PlayerSkillExecutionAdapter.cs` 从 `execution.ElementState(target)` 读取 `ReceivedSpellRate`，写入技能输入 | 最终技能伤害仍进入公共计算，但目标生物的这部分属性仍来自 Runtime 元素账本。玩家施法方对应元素贡献已进入工厂；不能据此宣布所有目标元素减伤也已统一 |
| 技能组减伤 2217 | `CandidateCombatEffectRuntime` 的 `SpellGroupContributions/CompiledSpellGroups`，经 `ReceivedSpellGroupRate` 进入玩家技能、怪物技能与周期效果请求 | `CandidateSpellGroupDamage` 在公共技能公式内部执行，但贡献账本独立。装备、被动中的同家族外部贡献缺少对应接入时会被诊断拒绝，不可当作已经支持。该倍率有独立的防御后、元素前计算阶段，不能直接合并成全局减伤 |
| 周期生命效果／持续伤害 3001 | `SharedScenePeriodicHealth.PreparePeriodicHealth` 直接调用 `CandidatePeriodicHealthMath.Resolve` | 读取来源最终核心，但没有经过公共伤害请求分发；元素暴击参数仍读取命令保存的 Runtime 元素状态。当前会拒绝不能消费的施法方增伤和目标受伤贡献，不是静默套用普通增减伤。HP 提交、持久化重试仍走公共健康事务 |

其他资格边界也保留：生物普通基础属性投影目前主要开放移动 2051，不能把玩家属性接入情况推广为全部怪物属性支持；未完成的 PVP、韧性／穿透及持续受伤参数等仍有显式限制。被动也仅能宣布已经资格通过的家族，不能把资源中所有被动都当作完成。

## 定向验证

隔离构建：

```powershell
dotnet build tests/Impact.Server.Tests --configuration Debug -p:HxsyBuildRoot=F:/AI/hxsy/work/build/unified-damage-audit/
```

结果：0 警告、0 错误。仅运行以下 7 个直接相关注册测试组，全部通过：

1. Unified combat entry, independent conditional selectors, staged snapshots and no consumer aggregation
2. Conditional attribute families, native stages, category and weapon snapshots, Buff decoder and expiry
3. Immutable battle attribute exit, precompiled expiry, atomic publication and scene authority
4. Buff attribute source batches, watermarks, orphan reconciliation and complete scene lifecycle
5. Basic Buff compiled core, shared melee/skill/panel values and authoritative HP lifecycle
6. Shared Fury area damage, atomic retries and native first-impact phases
7. Periodic3001 shared HP transactions and2217 skill group damage lifecycle

此外使用 `work/tmp/unified-damage-audit/Program.cs` 对同一已编译服务端 DLL 做来源一致性检查，临时程序不登记到生产或全量测试入口：

| 合成测试输入 | 普攻／技能／受伤结果 |
| --- | --- |
| 同一 2033/2034 参数，来源分别为 Equipment、Passive、Buff | 三者均为 `110 / 120 / 90` |
| 三种来源合并 | `130 / 160 / 70` |
| 仅 Buff 来源到期，保留装备与被动 | `120 / 140 / 80` |

每种来源的重放不重复叠加，移除恢复基线；旧快照在新来源发布和到期后保持不可变。该检查证明公共贡献层与消费者按来源等价，不替代所有资源定义的资格审计或客户端实机测试。

产物位于 `work/logs/20261011/unified-damage-audit/`：`build.log`、`tests.log`、`source-equivalence-build.log`、`source-equivalence.log`、`manifest.json`。Manifest 保存本次检查 25 个直接源码文件的 SHA-256，生成时未发现检查文件晚于构建。

本次隔离服务端 DLL SHA-256：`d6aba0cae7d409a0ea04a86f63c0639c7c9b4a9c0083c4a4345312880e6cb473`。记录时共享运行服元数据为 PID 24848，DLL SHA-256 为 `082111208a00c2e152940da51da3c7bb07d0dbdac8129eeacff6151f612a82f1`。两者不同，本次没有验证运行副本与审计源码功能等价，也没有重启或覆盖其他在途更新。

## 后续统一建议（尚未实施）

先将目标元素与技能组的贡献发布为公共快照中的有类型条件通道，保留各自原生计算阶段和 Buff 生命周期；装备、被动和 Buff 均按宏家族生成该通道，缺少语义时返回资料诊断。然后为公共 `CombatDamageCalculator` 增加周期生命请求，保留周期公式，逐类接入已确认的输出／受伤条件。完成后移除正式入口不再需要的空快照 Fury 回退。

不能为表面统一把技能组减伤、元素倍率和全局减伤直接相加，也不能用单个技能或 Buff ID 例外放行。下一批仍应只验证涉及的属性家族、Buff 生命周期和对应伤害消费者。
