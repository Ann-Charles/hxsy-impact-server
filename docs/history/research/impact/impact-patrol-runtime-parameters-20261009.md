# 当前巡逻休眠参数来源核对

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09，B10 只读补证。**当前规范库没有可读取的 SleepTime 值。** `C_Parameter.ini` 的原始 key 70 缺失；180×22 的 `C_SpellFormula.ini` 是另一张表，不能用其同号行补成休眠时间。V15 的 key70/2秒只能作为明确注明来源的本地候选策略，不能称为当前库配置或官服已验证值。

2026-10-10后续：[普通装备生成](../../implementation/items/equipment-generation-rules-20261010.md)新增参数985/986/988数值消费者及 `ClientParameterCatalog`，按本页getter证据将原2命名为 `numeric_value_raw`并同步规范库/字典/导入/迁移。原3仍仅确认文本布局，继续 `field_003/unverified`。本页关于两列均未命名的描述保留为B10历史状态；key70缺失及休眠业务边界不变。

## 身份与来源

开始前 `uv run --frozen task ida:check` 成功，随后只通过默认 `http://127.0.0.1:13336/mcp` 执行 `task ida:read`。`current-input-identity.json` 核对 `game.bin`、base `0x140000000`、完整 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

规范 SQLite 为 `work/runtime/sqlite/impact_client_18_0_1_58.db`；dataset 的模块与资源索引身份已核对，资源索引 SHA-256 为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。先查询 `source_tables/source_layouts/field_dictionary`，再查原始 `client_id/client_key`；没有另导整表、改数据库或生产源码。

| 当前来源 | source_id / 版本 / 记录数 / 列数 | 源表 SHA-256 |
| --- | --- | --- |
| `C_Parameter.ini`，`data/db/C_Parameter.ini`，hash `e8c7c90cc886b338` | 85 / V.1 / 976 / 3 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| `C_SpellFormula.ini`，`data/db/C_SpellFormula.ini`，hash `e50e37eb26c5c9d3` | 108 / V.4 / 180 / 22 | `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc` |

来源查询没有 `C_Formula.ini` 或 `S_Parameter.ini` 记录。这里只陈述本库来源，不推导当前客户端或服务端一定没有其他参数。`data_parameter` 第1列字典为 `source_key`，第2/3列仍为 `unverified`；本批代码证据确认其读取类型，没有将某个 key 的业务语义自动写入字典。

## 当前读取布局已补证

`sub_141240620` / RVA `0x1240620` 构造 `.\\data\\db\\C_Parameter.ini`，将行回调 `sub_1412405A0` 交给装载器。调用方 `sub_1411D81E0` 在 `0x1411D86D2–0x1411D86DF` 使用 `GameData+0x940` 的表 holder，完整连接到参数查询索引，未仅凭三列形状命名。

| 原列 | 当前行读取写入 | 证据 |
| --- | --- | --- |
| 1 | DWORD key 写 record+0，原样写输出 key | `0x1412405CA/0x1412405DA`；汇编确认字符串地址传给整数转换 |
| 2 | double 写 record+8 | `0x1412405DC` 调 `0x141291A90`，`0x141291AC1` 写 double |
| 3 | 字符串写 record+16 | `0x1412405E1/0x1412405F7`，文本读取器 `0x141291AF0` |

`QueryParameter@0x1411DC180` / RVA `0x11DC180` 按原始 **uint32 key** 比较树节点的 key，取 record+8 的 **double**；没有按 source_row 排号或 key−1。缺 key 时取 `GameData+0x988` 的 default record，只有该指针为空时才直接返回0。

表 holder 的构造器 `0x1411AB7D0` 将 holder+72（GameData+0x988）初始置空；本批没有展开整个装载器如何后续建立 default record。因此不能把缺失的70记录称为一个已确认的 SleepTime=0，亦不能由 getter 的fallback取代业务缺项检测。`GetMaxParameterKey@0x1411D3600` 返回树的最大原始 key，不是记录数量。

辅助消费者 `0x1406C4A50` 明确经 GameData 虚槽+1064读取1399–1403的数值；当前库同键第2列为 `4/0.8/0.6/145/160`，支持参数表到上述 getter 的对应。该函数没有读取 key70，不作为 SleepTime 语义证据。

## key70 的缺口与可接入边界

- `data_parameter` 以 source85、原始 client_id70 查询返回0行；附近 key69 的第2列为180，key71为100。不能使用相邻记录或 SQLite 自增 id 代替70。
- 976条参数的第3列均为空，没有 SleepTime/Roam 名称证据。没有读到当前巡逻消费者选择其他参数键作为 SleepTime。
- `data_spell_formula` 以 source108、原始 client_id70 查询有22列，前几个数值为 `19227/19227/26918/2403`。它属于技能公式来源，不是3列全局参数值。

可以复用现有 `ClientResourceCatalog.GetByClientId("C_Parameter.ini", key)`：第2列按 invariant double 读取，业务接口应区分记录不存在、无效值和值为0。当前 SleepTime 的 key与语义仍未映射，故本批不新增此业务接口，也不默认把 key70 查询成功。

V15 的休眠参数链由巡逻代理独立还原，见[巡逻运行字段与参考休眠边界](impact-patrol-runtime-fields-20261009.md)；旧参数装载的 float 数组契约另见[V15公式参数读取](../v15/v15-combat-rate-parameters-reconstruction.md)。若先采用2秒等待，应在策略层明确标为 V15参考/本地候选值，保留当前资料缺项状态，不建立运行JSON/CSV参数副本。

本批原始证据和定向 SQL、身份、结果完整性及哈希放在 `work/exports/18.0.1.58_21b311448cd9/patrol-runtime-parameters-20261009/`。主要使用 `current-parameter-source-layout-and-key70.json`、`current-parameter-row-reader-layout.json`、`current-parameter-row-reader-wrapper.json`、`current-parameter-row-reader-key-asm.json`、`current-text-stream-double-reader.json`、`current-text-stream-string-reader.json`、`current-parameter-key-getter.json` 和 `current-parameter-table-holder-call-link.json`。宽泛形状搜索仅作定位，不证明完整模块没有其他休眠规则。
