# 官服操作采集的首批对齐项

状态：已确认自动装备地址解析与商城待领列表的线格式；本地自动装备和商城空待领集合已接入对应连接，23:43 统一检查通过（17组C#），真实界面待验证。任务、战斗及未知容器操作仍待分析。

## 样本与验证边界

- 客户端：Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`。
- 客户端 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 官服采集：`work/captures/20261007/official-initialization-222611-609/`，PCAP SHA-256：`7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`。
- 解密流：World `2467`、Zone `2477`。下文长度包含两字节消息编号，不包含外层两字节帧长度。
- 静态验证：每轮先执行 `uv run --frozen task ida:check`，再通过端口 `13336` 的 IDA MCP 读取当前样本；未直接读取 IDA 数据库。
- 操作标记包含混合操作及时间误差，不能仅按时间把未知消息命名为商城、任务或战斗协议。报告只保留明确的消息元数据和已经证明的地址字段，不保存身份字符串、实例 ID、密钥或完整明文载荷。

## 自动装备：请求的目标格需要服务端解析

已确认：本轮 Zone 有三次 C54095，均收到 S45251 的成功确认。两次请求目标为 `kind=1/group=0/slot=65535`，官服确认分别改为实际装备格 `5`、`7`。另一次是 `kind=0 → kind=5` 的移动；`kind=5` 的业务用途和容器完整初始化未在本轮证实，当前不开放。

| 官服消息序号 | 请求目标 | 成功确认目标 |
| --- | --- | --- |
| C3715 → S3730 | kind 1 / group 0 / slot 65535 | kind 1 / group 0 / slot 5 |
| C6000 → S6021 | kind 1 / group 0 / slot 65535 | kind 1 / group 0 / slot 7 |

这里的序号是 `packet_index`，只在该 Zone 流内有效。上述格号描述官服地址变换，不作为本地物品定义的额外映射。

静态链：C54095 注册调用 `0x14114BB22`，编号存于 `0x14174C154`；发送器 `0x14039EA50`，写入器 `0x140385770`，字段为六个 u16：源 kind/slot/group、目标 kind/slot/group。装备请求业务函数 `0x1404B0FE0` 把目标位置参数交给该发送器；`0x140C513C0` 中可见以 `0xFFFF` 调用的自动位置路径。该调用的特定装备分支不能据此扩展为所有物品类型的格号映射。

S45251 注册调用 `0x1411515E0`，编号位于 `0x14174CAB0`；读取器 `0x14042EFE0` 读取同顺序六个 u16 和一个成功 byte。分派 `0x1411682D0 → 0x1404335D0 → 0x1404AD9C0` 使用回复内的实际地址进行客户端移动/交换并清理等待状态。因此成功 ACK 必须使用解析后的目标格，不能回传 `65535`。

本地原实现先按容量校验目标格，自动位置会被拒绝。现新增 `InventoryStore.MoveResolved`，仅允许普通背包到 `Equipment/group0`、整件移动、目标 `65535`，且物品必须已有明确的 `ItemDefinition.EquipmentSlot`。同一 SQLite 事务完成所有权检查、源位置读取、目标解析、容量/职业/等级检查及占槽交换；返回 `InventoryMoveResult(Snapshot, Source, Target)` 给连接层生成 ACK。原 `Move` 仍返回快照，显式格号调用保持原行为。

未知装备格、其他目标种类/组、自动位置拆分及条件不符的请求继续拒绝。失败不提交数据库，Zone 连接层已回复原请求地址和 `success=0` 清理客户端等待；成功先发实际地址 ACK，再发本地权威物品更新。`InventoryAutoEquipTests` 覆盖解析、占槽交换、实例状态守恒、权限与条件拒绝、拒绝后的原子性及重开持久化；TCP 回归还加入实际格 2 自动装备和未知装备格拒绝的 ACK/刷新断言。本轮检查未完成前不称测试通过。真实双击装备、视觉变化与重登结果仍需本地验证。

本轮三次官服移动未出现 S17962/S9636。现有本地增量 S17962 已有独立消费者证据，但不能称这些额外刷新是这三次官服移动的必需回复。

## 商城待领取列表：可以返回本地空集合

已确认的 wire 和消费者：

| 消息 | 本轮次数与长度 | 布局与地址 |
| --- | --- | --- |
| World C7200 | 5 次，总长 8 | body 为 u16 + 两条 u16 长度字符串；注册 `0x141196A97` / word `0x141F5F210`，factory `0x141182120`，字段写入器 `0x140452100` |
| World S33356 | 5 次，总长 4 | body 为 u16 集合数量，本轮全部为 0；注册 `0x141197C60` / word `0x141F5F278`，factory `0x141186C70`，读取器 `0x141193760` |

S33356 非空项读取顺序为 `u32/u32/u16/string/u32/u16`。handler `0x14119EB00` 明确转交 `CNE_CW_ClientItemMallReceivableList`；集合为空时无需任何账号相关物品条目。五次 C7200 都在下一次同编号请求前收到空 S33356，中间有 3～4 条其他消息。请求与该回复的对应关系得到重复时序支持，尚未在本轮逐层闭合前端发送入口。

已接入的窄范围是鉴权后的 World 连接严格读取 C7200 并生成 `S33356/u16 0`，作为本地尚无商城待领物品的结果；独立字段测试和场景创建后的 TCP 请求断言见 [商城待领取列表](../../snapshots/20261016/protocols/item-mall.md)，本轮检查与 UI 仍待验证。首个 u16 的业务名仍不明确，不能称分页、错误码或金额；不回显两条请求字符串，不复制官服领取条目，也不实现支付或发货。正常商品目录、商城余额及购买使用其他消息，不能将空待领列表回复称为完整商城。

## 初始化与下一步

新 Zone 流仍出现 S4480（287 字节）、S57168（18）、S54013（23）、S7429（10）、S8383（596），每项一次。这里只确认消息出现和长度，长度相同不等于物品内容与旧一轮相同。已确认的独立空组及跳跃能力登记由现有 [背包协议](../../snapshots/20261016/protocols/inventory.md)与 [初始跳跃技能](../../snapshots/20261016/protocols/jump-learned-abilities.md)描述；本轮没有证明遗漏另一种普通背包移动 ACK。

任务与战斗部分需继续闭合请求消费者、场景实体和业务状态，当前不能复放官服 actor 或账号状态作为本地完成/击杀结果。先接入自动装备和空待领集合，随后按独立实际请求追查可由本地状态计算的回复。

## 本地原始证据

23:43 的 `uv run --frozen task check` 全部通过，记录为 `work/tmp/official-alignment-check.log`。
TCP 回归验证自动装备成功回复真实格号、失败保留 sentinel 并恢复源槽，以及已鉴权 World 的空领取列表。
后续文档检查通过，记录为 `work/tmp/official-alignment-docs-check.log`；真实界面结果另记，不由合成测试代替。

统一目录：`work/exports/18.0.1.58_21b311448cd9/`。

- `alignment-gameplay-sample.json`：当前 IDA 输入及样本确认。
- `alignment-gameplay-small-registry.json`、`alignment-gameplay-world-register-small.json`：Zone/World 注册与实际相关 word 地址。
- `alignment-gameplay-move-worldfactories.json`、`alignment-gameplay-world-senders-move-sentinel.json`、`alignment-gameplay-shop-request-writers.json`：移动参数传递、自动位置调用和工厂。
- `alignment-gameplay-short-world-codecs.json`、`alignment-gameplay-receivable-list-wire.json`、`alignment-gameplay-mall-receivable-request-fields.json`：商城待领取列表读取、事件名称及请求字段写入。
- `alignment-gameplay-safe-deltas.json`：显式白名单元数据、六 u16 库存地址差异及空集合验证布尔值；不含完整载荷或身份值。
