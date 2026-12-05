# 武器专精显示修复部署（2026-10-17）

用户在本聊天明确要求“部署”，随后明确允许结束本次启动的故障进程并继续。完成时间：2026-10-17T12:40:42.9938134+08:00。五服务均已通过认证健康检查、State=Ready；本次修复已发布，真实客户端面板、技能说明、快捷栏及重登验收仍待执行。

## 发布内容与验证

复用[实现及最小复现](../implementation/combat/weapon-expert-presentation-fix-20261017.md)。`services:build`执行一次必要增量构建，0警告/0错误；未编译测试项目或重复运行功能测试。正常排空旧五服务后刷新build pin，`services:deploy all`复制完整构建及依赖，`services:up all`按依赖启动。没有执行DDL、数据库探针、备份或更新GM/客户端/登录器运行进程。

管理端口6601–6605及外部6545–6548均监听；五宿主运行hash与对应构建一致；Archive/Game/Map的Core和Client.Protocol依赖均与完整构建匹配。Core SHA256为`4CB1B2C1C126726FCC49A4D10723EA20712C58F67AE7A4BA027B1A8186D39A41`，与本轮有效最小复现产物一致。认证健康采样中五服务未解析操作均为0；Archive的Pending=1是瞬时运行采样，不宣称持续空队列。

| 服务 | PID | 宿主SHA256 |
| --- | --- | --- |
| archive | 37324 | `cb8df0b60e620e9584007e6b9c12fa805ae4f1d46591161068ad3922678c6c48` |
| login | 37636 | `c7f8c842be7749f61035540cefd1d3985d42c21847f0405edd6841e7924fbe49` |
| game | 17104 | `b531355c3cd4628c9937b6ed4eb14894f121a2e602169cd02bafb92b6f8eb11d` |
| map | 38664 | `bd3682c23afab769f305f8d2d471659013e2a1867acdc9b5272ff36aaebae2bf` |
| gateway | 35236 | `91c7febf3418da3057dfc577f53f37f145fd70c9c4c71961444201bb9fb76f0a` |

完整运行目录、instance、依赖及身份见`work/logs/20261017/weapon-expert-deploy-after.json`，端口/共享依赖校验见`weapon-expert-deploy-verification.json`。

## 故障及恢复原记录

1. 任务`services:config:applications`调用旧Windows PowerShell，缺少Get-FileHash。改用本机PowerShell7运行同一configure_services.ps1脚本并成功；没有改全局环境或凭据。失败pins.log与成功pins-pwsh7.log均保留。
2. 首次启动Game在RmiCatalog.Load启动校验失败：本轮新增S19225/S49406两条注解缺少必填clientValidation。此前只校验JSON/路径，没有调用真实启动加载器，检查不足。现已补pending及实机边界；直接调用实际构建的RmiCatalog.Load通过206条注解，日志`weapon-expert-deploy-rmi-load.log`。专精测试入口同时补充真实加载器校验，新增断言待集中执行，未以部署为由重跑整组。
3. 首次Gateway尚未启动、Game未完成启动且Map未开放游戏准入。Map等待失败Game的配置，正常排空仍等待原启动任务，不能把超时视为成功。用户明确授权后，核对PID、启动ticks及instance，仅终止本次新启动的Map/Game/Login/Archive；按此顺序保留记录。该批**不是正常停止**，没有将其包装为保存完成。
4. 通过`services:recover:crashed`对已退出原instance登记crash-retired，保留原状态hash、未完成排空根与Archive收据/owner fences。复用同一完整构建及修正后的工作区注解重新启动，最终五服务Ready。没有手改租约、删除日志或使用旧组合服务回退。

原运行成功停服、首次启动失败、恢复排空失败、强制结束身份、crash retirement与最终启动分别见`work/logs/20261017/weapon-expert-deploy-*.log/json`。新启动过程卡在依赖未就绪时的正常排空边界仍保留，不因最终Ready宣称通用故障恢复机制已修复。

最终启动的Game stderr仍保留Map在Game初始化完成前请求GameConfigurationRead的拒绝/重试记录；其余四服务启动stderr为空。最终五服务已Ready，Game/Map Pending及Unresolved均为0，没有将启动重试日志隐去或称为全程无错误。
