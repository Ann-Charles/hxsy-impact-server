# 角色面板造型更换入口与日志核对

2026-10-13。用户明确所指为角色面板的“造型更换”，用于重新捏人。本次只核对运行日志、源码及当前客户端 MCP，没有修改业务数据、服务端实现或运行进程，没有运行测试。

后续用户要求只处理造型更换，已接入能力、请求、原生刷新及公共外观资产保存，见[后续实现](../snapshots/20261016/protocols/character-appearance.18.0.1.58.md)。下文为最初排查时状态；另一条换装故障本聊天未作修改。

## 已确认：入口在客户端能力开关前被截停

- 当前客户端 `game.bin` / 基址 `0x140000000` / SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，本次已通过13336端点身份核对及 `ida:check`。地址仅适用于此样本。
- 角色面板 `/BG/FaceChangeBtn` 在 `0x140C706D0` 注册点击回调 `0x140C7AFD0`（RVA `0x00C7AFD0`）。回调先调用 `0x14107A030(...,65)`；返回非零才打开 `FaceChange` 窗口并派发本地事件1162。回调本身不发送网络请求。
- `GlobalPropertyPackets.InitializationProperties` 当前只提供1、2、21、66、133、156，没有65。`CharacterPackets.Complete` 和后续 S63789 共用这份完整能力表。按现有全局能力 getter 的缺键默认零行为，点击不能进入窗口；没有收到请求与这条客户端控制流一致。
- `FaceChange` 本地事件1162还会调用 `0x140890A30` 校验当前装备状态，再切换到面板使用模式。这里只确认分支，未为被查询的两处装备状态字段新增语义命名。
- 确认回调 `0x140893D20` 的面板模式1再次检查65，调用 `0x140577A70` 整理外观后交给 `0x1403A1050`；后者对象 vtable `0x1414BE5F0` 与 factory `0x1410BCDB0` 一致。冻结RMI表对应 Zone ordinal293 / C13726，当前本轮日志没有该请求。
- 当前源码只在创建角色入口 C27094 接受32字节 appearance，没有找到重新捏人的 C13726 消费者或更新 `characters.appearance` 的实现。开启65之后仍需要补齐确认请求、资格/费用、保存和模型刷新链；本轮没有直接开启。

## 同轮日志的独立故障

运行记录为 PID24228，DLL SHA-256 `12e864aba1d6411b9c69b25c474afaf9eb078fcd4449c38c0833eeab1bad8ea0`；日志在 `work/logs/20261013/local-server-190858-951.out.log`。

| Asia/Shanghai时间 | 事实 |
| --- | --- |
| 19:17:19–20 | C56951的16/23/27/33/40/10/2/18被现有时装能力消费者拒绝；该组不能当作重新捏人确认 |
| 19:18:09、19:18:11 | 角色15两次 C54095 换装在内存成功接纳并发布，`equipment_changed=True` |
| 换装后、19:18:20前 | 后台保存保留 sequence2 的冻结批次，异常类型 InvalidDataException |
| 19:18:20 | C62137严格入口抛出 `Deferred ordinary assets changed unsupported item fields.`；退出位置/最终HP保存继续受到资产保护限制 |
| 19:19:38 | 角色15重新入场失败，`CharacterAssetVersionConflictException: Strict asset mutation lost its owner lease/version authority.` |

源码原因：`InventoryStore.Memory.PlanMove` 支持改变 ContainerId/Slot，`PostgresCharacterAssetPersistence.Save` 仍调用 `InventoryStore.ApplyDeferredDelivery`，该出口仅允许旧实例数量和耐久变化，位置变化会被拒绝。`CharacterAssetCoordinator.Save` 将不可重试异常置为 Quarantined；随后严格入口和重登受其保护而拒绝。换装内存成功不代表已保存成功，此故障与重新捏人开关分别处理。

最初按时间相邻排查的 C63028 已排除：当前 `0x1403ACE70` 的调用方 `0x1406B15E0`、`0x1406B9140` 属于 QuestTraceWnd，发送任务追踪ID/类别集合，不是造型更换。

## 证据及待验证

本次只读 MCP 原始任务及结果保存在 `work/exports/18.0.1.58_21b311448cd9/appearance-click-20261013/`：`identity-63028-refs-v2.json`、`facechange-refs.json`、`panel-facechange-click.json`、`facechange-action-a.json`、`facechange-action-b.json`、`facechange-eligibility.json`、`facechange-submit-sender.json`、`facechange-submit-factory-refs.json`、`capability-getter.json`。RMI映射另据既有 `player-points-20261011/rmi-points-marked.csv`。

待验证/待实现：C13726精确布局、外观可选范围、费用和道具资格、保存后自身/他人模型及选人刷新、重登恢复。当前没有捏人提交或成功实机证据。换装后台保存故障也尚未修复。
