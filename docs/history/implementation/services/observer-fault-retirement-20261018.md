# 场景展示观察故障与真实权威退休分离

## 触发证据

2026-10-18 四个真实持久账号组队协议运行 `four-profession-persistent-party-003`，最后实际施法为镰刀52508；未发52511、52513。账号、角色、库存和进度全部保留。该轮释放检查失败，Map及Gateway各保留1个未解决操作；不能据此声称四名角色均未释放。

该运行进程的Map日志位于 `work/logs/20261017/services/map/ecd2aff9613e487db81b99710d5eff7f/`，目录按启动时刻UTC登记。`stderr.log`记录的当前阻断调用链为：

`BuffDisplayLifecycle.Prepare:80` → `BuffStatePublisher.SynchronizeAsync` → `ZoneSceneRuntime.PublishCombatBuffsAsync` → `RefreshAsync` → `TickAsync` → `StopObservingAsync` → `MapRuntime.StopObserverAsync` → `MapRouteClose`。

第80行是native Buff身份冲突门。原RPC日志有异常类型及堆栈，没有具体actor/effect；同进程中外部2807客户端的早期协议记录不能据此归为本轮失败角色。具体冲突来源仍须独立运行证据确认，不把“在52508后出现”等同于52508的定义错误。

## 原阻断机制

展示Tick只处理取消、IO与Socket故障。其余异常令`ticking`永久faulted；停止观察和最终Dispose直接await同一task，再次抛出。`CloseRouteAsync`又保留该次失败的`route.Closing`任务，正常退出/排空重试不能改变原结果。

该进程的管理入口仅有配置读取/重载，没有观察器复位或退休覆盖入口。因此改源码不等于原进程已经正常释放；当前旧进程若必须异常恢复，必须如实记录crash retirement和最后真实Committed前缀，不能标为正常Saved、手动清owner或伪造Confirmed。

## 公共修复

`ZoneSceneRuntime.TickAsync`增加非OOM展示故障收口：记录确切观察者actor、lease、异常类型和堆栈，通过原`IGameConnection.Abort`终止失效展示连接，令观察任务自然结束。原连接的已接收FIFO仍由现有Map/Game通路完成；之后停止展示不会把展示异常当作永久退休否决。真实自然事件、成本、最终Map快照、Game共同完成及Archive提交/确认门全部继续执行。

`BuffDisplayLifecycle.Prepare`保留严格冲突裁定，在拒绝前记录安全的actor/incarnation/effect及provider/sourceKey/MultipleSources来源。没有改成任选一个图、放宽跨provider碰撞或臆造native来源。

`ZoneSceneRuntime.PublishCombatBuffs`另对同一可见Combat快照中符合该冲突门的组输出确切运行实例：观察者、owner、InstanceID、caster及incarnation、IsEventProjection、level、stack、applied/expiry ticks和原source key。诊断上限16组、每组32实例；不修改显示映射和业务实例。它用于下一轮真实身份运行定位，不能把静态ordinary/eventProjection重叠候选预先宣布为已确认原因。

这是展示任务生命周期修复和诊断补齐，不能代替实际Buff冲突业务根因修复。

## 崩溃后的合法真实身份恢复

`ArchiveFixedAssetExecutor.Owners.Load`在旧Game/token lease尚有效时返回Busy。旧进程确实停止、旧租约自然到期后，新的Game通过正常CharacterLoad取得新epoch，读取最后真实Committed版本；旧回执继续保留。随后以该真实账号原角色登录并正常断线，才会产生新epoch的真实ReleaseOwner及Confirmed。

过期租约不是Confirmed释放，离线准备代码不能将其视为已退休后修改数据；必要时应先用只读已有身份走原生登录/退出恢复，再执行原来带权威释放门的离线补给。

## 验证与边界

- 两个修改文件轻量复用检查通过：`work/tmp/four-profession-observer-retirement-reuse-20261018.log`。
- 本修复及完整实例诊断已完成必要增量编译并发布五服务，部署后健康、构建/依赖hash、端口核对通过；详细证据为`work/tmp/four-profession-observer-retirement-deployed-*`。旧进程真实异常停止、全舰`recover-crashed`登记和最后Committed边界按该批次保留，不能补称旧四角色正常Saved。
- 同四个持久账号随后通过`work/logs/20261018/four-profession-real-owner-recovery-001`重新原生登录，实际取得新epoch并正常关闭，当前epoch的真实Confirmed全部成立；未清owner、改写回执或删除真实数据。
- 限缩真实战斗`work/logs/20261018/four-profession-real-buff-diagnostic-001`完成33次顶层请求，`complete=true/released=true/retained=true`。跨过52508、52511、52513；52513对三个新生受伤宠物的两视图实际恢复分别为20771、20856、20876，S53742与S219强断言通过。四职业并发、各自无效目标/死亡拒绝、复活后释放、附近非队友排除与重入后技能均完成。
- 该限缩运行未出现具体Buff碰撞或observer故障，尚不能确认003具体冲突actor/effect或ordinary/eventProjection候选。末尾正常连接关闭时的短队列presentation-lost伴随真实释放成功，不是原碰撞复现；严格显示门及实例诊断继续保留。
- 未运行夹具、纯算法复现或数据库清理；更完整真实职业矩阵与最终舰队健康由总协调验证记录承接。
- 源码机制不保证旧进程的内存结果能够在crash后追补；只确认持久层真实提交的前缀，在线HP及未提交结果按既有异常恢复契约处理。
