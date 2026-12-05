# 五服务管理器 Windows job 启动生命周期修复

2026-10-17，四职业协议集中测试期间的管理器定向修复。仅改Manager公共启动与专属自有子进程验证；没有启停、重启、部署五服务，没有调用业务库、清owner或新增live测试。默认工具目录未由本专项替换，后续运行更新由根负责人统一处理。

## 原始现场与恢复边界

`work/tmp/four-profession-final-command-storm-stop-failure-fleet.json`显示当前五实例均`running=false`，保存状态仍`Active/SafelyStopped=false`。对应实例为Archive328e2a3300f94d219c7b62c7a4e5433a、Login52226495d00d49fe90ed0dcaaafb8bfa、Gamea18282dd846c41f4902aba8497756776、Map5a32ace0d0fd47d99e86258716ff8b0e、Gateway5b8facdecf414401bf5998795b9f8438。它们属于115836–115837快照批次；不能使用此前旧summary PID替代准确实例。

安全诊断`work/logs/20261017/service-manager/failure-1216447654519-34a81f08e150452e80fd4848821c54a9.json`明确为`ConfirmAlreadyStopped`的`Previous shutdown is unresolved`，发生在新drain之前。旧journal为先前已完成实例，不能冒充这五个Active实例已正常停服。当前门正确保留了未知停止，不应放宽`SafelyStopped`、退出码或原drain根。

管理器已有`recover-crashed all --workspace F:/AI/hxsy`：先独占全部operation/runtime lease，确认全fleet原PID/StartTime身份进程均不在，再写准确原state hash与完整原状态的不可变crash-retirement。该入口不终止进程、不清owner，也不宣布易失结果已保存；Archive回执、原业务归属和恢复栅栏仍权威。本批无需另加恢复捷径，实际恢复/部署由根负责人执行。

## 当前证据与归因限制

只读Windows API查询确认本次exec进程在job中，其当前job的ExtendedLimitInformation为`LimitFlags=0x2800`，包含`KILL_ON_JOB_CLOSE=0x2000`与`BREAKAWAY_OK=0x800`。根负责人随后启动的新五服务亦均`IsProcessInJob(any)=true`；这一查询只证明属于某job，不能据此断言它们属于同一个job。原五服务已消失，未取得原退出码或准确job关闭事件。19:55之后Application Error/.NET Runtime记录仅发现本批精确测试程序的未处理断言，未发现对应旧五个host的异常事件；这不等同系统已证明没有其它终止来源。

公共`StartAsync`原用`Process.Start`、`UseShellExecute=false/CreateNoWindow=true`。无窗口没有脱离上级job的语义；五服务同时消失而未写正常Stopped，与工具job关闭候选相符。当前现场尚不能唯一确认共同消失原因。Microsoft的[进程创建标志](https://learn.microsoft.com/en-us/windows/win32/procthread/process-creation-flags)与[job生命周期](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)说明了显式breakaway及关闭job的约束。

## 公共启动修复

新增`ServiceManagerCommand.ProcessStart.cs`，只替换`StartAsync`中服务进程创建入口。Windows使用`CreateProcessW`显式组合`CREATE_BREAKAWAY_FROM_JOB | CREATE_NO_WINDOW`，不继承上级管道/句柄；沿用准确dotnet executable、完整ArgumentList、工作目录与继承环境。参数按Windows标准转义，包含空串、空格、Unicode、引号和末尾反斜杠，拒绝NUL与过长命令。创建句柄在managed Process固定原句柄前持续保留，避免创建后PID重用。

Windows创建或breakaway权限失败明确返回真实Win32错误码，无静默继承job的后备启动；非Windows仍使用原Process.Start路径。没有改变原部署hash、运行Kind/Deployment/Instance、PID/StartTime、完整build、认证健康、实际gameplay admission、drain root、正常退出码和SafelyStopped门，也没有新增强停。

Windows允许嵌套job；breakaway会沿允许的链退出，遇到禁止breakaway的外层停止。因此不能以`IsProcessInJob(any)==false`概括成功，精确证明必须针对本次父job。[Nested Jobs官方说明](https://learn.microsoft.com/en-us/windows/win32/procthread/nested-jobs)是此边界依据。本机专项结果保留`any outer job=True`，不声称能绕过不允许脱离的系统外层job。

## 自有子进程最小验证

`tests/Impact.Service.Manager.Tests`补自有broker、精确kill-on-close job与限时子进程。仅本测试job会被关闭，所有自有子进程最多20秒自退；没有操作工具job或五服务job。

- 继承负对照：自有broker正常退出0后关闭精确job，继承子进程真实退出，未发release且未写normal-completion。此Windows终止的OS码实际为0，证明单凭0码不能替代安全停止门。
- 公共新入口：子进程不属于精确父job；broker正常退出和job关闭后子进程仍存活，收到release后写normal-completion并真实退出0。
- 准确参数/工作目录：空串、空格、Unicode、内嵌引号、反斜杠及带空格目录由子进程实际回读，逐值相等。
- 禁止breakaway反例：精确job只有kill-on-close、不允许breakaway，公共入口明确拒绝，未运行子进程、未fallback。
- 复用原进程观察专项：退出0/37、先退出再Wait、PID/StartTime错误身份、安全日志保留受控数值并省略远端凭据均通过。

初版检查曾错误要求job关闭退出码必须非0；实际Windows给0，已改用未release/未完成/关job真实退出的准确负对照。随后初版要求脱离所有job被本机嵌套外层job挡住；已按官方边界改为精确父job身份与真实存活证明。两次是夹具断言问题，不能改写成生产故障或修复后的live通过。

最终隔离增量构建0警告0错误，`work/tmp/manager-job-breakaway-build.log`；专项PASS见`work/tmp/manager-job-breakaway.log`。命令：

```powershell
dotnet build tests/Impact.Service.Manager.Tests/Impact.Service.Manager.Tests.csproj --no-restore -p:HxsyBuildRoot=F:/AI/hxsy/work/build/manager-process-observation/
dotnet work/build/manager-process-observation/Impact.Service.Manager.Tests/bin/Debug/net8.0/Impact.Service.Manager.Tests.dll
```

`git diff --check`通过。Manager完整产物在`work/build/manager-process-observation/Impact.Service.Manager/bin/Debug/net8.0/`，可由根负责人统一复用；不需要因该工具变更重编五宿主。未运行全量；server复用检查不接受tools/tests路径，记不适用。真实五服务新启动批次跨管理工具session生命周期的持续存活仍待后续运行观察，图形客户端表现未由本专项验收。
