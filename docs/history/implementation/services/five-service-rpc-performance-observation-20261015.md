# 五服务 RPC 与 Map 调度性能观测

本记录属于百人集中测试后的诊断补充。只增加受开关控制的耗时和计数观测，不修改共同决定、原根、hash、认证、接纳预算、背压、线程池容量、超时或六阶段场景推进语义。构建、更新与下一轮实际结果由集中测试主记录汇总。

## 开启与日志

在启动服务进程前设置进程环境变量 `IMPACT_PERF_DIAGNOSTICS=1`，由管理器/夹具启动的服务子进程继承。默认关闭，进程内只读取一次开关；修改开关需重新启动对应进程。没有写入业务配置或协议字段，没有额外周期任务、数据库读取或后台日志队列。

输出为一行 `perf_diag {JSON}`。按固定 `stage + operation + scope` 聚合，最多每个分组每秒一条；第一个耗时达到 100ms 的样本可提前输出，其后仍按一秒合并。每条包括时间、最慢样本原 requestId、样本数、窗口、平均/最大 bytes、各指标 average/maximum、线程池 pending/thread/completed 及 completed 增量、GC 各代累计收集次数。无 body、SQL、连接串、key、proof 或配置值。日志不是逐帧原始样本，因此不能从这些聚合日志直接计算精确 p95；原生矩阵及 Game 共同阶段原样本继续提供 p95。

聚合键不含 requestId，不按每个请求新增长期统计项。打印及 JSON 格式化在短聚合 gate 外；关闭开关时不分配指标数组、不读取时钟、不更新观测计数或聚合数据。开启时仍有观测开销，尤其 Console 单 writer，应结合正常日志量判断扰动。

## RPC 指标

| stage | 范围 |
| --- | --- |
| `rpc-invoke-encode` | 调用侧 arguments 编码、CallHash、retained 大小规范化及短元数据 gate |
| `rpc-freeze` | 原请求外壳编码、冻结 payload hash、非等待式输出接纳 |
| `rpc-reader` | 完整帧读取等待、帧 Parse/Decode、认证外壳 Decode、payload hash、认证 proof 上下文、请求/响应外壳 Decode、CallHash、retained 规范化及 reader 总占用 |
| `rpc-ledger` | 登记接纳→Task.Run 开始的 `queueMs`、handler 第一次返回 Task 前的 `synchronousMs`、包含内部 await 的 `handlerMs` |
| `rpc-completion-admission` | response/confirm 冻结与等待 outbox 接纳，区分 `freezeMs` 和 `admissionMs` |
| `rpc-outbox` | 已接纳→唯一 writer 开始的 `queueMs`，及本次 writer 总 wall 时间 |
| `rpc-write` | 唯一 writer 的 `signMs`、最终 `encodeMs`、实际 LengthPrefixed/socket `writeMs` |
| `rpc-response-value` | 已验证响应值回到调用侧后的 typed 业务值 Decode |

`rpc-reader` 的 `readWaitMs` 包含无数据等待、收完整帧及等待续执行的 wall 时间，不是 reader CPU；它不触发首个慢样本提前打印。`readerBusyMs` 从帧解析后开始，包含 verify、处理/登记及 reader 自己等待 completion 输出接纳，须与 `frameDecodeMs` 和 `completionMs` 分开看。所有 Ms 都是 Stopwatch wall 时间，包含抢占/GC；不能单凭同步步骤 wall 时间宣称精确 CPU 消耗或网络 RTT。

后续[有界纯预处理](five-service-rpc-ordered-preprocessing-20261015.md)把解析/认证/hash移到并行纯任务，新增 `preprocessQueueMs`（仅该 Task.Run 调度等待）、`preprocessMs`（纯任务执行 wall）、`orderedWaitMs`（队首 consumer 等纯任务完成）、`readyWaitMs`（已算完结果等待前序消费）及 `readerCommitMs`（唯一按序 consumer 处理/接纳/TCS/Confirm）。**这之后 `readerBusyMs` 保留原每帧逻辑步骤总量：preprocess 减 frameDecode 加 readerCommit；不同帧会重叠，不能再求和当作唯一 reader 的串行占用。** 对比需同时观察新指标及真实端到端 p95，不能把 CPU 搬到线程池后只看 readerCommit 变短就宣布总耗时改善。

reader 与 writer 的 bytes 是本次实际 JSON 帧 body 字节数（不含四字节长度头）；invoke/ledger/outbox/freeze 的 bytes 是原有保留预算计数，含既有倍数或固定开销，不能冒充网络字节数；`rpc-response-value` 未二次编码计数，bytes 为 0。Response 的 operation 来自原已登记调用，Confirm 没有可用 operation 时保持 Confirm 类别。

Task.Run 的 queue 大而 handler 小、同时线程池 pending 高，可定位到调度等待；synchronous 大需要再对 typed 解码/公共 gate 或业务执行取样；handler 大而 synchronous 小表明内部 await 或后续续执行等待。outbox queue、completion admission 与 socket write 分开，可以判断是否是接纳/唯一 writer 队列或实际写入等待。reader 分段持续大时，再用 CPU 采样判定编码/规范化占比，不能直接改 hash 或跳过认证。

## Map 指标

`map-dispatch / ScheduledTick` 分别记录 Fury、怪物技能、普通怪物攻击、玩家普攻、玩家技能、召唤物六个原阶段和总 wall 时间，scope 为实际场景 map key/instance/epoch。六者原调用顺序和各自 `UpdateActors` 调用均保留。

`SharedSceneInstance.UpdateActors` 仅在诊断开启时增加原子累计次数和 Stopwatch ticks；计时体为原 `UpdateActorsCore`，不获取新 world gate，不改变时钟、actor、journal 或预约状态。Map Dispatch 前后读取只读累计计数差，输出 `worldUpdateCount` 和 `worldUpdateMs`。六阶段之间其它线程可以执行同一世界操作，差值可能包含这些并发调用；若存在递归推进，累计时间为 inclusive，不能把它等同于单次 Tick 的精确线程 CPU。读取的两个计数为独立原子采样，边界正在完成的调用可跨相邻窗口，长窗口累计更可靠。

## 源码与待验证

修改为 Transport 的 `ServicePerformanceDiagnostics.cs`、`ServiceRpcPeer.cs`、`ServiceRpcWire.cs`、`ServiceRpcLedger.cs`、`FairTransportOutbox.cs`，Core 的 `SharedSceneDiagnostics.cs`、`SharedSceneInstance.cs` 以及 Map 的 `MapRuntime.cs`。

本处理者仅做修改文件 `git diff --check` 和调用点静态核对，没有编译、测试、部署或操作服务。新的测量结构均为内部非 wire 值；RpcPacket/RpcCall/RpcAuthenticated 的 JSON 字段及 required/unmapped 检查不变。待统一编译后复验开关关闭/开启、合法帧规范字节和 hash/认证不变；满载/断链时原接纳与未知根保留；对比百人同口径突发 p95、各共同阶段与上述诊断，随后依据测量修复，不能据观测源码宣称性能改善。
