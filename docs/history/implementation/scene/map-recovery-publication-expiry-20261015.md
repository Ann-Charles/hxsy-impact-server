# 已提交恢复结果跨越 Buff 显示到期点

本记录区分源码确定缺陷与 `hundred-v5` 的日志归因；不把未完成的第三窗口计为百人集中测试通过。

## 已确认的 v5 事实

- 证据目录：`work/tmp/five-service-mixed-combat-20261015/hundred-v5/`，前缀 `rgd94106005a36`，角色 2390～2489。精确进程与构建见该目录 `runtime-build-before.json`。
- A2390 的实际后台 writer 在 `2026-10-15T13:03:54.8557608Z` 被夹具 PG 行锁阻塞；战斗基线和普通混合窗口此前已完成，第三窗口未开始。
- 阻住第三窗口准备的长业务属于 **2394**：根 `3f8cec93c65a44db9946ed87854f4bf3`。精确 Game stdout 第 8521 行记录总耗时 `112527.4ms`，其中 `release=111389.6ms`、`capacityWaits=0`；Map stdout 第 11823 行确认其来源为 `RecoveryTick`。该根约在 `13:03:41.7Z` 开始，早于 A 的 PG 行锁。
- 同角色后续 GM HP 根 `068790bee9414c1a849642d3a310d679` 在 Map `BusinessTurn` 等待约 `99395.8ms`（Map stdout 第 11847 行），随后其 Game 共同操作耗时 `46.8ms`。A2390 同秒的业务耗时 `108.4ms`，不能把 2394 的等待说成 A 写锁阻塞全体。
- 这段期间 Map Tick 仍推进，其他角色业务仍有完成。`CommonRelease` 每秒约四次返回，单次 handler 通常仅数毫秒；Game 对可能执行过的失败保持原业务根恢复，长期耗时不是某一次 handler 持有全场锁 111 秒。
- Map 当前日志没有记录该 Release 首次异常的原文。2394 的物品恢复 Buff 35001 有初始显示，缺少与其他恢复角色对应的到期删除；这些事实与以下源码缺陷一致，但不能反向冒称旧运行已捕获确切异常类型。

## 已确认的公共源码缺陷与修复

调用链：`MapCommonParticipantAdapter.ReleaseCoreAsync` → `MapRuntime.ReleaseActionAsync` → `ZoneSceneRuntime.EnqueueCommittedResultAsync` → `BuffStatePublisher.EnqueueSynchronized` → `BuffDisplayLifecycle.Prepare`。

共同操作固定了已提交的 HP、恢复次数与 `ItemBuffs.ExpiresUtcMs`，而 Release 使用实际发布 UTC。若发布延迟跨过一个有限显示的到期点，旧代码仍把该图标当作活跃 desired 传入，严格生命周期会拒绝 `Render`。重试继续使用同一份过期 desired，直至输出关闭后跳过显示，形成同角色后续业务排队。

修复在统一的 typed `BuffStatePublisher.EnqueueItemRecovery` 入口转换所有物品恢复显示：使用同一发布时钟排除已到期图标，走已有移除与延迟清理协议。Map 共同结果统一使用此入口。`BuffDisplayLifecycle` 对错误活跃快照的严格 expired guard 保留；不修改已提交 HP、剩余次数、恢复状态、业务根、proof、事务或重试超时，也不重执行业务。

Adapter 对每个原根的首次 Release 失败记录角色、根、业务种类、异常类型及固定安全分类。日志不拼接任意异常文本、请求体、配置或 inner data；重试仍保留同一完成凭据。

普通购买、喝药与 GM 都会通过该角色自己的业务来源 FIFO：发生这种未闭合恢复结果时，同角色后续业务可能等待；这个缺陷不能归类为仅 GM 的正常严格持久化。无关角色继续独立推进。

## 验证与待集中点

总负责人后续统一构建并执行：`focused-published-cache-report.json` 中恢复发布、严格 Buff 生命周期与另三组直接相关断言全部通过；生产编译 0 警告 / 0 错误，修改文件复用检查通过。`hundred-v6` 的实际混合与行锁窗口结果由[集中测试记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)维护；旧 v5 精确异常缺失的证据边界保持。

已补 `MapRuntimeProductionRetirementTests.RecoveryExpiry.cs`，接入既有 **Map committed recovery publication and HP baseline** 组。使用公共场景 HP、真实 view 与 Buff 发布入口，覆盖有限图标先显示、固定恢复跨到期发布、首次本地发送失败、原固定结果重试、HP 在前、图标正常删除且不重复、原次数和到期值不变、后续刷新不再次增加 HP、既有延迟清理仅一次。

仅完成修改文件 `git diff --check`，未由本模块运行编译、测试、服务或数据库操作。总负责人统一进行必要编译、上述聚焦组、严格 Buff 生命周期组及后续混合窗口复验；运行结果另记，不提前宣布通过。
