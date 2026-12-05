# IDA MCP等待、诊断与停止规则

主机/端口统一见[当前端点](ida-mcp-endpoints.md)。限时必须区分TCP探测、MCP initialize/握手、HTTP工具查询与IDA内部工具执行；任一失败不表示计划中的后续函数已执行。

## 当前辅助入口

| 参数/阶段 | 当前约定 |
| --- | --- |
| --host / --port | 检查与查询使用同一实际选择，默认LAN192.168.1.9 |
| --connect-timeout | 前置TCP探测独立限时，默认10秒 |
| ida:check --timeout | 握手等待；不能改变TCP探测或工具执行限额 |
| ida:read --handshake-timeout | 批量工具的握手等待 |
| ida:read --timeout | 单次HTTP查询等待，默认300秒；不是全批或IDA内部执行预算 |

```powershell
uv run --frozen task ida:check -- --connect-timeout 10 --timeout 30
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --connect-timeout 10 --handshake-timeout 30 --timeout 300
```

项目脚本记录端点、阶段、配置限时、实际耗时与异常类型；批量读取记录每条query_start/query_end、工具/序号/输出名。TCP失败不发HTTP，不自动重试。HTTP超时后远端任务可能仍执行，应明确未知状态并停止依赖操作，不能重复提交同一大任务。

## 诊断边界

TCP连接失败不能写成反编译函数递归超限；initialize失败不能当作工具结果。ThreadingHTTPServer是否存活也不证明IDA主线程可执行工具；主线程忙、GIL、连接排队、其它调用者或网络/防火墙都只是需证据区分的候选原因。

单个py_eval批量过大、复杂函数或全图扫描增加成本，但显式函数调用不等于自动递归整棵调用树。服务端内部工具限额与HTTP等待不同；调整项目等待不会修改远端插件设置，也不证明内存/递归深度已修复根因。

先拆小范围查询并保留原输出，按实际工具分页/完整性标记复核；同端点串行限制只约束采用它的调用者，不声称已限制所有聊天/主机。不能为了获得结果借工具绑定另一会话、切主机、UI操作或直接读IDB。

端口、握手或读取失败通知用户并停止依赖分析，用户恢复后重新预检实际模块/完整SHA。打开中的数据库不移动、覆盖或关闭。2026-10-11本机健康、10-13 LAN切换及10-14 TCP3秒修正/传输测试完整保存在整理前归档，不作为实时健康或新分析结果。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/ida-mcp-timeouts.md)，不继续作为当前执行步骤。
