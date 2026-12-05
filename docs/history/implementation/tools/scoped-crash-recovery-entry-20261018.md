# 异常退出按角色登记的公共入口（2026-10-18）

## 问题与实际边界

用户报告：Archive正常停服要求先登记Game/Map的异常退出，但登记命令又要求Archive先停，形成互相等待。实际检查发现，管理器现有`RetireCrashedServices(workspace, kinds)`已支持按选定角色记录退出；`RequireArchiveDependenciesStopped`也已认可准确的crash-retired证据。公共Task仍硬编码`recover-crashed all`，GM正文仍要求全服进程消失，将在线Archive错误带入本次退出登记范围。

本次复用已有管理器能力，没有重写进程/租约检查或放开Archive最后正常停服的规则。最新只读运行采样保存在`work/tmp/crash-retirement-scope-20261018/fleet-before.json`，当时五服务均认证Ready，现场已恢复；本次没有再执行恢复登记、终止进程或重启服务。

此前安全诊断中`stop Archive`记录`Archive stops last, after game and scene finalization.`，以及选择仍在线服务进行异常登记时的`A selected service process is still alive; crash retirement is forbidden.`均保留原日志；本次没有把这些失败改写为正常退出。

## 修改与使用

`Taskfile.yml`的`services:recover:crashed`改为透传`CLI_ARGS`，与其它管理任务一致，必须明确选定单个角色或`all`。原本只有管理器直接调用可选角色，现在公共Task也能使用；没有新增角色列表语法或默认扩大范围。

当准确Game/Map进程已经退出时，分别登记：

```powershell
uv run --frozen task services:recover:crashed -- game
uv run --frozen task services:recover:crashed -- map
```

两次调用只检查各自选中的准确实例和管理/运行租约，未选中的Archive可保持在线处理持久回执，不需要先停。其余仍存活服务按现有正常停服流程处理，Archive最终停止。

`-- all`仍表示明确选中的全部五服务，只有它们均已退出时才可使用；不把选中的活进程跳过后虚报整组恢复，也不把活进程标记为异常退出。不传目标由管理器拒绝，不默认为全服。

已有公共安全门保持：核对服务类型/deployment、原PID及启动时间；取得选定目标的独占管理锁和实际运行租约；全部所选目标通过后才记录原instance/hash/状态，重复准确登记沿用现有证据。只保存crash-retired，不写SafelyStopped成功、不清owner、不伪造Committed/Confirmed、不删除或重做业务回执。Archive真实持久恢复及未决操作仍由原机制解析，不能将本入口当作任意资产恢复完成。

## 检查与待验证

仅运行Task的`--dry`展开检查，game、map、all三种目标均准确传入原管理器；没有实际调用登记命令。Task解析和修改文件的编码/冲突/格式、文档相对链接及改写前快照保真检查通过。日志在`work/tmp/crash-retirement-scope-20261018/task-{game,map,all}-dry-run.log`。

本次未修改C#、依赖或服务产物，复用已有管理器构建，未重复编译、编译测试工程、运行夹具/回归/压力或数据库探针。后续用户安排集中故障测试时，验证Archive在线、Game/Map已退出时的分角色登记及后续正常停服；选中目标仍活、PID变化、运行租约占用的拒绝；重复登记和原状态/hash变化；准确登记后真实Archive恢复根与迟到回执仍保持。这些未在本次重新运行。

GM模块说明、唯一五服务部署方案与中央对应状态同步更新，历史全停批次只保留历史身份。改写前完整原文及SHA-256见`docs/history/snapshots/20261018/scoped-crash-recovery-entry-before/manifest.json`。
