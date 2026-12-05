# 角色位置仅在会话退出时保存

2026-10-12，按用户要求取消移动时的5秒位置 checkpoint，只在正常下线或连接断开后的会话释放保存最终位置。本批源码已修改，未部署；行为验证待集中测试。

## 实现

- ZoneSession 移动处理仍按有效 scene lease 接受 SourceXY、更新共享场景内存并发送原生 ACK，移除 SaveLocation(force:false)。删除 lastLocationSave、lastSavedLocation 和5秒/位置变化判断，不增加其他定时器或后台位置保存队列。
- 退出专用 SaveLocationOnExit 只在 DisposeCoreAsync 调用，在注销场景租约前读取当前共享快照，复用 CharacterLocationStore 保存地图、场景、实例及最终 XY。正常菜单下线的 ReturnToCharacterSelectionAsync 与 TCP连接结束的 finally 均调用同一 DisposeAsync；共享 disposalTask 防止两次释放重复保存。
- 无效旧租约不保存；未完成入场不保存；不可用地图回退保护继续保留，接受当前场景有效移动后才解除保护。旧会话不能覆盖已提交的切图目的地。
- 实时位置及多人视野由共享场景内存和网络广播维护，不通过位置表传播移动。本批不修改观察者、AOI、移动协议或广播频率，重登仍读取最后持久位置。

本次取消普通移动产生的位置写库。既有任务传送事务与显式GM切图的目的地提交属于切图业务结果，继续保持原子性与旧场景退出保护，没有改动这些入口。服务器进程突然终止无法执行连接清理，重登会恢复此前成功保存的位置；正常断开须等服务器识别断开并完成会话释放。

## 检查与待测

修改生产文件：src/server/Impact.Server/Hosting/ZoneSession.cs。没有新增数据库表、迁移、字段映射、IDA研究或独立存储入口。

更新既有 CharacterLocationSessionTests 的历史5秒保存断言，改为活动会话移动/重复位置不写库、再次登录期间保留原位置，保留退出保存、断连保存、重登及不可用地图保护场景；本批未编译或运行测试项目，不以旧测试通过记录作为新行为验证。

待集中测试：正常菜单下线与TCP断开保存最终已接受位置；多次Dispose不重复写入；多观察者持续移动可见且在线位置表不变；有效租约替换、不可用地图保护、切图目的地不被旧会话覆盖；正常停服释放与数据库失败的原错误报告。

`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore` 生产增量编译0警告、0错误，日志 `work/tmp/location-exit-only-build-20261012.log`。修改的1个生产文件 `server:reuse:check -- --files ...` 通过，选定文件 `git diff --check` 无空白错误；源码搜索确认 SaveLocationOnExit 仅有退出时一个调用，旧间隔字段均已移除。未运行回归、联测或压力测试，未访问开发数据、升级数据库、备份或重启服务。
