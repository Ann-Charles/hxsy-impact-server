# 已发布 Effect owner 的不可变读取复用（2026-10-15）

## v5 实测边界

本轮只读分析选定 `hundred-v5/runtime-build-before.json` 中 Map 实例 `8fec84fd-d72e-4e72-b53e-38184a94c7d6`，没有混入旧代日志。`combat-baseline` 和 `combat-mixed` 两个主窗口完成，第三个窗口在实际 A 存档行锁后的准备步骤超时，未记录 begin。因此整体仍失败，不能把两个窗口的数据写成完整百人隔离验收。

| 已发射 Map Tick 桶 | baseline（72 次）mean / max ms | mixed（94 次）mean / max ms |
| --- | --- | --- |
| Tick 总计 | 110.71 / 526.98 | 101.26 / 698.44 |
| scheduled advance | 42.62 / 240.85 | 36.17 / 278.36 |
| 玩家技能 | 39.00 / 304.79 | 46.35 / 483.57 |
| 怪物技能 | 22.72 / 111.26 | 11.22 / 136.14 |
| Fury | 5.79 / 72.69 | 6.45 / 69.57 |

两窗 `worldUpdateCount` 均为 1。mixed 已发射 Tick 计时中，玩家技能占约45.8%，advance约35.7%，怪物技能约11.1%；这属于方法阶段的墙钟时间，包含锁等待、调度和 GC 暂停，不能冒充独占 CPU 百分比。scene NativeInput 排队最大1954.50ms，执行最大1999.01ms，仍有跨请求排队。

baseline 首末实际窗口内观测相隔11.383秒，GC Gen0/1/2增加1030/370/5；mixed相隔17.553秒，增加1444/530/7。Gen0分别约90.5和82.3次/秒，Map线程池队列观测峰值173和217。GC计数不是分配字节，也不是精确边界时刻采样。

mixed 客户端 skill-start n381 p95 1526.22ms，skill-damage n359 p95 2771.73ms，combat-move n393 p95 1205.18ms；合法拒绝/取消不进入伤害成功样本。实际起手到伤害结果 n378 的 p95为2209.25ms，其中资料明确的命中偏移为700ms，超出该偏移的p95仍为1509.25ms。

Map→Gateway `MapRouteOutput/Request` 实际写阶段均值0.082ms、最大6.58ms。当前日志支持秒级等待存在于更早的业务/执行调度阶段，不能把它归因于实际socket写入。没有可用 stack，也没有 Snapshot 或 Known/Control 内部独立计时，不能给这两项虚构实测占比。源码仍可确认两类重复工作：每view Snapshot构造全场actors/Buff/Attribute和两份owner集合；每个effect Work/提案重建所有owner的Known/Control字典。本批先消除后者的重复内容构造。

完整只读产物在 `work/tmp/five-service-mixed-combat-20261015/hundred-v5/partial-analysis.json`、`partial-analysis.md` 和 `hotspot-partial.json`。分析脚本修正了句末小数值解析，未运行新负载、服务、构建或数据库操作。

## 实现约束

`CandidateCombatEffectRuntime.Owner` 只有成功发布后才标记为 published；`PublishOwner`、`PublishWork` 统一处理注册、外部状态替换、职业资源替换、standalone执行与共同Commit。共同Commit在原业务回调成功后才 seal owner，失败不改变旧发布图。

只为 published owner 复用不可变 `Combine` 与 `ControlState` 结果。`Combine` 还要求其输入引用就是该生命周期当前的规范 `KnownState`；生命周期资格检查传入的临时子集继续完整计算，不可命中缓存。所有返回集合均为只读字典或 frozen 集合，新增 TypeStacks 只读包装，避免把原本新建的可变字典变成共享缓存。

`Owner.Fork` 不复制 published 标记或结果缓存。Work的已写owner、递归Apply/End/Reset、prepared父子分支和storage rebase覆盖owner都保留mutable路径，阶段内每次读取重新计算，不需要在每个命令内插入可能漏掉的缓存失效点。提交前的原阶段顺序、回滚、全图CAS、实际场景Known/Control验证、租约归属和防重保持原入口。

完整索引与基线/提案字典仍为O(N)；未写的已发布owner只复制只读结果引用，省去其内容字典、分组和集合的重复构造。实际发生修改的K个owner继续完整计算。这里不缩小全图资格范围，也不宣称消除了全部排队或GC。

## 后续两个窄读收口

v6仍实测到Map约386～480MB/s的进程分配和17%～25%的GC暂停墙钟占比；这是进程总量，不能归因到下述方法。源码确认并收口两处小范围重复：

- `TryEnsureCombatEffectOwners`原先为少量requested owner构建全体`RegisteredOwners`数组及HashSet，现在通过Runtime内部精确`ContainsOwner`读取现有索引。actual scene incarnation、runtime binding、Known/Control相等证明、新注册及同Actor旧incarnation拒绝均保持原入口。查询范围变小不表示放宽资格。
- `ForkPrepared`原先构造Work时以父图当前状态计算两个基线字典，再全部覆盖为父Work的原始基线。现在构造时直接一次复制原始基线索引和值引用。仍有完整独立字典、完整Keys、原始基线和全图CAS；mutable owner仍首写深复制。不得把父提案已改变的Known/Control当成子提案原基线。

没有取消`CreateProposal`对Work基线的独立复制，没有增加Work封存生命周期契约，没有缓存整帧或跨view SceneSnapshot。新增聚焦断言核对：精确incarnation查询；父提案修改B后，护盾子提案仍引用B旧Known基线；父提案修改A控制计数后，子提案仍以旧计数为基线、以新计数和护盾删除共同提交。此批只静态检查，未构建运行，交集中验证统一执行。

## 验证边界

后续两项窄读优化也在最终统一构建的 `focused-retirement-qualification-report.json` 效果 scope 组通过，包含准确 incarnation、Prepared 原始基线、父新控制状态与护盾共同提交断言。完整字典 / CAS 范围保留，未实施 Work 基线容器共享，也未缓存整 frame。

总负责人后续统一验证：`focused-published-cache-report.json` 中本组及另四个直接相关组全部通过，测试工程与生产方案编译均为 0 警告 / 0 错误；11 个修改生产文件复用检查通过。新构建已用于后续 `hundred-v6`，实际完整负载结果由[集中测试记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)维护，不以聚焦通过代替性能验收。

源码轻量静态检查通过，未构建或运行新增断言，交总负责人统一验证。既有聚焦组 `Effect executor owner-scoped publication, staged lazy attributes and exact registration` 新增：重复读取及基线/提案引用复用、返回集合不可修改、Work在同阶段变化后不读旧缓存、Reset临时移除parent后child的缺席条件、显式临时Known子集不命中或污染规范缓存、失败不影响live值、外部Known/Control替换重建读取结果。原COW、跨owner End、shield父子隔离、Clock和rebase断言继续保留。实际收益待后续同构建百人负载验证。
