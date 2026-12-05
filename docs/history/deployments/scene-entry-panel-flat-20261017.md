# 入场面板元数据修复发布（2026-10-17）

用户明确回复“更新并重启”。本批已发布[公共入场修复](../implementation/services/scene-entry-panel-flat-metadata-20261017.md)。2026-10-17T12:52:58.5695811+08:00认证采样五服务全部Ready，UnresolvedOperations均为0；实际御神兔登录/入场画面待用户验证。

## 构建与文件

复用修前失败、修后冷重入单组及当前角色只读数据复现，不因部署重新运行测试或做PG探针。执行一次`dotnet build Hxsy.ServiceFoundation.slnf --no-restore -v:q`完整生产增量构建，0警告/错误；随后刷新准确build pin、`deploy all`复制完整构建及依赖、`up all`启动。

核对196个运行文件：Archive54、Login15、Game58、Map52、Gateway17。各宿主SHA256与构建一致，Archive/Game/Map的Core均为`93C175C0CE8BD52436703FA8F58B58D13B4FC70AC4905CFDDFFE767026EB8176`，与本批修复验证构建一致。6545–6548均归新Gateway；6601–6605分别归准确服务进程。没有结构升级、账号/角色写库、全库检查、备份或更新GM/客户端/登录器。

| 服务 | PID | 宿主SHA256 |
| --- | --- | --- |
| Archive | 7548 | `d7fe9cae777d67c690699ddd069ccebcc55332b278e68f545e07d4102c356c82` |
| Login | 36940 | `c7f8c842be7749f61035540cefd1d3985d42c21847f0405edd6841e7924fbe49` |
| Game | 34348 | `f8a56e3e69a296574a4ce527b6314e348f01064eabe2a9f776391e682aacbe93` |
| Map | 35764 | `7ddf0d49d007966622a209b41f18e28dc0b10de20cba37bee665b5978d0f8218` |
| Gateway | 29968 | `91c7febf3418da3057dfc577f53f37f145fd70c9c4c71961444201bb9fb76f0a` |

## 原停止失败与异常恢复

正常`down all`在旧Gateway排空失败：原御神兔入场根尚保留，Game scheduler owner已隔离，Gateway的原排空请求不能共同完成。管理器返回失败，没有把超时/未知当作保存成功，也没有替换活进程文件。

在本次更新重启授权范围内，先核对全部五个旧PID、启动UTC ticks、instance和实际宿主路径，再按Gateway→Game→Map→Login→Archive结束旧实例。保留旧排空根、所有存档回执、pending和owner fence；没有手改归属或删除运行日志。随后`recover-crashed all`登记原实例异常退休，保留原state/hash和`safelyStopped=false`，再使用PowerShell7运行既有configure脚本刷新build pin、完整复制与启动。

此批是**异常恢复重启**，不是正常保存停服；未保存的旧内存状态没有被记为Committed。异常终止记录和原排空失败均保留，后续实际角色数据/客户端表现仍需按范围确认。正常排空遇失败入场根无法收尾的机制未在本轮修改。

启动Game stderr保留Map在Game应用尚未就绪时的`GameConfigurationRead`拒绝/重试记录。最终Ready及未决数为0不能用来抹掉这些启动记录，也不能代替角色入场验收。

## 证据

`work/logs/20261017/scene-entry-flat-deploy-`前缀：`build.log`、`before.json`、`stop.log`、`after-drain.json`、`forced-recovery.log`、`crash-retired.log`、`pins.log`、`copy.log`、`start.log`、`after.json`、`verification.json`。新正文改前快照保存在`docs/history/snapshots/20261017/scene-entry-panel-flat-deploy-before/docs/`。
