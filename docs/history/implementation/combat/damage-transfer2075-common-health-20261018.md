# 2075 公共双 HP 提案实现（2026-10-18）

## 来源与候选边界

本次以当前 Impact `18.0.1.58` 规范 SQLite 为来源。game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，package SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。原值与完整只读设计保留在[原草案](../../../findings/2075-shared-health-transfer-design-20261018.md)。草案开头“未实现”描述其落稿时点，本记录为第三 cut 发布后获授权的后续实现；没有新增 V15 依据。

51410/53120/61987 的当前 Kind1、2075(P1整数1..100,P2=1,P3..6=0)与“转给状态来源者”说明映射为 typed DamageTransfers。51410 的1084确实把51443交给原caster本人，51443为2069(9999,35)。99826 的 P2=0继续整根诊断，未扩大未知形状。

阶段采用显式本地候选：原攻击防御公式之后、受方盾/底线/死亡保护之前，分出 `T=floor(D×P1/100)`；主目标处理 `D−T`，正式来源者对 T 另过自身同一保护核心。来源者处理直接调用 core，NoChain不递归转伤。自指关系不分流；多个有效关系选最大份额并按应用时刻/caster/effect/slot稳定排序。无效、已死亡、离场、换代的旧caster不丢弃份额，改由主目标承担完整D；活着但缺完整公共能力不是“忽略关系”成功。

## 实现与共同完成

- `ClientEffectDamageTransferHandlers`为整类严格decoder；所有纯属性/self/event/永久passive图的能力谓词同步检测新typed字段，避免新增字段被遗漏。`CurrentSkillEffectCatalog`要求真实runtime instance能力集合；裸外部marker不能提供原caster。
- `CandidateCombatEffectRuntime.DamageTransfers.ResolveIncomingDamage`使用正式active instance.Caster，输入只由真实incoming damage context取得；HP花费、恢复、赋值不因负数获得转伤资格。普通攻击、普通/ordered/联动/召唤技能、DamageOnce、周期伤害、已冻结多段/反射图共用同一Work。
- 每次HP解析保留独立StepId和准确Before/After。包含两方的有序HealthCuts journal先完整验证；保护者同时受范围技直接命中时，后续After已包含之前转伤，不能再补扣转伤delta。NPC普通攻击与技能holder同步保留完整HealthAmount，死亡保护恢复后不再由原HP减Damage反算。
- 同一范围含活着的无敌/位移免伤零入伤目标时，Prepare也为该零cut保留准确receipt，既不分流也不消费盾；避免其它目标已产生转伤后，完整journal因遗漏零leading cut而安全拒绝整次。Preview同样先处理原目标零入伤，不能借其旧关系预约制造假阻塞。
- `SharedSceneDamageTransfers.PrepareJointHealth`核对精确实体、双方底层HP/MAX、完整MemoryOwnedHealth/biology core、无未决预约和完整序列，先验证所有现代玩家authority。当前cut若同一参与者MAX变化无法由单一最终frame表示则在HP写入前明确拒绝，不假称支持。
- `SharedSceneBuffAttributes.TryCommitCombatEffects`穷尽周期/后代提案后，以完整参与者ReserveStorage并精确Rebase同一图；`BindStorageReservation`保留原随机选择、instance及场景prepared-health cache。原版本与准确owner fences不放宽。已有正式reservation使用其原生命周期，短期新增scope在所有出口释放。
- 死亡奖励集合来自完整journal。全部Buff factory验证完成后，NPC原有可失败的persist验证在joint首HP之前执行；随后唯一安装有序HP，再让原leading/periodic回调按StepId读取真实SceneHealthChange receipt，不重复写HP、抽随机或消费保护次数。正式图随后沿原runtime公共发布出口提交。
- 转伤动作只能由本proposal自身保存的command引用证明，单独接纳该真实友方负HP，不泛放玩家对玩家负HP。归属保留原敌人/召唤主人击杀与原实际敌人仇恨；转伤不另发攻击event2/吸血，真实受击event4仍可入队。
- actor/resource/runtime占用返回typed deferred；原实际cut等待，不先扣任一方。出错后不伪造Committed或清除owner。独立耐久HP authority不支持双角色伪事务，明确拒绝。
- 新event12死亡出口仅捕获正式killer/来源实例并排入NonAttack队列；实际dispatch须等actor/runtime共同预约释放。没有在HP journal中同步发另一效果提案。

这里的共同原子边界为现代场景内存权威。HP变更观察回调沿用原公共“不能提交后抛错/重入”的契约；不是跨独立PG连接的可回滚事务。所有能力/版本/保护与owner验证都在首HP安装前完成，不声称能撤销任意外部callback的提交后异常。

## 检查与真实验收

仅使用隔离 `work/build/book-harp-staff-transfer005/` 必要增量 Map 编译，结果0警告0错误；47个本次生产文件 `server:reuse:check` PASS，定向diff check PASS。没有构建根测试项目、建立DB夹具、操作账号或启停/更新服务。完整文件清单保留在忽略的 `work/tmp/damage-transfer2075-files.txt`。

最小纯值程序位于 `work/tmp/damage-transfer-pure-values/`，独立引用本次Core DLL；实际执行900个uint/份额保全点、范围重叠不二扣、死亡保护准确After、坏后步/重复StepId/正常HP复活拒绝，PASS。程序只计算纯值，无场景、角色、服务或DB，不能作为玩法通过。首次dotnet run启动路径落到默认目录而启动失败，未写入默认build；随后直接执行隔离DLL通过，原失败保留于命令记录。

**2075尚无本cut真实双HP验证，不按静态完整资格收口。** 统一发布后复用现存剑盾/队友与Boss，以51410原生授予为入口，至少观测真实普攻与技能双HP、来源者51443次数与35%吸收、准确致死/死亡保护、来源死亡/离场/到期、范围同时命中两方。周期与53120的6%真实上游未实际取得时分别标未测；禁止借61987伪注册。须保留D/T、双方完整实体/instance、准确Before/After、保护消耗、实际HP包、deferred/失败以及正常Confirmed/未决0。

## 同cut的52011能力断口

真实36轮Book抽样发现：52011留在dummy时，下一52001/52002被 `source-spell-modifier-consumer-unavailable` 拒绝，到期恢复。当前52011为Kind2、1021(15,15)和2085(axis5=-15)，说明降低防御15%。1021已完整编成Siphon Once；缺口在source spell modifier资格的公式中性分类，而非目标防御轴。`HasFormulaNeutralSceneCommand`新增PeriodicHealth family下“同SourceSlot且确实编成CandidateEffectSiphonCommand”的证明；不重放Once、不按技能ID放行、不改2085，也不把任意periodic命令当中性。静态/编译检查不能代替修复后真实留根连续施法复测。
