# 当前特殊货币与存储字段

日期：2026-10-10；范围：Aura Kingdom Impact / 源神启动 `18.0.1.58`。
本轮临时处理货币目录与存储映射，涉及角色 Profile、业务库迁移和物品使用 Catalog。

## 已确认：当前名称、编号与读取来源

Impact `game.bin`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址 `0x140000000`。
分析前 `uv run --frozen task ida:check` 通过；随后在同一 `13336` MCP 上核对模块路径、完整哈希和基址。
原始任务及结果：`work/exports/18.0.1.58_21b311448cd9/special-currencies-20261010/`。
本轮未用 V15 推定当前币种。

| 当前 VA / RVA | 已确认内容 | 原始结果 |
| --- | --- | --- |
| `0x140534220` / `0x534220` | coin key → TextIndex ID；0只是1的名称别名；30个非零编号 | `coin-names.json` |
| `0x140533FF0` / `0x533FF0` | key → C_Parameter ID；没有专用分支时回退88 | `coin-maxima.json` |
| `0x1404CDD60` / `0x4CDD60` | 一般读取 PlayerData+1992 余额map；102按能力195、等级门槛读取 PlayerData+144经验 | `coin-getter.json` |
| `0x1409FD0F0` / `0x9FD0F0` | CoinWnd一般调用上述getter；5改从当前公会成员记录+88读取，忽略个人map5 | `coin-window.json` |
| `0x1409FD530` / `0x9FD530` | CoinWnd行名称实际调用名称switch | `coin-row.json` |
| `0x14042BA30` / `0x42BA30` | S30580按收到的key更新map和刷新UI；3刷新商城，9/10/15/21/22/23/25/26/27亦有商城刷新分支 | `currency-update.json` |

资料只读自 `work/runtime/sqlite/impact_client_18_0_1_58.db`，查询前核对字段字典、来源与dataset。
客户端哈希同上，packageindex SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
名称按 `T_TextIndex_cn.ini.client_id` / `field_002`，参数按 `C_Parameter.ini.client_id` / `field_002` 查询；
不使用库内自增id。`C_TextIndex.ini.field_003`同键繁体名称作对照。
相关通用字典仍为 `unverified`，本轮确认的是上述特定消费者及这些键的映射，并非所有参数用途。

| 来源 | 原文 SHA-256 |
| --- | --- |
| C_Parameter.ini | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| C_TextIndex.ini | `d360d973d9d1dd82512c0a2941a4ab2ac0ab56183faa7028d28f55cbfe3fa45b` |
| T_TextIndex_cn.ini | `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6` |

下表“上限”为当前客户端上述函数的返回值，不等于每个玩法的服务器校验规则；
带“默认”的项仅证明回退参数88。下表字段名对应 `character_currency_summary` 查询视图，经验一项复用JSON已有字段。

| key | 当前中文名称 | 文本client_id | 上限参数 / 当前值 | 存储字段 |
| --- | --- | --- | --- | --- |
| 1 | 一般金钱 | 441 | 1193 / 1000000000 | `currency_gold` |
| 2 | 荣耀战币 | 442 | 1044 / 200000 | `currency_glory_war_coins` |
| 3 | LP | 443 | 802 / 99999 | `currency_loyalty_points` |
| 4 | 荣耀奖章 | 444 | 1061 / 100000 | `currency_glory_medals` |
| 5 | 公会货币 | 445 | 339 / 99999 | `guild_member_currency`，独立可空快照 |
| 6 | 冒险硬币 | 446 | 默认88 / 9999 | `currency_adventure_coins` |
| 7 | 守护徽章 | 447 | 727 / 9999 | `currency_guardian_emblems` |
| 8 | 考古货币 | 1061 | 340 / 200000 | `currency_archaeology` |
| 9 | 幻想币 | 1700 | 372 / 9999 | `currency_fantasy_coins` |
| 10 | 幻想碎块 | 1701 | 373 / 99999 | `currency_fantasy_fragments` |
| 11 | 神域点数 | 5786 | 383 / 200000 | `currency_divine_points` |
| 12 | 钓鱼货币 | 2901 | 502 / 200000 | `currency_fishing` |
| 13 | 料理货币 | 2902 | 503 / 200000 | `currency_cooking` |
| 14 | 决斗硬币 | 5972 | 473 / 99999 | `currency_duel_coins` |
| 15 | Loyalty Point2 | 1598 | 默认88 / 9999 | `currency_loyalty_points2` |
| 16 | 采集货币 | 1695 | 547 / 200000 | `currency_gathering` |
| 17 | 史诗功勋 | 3006 | 608 / 99999 | `currency_epic_merits` |
| 18 | 金色神域点数 | 7078 | 784 / 200000 | `currency_golden_divine_points` |
| 19 | 房屋货币 | 7325 | 793 / 99999 | `currency_housing` |
| 20 | 源神晶币 | 7428 | 826 / 9999 | `currency_eidolon_crystal_coins` |
| 21 | 彩虹币 | 1856 | 846 / 9999 | `currency_rainbow_coins` |
| 22 | 神域币 | 8102 | 905 / 9999 | `currency_divine_coins` |
| 23 | 神域碎块 | 8103 | 908 / 99999 | `currency_divine_fragments` |
| 24 | 新手币 | 10084 | 默认88 / 9999 | `currency_novice_coins` |
| 25 | 彩虹玉 | 11253 | 默认88 / 9999 | `currency_rainbow_jade` |
| 26 | 幻彩币 | 12247 | 905 / 9999 | `currency_prismatic_coins` |
| 27 | 幻彩玉 | 12222 | 905 / 9999 | `currency_prismatic_jade` |
| 101 | 启源碎片 | 448 | 823 / 30000 | `currency_origin_fragments` |
| 102 | 巅峰经验 | 7566 | 默认88 / 9999；不能用作XP限额 | 复用 `profile_json.Experience`；不另建余额 |
| 201 | 共用公会货币 | 1909 | 856 / 999999 | `currency_shared_guild_snapshot` |

## 存储实现与采用方案（用户确认改为独立表）

业务schema **15**使用`character_currency_balances`作为唯一持久化余额来源；
原schema14的29个JSON生成列在15迁移中移除。schema13及更早版本按正常迁移链直接升到15。

| 列 | 用途 / 约束 |
| --- | --- |
| `character_id` | 角色持有者，外键引用characters；删除角色时级联 |
| `ledger_kind` | 0：客户端player map余额快照；1：独立公会成员余额快照 |
| `currency_key` | 原始u16编号；与角色及ledger_kind组成主键；kind1只允许key5 |
| `balance` | 非负INTEGER，余额低32位；已确认当前币种上限均低于2^32，正常余额可直接查询此列 |
| `balance_high` | 非负INTEGER，余额高32位，默认0；用于无损保留完整ulong与未知旧键 |

完整余额由C#统一还原为`((ulong)balance_high << 32) | balance`，两列均限制在0..4294967295。
这保留客户端的u64格式及旧数据，不使用JSON或浮点数保存货币数值。
对已映射、正常额度内的货币可直接进行SQL查询；含高位的异常／未知旧余额通过统一接口读取，
不能忽略高位。迁移不会按当前UI上限裁剪旧数值。

`CharacterCurrencyStore`提供持有者校验的`GetBalance/SetBalance`和可空`SetGuildMemberSnapshot`，
以及接收调用方同一`SqliteConnection/SqliteTransaction`的`Read/Set/Credit/Debit`。
后者供已有业务在完成账号归属、用途与额度检查后调用；不另开事务、不发送协议。
业务保持原有额度和资格规则，固定货币数量使用仍只允许2/4/7/14。

```csharp
var currencies = new CharacterCurrencyStore(databasePath);
ulong fishingBalance = currencies.GetBalance(accountId, characterId, 12);
// 商店、任务和消耗在自己的同一事务中调用Credit/Debit，随后提交库存及结果。
```

```sql
SELECT currency_key, balance, balance_high
FROM character_currency_balances
WHERE character_id = $character_id AND ledger_kind = 0;

SELECT currency_fishing, currency_cooking, guild_member_currency
FROM character_currency_summary WHERE character_id = $character_id;
```

`character_currency_summary`保留29个具名查询入口，从独立余额表读取。
缺行或高位非零返回NULL，避免把未提供的公会快照或无法直接显示的高位余额误报为0／低位值。
业务`GetBalance/Read`对未建立的个人余额返回0；公会快照缺行仍为null。

迁移先把旧JSON的全部`ExtendedProperties`（含未知币种键）以及非空公会成员快照写入余额表，
再删除JSON中的这两个字段；保留HP、等级、经验及未知未来字段。
原map5保持kind0，只用于旧map兼容，不升级为公会成员余额；公会字段进入kind1。
102的`Experience`继续使用成长模块，账户商城钱包继续使用现有独立的
`item_mall_wallets.primary_balance/secondary_balance`，没有猜测二者与coin key的对应。
迁移DDL、导入、JSON清理和版本更新处于同一事务；非法旧数值使整次迁移回滚。

Profile的`ExtendedProperties/GuildMemberCurrency`成为内存／协议快照。
登录、重连、任务、装备、经验、战斗HP、复活、GM和源神资格读取Profile时从表重新组装；
新建Profile不持久化这两个JSON字段，初始零键不会覆盖此前已建立的余额。
NPC购买、强化费用／首次测试赠金、任务金币奖励、批量货币物品改为统一余额表读写，
保留同库存事务；商城的既有账户表和交易逻辑保持原样。

代码入口：`Persistence/CharacterCurrencyStore.cs`、`CharacterCurrencyMigration.cs`、
`CharacterProgressStore.cs`与`BusinessDatabase.cs`；`CharacterCurrencySchema.cs`只保留14的历史迁移。
`Domain/CurrentCurrencies.cs`与`ClientCurrencyCatalog.cs`继续负责当前编号及规范库资料查询。
相关跨模块改动只涉及持久化读取时补齐余额快照，以及上述真实扣款／奖励区域。
定向夹具也改从余额表设置／检查金额，不继续用JSON货币字段模拟权威余额。

## 推测与待验证边界

客户端余额map只是角色会话中的展示快照，并不证明服务器最终账户归属。
尤其LP、神域点数、商城代币和共用公会货币，跨角色共享规则、充值／兑换／日限额、
真实权威账本与扣款producer仍待对应业务研究。201具名列明确为快照。
本轮保留现有`item_mall_wallets.primary_balance/secondary_balance`本地账户钱包，
没有把商城类别编号或NPC priceType直接视为coin key，也没有新增凭猜测的AK/GP/LP转换。
key15保留当前原文`Loyalty Point2`，未将其与key3合并。

公会成员存储槽已建立，公会资料／通知producer及同步尚未接入；
没有把存储字段建立算作所有30类货币的获得、消费、兑换或实机可用。
名称switch含这些编号也不证明所有对应玩法当前均开放。

## 定向验证与运行状态

独立输出`work/build/currency-check/`，日志：
`work/logs/20261010/currency-ledger-targeted-tests.log`。
后续Profile回执联测在`currency-ledger-profile-receipts-tests.log`；
最终货币组（新增实际批量物品成功／超限／写入失败回滚）在`currency-ledger-final-module-test.log`，同目录。
货币迁移测试使用`SqliteTestDirectory("currency-tests")`，成功后按既有规则回收；
运行`impact.db`及规范库保持原位，未修改、未启停用户服务或IDA。

编译0警告/0错误。定向覆盖当前币种／原奖励边界、新建库、schema13及14导入15、重复初始化、
完整ulong／未知币种／公会来源分离、HP与余XP／未来字段保留、JSON余额移出、数值约束、
非法旧余额使迁移DDL／版本回滚、修正后可恢复迁移、
账号及角色隔离、统一事务回滚、并发仅一次扣款、重连快照及具名视图。
首次Profile初始化保留此前已建立的余额，不用零值覆盖。
公共迁移冲突回滚、Profile、NPC购买与装备商店TCP、强化事务与重连、任务奖励／XP／TCP重连、
成长与装备派生组合定向通过；任务生命周期组内部已包含XP和Session验证，公共入口不重复登记子组。
直接受影响HP、复活、GM只读与在线指令、武器资源和基线持久化七组定向通过。

未运行全量check或全量服务端测试。运行副本尚未更新，正常使用新程序集初始化业务库时应用15迁移；
不在旧进程运行期间手动迁移在线业务库。账户共享、公会producer和各新增货币的真实消费仍待对应业务及实机。
