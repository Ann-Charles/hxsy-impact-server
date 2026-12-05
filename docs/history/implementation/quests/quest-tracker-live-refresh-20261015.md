# 已交付任务追踪残留与全量包边界（2026-10-15）

后续已补C63028保存、S18443 F恢复及快捷任务道具发物顺序，见[2026-10-16记录](quest-tracking-preferences-and-quick-items-20261016.md)。本文“完整偏好尚未实现”保留为当批历史边界。

## 实机反馈与实际存档

用户反馈追踪中仍有已交付并领取奖励的“新人任务”（装备学徒星天球）。前批入图日志只记录23:38:42入图时的完成数1，不代表随后任务操作后的状态，不能用旧快照判定3232未交付。

本次仅对当前选定开发PG中角色191的character_quests作一次只读事务定向查询：3227=Completed1/revision3、3232=Completed1/revision2、3234=Active3/revision1。规范静态库确认3232接取发物为110193、目标为EquipItem110193；因此这两个完成记录与兔子任务状态已保存，本次问题位于客户端追踪呈现。没有重置、补任务、补发奖励或修改用户记录；没有全库巡检、备份或迁移。

## 当前Impact消费者证据

执行ida:check，再经http://192.168.1.9:13336/mcp核对game.bin、基址0x140000000、SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。以下均为本次当前样本MCP读取，不是V15协议推断。原始输出在`work/exports/quest-tracker-20261016/`；目录标签不改变本批实际2026-10-15读取时间。

| 函数VA | 本次确认 |
| --- | --- |
| 0x1411369D0 | S18443读取A/B/C/D/E/F；F为配对u32身份/u8类型向量，E叠加状态5 |
| 0x14040FD00 | 替换任务历史和目标，将消息+104/+128的F向量交给140413980，随后通知QuestTraceWnd UI91 |
| 0x140413980 | 先清任务组件+48的原追踪槽，再分配十槽并装载F；空F也会替换为十个空槽 |
| 0x1406B3870、0x1406B15E0 | QuestTraceWnd UI88消费增量，UI91按十个追踪槽恢复已接／未接条目，两者并非同一刷新 |
| 0x140417390 | S13039 kind0更新历史，只有3/4留在活动集合，其余移除，通知任务界面和追踪 |
| 0x140CA18D0、0x140C9DCE0 | MissionLogWnd UI88按状态调整条目；删除勾选行时经QuestTraceWnd UI107移除追踪，依赖原有条目／勾选状态 |
| 0x14040EC40 | MigrationDone刷新任务UI并发QuestTraceWnd UI1305；历史应在这一步前安装，通知在UI构造后发送 |

**纠正旧解释**：S18443 F不是此前文档所称的“账号任务记录”。本次确认它参与追踪槽恢复；类型1/2的活动／未接分支有当前消费者证据，其它类型和完整手动追踪存档协议未全部实现。

旧现代Game在接取／交付、装备／物品目标刷新及自然死亡奖励后反复发送S18443，却始终将F发空。它在更新任务数据的同时清空追踪槽，使原生条目／勾选和状态清理失去一致来源，与已交付而追踪残留相符；只检查包里的Completed不能证明追踪UI正确。前批又把整组任务初始化放在MigrationDone之后，未覆盖UI构造顺序。

## 公共修复

- GameQuestBusiness.PrepareRefresh复用一份最终快照，发送变化的状态、新增禁用分支及活动任务击杀／持物目标增量，不重放未变化历史、不发S18443。
- 接取／交付规划和共同业务目标刷新统一使用上述出口；QuestPackets.Disabled按当前kind0状态5同步关闭分支，避免为同步禁用列表覆盖追踪槽。
- 自然死亡奖励输出保留实际状态和目标通知，移除末尾S18443。没有新增任务轮询或业务SQL。
- LocalServer.CompleteMapReadyFrames将S18443历史放在MigrationDone前，UI构造后再发状态／目标通知。重登、入图、跨图共用同一Game所有者快照和顺序。
- S18443仅用于现代Game入图恢复。本批不伪造手动追踪偏好，未宣称其完整存档已实现。旧SceneCompatibility历史入口未扩修，当前运行是五服务。

## 必要验证

扩充既有故障组`Quest reentry Archive history, native initialization and successor eligibility`，显式Task仍为server:quest:reentry:repro：

- Archive领域加载值的完成／活动／可交付历史、禁用分支、部分击杀／持物计数与后续任务资格保持。
- 实际Game ready组为历史全量→MigrationDone→状态／目标通知，全量只有一次。
- 交付后只发本次Completed、新增禁用5与目标计数，无S18443、不重放旧Completed，组内完成数一致。
- 无业务I/O、schema创建或用户数据修改；验证值与帧契约，不执行游戏客户端UI。

最终selected=1 passed=1 failed=0；测试编译、必要五服务生产编译0警告／错误，5个修改生产文件reuse通过。日志为`work/logs/20261015/quest-tracker-{build,repro,fleet-build}.log`。只执行本次实际故障最小组，没有全量回归或其它模块集中测试。初次验证后调整ready分阶段顺序，已重新编译并仅重跑此组。

## 运行与实机边界

沿用此前授权的任务修复更新范围，五服务管理器正常排空停服、停止后刷新build pin、复制完整构建及依赖、启动。无强杀，Archive最后退出且PendingOperations/UnresolvedOperations均0。证据为`work/logs/20261015/quest-tracker-{refresh-pins,fleet-down,fleet-deploy,fleet-up}.log`。

运行认证健康／产物身份与客户端追踪清理分别核对。重登旧条目清理、后续连续交付／目标完成／手动追踪、同类任务和跨图表现待实机；完整追踪偏好持久化、断线及失败重试待集中测试。不把帧断言、启动健康或已保存状态等同UI验收。

23:51～23:54完成更新并核对：Archive26268、Login31204、Game9348、Map27184、Gateway34828均认证Ready／AdmitsNewWork=true；6545–6548由Gateway34828监听。Game运行DLL SHA-256为`1936cc51204029b23d27327005aaba3d9002322604face6c7e3da8d1efe92fab`，Game／Map／Archive的Core均为`1e319e9d59ace074f625b989da49757cf5418b15943e96fbcdafc43aa750d59e`，与最小验证实际使用依赖一致。认证状态与hash证据见`quest-tracker-fleet-after.json`及原始导出目录内`fleet-ready.json`、`runtime-dependencies.json`。发布后没有因部署重复执行功能测试。
