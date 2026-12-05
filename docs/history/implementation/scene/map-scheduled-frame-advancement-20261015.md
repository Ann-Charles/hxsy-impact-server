# Map 场景按帧推进与退出跟进

本批是五服务 Map 的公共场景推进修复，不改变资产/Archive 持久化、协议或数值。当前业务仍依据 Impact 规范资料；没有使用 V15 或 AzerothCore 的协议、资源或数值。

## 已确认的问题

百人混合战斗第二批在主测试窗口前失败，证据保留于 `work/tmp/five-service-mixed-combat-20261015/hundred-v2/`，实际运行身份见该批 `runtime-build-before.json`。Map 的共享场景 `UpdateActors()` 没有统一的 scheduled guard。虽然部分现代读取跳过推进，六个战斗阶段和大量角色写入仍各自调用完整世界推进，重复执行全场效果、属性、AI、生成器等算法。`worldUpdateCount` 是场景累计计数在 Dispatch 前后的差值，也可能包含其间角色入口，不能把它误称为只有 Tick 自身的调用次数。

该批 Map 线程池积压先于输出截止超时、EOF，Gateway 对应输出处理耗时很短；不能用增加输出超时掩盖源端推进放大。该批未进入主计时窗口，不能作为百人主测试通过证据。

## 公共修复

- 现代 Map 在创建场景时选择 scheduled 模式。`UpdateActors()` 在该模式下统一读取当前已提交帧，不再推进世界；遗留组合宿主保留按需推进。
- `AdvanceScheduledFrame()` 在原 world gate 和资源回调不可重入保护下，唯一推进世界时间和原 `UpdateActorsCore` 各阶段。现代 Map 的实际 Tick 在 Fury、怪物技能、普攻、玩家普攻、玩家技能、召唤物阶段之前调用一次。原阶段顺序、实际伤害/效果提交、租约检查均保留。诊断新增 `advanceMs`。
- 首帧前角色入场、读写使用场景当前时间；首个真实 Tick 才推进到当前单调时间。当前帧产生的跟进、计时效果由后续真实帧推进，不再依赖某个角色入口偶然推进全场。
- EOF 可能发生在最后一次已提交子效果入队之后、下一 Tick 之前。退休沿原入口按确切 lease/owned summon 收口 attack、equipment、area child、已就绪 target replay、durable publication，只处理该角色关联的当前帧跟进，不推进时间/AI。每次 area 收口至多 256 个子项；仍待决的同角色工作在 Commands 外等待，旧租约或场景 fault 明确拒绝；不清 Unknown、不伪造已完成。
- 已冻结的自然死亡共同根和已产生的场景事件继续走原完成等待、固定前缀和完整退休捕获。未来 linked 脉冲仍按原退休契约撤除，不能算作已经承诺的长期结果。
- detach/unregister 立即按确切 incarnation 调用原 effect-owner 清理原语。否则同帧 A 退出后，公共 runtime 中残留 A 会使 B 的独立提案在严格 owner 校验处失败；不通过跳过校验解决。

完整世界推进复杂度从“每 Tick 各阶段与角色调用数乘全场算法”收口到每实际场景 Tick 一次原全场算法。角色实际操作、伤害阶段、退休关联队列仍各自消耗其必要成本；这不是无锁或零场景开销的承诺。退休筛选只在退出时发生，扫描有界队列，不在每次普通角色读取中复制全场快照。

## 本批验证

必要 `dotnet build tests/Impact.Server.Tests --no-restore` 成功，0 warning / 0 error。只执行以下三组，没有启动服务、操作 PG、部署或执行压力测试：

| 聚焦组 | 结果 | 核对内容 |
| --- | --- | --- |
| `Scheduled scene frame ownership, phase clock, deadlines and retirement` | PASS | 诊断开启，100 轮角色读写与六阶段调用只对应两次显式推进；首帧、受保护回调、伤害顺序、准确到期、EOF 子效果 A/B 隔离、退出/重入及 legacy 按需推进 |
| `Map runtime full source retirement with real admission and independent ticks` | PASS | 真实 MapRuntime 共同入场、4095+1 事件满载、A 待退休时 B 移动/实际 Tick、4096 完整后缀、HP/持久 Buff、退休回放和停服排空 |
| `Departed effect caster expiry, shared recipient clock and replacement incarnation` | PASS | 离场 effect-owner 清理后，存活接收方时钟及旧施法者/新 incarnation 隔离 |

实际 MapRuntime 聚焦日志的两个诊断桶分别包含 11、10 次 Tick，`worldUpdateCount` 的 average/maximum 均为 1。它只是该夹具的计数证据，不是百人性能对比。

新增测试最初把真实 58078 的 1.6 秒浮空结束与另一个 8 秒 NoMove Buff 到期混为一谈，已根据实际 `Instance.ExpiresAt` 分开验证：浮空到点只发一次终态，NoMove 按自己的确切截止释放，未添加一帧容差或修改生产到期算法。EOF 子效果测试暴露的已退 owner 残留属于真实缺陷，已按上述公共清理修复。

修改文件 `server:reuse:check`：11 个生产文件 PASS；`git diff --check` 无空白错误。日志与报告保留于 `work/tmp/five-service-mixed-combat-20261015/` 的 `build-scheduled-frame.log`、`focused-scheduled-frame.*`、`focused-scheduled-retirement.*`、`focused-scheduled-departed.*` 和 `reuse-scheduled-frame.log`。

## 待集中验证

后续由总负责人以本批完整生产构建重跑百人混合战斗，比较实际 Tick 的 `advanceMs/worldUpdateCount`、技能起手/伤害 p95、线程池积压、A/B 隔离、EOF 和最终保存。测试编译与三组聚焦通过不能替代该运行复验；本记录不宣称已部署或百人通过。
