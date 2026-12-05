# 五服务跨图退休与再入场入口（2026-10-15）

当前架构仍以[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准。本记录只说明本次跨图生命周期源码与待集中测试边界，不表示已部署、协议模拟通过或实机验收。目的地资料及入口事件使用现有 Impact 规范 Catalog，未新增地图或区域 ID 特例。

## 源码职责

- `SceneTransferStore.PlanFixedMemory` 固定原操作根、规范目的地、显式实例与捕获时间，在原角色资产提案内生成目的地位置与到达 outbox；任务、事件图传送和 GM 地图入口复用该计划。没有新的 PG 调用、独立退出保存或跨进程 callback。
- 旧行尚无 `source_token` 时，按 outbox 类别、原所属角色与持久行号稳定派生内存根，更新该原行时再填入同一令牌；不在每次加载时重新生成 GUID，旧到达图与道具事件的重载不会改变来源身份。
- `QuestSceneTransferAsset.Arrived` 区分已接受的出场传送与已在目的地入场、尚待入口事件完成的回执。只有真实目的地 Admission 共同提交设置 `Arrived=true`；网络 Received、Queued 和 World 界面切换不充当入场成功。
- `GameMapBridge.Retirement` 复用实际源 Map 冻结、自然事件前缀排空、共同退休、最终 Archive Committed、资产 writer Release 与双权威 fence。旧场景的 HP、Buff 和终止中的事件图来自实际最终捕获；尚未到达的传送保留原目标 checkpoint，旧位置不能覆盖它。
- 实际源场景的活动图在同一个退休资产提案内走 `GameSceneEventBusiness.RetireSceneGraphs`，保留明确退休终态。源图传送动作及目的地到达图的顺序、进度和终态由公共事件推进入口维护，不把取消的动作宣称为已执行。
- 原生迁移沿用现有 `S23181 WorldMapTransition` 与 `S60647`，通过原 World 连接完成迁移展示。旧 Zone 的实际退休完成后，客户端新的选人/票据进入新的 Zone generation；不在旧物理连接上伪造新 actor 路由。Map 仍为唯一 Zone 输出来源，Gateway 继续使用既有票据及绑定校验。
- `LocalServer.PrepareMapSeedAsync` 从实际已提交的目的地 checkpoint 与未完成 outbox 冻结再入场 seed。`GameMapBridge.PlanMapAdmission` 校验该原根、地图、实例、坐标与固定事件注册；同一 Admission 提案设置 `Arrived`，零入口事件到达一并完成；有入口事件的到达根继续保留到真实事件终态。
- 原 World gate 内在发迁移消息前释放已经实际完成 fence 的旧 Zone 选择 lease。新连接仍须走完整角色归属、ticket、Archive writer 与新 Map actor admission，不与旧 lease 并行复用。

## 持久化与源码升级

`arrived` 是 `character_scene_transfers` 的整数布尔语义列，与同一角色资产批次的任务/outbox/位置一起读写；`Destination` 在不可变内存提案中保留，跨进程固定值继续序列化，重载时从同批持久化的 `character_locations` 恢复。规范地图默认入口使用 `AreaId=0, EntryEventId=0`，不编造资源区域编号。

公共 PG 固定资产批次检查 `CharacterLocationStore.Save` 的实际结果；若目标检查点被较新时间戳拒绝，抛出版本冲突并回滚整个批次，不提交任务/传送回执而留下旧位置。兼容 SQLite 的直接 `SceneTransferStore.Commit` 已检查该返回值；源码中没有另一份 SQLite 固定资产批次实现。

PG 列升级接现有 `PostgresCharacterAssetSchema.Install`，就绪检查确认该列存在；原生空库 DDL 及中文字段说明同步修改。兼容 SQLite 接显式 `CharacterQuestAssetStore.InstallOutboxIdentities`，不在查询、保存或业务提案中偷偷升级。

事件进度表增加 `character_id,run_id WHERE completed=0` 部分索引，冷加载及关联待调度队列不按该角色全部已终止历史扫描。**PG 终态历史本轮仍保留，没有实现数据库行数的有界清理**；后续必须在公共 Archive 机制记录每个终态所属的原保存批次/确认前缀，再做精确确认后的清理。现有 `ConfirmReceipt` 只带版本和前缀，不带完整 `AfterQuests`，不足以安全判断所有终态的归属；不能全删终态或按时间猜测。该索引不意味着存储增长问题已解决。

本次仅修改升级源码，**没有执行数据库升级、运行数据迁移、构建测试项目、回归、服务更新或部署**。生产源码编译和全批修改文件检查由本次集成记录汇总；本模块已做修改文件 `git diff --check`，未据此宣称功能通过。

## 待集中测试

1. GM 默认入口、任务传送、事件图跨图与同图实例变化：原固定 root/目的地保持不变；缺失资料拒绝，不产生替代入口或重复扣物。
2. 源 Map 退休时仍有奖励、任务或效果事件：仅排空该角色真实自然前缀，其他角色不等待；旧位置、旧 actor lease 和延迟输出不能覆盖新目的地或新 generation。
3. 在共同提交、退休 capture、Archive 最终保存、writer Release、World 展示及新 Map Admission 各阶段中断连接：观察原根与原决策，未知结果不当 Abort，不重新随机或重复创建 outbox。
4. 零入口事件只在真实 Admission 完成到达；有入口事件应保持 `Arrived=true, Completed=false`，按公共图调度推进至实际终态；正常退出不能重新触发出场自动迁移或写回最初 landing。
5. World 连接丢失、快速重新选人、旧 token/新 token、旧 Zone Close 重放：旧 lease 释放时机、选择版本、防重与归属一致；展示失败保留实际退休结果。
6. PG 显式 additive 升级、旧 pending 行 `arrived=0`、重新加载 Destination、SQLite 兼容升级：与资产版本和同批回执保持一致；此轮未执行任何数据库验证。
7. Buff 删除/任务回收同一共同提案后立即刷新其它 `CheckBuff` 目标，使用已固定的删除后 effect-ID 栈；不等待下一聊天、购买或事件请求，也不推测按类型汇总的 Buff 栈。
