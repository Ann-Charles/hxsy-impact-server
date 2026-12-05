# 条件纯一次HP事件的独立展示资格（CUT13，2026-10-18）

本轮修复C12 `shield-reflection-cut12-002` 的确定显示碰撞。原件在 `work/logs/20261018/shield-reflection-cut12-002/`，原Map stderr在 `work/logs/20261017/services/map/6aec897500bd4481bb71549793c98bb9/stderr.log`。06:35:54.0007278 observer2962抛错；头部bytes `[0,1022)` SHA256 `6DB2B975764EA769FCF758539993FB6D888C6F1D639DD2017D99795EAE85C9BA` 固定了两实例和原生identity碰撞，完整当次stderr2355 bytes SHA256 `A9D2C1A973555A29807EBFC278B0BE0B8420AAEEDA64ECE4521C5DD4B7B64FDC`。

## 实际身份与当前资料

同target/caster `2962/c67f8a10f2c842ec98171affe63b3c0e`、effect51370、sourceKey481、MultipleSources=false：

| 正式实例 | EventProjection | Level | AppliedTicks | ExpiresTicks |
| --- | --- | --- | --- | --- |
| 4596139192fb4c4eb642a56f82114da6 | false | 98 | 1324171959 | 1584171959 |
| 3638b553e6b047b588b9f80d3f294037 | true | 98 | 1345283061 | 1346283061 |

普通carrier生命周期26秒，独立事件执行投影0.1秒。这不是旧显示cache未删的推断：同一份正式snapshot同时提供了两个完整实例，`BuffDisplayLifecycle`按同native identity拒绝并使observer退役。root后续有界等待最终按未见原51370 Remove而失败；双方仍正常Confirmed（2962 epoch27/v280，2963 epoch27/v233）、ownerfalse/lease0、Road不变，BossVictory=false。Boss之后自然Return；本轮不能称反射、准确删除、实际数值或稳定性通过。

当前规范库的 `C_Enchant.ini` 原source42，V.3/63列，SHA256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`、resource hash `07a4a602fa79a04e`。51370普通宏含2002(15)与2037(100,20)，它是真实持有属性/反射状态，必须保留native carrier。event slots1/2为3103(50369)与1004(5,5)，原Trigger3/Probability50、event duration1、CD100，编译为已资格纯条件与一次 `CandidateEffectPeriodicHealthAction` 的MaxHP恢复。当前说明约束主武剑盾受击50%恢复5%最大HP、10秒冷却；本轮不改概率、公式或期限，不把本地展示候选称为官服显示算法。

## 最小公共修复

原[纯公式HP投影策略](formula-hp-event-projection-presentation-20261018.md)只覆盖无条件 `CandidateEffectFormulaHealthCommand`，后来补的无状态End-self-child仍沿原严格资格。51370属于另一已实现HP命令形状，且有已编译3103条件，因此包装本身被错误要求再占同一个native槽。

仅扩 `CombatBuffPresentationPolicy.RequiresNativeView`：在实例与钉住Program的projection、Kind、sourceSHA和完整raw一致、有限正寿命、Gaps/DirectGaps/MacroDiagnostics空，且无任何持有属性/控制/周期/子生命周期等能力时，纯一次HP包装免额外native Buff。允许完整已编译的纯Conditions/ActorConditions；它们只决定即时命令是否执行，不额外持有未来状态。既有FormulaHP保持；新增严格typed MaxHP形状仅认Kind1、UsesTargetMaxHp、固定合法0..100端点、无attack/fixed/Spell/siphon/第二恢复上下文。原End-only类仍保持无条件限制。

ordinary carrier、独立runtime实例、条件/概率/冷却、HP共同提交和期限均不变；不合并两GUID、不改EffectId、SourceKey或MultipleSources，不按技能/actor ID放行。未知、属性、控制、周期、其它Once、副作用及未钉住图仍保留native view与严格碰撞诊断；`BuffDisplayLifecycle`没有任何放宽。C12 source/factory期限资格及Siphon修复完整保留。

## 最小检查与实际待验门

新增 `CombatBuffImmediateHealthPresentationTests.Run()`，建议专用入口 `--combat-buff-immediate-health-presentation-repro`。只读当前Catalog，并使用这次真实GUID、actor/incarnation、level及时间值作纯展示/codec检查；不创建Scene、runtime owner、账号、DB/schema夹具或native会话。正例保留carrier、免包装图；把原两个view直接送旧碰撞门仍须在任何revision前拒绝，再核只carrier一次Add、包装过期不撤/不续carrier、carrier自己到期才Remove。负例覆盖未知、威胁/控制、周期、属性、错误命令/范围、永久/无正寿命及无pin；原FormulaHP能力保留。刻意负例会输出一条expected collision到stderr，这不是原生战斗错误或玩法证据。

源码和测试完整SHA见 `work/tmp/conditional-once-hp-presentation-cut13-checkpoint.json`；1生产文件reuse及修改文件diff-check通过，本处理者未build/run/live或操作服务。总负责人后续统一C13必要构建与这一单独最小repro，不能据静态检查宣布反射通过。

实际重放仍须同持久角色合法51404、准确carrier/source及真实MaxHP状态、Boss正命中与本人负HP、准确反射source/effect和Boss负HP，条件治疗与净HP单独归因；原carrier自然到期Remove及之后反射停止、observer/stderr/ClockFault均须完整观察，正常Close/Confirmed与事后五实例/47依赖/端口核对保留。Boss归巢、单一Add、概率未触发、匿名恢复或旧原件回填均不能替代这些门。

后续总负责人已完成[第十三次正常发布](../../deployments/ten-profession-native013-20261018.md)：1生产文件reuse、生产6.71秒0/0、tests011 6.12秒0/0，专用单repro exit0；原件 `work/tmp/combat-buff-immediate-cut13-wire011-repro.log` SHA256 `2F553E79776253448E41887E328768375638239E26DAC17F11D3D342120C6875`。先出现的collision为刻意负例，随后PASS，不是live失败。C12五原进程forcedfalse正常停止，新C13五实例Ready/47依赖/四端口/Unresolved0，Archive Pending1保留。C12独审另确认准确反射335，完整专项仍因发布碰撞失败；C13真实重放尚未在本记录验收，不回填旧结果。
