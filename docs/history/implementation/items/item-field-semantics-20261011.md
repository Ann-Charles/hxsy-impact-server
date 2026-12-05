# 道具与 NPC 商品字段语义（2026-10-11）

本批先追字段，不扩大道具执行范围。当前 Impact 主表与商城物品表各确认 14 个新语义，
NPC 商店 40 个槽各确认物品 ID、数量，共 108 个 SQL 列同批物理改名。
期限、类型参数和显示参数采用通用原始输入名称，不把局部消费方式扩大成全部类型的规则。

## 当前样本、来源与验证方式

- 模块：Impact `18.0.1.58` 的 `game.bin`，base `0x140000000`。
- SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 资源索引：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 资料库：`work/runtime/sqlite/impact_client_18_0_1_58.db`，先读来源、布局、字段字典和原始 payload。
- 本批 IDA 分析先执行 `uv run --frozen task ida:check`，在 MCP `http://127.0.0.1:13336/mcp`
  读取身份并核对模块及完整输入哈希。所有反编译、引用和补读均经该 MCP，没有使用其他会话或直接读取 IDB。
- 原件：`work/exports/18.0.1.58_21b311448cd9/item-field-semantics-20261011/`，
  `identity.json`、`job-01..11.json/log` 和各主题 JSON 保留查询与结果。本文地址仅对应此样本。
- 本批没有使用 V15 推定当前列语义。

| 来源 | 原始列 / 行数 | SHA-256 |
| --- | --- | --- |
| C_Item.ini | 69 / 26785 | `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e` |
| C_ItemMall.ini | 69 / 14509 | `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1` |
| C_Store.ini | 123 / 515 | `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38` |

来源表哈希与 `source_payloads` 的实际 SHA-256 一致。每列 evidence 绑定此客户端、索引和相应来源哈希。

## 已确认并命名

`C_Item` / `C_ItemMall` 共用解析器 `0x1411E6360`，下表在两个来源同时生效。
序号是原文件从 1 开始的列号，`_raw` 保留原始 TEXT，不在迁移中转换数值。

| 原列 | 新 SQL 名 | native 布局与已确认含义 |
| --- | --- | --- |
| 26 | lifetime_unit_raw | WORD +472；模板期限单位 |
| 27 | lifetime_value_raw | 输入值按 26 转换，native DWORD +476 存秒；SQL 保留原始数值 |
| 29 | price_type_raw | DWORD +484，ShopWnd 按低 16 位选择价格类型 |
| 30 | base_price_raw | float32 +488，显示基础价格输入 |
| 33 | description_base | 本地化字符串 +536，模板描述 |
| 34 | type_parameter_0_values_raw | +568 的 map key0，分号分隔 int32 值列表 |
| 35 | type_parameter_1_values_raw | 同上 key1 |
| 36 | type_parameter_2_values_raw | 同上 key2 |
| 37 | type_parameter_3_values_raw | 同上 key3 |
| 51 | attack_attribute_raw | WORD +624，物品攻击属性代码 |
| 63 | tooltip_text_id_raw | DWORD +656，附加提示的 TextIndex ID |
| 64 | tooltip_argument_1_raw | +664 指向三个 DWORD，按提示占位符解释的第一个参数 |
| 65 | tooltip_argument_2_raw | 同上第二个参数 |
| 66 | tooltip_argument_3_raw | 同上第三个参数 |

期限：`0x1411E6826..0x1411E6890` 中，单位 1/4 为分钟、2/5 为小时、3/6 为天，
分别乘 60/3600/86400；其他值转换乘数为 0。`0x140481D70` 读取实例或模板期限，
`0x1407D1420` 提示分支使用 TextIndex 623“限时时间 %s1”和 809“尚余 %s1”。
移动/使用时的期限提示另见 `0x1404AD770` / `0x1404B8860`。
**待验证**：1..3 与 4..6 的激活基准差异、服务端开始计时和过期销毁规则；不能仅据单位配对命名为使用后/获得后期限。
期限与原列 20..22 的使用 CD 分开。

价格：解析点 `0x1411E68D8` / `0x1411E68E9`；ShopWnd `0x140D90440`
消费基础价格、native 商品数量和页面 ratio，类型 5 另有附加百分比。
**待验证**：完整价格类型到钱包/交易政策的映射，本批仅确认通用价格输入。

描述：解析器 `0x1411E693D..0x1411E6A65` 写 +536，实际 tooltip `0x1407D1420`
将该字符串经 `0x140236360` 复制再交 `0x140795870` 格式化。独立的 `T_Item` 翻译来源仍保留。

类型参数：`0x1411E6A93 → 0x1411E60E0` 生产 map，`0x1411E7C10` 查询 key，
缺失返回 0、单项返回该值、多项随机选一个值。type31 的资格消费 `0x1404ACD60`
读取 key1/0，type40 的 ShopWnd `0x140D90440` 读取 key0 比较源神总评分。
这些例子证明参数有消费者，但**各类型的参数职责仍须分别映射**，不能统一命名成奖励 ID、数量或属性。

攻击属性：公共基础信息 `0x1404822C0` / `0x1404B4EA0` 保留 +624；
tooltip `0x1407D1420` 在无实例时取模板 WORD +624，1..6 依次走
Wind/Fire/Thunder/Snow/Light/Dark，0 在已映射武器/防具类型分支走 Physic。
命名不代表所有道具类型都参与战斗或属性已经执行。

附加提示：`0x1407D1420` 经 GameData virtual +896 以 +656 查询 TextIndex，
按 `%si` / `%sm` / `%sn` / `%st` 等占位符，顺序取 +664 的三个参数。
参数解释依赖模板 token，**不是三个通用物品 ID**。

### NPC 商店 40 组商品

解析器 `0x14123FA00`：第 `n` 个槽（n=1..40）对应原列 `4+3*(n-1)` / `6+3*(n-1)`，
改名为 `goods_n_item_id_raw` / `goods_n_quantity_raw`。
物品 ID 为 uint32，数量为 uint16；两者非零且经共享物品 holder 的过滤后，追加到 native 8 字节商品记录。
当前购买 index 对应过滤后的 vector，不是原槽号，不能因暂不支持交易而删槽重排。
中间列 `5+3*(n-1)` 在 `0x14123FA9B` 被跳过，数量读取点 `0x14123FABB`；40 个中间列不作猜测。

## 未确认字段与旧记录校正

本批完成时，两张物品主表各剩 27 列编号字段：
`3,4,5,6,7,24,25,31,38,39,40,47,48,49,50,52,53,55,56,57,58,59,60,61,62,67,68`。
商店剩 42 列：原列 2/3 及 40 个商品中间列。字典仍为 `unverified`。

后续 [主表 27 列逐项续追](item-main-fields-remaining-20261011.md) 又确认 15 列，
两张主表各新增 15 个物理列名，当前各剩 12 列未确认。
下表保留本批时点的缺口快照，最新结论以续追清单为准。

| 原列 / 范围 | 当前仅确认的布局或局部线索 | 缺口 |
| --- | --- | --- |
| 3..7 | +208/+240/+272 字符串、+304 DWORD、+312 字符串；原3另参与 +200 编码 | 视觉/声音等实际引用职责未完整闭合 |
| 24/25 | DWORD +464/+468，原25值0有内部 sentinel 转换 | 完整限制/效果职责未确认 |
| 31 | 字符串 +496 | 分隔内容的全部键/数值语义未确认 |
| 38..40 | DWORD +584、WORD +588/+590 | 消费链未闭合 |
| 47..50 | WORD +616/+618/+620/+622 | 附加属性生产/消费及单位未闭合 |
| 52/53/55/56 | BYTE +626/+627、WORD +630、bool +640 | 位/级别/参数职责未闭合 |
| 57..59 | map +720，keys1..3，整数 payload | 不等同 rank 条件；消费者职责未完整闭合 |
| 60/61 | WORD +642 / DWORD +644；商店有条件显示消费 | rank 的完整子系统与资格语义未闭合 |
| 62/67/68 | BYTE +648、DWORD +688/+692 | 消费链未闭合 |
| C_Store 原3 | DWORD +4 | 商店类别枚举与实际业务语义未闭合 |

旧 [B22 商店记录](npc-shop-purchase-checkpoint-b22-20261009.md) 将 +642/+644 对应列误写为 57/58，
已校正为 **60/61**。此前记录的类型参数未命名状态是历史；本批已按通用参数容器职责命名 34..37，
没有将未确认的各类型参数用途提前具名。

其他相关表继续保留未确认字段：C_ItemCombo 8、C_Enchant/C_ItemMallEnchant 各33、
C_DropItem 43、C_StrengthEnchant 15、C_Combine 29、C_EquipSet 23、C_GrowEquip 15、
C_EquipmentLevel 40、C_CustomEquip 10、C_DyeingItems 25。
这些计数是本次来源字典快照，**不是已完成全部道具字段或功能支持的声明**。

## 同批实现与定向验证

`ClientItemFieldEvidence` 以来源哈希登记名字和证据，公共 `ClientSemanticFieldNames`
自动供新导入的物理布局、字段字典及来源限定的原子迁移使用。
既有 `ClientResourceCatalog` 按字段字典重建原始序号数组，价格/资格/使用等业务 Catalog
继续复用相同数组；没有另建 CSV/JSON 静态定义或改奖励、词条、交易算法。

新增 `ClientItemFieldSemanticTests` 验证三来源 108 列迁移、逐字段及身份不变、重复执行无写入、
后置冲突回滚前置 DDL，以及未知列仍未确认。全局语义夹具补齐注册表新增的 C_Store。
道具定义旧断言仍把原16/17评分条件当作未支持；按已接入的公共资格入口修正为
保留装备槽和条件，权威穿戴资格由 Store 校验，未放开其他无映射类型/部位。

`client:item-fields:check` 登记五个直接定向组：新字段迁移、公共语义迁移、道具定义、
GM 只读浏览、NPC 原生商品索引。五组全部通过，测试与资料工具编译 0 警告 / 0 错误。
首轮旧断言失败后仅修正并重跑该组；没有全量测试或全量历史检查。
日志保存在本批原件目录的 `build*.log` / `tests*.log`。

正式资料库以 `semantic-names` 限定 `C_Item.ini,C_ItemMall.ini,C_Store.ini`，
事务内实际改名 **108 列**。迁移前备份：
`work/runtime/sqlite/backups/impact-client-item-fields-20261011-before.db`。
`rows-before.json` / `rows-after.json` 按原始序号投影所有字段，包含 `id/client_id/client_key/source_row/raw_text`，
核对 41809 行的 SHA-256 完全相同；三份来源 payload SHA-256 也完全相同。
`migration-validation.json` 逐列保存旧名、新名和一致性结果，`canonical-migration.log` 保存公共迁移输出。

仅对修改的 `ClientItemFieldEvidence.cs` 执行 `server:reuse:check --database`，通过
（1 selected file；semantic fields checked=True）。规范库迁移后实际 GM 浏览和 NPC 商品 Catalog 两组复测通过。
迁移期间核对 PID、DLL 路径、进程创建时间和服务器 DLL 哈希后短暂停止消费者，
18:24 恢复原先部署的同一 DLL：服务 PID24356、GM PID33488，6545..6548/6580 监听正常，
GM 状态 `local-resources` / `connected=true`，两侧 stderr 为空。
运行日志位于 `work/logs/20261011/*item-fields-182237-452*`。
本批没有部署工作区其他在途修改，也没有改变业务数据库 schema 或启动额外游戏功能。
