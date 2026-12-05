# 展示事件数组复用与本次视图索引

日期：2026-10-15。对应百人混合实测 `hundred-v3` 中世界推进次数已经归一、Map 输出仍出现本地调度积压的问题。本变更只减少公共展示读的重复复制和扫描，不把源码优化当作百人验收通过。

`SharedSceneInstance.TrySnapshot` 仍读取真实当前状态；八类事件队列通过同一个 `EventSnapshot<T>` 按各自事件序号复用不可变只读数组。追加事件及队列上限裁剪在同一个世界 turn 中推进该序号，下一次读取重新构造该队列的数组；旧观察者持有的数组保持不变。八类为怪物普攻、玩家普攻、玩家技能、效果伤害、Fury、生成器动作、怪物技能及世界效果。没有复用整场景 frame，也没有缓存当前角色 HP、Buff、属性或预约前影像。

`ZoneSceneRuntime.RefreshAsync` 仅对本次新快照建立 `ActorId` 查询索引；AOI 更新后只获取一次本次 `VisibleActors` 数组，并复用既有可见 ID 集合。循环中的重复 `Single / Any` 查找与 Buff 展示所有者查询改查本次索引。已发送成员仍由原 `sentPositions` 在本次逐组准入后维护；没有把候选可见集合当成已经发出的出生。权威技能资格、归属、事件实例确认及退休仍走原实时入口。

不缓存整 frame 的原因是共同协议发布分阶段：安装期间的公开快照必须继续提供预约前影像；同一角色私有完成组可能已经推进自己的 HP 发布基线；真正释放来源后才能公开新 HP、Buff 或出生。按 elapsed 或单一世界版本复用完整快照不能覆盖这些条件。本次保留这些既有边界，仅共享未变事件数组。

已补并登记聚焦 filter：`Map immutable event journals and fresh publication before-images`。源码断言包括：真实共享效果入口提交 2050 个世界展示事件、上限保留 2048 的裁剪失效、旧数组及其原生编码不被修改、未变化的其他七类事件数组继续复用、只读集合不可由观察者修改；真实预约安装 HP / Buff 后公开读取保留前影像，私有 HP 已准入时 Refresh 不回滚，释放后新读取显示真实 HP / Buff，且没有重发相同 HP。

本模块只做源码和修改文件检查，没有执行构建、测试、服务或数据库操作。总负责人统一必要构建、聚焦组及后续集中实测。当前没有可量化的优化占比；受压栈和阶段指标用于区分全图效果计算、公共 Monitor 争用及展示分配成本。

后续消除一处确定的重复字典构造：`CurrentCombatBuffFrames` 原先对每个有展示 binding 的 owner，将已缓存的生命周期 `Snapshot` 再转成 `Dictionary<Guid, Instance>`。现在生命周期提供只读 `TryGetInstance`，Runtime 的独立 `Observations` partial 按精确 owner incarnation 和 instance ID 查询当前不可变实例，展示逐 binding 读取。该查询不推进时钟、不创建全 owner 快照，不缓存整 frame；`selectedOwners`、`mapBeforeBuffs`、实际 owner lease、deadline 过滤及最终排序均保留。

这一批断言复用既有生命周期和前影组，无新增执行入口：生命周期组补精确读取、刷新、删除、分离 deadline 与旧实例不变；`Map immutable event journals and fresh publication before-images` 补已存在 Buff 的预约内刷新，确认 Runtime 当前实例已更新而公开读取仍为原前影，释放后再读取新 deadline，删除后不再出现。该批仅轻量修改文件检查，未构建、未运行；实际耗时占比没有单独测量，只能称消除了明确重复字典，不能称已证实主要性能热点。

总负责人后续统一构建的 `focused-published-cache-report.json` 已通过生命周期和展示前影两组，以及另三组相关断言；生产方案 0 警告 / 0 错误，修改文件复用检查通过。后续百人完整结果见[集中测试记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)，仍未取得该字典成本的独占测量。
