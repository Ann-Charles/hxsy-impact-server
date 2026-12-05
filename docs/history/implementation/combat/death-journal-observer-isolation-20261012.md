# 死亡意图落盘与同场景观察者隔离

同日后续用户明确要求“改成内存接纳、后台保存”，当前源码已由[内存接纳方案](../quests/death-reward-memory-admission-20261012.md)替代：新死亡不写意图文件、不暂存终态等刷盘。本文保留为中间方案历史记录，以下实现与待测清单不代表当前源码。

2026-10-12，用户指出 DeathRewardDispatcher 的共享 flight 会让多个观察者同步等同一条 Flush(true)，ZoneSceneRuntime 又持有各自 updateGate，拖住刷新及相关输入。本批修复该等待链。只完成生产增量编译及修改文件轻量检查，功能、并发、故障及恢复验证均待集中测试；未部署。

## 已确认的源码问题

原 StageSceneDeaths 在 admissionGate 外写文件，但同一死亡的其他观察者把共享 Task 加入 waits，再 GetAwaiter().GetResult。RefreshAsync 在取得 updateGate 后同步调用 BeforeDeathPublication。因此“全局锁不包含文件 I/O”不能说明“同场景观察者不等落盘”。恢复/输入入口 AdvanceDeathRewardsAsync 也调用同一方法。

## 修复与职责

- StageSceneDeaths 只捕获死亡身份、归属、策略和时机、预留文件预算、去重并入队。128个有界在途意图、4个后台写入者执行原 SaveNewOrRead、序列化、Flush(true) 和原子文件替换。相同场景/死亡 incarnation/角色仍使用同一稳定 ID、一个 flight；观察者仅取得尚未落盘的死亡列表，不等待该 flight。策略来自已有不可变配置快照，不查 PG 或 Catalog。
- 写入失败保留原意图及预算，每秒后台重试，不把失败当成功，也不重新捕获策略、生成另一身份或依赖有限场景历史重新发现。正常关闭排空已接纳写入；关闭时仍失败则向生命周期调用者报告。文件预算与队列满仍明确背压，不无限接纳。
- 刷新继续同步自己玩家的 HP、位置/资源以及其他怪物状态。仅对应未落盘怪物的最终 HP0、致死普通/技能/效果结果与死亡标志暂缓；原生最终 HP→致死结果→死亡→延后移除顺序保留，没有把“异步入队”当死亡持久确认。
- 每个观察者保留有界终态能力及三类致死事件，原 incarnation 精确核对。其他事件游标正常前进，落盘后独立释放暂存事件，不回退游标重播无关攻击。原场景终态历史被裁剪时仍可完成该既有视野的死亡发布；新观察者不生成尸体，AOI离开不强制继续观看旧死亡。临时怪物呈现已退休时不再因强取原布置呈现抛错。视野释放清空暂存。
- ComposeStaged 只合成已经落盘的意图。HasStaged 同时计入待写 flight，恢复/输入调度不会因尚未落盘误走同步备用奖励入口。并行落盘完成次序不能改变同一角色结算次序，后完成/待写的较早来源只约束该角色的奖励合成，不占观察者门。
- 退出 DrainDeathRewardsAsync 在操作门和视野门之外等待该角色在途意图，再沿已有奖励/资产完成入口排空。来源子日志、固定抽选、数据库回执防重、任务严格完成及普通奖励预览机制保持原职责；没有新增数据库连接、DDL或独立奖励权威。

生产范围：Persistence/DeathRewardDispatcher.cs；Hosting/ZoneSceneRuntime.cs、新增 ZoneSceneRuntime.DeathPublication.cs、ZoneSession.DeathRewards.cs。原 ZoneSession 的 BeforeDeathPublication 接线继续调用同一 Dispatcher，回调现在返回待写死亡集合；这是内部接口变更，没有改客户端线格式、静态资料或协议映射。未做 IDA。

## 待集中测试

已在原 DeathRewardDispatcherTests 与 ZoneSceneRuntimeTests 注册场景，未编译或运行测试项目：

1. 人为阻塞一个日志写入，8个同死亡观察者仍返回、只写一次；另一个写入者继续保存其他死亡；未落盘来源不能合成或进入同步备用入口，同角色次序保留，释放后排空。
2. 两个同场景 TCP 观察者在相同死亡待写时持续刷新；无关玩家 HP 与视野输入继续，怪物终态不提前发送，落盘放行后 HP先于死亡标志且不重播。
3. 普攻、目标技能、效果的致死事件分别暂存；无关事件正常前进，跨场景/源租约与 incarnation 不串用；场景历史裁剪、临时呈现退休、AOI离开与新视野。
4. 日志失败/后续成功、满预算、关闭时持续失败和正常退出排空；固定随机结果、普通奖励预览与任务事务恢复、防重及角色负责人切换。

相关 PG Dispatcher 测试入口已改用当前 BusinessRuntimeSettings 选择的开发库；使用新测试账号/角色与按角色区分的场景实例，地面数量断言仅覆盖该实例。没有新建GUID测试schema、导入空库或删除整个schema，不触碰现有账号的slot0。开发数据验证尚未执行。其他历史 PG 测试包装器不在本批适配范围，不能直接以宽 Task 绕回旧创建/删除测试schema流程。

## 实际检查与边界

`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore` 增量编译0警告、0错误；修改的4个生产文件 `server:reuse:check -- --files ...` 通过。日志 `work/tmp/death-publication-build-final-20261012.log`。没有编译测试项目、跑模块回归/联测/故障注入、访问PG开发数据、备份、迁移或重启服务。

仍有角色自己的 Submit/Resolve 日志接纳与奖励顺序等待，本批不把它们改成整体异步，也不宣称全服工作池、容量竞争或所有业务 I/O 已隔离。一个已经获准入但尚未落盘的死亡仍只在内存中；对应终态通知与奖励未据此确认，异常退出不能宣称这个窗口已具备磁盘恢复保障。实际多人性能、停止/恢复和客户端显示尚待集中测试/实机观察。前批已通过结果继续保留，但不能当作本批新增路径通过的证据。
