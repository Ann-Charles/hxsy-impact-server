# 部分启动的取消与真实收尾

日期2026-10-18。由本次新手村至圣城更新中的实际故障触发。原始记录保留在 `work/logs/20261018/quest-holy-city-completion/fleet-start.log`、`start-failure-normal-stop.log`、`start-failure-status.json` 与对应服务实例日志。

## 原失败与等待闭环

Game实例 `fc3ceb9d-7fa3-47b5-9f7c-bef231af992f` 在组合内核期间因RMI注释schema错误启动失败；原错误和调用栈保留。Map实例 `e0082f44-f1d5-421c-b2cc-f1590060551a` 已建立内部监听，等待Game的初始配置，尚未Ready。Gateway未开放，更新前角色均已完成Confirmed释放。

旧 `ServiceLifecycleCoordinator` 用 `CancellationToken.None` 调用真正的应用StartAsync，启动期限只用于外围WaitAsync。超时不改变原任务，这是必要的诚实完成约束，但应用没有取消未完成启动的出口。正常排空先CloseAdmission再等待原starting；Map的CloseAdmission只关准入，配置重试只观察业务lifetime；这个lifetime要到已成功排空后的StopCore才取消。因此Game配置永不Ready时，Map永远不能结束原starting，排空不能进入实际Map.Drain，Stop也无法到达取消点。

本批旧实例的超时及异常恢复由实际部署记录负责；源码变更不可能补进已运行的旧二进制，不能把旧RecoveryRequired或异常退出改写成正常停服。

## 公共实现

- Lifecycle为真实启动保留独立startup CTS。主机启动期限或正常排空只对尚未结束的starting提出取消请求，仍等待原任务真正结束；既不替换任务，也不伪造Cancelled/Drained。期限注册在调用应用Start之前，覆盖同步初始化前缀。
- Map初始Game连接、配置读取及其重试使用startup token。配置快照构造的首读使用启动token；后续Reload明确使用原业务lifetime，不捕获一个以后会取消的启动期限。
- Game的初始Login/Map连接、Archive运行设置和内核就绪等待也接入同一启动token。长期LegacyGameComposition与WatchRoutes继续由业务lifetime拥有，取消启动观察不会丢弃它们；正常Stop仍等待其原任务与实际资源清理。
- 正常Active排空不取消已结束启动的token。真正排空成功后，直接完成路径与原迟到完成路径一致清理旧startup failure；原stderr、超时和管理操作证据继续保留。未结束的任务或未知业务仍保持RecoveryRequired。

## 最小复现与边界

新增独立 `HostStartupCancellation` 组，复用真实Lifecycle、真实Map初始配置重试、真实服务RPC和Map.Drain/Stop：Game配置持续返回尚未Ready；分别通过启动观察期限和正常down触发取消。刻意保留启动清理任务未结束时，排空必须仍未完成；释放后要求原starting确实取消、实际Map排空完成、真实RPC客户端ResourcesRetired，并保留终端回包前不得退出的边界。另验证Active正常排空不取消已结束启动的token。

该组不开放游戏Gateway、不创建账号/角色、不写PG、不清除owner，不扩为完整服务端回归。测试使用已有主机/RPC帮助入口与独立工作区临时状态；本批公共代理统一构建后独立执行 `--service-startup-cancellation`，已通过，记录 `work/logs/20261018/quest-holy-city-completion/service-startup-cancellation.log`。其中刻意制造的Game配置拒绝和启动观察TaskCanceled原文仍保留；它们是复现输入，不是新运行故障。该结果不证明整个服务端或旧实例曾正常停服。

四个生产文件轻静态检查通过，记录 `work/logs/20261018/quest-holy-city-completion/reuse-startup-cancellation.log`。本记录仅交付源码与最小验证设计；后续构建、部署和运行实例健康单独记录。
