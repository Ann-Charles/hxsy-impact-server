# 自体2215事件来源安装与命中触发 2026-10-17

## 故障与当前来源

四职业进阶组队 `four-profession-party-144535` 在双刀51804处遇到自体2215资格拒绝。先前的自体路径把匹配技能组的每个2215子效果都编译为纯属性附加根；50750的51845实际上是事件来源，不能被改称纯属性，也不能通过跳过它宣称强化完整。

当前规范库 `impact_client_18_0_1_58_idx_f6ca849d0efe.db`，游戏SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。以下来源与原文来自当前只读Catalog，原始导出为 `work/tmp/four-profession-self-event-rider-current-evidence.log`：

| 当前来源 | 原值及业务依据 |
| --- | --- |
| 50750，C_Enchant source_row15554，slot2 | 2215(51804,51845,300)，即实际技能组51804后安装51845、300 tenths；当前说明为紫电疾走攻击触发致命毒沼、冷却3秒 |
| 同来源slot3 | 51802→51847/-2、51806→120527/-2属于原目标/技能命中路径，不并入自体事件安装 |
| 51845，source_row16340 | 普通Kind1/flags0x1000/Period0；唯一slot1为1999(51812)，属于event_macro_slots1，无普通执行宏 |
| 51845事件头 | trigger2、probability100、duration1、period1、kind2、flags0x1200、cooldown30 |
| 同类当前原值 | 当前表共有21行事件头带0x200，其中13行同0x1200；11042亦有event slot4的1999(63019)，不只51845一个样本 |

原0x10182A事件头资格mask遗漏0x200。公共 `CandidateCombatEffectLifecycle` 已处理该位为已有同来源投影拒绝重复，且普通实例与IsEventProjection实例分离。本次把同位接入事件头公共资格，保留该既有本地生命周期候选，不把它升级为confirmed当前官服bit语义。没有新增V15研究或引用，不使用客户端读取缺失来否定服务端用途。

## 能力与公共提交

纯属性选择先按当前原定义和已登记宏能力分类，已知执行/事件/时钟由其原owner处理，未知属性族仍返回诊断；此部分由同轮纯属性修复负责。本次新增独立纯事件来源能力，主入口仅对TargetMode1自体技能启用：根必须Kind1、Period0、所有实际宏均在事件槽、trigger1/2/3，且完整编译无Gap。根没有普通即时执行阶段。未知事件头、未编译命令或混合普通执行根不借此获取资格。

实际self cast把合法纯属性与纯事件来源按原2215来源顺序合并，追加到原始自体根之后；复用同一个 `PrepareSelfAttributeBatch` 及最终仍存活parent判定，不能早于parent单独提交。名称保留已有内部入口，但当前内容包含属性与事件安装。原父根未安装、被抑制、同batch已移除或整图失败时，不安装rider，也不重复资源回调或扣费。纯事件根只是安装未来触发来源；不把自体施法当成一次命中，不在该阶段生成51812伤害。

## 生命周期、频率和清理边界

普通root51845按2215原值存活30秒；真正已提交的后续攻击经现有 `PrepareAttackMacros` trigger2选择准确目标，创建该目标上的短事件投影，再由已编译1999执行准确51812。概率、3秒owner冷却、0.1秒事件投影以及子场的独立周期/到期均复用公共Runtime。0x200的拒绝重复作用于仍存活的同投影；冷却期间不再抽签或执行，到期后合法新攻击可再次触发。

派生攻击沿已有OutgoingProcDepth阻止向外递归触发；原始Miss、不可受伤、死亡后目标均不触发。本次在Runtime入口补零ResolvedDamage早退，与现有已提交攻击队列的damage<=0门一致。ResolvedDamage是吸收/HP裁剪前完整伤害；没有把护盾完全吸收后的ActualDamage=0改成另一种语义。不能用零值无标记包冒充Miss。

撤销实际专精源后，后续self cast不再新装或刷新51845；已经合法获得的临时实例保留原始期限，到期清理。这是当前临时Buff与来源授予边界的明确本地候选，不声称撤专精会立即驱散所有已经发生的临时Buff。重新施法、普通clock推进、投影与子场到期及失败rollback均沿公共状态出口。

## 本次定向验证入口与原生证据约束

新增独立 `--self-spell-event-rider-repro`，使用真实Dual右60完整frame/50750和当前47941，复用同轮自体技能夹具：

- 同proposal准确51804/120512/51127与51845，未提交无live发布，未知根失败回滚及重复commit拒绝。
- Miss、零ResolvedDamage、不可受伤、目标致死与派生攻击不产生向外事件。
- 真实51801攻击后观察准确51812/source/target正HP、短投影0x200重复拒绝、3秒节流及再次触发、无派生递归、临时根及子场到期。
- 经真实完整profile重建撤销专精，已生效rider不被刷新、到原期限清理，后续普通51804仍可用且不再获得rider。

进阶party的51804故障点增加当前四根准确本人/SourceKey检查；随后立刻独立发送一次真实51802作为fresh事件攻击，保存 `dual-self-event-chain.json`。只接受同一51845生效期限内、准确本人/原目标、实际父命中之后的51812：支持其实际S8941或S45144公共出口。真正childMiss沿现有格式分别解码，保存为执行证明而非正HP；无包、非HP零值、未知零向量、他人包和旧准备窗口均不当成成功。该新增实际请求使最终party请求数较旧矩阵多1，按真实receipts计数。

作者已完成当前来源导出、源检查及 `git diff --check`；生产源码freeze清单为 `work/tmp/four-profession-self-event-rider-source-manifest.json`。主任务统一生产增量构建0警告0错误、6文件reuse通过，分别保留 `work/tmp/four-profession-final-self-event-production-build.log`、`four-profession-final-self-event-reuse.log`。测试首次CS0411由共享能力用例的uint key常量类型引起，改用11804u后测试编译通过；首次日志 `four-profession-final-self-event-test-build.log` 与后续fixed/qualified日志保留。

首次事件focused在11042测试断言停止，`work/tmp/four-profession-final-self-event-repro.log`保留原失败。11042的当前普通slot2=2182、slot3=2214没有已登记消费者，不能把相同事件头支持说成整根Gaps0。修正测试仍对51845要求完整Gaps0/trigger2/1999；11042打印并保留完整诊断，仅使用保留原始事件头的局部空执行宏view检查0x1200/0x200资格，未知flags负例仍使用51845真实原宏。该修正没有更改生产以适配无关样本。

最终测试增量构建0警告0错误，`work/tmp/four-profession-final-self-event-test-build-baseline-fixed.log`。修正后的 `--self-spell-event-rider-repro` 实际exit0，`work/tmp/four-profession-final-self-event-qualified-repro.log`记录上述四组全部通过：当前头资格/未知位拒绝、完整Dual右60同提案四根/回滚/负例、准确51812真实HP/频率/到期/不递归、真实撤源后的授予/刷新和旧期限边界。11042完整诊断实际保留为 `slot2: command-2182-consumer-unavailable;slot3: command-2214-consumer-unavailable`；通过的是隔离事件头，不是它的完整玩法。

同一最终构建的 `--whip-mechanism-repro` 亦实际exit0，证据 `work/tmp/four-profession-final-self-capability-baseline-fixed-repro.log`：纯属性分类与64个当前定义/八个TargetMode1键的helper隔离、真实Dual右60主根与51806跟进、御神鞭121034来源有/无、0/1血能与toggle、自然End清理、普通攻击和已有burst对照均通过。64定义仅是helper能力隔离，不能说成同一角色同时拥有全部来源或全部玩法已经验收。首次共享Dual场景因缺Map同类movementSpeed基线拒绝的原失败仍保留；夹具按真实profile补同一Map入口基线后通过，没有改生产数值以迁就夹具。

原生fresh链不把包到达顺序当作业务执行顺序：公共effect/skill journal发布次序可不同。准确parent正命中、fresh请求、51845准确期限与source/target仍必须同时成立；业务post-hit先后由上述真实纯场景验证。部署前 `work/tmp/four-profession-final-self-event-predeploy-fleet.json` 发现的未决已定位为更早双手斧2943的真实释放回执在删角色后无法确认；2945/NaturalReward准备冲突只是保留的早期线索。原服务凭原持久回执自然收口，公共回执修复纳入新构建，详见[回执修复报告](../services/cold-receipt-after-role-removal-20261017.md)，没有以重启替代根因处理。

本轮分类/事件与公共退休修复已完成统一部署。`work/tmp/four-profession-final-self-event-deployed-fleet.json`、`four-profession-final-self-event-deployed-dependency-hashes.json`、`four-profession-final-self-event-deployed-ports.json`及`four-profession-final-self-event-deployed-verify.log`核对Archive39048、Login40780、Game32360、Map35800、Gateway40116均Ready、鉴权正常、主DLL/可比依赖哈希一致、实际端口正确且未决为0。最新 `four-profession-final-retirement-test-build.log`为0警告0错误；本报告事件源码未变，前述实际exit0直接复用，没有为部署重跑已通过定向入口。

## 发布后原生精确正例与整轮边界

增强进阶四人批次的 `work/logs/20261017/four-profession-party-152057/dual-self-event-chain.json` 已实际闭合本报告链：双刀2951、51804准确接纳，零拒绝/失败/取消，本人51127、51804、51845、120512四根均以SourceKey458新增，时间约请求后1302.65–1302.69ms，原生剩余时长均296tenths。不是只有Buff计数或跳过51845后的主根成功。

同一来源活期内，后续fresh51802于主请求后约7.004秒发出，准确接纳且零拒绝/失败/取消；本人2951→原目标3221226303的S8941/51802正7837后，准确51812的S8941正29344（该请求后323.3613ms）及同来源/同目标S45144负HP均保留，记录Outcome=hit。同一新触发还覆盖另外两只实际47941目标的51812正结果。窗口总共享HP减少470572仅作窗口状态，不能全部归为51812或本体51802；本报告以准确skill/source/target的分项作为事件执行正例。当前收包次序并非业务先后的一般证明，公共post-hit顺序仍由纯场景另证。

驱动 `work/tmp/four-profession-final-self-event-party-right-driver.log`、console `four-profession-final-20261017-152057-party-right.log` 随后记录整轮在2951/51811处停止，`complete=False / released=True / casts=17`。因此本节仅确认已闭合的51804四根→51845→fresh51802/51812正例；17次前缀不能改写为四职业进阶整轮成功。后续51811问题与完整集中测试终态由主任务继续收口，已通过的本链不因此重复施跑。

本次只覆盖临时在线来源安装、实际命中与清理；没有据此验证该临时事件的持久化、断线或重连恢复。独立只读集成审查核对冻结manifest一致，确认0x200已有生命周期消费者、普通源与事件投影身份分离、parent同proposal原序绑定及派生深度门，没有新增运行验收。
