# S002死亡Buff清理：场景时间基准修复与专项复现

2026-10-17，针对用户“先定位修复S002死亡Buff清理导致场景线程停止的问题”。本轮范围是公共死亡清理时间基准、原异常的最小复现及修复验证；没有继续技能打桩、运行全量测试、改PG/静态库或启停/更新服务。

## 根因与证据

[双刀原生协议探测](../../validation/dual-blade-native-skill-probe-20261017.md)的原Map实例`d9b206c4-cd20-4c09-8358-d6e6bc13aa9a`在S002死亡Buff清理中抛出：

```text
ArgumentException: A past-due finite addition needs its separately mapped native duration branch.
CombatEffectBuffNotifications.Prepare
SharedSceneInstance.PrepareCombatBuffPublication
SharedSceneInstance.ClearDeadCombatBuffAttributes
SharedSceneInstance.UpdateActorsCore
MapRuntime.Dispatch
```

已确认的公共缺陷是**死亡移除提案与通知准备使用不同时间基准**：

1. `UpdateActorsCore`先将场景`elapsed`推进到本帧，再执行死亡Buff清理，随后才推进各效果Runtime。
2. 旧死亡清理调用`PrepareRemoval(owner, ids)`，未传当前时刻。`PrepareRemovals`默认用`lastObservedTime`，即该Runtime上一次观察的时间。
3. `Cleanup`移除原实例时会执行原程序End命令，End生成的子效果以`work.Now`设置`AppliedAt/ExpiresAt`。它们可能已经早于当前场景时刻，特别是零时长/短时长效果。
4. 同一清理提案进入`PrepareCombatBuffPublication`后按本帧`elapsed`准备原生通知，有限新增的deadline已在过去，触发严格守卫。异常未能完成清理，最终停止相关场景线程。

这不是S8941伤害包、bit45或背击倍率问题，也不局限于双刀。需要修正提案产生时刻，不能将真正的过期新增改成永久Buff、延长已经存在的实例，或吞掉通知异常。

当前规范C_Enchant原值中，51354原第三槽7002指向52912、时长1个十分之一秒；现有编译器将7002投影到End，形状与此次短时长触发窗口相符。源记录为source42/row16094，52912为source42/row16895，原值留`current-enchant-rows.json`。**原事故日志未输出具体抛错的子效果实例，不能仅凭这一匹配断言52912是现场唯一实例。** 此处未修改既有宏阶段映射，不新增V15研究或将历史候选升级为当前官服事实。

## 公共修正与已有改动

检查时工作区已包含`SharedSceneBuffAttributes.ClearDeadCombatBuffAttributes`传入`elapsed`的修正，保留该在途改动；补充注释解释死亡清理先于Runtime时钟推进的顺序。本轮没有撤回或重复实现它，也没有覆盖该文件内其它有效变更。

修复后的调用为`runtime.PrepareRemoval(owner, ids, elapsed)`。End子图创建与通知准备使用同一个场景时点；实例归属/版本校验、准确来源移除、贡献回滚、共同提交和有限时长通知守卫保持原链。生产入口没有按地图/技能/效果ID增加例外，没有放宽`CombatEffectBuffNotifications.Prepare`。

## 最小复现与验证

新增`tests/Impact.Server.Tests/SceneDeathBuffCleanupTests.cs`，显式测试组：

```powershell
dotnet work/build/death-buff-cleanup/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll "Death Buff cleanup End children use the current scene frame" --report=work/exports/death-buff-cleanup-20261017/test-final.json
```

使用公共`SharedSceneInstance`、scheduled frame、真实效果Runtime/提案/通知、准确生物incarnation及47941模板的最小场景。程序为明确的合成机制夹具，不冒充完整C51354技能或当前实机测试。没有启动服务/数据库或添加测试业务协议。

六个场景为End发给施法者/死亡目标各三种持续时间：0、0.1秒、1秒。每例同时检查：

- **旧调用复现**：对同一Runtime准备未传时间的分离移除图，证明End子效果仍采用旧时刻，再以新帧时间准备通知，稳定得到原`past-due finite addition`异常。该旧图未提交，不临时反改共享源码，不破坏在途实现。
- **实际死亡链正例**：时钟跨越2秒，公共伤害产生死亡，经`AdvanceScheduledFrame`真实清理；没有相关效果故障，死亡拥有者退休。
- **时长与归属**：活施法者的有限子效果从死亡当前时刻开始、保留完整原生TTL且只授予一层；零时长不成为可见/长期实例；死亡目标的子图随准确拥有者退休。
- **后续场景**：下一帧仍推进、子效果正常到期，不重复授予；无关生物原Buff实例保持不变，继续接受公共战斗伤害。

结果：**selected=1 / passed=1 / failed=0，六例全部通过**。独立构建根`work/build/death-buff-cleanup/`编译0警告/0错误；生产修改文件`server:reuse:check --files SharedSceneBuffAttributes.cs`通过，未涉及字段确认或规范库写入。未扩大为全量/其它模块测试。

初次测试实现有回调参数类型错误，随后曾对已退休拥有者直接调用Snapshot造成夹具KeyNotFound；已修正为准确Caster来源选择和拥有者退休断言，原`build.log`/`run.log`保留。共用构建目录遇到其它测试进程占用依赖DLL，因此最终使用独立根构建和运行，只有`build-isolated.log`、`run-final.log`和`test-final.json`作为最终结果。UV默认cache/TEMP权限失败原记录保留；通过本进程work内cache/TEMP/TMP完成复用检查，未改系统策略或全局环境。

## 运行边界与文档

读取既有[御神鞭协议测试与恢复记录](../../validation/whip-native-47941-20261017.md)，确认另一轮已在用户明确授权异常恢复后部署这处公共修正。本轮没有重复构建发布、停止/启动服务或清恢复账本。

本轮只读管理快照`fleet-observed.jsonl`显示现有五服务均Ready。Map构建为`30133e11132b21ebcdd6540b9cbc576b55c01e5de0a3de4127035baa40e6a17e`；这属于当次运行观察及既有恢复成果，不将本轮合成机制用例说成新的跨进程/实机验收，也不抹掉双刀首轮中断和四项未测事实。

所有原始证据位于`work/exports/death-buff-cleanup-20261017/`。当前模块/状态改前完整版本位于`docs/history/snapshots/20261017/death-buff-cleanup/`。后续双刀有效技能复测、现场准确子实例归因和图形客户端表现仍按各自范围进行。
