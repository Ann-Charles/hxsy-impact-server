# 登录器准备脚本报错与诊断修复（2026-10-13）

## 已确认与证据边界

用户08:57–08:58三次启动均得到泛化的本地准备失败。当前登录器来自2026-10-10构建，源码调用Windows PowerShell5；服务端脚本已在后续更新。服务PID29984仍在运行，当前health ready，stderr无启动异常；直接执行local_server.ps1 -Mode start成功，不需重启或更新服务端。

旧登录器针对服务启动关闭了stdout/stderr捕获，原三次失败没有保存脚本原因，因此不能把某项环境问题宣称为已确认根因。同日GM记录了Windows PowerShell5拒绝脚本而PowerShell7成功的问题，是本轮优先修复的宿主兼容风险。

## 修复

- 登录器优先选择已有PowerShell7（安装位置、当前用户捆绑运行时、PATH），无可用7时退回系统Windows PowerShell；不修改机器执行策略。
- 公共launcher_prepare.ps1接收受限脚本名及JSON参数字典，输出/错误落在work/logs/日期/launcher-prepare-*。启动服务时不等待长生命周期服务继承管道EOF；客户端准备仍返回原输出路径。
- 失败消息包含退出码及错误日志路径，避免再次只有泛化错误。脚本异常保存完整ErrorRecord；不传递账号密码到此准备入口。

## 本次结果

- 登录器必要编译0警告/0错误，修复完整产物位于work/build/launcher-startup-fix/bin/。
- 最小启动调用通过公共包装器+PowerShell7执行：退出0，记录已运行服务PID29984，无服务重启。日志work/logs/20261013/launcher-prepare-minimal-repro.out.log；health ready。
- 未执行测试项目、全量/业务回归，未改数据库、账号配置或客户端资源。
- 自动审批拒绝关闭并替换正在运行的登录器，操作未执行；旧窗口仍是旧版。用户关闭旧窗口后可直接打开work/build/launcher-startup-fix/bin/Impact.Launcher.exe使用修复版。不能记作已更新当前窗口。

## 待实机核对

从新登录器点击启动服务/登录；若仍失败，以新生成err日志定位实际原因。客户端已运行、路径错误、脚本异常及真正服务启动失败的提示分别核对；不因本次最小调用成功宣称原三次失败已复现或登录全链通过。


## 09:04实机日志定位与脚本修复

用户新日志`launcher-prepare-090357-472-af370e5871af401b89c53da993632bd6.err.log`明确报`local_server.ps1:141 A server port is occupied`；stdout含build成功和STEP=stop，却没有识别已有运行服务。当前状态记录PID29984、四个监听端口实际均属PID29984、health ready。这确认原错误是启动入口未识别既有健康服务，随后误触新启动并遇端口保护，不是服务端崩溃。

不同权限的登录器对Win32_Process可见性是原因候选，当前未在该登录器进程权限下读取CIM结果，不能当作已确认事实。上一阶段宿主策略仅为环境风险，不能再当本例的根因。

修复`local_server.ps1`的start分支：读取状态后、CIM归属识别与build之前，检查四个不同端口全部属于保存PID并且health ready，满足则只读复用已有服务退出0。其它模式的进程路径/创建时间检查、互斥、优雅退出与外部端口保护均保留。不是任意占端口便冒认服务，不执行停止或额外部署。

经同一launcher_prepare+PowerShell7最小调用验证退出0，日志`launcher-existing-server-fix.out.log`记录已有PID29984健康复用，无STEP=build/stop、错误日志为空；修改文件diff检查通过。脚本即时生效，修复版登录器不需重新编译或关闭，用户再次点击即可。未改数据库/客户端配置、未跑全量测试。实际登录后续客户端启动链仍以用户反馈为准。
