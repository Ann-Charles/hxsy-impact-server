# 圣剑真实持按专项入口 2026-10-18

仅新增 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.HolyCharge.cs`，入口 `FiveServiceLiveProtocolTests.HolySwordCharge()`。本轮只完成源协议/公共机制核对及测试代码，按总负责人协调没有自行build、登录、PG写入、部署或运行；旧 `PlayerHolySwordHeldInputTests` 的夹具通过不作为这次真实身份原生结果。

真实对象固定读取六职业保留journal中的圣剑2967，不创建账号、夹具、虚构owner或临时登记。可选择已有60经验的左/右分支，通过既有原生专精入口切换并核对实际授予；不重置道路，释放后核对原道路与当前选择分支。每项用公共GM出生入口产生一个fresh47941高HP木桩，实际出生/HP/坐标另存；它不是机制Boss。全部木桩保留，不GM清怪、改HP或伤害，也不修改圣能/概率。

## 调用参数

必需：

- `HXSY_HOLY_CHARGE_SKILL`：实际登记且当前selector8、key1为单个合法burst的主技能。建议首批右分支52603；变体从当前资料读取，不能直接注册/请求隐藏burst。
- `HXSY_HOLY_CHARGE_MAP_LOG`：准确当前部署Map stdout，用于独立有界原片段、SHA及本人ClockFault保存。

可选：`HXSY_HOLY_CHARGE_BRANCH=0|1`（默认保留当前；首批可选1）、`HXSY_HOLY_CHARGE_EVIDENCE`、`HXSY_HOLY_CHARGE_MODES=direct,short,full,cancel`（默认全四项，允许明确单项补测；子集不能充当四项全过）。总负责人登记Program/Task并统一必要C10 tests build。

## 当前公共协议和预期

当前公共codec `CombatRequests` 已记录C59811的尾word bit0为DirectReleaseFlag1，当前C44639是空正文松开，S8034 mask4096为本人圣能。准备来自当前master原字段和实际模型；burst来自selector8/key1。`TrySelectHolySwordVariant` 的满圣能+flag0进入准备、`TryReleaseHolySwordPreparation` 的提前松开回退普通、完成才消费，以及实际移动取消都已有公共实现。这里只复用这些现行能力，不新增未知字段假设，不运行IDA，不把历史索引或旧单元测试当当前native验收。

每项先等真实S8034=1000和原生CD，再实际发送一次：

| 项 | 输入 | 必须观察的区别 |
| --- | --- | --- |
| direct | C59811 flag1 | 无准备条，普通主技能动作/完整cut/来源HP，圣能不降0 |
| short | flag0；实际S40994准备后25ms空C44639 | 准备后回普通主技能，无burst或真实取消；圣能仍1000。不能抄盾的350ms，圣剑常见准备仅3t |
| full | flag0；按当前准备期并等实际burst动作，随后晚松开 | 实际burst动作、唯一消费0帧与其近邻、晚松开无重复动作；自然再充能不冒充未消费 |
| cancel | flag0；准备后25ms发真实Move | 本人到达ACK和真实S63186；无普通/burst动作及新鲜目标结果/HP，圣能保留 |

动作完成观察使用实际Appearance模型的完整Motion hit/end、公共hit expansion和独立cast gate，并留本地发布余量；setup保存两种动作来源SHA、定义和原始准备。接收时间只用于有界关联，不声称等于服务端精确时钟或官服持按阈值。Burst实际动作ID不等于请求master，因此单独解析S16863/42606，不能只用主ID的`Actions=0`否认爆发。

## 证据和通过边界

每项保存请求、准备、keyup/移动时间、完整原帧、S8034过程、全部动作、准确来源/目标的主/子S8941及S45144实际HP、前后目标绝对HP。正伤项要求当前主执行cut齐全、有实际正伤、源标签结果/效果HP总和与目标窗口/绝对HP账一致；这仍不能把同源被动贡献冒充本体倍率。取消项要求新目标HP不变。真实Miss不重试，也不当伤害通过。

完整Map追加区间另存 `map-append.raw.log`；本人effect-clock错误会停止后续依赖项。角色正常Close并等待真实Confirmed，保留owner代/version、分支与道路；保存错误另外记录，不能为补证清owner或伪造成功。首批最终源SHA `1B89788ACCFDB3691F90966A8BB61AF2F660DFC7B5881F5B163E8FC50F5D5A84`，代码尚待根统一构建和真实执行。

单技能/单分支四项通过也不覆盖全部圣剑技能、所有专精/Road被动、图形客户端按住UI、跃击/落地动画、官服倍率、多目标、Boss或稳定性。当前normal/burst原始伤害定义和实际结果分别保存，比较倍率只属本地候选，不能消除随机、装备与道路事件影响。
