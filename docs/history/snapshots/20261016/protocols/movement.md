# 场景移动协议

状态：C46982 请求、S65238 坐标确认及 S8825 属性包布局已确认；用户已确认清除加载输入位、完成未实现动作的拒绝响应后，本地可以持续移动。当前确认请求源坐标；B26已接入同地图/场景/实例SourceXY保存恢复，见[位置适配](../../../implementation/combat/live-scene-position-combat-fixes-b26-20261009.md)。碰撞、服务端完整运动模拟及其他玩家广播仍有缺口。

样本：Aura Kingdom Impact / 源神启动 18.0.1.58，模块 `game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。以下均为该样本 VA，不能直接用于其他版本。分析使用 IDA MCP `http://127.0.0.1:13336/mcp`，开始时执行 `uv run --frozen task ida:check` 并核对 IDA 输入哈希。

## C46982

已确认注册 `0x14114B942` 将消息 ID `46982` 写入 `0x14174C138`；getter 为 `0x140382C58`。发送入口 `0x14038CFB0`，序列化 thunk `0x140387B54`，实际 writer `0x140387B60`。

载荷不含两字节消息 ID，长度为 `26 + N`；含 ID 长度为 `28 + N`。全部数值为小端。

| 载荷偏移 | 类型 | 内容 |
| --- | --- | --- |
| 0 | float32 | 源 X，客户端对象 +8 |
| 4 | float32 | 源 Y，客户端对象 +12 |
| 8 | float32 | 目标 X，客户端对象 +16 |
| 12 | float32 | 目标 Y，客户端对象 +20 |
| 16 | u16 | 后续控制字节数量 N |
| 18 | N 字节 | 路径控制数据 |
| 18+N | u16 | 朝向，客户端对象 +24 |
| 20+N | u16 | Field26，客户端对象 +26 |
| 22+N | u32 | Field28，客户端对象 +28 |

路径字节由 `0x1404E93D0` 根据地图路径组件生成，不能视为属性标志。当前 codec 保留原样，不解释其编码。朝向由弧度归一化后乘 1000 并转为 u16。鼠标普通移动写 Field26=7；其他动作值和 Field28 的业务含义仍待确认。Field28 的发送来源是 player+2568；发送函数最后一个参数没有写入线格式。

独立实现位于 `src/server/Impact.Server/Protocol/MovementRequests.cs`。它拒绝坐标 NaN/Infinity、字段截断与多余尾部；路径长度、地图范围、频率和操作许可仍应由场景业务层验证。

## S65238

已确认注册 `0x141151315`，constructor stub `0x1410A0880`，factory `0x1410E3240`。reader `0x1408DA3E0` 按顺序读取三个 32 位字段；bridge `0x140423E80` 的汇编将后两项作为 float32 传给 `0x1404E2BE0`。

| 载荷偏移 | 类型 | 内容 |
| --- | --- | --- |
| 0 | u32 | actor ID |
| 4 | float32 | 确认 X |
| 8 | float32 | 确认 Y |

载荷 12 字节，含 ID 共 14 字节。handler `0x14116C180` 经 secondary bridge+48 找到 actor，更新 actor+96 的 XY。对自身 actor，它还减少 movement pending 计数 `0x141F5E890` / `0x141F5E8C0`。

本轮官服捕获中，可直接对应的 13 组确认坐标均与 C46982 的源 XY 相同，其中部分请求源与目标相同。有一组连续请求后才收到确认，不能仅按相邻顺序严格配对。证据支持本地使用源 XY 确认；没有证据支持直接回显目标 XY。

22:26–22:48 新参考的 Zone stream2477 中有 189 条 C46982 与 189 条 S65238。
按双向消息顺序配对，189 个回复均为自身 actor，确认 XY 的 float32 位模式全部等于请求源 XY；
其中 161 个请求的源与目标不同。这进一步支持现有源坐标确认实现，本轮无需改成目标坐标。
安全统计为 `work/captures/20261007/official-initialization-222611-609/decryption/alignment-movement-ack-safe.json`；
原始消息仍留在忽略目录，配对验证不等于服务端运动模拟或碰撞已实现。

`MovementPackets.PositionAcknowledgement(actorId, request)` 固定写入该请求的源坐标。actor ID 来自已认证场景角色。本页初版服务只 ACK；后续另将源坐标报告保存到业务库，这不等于服务端已经完成目标位置校验或移动模拟。`tests/Impact.Server.Tests/MovementProtocolTests.cs` 独立检查布局、变长边界、源坐标确认及非法浮点数。

## S8825 与移动属性

已确认注册 `0x1411519BE`，constructor stub `0x14109D4F0`，factory `0x1410CF2B0`。primary vtable `0x141570910`，handler `0x14116D350`；secondary vtable `0x141570960`，reader thunk `0x141129F94` / reader `0x141129FA0`。它没有 actor ID，bridge 直接找到自身玩家：`0x140406150` → `0x1403CEED0` → `0x1404D08C0`。

载荷共 54 字节，含 ID 共 56 字节。下表按线顺序列出对象字段与实际赋值位置；没有确认的属性名称保留偏移。

| 线顺序 | 类型 | packet 对象偏移 | PlayerData 偏移 |
| --- | --- | --- | --- |
| 1 | u32 | +32 | +24 |
| 2 | u32 | +80 | +28 |
| 3 | u32 | +44 | +32 |
| 4 | u32 | +36 | +36 |
| 5 | u32 | +40 | +40 |
| 6 | float32 | +48 | +44 |
| 7 | float32 | +52 | +48 |
| 8 | float32 | +56 | +52 |
| 9 | u16 | +60 | +56，乘 0.1 后存 float |
| 10 | float32 | +64 | +16，乘 0.01 后存 float |
| 11 | float32 | +68 | +20 |
| 12 | u32 | +72 | +68 |
| 13 | u32 | +76 | +72 |
| 14 | u32 | +84 | +80 |

`0x1404D08C0` 明确将第 10 项除以 100，写入实际移动路径读取的 PlayerData+16。官服同职业初始化第 10 项约 860，结果为 8.6。其他百分比标签应结合人物面板 getter 核对，不能仅凭数值 100 或 130 命名。

官服解密 stream4 的顺序为 S4038 #18 → S8383 #40 → S25526 #43 → C15433 #141 → S8825 #199 → S55735 #291 → 首条 C46982 #397。本地可在自身玩家已创建、十二项初始化完成并收到地图加载完成请求后，先发送 S8825 再发送 MigrationDone。不能在自身玩家不存在时提前发送这条无 actor ID 的属性包。

## 客户端发送门控与诊断边界

已确认鼠标普通移动 `0x14052BBA0` 和键盘动作 `0x14052B230` 在发送前检查 `PlayerData+16 × descriptor+8 != 0`。descriptor getter `0x140539AF0` 返回静态动作表；鼠标动作 7 的 speed 字段 `0x14172D160` 由 `0x1401DB0E0` 初始化为 1.0。模型速度 setter `0x140458730` 接收同一乘积。

`0x1403C0C80` 还检查组件允许动作、全局时间、player+1672 bit7、组件+305 bit3、player+1678 和 player+1680。`0x1403CC430` 检查 player+1672 bit2；已见设置路径是 `0x140432850` 的 casting case106，清除路径是 castingbarwnd 的 `0x140642530` / `0x140642CD0`，未证明它需要额外场景解锁包。

`0x1404726F0` 检查 ActorFlags 的 `0x2000` 位。`0x1404E8C60` 还排除 ActorFlags bit0、`0x800` 与组件状态组合、`0x8000` 及其他组件禁用位。本地 ActorFlags `0x01010000` 不含这些已确认的禁止位。地图路径/碰撞验证也能阻止发送，见 `0x14052D310`、`0x14052BBA0`。

此前本地已发送 S4038 的初始速度位模式 `0x4109999A`（8.6），但实机没有 C46982。因此，面板移动百分比为零与缺少 S8825 是有待验证的联系，不能只凭非零基础速度或补上百分比就认定无法移动的原因已闭合。S65238 只能在客户端已经发出请求后确认坐标，不能解除发包前的门控。

## 原始证据

原始输出均在忽略目录 `work/exports/18.0.1.58_21b311448cd9/`：

- `movement-minimal-function-0x140387B60.json` 与对应 writer 汇编：C46982 宽度与浮点字段。
- `movement-minimal-function-0x1408DA3E0.json`、`movement-minimal-function-0x140423E80.json`：S65238 reader 与坐标/计数处理。
- `movement-minimal-official-safe-validation.json`：只保留官方移动字段的边界与对应统计。
- `movement-minimal-function-0x141129FA0.json`、`movement-minimal-function-0x1404D08C0.json`：S8825 完整布局与赋值。
- `movement-minimal-derived-speed-registration.json`、`movement-minimal-official-derived-stats-safe.json`：注册和安全属性标量校验。
- `movement-minimal-init-order-safe.json`：官方初始化时序，仅消息 ID、序号与长度。
- `movement-minimal-function-0x1403C0C80.json`、`movement-minimal-function-0x1404E8C60.json`、`movement-minimal-function-0x14052BBA0.json` 等：客户端发包前条件。

账号、ticket、密钥及官服原始私有载荷没有进入协议文档或测试。
