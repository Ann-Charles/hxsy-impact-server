# AzerothCore Buff 生命周期研究与 HXSY 对照

日期：2026-10-14。范围：按用户要求，使用最新完整 AzerothCore 源码，详细研究创建、周期触发、刷新叠层和移除，并与 HXSY 当前源码比较。本轮只研究/记录建议，不改业务、不运行回归、不改库或部署。

## 1. 来源、证据等级与结论

- 最新完整源码：`work/references/azerothcore-wotlk-latest-download/`。基准提交 `aa8a04c82ffc315277e93e937b4e6a0d7a6aba58`，本轮已核 HEAD 与工作区无改动；此目录完整检出当前提交，Git 历史只保留一条。旧下载目录不作为本研究入口。
- HXSY：本轮工作区实际源码；文件指纹见 `work/exports/azerothcore-buff-study-20261014/source-manifest.json`，不是部署 DLL 指纹。并发在途成果保留，不根据历史记录断言最新运行行为。
- **源码已确认**：下文调用链、存储字段、执行顺序和判断分支。
- **候选/待验证**：HXSY 内部标明 V15 candidate 的时间、叠层和宏阶段规则，不能升级为 Impact 已确认算法；当前原生协议继续复用已有 Impact 证据，本轮没有重新执行 IDA。
- **工程建议**：下文建议的策略值契约、移除原因和执行归属，尚未实施。静态推断的故障/性能风险不等于已复现或容量结论。

结论：借鉴 AzerothCore 的“定义与实例/效果分层、明确刷新策略、原因化移除、稳定遍历、可见状态按变化发布”。继续复用我们的准确 incarnation、时钟 generation、不可变提案/共同提交、贡献账本和 Impact 显示出口。周期补算、末尾 tick、叠层触发和离线恢复规则必须按 Impact 证据决定，不统一替换成 WoW 语义。

当前架构采用[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)：在线 Buff/周期/HP 的最终权威归 Map，角色持久资产/恢复投影归 Game，客户端基线归 Gateway，确定保存归 Archive。源码尚未因此整体迁移。

## 2. 核心对象对照

| 层 | AzerothCore | HXSY 当前对应 | 借鉴边界 |
| --- | --- | --- | --- |
| 静态定义 | SpellInfo / 效果类型、duration、amplitude、属性位 | CurrentCombatEffectDefinition + ClientCombatEffectProgramCatalog | 保留 Impact 原始行/hash；WoW 字段/枚举不映射成当前资源证据 |
| 编译行为 | AuraEffect handlers + AuraScript hooks | CandidateCombatEffectProgram 的 Start/Once/Periodic/End、控制/属性/护盾等命令 | 复用已支持整类宏能力，不复制特定 WoW 技能 ID 分支 |
| 生存实例 | Aura：来源/owner/层数/持续时间/效果数组 | CandidateCombatEffectInstance + Lifecycle + Clock | 已有实例 ID、定义冻结、原来源与层数，不需要另造一套可写 Buff |
| 目标施加 | AuraApplication：目标、应用 effect mask、移除状态和显示 slot | 当前每目标实例、场景贡献/控制、combatBuffBindings | 可明确目标应用记录；范围效果不必强行改成 WoW 的共享 Aura 指针模型 |
| 可见投影 | AuraApplication dirty flag / client update | BuffDisplayLifecycle + BuffStatePublisher | 我们还处理原生 sourceKey/负 actor 缓存与发送基线，不能换成 WoW 包 |

AzerothCore 的 Aura owner 与 application target 可以不同，范围 Aura 能有多个 application；UnitAura 和 DynObjAura 分别由实体或动态场景对象拥有。HXSY 当前以 target owner 的独立实例与准确来源表达效果，范围子目标还有独立执行边界。两者都有来源/目标区分，不能只用 effectId 当全部身份。

## 3. 创建：AzerothCore 的实际链

```text
Spell 命中/施加 Aura
  → TryRefreshStackOrCreate
  → 筛选 owner 支持的 effect mask
  → 查现有实例：刷新/叠层，或 Create
  → UnitAura / DynObjAura
  → 初始化时限、层数、charges、脚本和 AuraEffect
  → 注册 owner；处理互斥/单目标来源限制
  → 建目标 AuraApplication
  → 应用各效果、标记可见状态变化
```

已确认细节：

1. 重复检索通常使用 spellId、caster GUID，以及特定被动/附魔情形的 castItem GUID；属性位允许跨来源合并或多个 slot。不是所有同 ID 都覆盖。
2. effect mask 不匹配时不直接刷新旧效果数组，走创建/冲突处理。脚本在叠层/注册阶段可能移除 Aura，调用者会再次检查 `IsRemoved`，避免复用已删除实例。
3. 新实例初始化最大/剩余 duration、初始一层、charges，并为存在的 effect index 创建效果对象。charges 与 stack 是不同状态。
4. 施加条件包括 owner 入世界/正在退休、单目标约束、可叠加/互斥规则；初始化、注册与作用于目标并非同一个动作。

证据：[Spell.cpp:3243–3250](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Spell.cpp#L3243-L3250)、[SpellAuras.cpp:270–395](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuras.cpp#L270-L395)、[Unit.cpp:4396–4490](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L4396-L4490)、[UnitAura 初始化](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuras.cpp#L2888-L2914)。

## 4. 创建：HXSY 的实际链与优势

```text
技能/装备事件/任务或物品适配
  → 编译/取得当前 effect Program，校验资料与参与者
  → Fork 分离提案，先推进旧到期图
  → Lifecycle.ApplyInExecution：来源、等级、互斥、叠层与条件
  → 回收被替换/冲突实例
  → Once 执行时暂时摘除父实例与旧时钟
  → 安装 Start 差量/控制/护盾等贡献
  → Attach 实例，Clock.Set 新代次
  → 场景核 HP/奖励/属性/显示元数据并共同提交
  → 提交后发布，连接成功发送后推进自身显示基线
```

已确认：

- `CombatEffectEntity` 使用 ActorId + Incarnation；来源 actor 复用但 incarnation 改变不能刷新旧来源实例。定义原始行/hash 不一致拒绝热刷新，实例固定其 Program，结束不能误换成另一个事件程序。
- 多来源检索、单层更高等级替换、冲突组/优先级、层数饱和、条件不明与缺宏诊断已存在。多来源淘汰规则仍有未映射边界，达到现有候选限制返回诊断，不做无上限回退。
- `duration=-1` 走直接命令，不拥有父实例/周期账本；`-2` 为永久候选编码。这与 AzerothCore `maxDuration=-1` 表示永久不同，不能直接套用哨兵值。
- 新图中的后续未知宏可以使整份提案拒绝；不能把已执行的前半段静默发布。立即效果图有现有 128 次操作预算。
- Once 看到父实例暂时不在索引，这是现有候选命令顺序。借鉴工程分层时不能改成“先 Add 后全部回调”而破坏原条件/子效果语义。

证据：[生命周期](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectLifecycle.cs)（85–198）、[Runtime](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.cs)（847–1124、587–680）、[场景共同提交](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneBuffAttributes.cs)（139–230）、[定义/来源](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CurrentCombatEffectDefinition.cs)。

因此创建侧优先工作是规范既有提案/阶段契约及生产者接线，保持唯一运行实例；不是以 C++ 可变 Aura 代替现有事务图，也不让每项玩法直接构造自己的 Buff Timer。

## 5. 周期：AzerothCore 的三个独立状态

```text
地图推进实体 → Unit::_UpdateSpells
  → 从 owned auras 捕获稳定更新快照
  → Aura::UpdateOwner：减剩余 duration；更新各 AuraEffect
  → AuraEffect::Update：减 periodicTimer，处理到点周期
  → 按目标 application 分派 PeriodicTick
  → 所有更新后，再移除 duration 已到零的 Aura
```

Aura 剩余 duration、AuraEffect 的 amplitude、periodicTimer 与 tickNumber 分开维护。同一 Aura 的不同 effect index 能有自己的 amplitude；HXSY 当前定义提供的是公共 PeriodTenths，不能为了模仿此结构凭空制造不同宏周期。

CalculatePeriodic 从效果 amplitude 读周期，再按类别、脚本、时间修正/急速和创建/恢复参数处理。源码有无效 amplitude 回退及特定技能特例，这些是 AzerothCore 自己的数据兼容策略，HXSY 不采用其固定 1000ms 回退作为资料缺失成功策略。

周期更新用 while 处理错过的间隔，有限 Aura 受 totalTicks 上限约束；下一期从既有 periodicTimer 加 amplitude，保留原节拍。循环在调用周期/脚本前推进自身计数和计时，避免周期命令删除/刷新对象时仍留下旧排期。目标集合也先捕获，再逐个核效果仍施加。

无额外初始周期时 totalTicks 按 maxDuration/amplitude 整数除法；额外初始周期属性再增加一次。初始 timer 可以为零，实际在效果更新时触发，不能把它理解成 constructor 必定立即造成 HP 变化。

源码没有为每个 Aura 创建 OS 线程/系统 Timer；此核心链跟随实体更新。补算循环没有我们所建议的单次公平耗时预算，因此不能直接复制无界补算到百人同图 Tick。

证据：[Unit.cpp:3739–3780](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L3739-L3780)、[Aura 更新](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuras.cpp#L798-L847)、[CalculatePeriodic](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L599-L688)、[周期更新](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L926-L953)、[总次数](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L7064-L7078)。

## 6. 周期：我们已有两种不同推进规则

### 6.1 战斗效果时钟

[CandidateCombatEffectClock](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectClock.cs)（32–112）：

- 单调 scene 时间；Set 创建新 generation。
- TakeDue 先把本次到期实例标记 Pending，按 due/实例排序捕获；Complete 前不排下一期。
- 一次 scene advance 对每实例最多派发一个到期事件；Complete 以实际 now 排下一期，延迟不连续补算。
- 有限 duration 用剩余预算减去本次排期长度；最后不足完整 period 的预算也会排一次 Final 周期，然后回收。
- 刷新/删除期间 IsCurrent/Complete 校验 instance、generation、原 due，旧派发不能再排到新代次。

[Runtime.Advance/EmitPeriodic](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.cs)（1449–1526）：先发周期命令，再 Complete，最后到期 Cleanup；周期命令自己移除/刷新该实例时旧事件不再完成。周期 HP 作为 WorldAction，由[场景周期 HP](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePeriodicHealth.cs)预备/提交；重试保留已抽出的结果，并核最新合法 HP/属性，不能第二次抽取或重复吸收护盾。

这是现有 V15 有界参考下的候选策略；注释明确不 catch up。延迟造成的 ExpiresAt 推迟是可从代码推导的行为，不是本轮新测出来的事故。

### 6.2 药剂恢复

[ItemUseStore.Memory](../../../../src/server/Shared/Impact.Gameplay.Core/Persistence/ItemUseStore.Memory.cs)（6–7、85–117）保存 RemainingTicks、IntervalMilliseconds、NextTickUtcMs。推进按原 nextTick 算 due 次数，一次合并 due×HpPerTick，并在当时 HP/最大 HP 上限内截断；下一期从原 nextTick 加已处理的次数。满血/死亡时也消费到期次数，不把这些次数留到以后补回血。

[ZoneSession](../../../../src/server/Services/Impact.Game/SceneCompatibility/ZoneSession.cs)（1707–1750、1780–1804）以每会话 250ms 维护唤醒，经过角色命令入口/维护职责再推进恢复。它不是每个药剂独占线程，但也尚未与战斗 Buff 一起由 Map 的单一周期入口调度。

药剂“按次数合并恢复”不是任意 DOT/周期触发宏都能采用的等价优化：随机、免疫、护盾、死亡、触发技能以及两个周期之间的状态变化会使逐次结算与单次相乘不同。

### 6.3 可复核的时间示例

假设持续 2.5s、周期 1s、无初始 Once HP 效果/额外初始周期/急速/刷新，来源与条件一直有效；这里只演示排期，不冒充真实技能测试：

| 推进情况 | AzerothCore 普通有限周期 | 我们当前战斗候选 Clock |
| --- | --- | --- |
| 按时更新 | 周期在 1s、2s；2.5s 到期，不补尾段 | 在 1s、2s、2.5s 执行，最后一次为 Final |
| 首次到期推进拖到 2.6s | 本轮补两个周期，然后到期 | 本轮一次；若后续按时推进，下一期 3.6s、最终 4.1s |

第二行展示两件事：AzerothCore 保节拍/期限，我方保现有候选派发预算并延后期限；两者都会影响总伤害/回血、图标及控制时间。不能把其中任一方直接认定为 Impact 官方规则。

## 7. 刷新叠层：AzerothCore 的分离接口

- ModStackAmount：算新层数/上限；减至零走移除。符合条件的加层或满层重施可刷新时限/charges；减层通常不续期。
- SetStackAmount：更改层数，撤销/重装特定修改并重新计算 effect amount，标记客户端更新；不是每次都重新 Create。
- RefreshDuration：恢复持续时间并重置 tick 计数。
- RefreshTimers：再计算最大时限及周期，传入 periodicReset 决定创建/重施计时行为。
- CalculatePeriodic：周期伤害在 periodicReset=false 时可保留原 timer；其他周期类型通常重置。**不能简化为“DOT 一律不重置”**：Spell 调用者会结合可叠层性和 triggered cast flag 决定传入 periodicReset，普通非叠层施法可能明确要求重置。

新来源、cast item、effect mask、单/多槽与互斥条件同样参与刷新判断。Duration、stack、charges、amount、周期相位并非一个通用“Reset 全部”动作。

证据：[刷新与叠层](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuras.cpp#L922-L1098)、[计时器重置条件](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L662-L687)、[施法调用方](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Spell.cpp#L3243-L3246)。

## 8. 刷新叠层：我们当前的实际分支

[Lifecycle](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectLifecycle.cs)（103–198）保留同实例刷新与更高等级替换两种路径；多来源是否合并由当前定义 flags 决定，不能跨 incarnation 刷新。层数变化后重新选 RefreshCondition/Start/Once 等候选 gate，条件不明拒绝，冲突清理/新注册全部成为提案转移。

[Runtime](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.cs)（1014–1115）：

| 情形 | 已读源码行为 |
| --- | --- |
| 新建 | 安装新实例、Start 差量、Once；正常周期排后续 |
| 同实例加层 | 以 AppliedStackDelta 增加贡献；若有周期健康/周期命令，刷新时可额外立即 EmitPeriodic；执行 Once 并重排时钟 |
| 满层/单层重施，delta=0 | 不重复增加 Start 贡献；仍执行 Once（恢复例外），重排时钟/更新时限 |
| 减层，delta<0 | 按差量回收可线性贡献；部分非线性控制/Start 组合明确拒绝；不执行该路径 Once，仍刷新时钟 |
| 重登恢复 | RestoreWithoutOnce 不重放入场即发命令/周期刷新效果，保留恢复资格 |

Clock.Set 会生成新代次并从 now 排第一期，当前没有与叠层/时限独立的通用“保相位刷新”操作。生命周期还会用传入 duration 覆盖原永久状态；不能未经证据把它改成只延长不缩短。

因此最值得借鉴的是把这些分支变成明确策略契约，而不是把所有刷新强改成 AzerothCore 的默认行为。Start 的差量账本、Once 与原候选索引顺序仍需保留。

## 9. 移除：AzerothCore 的原因与回收顺序

移除原因包含默认脚本/互斥、主动取消、敌方技能（驱散/吸收等）、自然到期和死亡。到期只是在 Unit 更新后的其中一个入口；多个原因可以触发不同的脚本/后续动作。

链：

```text
UnitAura::Remove / Unit::RemoveOwnedAura
  → 从 owned 索引摘除，加入延迟删除队列
  → Aura::_Remove 标记已移除
  → 对每 application 设置移除原因
  → 摘除 applied/interrupt/可见/来源等关联
  → 各效果执行 unapply，清理关联触发效果
  → 更新仍由其他 Aura 提供的状态
  → 完成本轮遍历后删除对象
```

核心价值：先阻止旧实例继续作为活跃索引被重入访问，再执行可能继续施加/删除 Aura 的回调；稳定快照与延迟释放避免悬空指针。另一个来源还提供相同状态时，不把共享状态简单清零。C# 不需要照搬 delete，但仍需要代次/移除状态/快照及贡献归属。

来源消失时 Aura 的 duration 推进仍可执行，具体周期伤害/回血 handler 按自己的 caster/target 条件处理；引导 Aura 还有源离图取消分支，不能概括为所有 Buff 离场后都继续结算或都立即删。

证据：[原因枚举](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraDefines.h#L389-L397)、[Unapply](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L4592-L4675)、[从 owner 摘除](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Entities/Unit/Unit.cpp#L4740-L4754)、[Aura 标记移除](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuras.cpp#L525-L537)、[回血来源条件](https://github.com/azerothcore/azerothcore-wotlk/blob/aa8a04c82ffc315277e93e937b4e6a0d7a6aba58/src/server/game/Spells/Auras/SpellAuraEffects.cpp#L6568-L6585)。

## 10. 移除：我们的统一 Cleanup 已具备的保障

[Runtime.Cleanup](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.cs)（1415–1446）撤销准确 InstanceId 的护盾、形态、召唤属性修饰、Clock、持久实例集合、元素/技能组/覆盖属性贡献、PeriodicSpells 与控制贡献，生成前后控制转移。结束命令只在原来源 incarnation 仍登记时运行；来源离场不能阻止目标静态贡献和时限回收。

宏驱散/显式 ID 删除、准确实例删除、到期均走此清理；[场景删除授权](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneBuffRemoval.cs)及[一次性 capability](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SceneBuffRemovalCommit.cs)保留准确角色、lease、实际删除集合与线程/范围资格。五服务时需要值请求/完成协议替换该同进程 capability，不能跨 IPC 传它。

目前通用转移类别只有 Added/Refreshed/Removed/Expired，驱散、死亡、取消、替换等在通用 receipt 中没有独立结构化原因；特定护盾等子系统另有结束处理。这是诊断/策略表达能力的差异，不代表它们都没有清理路径。

施法者离场的现有策略：[离场修复记录](../../implementation/combat/combat-effect-departed-caster-expiry-20261013.md)。本轮源码核对仍是跳过旧源动态周期/源相关 End，但推进目标到期并撤销局部贡献，不冒用新 actor。不能借 AzerothCore 的某个 handler 放宽到“旧来源不存在也无条件继续算伤害”。

## 11. 发布与持久化：必须保留的 Impact 差异

AzerothCore 对 application 标记 dirty，实体更新结束后构建 Aura update；包含其协议定义的层数/charges、来源、最大/剩余 duration 和显示 slot。其直接发送调用不等于我们完整的 Game/Map/Archive 跨域提交回执。

HXSY 的运行图、协议绑定和每观察者基线已经分开：

- [SharedSceneCombatBuffs](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneCombatBuffs.cs)在提交前核显示元数据与旧 source discriminator，提交后更新绑定；不重新读一个会推进场景的世界快照。
- [BuffDisplayLifecycle](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/BuffDisplayLifecycle.cs)使用 kind/owner incarnation/origin/sourceKey/Generation 管理显示，普通时间观察不反复重发新增。周期延迟导致的 deadline 漂移被单独过滤，真实重施/叠层/来源变化仍更新。
- 负 actor 缓存和多来源槽位刷新必须先删后加；删掉某来源时可能要先清除其余存活槽，再重建 effect-wide 索引。250ms 延后刷新属于现有本地显示候选，不是周期驱动频率，也不是 WoW 的统一规则。
- [BuffStatePublisher](../../../../src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/BuffStatePublisher.cs)在发送批次成功后 Commit 自身基线；发送失败不撤销业务、不重放 HP/扣物/随机。
- 持久 self-effect 与恢复投影走现有资产/Archive 前缀；RestoreWithoutOnce 防止恢复时再发一次起手效果。当前缺原技能上下文的持久周期路径明确诊断，不能只为保存成功而丢上下文。

五服务时 Map 发布准确运行结果，Gateway 持 per-connection 基线和原生包序；Game/Archive 只保存明确的恢复投影。客户端图标 TTL 不能直接决定业务删除，Archive 保存 ACK 也不能充当客户端实际收到/显示确认。

## 12. 静态风险与需要验证的边界

后续[属性/快照对照](azerothcore-attribute-snapshot-comparison-20261014.md)确认 Factory 会按到期边界预编译有效帧，读取不以账本清理为前置。下述“贡献尚未回收”指 Runtime/来源账本与共同清理状态，不能推定过期属性必定继续参与伤害；有效属性帧、actor 发布状态及控制/End等非数值清理应分别核对。

以下是源码推断，未运行故障复现：

1. **暂停/延迟后时间与表现可能分离**：CurrentCombatBuffSnapshot（SharedSceneCombatBuffs:89）按 deadline<=elapsed 不返回实例；但只有已提交 Clock/Cleanup 才撤销贡献。周期预约待解析、故障 owner 或延迟推进时，可能出现图标已到期/不再发布而贡献尚在的窗口。正常提前推进是否避开、实际客户端表现如何，留待集中验证；不能通过显示层直接强删权威图来掩盖。
2. **故障隔离粒度为 owner**：SharedSceneCombatControls（389–449）对不可解析周期 owner 标记 ClockFault，后续该 owner 的到期链也跳过；无关 owner 可继续。进一步缩到单实例需要证明子图/控制/HP 的依赖边界，不能吞掉错误或让 End 只执行一半。
3. **提案复制与快照分配**：Runtime.Fork（793）复制所有 owner 及其字典；NextAt/TakeDue/Snapshot 还有扫描/排序/数组。若一个 runtime 汇集较多 owner，会有与整个集合相关的成本。源码成本可定位，是否百人瓶颈尚未测量；采用按真实参与方 copy-on-write、可复用快照和到期索引前需保持原子图/代次校验。
4. **两类时间域与会话依赖**：药剂恢复使用 UTC schedule 与会话维护，战斗用 scene elapsed；服务切换、断连、暂停、系统时钟变化/重启恢复需要统一明确边界。不可只把两种 now 强转为同一种 long。

## 13. 建议的公共机制改造顺序

### 第一批：明确语义并收口入口

1. 从现有定义/Program 编译一个明确的周期/刷新策略值：第一 tick、保持节拍或实际 now 重排、迟到是否补算及预算、尾段是否触发、时限更新、增/减/满层重施的阶段、恢复是否执行 Once。未知字段/能力保留诊断；没有证据不默认切到 WoW。
2. 给现有转移增加独立 RemoveReason（到期、驱散、死亡、取消、冲突替换、消耗、场景退休等），与 Removed/Expired 的状态转移类别分开。先收齐消费者原因，不改变当前真实 End 语义；如某原因要改变执行，另按 Impact/V15 边界取证。
3. 新增结构化运行状态/诊断，明确 Active、周期待提交、RemovalPending、Faulted 的实际前缀；业务实例存在、显示期限和已撤销贡献必须可对账。显示方消费已发布结果，不能用 TTL 冒充已完成清理。

### 第二批：随 Map 迁移统一执行归属

4. 活跃药剂恢复、技能 Buff、装备事件、Fury 等周期入口由 Map 的公共调度处理，保留不同已资格化时间策略。Game 只负责耗材/长期状态及恢复投影；一次药剂创建走 Game/Map 共同完成，后续纯 HP 周期不每 tick RPC/PG。旧会话计时路径退出前保持单一写者。
5. 保留 Lifecycle + Clock + Program + 贡献账本；补统一 apply/refresh/remove/advance 值入口与 Map 实例/generation/commit sequence。跨进程重复命令只返回原结果，迟到旧 generation 不能影响新 Buff。
6. Map 的 dirty 变化/状态快照交 Gateway；使用当前 BuffStatePublisher 思路维护观察者基线、进入视野全量与可靠删除。状态可合并，真实重施/末尾周期/死亡/来源删除的顺序事件不随意覆盖。

### 第三批：测量后优化

7. 在现有公平/原子图约束下减少全 owner Fork/全量扫描与分配；候选采用参与方 copy-on-write、每 owner 到期索引/最小堆及有界 due batch，不预先给每个 Buff 新建 Task/Timer。
8. 若选择 catch-up，增加单 owner/单 scene 的事件数、耗时/字节预算与确定重试身份；不得直接把 AzerothCore while 循环放入全场景提交锁。聚合 HP 仅适用于已经证明等价的恢复类，不推广到会触发随机/死亡/护盾的命令。

最先落地的是公共契约、移除原因/待清理状态和 Map 归属；在新的 Impact 时间证据与集中结果到来前，保持当前候选规则明确可选、可追踪。不给某个职业/技能/物品增加单例白名单来凑对照结果。

## 14. 待集中验证矩阵

| 维度 | 必须覆盖 |
| --- | --- |
| 创建 | 单/多来源、来源同 actor 新 incarnation、缺字段/宏、互斥替换、后续子命令失败整图不发布 |
| 首次/周期 | 首 tick、整周期/尾段、0/负/永久时限、1/多周期延迟、周期自己删除/刷新、旧 generation 回投 |
| 叠层/刷新 | 增层、减层、满层重施、同层只续时、永久变有限、保/重置相位、不同源覆盖；不重复贡献 |
| 移除 | 到期/驱散/死亡/取消/消耗/替换/场景退休；多个来源同一控制、End 子效果、护盾后续、缺来源仍回收 |
| HP 与状态 | 普通/药剂两条链、满血/死亡、免疫/护盾、随机结果保留、最新 HP/最大 HP、一次死亡/奖励防重 |
| 显示 | 多观察者、负 actor、多来源先删后加、入视野/离视野、发送失败、倒计时漂移与真实刷新区分 |
| 暂停/恢复 | pending 周期、ClockFault、迟到 End、实例退休、服务切换；图标/贡献/时钟/保存前缀可对账 |
| 存档 | 恢复投影、RestoreWithoutOnce、缺技能上下文拒绝、Committed/Unknown、正常退出与断电边界 |
| 性能 | 10/50/100 人同图/分图、Buff 数/宏图大小、due 年龄/Fork 分配/GC、补算预算和无关 owner 延迟 |

已存在 CombatEffectLifecycle/Runtime/DepartedCaster、BuffDisplayLifecycle、ItemRecoveryMemory 等测试源码，本轮仅定位/阅读相关断言，未执行它们，不用历史通过记录替代本轮验证。

## 15. 本轮交付与实施边界

完成最新完整外部源码的四阶段调用链及当前 HXSY 三条链（战斗 runtime、药剂恢复、显示出口）核对；记录事实/候选/风险与分批建议，补文档导航。轻量检查覆盖新文档引用、源码固定提交/行范围与本地文件指纹。

没有改动业务源码、Task、数据库、原生协议或本机运行配置；未编译、运行任何回归/压力/实机、调用 IDA、部署、创建 Git 提交或推送。后续实施依据现行五服务/业务复用契约另行安排。
