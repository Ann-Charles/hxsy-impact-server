# IDA MCP 当前连接地址

2026-10-13，用户指定IDA迁至局域网主机 `192.168.1.9`。当前主机约定取代此前 `127.0.0.1`；端口沿用已有样本分工。

| 样本 | 当前MCP端点 |
| --- | --- |
| Impact客户端 `game.bin` | `http://192.168.1.9:13336/mcp` |
| V15 `ZoneServer`参考样本 | `http://192.168.1.9:13338/mcp` |
| V15 `MissionServer`参考样本 | `http://192.168.1.9:13339/mcp` |

同日按用户要求完成项目辅助入口适配，并执行必要的连接与健康读取。三个端点均已返回正常，具体结果见下文；本轮未读取完整输入SHA-256或研究游戏算法，每次开始分析前仍须核对当前样本身份。

## 项目辅助脚本当前状态

`scripts/dev/check_ida_mcp.py`统一维护默认主机 `192.168.1.9`、主机/端口校验、端点构造和直接HTTP传输；`scripts/ida/mcp.py`与 `scripts/ida/read_batch.py`复用该入口。三个CLI均支持 `--host` / `--port`，TCP探测、HTTP握手及实际查询透传同一选择，错误输出包含实际完整端点。`doctor`调用共享默认检查，也随之切换。

`--host`接收裸IP或主机名，URL、路径、用户名及附带端口的输入直接拒绝；端口通过 `--port`指定，IPv6地址由公共入口构造带括号的HTTP端点。不引入第二套端点配置或隐式主机环境变量，不修改全局MCP客户端或IDA插件配置。

本机HTTP/HTTPS代理为 `127.0.0.1:7897`，原有绕过列表只含本机地址，首次LAN握手因此经代理返回502。现在项目IDA请求共用 `ProxyHandler({})`直接连接选定主机，TCP和HTTP路径一致；未修改系统代理。修复后三个端点握手及健康读取均成功，未回退旧主机。

Impact默认13336，V15分别显式传 `--port 13338` / `--port 13339`；查询 `--timeout`默认300秒、握手5秒。
2026-10-14起TCP探测独立支持 `--connect-timeout`，默认从3秒改为10秒；失败日志带阶段/限时/耗时，批量读取记录每条查询起止时间。
超时诊断见[等待时间约定](ida-mcp-timeouts.md)。

```powershell
uv run --frozen task ida:check
uv run --frozen task ida:check -- --port 13338
uv run --frozen task ida:check -- --port 13339
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --port 13338
# 显式覆盖主机；预检及读取应使用相同主机和端口
uv run --frozen task ida:check -- --host 192.168.1.9 --port 13336
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --host 192.168.1.9 --port 13336
```

## 本轮验证与待集中测试

| 端点 | TCP / initialize | 最小健康读取 |
| --- | --- | --- |
| `192.168.1.9:13336` | 通过，`ida-pro-mcp 1.0.0` | 批量Task返回 `status=ok`，模块 `game.bin`，基址 `0x140000000` |
| `192.168.1.9:13338` | 通过，`ida-pro-mcp 1.0.0` | 单次CLI显式主机/端口返回 `status=ok`，模块 `ZoneServer`，基址 `0x400000` |
| `192.168.1.9:13339` | 通过，`ida-pro-mcp 1.0.0` | 单次CLI显式主机/端口返回 `status=ok`，模块 `MissionServer`，基址 `0x400000` |

原始健康输出保存于 `work/exports/ida-lan-adaptation-20261013/impact-health.json`、`zone-health.json`、`mission-health.json`；批量任务为同目录 `health-job.json`。健康响应含远端当前IDB和输入路径，保留原文，不将旧本机路径当作新主机文件存在的证明。

初次Task包装调用另遇本机uv缓存及临时目录访问拒绝，尚未进入MCP检查；本轮仅为该命令临时指定工作区缓存和临时目录后，`ida:check`及 `ida:read` Task均成功。该问题与IDA主机选择独立，未更改系统环境配置：

```powershell
New-Item -ItemType Directory -Force work/tmp/ida-host-adaptation | Out-Null
$env:UV_CACHE_DIR = "$PWD/work/cache/uv"
$env:TEMP = "$PWD/work/tmp/ida-host-adaptation"
$env:TMP = $env:TEMP
```

本轮仅执行必要的Python语法、4份Python文件Ruff检查、修改文件检查及上述连接/健康最小验证；未运行模块或全量回归，未重启IDA或游戏服务端。`tests/test_ida_mcp_timeout.py`同步旧地址断言并补充显式主机透传、非法主机拒绝与IPv6端点场景，未执行，列为待集中测试；批量显式主机覆盖、其他DNS主机、代理开启时的异常/超时停止行为同样待集中测试。

## 研究约束

- IDA访问继续通过MCP；每次分析前核对实际端点的连接、模块及完整输入哈希，不借用其他绑定会话的结果。
- 端口不可达、握手失败或查询超时时通知用户并停止依赖该端点的分析，不回退本机、UI或直接读取IDB绕过MCP。
- 当前Impact协议、ID、字段及资料仍用当前样本取证；V15仅作已授权业务参考，分别记录样本与地址。
- 已有findings、历史归档和原始MCP输出保留当时地址、路径与验证结果，不批量改成新地址。正在打开的IDA数据库仍不得移动、覆盖或关闭。
