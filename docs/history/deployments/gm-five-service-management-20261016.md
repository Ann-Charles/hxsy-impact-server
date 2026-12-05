# 五服务 GM 管理入口部署启动（2026-10-16）

## 授权、前态与处理

用户在源码交付后明确要求“部署启动”，本次范围为五服务、配套管理器和 GM。复用[原实现及编译记录](../implementation/tools/gm-five-service-management-20261016.md)，不重复编译业务/测试依赖图、不跑全量检查或功能回归、不新建备份、不执行 DDL/数据库探针。

部署前实际五服务和 GM 均无运行进程，6545–6548、6580、6601–6605 无监听；五服务留下 `Lifecycle=Active / SafelyStopped=false` 的旧状态。Game/Map 已完成的旧 drain journal 属于其它实例，不能作为本批实例的正常退出证明。原状态、日志和 journal 全部保留。

为处理这项实际启动阻塞，管理器补充显式 `recover-crashed all`：先同时取得全部管理操作锁、核旧 PID/创建时间不存在、取得全部独占进程生命周期租约，再按原实例保存不可变 crash-retired 记录及原状态/hash。记录仍声明 `safelyStopped=false`，不把崩溃改成正常排空；只允许同一旧状态经明确恢复后进行部署。新实例继续使用原 Archive 持久回执、归属租约与 journal 恢复链。该记录不证明旧普通未保存进度或 volatile 共同结果已恢复。

`RequireStopped`、Archive 依赖停止守卫和构建 pin 更新校验复用该准确退役记录；PID/租约仍存在时拒绝恢复。新增 `services:recover:crashed` 为明确运维入口，不接入自动失败重试。管理器为本次故障修复单独必要增量编译，0 警告、0 错误。相关两份 PowerShell 脚本 AST 及变更空白检查通过；崩溃恢复功能的其它故障组合待集中测试。

GM 启动脚本另修复五服务模式仍调用旧 Archive 启动器的问题：已选择 fleet 时改用 `local_services -Mode start -Target archive`，局部子进程 `ExecutionPolicy Bypass`，不改变机器策略；本次复用已启动 Archive，没有启用旧组合/旧 Archive 副本。

## 发布流程与实际结果

执行明确全 fleet 崩溃退役 → `local_services -Mode deploy -Target all`（停止检查、刷新 build pin、复制完整构建及依赖、依赖顺序启动、鉴权 Ready）→ GM 独立完整副本启动。没有强杀游戏服务、改写正常停服标志或删除业务恢复记录。

截至 2026-10-16 19:46（Asia/Shanghai），五服务均 `running=true / authenticated=true / Ready`，管理器报告 `fleetReady=true`。

| 服务 | PID | 实际运行入口 SHA-256 |
| --- | --- | --- |
| Archive | 18772 | `d7cecd54c8b9fa7740d8a2b7b3c8882264029cb64491286cb3fcf86843bf5cac` |
| Login | 30836 | `24a5720a0ddc42320a50a9e3b94b4cd08ae6cb8c07e712d07f4dc9621c06620c` |
| Game | 26772 | `db602bb2b07a5d6c79a0395d8b06a57079db0f1b90341dbfe44f89ee01126989` |
| Map | 19104 | `25fe75d592587599b63a775a30341d8039cfde3de8ddf6c399d9a64cab694c20` |
| Gateway | 33300 | `c9a3a2b635f8538a4825b00336d1efa2e4fc5331a34909c7555a561a7dc603a1` |
| GM | 15604 | `ec4f284a923a11e9644701145c54c7f1151f83b37df5b4c9e02fd66407d5f643` |

五宿主运行入口 hash 均与准备构建一致；管理器复制完整依赖时逐文件核 hash。GM 复制完整构建，另核入口/deps/runtimeconfig/共享程序集/三个页面脚本共 10 个关键文件一致；GM stderr 为 0 字节。

监听核对：Gateway 6545–6548 均归 PID 33300；GM 6580 归 PID 15604；五角色控制 6601–6605 分别归准确角色；Archive 6590/6591 归 PID 18772。均为 127.0.0.1。

GM `GET /api/gm/status` 为 `mode=local-resources, connected=true, storageProvider=archive/postgresql`；`GET /api/gm/server?refresh=true` 五服务 Ready；`GET /api/gm/presentation/online` 成功，当前 0 角色，不据此宣布在线角色操作验收。

`GET /api/gm/configuration` 成功，数据库版本 15；Game/Map 的 loadedRevision 均为 15，loadedHash 与保存快照均为 `97664df1ae1c90708fd8575016564aef08eb013664b24ff5f1078f0fa99c2774`，两者 `applied=true`。本次不改配置值、不执行配置保存/显式重载、发物、购买或表现命令。

## 原始记录与未验边界

- `work/logs/gm-five-service-predeploy-status-20261016.json`
- `work/logs/gm-five-service-crash-retirement-20261016.log`；准确旧实例 `.state.json.crash-<instance>.json` 留在各角色 `.leases` 目录
- `work/logs/gm-five-service-recovery-manager-build-20261016.log`
- `work/logs/gm-five-service-deploy-20261016.log`
- `work/logs/gm-five-service-gm-start-20261016.log`
- `work/logs/gm-five-service-postdeploy-status-20261016.json`
- `work/logs/gm-five-service-artifacts-20261016.json`

源码阶段待集中测试清单继续保留，尤其发物事务与断线恢复、非空在线角色/表现、配置保存和显式重载、单角色启停、崩溃恢复各故障组合；健康/读取检查不替代这些功能或实机验收。
