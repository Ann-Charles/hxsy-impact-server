# 玩家动作请求与失败通知

状态：C51826、S1978 格式和客户端动作锁的设置/清除链已确认；本地解析与失败响应已实现，
用户已确认 Kind=4 操作后能够继续移动。kind 4 的具体业务名称和触发界面尚未确认。

样本为 Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，基址 `0x140000000`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
全部地址为本样本 VA。每轮 IDA 查询前执行 `uv run --frozen task ida:check`，仅通过 MCP 分析。
不套用 `.57` 或旧版协议。

## C51826

注册 `0x14114BCEE` 写入消息字 `0x14174C16C`，序列化 body writer 为 `0x140387F70`。
全部数值为小端，body 15 字节，含 u16 消息号共 17 字节。

| Body 偏移 | 类型 | 消息对象字段 | 本地解析名 |
| --- | --- | --- | --- |
| 0 | byte | +8 | Kind |
| 1 | u32 | +12 | Field12 |
| 5 | u32 | +16 | Field16 |
| 9 | u32 | +20 | Field20 |
| 13 | u16 | +24 | Field24 |

字段名保留消息对象偏移，没有把它们猜成技能、物品或目标坐标。
`PlayerActionRequests.Parse(PacketReader/byte[])` 接收不含消息号的 body，读取全部字段并检查末尾；
截断或多余尾部均拒绝。解析层保留所有 byte kind，不自行决定业务是否支持。

## 再次无法移动的锁

加载后已经用 S63709 清除了 ActorFlags 的输入阻断，用户确认移动和镜头曾恢复。
随后城镇走动后又不能移动，而镜头仍能转动；用户在停止前点过商城及人物面板。
这个操作顺序不证明商城按钮就是根因。

2026-10-07 21:11:17 的本地客户端发送了 Kind=4、其余四字段全零的 C51826。
对应发送业务 `0x1404EB350` 在 `0x1404EB482` 先设置动作组件 DWORD+1448 的 `0x10000`，
再于 `0x1404EB4A5` 发包。普通移动检查 `0x1404E8C60` 在 `0x1404E8D31`
读取 byte+1450 bit0，正好是该 DWORD 的这一位；有位则无法继续普通移动。

这是动作组件+1448 的等待锁，和 ActorFlags+120 的 `0x10000` 处于不同字段。
前者会阻断移动发送，后者会提前跳过镜头和键盘分派。
不能再次发送 S63709 作为所有动作等待的通用解锁；首次输入问题见
[加载后玩家输入标志](../../../implementation/combat/control-input-gate.md)。

该轮 C46982 请求与 S65238 确认计数均为 158，读取器也已确认自身 ACK 递减相应 pending。
因此已有证据支持继续处理 C51826 等待路径，而不是把这个停止直接归因于漏发移动坐标 ACK。
计数相等仍不能排除所有动作或界面条件。

## S1978

注册调用 `0x1411530BB` 使用基础 ID `0x07BA`，在 `0x1411530C5` 写 `0x141F5EB78`。
992 项完整注册模拟无未知调用；初始注册表为空的条件下，实际 wire ID 为 1978，无碰撞递增。
constructor `0x14109E060`，factory `0x1410D3AB0`，reader `0x141129850`。

| Body 偏移 | 类型 | 消息对象偏移 | 用途 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | 对应请求消息号 |
| 4 | u32 | +36 | 请求相关 context；不统一命名为错误码 |

Body 8 字节，含消息号共 10 字节。handler `0x14116F5E0` 先调网络消费者 `0x14107BC80`，
再经 primary bridge +328 → `0x140407D50` → 自身 actor 的 `0x1403CDE00`。
后者匹配 C51826 时，通过自身+2768 的 manager virtual +304 → `0x140477BE0` →
`0x1404E8DD0` 清动作组件+1448 的 `0x30000`，再经 `0x140477310` 恢复 idle 路径。
它不改 ActorFlags+120，且该 C51826 分支没有读取 context。

context 不能通称“错误码”：网络消费者在另一特定请求下，将它作为有符号对象 ID 查缓存，
再清对应缓存 byte+2。没有依据为任意数值赋予“技能不支持”等统一错误文本。
`RequestFailurePackets.Failure(uint requestId, uint context = 0)` 保留两个完整 u32；
本地对不支持的 C51826 使用明确的 context 0，因为已确认的该清锁分支忽略它。

## 本地处理策略与 Kind=7

目前不实现 Kind=4 的动作业务；场景认证和加载完成后严格解析请求，再用 S1978 表示该请求失败，
让客户端执行原有失败清理。不会声称动作成功，也不把未知动作解释为使用某个道具。
2026-10-07 21:26 重开后，用户确认该操作后仍能继续移动，和静态清锁路径及 TCP 回归结果一致。
这项反馈只确认此次等待动作后的移动恢复；跳跃和其他动作业务仍需分别验证。

同号消息 Kind=7 已在 `0x14039E790` 的设置路径出现：它先修改玩家资料+504 的位段，
按参数刷新本地显示，再构造 C51826。初始入场也发送该设置同步；未发现它经过 Kind=4 的上述设锁路径。
本地暂把 Kind=7 作为设置同步解析并记录，和不支持的等待动作区分，不自动给它套用 Kind=4 的失败策略。
完整设置持久化和其他 kind 的业务语义尚未实现。

## 验证与证据

`PlayerActionProtocolTests` 覆盖独立固定字节 fixture、非对称 u32/byte/u16、全部截断、额外尾部、
两个 Parse 入口、Kind=4 零形状、Kind=7 字段保留，以及 S1978 的固定 10B / C51826 context0 回包。
测试均使用合成值，没有官服角色 ID、账号、token、密钥或个人道具资料。
2026-10-07 21:25 的 `uv run --frozen task check` 已全部通过，包含 13 组 C# 检查。
TCP 回归覆盖构造后的自动 Kind=7 不打乱入场顺序、Kind=4/5/6 各自收到 S1978 后继续移动确认、
角色等级/HP/持久 flags 保持，以及随后的背包事务。21:26 已重开本地服务端与独立客户端，
用户随后确认 Kind=4 操作后的真实移动恢复；跳跃仍在独立排查，未据此视为已实现。

原始结果位于 `work/exports/18.0.1.58_21b311448cd9/`：

- `movement-stop-51826-confirmed-summary.json`、`movement-stop-function-0x140387F70.json`：请求布局。
- `movement-stop-function-0x1404EB350.json`、`movement-stop-function-0x1404E8C60.json`：等待锁与移动检查。
- `movement-stop-function-0x1403CDE00.json` 与 `input-camera-function-0x1404E8DD0.json`：失败清理。
- `control-requests-general-failure-id-registration.json`、`control-requests-general-failure-id-collision.json`：实际编号。
- `control-requests-general-failure-code-semantics.json`、`control-requests-general-failure-network-consumer.json`：读取与 context 边界。

完整移动请求与源坐标确认见 [移动协议](movement.md)。
