# 周期Buff重复新增包修复（2026-10-12）

## 已确认故障

运行副本PID35916，角色17在19:02:49释放圣念激发52606爆发。
`work/logs/20261012/local-server-184516-803.out.log` 中，19:02:50.937到19:02:59.981，
每秒同时重发51169与51184的S17501；19:03:00.985正常移除，下一轮S28336清理。
两个相同图标的效果ID由该日志确认；不是仅凭截图推断。

当前 `CandidateCombatEffectClock.Complete` 按实际执行时刻重排下一次周期，
`Deadline`由下一次Due加剩余预算计算。正常场景调度偏移数毫秒时，
`CandidateCombatEffectRuntime.Advance`更新实例ExpiresAt，但不会改变AppliedAt，也没有新增／刷新注册。
`ZoneSceneRuntime.PublishCombatBuffsAsync`把ExpiresAt映射到显示状态，
旧 `BuffDisplayLifecycle.Prepare`用整条record相等比较，错误地把每次调度偏移识别成显示刷新。
用户看到图标的新增动画每秒重播，而实际宏并没有每秒重新注册整个Buff。

## 共用修复

显示状态新增明确的Periodic标记，由已经资格化的效果定义 `CandidatePeriodTenths > 0`提供。
仅对Combat来源、Scene时钟、前后均为有限周期状态，比较时不以调度Deadline变化触发S17501。
仍比较实例／演员身份、原生来源键、AppliedAt生成标记、层数、显示字段及期限类型。
真实再施加会改变AppliedAt，真实叠层会改变元数据，均正常发布。
永久／有限切换、非周期期限更新、来源迁移、到期及延迟UI清理保持共用出口。

显示基线仍接收最新完整状态；AOI重入或重连的新观察者从当前实际剩余期限开始倒计时。
已显示图标按首包自然倒计时，周期排期偏移不重播新增动画。
延迟执行可能使权威到期比首包显示倒计时稍晚，保留既有“不补发遗漏周期、按实际执行重排”的候选调度，
本批不以显示修复改变回血次数、预算、伤害、属性贡献或生命周期。
没有按51169／51184或圣剑技能ID加入生产例外；同类有限周期Buff统一适用。

## 验证

增量编译0警告／0错误，两个修改生产文件的 `server:reuse:check --files`通过。
两组功能定向验证：

- 公共Buff显示生命周期：连续每次7ms排期偏移不发新增、不消耗显示revision；真实生成更新与叠层仍发布，重入保留剩余时长，最终移除与延迟清理正常，非周期期限更新不被抑制。原有跨来源、时钟、租约与发送回滚断言保留。
- 当前Catalog圣念激发爆发链：每次1007ms推进，全部十次周期都不重复发送自身S17501，前三次确认HP增加，51169／51184最终正常S28356移除，重复施法再次新增正常。

定向入口 `uv run --frozen task server:periodic-buff-display:check`。
记录 `work/logs/20261012/periodic-buff-display-build2.log`、`periodic-buff-display-tests.log`、
`periodic-buff-display-expiry.log`；只检查本模块与直接影响链，未跑全量。

本批仅沿用当前Impact规范库、Catalog与已有协议证据，没有新增字段语义或执行IDA分析。
客户端样本SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
真实客户端不再闪烁的画面仍待更新后核对。

## 运行更新

19:10复用上述已验证完整构建与依赖，公共重启入口更新PID38640。
运行副本SHA-256 `86F682D83324657B574BF78D05D2AD79E5F54FBC68388F2E030F5109B02E2C92`，
完整复制校验相同，6545..6548均监听，health=`ready`，stderr为空。
运行日志 `work/logs/20261012/local-server-191015-284.out.log`。
未因部署重复编译／测试，未升级数据库或更换静态资料。
