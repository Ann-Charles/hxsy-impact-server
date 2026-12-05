# 五服务管理器原进程退出观察的最小修复

2026-10-17，四职业集中协议测试期间部署异常的独立管理器修复。范围仅`Impact.Service.Manager`及专属短命子进程验证；没有读取业务库、调用五服务控制端点、启停五服务、部署或新增live测试。

## 原始失败与证据边界

`work/tmp/four-profession-repair-deploy.log`中Gateway/Login/Game/Map均已完成原始drain，Map先输出`stopped=true/forced=false`，随后manager只记录`InvalidOperationException`并保留原归属。根负责人核对旧Game PID27840、instance486ba2fb95a2446f828f6a7271753249已写`Stopped/SafelyStopped=true`；`four-profession-repair-stop-failure-fleet.json`也显示原Game/Map已不运行。后续同一`local_services.ps1 -Mode deploy`沿原停服流程恢复，见`four-profession-repair-deploy-resume.log`。旧Game stdout/stderr位于`work/logs/20261017/services/game/486ba2fb95a2446f828f6a7271753249/`，没有本次Host lifecycle失败或异常control retirement记录。

旧manager只在`OwnedProcess`执行`GetProcessById`及`StartTime`，未保留可用于退出观察的原生句柄；`QuiesceAsync`等待终止RPC及client释放之后，才调用`WaitForExitAsync`与`ExitCode`。本机`.NET 8.0.32`的Windows实现中，StartTime使用临时句柄；进程若先退出，WaitForExitAsync在无法启用退出事件时可以正常返回，而ExitCode的`EnsureState(Exited)`仍要求已经保留的进程句柄，因而存在`NoProcessHandle/InvalidOperationException`静态竞态。

当前原始失败没有保留message、stack或原退出码，无法唯一确认本次具体抛出点；安全Stopped也不能单独证明原进程退出码为0。Host在MarkStopped后才finally释放signals/lease/logs，此次没有日志证明这一路径发生Dispose故障。修复该明确静态竞态，不将候选归因为已证实的本次根因。

对应运行时主来源：[Process.cs v8.0.32](https://github.com/dotnet/runtime/blob/v8.0.32/src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.cs)的WaitForExitAsync/EnsureState，以及[Process.Windows.cs v8.0.32](https://github.com/dotnet/runtime/blob/v8.0.32/src/libraries/System.Diagnostics.Process/src/System/Diagnostics/Process.Windows.cs)的StartTimeCore/GetProcessTimes/GetProcessHandle。

## 修复与拒绝边界

`OpenOriginalProcess`在成功取得当前PID后先固定`Process.SafeHandle`，再通过同一原进程句柄读取并校验StartTime，最后才允许Quiesce RPC、WaitForExitAsync及ExitCode观察。句柄无效、权限失败、获取期间退出或StartTime不匹配继续抛出并释放本次观察包装，不能凭旧PID、缓存StartTime或Stopped文本继续。PID已不存在时仍走原来的安全停止/进程lease检查。服务Kind/Deployment/Instance和原drain请求根检查保持原样。

`RequireNormalProcessExitAsync`读取准确原进程的真实退出码，非0明确拒绝并保留数值。Quiesced共同完成、真实退出码、原身份及`SafelyStopped=true`各门保持原样，没有把任一异常转为成功，也没有增加强停或业务库回退。

管理器在已验证workspace之后的失败会写入忽略目录`work/logs/yyyyMMdd/service-manager/failure-*.json`。记录manager PID、受控action/role、真实异常类型/HResult/调用栈；manager当前受控固定错误与Process框架进程错误保留message，配置/JSON/远端transport及其inner异常文本明确省略。不会序列化配置、原始参数、异常Data或凭据。控制台继续给出类型和安全日志路径；日志写入失败仍返回原失败，不影响停止判定。

## 最小验证

新增独立`tests/Impact.Service.Manager.Tests/`，仅引用Manager及其控制契约依赖，不经过服务端庞大测试前置。创建并释放本测试自己的短命dotnet子进程，运行：

- 正常退出0，在退出前进入公共等待：通过，准确退出码0。
- 非零退出37：通过，公共正常退出检查明确抛出，原退出码仍为37。
- 进程先完成退出，再进入公共等待，分别验证0与37：通过，保留句柄可读取准确原退出码，37仍拒绝。
- 相同PID配错误StartTime：通过，拒绝且不停止子进程。
- 本地非零失败message包含真实数值；模拟远端与inner异常含测试凭据时，忽略日志保留真实类型/调用栈而不含测试凭据：通过。

隔离构建根`work/build/manager-process-observation/`，日志`work/tmp/manager-process-observation-build.log`为0警告0错误；执行日志`work/tmp/manager-process-observation.log`为PASS。命令：

```powershell
dotnet build tests/Impact.Service.Manager.Tests/Impact.Service.Manager.Tests.csproj -p:HxsyBuildRoot=F:/AI/hxsy/work/build/manager-process-observation/
dotnet work/build/manager-process-observation/Impact.Service.Manager.Tests/bin/Debug/net8.0/Impact.Service.Manager.Tests.dll
```

`git diff --check`通过。`server:reuse:check --files`明确拒绝`src/tools/`路径（Not a server source），因此不记为该检查通过；本批没有server生产源码修改。Manager完整产物已在`work/build/manager-process-observation/Impact.Service.Manager/bin/Debug/net8.0/`构建，可由总负责人复用到管理器工具目录，无需重编五个宿主。本次未替换正在使用的管理器文件，修复后的真实五服务停服仍待后续正常部署场景观察。
