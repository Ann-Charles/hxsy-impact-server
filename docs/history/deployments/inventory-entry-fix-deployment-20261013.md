# 进场卡住修复运行更新（2026-10-13）

用户在本聊天授权“更新重启”。19:33（Asia/Shanghai）完成必要生产增量编译、停服、复制完整构建/依赖、启动及独立确认；未运行新的功能测试或回归，未编译测试项目，未执行数据库升级、备份或全库巡检。

首次部署脚本复用了已有19:29构建，短暂启动PID23484。核对发现还有更新源码，已补一次必要增量编译（0警告/0错误），再用明确 `-UseBuildDirectory` 部署。PID24228和23484均已退出，最终运行以下副本；不以短暂运行版本作为本次完成身份。

| 项目 | 最终确认 |
| --- | --- |
| PID | 35452 |
| 确认时间 | 2026-10-13 19:33:47 +08:00 |
| DLL | `work/runtime/server/9ecfb0101f2d47dca907d62fd38bd9fc/Impact.Server.dll` |
| SHA256 | `42edeb3da124b518e8c1325394e905a9d58544f5285edc97a98bc9ac634bfa56` |
| 构建与运行副本 | 哈希一致；脚本核对完整运行依赖复制 |
| 6545–6548 | 全部由PID35452监听 |
| `/health` | `ready` |
| 场景 | S002加载完成，共享场景与普通战斗运行入口已启动 |
| 启动错误日志 | 确认时为空 |

日志：`work/logs/20261013/local-server-193321-098.out.log`、`.err.log`；独立确认 `work/logs/20261013/inventory-entry-fix-deployment-confirmation.json`。

本次包含[通用冻结库存保存修复](../implementation/scene/scene-entry-frozen-inventory-save-20261013.md)及[离场施法者效果到期修复](../implementation/combat/combat-effect-departed-caster-expiry-20261013.md)。此前故障最小PG重载及效果生命周期验证结果继续复用；未因更新而重复运行。旧进程中的失败资产隔离状态随进程结束，重新登录从最后成功保存的PG结果加载；失败批次中的未保存换装不宣称已恢复或持久化。真实客户端进场与图标仍待用户重连核对。
