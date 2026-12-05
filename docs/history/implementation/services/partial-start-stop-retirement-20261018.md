# 已结束启动失败与真实停服资源退役（2026-10-18）

本次真实更新中，Game/Map使用了未刷新依赖build pin的配置，双方认证拒绝。认证拒绝是正确的；本修复没有放宽build/实例/密钥身份校验。原管理drain已实际完成、未决为0后，Map的`startupPeer`仍保存已faulted的原认证任务，`StopCoreAsync`只接受取消异常，重新await时抛出原`ServiceRpcException`，导致实际资源清理之前Stop任务永久faulted，不能Quiesced。

Game的同类风险是原route watcher faulted时直接await会跳过所有清理；原runtime虽已有未决为0时接纳settled-fault的边界，但没有保留全部原异常。Game启动的Login/Map连接原`WhenAll`也未被应用保存。

## 公共修复与边界

`Impact.Service.Hosting.ServiceApplicationRetirement`区分producer终态观察与资源清理：

- `ObserveProducerAsync`始终await准确原任务真正结束，没有超时/IsCompleted成功捷径。只有该任务为Canceled且本应用停止token已取消时才接受预期取消；faulted保留`Task.Exception`，包括`WhenAll`全部原异常，交应用保存与日志记录。未完成任务仍阻止Stop完成。
- 每个`CleanupAsync`都实际调用并await对应清理，收集同步/异步/取消异常后继续后续独立清理。`RequireComplete`最终聚合所有实际清理错误，Stop保持faulted，不能把未清理资源转成正常Quiesced。
- Map在原准确actor/business drain门之后取消自己的producer lifetime、观察原startupPeer，再逐项退役runtime、两个RPC listener、配置、Game client、activity与认证材料。
- Game保存并观察原startupPeers，Login启动连接也归该应用lifetime；route watcher与kernel runtime使用同样的终态观察。原handler/mapBridge业务未决门及最终HP保存等待继续保留；资源退役包括两个listener、数据库运行设置、Login/Map client、authority与认证材料。authority清理和密钥清理分开，前者失败不会跳过后者。

主机生命周期协调器没有修改：只有真实Stop任务成功才进入Quiesced；cleanup失败、尚未结束任务、未决业务继续保持恢复/等待状态。没有重置已有faulted Stop缓存、伪造终态回复或改变运行服务。已在旧DLL上faulted的现场实例不能靠此次源码自动恢复，精确异常恢复授权与执行由总处理者另行处理。

## 必要检查

隔离构建根为`work/build/book-harp-staff-retirement/`，MapHost和GameHost必要增量编译均0警告、0错误。三个生产文件的`server:reuse:check -- --files ...`通过，限定`git diff --check`无错误。没有修改默认运行构建目录，没有启停或终止现场进程，没有接触真实持久身份或PG业务数据。

最小针对性测试源是`tests/Impact.Server.Tests/ServiceApplicationRetirementTests.cs`。只用已编译真实Shared.Hosting DLL与纯Task的独立`work/tmp/partial-start-retirement-probe/`入口执行，结果PASS，覆盖全部原启动异常保留、pending producer不提前清理、本lifetime取消、清理失败仍执行后续清理、末尾pending cleanup不提前成功、最终完整错误聚合。它不启动服务、不访问数据库、不生成账号或夹具。没有编译或运行完整测试项目/套件。

probe首次编译的测试源相对路径多一个父级，修正后编译成功；`dotnet run`启动阶段又按默认输出路径查找可执行文件，改用隔离输出DLL直接执行通过。这两次是诊断入口路径问题，不是测试断言失败；原工具输出保留在本任务执行记录。

源码检查与纯Task测试不证明已部署，也不替代一次真实错误启动后正常drain/quiesce的集中验证。后续须记录准确原启动失败、原drain终态、全部资源实际退役与最终Quiesced，而非仅看进程退出或端口关闭。
