# 服务间闭链与已接纳输出前缀

部署实链发现：下游 Map 已正常停止，旧 Game 从未 Ready 且没有角色；Game 随后清理 Map RPC client 时，仅因物理连接已关闭就误报此前输出失败，令 Stop 任务固定失败。本记录只处理公共传输前缀语义，不代替业务退休、最终保存或实际部署验收。

`FairTransportOutbox` 分开保存链故障与已接纳输出失败。链关闭后拒绝新入队；只有关闭时仍有已接纳且未写完的消息，才固定记录输出损失。`FlushAcceptedPrefixAsync` 和 `DrainAsync` 对关闭前已经全部写完的前缀成功，对尚未完成的整条或多帧消息继续失败。Socket write 完成只证明本地传输写入；不表示远端业务提交或 Archive Committed。

`ServiceRpcPeer` 同时保存已接纳请求的真实回复义务。处理器完成前断链、回复无法入队或实际写入失败，不能因 outbox 已清空而丢失诊断；即使 incoming 任务已退出，`FlushAcceptedRepliesAsync` 仍返回固定失败。可成功发送的明确未知结果仍沿原规范回复，不重做业务。没有未履行回复、输出已写完的闭链允许 client/server 资源清理；真实失败仍由原 Stop/Drain 记录保留。

初次实现只做源码与文件检查。生产编译、发布和健康结果见[本批整合](../../deployments/five-service-event-capacity-deployment-20261015.md)；随后用户授权的公共协议集中验证如下，实际五进程停服与客户端验收仍分别记录。

本批集中测试新增 `FiveServicePublicFoundationTests.CommonCapacity / OutboxPrefixes / RpcCapacityAndDisconnect / HostLifecycleAtomicity`。测试实际执行双参与者共同协议、独立 Data/Completion/Abort 满账、已确认前缀释放、Outbox 公平队列与多帧断线，以及两端分别满载的认证 loopback TCP、64 KiB 协商、同根重连防重、未入 outbox 回复损失。宿主测试调用真实协调器的内部入口，覆盖启动与退休顺序、观察超时后的原任务继续、真实停服失败保留和最后回复退出屏障；不操作当前部署进程。

2026-10-15 使用总负责人的统一构建实际运行上述4组，4通过、0失败，无需新增源码修复。公共协议约83ms、Outbox约32ms、真实TCP约180ms、宿主约169ms；这些是小规模确定性契约验证耗时，不是百人容量或业务压测指标。报告及独立stdout/stderr位于 `work/tmp/five-service-concentrated-tests-20261015/public-initial.*`，本次stderr为空。测试未启动、停止或部署现有五服务；真实五进程协议、PG存档与大量角色混合操作仍由本批其他验证覆盖。
