# 任务追踪偏好与快捷任务道具（2026-10-16）

## 现象与定位

用户先反馈任务锤快捷按钮缺失、追踪选择丢失，随后按钮自行出现。本轮在按钮再次出现前仅做日志、存档和客户端分析，没有修改代码或重启；不能把自行出现记为本补丁生效。角色191定向读取显示3227/3232/3234均Completed，3235 Active，主包已有30297×1，没有重置用户任务或补发物品。

现代Map日志有未接通的C63028。此前仅避免日常全量任务包清空追踪槽，未接通客户端选择的保存与重登恢复，这是公共链的实际缺口。本批同时修复任务接取发物与追踪创建的顺序；两者需要分别验证。

## 当前Impact证据

依规定执行`uv run --frozen task ida:check`，端点`http://192.168.1.9:13336/mcp`，模块game.bin、基址0x140000000、SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。本批未用V15替代当前协议证据。原始查询和反编译在`work/exports/quest-tracking-chain-20261016/`；早期过滤脚本stderr含错误的输出不作为确认依据，以下取成功的完整反编译。

| 地址 | 确认的消费者／生产者 |
| --- | --- |
| 0x1406B9140 → 0x1403ACE70 | QuestTraceWnd将最多十个槽写回角色任务组件，并发送C63028 |
| 0x140388C20 → 0x140388C30 | C63028正文为u32数量，逐项交错u32身份、u8类型 |
| 0x1411369D0 → 0x14040FD00 → 0x140413980 | S18443 F是u16数量、逐项u32身份/u8类型；先清十槽再恢复，空F也覆盖原槽 |
| 0x1406B3870 → 0x1406B15E0 | UI91按原生槽恢复追踪；类型1已接任务、2可接任务；3/4身份保留，业务语义未扩推 |
| 0x1406A8830 → 0x1406BEFD0 | 已接任务条目从解析后mission+952/+960读取任务道具列表，建立QuestTraceItem |
| 0x1406BEFD0 → 0x1406A8130、0x1404ABA10 | 创建道具格并读取主包持有量；数量为0时隐藏，持有后显示并绑定原生物品使用 |
| 0x1406BF710 | 后续刷新道具数量和可见性 |
| 0x14120BEA0 → 0x14120B9A0 → 0x141294C20 | 解析任务时清+952向量并分派AcceptCommand脚本；完整追加回调族仍待进一步映射 |

任务3235当前规范资料的AcceptInventoryItem为30297×1。快捷道具来自客户端任务脚本和实际背包，不额外发明显示按钮协议。按钮自行出现的具体触发帧未抓到，不能将刷新时机推断写成该次实机因果。

## 实现与边界

- `QuestTrackingPackets`按当前codec解码C63028，拒绝超十槽、重复、非法身份／类型及尾随数据；空槽规范化。任务身份类型1/2按当前网络范围校验，3/4仅作为有界偏好保存，不授予业务能力。
- `GameQuestTrackingBusiness`经现有typed Map→Game路由与资产顺序接入，作为AssetObservation，不推进场景或触发目标刷新。完全相同的选择不增资产版本或重复排队。
- `CharacterInitialProfile.QuestTrackingSlots`复用Game资产快照、Archive领域传输和既有残余profile JSON保存；补齐`CharacterExperienceStore.SaveProfile`字段补丁。无新表／结构升级、额外热路径SQL或轮询。Map投影剥离该UI偏好。
- null表示旧档尚无选择，入图回退恢复实际活动任务；显式空列表表示用户取消全部，重登保持为空。类型1完成／禁用后清理，类型2接取后转1，其余手动选择保持。
- 入图S18443 F恢复选择，继续保留历史→MigrationDone→状态通知的顺序。日常仅任务增量，不重发全量覆盖追踪。
- `GameQuestBusiness.PlanOperation`将本次背包／奖励通知置于任务状态和目标通知之前，客户端创建追踪条目时已能读取道具数量；全部任务接取发物复用，不按锤子或任务ID加入成功例外。交付窗口收尾仍在前，后续任务开窗仍在末尾。

## 最小验证

仅执行实际故障两组：`server:quest:tracking:repro`。第一组覆盖C63028边界、Game内存资产版本与重复请求、真实开发PG保存→Detach→Attach、Archive领域序列化、S18443 F恢复、完成／接取规范化，以及显式取消全部与旧档的区别；另用规范任务3235真实规划验证主包S17962先于S13039，且不发送S18443。第二组复用任务历史、原生入图顺序与后续资格最小验证。

初次真实PG重载发现新字段进入内存却未进入SaveProfile字段补丁，补齐后最终`selected=2 passed=2 failed=0`。只创建并清理夹具所有的一账号／一角色，不修改角色191。日志`work/logs/20261016/quest-tracking-chain-repro.log`。

测试必要编译与五服务生产依赖图增量编译均0警告／错误；16个修改生产文件reuse通过。日志为同目录`quest-tracking-{fleet-build,reuse}.log`。没有全量测试、全库巡检或结构迁移。真实客户端按钮即时显示、点击实际施用、手动追踪后重登／跨图、连续交付与断线故障组合仍待实机／集中测试。

## 运行状态

沿用此前任务修复更新授权，于00:49～00:50执行增量编译→管理器正常排空停服→刷新构建pin→复制完整五宿主及依赖→启动。发布前核对到其他已授权更新的当前实例，使用实际运行身份正常停服，没有使用旧PID或覆盖运行文件；本次无强杀，Archive最后退出，PendingOperations／UnresolvedOperations均0。无PG结构升级，不因发布重复测试。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 26008 | 17f2dc9b-80f4-4203-8310-58517cce2853 |
| Login | 24076 | 84dd94f4-6bb6-46eb-8161-527278993bfd |
| Game | 34188 | f0410ca0-b208-4e6a-a72f-017e97508be8 |
| Map | 33888 | 493f0bf8-ae31-4934-94f5-48cca0b1a62b |
| Gateway | 8400 | 9cfe4230-7c79-4b11-8e23-816557e21e2d |

认证健康五服务Ready／AdmitsNewWork=true、无未决操作；Gateway8400监听6545–6548，HTTP健康返回ready。逐文件比较运行快照共196文件与完整构建一致，进程命令行均指向服务快照；Game.dll SHA-256 `ddabec3bf880e39cf0b41c8cf22ce3b83a706192710b2541a5cdcd4b99255e22`，Archive／Game／Map的Core均为`b8fe8dbfc4e36d5632a0e3b0b6172939d4fbbdfbf1cabb91bd8713b9c9d7abec`，与最小验证实际使用文件一致。

证据为`work/logs/20261016/quest-tracking-{fleet-before,fleet-after,runtime-verification,process-identities}.json`及`quest-tracking-{fleet-down,refresh-pins,fleet-deploy,fleet-up}.log`。编译、PG重载、帧顺序断言和服务健康均不代表客户端UI验收；前述实机待测点保留。
