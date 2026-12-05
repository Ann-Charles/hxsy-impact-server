# 副本公共链五服务完整部署（2026-10-17）

用户本聊天明确授权“全量部署一下吧”，撤销此前暂不更新限制。执行时间：2026-10-17T15:36:20+08:00。

## 实际更新

按现行五服务流程执行一次生产依赖图增量构建（`Hxsy.ServiceFoundation.slnf --no-restore -m:1 -nr:false`，0警告/0错误），管理器`down all`正常排空五服务，5个stopped=true、forced=false；停止后刷新准确build pins，`deploy all`复制每个宿主完整产物/依赖到新独立快照，随后`up all`按依赖启动。未重跑测试项目/回归，复用[正常击杀公共链最小复现](../implementation/quests/quest-dungeon-normal-chain-20261017.md)及前批有效记录。

本批没有DDL、业务数据补丁、GM/登录器/客户端/IDA更新，也没有额外备份或全库巡检。运行配置密钥及已选PG目标保留。完整构建会携带当前工作区已有源码及依赖，不只替换单DLL。

## 运行身份与文件核对

| 服务 | PID | 实例 | 宿主SHA-256 | 完整文件数 |
| --- | --- | --- | --- | --- |
| archive | 30024 | `d45588a0-a018-48b7-8480-c78367a3a994` | `21011ca6e2ce7363112db6d16afd4123c4cb2d1ea6849529fcb497bad641044c` | 54 |
| login | 10780 | `52934a84-3536-4ebc-a97d-77f5adcdf723` | `d7ac603e52a4155a154e8b598aba40001a58539ff9aad1a33d4b5f7108944762` | 15 |
| game | 31516 | `0a5895f6-1e23-4f53-b3d8-584cb12b1fa0` | `782b6b3dd41d2342529dd2cba2962165054b21778566e6c6dcc13a60a8938fb6` | 58 |
| map | 40072 | `350491f7-1b2b-4a95-9644-5230d25bd69b` | `1105b016c61a21672076260ef946f85ab5402585fb80c711066aeb6eb3ea658a` | 52 |
| gateway | 32696 | `30f16737-bd33-4d8a-b532-18e48b625f3f` | `fbf1270cb902b51e7cf1d2862aa3846596ddd589074c60f9e668b23b9a432276` | 17 |

五服务共196个构建文件逐个与运行副本核对SHA-256一致，宿主hash与认证health/build pin一致。Game/Map安装本次任务副本源码及共享Core。每服务精确快照路径和完整hash清单在`work/logs/20261017/quest-dungeon-deploy-files.json`；不复制本机秘密配置。

## 健康及启动观察

最终`inspect all`确认五服务running/ready/authenticated均true、State=Ready、UnresolvedOperations=0。Gateway PID32696监听127.0.0.1:6545–6548；管理端口6601 Gateway、6602 Login、6603 Game、6604 Map、6605 Archive分别归属上表PID。`http://127.0.0.1:6545/health`返回`status=ready, role=Gateway`。

Archive/Login/Map/Gateway stderr为空。Game在并行冷启动期间保留了GameConfigurationRead RPC的InvalidDataException：Map请求配置时Game kernel/准确Map桥尚未就绪，`GameApplication.cs:117..121`拒绝该早期请求。最后一次15:34:02，Game随后完成character-assets-ready，Map和Gateway进入Ready；最终核对时stderr仍为24900字节，没有继续增长。原错误保留，未改写为空或假称启动无错误。此批未修改启动重试/日志策略。

`up all`管理器已退出且精确五宿主已Ready；调用工具的原PowerShell会话尚未返回退出码（会话结束原因未另行追查），没有为结束工具会话强行终止任何服务。实际部署成功依据为独立最终认证inspect、精确进程/文件hash、监听及HTTP健康，不依赖该会话的退出码。

## 原始日志与验收边界

全部本地产物在`work/logs/20261017/quest-dungeon-deploy-*`：before/final.json、build.log/.err、down.log/.err、pins.log/.err、copy.log/.err、up.log/.err、files.json、ports.json、http-health.json。最终认证健康/端口核对不执行购买、发物或任务探针。

本批已运行更新；出生动作、护血结束及正常击杀/奖励/后继源码已进入运行副本。客户端实际连贯演出、普通行走/出口、跨进程玩法及重登恢复仍待实机/集中测试；Ready不等于完整任务通关验收。玩家可重新登录开始复测。
