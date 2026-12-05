# 怪物吸收的实际命中与共同HP方向修复（2026-10-18）

本轮为45903执行前的公共能力修复，尚未构建、部署或运行账号。原[只读预审](../../validation/boss-43460-45903-current-harness-preflight-20261018.md)发现的C10缺口保留，不将源码改动写作真实复测通过。当前Impact规范资料的59119→86584/1021(5,5)是触发入口；生产代码按宏和已资格角色类型处理，没有Boss/技能ID放行、数值回退、旧版本研究或RNG强制。

## 缺口及最小公共改动

C10怪物根入口的命中上下文有whole ResolvedDamage和HpAfter，却没有1021要求的ActualDamage；正中且目标未死时会准确拒绝`siphon-actual-hit-damage-unavailable`。后续Siphon消费者又只允许内存玩家→生物方向；即便只填伤害，NPC→玩家仍会被旧方向门拒绝。Miss、致死或不能受伤恰会跳过吸收，不能把那些情况当此方向已执行。

`SharedSceneMonsterSkills`现从同一次`PrepareCombatDamage`读取`incoming.ActualAmount`，填入根的ActualDamage：它属于同一预备HP提案，包含本切片的盾、floor、转伤及HP夹限，不以whole ResolvedDamage或显示值代替实际损失。原CanReceiveDamage、实际目标存活、普通伤害/根资格、来源与受害者incarnation、冷却和目标控制门保持。生产者同时填入本来已有的SpellSource、castID、sliceIndex；这两个可空字段是场景回执元数据，不是新增请求/协议字段。

`SharedScenePeriodicHealth`保留原内存玩家→生物方向，并增加已完整资格的普通biologySource→存活内存玩家方向。沿用前置完整生物属性/known effect、准确control owner、玩家CharacterId/MemoryOwnedHealth、staged属性与HP基线检查；owned summon、任意PVP、未知生物资料或独立durable玩家回调均不因此获准。吸收的恢复量仍按既有预算、来源缺血、目标本次剩余HP上限共同取限，只把正恢复加入同一提案的施法者HP，不再次扣受害者HP，不在提交之前发布。

Runtime的1021仍使用原一次rate选择，附带只读SiphonHit保留原caster/victim/实际HP损失/命中后HP；消费者转换Target为caster之前核验这份回执与原方向一致。未知或负实际伤害不替换为0通过。全部既有2075共同HP、2038恢复数值、owned来源/HP发布与reservation/rebase路径保留。

## 真实提交后的定位出口

普通Boss自恢复的S45144并不向玩家owner分支发布；玩家通常看见的是Boss最终S53742 HP变化。不能据匿名正HP独占归因86584。因此在既有共同HP真实提交后增加一条公共 `siphon recovery committed`：effect/slot、准确source和原victim GUID、skill、可空cast/slice、actualDamage、原预算、victimAfter、sourceBefore/sourceAfter/actualHealing。

已知怪物入口填真实cast/slice；不提供这些回执的其它入口输出unknown，不造字段。日志不执行技能、不补随机、不生成第二条HP出口；只有实际准备并提交了恢复的动作才有记录。来源满HP、预算0或致死跳过等无正恢复不会伪造positive行。5/5固定端点可验floor(ActualDamage×5/100)；若以后原区间随机，预算只证明当次合法范围，不能从它宣称复原具体roll。

此日志与实际Boss source/cast/slice、受害者直接结果及本人HP、来源Boss HP分别配对后，才可验收本次吸收。效果根或S47988本身不替代恢复；同窗合并HP仍须保留其关联边界。

## 检查、待运行与冻结

新增 `SharedSceneMonsterSiphonTests.Run()` 为完整纯内存机制入口：只读当前canonical1021图，使用显式标记的单切片算法样本和既有基础类型参数，分别检查正伤/自恢复一次、非内存受害者共同拒绝且双方HP不漏发、旧lease不伤新代、致死不吸收及重复dispatch不重复提交。没有账号、PG/schema、持久夹具或native会话；不是当前Boss战斗证据。此方法未登记Program、未编译、未执行，由总负责人统一必要构建后定向运行。

标准uv复用任务在检查前遇本机uv cache访问拒绝，原件 `work/tmp/monster-siphon-cut11-reuse.log`；使用现有虚拟环境执行相同 `scripts/dev/check_server_reuse.py`，五个修改生产文件PASS，日志 `work/tmp/monster-siphon-cut11-reuse-fallback.log`。仅必要静态/修改文件检查，无构建、集中回归、部署或live操作。

冻结SHA及文件清单保存在 `work/tmp/monster-siphon-cut11-checkpoint.json`。默认与正在使用的C10输出未由本处理者改动；C11须正常统一构建/发布后，再取得实际59119非致死正中、准确typed恢复/双方HP和自然后续的真实证据。原玩家方向数值、NPC复杂盾/转伤组合及重连/多人吸收都未由本次未运行用例整体验收。
