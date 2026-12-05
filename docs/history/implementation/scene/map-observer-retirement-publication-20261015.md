# Map 退休先停止观察，再完成已接纳发布

## 已确认缺陷

`hundred-v6` 的三个百人主窗口完成后，离线收尾暴露两类独立问题：测试进程并发查询超过其自身 PG 前台准入；以及 Map 已提交恢复结果在提前销毁 view 后无法闭合。本记录仅处理后者，不将其当作正常 EOF 噪音。

精确 Map 实例为 `e60ea415cd66499685f2b3b37d424d28`。其 stderr 记录角色2497、根 `e9db364ac57f4dc98a9639a4fe95d913` 的 `GameBusiness` Release 抛 `ObjectDisposedException`，安全分类 `publication-disposed`。实际栈为 `ZoneSceneRuntime.EnqueueCommittedResultAsync` → `MapRuntime.ReleaseActionAsync` → `MapCommonParticipantAdapter.ReleaseCoreAsync`。该原根没有成功释放，反复恢复不能算已完成。

旧链路为：

`CloseRouteCoreAsync / CaptureRetirementAsync` → `StopObserverAsync` → `View.StopForMenuExitAsync` → `DisposeAsync` → `BeginActorRetirementAsync` 等待既有 `RecoveryWork`。

恢复工作已完成共同安装，但其 Release 还需要原 view 的 HP/Buff 发布基线；view 此时已销毁，而 Map 原输出可能仍然打开。Release 在尝试实际输出前就抛错，无法触发现有真实连接失败处理，形成原根一直未闭合的循环。输入结束本身不等于输出已关闭。

## 公共修复

- `ZoneSceneRuntime.StopObservingAsync` 停止新的周期观察、停止刷新任务，保留原 view 的 HP/Buff 显示状态和共同完成发布入口。
- `MapRuntime.StopObserverAsync` 先停止该角色维护，再调用上述停止观察入口。不会自行清理已接纳业务、伪造完成或把原连接标为关闭。
- `BeginActorRetirementAsync` 继续等待原恢复、事件及相关共同结果。`RetireActorAsync` 在真实前置来源完成后，仍由原 `StopForMenuExitAsync` 执行最终 Dispose 和原角色快照捕获。
- 兼容宿主原 `StopForMenuExitAsync` 仍包含最终 Dispose；物理连接 flush、真实 EOF/输出失败和 Gateway 归属校验保持原入口。没有捕获 `ObjectDisposedException` 后返回成功。

原始已提交 root、版本、防重、HP/恢复次数、事务及来源归属均不改变。无关角色不参与该角色观察与退休等待。

## Game 停服次序的同类依赖环

另已确认旧 `GameApplication.DrainCoreAsync` 先等待两端 RPC drain，才启动 `mapBridge.DrainAsync`。若已接纳 `GameZoneBusiness` 等待原 Map Release，而释放需要原路由关闭发布权威，则 RPC drain 永远不能先完成，正常停服也无法到达真实路由关闭阶段。

公共入口现同时启动原 Map 路由退休与两端已接纳请求/回复排空，再等待三者实际完成；随后原 handler 排空、第二次 RPC 回复栅栏与 Stop 阶段的链路 Dispose 保留。没有提前销毁服务链路，也没有把请求已接纳当作完成。`FiveServicePublicFoundationTests.MapDrain.cs` 接现有 host lifecycle 组，断言路由关闭可解除原请求依赖，且两个实际回复前缀都完成后才报告 drain。

## 已运行实例恢复边界

源码修复不能使旧运行代码即时改变。已卡住的旧原根应沿原 Game/Gateway 的真实 peer-close / 正常 drain 通道，向同一绑定发起现有 `MapRouteClose`，真实关闭其发布权威，再由原共同根完成释放和最终保存。`CloseBoundRouteAsync` 对已保留 Closing 的真实 peer-close 仍先执行 `RetirePresentation`。不得直接清 PG owner、删除业务根或把未知状态算完成。

该 v6 旧代在管理 drain 中仍被上述前置 RPC 环阻挡，未发现一个现成管理命令能在不冒用 Game/Gateway 身份的情况下直接进入其 peer-close 业务入口。因此不能声称正常停服或最终保存全部成功；总负责人保留该代进程/构建/管理排空与保存前缀证据，后续异常代次处理另记。源码修复与旧代已恢复是两件事。

## 聚焦断言与状态

总负责人后续统一构建的 `focused-retirement-qualification-report.json` 中，真实 Map 4096 来源与停止观察 / 晚发布、恢复发布、宿主真实依赖排空、兼容菜单退出及效果 scope 五组通过；必要生产编译 0 警告 / 0 错误，修改文件复用检查通过。旧 v6 正常排空仍失败，按精确进程身份结束该测试代次并保留原 unsafe state / drain / PG 保存前缀，未清除实际 owner；随后仅清理已正常释放的 99 个角色，2497 保留。新构建实际集中结果见[本轮记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)，不将源码修复或聚焦通过冒充旧代已正常恢复。

新增 `MapRuntimeProductionRetirementTests.ObserverStop.cs`，接入既有真实 Map source/retirement 组：调用实际 `MapRuntime.StopObserverAsync`，确认周期 Refresh 不再发送、精确 player lease 仍存在、晚到的共同发布仍可使用原 view；随后真实 `RetireActorAsync` 完成后，旧 view 必须拒绝新增发布且不能发送帧。既有 Map source、RecoveryPublication、Buff 生命周期和兼容菜单退出组继续提供完成与顺序边界。

本模块仅修改源码、测试源码和执行修改文件静态检查；编译、聚焦验证及服务操作由总负责人统一执行。本记录不提前声明测试通过或旧实例已经恢复。
