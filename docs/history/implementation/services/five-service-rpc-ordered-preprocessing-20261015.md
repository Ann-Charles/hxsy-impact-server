# 公共 RPC 有界纯预处理与按序接纳

后续统一编译、定向故障检查与最新百人矩阵已完成，实际结果及剩余性能边界见[集中复验记录](../../validation/five-service-scheduling-concentrated-retest-20261015.md)。以下保留机制和实现阶段记录。

百人集中测试第三轮的 Map 观测显示：六阶段调度平均约 8ms、最大约 20ms，而五种共同请求在唯一 reader 上逐帧执行大 JSON 解析、完整校验与规范化/hash，形成确定的串行计算量。具体运行窗口、统计与端到端结果由集中测试主记录汇总；此处记录随后源码修复及待验证约束，不宣称新实现已有性能结果。

## 公共机制

`OrderedTransportPreprocessor<TFrame,TPrepared>` 只有一个 raw producer 和一个按序 consumer。producer 先取得固定帧预约，再通过既有长度前缀入口读一个有上限的原帧，分配该真实 wire 位置，立即发布纯预处理 Task，不等待窗口填满。不同帧的纯任务可以并行；consumer 只等待队首 Task，且成功交付的 `PreparedFrame` 必须 Dispose 后才能消费下一位置。

ServiceRpcPeer 的纯 `PrepareIncoming` 仅执行原 Parse、required/unmapped、完整认证/哈希、请求类型/标识、CallHash 和 retained 大小计算。原 source/target/session/sequence/binding/hash/proof 验证全部保留；任务不读业务归属、不检查控制通道接纳、不接触ledger、TCS、handler或输出。唯一 consumer 按原 wire 顺序处理 correlation、重复根、预算/control reserve、ledger 接纳、响应完成及 Confirm；业务成功、未知结果及防重语义不变。握手继续使用原逐帧入口。

序号按物理帧顺序固定，纯任务只验证对应位置；后帧即使先算完，也没有提前接纳权限。任一前帧准备失败会把整个有序消费器置为永久失败并取消 producer，后续 Read 不能绕过该失败交付结果。已接纳业务仍由原 ledger/业务来源完成，不因预处理取消重新执行。

## 容量与停止

每个预处理帧沿用现有 retained 计费形状，以 `3 × MaximumFrameBytes + 4096` 固定预约。窗口为 `min(8, Environment.ProcessorCount, MaximumPendingRequests, floor(MaximumRetainedBytes / 每帧预约))`；最大固定预约不会超过原配置字节预算。该值是保守的流转留存计费，**不是准确 CLR 大小，也不能据此宣称整个进程内存不增长**；原 incoming ledger、outbox 及其它已有预算仍各自有效。

窗口算出 0 或 1 时，Peer 使用原单帧同步准备路径，不用 Math.Max 扩大预算，不因既有较小 frame/retained 组合引入配置拒绝。新 helper 本身要求至少可预约一个完整帧，直接调用方不能绕过其容量规则。

窗口 slot 覆盖正在读取、排队、纯计算、已计算未按序消费及当前消费租约，只有该位置完成按序消费才释放。停止先取消真实读取，等待 producer，再等待所有已启动纯任务（包括尚未发布到 channel 的任务）实际结束；这之前不归零预约或假装任务已取消。待纯任务结束后再次核对停止状态，不在停止后交付 PreparedFrame。停止与 Read 恢复的 CTS Dispose 竞态保留原取消/前帧错误，不用 ObjectDisposed 覆盖；清理也不会因取消回调异常跳过实际 join。

## 诊断和验证边界

性能开关仍为 `IMPACT_PERF_DIAGNOSTICS=1`，定义见[观测说明](five-service-rpc-performance-observation-20261015.md)。新增纯任务 queue/执行、队首等待、已算完等待和唯一 consumer 提交时长；原 readerBusy 按每帧相同逻辑步骤计，但并行后会重叠，不能再求和证明串行 reader 占用。

本处理者仅修改 `ServiceRpcPeer.cs`，新增共享 `OrderedTransportPreprocessor.cs` 并更新两份说明，执行修改文件 `git diff --check`；未编译、测试、部署或操作服务。Map 业务和六阶段调度未改。HMAC v2 的独立协议升级由主处理者另行实现、审查及记录，不将该升级冒称本 helper 的无协议变更。

受控测试由本批测试处理者接入原 RPC 组：首帧延迟、后帧纯计算完成但不越序；首租约未消费不能交第二帧；坏前帧阻断后续所有 Read；不等窗口填满；固定窗口/字节预约及0窗口拒绝；停止等待实际挂起纯任务且不交付结果。全部待主处理者统一构建和执行，随后再按相同口径百人突发/顺序防重/退休恢复验证运行效果。
