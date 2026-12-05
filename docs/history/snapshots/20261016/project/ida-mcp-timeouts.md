# IDA MCP 等待时间与无响应诊断

## 2026-10-14 LAN故障分层与修正

此前技能字段续查报告笼统称“握手超时”不准确：
`skill-fields-next-20261014/core/parser112asm-log.txt`及
`skill-fields-remaining30-20261014/relations/query-accessor-callers-log.txt`实际落在
`check_ida_mcp.py`的socket.create_connection异常分支，**是TCP探测固定3秒超时**。
initialize和计划中的函数查询尚未执行，不是这些未执行函数的递归/嵌套量超过限时。
`--timeout 30`原来仅修改握手；`ida:read --timeout 300`仅修改HTTP查询等待，都不改变该3秒探测。

重启后经规定的LAN13336 MCP读取当前插件源码和实例，确认：

- 当前模块game.bin，基址0x140000000，完整SHA-256=`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 实际HTTP实例为ThreadingHTTPServer，accept队列上限5；后台serve线程存活，本次健康时Python线程4、HTTP连接1、SSE连接0。
- 工具通过execute_sync进入IDA主线程；普通工具默认60秒，当前IDA进程没有设置IDA_MCP_TOOL_TIMEOUT_SEC。
- 主线程工具慢、原生调用持有GIL、其它客户端并发等可能拖慢接受连接；LAN中断/防火墙也可能造成TCP超时。
  本轮未取得失败瞬间的网络包/线程栈/队列证据，不能把其中某一项宣布为根因，更不能说增加内存或改大反编译递归深度已修复。
- 当前单函数decompile及多数短查询正常。py_eval中逐条显式调用函数，并没有自动递归展开整棵调用树；复杂单函数、全图扫描和一次批量过大仍会增加执行代价。此前一次60秒工具执行限额属于另一层故障，不能和TCP失败混为一谈。

当前项目修正：

1. TCP探测新增独立 `--connect-timeout`，默认10秒；端点、握手/HTTP等待原有选择保留。doctor使用相同默认；不修改第三方IDA插件或系统环境。
2. TCP及握手失败日志分别记录实际耗时、限时和异常类型；TCP失败直接返回，不发送HTTP或重试。
3. `ida:read`记录每条query_start UTC、工具/序号/输出名及query_end耗时，下一次失败可区分未进查询还是哪个已开始的工具未结束。raw JSON仍完整独立归档。
4. 本聊天请求继续通过同一个named mutex串行化、拆短批；该锁只约束采用它的调用者，不声称已经限制所有其它聊天/主机的MCP请求。

```powershell
uv run --frozen task ida:check -- --connect-timeout 10 --timeout 30
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --connect-timeout 10 --handshake-timeout 30 --timeout 300
```

HTTP连接/响应使用urllib对应握手或查询等待；connect-timeout专指前置TCP可达性探测，不是另加一个全批预算。
失败仍通知用户并停依赖分析，HTTP超时仍报告任务可能继续运行，不自动重试、改主机或绕过MCP。

原件：`work/exports/skill-fields-remaining27-20261014/core/{identity-server,plugin-transport,live-server}.json`。
最小传输验证：7项`test_ida_mcp_timeout.py`通过，覆盖独立等待、透传、TCP失败不发HTTP及查询失败不重试；四个修改Python文件Ruff检查/格式通过。
字段/服务端测试没有因此启动，仍遵守待集中测试约定。未复现历史LAN故障、未改远端线程/队列或重启IDA；10秒是容忍短延迟和诊断改善，不能作为网络/插件卡死已经消除的证明。

## 2026-10-13 当前主机变更

用户指定IDA迁至局域网 `192.168.1.9`，Impact/ZoneServer/MissionServer沿用13336/13338/13339，辅助脚本已适配；本轮实际连接结果见[当前端点及辅助脚本状态](ida-mcp-endpoints.md)。下文2026-10-11的健康、进程和路径为当时本机会话证据。

辅助脚本共用 `192.168.1.9` 默认主机，支持 `--host` / `--port`；TCP探测、HTTP握手及实际查询使用同一选择。10月13日时查询300秒、握手5秒及TCP3秒默认保持不变；10月14日TCP更新见上文。超时配置与主机选择是独立事项，不以增加等待时间代替正确端点。下面命令默认针对新主机；如临时覆盖，预检和读取都使用相同 `--host` / `--port`。

## 2026-10-11 已确认

- 13336 本轮 TCP、MCP initialize、`server_health` 与短 `py_eval` 均正常。
  健康返回 `status=ok`、`auto_analysis_ready=true`、`hexrays_ready=true`。
- 对应进程 PID 37692，程序 `F:/tools/ida93sp2/ida93sp2/ida.exe`；模块 `game.bin`，
  输入 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
  数据库保留在 `work/database/gamebin/game.bin.i64`。本次未移动、关闭数据库或重启 IDA。
- 项目 HTTP 查询此前固定 90 秒，现改为默认 300 秒，且支持 `--timeout`。
  握手默认仍为 5 秒，可独立配置；TCP 连接探测仍为 3 秒。
- 本机安装的 `ida_mcp/sync.py` 读取 **IDA 进程环境变量** `IDA_MCP_TOOL_TIMEOUT_SEC`，
  普通工具默认 60 秒；本轮 MCP 查询确认该变量在当前 IDA 进程中未设置。
  `api_analysis.py` 的 `decompile` 则有显式 `@tool_timeout(90.0)`，
  部分其他工具有 120 / 180 秒覆盖；环境变量不覆盖这些工具自己的装饰器。
- 只核对本机已安装插件源代码；未修改第三方插件或全局 Codex 配置。
  本项目 `ida:read` 直接连接指定端点，外层其他 MCP 客户端配置不会改变它的 urllib 等待。

原始只读 MCP 输出：`work/exports/ida-mcp-timeout-20261011/health-before.json`、
`timeout-environment-before.json`。配置证据是本机
`C:/Users/Administrator/AppData/Roaming/Hex-Rays/IDA Pro/plugins/ida_mcp/sync.py` 的
`_get_tool_timeout_seconds` / `idasync` / `tool_timeout`，以及 `api_analysis.py` 的 `decompile` 装饰器。
这不是游戏协议或算法结论，不涉及客户端地址映射。

## 可以调整的位置

项目查询端立即生效，每条查询独立使用等待时间，不是整个批次共用预算：

```powershell
uv run --frozen task ida:check -- --timeout 30
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --timeout 300 --handshake-timeout 30
```

IDA 普通工具可先设置为 180 秒。Windows 用户环境持久设置方式：

```powershell
[Environment]::SetEnvironmentVariable('IDA_MCP_TOOL_TIMEOUT_SEC', '180', 'User')
```

该命令只影响之后继承新环境的进程，当前打开的 IDA 不会自动获得新值；
应先正常保存研究进度，再从继承了新环境的启动入口重新打开，必要时重新登录 Windows。
在已有 PowerShell 中手动启动 IDA 时，也应先设置该会话的
`$env:IDA_MCP_TOOL_TIMEOUT_SEC = '180'`。
本轮没有执行用户环境修改或替用户关闭正在打开的 IDA。
需要提高 `decompile` 的 90 秒限制时，单独设置环境变量没有效果；优先单函数查询、
拆分批次，再按已安装插件的明确工具覆盖机制处理，不能承诺只加 HTTP 等待就能解决。

## 无响应时的处理

IDA 窗口仍在，不能证明 MCP 工作线程和 IDA 主线程都正常。可能是耗时反编译、
大范围 `py_eval`、主线程阻塞或排队；这几种原因本轮未复现，不能认定其中一种为根因。
安装插件的 `server_health` 支持返回 `busy_tool`、`busy_sec`、`queued_calls`；
在握手成功时，优先用短健康查询观察是否有任务占用，再决定拆分查询。
不要以健康握手正常代替实际工具执行正常的证据。

HTTP 等待超时不会保证 IDA 内部任务已取消。查询脚本明确报告“任务可能仍在运行”，
立即停止当前批次，不自动重试、不继续堆积分析请求。
端口或握手失败时通知用户并停止依赖 IDA 的操作；不得改用 UI、直接读 IDB 或其他绕行。
提高等待时间只改善慢查询的提前失败，不能修复实际死锁；不会以无限等待掩盖故障。

### 线程等待机制补查

已确认：本机 `sync.py::_sync_wrapper` 使用 `idaapi.execute_sync(..., MFF_WRITE)` 将
同步工具交给 IDA 主线程，随后 `res_container.get()` 等待结果；因此 HTTP 服务可连接，
不代表需要主线程的工具还能立即执行。`sync_wrapper` 的执行计时从工具实际开始后计算，
不覆盖 GUI 路径上等待主线程调度的整个时间。多个请求同时进入仍争用该主线程。
取消采用 Python profile 检查和 `ida_kernwin.set_cancelled()`，原生调用需要响应取消标志，
不能保证任意阻塞的原生代码都在期限内退出。

健康探针的限制：`server_health` 的 `busy_tool` / `queued_calls` 来自 `MainThreadPump`；
`idasync` 中 pump 未激活时走普通 GUI `execute_sync` 路径，而 GUI 插件启动代码未启动该 pump。
因此不能保证窗口版卡住时仍能及时取得 busy 信息；健康工具本身也可能等待主线程。
initialize 不调用同一分析链路，握手正常仍不能排除主线程阻塞。

待验证的原因包括：巨大函数反编译或全库 Python 扫描占用主线程、超时后旧任务继续运行并叠加
新请求、模态对话框 / 其他插件 / 保存分析等占用主线程、原生调用或插件内部互相等待。
本机源码已对重入时空队列阻塞与异常未入结果队列做了防护；不能仅凭历史注释认定当前
遇到的故障就是这些已修补的问题。需要故障时对应调用、持续时间及线程栈证据才能归因。

## 改动与定向验证

改动范围：`scripts/dev/check_ida_mcp.py`、`scripts/ida/mcp.py`、
`scripts/ida/read_batch.py` 与本记录 / layout 入口。
新增定向测试 `tests/test_ida_mcp_timeout.py` 覆盖有效等待值、选定端点与等待透传、
超时停止且不重试、握手与 TCP 探测等待独立。
4 项定向测试全部通过；修改的 4 份 Python 文件 Ruff lint / 格式检查通过，
限定文件 `git diff --check` 通过。实际 `ida:check -- --timeout 30` 成功；
`ida:read` 通过 `verify-job.json` 使用 `--timeout 300 --handshake-timeout 30`，
输出 `health-after.json`，状态仍为 `ok`。未运行全量项目检查或服务端测试。
