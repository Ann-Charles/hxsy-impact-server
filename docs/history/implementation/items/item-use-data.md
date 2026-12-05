# 资料驱动的物品使用：固定量持续 HP 恢复

## 样本与验证范围

本轮只研究 `game.bin` 18.0.1.58，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
模块首选基址为 `0x140000000`，下文地址是该样本的 VA，RVA 为 VA 减去基址。
2026-10-08 已先执行 `uv run --frozen task ida:check`，通过端口13336的 MCP 获取结果，并核对输入文件名和完整哈希。
没有使用旧版样本或直接读取 IDA 数据库。

静态资料读取当前 `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5，
以只读连接和 `PRAGMA query_only=ON` 查询。查询使用 `client_id`，不使用自增 `id` 作为游戏编号。
本轮没有改写规范资料库、运行角色资料或正在运行的进程。

## 已确认的物品字段

`C_Item.ini` 与 `C_ItemMall.ini` 共用69列结构，当前加载器 `0x1411D81E0`
通过 `0x1411E7D00/0x1411E6360` 读取。以下原列序号从1开始：

| 原列 | 客户端定义位置 | 已确认用途和本地处理 |
| --- | --- | --- |
| 9 | 类型字段 | 本阶段仅接入原值57中通过效果验证的药水族；不称已还原所有类型枚举 |
| 11 | QWORD `+392` | `0x1404BFD30` 检查 bit0 进入使用分支；其余位不能等同一个通用布尔值 |
| 12 | DWORD `+400` | 使用目标路径原值；本阶段只允许1/2的自身或无目标路径 |
| 14 | byte `+406` | 所需等级，空值为0 |
| 19 | DWORD `+420` | 施法时间；非零会进入动作施法链，本阶段拒绝 |
| 20 | DWORD `+424` | 物品冷却时间单位 |
| 21 | DWORD `+428` | 物品冷却数值 |
| 22 | WORD `+432` | 共享冷却组 |
| 23 | vector `+440` | 分号分隔的效果编号，客户端忽略零编号；必须验证整个有效列表 |
| 69 | 职业掩码字段 | 使用现有物品资料的职业限制，不把内部行号当作职业或物品编号 |

冷却检查：`0x1404BFEE9` 调用 `0x14054C960(1, definition+432)`，
后者进入 `0x140C434F0` 按类型/组查冷却状态。
冷却登记：`0x14054C3A0 → 0x140C42DD0`，kind1使用物品定义，读取上述 `+424/+428/+432`。
时间单位1及客户端默认分支为每单位0.1秒，单位2为秒，3为分钟，4为小时，5为天。
本地只接入0–5的已知换算和非零、非65535组，结果需落在 `int` 毫秒范围内。
原列24/25未用于这次冷却解释，不能因为药水第25列为10就把冷却认作10秒。

示例10534的20/21/22列为 `1/60/1`，因此共享组为1，冷却为6000毫秒。

## 已确认的效果结构与支持边界

当前效果读器 `0x14121AFC0` 的完整 MCP 导出确认：原列10–37是四组七字段宏，
每组一个种类编号和六个 float 参数，保存到定义 `+160` 的宏指针列表；
原列38读入 DWORD `+184`。当前实现只接入首宏为3002、前两个参数为相同正整数、
其余参数和后续三组均为零的固定量持续 HP 家族。

35001的宏3002参数为 `50/50`，第38列为10。对应中文效果资料明确说明10秒内每秒恢复50点HP。
所以本地安排10次、间隔1000毫秒的恢复，第一次发生在使用后一秒，不能在使用时立即加500HP。
35001–35007的每次恢复量分别为50、168、362、564、776、1002、1346，持续时间均为10。
这些说明支持本阶段的固定量解释；尚未证明3002所有参数组合的通用算法。

以下情况会拒绝生成可执行定义：另一效果宏、额外非零宏参数、变动或非整数恢复量、
缺失/重复/歧义效果、无限或超过3600次的持续时间、非零施法时间、未知目标类型及无法验证的冷却组/单位。
不能静默忽略同一物品列表中的未知效果，也不能仅凭名称包含“药水”就支持它。

间隔1000毫秒及最多3600次为本阶段的明确服务器策略；药水族的一秒间隔另有中文资料依据。
效果叠加/刷新、角色血量上限、事务消费及离线到期处理由业务层统一执行，
不能由静态 Catalog 改写保存中的 HP 或替代物品所有权检查。

## 派生支持标记与覆盖

`ClientItemUseCatalog` 按需读取 `C_ItemMall`，没有该编号再查询 `C_Item`，
保持现有物品 Catalog 的共享表覆盖顺序。物品和效果分别缓存，不在启动时加载全部68061条效果，
也不为每次查询重复计算完整资料库文件哈希。

`GetByClientId(id)` 返回经过验证的 `ItemUseDefinition` 或null；
`Lookup(id)` 返回 `ItemUseLookupResult`，其 `Supported/UnsupportedReason` 是可查询的派生支持标记。
该标记来自原始字段和效果族验证，不手工修改源表，也没有按物品ID分支的使用逻辑。
新增同结构同效果族的资料会走相同处理器；未知定义继续保留在规范库中。

主要原因码包括：`missing-item`、`ambiguous-item`、`malformed-item-field`、`unconfirmed-item-type`、
`missing-use-flag`、`unsupported-cast-time`、`unconfirmed-target-kind`、`unconfirmed-cooldown-unit`、
`unsupported-cooldown-group`、`missing-effect`、`duplicate-effect`、`missing-effect-definition`、
`ambiguous-effect-definition`、`unsupported-effect-macro`、`unsupported-additional-effect-parameter`、
`unsupported-recovery-amount`、`unsupported-effect-duration`、`malformed-effect-field`。
它们表示当前处理器的支持状态，不是完整客户端的全功能物品分类。

对当前资料作只读等价规则扫描，类型原值57共9300个有效编号，其中23种符合上述支持规则。
23种全部目标原值2、施法时间0、共享组1/6000毫秒，引用12个不同的固定3002效果。
包含10534–10540普通HP药、15175–15181限定变体、14319–14322高阶药，以及其他通过字段验证的同族模板。
这些编号只是覆盖示例，不进入源码白名单。

| 当前类型57资料的首个结果 | 数量 |
| --- | ---: |
| 支持 | 23 |
| 缺少使用bit0 | 4814 |
| 未支持效果宏 | 1018 |
| 未支持共享冷却组 | 2098 |
| 未确认目标类型 | 327 |
| 非零施法时间 | 849 |
| 无有效效果引用 | 16 |
| 找不到效果定义 | 155 |

这份数量来自辅助只读扫描；合成 C# 测试验证同一处理器的行为，完整集成检查与实机表现仍分别记录。
原始资料里的其他 flags、可交易/绑定/场景条件和其他效果家族尚未全面实现，
不把 `ItemDefinition.Usable` 对所有 bit0 物品统一设为true。

## 证据与验证

原始结果保存在忽略目录 `work/exports/18.0.1.58_21b311448cd9/`：

- `item-use-data-cooldown-input-check.json`：本轮 MCP 输入身份。
- `inventory-data-item-parser.json` / `inventory-data-item-parser-tail.json`：69列物品读器。
- `item-use-data-0x1404BFD30.json`：使用分支、目标条件及冷却检查。
- `item-use-data-0x14054C960.json` / `item-use-data-cooldown-reader-writer.json`：共享组和时间换算。
- `item-use-data-enchant-loader.json` / `item-use-data-enchant-parser-full.json`：效果加载器和完整宏结构读器。
- `item-use-data-catalog-support-safe.json`：只含静态模板ID/字段/支持原因的覆盖摘要；不含账号或抓包载荷。

`ClientItemUseCatalogTests` 使用独立合成库，验证客户端ID与自增ID分离、
Mall覆盖优先、跨区域格式、完整效果列表、混合/未知效果拒绝、施法/目标限制、
共享冷却单位、重复/歧义资料、缓存和规范库未被写入。
完整构建无警告/错误，`uv run --frozen task check` 全部通过（31组C#回归及辅助工具/pre-commit），
记录为 `work/tmp/item-use-check.log`。本阶段实机使用药水尚未验证。
后续已接入普通buff附加/刷新/移除与重登剩余时间同步，以及实际恢复的绿色数字，
见[buff协议](../../snapshots/20261016/protocols/buffs.md)与[回血表现](../combat/healing-presentation.md)。
这覆盖当前固定 HP 回复家族，不能据此称所有效果、可驱散状态及官服完整叠加规则已实现。
