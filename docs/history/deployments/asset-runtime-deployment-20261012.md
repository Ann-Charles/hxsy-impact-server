# 完整服务端部署与资产模式启用

2026-10-12，用户授权部署并启动，随后明确要求停止复验、直接完整更新服务端。13:51完成当前工作区服务端完整构建的独立运行副本更新及启动。

## 运行身份

| 项目 | 当前值 |
| --- | --- |
| 进程 | PID19120 |
| 运行DLL | `work/runtime/server/e2d2868790d54244804ce05497c34b94/Impact.Server.dll` |
| SHA-256 | `9D68492FB349C75FBFC4031EC8AB5002893DFBBE2042BEDEC9DC4B84CE58F5B9` |
| 业务schema | `hxsy_business_20261011_220513` |
| 商城schema | `hxsy_mall_20261011_220513` |
| 监听 | 6545、6546、6547、6548，均归属PID19120 |
| 健康 | `http://127.0.0.1:6545/health` 返回 `status=ready` |
| stderr | 空，0字节 |

完整服务端程序集及运行依赖由 `server:start` 复制到新的独立运行目录，运行DLL与公共最新构建哈希一致。旧运行副本保留原位。此次是游戏服务端部署，不替各模块宣布客户端实机或百人容量验收。

## PG资产扩展

部署前只读确认当前选择为PG，业务标记ready，资产扩展尚未安装，四类资产版本触发器数量0。初始账号端口未监听；准备期间工作区管理入口出现PID22924，其DLL已与最新公共构建一致，但日志没有启用资产模式，普通奖励仍使用后台严格事务。因此停掉这个已核对的工作区服务进程，安装扩展后重新启动，以实际启用新模式。

使用已有显式入口：

```powershell
uv run --frozen task server:character-assets:upgrade -- work/runtime/postgres-test.local.json hxsy_business_20261011_220513
uv run --frozen task server:start
```

增量升级在事务中增加角色资产头、批次回执、版本/归属函数和库存、容器、货币、进度触发器；没有重新迁移业务数据或切换运行目标。连接凭据继续留在忽略配置中。

启动日志明确出现 `character assets ready: logical partitions, ordered memory purchases and deferred PG batches enabled`，确认普通购买和普通战斗资产的后台保存模式已启用。运行日志明确使用上述业务及商城schema；只确认安装和启动健康，没有调用生产购买、发物或修改角色数据做测试。

包含当前工作区的角色资产入口、普通购买/战斗保存、死亡奖励交叉修复和任务即时目标投影等完整构建。模块范围分别见[普通战斗资产](../implementation/combat/combat-memory-assets-20261012.md)、[死亡奖励交叉核对](../implementation/quests/death-reward-async-overlap-20261012.md)、[任务资产投影](../implementation/quests/quest-live-assets-projection-20261012.md)。商城等严格事务以及尚未实现的统一应用WAL边界保留；本次部署没有新增限购一次实现。

## 验证与记录

服务及部署构建0警告/0错误。用户要求停止复验之前已发出的四个对应PG组完成；之后没有追加功能复验或全量测试，只执行构建、显式升级、启动状态和健康检查。

原始产物：`work/exports/asset-runtime-deploy-20261012/`。`pg-before.json`为只读安装前摘要，`pg-upgrade.log`为升级成功记录，`start.log`为完整构建与运行副本启动记录，`deployment.json`为最终运行身份。临时探针与凭据不提交。

运行stdout：`work/logs/20261012/local-server-135126-633.out.log`；stderr：同名 `.err.log`。运行指针：`work/runtime/local-server.json`。用户可重新登录测试购买与战斗；后续发现问题按对应模块处理。
