# 任务链与异步角色资产的兼容核对（2026-10-12）

后续：用户授权调整后，当前内存目标投影、自动观察水位、迟到任务Revision合并和原子交付重验已在[实施记录](../implementation/quests/quest-live-assets-projection-20261012.md)交付。以下保留审查基线；严格交付自身持锁PG与任务专属掉落内存接纳仍未整体改造。

用户询问普通资产改为异步入库后，任务模块是否需要调整。本次核对当前C#源码、普通战斗资产实施记录和持久化分级，结论：需要，优先处理任务观察与刷新、持锁等待、迟到投影；任务交付仍保留严格事务。
这是源码审查，不是实机故障复现、性能测量或V15／Impact算法证据。本次没有修改业务实现、运行schema或进程，没有运行全量或宣称新增兼容测试通过。

## 已确认的现状

- CharacterAssetCoordinator维护Inventory、Profile、LocalSequence与PersistedSequence；普通购买、技能耗材、耐久、普通怪物成长、掉落和拾取可以先在内存接纳、后按角色批次保存。
- ZoneSession.HandleAsync的任务请求经EnterAssetOperationAsync等待前序资产和死亡工作，再取得operationGate；BusinessTransaction.LockCharacter另经EnterTransaction暂停准入、保存前序并校验写入归属。接取／交付已有兼容保护，不能去掉屏障后直接读旧PG状态执行奖励。
- 接取／交付的任务状态、扣物、经验／物品／货币奖励与待办事件仍是严格事务。前一批SceneEventNotifications仍在BusinessTransaction.Commit成功后发布，没有因为普通资产异步化提前执行未提交任务根。
- DeathRewardDispatcher的普通奖励预览即时发布；RunAsync先等待普通资产保存水位，再RecordOwnedDeaths、RefreshActive并读取QuestClientSnapshot。任务击杀计数和专属掉落仍在后台持久事务内，时效与普通经验／库存不同。

## 公共缺口与优先级

| 优先级 | 源码证据 | 需要调整的公共能力 |
| --- | --- | --- |
| P0 | ZoneSession.Quests.RefreshQuestGoalsAsync依次RefreshActive、ReadInventoryGoals、GetAll；NativeQuestStore.RefreshActive总是写事务并读PG的Profile／库存；ReadInventoryGoals直接使用事务内ReadSnapshot。ZoneSession.MonsterRewards.PickUpGroundTreasureAsync在内存拾取之后立即调用这一链。 | 展示用的库存／等级／装备目标以当前角色资产快照和场景Buff为输入，复用现有QuestNativeRules／Engine纯评估。任务历史、计数与定义使用有版本的任务投影；展示和状态持久写入分开，普通拾取不能为刷新目标强制排空保存队列。 |
| P0 | TickRecoveryAsync持operationGate调用CreditQuestDeathsAsync、施用完成及场景事件；CreditQuestDeathsAsync只检查pendingDeathRewardTask，未用deferredDeathCompletions判断普通资产仍待保存。刷新写事务进入CharacterAssetCoordinator.EnterTransaction时会同步等待FlushEntry。 | 自动刷新先记录角色版本变化，后台按同角色顺序处理并回投结果；会话／场景门内只做短时校验与投影。不能把Task.Run后立即await放在同一个门内当成解耦。 |
| P0 | HandleQuestOperationAsync经CommitPlayerProgressCoreAsync在场景提交回调内执行ExecuteWithReceipt；AdvanceSelfEventItemAsync在TryCommitItemEffectState回调内UseSelfEventItem；事件Buff与装备路径也有持久回调。 | 严格业务在门外准备并等待依赖，通过现有权威租约、版本或预留约束验证场景资格，持久提交后短时应用。任务交付／药剂扣物与持久效果不可拆成无序后台步骤；已提交发送失败仍仅重同步。 |
| P1 | ApplyCommittedDeathRewardState已保留较新的内存库存，并对成长比较AssetSequence；ApplyDeathRewardResultAsync却直接发送result.QuestSnapshot.InventoryGoals，再把questObservedInventory设为当前snapshot。DeathRewardResult没有对应任务投影的资产水位。 | 任务投影携带角色资产水位、任务Revision及会话代次。迟到结果可确认原工作完成，但不得用旧库存目标覆盖新展示，不能把最新库存标为已观察而实际发布旧数量。 |
| P1 | 任务计数／专属掉落在DeathRewardDispatcher.RunAsync的RecordOwnedDeaths；普通奖励有内存预览，任务部分没有。 | 若要求击杀和专属掉落同样即时，扩展公共角色有序操作，纳入任务计数、死亡身份、固定掉落结果和必要回执，后台按类别合并保存；不能为每个任务单独开队列、丢掉接取前死亡防重，或自动降低交付的持久等级。 |

“持门等待”的入口和同步Flush调用已确认，但实际等待时长与出现频率未测量。
“迟到目标覆盖”的缺少版本门禁已确认；具体并发交错造成进度回退／不再刷新属于待定向夹具复现的风险，不能当成本次已复现故障。
纯采集准备／结束在ZoneSession.Gathering走场景状态与表现，其任务掉落由共享死亡链结算；不需要把弯腰动作或采集计时搬到数据库队列。

## 建议实施顺序与验证

先做角色快照驱动的任务只读投影及版本通知，使普通购买／耗材／升级／拾取后立即更新目标；再移出自动刷新和严格交付／施用的持门数据库等待，最后评估任务计数／专属掉落的有序内存接纳范围。
保持前批提交后事件通知、未到期不查库、任务回执、任务交付原子性与奖励防重；异步入库不是重新引入数据库轮询的理由。

后续仅做对应链路定向验证：PG保存被阻塞时普通拾取仍及时回包且显示新目标；升到门槛级别立即更新展示；前序未保存时交付正确等待而其他角色可移动；提交后断线不重复奖励；迟到任务回执不回退新数量／等级；死亡重放及接取前击杀不误计；正常退出／重连顺序一致。
现有普通资产测试不能替代这些任务与资产交错测试。本次只完成核对，没有把建议登记为已实现。

参考：[普通战斗内存资产](../implementation/combat/combat-memory-assets-20261012.md)、[角色资产与普通购买](../implementation/services/character-assets-memory-shop-20261012.md)、[持久化分级](../snapshots/20261016/project/high-value-event-persistence-contract.md)、[任务提交后通知](../implementation/quests/quest-event-notifications-20261012.md)。运行启用状态应以实际目标、显式资产升级与部署记录为准，本次未核对在线模式。
