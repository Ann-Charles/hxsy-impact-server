# Map 快照与共同预约捕获收窄

本记录承接[公共调度及 Map 排队优化](five-service-scheduling-map-latency-20261015.md)后续百人集中测试。本次只记录源码中可以确认的重复构造及公共修复；最终构建、运行部署、百人 p95 和阶段耗时由集中测试主记录汇总。这里没有独立编译、测试或操作服务，也不能据源码复杂度宣称运行延迟已达标。

## 已确认调用链

`MapRuntime.HandleNativeInputAsync(15433)` 在角色完成当前客户端初始化后启动 `ZoneSceneRuntime.StartAsync`。每个观察者有独立 `PeriodicTimer`，周期为场景 `TickMilliseconds`；定时及 keeping 唤醒进入 `RefreshAsync → SharedSceneInstance.TrySnapshot → CreateSnapshot`。现代 Map 的 `UseScheduledSnapshots` 已阻止这些读取隐式推进 AI/效果时钟，但每次读取仍在世界 gate 内构造全景 actor、日志、Buff、属性、职业等快照。

`ReadProfessionResources` 原来对 `combatEffectRuntimes × 玩家` 遍历，对每对组合调用 `ProfessionResource`。正常玩家施法适配通过相同资料与策略 key 共享同一场景 runtime，因此不能把百人直接等同于一百个 runtime；源码复杂度为 `R × P`，实际 R 须按运行采样确认。场景已有准确 incarnation→runtime 的 `combatEffectOwners`，无需遍历无归属组合。

`CurrentCombatBuffSnapshot` 原来对每个 native Buff binding 调用一次 `runtime.Snapshot(owner).SingleOrDefault`；`CandidateCombatEffectLifecycle.Snapshot` 每次都排序并复制该 owner 的全部实例。同 owner 多 Buff 时会重复排序、复制和线性查找。共同预约 `TryReserveMapAction` 原来还会为最多 128 个真实参与者构造全图 Buff、属性及两份全图 owner 集合，随后才按参与者过滤。

## 公共修复

- 职业读取按现有准确 `combatEffectOwners` 归属一次分组，只调用实际绑定 runtime。分组保留原 actor 顺序，最终仍按原 runtime 遍历顺序输出；不增加第二份可变职业权威。
- Buff 公共读取在同一世界 gate、同一场景 elapsed 内，每个有 binding 的 owner 只捕获一次生命周期快照并建立 instance 索引。最终排序仍为 actor、effect、source key、instance。没有重复 binding 时不改变任何显示实例或期限判断。
- 抽出同一公共 Buff frame 与属性 override 读取，支持准确参与者集合。共同预约只捕获这些参与者，避免计算不相关角色的实例、属性和全图 owner 集合。仍先验证全部真实 incarnation、预约冲突、资源和效果保留，再原子安装 before-image；已有 `mapBeforeBuffs`、`mapBeforeAttributes` 的冻结图像优先于正在安装的活值。完成/失败释放及原根不变。
- 全景观察者仍使用同一公共读取器，保留原 owner 集合、冻结图像、期限和排序；没有按数值 ID、职业个例或来源名单放行。

## 为什么没有增加全景 version 缓存

`SharedSceneSnapshot.Version` 不是完整发布世代：场景 elapsed 可以推进而不增加 Version，部分职业状态、预约建立/释放、未公布新生物显隐、日志和效果期限可在独立共同操作阶段发生变化。只按 Version 缓存可能发布预约安装后的部分活值、迟报共同完成后的新值，或使用旧时间过滤到期效果。

若后续采用一次场景推进后共享不可变发布帧，需要明确所有可见变更的统一发布边界，同时涵盖 scheduled Dispatch 与角色操作的实际 Install/Release、入场/退休、before-image 和未公布出生切换。不能只在 Tick 换帧并忽略 Tick 间的共同完成，也不能把全景缓存用于需要读取实际预约内活值的业务资格。本次未引入这种缓存或调整时钟/发布契约。

## 修改与验证边界

修改文件为 `SharedScenePlayerProfession.cs`、`SharedSceneCombatBuffs.cs`、`SharedSceneCombatAttributes.cs`、`SharedSceneMapReservations.cs`。其中预约文件已有上一轮调度改动，本次只更换 Buff/属性捕获调用及对应读取，保留原改动。

本处理者执行这四个文件的 `git diff --check`，结果通过；没有编译、测试或部署。统一编译、修改文件复用检查与后续运行结果由主处理者记录。本次不修改资料库、字段字典、协议、共同决定、保存或重试根。

## 待集中测试

1. 多种 runtime、不同职业以及同 runtime 多玩家的职业资源快照与原输出顺序一致；不存在用旧 incarnation 或其他 runtime 的资源覆盖当前角色。
2. 同 owner 多 Buff、同 effect 多 caster/source、刷新、到期、删除、残留 binding、离场再入场：每帧实例与来源对应，开始/移除防重不变。
3. A、B 并行预约不同角色时，各自仅冻结真实参与者；A 安装但未共同 Release 期间全景仍显示 A 的 before-image，B 的已完成变更正常可见。共同 Release 后立即读取能看到新值，Abort 后保持原值。
4. 多参与者预约含玩家/生物、Buff 与属性同时改变，保证全部资格核对后一次安装；冻结前后图像、时钟保留、退休等待和未知恢复不变。
5. 相同百人矩阵对比 p95、Map CPU 及 Game 各共同阶段等待。此次已消除确定重复工作，仍需运行证据确认贡献；观察者全景构造和逐观察者差量/AOI 仍存在，不能据本次修改宣称全部排队已消失。
