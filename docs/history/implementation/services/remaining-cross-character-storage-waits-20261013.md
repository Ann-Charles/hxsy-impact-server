# 紧急修复后的跨角色存储等待复核

后续状态：本记录保留审计时的源码结论；奖励等待、GM定位及资产/HP公平排队已在同日[后续实现](cross-character-fair-persistence-20261013.md)收敛，必要编译/静态检查通过，仍待集中测试与部署。下表不能再作为这些入口尚未修改的当前状态。

日期：2026-10-13。只读核对当前源码及本机连接配置的容量/超时字段；没有查询运行数据库锁、采样、测试、编译、部署或修改业务代码。结论是可触发的等待链，不代表已经测得当前卡顿均由这些路径造成。此前修复见[mmo-urgent-correctness-20261013.md](mmo-urgent-correctness-20261013.md)。

## 结论

仍有间接互拖：角色顺序与接纳额度已隔离，但数据库等锁、网络等待、保存确认仍占有限工作者或同类连接名额。多个慢角色占满名额后，无关角色会排队。单个A直接拖住B的确定入口仍有外部GM在线状态扫描。

配置文件最大PG连接为16，后台/续租没有覆盖默认配额，按当前代码得到前台10、后台4、续租2。资产入口随池容量配置2名前台和4名保存工作者。配置中的锁等待5秒、普通命令15秒、连接接纳10秒、一次数据库操作30秒；这些不包含工作池开始执行之前的全部排队时间，也不是整个业务的最长耗时。

| 路径 | 确认的剩余等待 | 代码入口 |
| --- | --- | --- |
| 资产前台 | 2个慢加载/ID预留/释放就能占满2个工作者，B即使有空闲PG连接仍要排队 | `BusinessDatabaseTarget.EnableAssets`、`CharacterAssetCoordinator.PrepareAsync/Refill`、`CharacterPersistenceWorkPool.Run` |
| 资产后台 | 4个慢保存占满4个工作者；B保存推迟，最老未保存年龄达到2秒后也可能被停止接纳新资产操作 | `CharacterPersistenceWorkPool.Run`、`CharacterAssetCoordinator.Save`、`RequireAdmission` |
| HP与资产保存 | HP虽有独立4个工作者，仍与资产保存共用4个PG后台连接，能相互占满容量 | `CharacterCombatStore.SchedulePendingHealth`、`PostgresConnectionPool.RentAsync` |
| 奖励结算 | 4个奖励工作者等待各自角色保存确认/任务事务时继续占业务执行名额；第5个角色的奖励头等待 | `DeathRewardDispatcher.RunAsync` 中 `FlushThroughAsync/RecordOwnedDeaths/SettleBatch` |
| 续租 | 已有2个独立工作者与`SKIP LOCKED`，普通行锁不会阻塞整批；连接/网络等待或角色内存门仍可占住工作者 | `CharacterAssetCoordinator.RenewalWorker`、`PostgresCharacterAssetPersistence.RenewOne` |
| 外部GM | 指定B仍先串行读取所有在线角色；A的状态读取先经过资产Flush，因而B的GM命令可被A挡住 | `LocalGmCommands.ExecuteAsync → OnlineAsync → ZoneSession.ExecuteGmAsync → EnterAssetOperationAsync` |

外部GM范围包括管理接口及在线列表；聊天GM直接在自己的会话执行，不因此扫描全部玩家。

工作池没有独立的每项排队截止时间，数据库预算在`BusinessDatabase.Open`才建立。`BusinessConnection`多处使用异步数据库API后同步等待；大量阻塞还存在公共.NET线程池压力风险，本轮没有压力数据可量化其对场景Tick的影响。

## 已有边界与下一步

本轮限定调用链未发现正常在线战斗仍持共享scene gate等待PG的确定路径：生产注入`BufferedRuntimeAttributes`并开启Assets；存储提交公共助手释放scene gate后再checkpoint/调用存储；场景调度已有独立worker。场景内重CPU计算仍会串行影响该场景，但需与数据库锁等待分开判断。兼容同步authority不能直接当作生产故障证据。

优先级：先让奖励保存确认等待退出共享执行名额，再收敛资产工作池/HP共享后台容量的公平调度与排队期限；GM指定角色直接定位，在线列表读内存状态。遇数据库锁忙时保留原冻结批次、回执与角色顺序，退出工作者后按角色重试，不把未知提交改成新身份重做。不能仅增大池，也不能删除同一角色/账号共享资产所需的事务与归属锁。

待集中测试：2个前台慢角色、4个资产慢保存、4个HP慢写和4个奖励慢角色分别制造等待时，独立B的输入、保存年龄、奖励结算、租约和GM操作；分别记录排队、连接接纳、数据库锁及执行时间。
