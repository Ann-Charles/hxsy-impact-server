# 登录器启动失败：缺少 HP 保存回执结构（2026-10-13）

## 已确认

用户在 12:21 点击登录器启动，准备脚本退出码 1，随后出现 `dotnet.exe` 的
`0xe0434352` 未处理异常弹窗。日志明确指向
`PostgresHealthCheckpointSchema.RequireReady`：当前选中的 PG 开发业务 schema
尚未安装 `character_health_checkpoint_receipts`。

失败链为登录器 → `launcher_prepare.ps1` → `local_server.ps1` →
`CharacterStore.Initialize` → `BusinessDatabase.Initialize` → HP 回执结构检查。
服务端构建成功，但数据库前置升级未执行，进程因此在监听端口前退出。
这与此前登录器等待后台管道的问题不同。

原始错误日志：
`work/logs/20261013/launcher-prepare-122128-133-d438b627b1304288b5bd86cc0f9ba7d1.err.log`、
`local-server-122131-805.err.log` 和 `local-server-122205-941.err.log`。

## 处理及启动确认

- 使用已有 `uv run --frozen task server:health-checkpoints:upgrade`，按忽略的运行选择
  配置在共用 PG 开发库安装 HP 回执表及中文备注。已有事务与显式升级入口未改动。
- 执行中遇到全局 uv 缓存、临时目录和 NuGet HTTP 缓存的访问拒绝，当前命令分别使用
  `work/cache/uv-startup-repair`、`work/tmp/startup-repair-temp`、
  `work/cache/nuget-startup-http`；仅设置该次命令的进程环境，没有修改全局配置。
  调整后 `task doctor` 成功，升级工具编译零警告/零错误并确认安装完成。
- 复用此前启动失败的完整公共服务构建，通过 `local_server.ps1 -Mode start
  -UseBuildDirectory ...` 复制完整依赖后启动，不额外重编译服务或测试项目。
- 12:25:41 创建运行副本 `work/runtime/server/005181f044ee4402b805f798c3db7861/`，
  PID 7344；运行 DLL SHA-256
  `49B47BCD1938B40FC35B052FDB93D1D352EC2B6A8F40A10AB60DAED17222AC9D`，与公共构建一致。
  6545–6548 全部监听，账号 `/health` 返回 `ready`，启动 stderr 为空。
- 再执行登录器实际准备包装入口，已有健康运行副本可直接复用，不创建第二个服务。

恢复启动日志为 `work/logs/20261013/startup-hp-schema-repair-start.log`，包装入口复核日志为
`launcher-hp-schema-repair-recheck.out.log` / `.err.log`。

未新增备份或测试 schema，未修改业务源码，也未做模块回归或全量检查。
本次仅确认启动故障恢复；HP 回执业务的待集中测试点继续见
[HP 提交恢复](../services/health-checkpoint-commit-recovery-20261013.md)。真实账号重试登录待用户操作。
