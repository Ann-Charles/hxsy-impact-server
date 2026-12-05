# 任务内存提案与统一异步保存（2026-10-13）

本轮把已经映射的任务接取、目标计数、道具交接、交付奖励及场景延迟事件接到 `CharacterAssetCoordinator.Mutate`。实时权威是角色内存；PG保存与库存、金币、角色成长共用版本、冻结批次与事务回执。没有采用后台 `Task.Run` 重跑旧任务SQL的方式。

## 实现范围

- `CharacterQuestAssetState` 持有任务状态/修订号、目标计数、事件防重索引、任务/物品场景事件、地图到达事件、持久效果投影、快捷栏及待保存经验审计。禁用任务分支、职业、复活点及技能来源继续属于公共角色Profile，不另建钱包或库存。
- `NativeQuestStore.Memory` 复用现有 `QuestEngine`、`QuestNativeRules` 及当前资料资格。接取仍先检查整链、在私有提案应用接受效果后重新判断目标；交付重新核对当前库存/等级/Buff事实，奖励与Completed共同接纳，已Completed不能再次领奖。
- 效果注册增加纯内存消费者。入包使用 `InventoryDeliveryPlanner`；扣物使用 `InventoryConsumptionStore.PlanByTemplate`；金币/币种使用公共货币预览；经验使用 `CharacterExperienceStore.PreviewReward`。原整类资格、上限、舍入、拒绝诊断和快捷栏保留策略沿用。
- 真实任务道具选择仍验证一次性NPC菜单、角色/目标归属、任务修订和源slot；给物/取物、目标计数与Ready状态是一个角色提案。
- 自动目标观察直接读取当前角色任务/库存/等级投影。普通购买尚未PG保存不再阻止任务目标更新；在线分支不排旧SQL观察任务，也不等待全资产Flush。
- 交付成长与Buff回收使用公共 `SceneMemoryProfileCommit`：Scene→角色→属性factory短纯内存临界区，容量/冻结与完整属性预编译成功后才接纳；实际场景HP/临时MaxHp作为运行结果发布，不回写永久Profile基线。
- 死亡任务计数/任务掉落与普通怪物经验、物品/满包落地合并同一角色提案。普通死亡driver只保证内存准入顺序，完成后释放该角色FIFO，不再等5秒合并周期/PG确认才允许下一波死亡。统一资产保存负责最终异步批次。
- 场景根使用业务元组或内部Guid作为内存身份，不再编码为正/负SQL自增ID。Pending/Complete从当前角色内存读写；跨图checkpoint+arrival outbox同提案，同图位移checkpoint异步保存；自动装备调用公共owned-template规划与属性入口。

## 顺序、防重及恢复

同角色所有提案共享公共序列/归属约束。严格SQL/商城入口先等待本角色已排入的内存奖励准入，再Flush，并在拿到session gate后重验还有没有未保存资产；普通任务/装备/强化入口只消费已接纳奖励预览，避免场景等级尚未发布时误拒新请求，不加入PG等待。

死亡源携带 `PlayerLease`，生产staging核对 `KillerLease`，组合根只组合相同代次的连续来源，Host回扫同样过滤当前killer lease。任务内存还记录 `(SceneInstanceKey, ScenePlayerLease)` 的死亡sequence高水位，避免回扫旧死亡给后来接取的任务计数。旧的持久journal恢复显式保留SQL receipt消费，不进入最近窗口内存重放。

任务事件内存索引至多保留512条已确认来源，未保存来源不裁。PG历史receipt不删除；旧库Load的512条按已有source_id索引选取，不声称是时间顺序。正常新事件依据真实scene/NPC生产者资格与高水位；跨批次撞到已有PG source receipt必须拒绝并隔离该角色，不能把同template撞单当作成功并保存新计数/物品。相同冻结batch重试由公共batch receipt先去重。

保存确认只清已保存审计前缀、已完成outbox及已确认旧receipt缓存，不用旧After覆盖后来任务/快捷栏/效果状态。资产owner退休后的已接纳奖励不回退数据库重做，也不向替换的新lease发布旧成长。

## 显式结构更新

`character_item_scene_events` 与 `character_scene_transfers` 增加 nullable `source_token TEXT` 及按角色的非空唯一索引。token是内部Guid的32位N格式，用于异步INSERT后准确Complete；旧行继续用已有PersistedId。无需把SQL生成ID同步返给玩法。任务场景根仍用既有 `(character,mission,phase,slot)` 唯一性。

PG结构由公共资产schema安装入口显式升级；SQLite新建Schema包含列/索引，旧兼容夹具可显式调用 `CharacterQuestAssetStore.InstallOutboxIdentities`。加载、业务请求和保存不自动改结构。本轮未升级开发库。

## 仍有边界

当前 `QuestOperation` 仅有Accept/Refresh/TurnIn，未映射任务放弃请求；不捏造窗口操作码或删除历史策略。未知宏/未资格资料仍整链拒绝。普通自用物品的原消费/施用业务不因本轮场景事件投影而宣布全部内存化；它的严格兼容事务仍保留。本轮也没有更换客户端协议、场景事件图或资料定义来源。

## 验证与待集中测试

本模块27个修改源文件的复用静态检查通过。Task入口遇到uv全局cache拒绝访问后，用现有 `.venv/Scripts/python.exe` 执行同一个 `scripts/dev/check_server_reuse.py`，未改检查规则。生产编译0警告/0错误及56文件最终检查见[本轮集成记录](../services/ordinary-module-memory-20261013.md)。未跑测试、未编译测试项目、未访问业务/资料数据库、未部署，不宣称延迟已降低或实机验收。

待集中测试：接取/连续交付/Completed重送，收集目标随连续购买实时变化，NPC give/get一次性菜单，混合金币/币种/经验/技能/快捷栏奖励，升级HP与活跃Buff/回收同批预编译拒绝，满包任务掉落与普通掉落合批，512窗口外旧死亡与新lease/新任务边界，异步保存失败/未知提交同batch恢复、确认期间新任务变更，重复同图同event物品根token分别完成，传送checkpoint与到达事件重连，角色A保存忙时B任务操作，旧journal恢复及正常退出/停服收尾。
