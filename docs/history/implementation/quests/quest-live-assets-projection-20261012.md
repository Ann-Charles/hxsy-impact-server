# 任务目标与异步角色资产的即时投影适配（2026-10-12）

用户授权按[兼容审查](../../validation/quest-deferred-assets-compatibility-audit-20261012.md)调整。本批实现当前内存目标显示、迟到任务回执合并、自动观察水位和严格交付重验，复用已有任务规则、资产入口与协议出口。
状态：源码完成，九组定向通过，未升级运行业务schema、部署或重启；不宣称整个任务持久链已内存化或全部持锁I/O已移除。
工作区同期的[死亡奖励交叉修复](death-reward-async-overlap-20261012.md)已把自动观察的刷新／资产重载移到会话门外，本批保留这部分并接入即时投影，未覆盖在途有效改动。

## 已确认的实现

| 公共能力 | 实现与边界 |
| --- | --- |
| 目标事实读取 | NativeQuestStore.ProjectLive使用传入的角色Profile／Inventory、场景等级／Buff，以及持久任务计数；复用QuestEngine和QuestNativeRules，不开业务连接、不Flush、不授予奖励。静态定义仍来自当前Catalog，首次解析可能读取只读SQLite资料 |
| 同类目标 | ItemCollect、MonsterTreasureGot显示数量复用InventoryGoals／OwnedItems主包范围；等级、装备、Buff与NPC派生计数继续使用原规则；没有按物品／任务ID成功分支 |
| 持久计数快照 | ReadClientSnapshot在同一只读事务保留ObjectiveCounts，纯观察不为每次变化重读计数；物品PMS与旧事务查询共用同一投影函数，未改变当前线格式 |
| 角色观察与发送 | ZoneSession持有本会话任务基线，普通拾取后与自动tick读取最新只读内存。事实未变化复用已有投影，数量／状态未变化不发送；dirty资产仍可显示数量与Live Ready，无需等PG保存 |
| 自动持久刷新 | 保留后台RefreshActive和PrepareAsync；结果按本地序号、PG资产Version、等级与Buff事实核对。资产重载生成新对象时用水位匹配，避免因为引用变化不断重复自动查库；等待不放在operationGate内 |
| 暂停角色保护 | CharacterAssetCoordinator.HasPendingPersistence纯内存识别Paused、未保存序号和保存批次；TryRead暂时隐藏暂停角色不再被自动消费者误当“没有待保存工作” |
| 迟到任务回执 | QuestSnapshotMerge逐任务比较Revision，旧死亡／观察回执不能覆盖更新状态或重开已完成任务；库存目标总以当前内存重算，不直接发布旧回执中的数量。缓存属于会话，不是全局角色注册表 |
| NPC交付窗口 | 异步资产模式选择当前投影状态。接取／交付仍经公共前序保存屏障，NPC和任务资格保持原验证；显示Ready不成为奖励权威 |
| 原子交付重验 | 异步资产模式显式开启refreshBeforeTurnIn：在同一角色锁和写事务下用最新NativeFacts重新计算Active是否满足目标，再交付；没有临时Ready写入，奖励／扣物／Completed／事件根一起提交。默认严格入口的“先Ready再交付”行为不变 |

自动tick只增加内存观察，不重新引入数据库轮询。实际库存／等级／Buff变化、首次恢复和已知结果推进才触发既有后台持久刷新。
前批SceneEventNotifications与未到期不读任务历史的门禁保留，交付相关事件仍在实际业务Commit成功后通知。
Live Ready使用持久任务Revision作为来源版本，不伪造更高Revision；当前物品不足、Buff到期或装备变化可以使展示回到Active，最终交易独立重验。

## 定向验证

入口：`uv run --frozen task server:quest:assets:check`，九组均通过，编译0警告／0错误；11个修改生产文件server:reuse:check通过。
最终日志：忽略的 `work/logs/quest-assets-projection-20261012-final.log`。没有运行全量check、全量服务端测试或全量历史审计。

- 纯投影在不存在的业务库上执行：采集、任务掉落持有量、等级、装备、Buff共用规则；主包与辅助包分开，数量丢失、降级和Buff消失回退展示，击杀计数不凭空增加。
- 迟到Revision低于已完成状态时，不能重开任务或恢复已删除计数。
- 真PG与加密TCP：同角色行锁被独立连接持有，内存数量已从1到2、PG仍为1，ItemCollect与MonsterTreasureGot两类数量和Ready均在保存完成前发出；旧任务视图不会发送数量1覆盖新目标。
- 空闲1.1秒期间自动观察入口计数不增长，角色快照重载未导致定时重扫。
- 同一阻塞夹具中严格Store交付等待前序保存；真实目标选择输入仍完成。解锁后原子扣物／奖励／Completed，重复交付和另一任务的旧Ready均拒绝。这里的交付调用是模块Store夹具，不冒充完整NPC交付实机验收。
- 专门验证Active实时Ready交付：数量不足拒绝；默认入口仍拒绝未持久Ready；显式重验成功；满包奖励失败保留Active Revision1、原物品和零金币，没有部分Ready／奖励。
- 既有任务生命周期、成长／被动／交付发布、地面拾取与NPC物品衔接／重连、Buff回收TCP、动画事件链及启用任务的异步死亡／真实技能并发链直接复验。

首轮失败保留在 `work/logs/quest-assets-projection-20261012.log`：新增满包夹具初装Field58为0，而公共创建基准为1，追加被合法拒绝；统一夹具基准后定向及最终入口通过。较早PG夹具用非堆叠10067且未提供合格工厂，预检正确拒绝，改用现有战斗夹具的可堆叠10534。没有削弱生产资格或改容量规则换取通过。
PG夹具使用合成任务49980／49981和当前物品资料；它证明公共机制，不宣称这些合成ID或任何未支持任务已经成为当前游戏任务。
当前资料身份沿用Catalog：客户端18.0.1.58 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本批没有IDA、资源字段确认或规范库迁移。

## 保留的边界与余项

任务击杀计数和任务专属掉落产生仍由DeathRewardDispatcher后台事务结算；本批使已经进入当前库存的目标及时显示，不把尚未提交的任务专属掉落提前授予。
严格交付、药剂持久施用和部分事件仍有场景提交回调内PG执行；本批移出／保留门外的是前序资产等待与自动任务观察，不是全部严格提交I/O。后续需要场景资格预留、持久阶段和提交后应用一起解耦，不能靠无序Task.Run或删掉场景验证完成。
统一普通资产应用WAL仍未实现；本批没有扩大异常退出的恢复保证。运行启用继续依赖现有显式资产升级与部署，本批未操作运行目标。
