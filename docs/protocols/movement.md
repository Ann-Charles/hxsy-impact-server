# 场景移动协议

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/scene.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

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

路径字节由 `0x1404E93D0` 根据地图路径组件生成，不能视为属性标志。当前 codec 保留原样，不解释其编码。朝向由弧度归一化后乘 1000 并转为 u16。鼠标普通移动写 Field26=7；其他动作值仍待确认。Field28 的发送来源是 player+2568，2026-10-18核实它回显S64633写入的自身位置重置标识；发送函数最后一个参数没有写入线格式。标识不是任务编号或追踪点击类型。

独立实现位于 `src/server/Shared/Impact.Client.Protocol/Codecs/MovementRequests.cs`。它拒绝坐标 NaN/Infinity、字段截断与多余尾部；路径长度、地图范围、频率和操作许可仍应由场景业务层验证。

## S65238

已确认注册 `0x141151315`，constructor stub `0x1410A0880`，factory `0x1410E3240`。reader `0x1408DA3E0` 按顺序读取三个 32 位字段；bridge `0x140423E80` 的汇编将后两项作为 float32 传给 `0x1404E2BE0`。

| 载荷偏移 | 类型 | 内容 |
| --- | --- | --- |
| 0 | u32 | actor ID |
| 4 | float32 | 确认 X |
| 8 | float32 | 确认 Y |

载荷 12 字节，含 ID 共 14 字节。handler `0x14116C180` 经 secondary bridge+48 找到 actor，更新 actor+96 的 XY。对自身 actor，它还减少 movement pending 计数 `0x141F5E890` / `0x141F5E8C0`。

该次官服取证捕获中，可直接对应的 13 组确认坐标均与 C46982 的源 XY 相同，其中部分请求源与目标相同。有一组连续请求后才收到确认，不能仅按相邻顺序严格配对。证据支持本地使用源 XY 确认；没有证据支持直接回显目标 XY。

22:26–22:48 新参考的 Zone stream2477 中有 189 条 C46982 与 189 条 S65238。
按双向消息顺序配对，189 个回复均为自身 actor，确认 XY 的 float32 位模式全部等于请求源 XY；
其中 161 个请求的源与目标不同。这进一步支持现有源坐标确认实现，本轮无需改成目标坐标。
安全统计为 `work/captures/20261007/official-initialization-222611-609/decryption/alignment-movement-ack-safe.json`；
原始消息仍留在忽略目录，配对验证不等于服务端运动模拟或碰撞已实现。

`MovementPackets.PositionAcknowledgement(actorId, request)`固定确认请求源坐标，actor ID取Map准确lease。Map场景业务核地图、角色状态、速度/路径等已支持资格并更新实时位置；位置随正常退休/切图/最终保存捕获，不逐包同步写业务库。codec与源坐标配对证据不能代替完整碰撞、寻路和运动模拟验收。

## S64633：自身位置控制器重置

同样本Zone ordinal420，注册call `0x141151428` / store `0x141151432`，factory `0x1410E94D0`，secondary vtable `0x14156F510`的reader thunk `0x1408DA3C8`进入与S65238共用的三DWORD reader `0x1408DA3E0`。handler `0x14116C1A0`经bridge+64进入 `0x140425430`。共用reader不表示共用业务含义；本包没有actor ID。

| 载荷偏移 | 类型 | 内容 |
| --- | --- | --- |
| 0 | float32 | 自身落点X |
| 4 | float32 | 自身落点Y |
| 8 | u32 | 写入player+2568的位置重置标识，后续C46982 Field28回显 |

含消息ID共14字节。消费者清除pending移动缓冲/计数，重置自身player+2768控制器，将XY作为控制器位置，写player+2568，再应用并清理模型移动命令。S65238仅更新actor缓存坐标和确认计数，不能代替这条控制器重置。

服务端同图剧情传送及原生NPC传送在共同提交中安装落点与Map演员的下一标识，再发布S64633与Stop。每次标识递增是本地防旧包策略，不能称为已确认官服分配算法；标识属于本次Map演员，不写PG。收到旧Field28时不覆盖落点，向自身重发当前重置/停止；正确标识继续普通移动。新场景或重登若客户端仍携旧标识，同样通过这条重同步恢复，不能永久拒绝。证据为`work/exports/quest-tracker-transport-20261018/job47.json`、`job48.json`及对应`click3-position-reset-*.json`；恢复后的接取实机仍待验。

2026-10-18实机反馈接取后不能移动，发现S44113自身停止/强制动作也会将第一尾DWORD写入player+2568，前版零尾Stop覆盖了S64633的新标识。现已按公共编码与准确自身快照同步所有已支持出口，不能仅修S64633或仅关闭旧包校验。详见[停止协议](scene-motion-cancel.18.0.1.58.md)及[本次故障记录](../history/implementation/quests/quest-transport-motion-epoch-clobber-20261018.md)；上一版离线验证遗漏了原生Stop对回显的覆盖，不算完整移动链通过。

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


## 五服务移动处理

Gateway解码有序帧并路由至Map准确scene/actor lease，Map核实例、生命/控制和已支持移动资格后维护位置；S65238继续确认已核SourceXY，不回显尚未到达TargetXY。位置是Map实时状态，正常退出/切图/停服经公共生命周期捕获并交Game/Archive最终保存，不另建移动专用写库/Flush旁路。

该报告不证明完整服务端路径/速度模拟。原始控制字节、未知Field26及特殊动作按当前能力保留边界；Field28仅按上述位置重置回显处理。坐标报告不因被ACK自动成为可信寻路结果。来源证据仍限定原样本。

2026-10-18实机抓到的C46982目标是路径中间点，用户随后确认需求为接取后脚本自动传送。[上一版导航坐标匹配](../history/implementation/quests/quest-scripted-navigation-20261018.md)已撤出生产，追踪仍按普通寻路，不从移动坐标猜任务来源。当前修复接入上述S64633公共位置重置，见[接取传送修复](../history/implementation/quests/quest-accept-position-reset-20261018.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/movement.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
