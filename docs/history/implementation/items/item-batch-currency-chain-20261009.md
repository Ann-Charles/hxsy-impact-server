# C5016 带数量使用：即时个人货币子链

日期：2026-10-09。状态：当前字段和客户端余额消费者已确认，V15 货币效果作为业务参考；C# 即时个人货币子链已实现、独立原子检查通过，待实机。C5016 全家族尚未完成。

## 样本与资料

- Impact 模块：`F:\AI\hxsy\work\database\gamebin\game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址 `0x140000000`，固定 MCP `http://127.0.0.1:13336/mcp`。
- V15 模块：`F:\AI\hxsy\work\database\v15-zoneserver_363784bd6787\ZoneServer`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，基址 `0x400000`，固定 MCP `http://127.0.0.1:13338/mcp`。
- 开始前及继续下一家族前，两端 `uv run --frozen task ida:check` 均通过；模块与输入哈希通过 MCP `py_eval` 核对。
- 当前定义只读自 `work/runtime/sqlite/impact_client_18_0_1_58.db`，包索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。按原始 client_id 查询，`C_ItemMall` 优先于 `C_Item`，复用 `ClientResourceCatalog`、`ClientItemUseCatalog`、`InventoryStore`。
- 原始 MCP 导出在 `work/exports/18.0.1.58_21b311448cd9/item-batch-chain-20261009/`。该目录既有成功结果也有失败诊断；下列证据均指定具体成功文件，不把失败或被截断的结果当作全文。

## 当前请求并非普通回血药的数量入口

| 当前地址（RVA） | 已确认消费者与结论 | 原始导出 |
| --- | --- | --- |
| `0x1404C0C40` (`0x4C0C40`) | 槽中的实际数量为 signed16；数量至少 1、不能超过该实例数量；必须 cast time 为 0。type62/type104 有独立路径；type57 还要求 use bit0、stack>1、cooldown value0、parameter1=0，并在效果列表中找到 1905/1906/2916/8006/8028/8036 之一。target mode1/2 将 Field16 清为 0 | `quantity-selector.json` |
| `0x1404B8620` (`0x4B8620`) → `0x1403A61A0` (`0x3A61A0`) | 数量分支向 C5016 发送真实源槽、模板与数量；普通单次路径不同 | `quantity-sender-route.json`, `quantity-network-sender.json` |
| `0x140387DC0` / `0x140396030` (`0x387DC0` / `0x396030`) | 已登记 C5016 构造／writer，kind/group/slot 为 3 个 u16，随后 Field16/template/quantity 为 3 个 u32，再跟字符串 | 项目已有当前 RMI 布局登记 |
| `0x1411E60E0` / `0x1411E7C10` (`0x11E60E0` / `0x11E7C10`) | C_Item 源列 34..37 进入 parameter0..3；parameter1 的读取有向量／随机控制，不能只凭原文空值以外的猜测放行 | `impact-item-parameters-parser.json`, `impact-selector-extra-guard.json` |

本轮 handler 限定无施法、无冷却、self/no-target、所有控制参数为空／零、所有效果都为即时宏8006的个人余额奖励。未知控制或混合效果整条不消费。现有普通 HP-over-time 宏3002、6000ms 冷却药继续走普通单次使用；没有将持续治疗数量乘成即时回血。

## 当前余额通知闭合

| 当前地址（RVA） | 已确认内容 | 原始导出 |
| --- | --- | --- |
| `0x1411376A0` → `0x141173B00` → `0x14042BA30` (`0x11376A0` / `0x1173B00` / `0x42BA30`) | S30580 精确读取 `u16 key + u64 absolute balance`；按收到的 key 写 PlayerData+1992 的余额 map，再刷新库存／CoinWnd 与对应 UI | `impact-currency-update.json` 及项目现有 S30580 codec 证据 |
| `0x1409FD0F0` → `0x1404CDD60` (`0x9FD0F0` / `0x4CDD60`) | CoinWnd 读取同一个 map；family key5 使用另一来源，不能纳入普通余额修改 | `impact-coin-values-render.json`, `impact-currency-getter.json` |
| `0x140534220` (`0x534220`) | key7 标签447为守护徽章，key14标签5972为决斗硬币；币种身份来自当前客户端 switch／当前文本 | `impact-coin-name-switch.json` |
| `0x140533FF0` (`0x533FF0`) | key2/4/7/14 读取当前 C_Parameter ID1044/1061/727/473，值为200000/100000/9999/99999 | `impact-coin-maximum-switch.json` |
| `0x1409FF500` (`0x9FF500`) | 从上述最大值减去当前余额，限制兑换数量；证明这些参数的上限用途 | `impact-coin-tooltip-cap.json` |

当前 C_Item 69列、C_Enchant 63列原文按原始键读取；C_Enchant 的四组 `kind+6个float参数` 与宏8006参数币种／数量使用当前读取器及当前文本／余额 UI 对照。C# 对宏8006身份和固定正整数奖额的业务解释为已适配候选，不拿 V15 注册字符串证明当前数值8006。

当前库实际核验的合法代表模板：

| client_id | 当前固定奖额 | 每个余额上限 | 堆叠上限 |
| --- | --- | --- | --- |
| 16049 | key7 +10 | 9999 | 5 |
| 31299 | key14 +100 | 99999 | 10 |
| 31300 | key14 +250 | 99999 | 10 |
| 31301 | key14 +650 | 99999 | 10 |
| 39865 | key7 +1000 | 9999 | 5 |

这 5 个为短检查用代表，并非完整模板分母。13652、15373 在当前资料存在施法时间，不能据同宏直接认为通过即时 C5016。解析器仍按资料条件通用处理，没有逐 ID 实现。

## V15 已确认业务参考

| V15 地址（RVA） | 已读业务 | 原始导出 |
| --- | --- | --- |
| `CEC_GainCoin::Init@0xB03000` (`0x703000`) | 解析正币种与正数量，数量限定 1..1e9；这些旧编号范围只用于理解样本 | `v15-gain-coin-init.json` |
| `CEC_GainCoin::CanExecute@0xB02F10` (`0x702F10`) | 角色资格检查；单次奖额和余额加奖不能超过 CCoins 最大值 | `v15-gain-coin-qualification.json` |
| `CEC_GainCoin::Execute@0xB02E30` (`0x702E30`) | 资格通过后向 `CCharacter::GainCoins` 传实际币种和固定奖额 | `v15-gain-coin-asm.json` |
| `CCharacter::GainCoins@0xA000F0` (`0x6000F0`) | 普通个人余额 map 更新、上限、客户端绝对余额通知与 durable UpdateCoins；family/DKP/账户等有不同分支 | `v15-gain-coins-business-asm.json` |
| `CCoins::GetMaxValue@0x98D7D0` (`0x58D7D0`) | 旧版不同币种从旧参数读取最大值，当前 C# 改为上述 Impact 参数映射 | `v15-coins-max.json` |

`v15-effect8006-registration-proof.json` 文件名过强：它实际只证明 V15 `GainCoin <number> <number>` 的字符串注册，地址 `0x4649D6`/`0x4649E5`，**不证明 V15 数值8006映射**。结论仅引用 GainCoin 的已读控制流；当前 macro ID、线格式、参数键和上限分别来自当前证据。

V15 样本只查到普通 `ItemUse → UseItemParam → DoUseItem → UseItemControl` 链；尚未读到当前形式的批量请求，未据此将 C5016 分类为当前新增。C# 全批量全有或全无是本地一致性策略：移植 V15 固定奖额／上限检查到当前 quantity 入口，先校验全部币种及全数量容量再提交。

## C# 请求到消费者

```text
C5016 已登记布局解析
  → Field16=0、空Parameter（已确认 self 分支）
  → 持有者／真实Bag槽／实例模板／请求数量校验
  → 当前规范资料 resolver：type57、零cast、零cooldown、全列表固定8006
  → 当前等级／职业／存活资格；满血仍可用货币物品
  → 按币种聚合单物品奖额 × 请求数量；全列表检查上限
  → 单个 SQLite immediate 事务：扣完整数量／删空实例 + 更新余额JSON
  → 提交后 InventoryPackets.Updates 发布原生库存状态
  → 每个实际改变余额发送 S30580 绝对余额
  → 当前 InventoryWndV2／CoinWnd 消费并刷新
```

- `ItemUseStore.UseBatch` 与 `ItemBatchUseDefinition` 提供 receipt 的 Before/After/Profile/CurrencyBalances；Session 集成由主代理完成。
- 更新 JSON 仅修改 `ExtendedProperties`，保留未知未来字段。额度、非法数量、资格不足、混合未知效果均在扣物前校验；提交失败整笔回滚。
- 本子链无 HP、buff、施法和冷却变化，故不生产这些通知；没有虚构 UseItem 成功 ACK。合法成功有真实库存与余额结果。
- 仅复用通用资料源；没有另建物品或奖励 CSV/JSON 常量副本。支持 key2/4/7/14 的当前简单个人 ledger；其他 ledger 需要账户／家族／成长完整业务。

## 必要短检查与剩余家族

`dotnet run --project work/tmp/item-batch-currency-smoke/ItemBatchCurrencySmoke.csproj --no-restore` 通过。该检查只读规范库、向 `work/runtime/sqlite/item-batch-smoke-9323b22c9e1247de82a3f62ca1353958.db` 写独立假账号，没有写运行账号库、没有启停服务。

检查覆盖满血成功、多币种原子提交、超量／第二币种到限额时无修改、进度写入失败使库存回滚、最终删槽、并发完整数量只成功一次、未知 JSON 字段保留，以及 S30580 当前 u16+u64 原生字节。业务程序集编译通过，未把该检查当成实机验收。

继续追踪的当前 quantity 家族包括经验1905、熟练度1906、账户神域点数2916、8028/8036、type62/type104。当前官方 S46230 的780箱ID/8463内容已完成规范库扩展候选及隔离验证，V15 OpenFortuneBag 的普通/98分组抽选通过MCP汇编恢复为候选；见 [箱包来源报告](item-batch-fortune-source-20261009.md)。98为概率组，可不出物。尚待绑定/属性、容量、冷却、原子入包和原生消费者闭合，箱包未随本8006子链标完成；未改运行规范库。
