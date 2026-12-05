# 幻想神域：源神启动 服务端模拟器（Aura Kingdom Impact Server）

基于 **C# / .NET 8** 与 **PostgreSQL** 实现的《幻想神域：源神启动》（Aura Kingdom Impact，适配 Steam `18.0.1.62`）五服务兼容服务端模拟器，附带定制版 **WPF 幻想神域风格游戏登录器**、**C SDK 桥接库**、**GM 工作台** 及 **全量商城管理 CLI**。

---

## 核心特性

- **五服务独立高并发架构**：采用 `Gateway` / `Login` / `Game` / `Map` / `Archive` 分离设计，通过带签名与构建哈希校验的内部 RPC 互联，支持本地联调与 Linux（Ubuntu 22.04+）公网部署。
- **完整协议与公网接入**：支持 RSA + 双向 RC4 握手加密、`Auth (6545)` / `Login (6546)` / `World (6547)` / `Zone (6548)` 完整登录跳线链路，以及公网 IP 连接与票据签发。
- **角色创建与默认创角时装**：支持全职业建角与 4 种体型（女 / 男 / 萝莉 / 正太），创建角色时依据 `C_Parameter.ini` 自动初始化时装栏并默认穿戴对应体型创角时装（选人界面与入场即时显示）。
- **核心玩法模块**：地图场景加载与怪物 AI、普通攻击与职业技能释放、源神系统、任务与过场、背包/装备/时装/染色/造型更换、强化与属性重算、NPC 商店、邮箱、快捷键与坐标持久化。
- **商城系统与零停机热重载**：内置 `Impact.Gm --mall-seed-all` 一键从 `C_ItemMall.ini` 筛选有效商品全量上架并原子写入 `hxsy_mall`，自动触发 `Archive` + `Game` 零停机热重载。
- **自包含幻想神域风格 WPF 登录器**：位于 `src/launcher-wpf/`，支持账号注册/登录、DPAPI 本机加密记住密码、服务器延迟检测、客户端运行目录无损挂载与一键启动，支持发布为无需额外安装 .NET 运行时的单文件 EXE。

---

## 系统架构

```mermaid
flowchart LR
    Client["Aura Kingdom Impact 客户端<br/>+ XLSDKWinLibR.dll"] -->|6545 HTTP / 6546-6548 TCP| Gateway["Impact.GatewayHost<br/>加密传输与路由"]
    Gateway -->|RPC| Login["Impact.LoginHost<br/>账号鉴权与票据"]
    Gateway -->|RPC| Game["Impact.GameHost<br/>角色生命周期 / 资产 / 商城"]
    Gateway -->|RPC| Map["Impact.MapHost<br/>实时场景 / AI / 战斗 / AOI"]
    Game <-->|RPC| Map
    Login -->|RPC| Archive["Impact.PersistenceHost<br/>持久化与事务收据"]
    Game -->|RPC| Archive
    Archive --> PG[("PostgreSQL 14+<br/>hxsy_business / hxsy_mall")]
```

### 服务端口规划

| 端口 | 所属服务 | 暴露范围 | 用途 |
|---:|---|---|---|
| `6545` | Gateway | 公网 / 客户端 | 账号注册、登录与启动票据 HTTP 接口 |
| `6546` | Gateway | 公网 / 客户端 | Login TCP 入口（`connect.ini` / `connects.ini`） |
| `6547` | Gateway | 公网 / 客户端 | World 角色列表 / 建角 / 商城入口 |
| `6548` | Gateway | 公网 / 客户端 | Zone 实时场景与战斗入口 |
| `6580` | GM Workbench | 仅本机 | GM 管理面板、RMI 查看页、商城管理 |
| `6590-6591` | Archive | 仅 `127.0.0.1` | Archive 控制/数据内部通道 |
| `6601-6605` | Service Manager | 仅 `127.0.0.1` | 五服务管理与健康检查口 |
| `6622-6628` | Internal RPC | 仅 `127.0.0.1` | 服务间内部认证 RPC |

---

## 目录结构

```text
.
├── src/
│   ├── server/
│   │   ├── Hosts/                 # 五大独立宿主：Gateway / Login / Game / Map / Persistence
│   │   ├── Services/              # 业务实现：Impact.Gateway / Login / Game / Map
│   │   ├── Shared/                # 核心领域模型、协议编解码、持久化、客户端静态表解析
│   │   └── Compatibility/         # 兼容宿主入口
│   ├── launcher/
│   │   ├── Impact.Launcher/       # 基础 WinForms 登录器
│   │   └── Impact.LocalPlatform/  # 客户端 SDK 桥接 C 源码（XLSDKWinLibR.dll）
│   ├── launcher-wpf/              # 幻想神域风格 WPF 登录器（支持单文件自包含发布）
│   └── tools/
│       ├── Impact.Service.Manager/ # 五服务生命周期、快照部署与健康管理 CLI
│       ├── Impact.PostgresSetup/   # PostgreSQL 业务库与商城库初始化工具
│       ├── Impact.Gm/              # GM 与商城批量上架 / 热重载 CLI
│       ├── Impact.ClientData/      # 客户端资料库构建与审计工具
│       └── nfs_unpack.py           # 客户端 NFS 资源解包工具
├── config/                        # 示例配置与活动模板
├── scripts/                       # 开发、配置生成与运维脚本
├── docs/                          # 架构文档、协议记录、模块说明与状态页
├── tests/                         # 单元与集成测试工程
├── Hxsy.sln                       # 完整解决方案
├── Hxsy.ServiceFoundation.slnf    # 服务端核心编译子集
└── Taskfile.yml                   # 常用开发任务入口
```

---

## 环境要求

- **.NET 8 SDK**（服务端编译与运行，支持 Windows / Linux x64）
- **PostgreSQL 14+**（推荐使用独立库 `hxsy_dev`，含 `hxsy_business` 与 `hxsy_mall` 两个 schema）
- **Python 3.11+ / uv**（可选，用于执行 `Taskfile.yml` 任务和解包客户端静态资料）
- **自备客户端静态资料**：本仓库不包含任何游戏本体二进制或版权素材，部署前需从自备 Steam `18.0.1.62` 客户端解包准备 `work/runtime/Data`（详见 [源码交接与首次启动](docs/project/source-handoff.md)）

---

## 快速开始

### 1. 编译服务端

```bash
# 编译核心五服务与管理工具
dotnet build Hxsy.ServiceFoundation.slnf -c Debug
```

> 若在离线/受限网络环境下编译，可附加 `--no-restore -p:NuGetAudit=false`。

### 2. 准备客户端静态资料与数据库

1. 参照 [docs/project/source-handoff.md](docs/project/source-handoff.md) 解包客户端 `Data` 资料至 `work/runtime/Data/`。
2. 创建 PostgreSQL 数据库并配置 `work/runtime/postgres-test.local.json` 与 `work/runtime/business-database.local.json`。
3. 初始化数据库结构：

```bash
dotnet work/build/Impact.PostgresSetup/bin/Debug/net8.0/Impact.PostgresSetup.dll init-empty --workspace .
```

### 3. 配置、发布快照并启动五服务

```powershell
# Windows 本地初始化五服务配置（公网部署请同步修改 gateway listenAddress 与 login/game publicAddress）
uv run --frozen task services:config:applications

# 生成运行快照并一键启动 Archive -> Login -> Game + Map -> Gateway
dotnet work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll deploy all --workspace .
dotnet work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll up all --workspace .

# 查看五服务健康状态
dotnet work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll inspect all --workspace .
```

### 4. 商城全量上架与热重载（可选）

服务启动后，可直接通过 `Impact.Gm` 将 `C_ItemMall.ini` 中的所有有效商品（约 14,000+ 件，自动过滤废弃与缺图标条目）一键写入数据库并热重载到运行中的 `Archive` 与 `Game`：

```bash
# 试运行查看分类统计与包体体积
dotnet work/build/Impact.Gm/bin/Debug/net8.0/Impact.Gm.dll --mall-seed-all --dry-run

# 按统一单价（如 50 AKP）正式上架并热重载
dotnet work/build/Impact.Gm/bin/Debug/net8.0/Impact.Gm.dll --mall-seed-all 50
```

### 5. 编译 WPF 游戏登录器

1. 按 `src/launcher/Impact.LocalPlatform/` 说明使用 MinGW-w64 编译 `XLSDKWinLibR.dll` 并放入 `src/launcher-wpf/Assets/`。
2. 修改 `src/launcher-wpf/MainWindow.xaml.cs` 与 `Services/LauncherSettings.cs` 中的默认服务器地址（默认 `127.0.0.1`）。
3. 发布为无需外部运行时的单文件自包含 EXE：

```powershell
dotnet publish src/launcher-wpf/HxsyLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/launcher
```

---

## 游戏内 GM 命令

在游戏聊天框输入 `/gm help` 可查看全部已支持命令，常用示例：

- `/gm hp 100` / `/gm heal`：调整或回满生命值
- `/gm god on` / `/gm god off`：开关无敌模式
- `/gm map <mapId>`：传送至指定地图

完整说明见 [GM 工作台与聊天命令](docs/modules/gm.md)。

---

## 文档索引

| 主题 | 入口 |
|---|---|
| 首次编译与部署交接 | [docs/project/source-handoff.md](docs/project/source-handoff.md) |
| 文档总导航 | [docs/README.md](docs/README.md) |
| 五服务部署设计 | [docs/project/multi-service-deployment-plan-20261014.md](docs/project/multi-service-deployment-plan-20261014.md) |
| 各业务模块说明 | [docs/modules/README.md](docs/modules/README.md) |
| 模块当前进度与边界 | [docs/project/status.md](docs/project/status.md) |

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。项目仅提供服务端与登录器源代码，不包含任何游戏客户端文件或版权资产。
