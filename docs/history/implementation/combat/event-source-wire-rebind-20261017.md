# 战斗事件来源跨服纯值与夹具清理安全门 2026-10-17

## 本次范围与原故障

当前Impact `18.0.1.58`，游戏SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。只修Game/Map公共事件来源的内部传输；不修改客户端RMI、原始C字段或候选战斗算法。

22:22五服务构建部署后，御神鞭2939实际入图并退休。后续斧2940的 `work/logs/20261017/axe-dummy-142831/` 在准入阶段超时，未进入技能测试。Map记录 `MapActorReserve / NotSupportedException`，没有实际2940演员。五主DLL及可比Impact依赖运行/构建哈希一致，未发现版本复制漂移。Game的 `GameConfigurationRead` exact-peer拒绝已经出现在服务启动期，不作为本次斧准入的已确认因果。

旧 `EquipmentEffectEvent` 直接跨服传整个 `CandidateCombatEffectProgram`，其中Once/End为抽象执行命令，其他分支还有本地委托。Map是在反序列化完整事件后才试图canonical重绑定，真实非空事件因此不能抵达重绑定入口。使用同批旧DLL、同一只读规范库的独立最小复现已确认：51521、51522、51523、51524与50727在 `$.program.once[0]` 对 `CandidateEffectOnceCommand` 解码抛 `NotSupportedException`。证据 `work/tmp/four-profession-event-wire-before-repro.log`。该复现不连接业务PG、不启停服务。原日志空堆栈来自保留器选择无堆栈的inner exception；完整外层异常的JSON路径已由本次复现保存。

## 公共修复

`EquipmentEffectEvent` 使用封闭JSON codec，只传EffectId、当前事件头、来源EffectId、物理暴击条件及原始定义指纹。指纹包含原始EffectId/client_key/source_row/source_sha256/resource_hash/raw_fields。编译Program、抽象命令和Func不再进入wire。解码后的来源对象禁止读取Program，必须先经Map的 `FreezeTransferredAssetView` 核对完整来源/头/指纹，再替换为该进程同规范Catalog的已编译canonical事件。现有公共入口同时覆盖真实准入及后续typed资产替换。

指纹只证明同版本来源与传输一致性；不把C资料升级为官方S定义，也不证明候选概率、周期或HP算法是官服算法。事件时长的现有 `-2/-1/非负` 值与原头资格边界保留，不按某职业/技能ID开例外。

## 夹具清理故障与安全门

旧 `DevelopmentDatabaseTestFixture.DisposeAsync` 默认在发现尚持有owner_token时，按已知账号名Authorize并直接清token后删测试角色。因此2940的 `WaitReleased` finally抛出后，自动Dispose仍打印cleaned1，随后Archive旧Release在缺角色处反复失败。cleaned1不等于原Archive owner实际释放；删除已是旧夹具造成的既成事实，本次不手工clear owner、不伪造保存回执。

公共Dispose现在一律在发现仍持有writer的准确角色时停止清理并保留全部原行；仅账号命名空间相符不再构成释放证明。保留角色ID诊断，不输出token。录制run清理继续复用同一安全门。既有2940的内存准入/恢复义务不能靠此源修复热更消除，也不能被写成Saved或正常排空成功；异常恢复须单独保留旧identity、原日志与未完成边界。

## 定向验证、构建与剩余运行边界

新增 `AxeScytheMechanismTests.EventWire.cs`，由既有Road故障最小复现入口调用：四职业各左右分支1/30/60级共24个当前真实来源计划，以及Road50727，逐项执行实际 `MapReserveActorRequest` JSON往返、canonical字节一致、未重绑Program拒绝、Map本地canonical重绑定和篡改来源指纹拒绝。零事件来源亦覆盖。没有新增全量测试入口。

旧DLL故障最小复现与修改文件 `git diff --check` 通过。主任务统一增量生产构建0警告0错误，修改的2个生产文件 `server:reuse:check --files` 通过，记录为 `work/tmp/four-profession-final-event-wire-production-build.log` 与 `work/tmp/four-profession-final-event-wire-reuse.log`。测试首次编译发现新安全门用例把 `BusinessDataReader` 当作有 `GetGuid` 的原生reader，CS1061保留在 `work/tmp/four-profession-final-cooldown-event-test-build.log`；改用其现有 `GetFieldValue<Guid>` 后，统一测试项目增量构建0警告0错误，记录 `work/tmp/four-profession-final-cooldown-event-test-build-fixed.log`。没有因部署启动全量检查。

独立 `--fixture-owner-safety-repro` 最小PG入口已实际exit0：prefix `rg2031e2d4c99d`、角色2941、epoch1。通过实际 `ArchiveFixedAssetExecutor.Load` 取得owner后尝试Dispose，拒绝且账号/角色、epoch、token、Game归属、lease和保存基线完全保留；再由同一原Archive owner按原版本0/序号0正常Release，准确prefix的记录run观察 `Owned=false` 后清理，并核对准确账号/角色/state三行均消失。证据 `work/tmp/four-profession-final-fixture-owner-repro.log`。宿主executor因internal沿用现有ArchiveColdLoadPg的反射方式；业务调用、事务和owner控制没有替换为测试SQL。外层独立settings持有正常Archive执行连接，避免拒绝Dispose已关闭的fixture池被再次使用。未写假token行，不清token，不建schema，不巡检无关角色。

`work/tmp/four-profession-final-event-road-repro.log` 完整入口exit0，全部25项 `EVENT WIRE` 通过，含24个四职业分支/等级来源计划与非空Road50727：实际准入JSON往返、canonical一致、不可提前执行、Map本地重绑与篡改拒绝。真实Road公共HP候选场景同时覆盖严格低于30%边界、相等/高于边界不触发、准确3只己方宠/其他owner隔离、满血与实际低血宠成本及本人恢复、反向插入次序、撤销来源、同一提案成本先于恢复、后续不重复及死亡/离场拒绝。这里只确认当前实现的候选策略，未升级为官服算法。

## 旧运行异常收口与新构建发布

旧批次正常排空未能完成：Game进入RecoveryRequired，Login与Map分别正常stop/exit0。核对当前旧批次完整业务日志，实际只有已释放的2939与被旧夹具误删的2940；没有据此扩大处理无关角色。处理者使用本聊天用户“后续无需询问可自行部署重启”的明确授权，核对原进程句柄、PID/启动时间、runtimeDLL及identity后，仅异常终止仍在的Gateway44600、Game39696和Archive17948。`work/tmp/four-profession-final-admission-abnormal-intent.json`、`four-profession-final-admission-abnormal-exits.json`及各角色 `*-original-state.json` / `*-original-drain.json`保留原状态和过程，三项异常退出均明确 `SafelyStopped=false`、`Saved=false`；这不是正常排空、保存成功或2940 owner实际释放证明。没有手工清token，没有改normal drain/fence伪造成功。

原实例实际退出后，复用现有manager `recover-crashed all` 退休已退出的原identity，再configure/copy/up，均成功。新五服务Archive19956、Login16228、Game33352、Map42304、Gateway8068在 `work/tmp/four-profession-final-event-wire-fleet.json`、`four-profession-final-event-wire-dependency-hashes.json`和`four-profession-final-event-wire-ports.json`核对Ready、鉴权、主DLL及可比Impact依赖哈希、6545–6548实际Gateway端口，未决操作为0。该健康快照属于本次发布检查，不替代后续战斗验证。

## 发布后原生准入与本次事件来源验收

斧 `work/logs/20261017/axe-dummy-144318/` 角色2943，使用实际左分支60级非空事件来源成功跨Game/Map入图；52875严格施法通过，取得52875本体与准确52876子伤、当前120714根，完整窗口目标HP减少154111，无失败、拒绝或取消。本人本体、子伤和周期效果分别保留在receipts，不把窗口HP全部归为本体。随后原owner实际释放，准确夹具清理1账号/1角色。

镰刀 `work/logs/20261017/scythe-dummy-144351/` 角色2944，实际合法路径学习Road50727，原生登记确认撤销52503并授予52512，非空Road事件来源成功入图；52511、52512、52513均严格通过。随后原owner实际释放，准确清理1账号/1角色。批次console和exit结果见 `work/tmp/four-profession-final-20261017-144318-results.json` 与对应axe/scythe日志。本节确认事件来源codec修复后的真实准入和这四项技能；四人进阶组队、御神鞭自体rider和最终全批次健康由主任务中央报告继续收口，不从本节外推图形客户端动画或全部组合验收。
