# Map 共同完成 Release 的紧凑证明

后续统一编译、契约负例和最新百人矩阵结果见[集中复验记录](../../validation/five-service-scheduling-concentrated-retest-20261015.md)。以下保留实现阶段记录，当前验证范围以该复验为准。

第四轮百人突发测试已把四轮 baseline 从约 25.96 秒降到约 10.64 秒，但实际请求仍重复编码较大的证明图。原 `MapCommonReleaseRequest` 携带整个 `CommonCoordinatorSnapshot`：Plan、Prepared、Decision、Applied、Finalize、Finalized、Completion 及每个确认内的同一完整 Completion 多次出现；正常样本约 58KB。Map Release 实际消费一个完整共同完成证明、全部参与者已确认该证明的声明及本地真实 journal。运行数据和下一轮结果以集中测试主记录为准；本记录不声明该源码修复已测试或已改善 p95。

## 紧凑值与原证明边界

公共 `MapCommonReleaseRequest` 现在只包含 `Completion`、`Confirmations` 和目标 `Participant`。Completion 仍是原完整 `CommonCompletionProof`，不删除 Commit/Prepared/Applied/Finalize/Finalized 证据；每个 `MapCommonCompletionConfirmation` 保留完整 operation identity、实际 participant、FinalizeId 及该完整 Completion 的规范 SHA256。不是只传 count、participant 名称或一个“完成了”的布尔量。

Game 公共 `FromCompleted` 从真实 coordinator 返回的 completed snapshot 产生值：核对 Finalized 进度、原 identity/owner/actor/plan/容量类别、Prepared/Applied/Decision/Finalize/Finalized 全部原集合、无 Abort、原 durable decision，以及每个实际 `CommonCompletionConfirmedReceipt` 的 participant 和整个 Completion。只有全体声明参与者恰好各一个确认且原完整 proof 匹配，才投影为紧凑引用。投影沿原 plan participant 顺序，避免字典插入顺序改变重放字节。

这仍依赖已认证的原 Game coordinator 对实际回执负责；引用不是每个参与者新增的数字签名，也不能使一个自行构造 DTO 获得执行证明。Common coordinator 和各参与者原来对真实 Prepare/Applied/Finalized/Confirmed 的核对全部保留。两个参数的旧源码构造形式仍调用同一严格工厂；wire 不再包含 Completed snapshot，不接受旧字段或自动降级。

## Map 统一入口

Map `ReleaseAsync` 在接收端重新计算完整 proof 的 hash，核对精确声明 participant 集合、唯一性、每个完整 identity、FinalizeId 和 proofHash。Count 相同但缺/重/换角色、owner epoch、actor incarnation、Finalize 或 proof 的请求不能通过。

随后保留原 authenticated Game/实际 Map 身份核对，并核对该真实本地 entry 的 Completion；除了原 Finalize 比较，现在还明确比较完整 Finalized participant/result 集合。没有本地真实 Confirm 就不能发布。最终 `ReleaseCoreAsync` 直接接收该完整 Completion，不构造任何字段缺失的伪 `CommonCoordinatorSnapshot`；Game 本地资产 Release 继续消费原完整 snapshot。

原根发布 flight、故障重试及发布出口不变。规范请求 hash 同时固定紧凑引用和完整 proof，改动后的重放仍被拒绝。将原 entry 的 `ReleasingHash` 比较放在 `Released` 早退之前：即使全局 bounded receipt cache 已淘汰该根，只要本地 entry 仍保留，改变原字节的重放不能靠 Released 早退跳过检查。同根同值重放复用原完成，不重发布。

## 工程及验证边界

生产修改仅为新增 Core `Scenes/Contracts/MapCommonReleaseRequest.cs`、移除 `MapCommonMessages.cs` 中的旧声明、Map `MapCommonParticipantAdapter.ReleaseAsync/ReleaseCoreAsync`，以及 Game `GameMapBridge` 的统一工厂调用。其他负责人同批在上述共享文件的 Prepare 功能区有独立修改，已按区域保留。内部 RPC v2 和新 typed 字段在同批全量服务构建中更新，不与旧字段形状自动兼容。

本处理者执行修改文件 `git diff --check`，通过；生产源码于 UTC 2026-10-15 07:30:42 正式冻结，此后不再修改源码。未自行编译、测试、更新配置、数据库或服务。必要构建、统一复用检查和运行结果由主处理者记录。

测试负责人已接入真实 Map runtime/源前缀退休组，待统一执行：未本地确认拒绝；工厂缺/重/改原确认拒绝；server 缺/重 participant、错身份/finalize/hash/source/actor/owner 拒绝；内部自洽替换 proof 仍不匹配真实本地 journal；compact codec roundtrip；相同根重复 Release 不重发布；compact 字节数至少比旧完整 snapshot 请求减半；既有满来源退休链继续通过。最终数据尺寸和百人 p95 必须使用新构建实测，不以源码投影直接宣布性能完成。
