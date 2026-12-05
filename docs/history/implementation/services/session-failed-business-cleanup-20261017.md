# 角色入场前清理失败业务根（2026-10-17）

## 现场与范围

御神兔选角日志对应角色2807。10:40:05的商城领取在Archive库存写入时报PG异常；当时Game保留固定业务根。11:01:25再次选角，`PrepareMapSeedAsync → CharacterSessionInitialization.Initialize → ArchiveBusinessGateway.Invoke(SessionInitialize) → ArchiveBusinessJournal.TryGet` 被旧商城根占用挡住；冷加载后的确认回调尚未到达，形成初始化顺序阻塞。

原始证据保持原位：`work/logs/20261017/services/game/50a0e32ba8b44fdc88209948bd26ddf5/stderr.log`、旧Game实例`4f9130f4839846beabfa5769c9edfdc1/stdout.log`和旧Archive实例`55094257b3e4463baec9fc3953e03150/stderr.log`。本轮没有读取或记录账号凭据，没有直接删除运行中的加密pending文件。

用户最终指定失败旧操作直接清理。本批只处理明确失败及Archive已串行证明未提交的旧角色业务根，不将所有异常等同于回滚，也不实现已提交、尚未安装到Game基线的完整重入恢复。

## 公共实现

- `CharacterSessionInitialization.Initialize` 在`SessionInitialize`之前调用公共`ClearFailedSessionOperations`，按实际账号/角色和store查询journal，不按怪物、技能或角色ID特判。
- 增加Game→Archive业务控制模式`RejectUncommitted`。携带原操作ID/hash/producer/完整固定参数，重新校验规范hash；不借该控制重做原领取。Login账号合同只允许原有Execute/Resolve/Confirm，不扩展凭据流程。
- Archive沿用原操作的PG事务advisory lock，先查持久回执。已有Committed原样返回；没有回执时，核对角色归属后写入持久Rejected，禁止迟到Execute重新执行。正在执行的原事务必须先结束，连接错误或等锁失败不能推出未提交。
- Game只在准确ID/操作/hash的Rejected返回后删除journal及内存占用。Confirm阶段继续原确认；Committed、未知结果、发送或清理失败仍保留，不伪称已应用基线。
- 对当前Game typed业务，已知拒绝在公共保存点回滚全部业务修改，保留原操作串行锁，再写Rejected回执并提交。拒绝回复丢失后Resolve或Execute均读到相同拒绝，修好SQL后也不会意外执行旧请求。保存点回滚、拒绝落盘或最终提交失败仍抛出并保留根。
- 已冷加载的公共回调也识别Rejected并清理；所有清理/确认复核准确结果身份。现有严格预约的明确拒绝处理保留。

该控制为内部合同增量，无PG结构迁移；原Execute/Resolve/Confirm枚举值和原hash算法保持。发布时需要Game与Archive完整依赖一起更新。

## 验证与交付边界

Game、Archive必要增量编译通过（0警告/错误）。本次属于已报告实际故障，只编译验证工程并运行原有一组最小PG复现`Mall claim Archive PG owner capability and rollback reproduction`，没有执行全量或其它功能组。原回滚/领取防重断言仍通过，增加：已提交根不被清理、无回执根作废、迟到Execute拒绝、失败回执Resolve、修复错误源后同根仍拒绝，以及库存/版本不泄漏。测试自建的一个账号/角色已由原夹具清理。

日志：`work/tmp/session-failed-root-{game-build,archive-build,repro-build,repro}-20261017.log`。6个修改生产文件的`server:reuse:check`通过，记录为`work/tmp/session-failed-root-reuse-20261017.log`；所改正文/报告的编码、冲突、相对链接及所选文件`git diff --check`通过。首次reuse命令因未把TEMP/TMP定向到work而失败，设置本进程环境后重试通过；未更改全局配置。

本轮未更新、停止或重启运行服务。御神兔当前pending仍在旧Game内存及磁盘中，不将源码/PG夹具通过记为该角色已经解卡。新登录调用顺序、真实客户端重入、多连接及取消与执行竞争的并发组合待集中测试；已提交未安装根的完整入场恢复仍是单独边界。

改前完整正文：`docs/history/snapshots/20261017/session-failed-root-before/docs/`。
