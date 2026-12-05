# 开发态直接重启与部署

日期：2026-10-18。用户明确要求“开发态不能这么严格，允许直接重启”。本次放宽的是开发环境重启前的排空前置；近期尚未保存的普通内存结果可以丢失。既有归属、业务版本、事务原子性、防重以及真实持久回执继续有效。

## 公共入口

- `uv run --frozen task services:restart`：默认整组直接停止并启动当前运行快照，不编译、不复制构建。
- `uv run --frozen task services:restart -- map`：选择单个准确服务角色；对端恢复组合待集中测试。
- `uv run --frozen task services:restart:graceful`：显式选择正常排空后重启，可同样指定单个角色。
- `uv run --frozen task services:dev:stop -- all`：仅执行开发态直接停止。
- `scripts/dev/local_services.ps1` 的 `restart-current`、`restart` 和 `deploy` 停服阶段默认调用同一 `dev-stop`；指定 `-Graceful` 才走原排空路径。GM 的重启和完整部署复用此公共脚本，旧 `server:*` 五服务入口也复用该脚本。
- `services:stop`、`services:down` 和脚本 `-Mode stop` 仍为显式正常停服。管理器底层 `restart` 仍保留原正常停服语义，公开默认重启任务已转入公共脚本。
- 底层 `services:deploy` 仍只负责复制已停止服务的完整构建；完整更新由上述脚本/GM串联停止、刷新构建pin、复制及启动，不将底层复制命令描述成自动停止入口。

完整开发更新流程为：必要的一次增量编译 → 开发态直接停服 → 复制完整构建与依赖 → 启动 → 端口与健康核对。完整部署继续选择五服务，避免共享依赖与构建pin混用。

## 管理器实现

新增 `src/tools/Impact.Service.Manager/ServiceManagerCommand.DevelopmentStop.cs`，由公共命令 `dev-stop <role|all>` 调用：

1. 先持有全部选中服务的管理锁，读取原实例状态与哈希，核对准确角色、部署身份、PID、进程启动时间并固定原进程句柄。已经退出的服务必须能实际取得运行租约。
2. 首次结束进程前，将整组选中服务的直接退出意图、原状态、原哈希及原排空记录写入 `work/runtime/services/.development-stops/<operationId>.json`，使用新建文件及落盘刷新。意图记录失败时不结束进程。
3. 按 Gateway、Login、Map、Game、Archive 顺序结束选中的原进程，不等待 Drain/Quiesce，不按进程名称操作，不结束进程树，不影响无关GM、客户端或IDA。每个进程最多等待5秒实际退出，再取得真实运行租约；失败时保留记录并停止后续操作。
4. 再次核对准确原实例。对未正常停止的原状态保存既有格式的 `crash-retired` 证据，复用后续配置、部署和启动入口；已有准确记录可重复使用。原状态和未完成排空记录保留，不写成 `SafelyStopped` 或排空完成。

该入口不访问PG，不删除owner、未决业务根或持久回执，不把退出等同于Committed/Confirmed。进程管理锁与运行租约用于防止同时更新同一目标和误操作新实例，不等待业务保存终态。

## 恢复边界

源码检查显示，既有准确crash-retired记录可被停止校验和构建pin刷新识别，不需要先伪造正常停服。Archive启动仍加载真实持久根并按既有机制恢复。

角色租约仍由Archive公共归属入口处理：`ArchiveFixedAssetExecutor` 原Game/token的未过期归属不会被强行清除，现有租约窗口为60,000ms。服务进程可先启动，原角色重登仍可能等待原租约剩余时间，不能声称直接重启后立即重登。只重启Game、Archive继续运行时，已有未知副作用请求也可能继续限制相关角色，需准确结果恢复；默认整组重启减少对端保留旧内存观察的组合。

这些边界仅描述源码行为。本次没有对当前在线角色执行直接停止或恢复，也没有更改PG数据。

## 必要检查与待集中测试

- 管理器生产工程增量编译通过：0警告、0错误。日志：`work/tmp/development-direct-restart-20261018/build-manager.log`。
- 公共入口脚本解析、Task默认/指定角色/正常排空/直接停止的dry-run及修改文件轻检通过；dry-run没有执行服务命令。
- 未编译测试项目，未执行模块回归、全量测试、真实强制重启或故障注入；未创建夹具或清理真实账号。管理器在 `src/tools`，不属于仅接受 `src/server` 源码的 `server:reuse:check` 范围，使用对应工程编译及文件检查。
- 待集中测试：有旧排空日志和持久根的整组直接停止/重启；准确原进程退出及异常记录幂等；原角色租约等待与重登；Game单独重启、Archive存活的未知请求恢复；已提交丢ACK后的Resolve/Confirm、防重；构建pin刷新及正常排空入口不回退。

本次实现与在用约定同步更新；修改前8份文档及SHA清单保留于 [原文快照](../../snapshots/20261018/development-direct-restart-before/manifest.json)。源码、必要编译和实际运行验收分别记录，本记录不宣称已经完成真实直接重启验收。
