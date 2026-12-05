# 五服务 Game 任务、NPC、聊天与 GM 公共业务入口

本记录以 `docs/project/multi-service-deployment-plan-20261014.md` 为架构依据。现有 Impact 协议编解码、当前资料 Catalog 与已接入算法继续复用；没有新增客户端 ID 白名单，也不以 V15 地址作为当前协议证据。

## 源码职责

- `GameQuestBusiness` 在同一份 `CharacterAssetMutationContext` 中计算任务接受、交付、对话计数、NPC 任务物品给付及普通菜单选择。`NativeQuestStore` 的原有 `PlanOperationMemory`、`PlanRefreshMemory`、`PlanEventMemory` 与 `PlanItemTransferMemory` 是唯一任务算法入口。
- 接取预览和 NPC 物品菜单使用当前固定资产源；`NativeQuestStore.MemoryQueries` 不重新进入资产协调器或查询 PG。旧内存物品菜单读取亦复用相同查询算法。
- 任务窗口、NPC 菜单、商店能力是不可变 `GameQuestBusinessSession` 值。计算阶段不修改已发布会话；共同完成后才采用 `NextSession`。菜单选项和商店上下文来自当前资料库的 NPC 定义，不把购买请求中的索引当作上下文授权。
- NPC 对话、选择、交付与购买所依赖的 Map NPC 事实包含玩家租约、场景、目标 ID、资料 ID 和实际 incarnation。最终准备必须由 Map 核验原 NPC 仍可见、存活、友好且处于原公共交互范围；旧菜单不能授权新的同 ID 目标。
- 任务卡状态 9 只打开窗口，不视作接取。原任务卡尾随 actor 0 关闭 NPC 请求仍保留有效任务窗口，并抑制破坏该窗口的原生关闭回复。交付仍要求有已打开的服务器窗口及合格 NPC。
- 任务及成长的显示复用公共 `InventoryStatePublisher`、`PlayerProgressPublisher`、`CurrencyStatePublisher` 等；`GameBusinessFrameCollector` 只冻结明文字节，不拥有 socket、RC4、数据库或发送回调。Map 的真实共同完成出口负责外部发布。
- GM 值与解析迁入 Core `LocalGmCommandParser`，旧 Zone 与现代 Game 复用同一解析、参数验证算法。HP、无敌与场景命令留在 Map；经验、等级、副职业由 `GameGmBusiness` 对角色资产计算，不通过旧 Zone 会话执行。副职业旧存储和新内存入口复用 `PlanSecondaryClassProfile`。
- `GameGmLiveBusiness` 根据原 Map 源冻结 HP、百分比 HP、伤害、满血、死亡、无敌和状态结果；`LocalGmHealthMath` 与旧组合宿主共用同一 HP 算法。普通伤害仍受无敌约束，GM 显式死亡保留原语义，所有在线 HP 改动只形成 Map 场景值，不改变资产持久快照。
- GM 附近复活使用原死亡记录和 Game 提前资格确认的资料库安全点，复用 `PlanFixedReviveMemory` 计算长期恢复状态；Map 以自身资料和真实死亡 incarnation 再确认，并通过原 `TryRevivePlayer` 在属性安装前完成复活序列、Buff 清理、威胁/动作清理及位置变化。不能用简单的 HP=1 赋值代替复活。GM 生成怪物与杀目标携带固定请求、真实目标 ID 和 incarnation 交给 Map 公共能力入口。
- 原 GM 光效、模型动作、动作列表与声音使用 `GameGmPresentationBusiness`；旧组合宿主也复用该纯值编解码和当前模型 Catalog。现代 Map 必须核对真实存活、退出状态及脱离战斗资格后才能采用这些固定表现帧。
- `GameChatBusiness` 只解析原生纯文本聊天和 GM 文本。普通频道资格、范围、禁言、屏蔽和发送间隔仍由 `PlayerChatService` 处理；现代在线 peer 必须绑定真实 Game/Map 路由，交付必须再次核对连接代际和 Map 现场事实，不读取旧 `SceneSessions` 作为现代在线权威。
- `GameMapBridge.BusinessQuestRefresh` 在业务的最终固定资产结果上复用公共任务目标刷新，整合任务目标/状态帧和技能登记。最终 `RegisteredSkills` 随共同提案冻结，再由 Game/Map 完成后采用，避免升级后只更新客户端显示、Map 仍使用初始技能表。
- 公共聊天收件人的观察、资格核对和入队独立并发；公共频道不等待全体观察完成后才给健康收件人入队。每个收件者原有有界输出队列和交付资格复查继续有效，密语仍核对当前在线名字的唯一性。

## 共同完成和边界

任务奖励、物品给付和 GM 成长计算与角色版本、防重和单调提交序列共用固定提案。失败的显示不能重新执行已经共同完成的任务、奖励或成长。普通玩法不增加实时 PG 保存屏障；在线 HP 不成为 Game 的持久化快照源。

任务 `MC` 生成的 `QuestSceneAssetEvent`、运输生成的 `QuestSceneTransferAsset` 和 Buff 回收均作为结果中的明确值交给共同场景准备。它们不能在只写入资产 outbox 后被冒称已经执行。跨图及场景图能力尚未映射时，整项业务应在准备阶段给出可定位拒绝，不能回旧 Zone handler 或产生伪成功。

## 待集中测试

- 任务卡打开 → actor 0 尾随关闭 → 接受；NPC 打开 → 一次选择 → 重放；旧菜单 incarnation 替换后拒绝。
- 任务交付的物品、货币、经验、等级、技能和 Buff 回收共同完成；重复请求不重复给奖，显示失败不重做任务。
- NPC 物品收取/给予、任务目标刷新、原资料菜单和商店能力顺序；换场景、走远、死亡、NPC 退休后选择/购买拒绝。
- 实际任务场景图及跨图效果资格、预约和恢复；未接通能力不能完成其任务奖励部分。
- 多角色聊天的密语唯一目标、附近和场景频道、队伍/公会/职业资格、屏蔽、发送间隔、退出与连接替换；一个慢收件者不能阻塞其他角色 gameplay。
- GM 自身和直接目标路由；HP/无敌/复活不触发在线 HP 保存；经验、等级、副职业共同结果、装备资格、技能更新以及重复根 ID 防重。
- 传输丢答、准备拒绝、共同提交后输出失败、原 Game/Map 退休和最终离线保存只影响实际参与角色。

本阶段没有运行功能回归、联测、压力或故障注入，没有更新运行配置、数据库或部署。编译及修改文件检查由共同入口集成阶段统一记录。
