# 任务卡开窗后被NPC关闭回包重置（2026-10-13）

## 故障与修复

用户反馈当前任务不能接取。运行日志`work/logs/20261013/local-server-214719-480.out.log`中，角色191在22:48反复发送任务卡点击，服务端每次打开3227的state1/context0窗口；随后连续处理actor0关闭NPC请求并发送S19722关闭对白。没有接收到确认接取的state1，也没有任务资格／资产事务拒绝记录。这是窗口展示与关闭顺序问题，不应通过直接接取3227、放宽条件或修改玩家任务记录解决。

原`HandleNpcInteractionAsync`为每个actor0发送`NpcInteractionPackets.CloseDialogue()`，只保留服务端`questWindow`。当前客户端会同时重置本地任务上下文，保留服务端字段不足以维持确认入口。

现按公共窗口状态处理：清理NPC菜单与商店上下文后，若仍有服务端打开的任务窗口，则不发送NPC关闭回包；没有任务窗口时继续发送原生关闭包，保留原NPC复位能力。任务确认仍需要同会话一次性窗口及原资格重验，接取／交付、防重、内存接纳和后台保存规则未放宽。没有新增任务ID例外、数据库轮询、协议字段或迁移。

## 当前Impact证据

本轮先执行`ida:check`，实际端点`http://192.168.1.9:13336/mcp`。模块game.bin，基址`0x140000000`，完整输入SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；与当前18.0.1.58样本一致。没有将V15当作当前UI证据。

- S19722消费者`0x140407FA0`：header=-1、空菜单、close=1时发送NpcTalkWnd UI1002，关闭参数为1。
- NpcTalkWnd处理器`0x14091F260`：UI1002转`0x140919C30(window,true)`；后者调用UI211。UI211清掉任务上下文`window+768`及关联字段，同时恢复NPC交互标志`window+791=1`。UI87开任务窗口时则写入该任务上下文，并将`+791`清零。
- QuestWnd处理器`0x140924D90`：实际本地关闭UI1002已有向NpcTalkWnd发送UI211的路径。手动关闭与任务卡开窗尾随的actor0不同，不能把每个actor0都当作客户端需要强制复位。
- S14457消费者`0x14040A670`及上述两个UI处理器本轮通过MCP重新读取；原始结果在`work/exports/quest-window-close-20261013/`。未读IDB文件或绕过MCP。

## 最小复现与检查

只执行新增`Quest card native close ordering and memory acceptance regression PG`：在当前选定开发PG业务schema准备一个本次命名账号／角色，启用与当前服务相同的内存资产入口并通过真实TCP传输验证以下序列：

1. 无任务窗口的actor0仍返回原NPC关闭包。
2. 卡片op9只打开任务，不提前接取；紧随两个actor0不再返回会清任务上下文的关闭包。
3. op1确认后普通任务Active与回执正常，窗口消费后的actor0仍可复位；重复确认拒绝。

2026-10-13 22:58复现通过（selected=1/passed=1/failed=0），日志`work/logs/20261013/quest-card-close-repro.log`。测试直接使用开发库，没有GUID测试schema／全库复制；仅本次命名账号及其角色被清理，未改用户角色191及其任务记录。入口登记为`server:quest:window:repro`，用于显式最小故障复现，不挂到普通部署或默认回归。

必要编译0警告／错误，修改生产文件`ZoneSession.cs`的reuse检查通过；既有NativeQuestSessionTests同步“关闭包必须在开窗前，开窗后不再回关闭包”的断言，本轮没有执行该整组生命周期回归。其他同类任务、手动取消后继续NPC对话／商店、后继窗口与真实客户端显示列为待集中测试／实机核对，不能用这个最小TCP通过替代全部UI验收。

本机uv默认缓存访问拒绝时使用工作区内缓存／临时目录，MCP预检与查询仍走规定端点；`doctor`通过。首次Task部署因本机PowerShell签名策略未执行，随后使用同一个部署脚本，仅对该子进程指定执行策略，没有修改系统策略、重复编译或执行数据库升级。

## 开发运行更新

2026-10-13 23:00（Asia/Shanghai）复用本次完整构建，经现有`local_server.ps1`停服、等待资产保存排空、复制完整构建及依赖、启动并确认端口／health。PID38600，运行DLL为`work/runtime/server/5419529d82044bbabadc98aacbef2273/Impact.Server.dll`，SHA-256 `4b94585e441499037261f2d43686acd1b49ee22a71de386b5f552095fb622d49`。6545–6548均由该进程监听，health=ready，启动stderr为空，内存资产启用已确认。没有更新GM／登录器／客户端／IDA，也没有追加功能测试、全库探针、迁移或备份。

部署日志`work/logs/20261013/quest-card-close-deploy-process-policy.log`；独立运行确认`work/exports/quest-window-close-20261013/runtime-ready.json`。外层命令输出捕获仍未结束，以实际脚本READY、运行身份及健康确认记录为准，不为结束捕获终止已正常运行的服务进程。实际客户端需重新登录核对接取窗口与确认按钮，尚未把最小TCP验证登记为实机反馈。
