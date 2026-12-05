# IDA MCP端点与样本检查

当前默认主机为`192.168.1.9`；新分析仅使用当前Impact端点。V15按[2026-10-17决定](server-reference-policy.md#v15参考停用-2026-10-17)停止参考和新增查询。历史记录仍保存原端点、路径与样本身份，不把历史127.0.0.1批量改写为LAN。

| 样本 | 端点 | 参数 |
| --- | --- | --- |
| Impact game.bin | `http://192.168.1.9:13336/mcp` | 默认 |

```powershell
uv run --frozen task ida:check
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json
```

旧V15 ZoneServer 13338、MissionServer 13339的完整端点和原调用说明保留在[本次改前原文](../history/snapshots/20261017/v15-reference-retirement/docs/project/ida-mcp-endpoints.md)，不再作为当前操作示例。不连接、关闭、移动或覆盖这些已打开的历史样本会话。

每次开始分析先预检并核同一实际端点的模块、base和完整输入SHA-256。显式host/port覆盖必须同时用于检查与查询，不借工具绑定其它会话替代。`--host`只接受裸IP/主机名，端口单独给出，不传URL、路径或用户名。

默认主机/传输在`scripts/dev/check_ida_mcp.py`，`scripts/ida/mcp.py`和`read_batch.py`复用，项目请求直接连接选定主机。TCP/握手/读取阶段限时与日志见[等待与故障说明](ida-mcp-timeouts.md)，不修改系统代理或猜测另一端口绕过失败。

端口不可达、握手失败或读取超时必须通知用户并停止依赖分析；服务恢复后重检，不回退UI、直接读IDB或其它绕行。打开中的数据库保持原位，不覆盖/移动/关闭。当前协议/布局/ID依据Impact证据；V15此前授权不再作为继续研究的依据。

本机2026-10-13的代理502、uv目录拒绝和三个端点健康成功属于当时记录，不能证明现在健康；完整原文在本页整理前归档。原始MCP输出仍位于work/exports，文档整理不执行新的IDA查询。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/ida-mcp-endpoints.md)，不继续作为当前执行步骤。
