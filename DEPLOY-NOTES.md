# 本地部署状态（2026-11-30）

2026-12-03 更新：当前 Steam 18.0.1.62 使用 `work/runtime/Data`。下文的 SQLite 前置条件和哈希属于 11 月的部署记录。当前安装、新建资料目录和启动命令见[源码交接与首次启动](docs/project/source-handoff.md)。

## 已完成
| 步骤 | 结果 |
| --- | --- |
| .NET SDK 8.0.405 | `C:\hxsy-tool\dotnet-sdk-8`（独立安装，不走系统 SDK 11），`global.json` 保持仓库原样 `latestPatch` |
| 编译 22 个工程（`Hxsy.ServiceFoundation.slnf`） | 0 警告 0 错误，`work/build/<Project>/bin/Debug/net8.0/` |
| PostgreSQL 16.4 嵌入式二进制 | `C:\hxsy-tool\pgsql`，数据目录 `C:\hxsy-tool\pgdata`，127.0.0.1:5432，库 `hxsy_dev` |
| PG schema 初始化 | `hxsy_business` + `hxsy_mall` 建表完成（"PG business and mall schemas initialized."） |
| 服务配置 | `scripts/dev/configure_services.ps1 -SelectFleet` → `work/runtime/services/*/host.local.json` + `fleet.local.json` |
| 部署快照 | `Impact.Service.Manager deploy all` 成功（buildHash `7750d53fa1efd9ef07e5b16d86a6e304310062b1003f308dd63a0e70dae8b616`） |
| 客户端桥 `XLSDKWinLibR.dll` | mingw 编译，66068 字节，sha256 `ea82ed7e9357c0c8204e7aabfab6e70cf5d928f83b3af35dfe4976ce43a70a93` |
| 本地登录器 | `work/build/Impact.Launcher/bin/Debug/net8.0-windows/Impact.Launcher.exe` |

交互式 shell 里要用 SDK 8 时：

```powershell
$env:DOTNET_ROOT='C:\hxsy-tool\dotnet-sdk-8'; $env:PATH='C:\hxsy-tool\dotnet-sdk-8;'+$env:PATH
```


## 唯一缺失前置：canonical 客户端资源库
`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`

身份要求（Engine 代码里是常量，不可绕过）：

- game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`
- packageindex SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`

这个文件一旦存在，五服务立即 Ready：Archive / Login / Game / Map / Gateway 都通过 `ClientResourceCatalog` 读取它。

本机 Steam 客户端 `D:\SteamLibrary\steamapps\common\AuraKingdomImpact` 不是这个身份：game.bin = `041f013a…`，且根目录没有 `packageindex` 文件。

## 生成方式
```powershell
cd E:\幻想神域模拟端\hxsy-main
uv run --frozen task client:reference:bootstrap -- --check --install "<18.0.1.58 客户端目录>"
uv run --frozen task client:reference:bootstrap -- --install "<18.0.1.58 客户端目录>"
```
或直接用一键脚本：`.\deploy-local.ps1 -ClientPath "<18.0.1.58 客户端目录>"`

## 客户端连接服务端
客户端目录里两个文件（ASCII/CRLF）：

```
connect.ini      Server=127.0.0.1,6546
connects.ini     [Connect]
                 Stream01=127.0.0.1,6546
                 Stream02=127.0.0.1,6546
                 Stream03=127.0.0.1,6546
                 Stream04=127.0.0.1,6546
```

异机时把 `127.0.0.1` 换成服务器内网 IP，并把
`work/runtime/services/gateway/application.local.json` 的 `listenAddress` 改成同 IP（或 `0.0.0.0`）后重新 `deploy all`。

桥接文件必须就位：`<客户端目录>\sysapi\XLSDKWinLibR.dll`（取自 `work/build/Impact.LocalPlatform/`）。
一步到位用仓库脚本：

```powershell
uv run --frozen task client:local -- -ClientPath "<客户端目录>"   # 备份并改写两份 ini
uv run --frozen task launcher:build
uv run --frozen task client:prepare -- -ClientPath "<客户端目录>"  # 生成 work/runtime/client-local-*
uv run --frozen task launcher -- -AutoLaunch
```

## 端口
| 端口 | 归属 | 用途 |
| --- | --- | --- |
| 6545 | Gateway | 账号认证 |
| 6546 | Gateway | 登录（connect.ini 指向这里） |
| 6547 | Gateway | World |
| 6548 | Gateway | Zone |
| 6601-6605 | manager | 管理口（gateway/login/game/map/archive） |
| 6622-6628 | 内部 | 服务间 RPC，不对客户端 |

## 本地改过的三处
1. `global.json`：`rollForward` → `latestMajor`（本机只有 SDK 11）。原件备份 `C:\hxsy-tool\global.json.bak`。
2. `src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresRuntimeSchema.Fresh.cs:64`：`is not false` → `is not (false or 0L)`（bool 归一成 0L 导致 init-empty 必失败）。
3. `src/server/Shared/Impact.Gameplay.Core/Persistence/Postgres/PostgresSchemaComments.cs`：`Install` 里去掉 `ValidateCoverage(...)`（快照缺 `hxsy_business.inventory_item_lifetimes` 的注释定义）。

## 常用命令
```powershell
.\deploy-local.ps1                       # 起 PG + 编译 + deploy + up + 端口检查
.\deploy-local.ps1 -ClientPath "<目录>"   # 顺带生成客户端库
.\deploy-local.ps1 -Down                 # 停全部
```
日志：`work/logs/<yyyyMMdd>/services/<kind>/<instanceId>/stdout.log|stderr.log`
