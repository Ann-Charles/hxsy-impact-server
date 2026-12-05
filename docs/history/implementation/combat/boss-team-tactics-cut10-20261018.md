# CUT10 双队 Boss 战术与观测时序修正

2026-10-18。本轮只修改真实持久身份的原生测试执行器，不改变生产 Boss 数值、攻击概率、冷却、仇恨、角色属性或源神规则。C10 生产 Core 仍为 `AA8039E357DB7849A34DCFB8F37786AD724B65C25029ADCA918100C85AC0D084`。

## 实际问题和处理

- A43680 首胜的51705被 CastGate 拒绝。前一次51703接纳迟到，动作在固定4500ms窗口结束后24.2184ms才到达，后续输入距它仅27.2527ms。暂停治疗改用当前模型的准备、完整hit/end、独立全局门与实际原生接纳/动作推进；只延长原请求观察，不重发。缺少动作或时序定义保持未完成，阻止同一施法者继续猜发治疗。
- B43680 第一轮圣剑实际死亡。独审确认本场Boss是全部有源伤害的来源，圣剑本人HP账为44867+13184−58051=0；末次58046显示7883，实际剩余219扣至0。没有重置HP或宣称胜利。后续按五人的真实原生MaxHP选取前排，其他成员顺序保留：A仍是剑盾66331，B由圣剑44867改为镰刀81634。这是本地队伍策略，不是职业数值裁定。
- 串行源神独立施法可能等待完整自然冷却。此前这些空档没有治疗调度。现在仅在已停止普攻/选敌的间隔、下一次独立输入之前，若活人HP低于65%，安排最多10秒的真实职业恢复观察；持续消耗同一个300秒战斗预算，不保证回血到65%。没有在尚未取得源神本次动作/结果的等待中插入停止输入。
- 按效果图的实际目标类别区分玩家、源神、敌方及未知。52513的亡灵恢复路径不再被用作玩家治疗资格；护盾仍可按友方自身辅助输入使用。已有玩家匿名正HP保留，但不独占归因给52513。普通轮转同样区分真正玩家恢复和友方护盾/源神辅助，不要求纯辅助技能先有受伤玩家。
- 多轮及多Boss间只允许最多90秒真实职业恢复，达到活人实际HP至少90%才开始下一场。它不延长每场战斗预算；不能复活死亡成员，也不新增/替换源神。
- 保留旧Boss，因此有明确隔离点时，每个角色原生入场后即通过普通Move/本人到达ACK去该点，再等待其余四人。六职业及圣剑专项也可用同一可选坐标隔离。这里只证明权威到达点，不声称验证了沿途行走路线。

## 构建、失败和验收边界

冻结执行器002为 `FF25E6F5E392B81BC08A12A7B01E737F0A944F71F0D7B4D7A49C0AEF0FC44E77`，必要测试项目增量构建0错误/0警告；它实际完成魔枪左三红和圣剑四形态专项。冻结003为 `C5700A83CF0C5276A8879AEC819E513AEA70F1A71C42EB0733D166808D920431`，同样编译通过，但新增冷却纯包复现的首个Staff断言失败：实际完整raw回退30100ms，等待器单次调度有30000ms上限。原失败在 `work/tmp/native-cooldown-cut10-wire003-repro.log` 保留，003未用于新的Boss战斗，修正与后续复现另记。

源文件SHA及完整构建出处分别保存在忽略的 `work/tmp/ten-profession-cut10-wire002-checkpoint.json`、`work/tmp/ten-profession-cut10-wire003-checkpoint.json`。以上源码和编译不构成B队胜利、多Boss或稳定性通过。所有真实同代Committed/Confirmed、准确源神身份、每人每宠贡献、完整阶段、双受击及原生Boss死亡门继续保留。

冻结004已沿相同生产Core完成必要tests增量构建，0错误/0警告、6.8秒，日志 `work/tmp/ten-profession-native010-harness004-build.log`；冻结清单为 `work/tmp/ten-profession-cut10-wire004-checkpoint.json`，Test SHA256 `73CC49CBC95AA5664ADBA02DDEFB459E81458524E41F951B9F6258AEADFCBDD3`、Core仍为上述 `AA8039E357DB7849A34DCFB8F37786AD724B65C25029ADCA918100C85AC0D084`。修订仅纠正纯包复现对30秒单次调度上限的断言，保留完整30100ms冷却；003的失败原件保留。随后定向 `--native-cooldown-observer-repro` 实际PASS，日志 `work/tmp/native-cooldown-cut10-wire004-repro.log` SHA256 `D806D6C0143EC67046771B1367207287C11E40685976CF03AABDB1D76B8672FC`。本人唯一S16863出口、同组最终CD、一次消费与S3857边界详见[冷却观察器实现记录](native-own-action-cooldown-observer-20261018.md#冻结004必要验证)。该结果只证明构建及无DB/无socket最小包/任务时钟路径，不证明B队或其它Boss战斗通过。

冻结005又完成必要tests增量构建0错误/0警告、5.85秒，`work/tmp/ten-profession-cut10-wire005-checkpoint.json` 记录Test SHA256 `798479112B7C719BE71446D1A30233AAF92D3101D0552D70D6BE2FFACF77B1CA`，Core仍AA8。它修正B002实际58040第三cast中镰刀本人负HP比action早1.0883ms而被排除的问题，保持原hit±500ms及准确本人正结果/负HP，并新增前次同技能End+500与下次action边界；暂停尾窗只完成原截止前已起手的动作，不由截止后新cast续期。共享timed新阶段另需同观察者、保守越阈值边界后的真实S50740配对。根负责人以未改写B0023538原帧执行 `--boss-native-area-observer-repro` 实际PASS，三cast57/58/59受击严格0/1/2，原双Miss未升级；日志 `work/tmp/boss-area-cut10-wire005-repro.log` SHA256 `E620BAB5BF15C8DDAEC97526037062348ED109B31F7149F54936DE2DDE1D9E5E`。原B002仍exit1、五人正常释放，003原失败也继续保留；回放不是新实战或Boss胜利。原包、源码审查与仅Area回放的准确范围见[005独审](../../validation/boss-b43680-cut10-002-area-replay005-independent-audit-20261018.md)。
