# 商城更新：授权异常恢复与五服务启动（2026-10-17）

前置正常排空失败保留在[更新受阻记录](mall-update-drain-blocked-20261017.md)。用户随后明确授权：
“允许异常恢复并更新启动”。该授权覆盖终止准确旧五服务及按异常恢复流程更新启动，
没有将旧操作改判正常保存，也没有宣告商城领取故障已经修复。

## 执行范围

1. 重新inspect五服务，以各自host配置的deployment、state里的PID/启动UTC ticks及实际进程命令行中的运行DLL路径核对准确目标。
2. 按Gateway26760、Login13768、Map9188、Game11448、Archive17784顺序终止已核对的旧进程，逐个等待退出。
3. 执行Service.Manager recover-crashed all，为旧五实例生成crash-retired记录；safelyStopped仍为false，原state、drain根、Archive持久回执及owner fence保留。
4. 复用刚完成的完整生产构建，执行local_services.ps1 -Mode deploy -Target all：刷新build pin、复制完整依赖、按既有管理器顺序启动。
5. 10:47:15核对五服务全部authenticated/Ready/AdmitsNewWork；新进程健康快照未决均0。
   这仅说明新进程当前健康计数，不代表旧商城根已经重放、交付或结案。

未重复构建或运行回归，未改玩家订单/余额/库存，未执行备份、迁移或清空恢复记录。
GM网页服务与客户端未更新。

## 运行核对

| 服务 | PID | 新实例 | 对比构建文件数 |
| --- | --- | --- | --- |
| Archive | 27132 | 0575135e-ef4d-4244-baed-44dbe9335400 | 54 |
| Login | 33424 | 2f6ec544-a8ee-4775-8a5e-c770e44e2a40 | 15 |
| Game | 31596 | 1dff8b17-a07f-4620-ace9-eb46a2406eee | 58 |
| Map | 32700 | 80c4f51b-5826-4413-950e-406747d8262f | 52 |
| Gateway | 15524 | e3837f25-429e-4720-bfe2-b4b2241a3f09 | 17 |

196个文件逐个SHA256与对应生产构建一致；Gateway15524拥有127.0.0.1:6545–6548监听。
运行Impact.Game.dll SHA256仍为`93B21D94CD0C86824625DA8CB255489231897F0D262B40D66C5E4E3DCBC7953F`，
包含现代商城领取入口。此次重新发布本身没有修复此前P0001/退休版本冲突。

操作证据为work/logs/20261017/mall-abnormal-recovery-targets.json与mall-abnormal-recovery-verified.json；
各服务新日志按上述实例保存在同日services目录。管理脚本最终退出0、输出STEP=health。

## 剩余边界

登录与服务准入已恢复。商城领取的Archive库存写入异常、旧严格根解析与角色退休版本冲突继续保留待修；
没有自动领取真实订单或做实机验收，不能宣布领取正常。普通玩法尚未保存的内存进度可能因本次授权异常终止丢失，
没有将该风险改写为已保存或确定丢失。
