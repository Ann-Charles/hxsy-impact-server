# 六职业第二批启动失败与保留状态 2026-10-18

本记录属于[十职业集中目标](../../findings/ten-profession-eidolon-boss-20261018.md)的实际更新故障，不将其归因于职业战斗，也不改写首批正常发布与已有原生结果。

第二批公共修复必要生产构建`work/tmp/ten-profession-fix002-production-build.log`为0警告/0错误。原五服务正常down/完整copy完成，`normal-down.log`五个原根均真实完成、forced=false。处理者调用`services:config:applications`时漏传`-- -RefreshBuildPins`，已有配置按脚本约定保留，Game/Map使用旧互联build pin。`start.log`中Archive先Ready、Login启动，Game/Map随后以ServiceRpcException在握手challenge前关闭，管理器拒绝继续启动Gateway。

## 已确认事实

- 原启动错误：`work/logs/20261018/service-manager/failure-1815320446455-f0d31876e9dd483f95aea0d35cb41023.json`；管理器诊断`Service cannot admit new gameplay while original recovery/drain remains owned.`，Game/Map原stderr各指向真实ConnectMap/ConnectGameStartupAsync。
- 正常down继续沿原根，Login、Game、Map均Drained/Unresolved0；Map Quiesce未完成，原件`ten-profession-fix002-partial-start-normal-down.log`与`failure-1816202197165-51062b2cad7f47ada764e99830ac647a.json`保留。没有将Drained写成SafelyStopped。
- 源码根因：Map.StopCoreAsync再次await已faulted的startupPeer，仅处理OperationCanceledException，原ServiceRpcException在资源实际Stop前重抛，已缓存applicationStop永久fault；不重试新根、不伪造完成。此故障与战斗无关，实际Map runtime尚未初始化，不存在这代角色接纳。
- Game和Login随后各按既有原根正常stop完成，forced=false；Gateway本轮从未启动。
- `work/tmp/ten-profession-fix002-failed-start-fleet.json`认证快照：仅Map PID6116、instance `e5ce0902-7a38-4215-99f0-2efbfd29e4cf`保留RecoveryRequired/未决0，Archive PID16984、instance `a004b056-6648-45db-b0f1-83eec86e3d23`仍Ready/未决0。Map主DLL `de0c2a7965616b7c85b3fb1d810e5bfbc5dfc02159974fdcaf3497f3f5eed77a`，Archive `f10dfb30362dc9db27f29c9f4c24f179605f2037d279f0ba7436fbcfcd720862`。
- 故障所需的定向PG只读核对`ten-profession-fix002-incident-owner-state.json`仅查询本批2958–2967十角色及对应load/release回执：全部has_owner=false、lease0、saved_sequence=confirmed_sequence、各自当前epoch有真实Confirmed ReleaseOwner。未清owner或改任何业务行。首次辅助Python未安装psycopg失败，随后只在隔离uv工具环境加载依赖成功，未修改项目依赖。

## 修复与恢复边界

`scripts/dev/configure_services.ps1`现对默认保留模式核对实际已保留的互联/native构建pin；与当前完整构建不符时提前给出明确错误，要求停服后使用`-RefreshBuildPins`。PowerShell语法检查通过，使用现场旧配置的最小复现已准确拒绝，原件`ten-profession-fix002-pin-preflight-repro.log`；没有在运行中刷新pin。

Map部分启动失败后的真实资源收尾修复进行中：只能观察已settled启动异常，仍须实际执行全部Stop/Dispose、保留cleanup失败和未决根；不得放松认证、把未完成启动当作完成或把故障停止改写为正常。

本轮战斗验证已停止。依据五服务契约第9节“异常终止只能在明确授权和准确目标核对后执行”，当前尚未异常终止进程。既有`recover-crashed all`要求所有实际宿主已停止，Archive正常stop又要求Map实际退役；准确异常恢复方案为保留上述原件与原根，重新核对两个存活实例/PID/启动时间，取得授权后终止这两个准确目标并执行原全fleet crash-retirement；之后刷新pins、发布完整修复依赖、启动和健康/47依赖/端口核对。用户账号、角色、装备、源神与进度不删除，原异常记录不标为正常停服。

## 授权与实际恢复结果

上述段落保留请求前状态。用户随后在本目标明确回复“后续全部授权”，覆盖本目标后续必要恢复、更新和验证，不再逐次请求。`work/tmp/ten-profession-fix002-recover.ps1`先只读核对过准确PID、实例、启动时间、运行DLL、认证及队列；获授权后执行时再次定向核对十真实角色的Confirmed/保存前缀，再仅终止Map6116与Archive16984，原`recover-crashed all`实际成功。`work/tmp/ten-profession-fix002-recovery/`保留执行前fleet、plan、owners和crash-retirement；原故障和原drain根保留，没有改写SafelyStopped或清owner。

[公共部分启动收尾修复](../implementation/services/partial-start-stop-retirement-20261018.md)已完成必要Map/Game隔离编译、3文件reuse及纯Task最小复现。新的生产`retirement-production-build.log`为0/0，恢复后使用`services:config:applications -- -RefreshBuildPins`，再复制完整依赖并启动均实际成功。`work/tmp/ten-profession-fix002-deployed-{fleet,dependency-hashes,ports}.json`及verify.log确认五服务认证Ready、47项依赖与完整构建相符、Gateway四端口正常、UnresolvedOperations=0；该次保存快照五角色Pending实际也均为0，但检查器本身只要求UnresolvedOperations=0；两种依据分开记录，不据此改回执或重做保存。没有重跑测试套件、DDL或全库巡检。该发布只证明运行更新，六职业失败项与Boss仍须单独真实验证。
