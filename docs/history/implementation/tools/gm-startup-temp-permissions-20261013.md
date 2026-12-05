# GM启动临时目录权限修复

2026-10-13，用户执行`uv run --frozen task gm:start`，NuGet访问用户临时目录中的配置锁失败。现场原锁文件已不存在，没有仍在执行的GM还原进程；未删除用户缓存、锁或NuGet配置。

## 修改范围

- `scripts/dev/build_gm.ps1`统一GM必要构建。NuGet scratch放`work/cache/nuget-scratch`，编译TEMP/TMP放`work/tmp/gm-build`；变量在构建子进程显式赋值并于结束恢复，不修改机器/用户环境变量。这样避免继承环境覆盖Task默认值。保持locked restore和no-restore增量编译，禁用构建服务器复用，避免旧构建进程携带旧临时目录。
- `Taskfile.yml`的`gm:build`调用上述脚本；GM start/stop/status使用本机已有PowerShell7的`pwsh`，不改变机器执行策略。Windows PowerShell5进程曾拒绝未签名脚本，PowerShell7执行同一工作区脚本成功。
- `local_gm.ps1`启动检查的HTTP超时由1秒改为5秒。GM状态会检查可选游戏服，预算2秒；游戏服离线时原1秒检测连续取消，误判GM启动失败并终止自身。GM查询/配置功能不应依赖游戏服启动。

命令仍为`uv run --frozen task gm:start`。仅更新GM运行副本，没有停止或重启游戏服、其他项目服务或IDA，没有数据库迁移/备份/数据修改。

## 本次故障所需的最小验证

NuGet还原成功；GM及其服务端依赖必要编译0警告/0错误。PowerShell两脚本语法检查、修改文件diff检查通过。doctor首次受用户uv缓存/临时目录权限影响，进程内改用项目缓存/临时目录后Workspace setup OK（仅握手检查IDA，没有分析）。

GM PID11432，日志`work/logs/20261013/gm-082727-802.stdout.log`；主页200，状态返回`storageProvider=postgresql`，现有业务/商城schema选择保持不变。商城页面对应查询成功返回5835条商品、revision4。游戏服未运行，`connected=false`为正常状态；在线发放仍需要启动游戏服并入场。

未编译测试项目、未跑功能回归/联测/压力或全量检查。当前商城限购和服务端管理页面随GM完整构建进入运行副本，业务功能仍待集中测试，不以主页/目录读取成功宣布其验收。
