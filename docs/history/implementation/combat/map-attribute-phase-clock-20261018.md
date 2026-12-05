# Map战斗属性提交时点与原根保留

2026-10-18，当前Impact规范资料和五服务源码。此修复不引入V15参考、不改变属性数值公式，也不扩大属性快照有效期。

## 实际故障

真实账号5537、角色2969「新村旅程083943」的第十八轮正常协议旅程中，任务3251前四次40329普攻/任务物品正常。最后C31053在`2026-10-18T10:36:39.7038435Z`对actor`0xC00001B2`触发`combat-attribute-snapshot-unavailable-or-expired`。原栈经过CombatDamageCalculator.ValidateFrame、ResolveMelee、SharedScenePlayerOrdinaryCombat和MapRuntime.Costs315。原生双向帧、功能事件及步骤在`work/logs/20261018/newbie-quest-journey/eighteenth/`；原Map日志在`work/logs/20261018/services/map/f33347fc961b4c0c815df7a6fbc8a891/`。

此处预检已经通过，纯Map分支的reservation.Install已标installed、CommitMapOrdinaryTrigger也已执行，随后计算抛错。该分支没有登记到可重放Game cost的actions字典，保留对象也没有完整的安装阶段游标。不存在可证明安全的现成Abort或Confirm入口；故障根必须保留为未知，不以普通断线伪报完成。第十八轮WaitReleased超时，没有生成虚假的after Confirmed记录。

## 公共修复

属性工厂此前以`timeProvider.GetUtcNow()`选择预编译过期帧，伤害计算却以`epochUtc+elapsed`这一Map已提交时点验证。资源回调在场景门之外执行；真实时间或独立Map线程可能在其间跨过Buff边界，而原参与者仍有保留。新帧的ValidFrom或旧帧的ValidUntil因此可能与实际计算时点不一致。

SharedSceneInstance及SharedSceneBuffAttributes的初始化、绑定、预览和最终属性选择统一消费Map已提交时点；普通攻击在原保留参与者内的准入和资源完成后的计算阶段刷新完整source工厂帧。有效期仍严格校验，诊断补充actor、generation、revision和at/from/until。既有归属、资源回调重入限制、共同完成和未知Install保留规则不变。

源码范围：

- `SharedSceneInstance.cs`
- `SharedSceneBuffAttributes.cs`
- `SharedScenePlayerOrdinaryCombat.cs`
- `CombatDamageCalculator.cs`

## 必要最小验证

私有构建build44为0警告/0错误，4个选中文件复用检查通过。`--ordinary-attribute-phase-repro`仅执行纯域内存时钟复现，使用规范40329目标定义；不创建账号、角色、PG夹具，不登录保留角色。两种场景均通过：

1. 资源处理跨过真实UTC过期边界，但Map尚未提交下一帧：取当前完整Map帧，原reservation真实Confirm并解除。
2. 资源处理期间由独立Map线程提交下一帧：过期贡献在新阶段移除，原reservation正常完成。

两种场景都继续拒绝直接拿过期旧帧计算；没有关闭ValidFrom/ValidUntil门。最终日志为`work/logs/20261018/newbie-ordinary-phase-repro5.log`。早期timeline键数、Buff来源桥接及同线程Map重入的测试输入失败，与共享在途编译失败均保留原日志；第三次复现日志误用了旧构建，明确不作为新结果。

上述是源码和实际故障的定向复现边界，尚不表示原生旅程已重跑通过。实际部署由总负责人统一进行；没有自行强停、清owner或修改数据库。

## 真实归属恢复入口

旧Game/Map/Gateway由总负责人按准确PID、实例和管理器证据异常退休，原`safelyStopped=false`保留；Login/Archive正常停止。旧未知Map根标crash-lost，不改为Abort/Complete。

`--newbie-expired-owner-recovery-prepare`从明确旧Game/Map退出证据验证两PID已退出及本人账号角色/旧Game UUID后，只读一次PG owner，生成不可覆盖的私有retirement记录。实际prepare得到旧epoch20、assetVersion389、savedSequence28、confirmedSequence28；不打印token。自然lease截止为`2026-10-18T10:56:10.844Z`。证据`work/logs/20261018/quest-holy-city-completion/newbie-retirement-private.json`，原管理器退出证明与原故障路径原样关联。此步骤未登录、未写PG。

独立执行入口`--newbie-expired-owner-recovery`必须再次验证准确旧owner/token/epoch/lease且自然过期，正常登录到实收S12767入场共同完成proof后立即Close，不发送C43672、Ready或玩法输入。新Claim必须来自不同Game实例且epoch严格增加；必须得到当前新epoch真实cold ReleaseOwner Confirm，普通旅程原有HasConfirmedArchiveRelease门才能通过。

父级build10完整部署和必要DDL后，独占恢复实际完成：原角色2969收到S12767，新Archive Claim使epoch20→21，随后立即正常Close，取得同epoch真实cold ReleaseOwner Confirm。没有发送Ready、玩法或GM输入，没有写PG owner或回退进度。`work/logs/20261018/newbie-quest-recovery/first/`保留before、claimed、完整双向帧及after Confirmed；命令日志为`work/logs/20261018/quest-holy-city-completion/newbie-owner-recovery1.log`。旧Map未知根继续保留crash-lost，未改写其Abort/Complete决定。普通旅程重跑仍待后续实际输入验证。
