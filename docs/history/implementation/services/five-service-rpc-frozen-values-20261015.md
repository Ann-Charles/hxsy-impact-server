# 五服务 RPC 固定值与封闭包装收口（2026-10-15）

本文主体记录源码交付时点，当时不运行测试或部署。后续用户已授权的集中检查、RPC 公共修复、部署和百人阶段 / 传输测量见[本轮集中复验](../../validation/five-service-baseline-delta-concentrated-retest-20261015.md)，原失败证据继续保留。本文只说明公共 RPC，不替未覆盖的 Game/Map 玩法宣布验收。

## 已确认的重复路径

原 `ServiceRpcPeer.InvokeAsync` 对同一个参数先执行 `ToElement`（序列化、解析及全值检查），再为 `CallHash` 生成完整包装值并重新规范化，为 retained 预算再次规范化；`Send` 又生成 call 包装并在 `RpcOutput` 再次规范化。唯一 writer 为 authenticated、packet 包装重做 `ToElement`。接收端 packet、authenticated、call/response 的 `DeserializeValue` 既重复全值检查，又通过 serializer 重读含完整大 payload 的包装。

这里可去掉的是同一不可变值的重复转换，跨进程实际传输与接收方独立验证仍必须存在。

## 统一机制

- `ArchiveJson.FrozenValue` 使用封闭构造；只有完整验证的 Freeze、FreezeElement、ParseFrozen、ComposeObject 工厂能产生实例，没有可由调用方设置的 `Validated=true` 标志。冻结后的 DTO 数组/集合变化不会修改原值；对外导出的字节均为副本。
- `Freeze` 将可变 DTO 序列化一次，取得独立拥有的只读 JSON 树，在同一遍规范化中检查重复键、节点、深度、数组、属性、字符串、Unicode、数字及规范输出字节界，并缓存 canonical bytes、SHA-256 与长度。
- `ComposeObject` 只接收同配置的工厂值。新增包装检查重复键与属性名，并累计所有子值的总 nodes、最大 depth 和最终 raw/canonical bytes，不能将若干分别合格的子值拼成超预算消息。它按既有 ordinal 属性名顺序拼接已经验证的 canonical 子值，不再次遍历大 payload。
- 同时保留原输入数字拼写和 canonical bytes。比如允许的 `1e64` 规范化后有 65 位数字，但不能把这 65 位强制作为 raw wire 数字发送，导致原本 32 位输入字符上限被误触发。
- `FrozenValue.Property` 只在已完整验证、独立拥有的只读树上选择后代，不接受外部 `JsonElement` 作为“已验证”声明；后代的 canonical/hash 只为它自身计算并缓存。

## RPC 接线与不变契约

1. outgoing arguments 冻结一次。CallHash 的 domain/version/双方身份/requestId/operation 与该 args canonical 组合，retained 预算直接取已冻结长度；call 和 response 包装复用子值。
2. writer 仍是唯一实际 wire sequence 分配者，创建 HMAC 后只组合新元数据和既有 payload 字节，不再对完整业务值执行 `ToElement`。
3. 收到每一个真实 frame，`ParseFrozen` 仍完整检查值树及所有界限。packet/authenticated/call/response 四种封闭包装只读取声明的小元数据，直接保留同一个 owned payload 子树；严格 required、unmapped、enum、number 和嵌套身份解码继续执行。普通业务 DTO 仍按既有严格 serializer 解码。
4. 接收方仍独立规范化并核对完整 payload SHA-256，核对完整 CallHash，并验证 kind、session、真实 sequence、correlation、source、target 与 HMAC。收到 `Confirm`、ledger 防重、稳定 requestId、原回执与未明结果处理未改动。
5. 内部 RPC 协议保持 v2；canonicalization 规则及 HMAC message-v2/call-v1 domain 没有迁移。字节包装的属性排列可能与原非规范 wire 排列不同，但原 canonical bytes/hash 语义不变，枚举仍以原字符串表示。
6. outbox 冻结期间实际同时保留 raw/canonical 两份字节，按二者长度相加计费，不扩大任何队列或 byte cap；大消息因此可能较旧的单份估算更早拒绝，必须由既有有界接纳/未知根处理，不允许跳过预约或回执。

## 复杂度与边界

设 payload 值树有 N 个节点、B 字节、包装有固定 K 个字段。参数冻结及实际接收检查仍是 O(N+B)，对象规范化排序仍按每个对象属性数处理。固定包装元数据检查为 O(K)，复用 payload 后的包装仍需 O(B) 字节复制；SHA-256 与真正网络读写仍是 O(B)。本次没有宣称零拷贝，也没有更换 JSON、HMAC、第三方依赖或 RPC 协议。

不同角色不共享 frozen 值的锁；每个实例的锁只保护该不可变值自身的惰性 byte/hash 缓存。公共公平 outbox、原 receive preprocessing window、ordered admission、ledger 的顺序/容量与业务入口保持原机制。

## 待集中测试

已补 `FiveServicePublicFoundationTests.FrozenJson.cs` 源码，并接到原 authenticated RPC 集中测试组；本批未编译测试工程、未执行。

- 冻结后修改原 DTO 数组、修改导出 byte 副本，原 args/CallHash 必须不变。
- 新旧 canonical 结果逐字节一致；收包独立重算相同哈希。覆盖 Unicode、`UInt64`、负零、精确小数、指数，以及只读集合原有排序规则。
- 单个子值合格但包装后的 nodes/depth/bytes 超界必须拒绝；不同 limits、重复键、畸形 Unicode、超长字符串/数字、数组/属性数量超界仍拒绝。
- positional wire required、unmapped、严格枚举/数字及业务 `[JsonRequired]` 均继续拒绝错误值。
- 对 payload、payloadHash、CallHash、kind、session、sequence、correlation、source、target 任一字段篡改继续拒绝；v1 proof 仍不能冒充 v2。
- 百人相同突发负载对比 `rpc-invoke-encode`、`rpc-freeze`、reader frame/decode/hash/callHash/retained、writer sign/encode 的阶段耗时；本次实现没有新性能验收数据。
- request/response/Confirm、outbox 大消息 byte cap、控制保留容量、已接纳结果输出失败、断线 replay、退休/最终保存/共同完成链按原集中组复验。

源码冻结：2026-10-15 16:10（Asia/Shanghai）。本模块 `git diff --check` 无错误；未执行编译或测试。必要生产编译与统一轻量检查以总负责人批次记录为准；本文不写入运行版本或旧性能结果作为新版本证据。

## 集中测试窗口中的公共入口修复

用户随后授权部署与百人集中测试。执行仍由总负责人统一完成，本模块没有独立构建、测试或操作服务。

- 同实例重连：原 `ConnectAsync` 会被旧 peer 的已完成物理清理异常永久挡住。新增严格物理回收门槛：reader（含其预处理 finally）、writer 以及 deadline 后仍可能运行的最后一次真实写回调均须实际终结，才允许把物理关闭/输出异常作为保留诊断并重新认证同一目标实例。未完成 join、协议/身份/认证、无效帧长及 JSON 错误不能被此路径吞掉。incoming 业务 handler 继续归共享 ledger，重连不等待业务结果、不清未知根、不伪确认原输出；旧异常以有界 `LastRetiredTransportFailure` 保留。
- 新增真实网络夹具：服务已执行原 root 后扣住真实 Confirm 写回调，断开 socket，验证新连接等待旧回调真正结束；释放后 socket 产生真实写失败，随后同实例新 session 重放原 root，应返回原结果且执行计数仍为一，最后由新 link 的真实 Confirm 清理 ledger。该夹具接入原 authenticated RPC 组。
- 首次集中组执行在 Frozen JSON 的 1KiB 字节界夹具处失败，未进入网络；证据为 `work/tmp/five-service-baseline-delta-retest-20261015/focused-initial.json`。这暴露原公共 `BoundedJsonBuffer` 将 writer 的 worst-case `sizeHint` 错当实际输出字节：600 字符 ASCII 的 JSON 实际仅602字节，writer却可申请约1803字节 scratch。现公共 buffer 为 scratch 保留固定有界上限（原逻辑上限的六倍加4KiB，按需分配），在 `Advance` 对真实累计输出严格执行原字节界。`ToArray` 不能输出超界值；极大 hint 仍会拒绝，不提高网络/值字节界。夹具继续保留602字节成功、两个600字符组合超界拒绝，并增加转义后真实超过1KiB的拒绝断言。

以上修复的通过情况以本轮统一复验记录为准；源文件轻量检查无错误，尚未把第一次失败写成通过。
