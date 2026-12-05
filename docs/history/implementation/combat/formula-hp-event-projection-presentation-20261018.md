# 纯一次公式HP事件投影的独立展示资格

## 当前资料及问题边界

当前客户端为Impact18.0.1.58；本次只读规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。当前`C_Enchant.ini`源SHA-256为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，resource hash为`07a4a602fa79a04e`。不使用旧导出或V15资料裁定本策略。

52502当前原行16612：ordinary Kind2、Flags512；事件slot2、Trigger3、Probability100、原45为1、原46空、原48为2、原49为4096，原55事件CD空。事件宏仅1002(-50,-50,-3,-3,0,0)。现有公共编译将其译为一次`CandidateEffectFormulaHealthCommand`，事件投影保留原EffectId与raw，并使用独立的运行实例及0.1秒生命周期。

受击事件公共入口使用原普通实例的caster和本次受击target；因此普通source与同ID的事件执行投影可以在同一个owner、同一个native source key上短时并存。运行生命周期按`IsEventProjection`分桶是业务上的独立实例；native Buff显示入口却没有这个额外维度。原003真实槽曾有boss3221226323的52502/source498，故这是有原始来源支持的碰撞候选，但原失败日志没有具体actor/effect，不能在未取得运行实例前宣布它就是003根因。

## 显式本地展示策略

新增`CombatBuffPresentationPolicy.RequiresNativeView`。仅在完整编译程序证明该实例属于纯一次公式HP事件执行投影时，不另输出该wrapper的native Buff图。它不按技能ID、效果ID或指定0.1秒时长判定，不合并ordinary/event实例，也不需要臆造parent实例关系。

资格必须全部满足：

- 实例定义是`IsEventProjection`，Kind为1或2，原Period为0；事件view已去除事件header和事件slot列表。
- 生命周期有限，真实deadline严格大于AppliedAt；永久、零或负生命周期不被该策略隐藏。
- 存在实例钉住的RuntimeProgram；program和实例的投影标志、EffectId、Kind、SourceSha256及完整RawFields相符。
- Gaps、DirectGaps及MacroDiagnostics均为空，Once非空且全部为同EffectId/Kind的`CandidateEffectFormulaHealthCommand`。
- Conditions、ActorConditions、Start、End、BasicAttributes、Controls、AttributeOverrides、SpellGroups、Forms、Rides、Shields、DeathProtections、HealthFloors、PetModifiers、SpellHits、GeneratedStart、Movement、PeriodicHealth、PeriodicCommands均为空。
- PassiveSourceLifecycle、EventProgram、LevelAttributeBasis、PeriodicHealthBasis、AttributeDamageRateLimit、AttributeAgainstTargetRateLimit均为null，PreventRepeat为false。

不能以“只有Once”代替这些门。受击计数、嘲讽、浮空、召唤等Once命令可能登记parent拥有的持续状态，本策略保守保留它们的显示。

## 正反对照及保留机制

| 当前能力 | 原值及公共编译 | 本策略 |
| --- | --- | --- |
| 52502事件投影 | 原45=1；原事件slot2为1002；一次公式HP，无其它持续程序能力 | 完整资格通过时不另建wrapper图；ordinary source照常显示 |
| 51331事件投影 | Trigger2、Probability100、原45=80；slot4为2033属性 | BasicAttributes非空，保持真实持续属性图 |
| 51319事件投影 | Trigger2、Probability100、原45=100、原46=10；slot2为3001周期DOT | Period及PeriodicHealth非空，保持DOT图 |
| 未完整映射、其它Once或其它生命周期 | 任一资格门不满足 | 原样保留显示及严格碰撞诊断 |

唯一接线在`ZoneSceneRuntime.PublishCombatBuffs`的observer展示资格过滤。SharedScene reader、combatBuffBindings、Map reservation before-image、真实运行实例、HP结果、时钟、事件CD、条件/计数和存档均不修改；独立子实例仍按自己的原资格正常发布。`BuffDisplayLifecycle`跨provider和同source碰撞门继续严格执行。

该策略属于本地展示映射候选，不代表已确认官服显示算法。业务事件仍执行，不能把省略wrapper图当作省略HP或生命周期。

## 实施与验证状态

本批只完成源码和报告，尚未确认当前真实重现的具体冲突实例；编译、修改文件复用检查、发布及真实持久账号复测由总协调批次执行。未创建或运行夹具、纯算法替身，不修改业务PG，不执行服务操作，不能写为“已修复003”“已部署”或“已通过”。
