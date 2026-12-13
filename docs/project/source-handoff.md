# 源码交接与首次启动

账号卡库与守护首批使用三张新增业务表；新库schema已包含。旧库需在停写窗口显式执行 `Impact.PostgresSetup upgrade-social-cards <workspace>`，再完整部署五服务；登录过程不会自动建表。功能范围见[卡库与守护](../modules/cards-and-guardians.md)。公会与玩家文字邮件的新库表也已包含；旧库另执行 `upgrade-guilds <workspace>`、`upgrade-player-mail <workspace>`，见[本批记录](../findings/social-travel-followup-20261214.md)。不因登录自动迁移玩家数据。

Git 提供源码、开发脚本、表结构、字段与协议说明，以及配置模板。协作者用自己的 Impact 客户端和 PostgreSQL 环境。账号、角色、库存、进度、商城业务数据、连接凭据、静态 SQLite 文件和本机运行产物都留在各自的机器。

## 仅编译或改代码

安装 .NET 8 SDK（`global.json` 固定 `8.0.405`，接受同一功能带的补丁）、PowerShell 7 和 uv。uv 按项目约束管理 Python 3.12 或更高版本。编译服务端不需要客户端、数据库或 IDA。

```powershell
uv run --frozen task setup
uv run --frozen task services:build
```

构建本地登录器还需在 `PATH` 提供目标为 `x86_64-w64-mingw32` 的 GCC。运行登录器时选择自己安装的客户端目录，启动脚本在 `work/runtime/` 准备独立运行副本。

代码按角色、场景、连接和持久化职责分在各服务与共享工程。目录与公共接口从[项目布局](layout.md)和[服务端复用约定](server-reuse-contract.md)查起。

## 从客户端准备 Data

使用匹配 Steam `18.0.1.62` 的 Aura Kingdom Impact 安装。准备工具校验程序与资源索引的完整 SHA-256，再发布 `work/runtime/Data`。

```powershell
uv run --frozen task server:data:prepare -- --install "D:\Games\AuraKingdom_Impact"
uv run --frozen task server:data:supplement -- --install "D:\Games\AuraKingdom_Impact" --report work/exports/data-inventory.json
dotnet run --project src/tools/Impact.ClientData -- server-data-check
```

目录中的 `db` 保存原始配置表，`scene` 保存场景和事件脚本，`NodeMap` 保存碰撞地图。目录清单记录来源和哈希。准备工具可通过 `--exports` 复用同版本的原始导出，准备过程会拒绝覆盖已存在的 `Data`。既有部署将 Map 应用配置的 `clientDatabaseFile` 字段改成 `clientDataDirectory`，标准目录值为 `../../Data`。

补齐命令核对所有包索引条目，从资源头识别配置、场景、演出脚本、多语言表及 `PathMapVer0001` 寻路资源。寻路文件位于 `Data/NodeMap/extra`，名称通过当前场景名及客户端包索引核对，供离线核对寻路资料。未能还原原始名称的文件使用资源哈希命名。场景、配置及演出时间由目录加载器读取，地图关联继续由当前 `C_Node` 表定义。

默认服务端构建不包含 SQLite 包。旧资料导入和历史兼容测试使用 `-p:HxsySqliteCompatibility=true` 和独立输出目录，例如 `-p:HxsyBuildRoot=work/build/sqlite-compat/`。

### 解包客户端 NFS

在项目根目录运行。`--names` 可传入旧客户端的 `GameDataFileList.txt` 或每行一个虚拟路径的 UTF-8 文本，可重复指定。可选的 `--data-manifest` 提供已验证的当前资料名。

```powershell
python src/tools/nfs_unpack.py --install 'D:\SteamLibrary\steamapps\common\AuraKingdomImpact' `
  --data-manifest 'work/runtime/Data/manifest.json' `
  --names '..\客户端\FFOnline\GameDataFileList.txt' `
  --output 'work/exports/nfs-impact-18.0.1.62'
```

加 `--list-only` 只核对容器条目并生成 `manifest.jsonl` 和 `summary.json`。完整解包把通过当前包索引哈希验证的路径写到 `named/`，其余文件写到 `unknown/`，文件名使用包索引哈希。清单记录名称来源、包内偏移和解包结果，完整解包还记录每个文件的 SHA-256。路径大小写沿用名称来源。

中途断开时，对同一输出目录重新执行并加 `--resume`。如果已有 `--list-only` 生成的清单，可用 `--plan` 指向该目录，并选择具有同一 `packageindex` 指纹的本地容器副本。提供 `--data-manifest` 时，缺失的容器条目也可以使用经过长度及 SHA-256 验证的 `Data` 原始文件补齐。

### 客户端更新时

- 只有 `packageindex` 改变时，有可能仍然使用同一套客户端程序。先对比新资源的来源、哈希、字段和缺项，通过复核后再更新资源绑定。版本号相同也按这个流程处理。
- `game.bin` 改变时，先核对新客户端的登录、协议和对应业务字段。已有的协议结论和旧库的字段证据按原样本保留。

在两种更新情况下，都可以先用同一个入口收集候选资料。程序用仓库的定位清单寻找客户端安装中的新资源，在 `work/samples/` 和 `work/exports/` 留下独立样本。`update-report.json` 标出变化和缺项，`reference/summary.json` 记录本次实际资源来源。加上 `--check` 可预览候选计划而不生成样本。

```powershell
uv run --frozen task client:reference:bootstrap -- --candidate --install "D:\Games\AuraKingdom_Impact"
```

首次支持新修订时，按报告检查资源位置和字段证据，核对程序变化涉及的协议，更新 `config/client-reference-steam-20250402.json` 与 `ClientResourceIdentity` 绑定，再从该版本安装准备 `Data`。离线研究库仍可使用 `client:reference:bootstrap`。

## 初始化自己的 PostgreSQL

在自己的 PostgreSQL 实例创建一个专用空数据库及连接账号，使该账号能创建 schema 并拥有后续创建的表。`setup` 会创建 `work/runtime`。首次配置时从模板复制以下文件，填好自己的连接信息。已有配置按需核对和编辑。

```powershell
Copy-Item config/postgres-test.example.json work/runtime/postgres-test.local.json
Copy-Item config/business-database.example.json work/runtime/business-database.local.json
```

模板的 `test` 字样沿用本机连接文件命名。用于独立研发时把 `allowTestSchemaCreationAndCleanup` 设为 `false`。以下示例使用 `hxsy_business` 和 `hxsy_mall`。先在运行选择文件中把 `businessSchema`、`mallSchema` 改成同一对名称，保留 `optionsFile` 指向自己填写的本机连接文件。

```powershell
uv run --frozen task server:postgres:init-empty -- work/runtime/postgres-test.local.json hxsy_business hxsy_mall
```

空库入口在同一事务内建立两套 schema 和基础元数据。已存在用户 schema 或对象的库会被拒绝，因此成功后再次执行也不会重置数据。账号、角色和商城配置按后续游戏或 GM 入口自行建立。已有业务数据的环境使用对应升级入口。

## 首次启动五服务

完成静态资料和 PG 初始化后，在工作区依次执行以下命令。

```powershell
uv run --frozen task services:build
uv run --frozen task services:config:applications -- -SelectFleet
uv run --frozen task services:deploy -- all
uv run --frozen task services:up
uv run --frozen task server:status
uv run --frozen task launcher:run
```

如果只编译阶段已生成最新完整构建，直接从 `services:config:applications` 开始。首次配置生成各服务本机配置、内部密钥、默认场景活动配置和五服务选择标记，并将运行配置与构建绑定。正常开发更新按[五服务部署约定](multi-service-deployment-plan-20261014.md)执行。

本地SDK的任务传送开关修复需完全退出旧客户端后由启动器重新准备副本；公会初始化走World连接并携带职级/权限向量，不能只复制Map服务或继续用旧SDK。见[新角色实机跟进](../findings/newbie-guild-travel-20261214.md)。

现有旧库安装本轮更新须在停写窗口再次执行 upgrade-guilds（metadata_json）与 upgrade-player-mail（附件/金币/付款字段），再完整部署五服务；两个命令幂等，保留既有公会、邮箱及待收数据。新库schema已同步。见[邮件资产](../findings/mail-assets-20261214.md)。
