# 五服务药剂恢复的共同发布出口

日期：2026-10-15。真实混合测试证据：`work/tmp/five-service-mixed-combat-20261015/fixed-probe-v5/`，夹具 `rg3afa9a4843cb`，角色 1986、1987。准确角色分工以该目录 roles JSON 为准。

## 确认的问题

普通药剂已被正常接纳，Map 日志有 `ItemRecovery` 效果 35001 的增加和到期，但真实协议测试收不到所要求的恢复表现，45 秒后超时。当前 S219 恢复布局仍是源 0、真实目标、实际恢复量、`0x8200`、动画 `FFFF`，总长 20 字节；原夹具匹配布局正确。

源码链条为 `GameEquipmentItemBusiness.AdvanceRecovery / Use → MapGameSceneChange.RecoveryTicks → Map InstallMapBusinessChange(CurrentHp)`。Game 已产生每个效果实际封顶后的 `RestoredHp`；现代 Map 未消费 `RecoveryTicks`，没有调用 `HealingPackets.HpRecovery`。旧兼容宿主的 `AdvanceRecoveryAsync` 有恢复发布，但不能代替五服务的真实出口。因此恢复 Buff 展示不能证明 HP 和表现已完整发布，旧超时也不能归因于 PG 争锁。

## 公共修复

- Map 仅在已有真实共同完成后的 `ReleaseActionAsync` 把固定恢复 ticks 交给公共场景发布入口；原根、原提案、共同完成和 Release 防重继续有效，不重新计算药剂或重做消费。
- `ZoneSceneRuntime.EnqueueCommittedResultAsync` 复用原 view gate 和单写者组，在同一准入组内按最终 HP 减已发送 HP同步，随后发送固定业务帧、实际 `RestoredHp` 对应的 S219 及公共恢复通知，再交已有 Buff 同步。恢复量为 0 不生成绿字；大恢复量沿原规则分为合法有符号范围。
- 完整组本地准入成功后才更新原 `sentPlayerHp`；下一次场景 Refresh 不再重复增加 HP。失败的本地准入保留原基线。名称解析和恢复帧构造在 view gate 外，SQL、持久化和 Socket 等待均不进入该 gate。
- 夹具等待前瓶的完整恢复持续时间与冷却两者较长值后再设置低 HP；新瓶收集发送后的真实 HP、槽位和表现，不再错误假设槽位必须先于 HP。仍要求精确消费和正 HP 与 S219 一致，未削弱验收条件。超时记录有界相关原帧、时序及已观察阶段，区分缺消费、缺 HP 与缺表现。

## 必要验证及边界

新增并登记聚焦 filter：`Map committed recovery publication and HP baseline`。其源码使用真实共享内存 HP 提交，检查 17→67 的单一 HP 与 S219、封顶后实际 33 的恢复量、本地准入拒绝后基线不提前推进、下一次 Refresh 不重复 HP、满血零恢复不伪造表现；不启动服务、不操作 PG。

本模块只做修改文件检查，没有运行构建、测试或服务操作。总负责人统一执行必要构建、该聚焦组和后续原生小规模 / 百人混合实测。原 v5 失败保留，不计入通过结果。真实客户端手感及异常掉电恢复不由此聚焦源码断言代替。
