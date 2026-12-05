# 五服务原生入场的 PG 冷加载类型拒绝

集中测试的真实 HTTP/RSA/RC4 链已经完成 World 认证及选角，随后等待 Zone `12767` 超时。Game 尚未交接 Map actor；Archive 报两条未决冷请求。没有证据表明该问题来自12288事件积压、网络延迟或地图容量。

最小复现直接反射本批真实 `Impact.PersistenceHost` 的 `ArchiveFixedAssetExecutor.Load`，使用当前开发PG中的新角色、当前资源装备定义及公共 `CharacterSessionInitialization.InitializeLocal`。空来源队列即稳定失败：`PostgresDatabaseException → Npgsql.PostgresException`，SQLSTATE **42804**，位置为 `ArchiveFixedAssetExecutor.Owners.cs` 的 acquire UPDATE。日志只保留类型、调用栈与SqlState，没有密码、SQL正文或配置；初次结果在 `work/tmp/five-service-concentrated-tests-20261015/cold-initial.*`。这次复现故意在实际故障处失败，不能计为测试通过。

通用 `BusinessParameters.AddWithValue` 按当前PG数字布尔列约定将 `bool` 转为 `long 0/1`，冷加载SQL却写成 `CASE WHEN @same THEN`，PG要求条件是boolean。修改为 `CASE WHEN @same<>0 THEN`，保持公共参数及既有数字布尔列约定，没有全局更改参数类型。

Archive公共执行入口同时区分确定拒绝：只有已进入真实固定 Load/Reserve 的原冷根，且PG返回 `Rejected`、SQLSTATE class42语法/类型/结构拒绝时，才按该同步事务已回滚返回明确失败。Load/Reserve的SQL与完整结果构造均在唯一Commit前；网络、取消、未知Commit及提交后发布失败继续保留unknown。不能把所有InvalidRequest、后续读取或owner为空推定为原请求失败，也不以新请求替换原未知根。

Archive异常诊断补齐安全的操作枚举、角色号、原correlation、异常类型、调用栈和SqlState，拒绝日志不会输出Message、SQL正文、配置及请求参数。

原真实服务中的两条未知根没有因本修复被清除或伪造正常退休，运行恢复由整合记录单独登记。最小复现失败夹具也保留，未强制清理不确定owner。修复后实际运行 `ArchiveColdLoadPg`：空队列与12288来源快照的真实冷加载、原owner释放均通过，1组通过0失败，结果在 `cold-recheck.*`。它不是原生五进程入场成功的证据。

## 精确冷请求回执与恢复

本批另补齐整个 `CharacterLoad / ReserveIdentifiers` 公共类别的精确恢复。`ArchivePersistenceCall` 固定 OperationId、规范hash、原producer、account/character及完整typed请求，Execute/Resolve/Confirm共享同一身份；传输correlation换连接时可以变化，业务根不变。Archive wire升级为3，拒绝新旧客户端混用，没有另建玩法数据库或专用测试schema。

实际 Load/Reserve 复用 `ArchiveBusinessUnitOfWork` 借用同一物理事务；原算法的Commit仅释放借用savepoint，最终副作用与固定结果在 `archive_business_operations` 的 `cold/` 类别同批提交。Execute与Resolve先拿相同原root advisory锁，再拿同一真实角色行锁，因而原事务仍可提交时不能给出NotStarted。原根不同body/hash/producer/角色明确冲突；恢复返回原始快照或ID范围，不重新读取快照、不再分配一批ID。

Game只在 `IAppliedCharacterAssetPersistence.Loaded` 真正安装角色快照后确认；ID范围在公共Refill把原IDs放进对应角色队列后，经 `IdentifiersInstalled` 确认。收到RPC本身不算应用。Confirm成功才移除本机有界pending记录；PG压缩大结果为带原根/hash/producer的明确Confirmed墓碑。墓碑保留历史证据，不按时间直接删除，防止旧Execute再次获取owner或分配IDs。未来若要删除墓碑，必须有原producer/owner的公共持久fence及反重放前缀，当前没有用TTL猜测这些事实。

每个角色/token及item/ground槽只保留一条异步flight；调度worker只观察完成Task，网络等待通过真正async/await进行，失败后仍Resolve同一个根。Confirm同样是异步flight，无monitor跨await，也不为每条等待占用ThreadPool线程。公共work-pool在首次副作用前通过 `TryRetainCompletion` 保留实际原头：若fresh调用已过期，则禁止迟到的异步Resolve后偷偷发起acquire；已经接纳的固定根跨观察、调用取消和停服观察期限继续，保留角色顺序并释放worker给其他角色。尚未接纳的普通新工作继续保留原有有界期限。

在精确NotStarted且从未提交Execute时，已结束fresh来源会移除自己的pending槽；Resolve快速返回Busy而任务稍后才过期，也由该真实source completion清除本地未提交槽。这里依据原source已结束及本地从未提交副作用的证明，不按时间删除unknown，不丢弃已提交或在途原根。

`ArchiveColdReceiptsPg` 使用真实PG验证：原Execute被角色行锁挡住时，同根Resolve必须等它提交；丢弃原响应后返回逐字相同快照；Load与Reserve异体同根冲突；Confirm压缩PG结果且再次Execute只返回Confirmed。实际1组通过0失败，报告 `cold-receipts-initial.*`。期限/worker隔离专项、真实五进程原生压力与断线验收分别由本批后续结果记录，不据小规模公共契约测试宣称百人容量达标。

最后统一构建后实际运行 `ArchiveColdReceiptsPg` 与 `RetainedCompletionQueue` 两组，**2通过、0失败**，报告及独立日志为 `work/tmp/five-service-concentrated-tests-20261015/cold-final-recheck.*`，stderr为空。后者执行真实WorkPool与真实Remote适配器，使用受控异步传输分别验证在途Execute、迟到NotStarted及快速Busy；验证原根跨观察/取消/停服期限、worker继续处理B角色、每槽只提交一次、真正Loaded前不Confirm、晚到fresh来源不执行且不漏槽。PG组执行真实本机选定开发PG，不使用假持久化；该范围没有启动、停止或部署现有五服务。真实五进程压力和客户端验收仍以整合记录为准。
