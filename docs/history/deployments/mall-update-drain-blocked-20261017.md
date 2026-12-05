# 商城更新尝试：正常排空受阻（2026-10-17）

用户本次明确授权更新五服务。10:42执行生产依赖图增量构建，0警告/0错误；复用既有最小入口复现，不追加回归、备份或数据库迁移。

## 当前运行版本与新故障

本次开始前运行服务已由其他批次更新，不能继续沿用前一阶段“运行服没有现代领取入口”的结论。
运行Game与本次构建的Impact.Game.dll完全相同，SHA256为
`93B21D94CD0C86824625DA8CB255489231897F0D262B40D66C5E4E3DCBC7953F`，
运行文件包含ModernMallClaim、StrictInventoryAsync及OwnsZoneRoute。

原进程为Archive17784、Login13768、Game11448、Map9188、Gateway26760。
本次操作前Archive/Game/Map/Gateway已Degraded。Game10:40:05收到C43615，
10:40:06记录ArchiveRemoteFailureException，提示原PG结果未决；Archive对应根
`9e76c5ce-7aa7-4086-8b40-5b1154bb61f6`在MallClaimPrepared→ClaimCore→InventoryStore.Insert
发生PostgresException/sqlstate=P0001。记录仅能确认本次错误已进入库存写入阶段，不能以状态码推定已发货。
Game另有CommonRetire的CharacterAssetVersionConflictException，原根
`7bde895a-060f-44a7-8036-610fe513066a`保留。

日志分别为work/logs/20261017/services/下archive/55094257b3e4463baec9fc3953e03150、
game/4f9130f4839846beabfa5769c9edfdc1、map/11e4955cc3f4488bbcabee6b50606dab。

## 更新结果

执行scripts/dev/local_services.ps1 -Mode deploy -Target all。
管理器正常开始Gateway/Login/Game/Map排空；在Game/Map等待期间失败，
返回“Five-service down all did not complete; original ownership is retained”。
本次未进入复制、刷新build pin或启动阶段，未终止旧进程、清空订单、改写恢复根或绕过归属校验。

失败后原五服务进程保留；Gateway/Login/Game/Map处于Draining，Archive为Degraded，
新登录准入已关闭。最后核对未决数分别Archive1、Login0、Game2、Map1、Gateway1。
异常终止需按五服务部署约定第9节另获明确授权；正常更新授权不等价于允许丢弃内存未保存普通进度。

该次更新未完成。原领取入口已在运行版本内，但新的PG写入异常与退休版本冲突尚未修复，
重启本身不能作为商城领取通过的证据。实机领取、严格事务恢复与输出仍待验证。
