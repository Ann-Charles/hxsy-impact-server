# B14 当前玩家最终防御、闪躲属性映射

> 2026-10-09 文档校正：B14未闭合Defence/Dodge的结论已由[B15](player-combat-attributes-b15-20261009.md)补证；本页原候选、错误命名排除和查询失败保留为历史依据，不再指示重复搜索已闭合基础标签。完整当前伤害算法仍需独立证据。

本轮补充了当前人物窗口的工厂、数值格式化与文本绑定证据，**尚未闭合玩家最终 Defence、Dodge 两项整数的业务标签**。`S8825.Field36/Field40 → PlayerData+36/+40` 继续保留中性名称，不能据默认值58/49命名，也不能用高级属性加成、面板百分比或缺省0代替伤害计算输入。本轮仅研究和归档，未修改生产代码、资料库、测试或旧证据。

## 样本与来源

当前模块为 `game.bin`，image base `0x140000000`，完整输入SHA-256：

`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

IDA分析前执行默认 `uv run --frozen task ida:check`，通过13336端点的 `task ida:read` 独立job核对模块、base和完整哈希。新导出目录为 `work/exports/18.0.1.58_21b311448cd9/player-combat-attributes-b14-20261009/`；`identity.json` 与各py_eval中的哈希断言限定当前样本。大函数仅读取有界窗口或调用索引，不把窗口称为完整函数。

规范库只读查询 `work/runtime/sqlite/impact_client_18_0_1_58.db`，查询前后SHA-256均为：

`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。

本次先读取source/layout元数据，再查当前UI数组的47个原始文本编号和精确“防御值/闪躲值”等词条。这些小范围资料行是证据归档；运行资料仍由规范库查询，不构成新数据源。

| 来源 | 当前布局 | 原表SHA-256 |
| --- | --- | --- |
| source114 `C_TextIndex.ini` | V.1 / 3列 / 50554行，`data_text_index` | `d360d973d9d1dd82512c0a2941a4ab2ac0ab56183faa7028d28f55cbfe3fa45b` |
| source169 `T_TextIndex_cn.ini` | V.1 / 2列 / 50748行，`text_text_index_cn`，翻译布局 `["1","3"]` | `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6` |

查询按原 `client_key/client_id`，不用自增id替代文本编号。例如翻译3195“防御值”是source169/source_row6970，3196“闪躲值”是source_row6971；词条本身只证明当前标签存在，尚未证明它们读取PlayerData+36/+40。

## 已确认的玩家标量路径

复用同哈希原件与[B13报告](../combat/ordinary-combat-attributes-20261009.md)：

- 实际玩家构造器 `0x1403B9140` 在 `0x1403B9168/16F` 安装vptr `0x1414C27D0`。actor+24指向PlayerData。
- `0x1403E1CE0` 返回自身actor；`0x1403E2310` 返回当前上下文玩家或自身PlayerData。这两个返回对象不能混用。
- `0x1404D08C0` 在 `0x1404D08ED` 将S8825对象+36写PlayerData+36，在 `0x1404D08F3` 将对象+40写PlayerData+40。当前整数属性通用setter的 `+8+4*key` 寻址能把key7/8分别定位到+36/+40，尚不提供Defence/Dodge标签。
- 本轮读取实际组件vtable `0x1414C8A90` 与 `0x1414CC6C8` 尾部：slot400→`0x140477D60`读PlayerData+12，slot408→`0x140477D40`读+8，slot416→`0x140477DC0`读+32；slot424是动作调用，不是两项待查标量。`0x1414C8A90+432` 已进入字符串区，不能继续把后面的数据当作同一虚表。

本轮没有在上述真实getter中发现可命名为最终防御或闪躲的读取。这个有限范围的阴性结果不证明客户端不存在其他消费者。

## 当前人物窗口与提示框的区别

新读工厂 `0x140580E20` 的精确窗口证明：

`CharacterWnd → 注册callback 0x14057E5B0 → new(0x160) → ctor 0x1406C1D80 → vptr 0x1414DE1C0`。

`0x1406C1DD0` 对 `EquipmentWnd` 等子窗口执行清理，`0x1406C2F80` 是人物包装窗口的消息处理链。先前仅凭 `CharacterWnd` 字符串xref定位的 `0x1406A21A0/0x1406A3980` 属于通知/操作入口，不能称为人物属性构造器。

同样，`0x1407A29C0` 直接使用字符串 `TipForCompareWnd`（`0x1414E5D08`，xref `0x1407A2B66`）。其中 `/Attr/AttackValue`、`/Attr/DodgeValue` 是比较提示框的控件路径。B13曾以“main-character-pane”命名候选导出文件；文件原名保留，这些路径尚未形成玩家最终数值的绑定证明，不能因路径名称把邻接数据当作已确认属性。

## 高级属性区已经闭合的读取

`0x1406CD270` 经 `0x1403E1CE0` 取自身actor+24，确定取得真实PlayerData。其高级属性格式化路径使用：

| 当前读取 | 实际作用 | 证据边界 |
| --- | --- | --- |
| `PlayerData+512+4*index`，float | 高级属性数组值 | 精确当前布局与面板读取已确认；不等于最终Defence/Dodge整数 |
| `PlayerData+1200+4*index`，float | 另一组高级属性显示值 | 仍按实际数组索引保留，不外推完整属性算法 |
| `dword_1414DE400[index]` | 当前UI文本编号 | 47项按规范库核对，均为伤害、暴击、穿透等加成/上限/特定对象属性 |
| GameData vslot896→`0x1411E2AA0` | 按原文本编号查文字 | 实际tree位于GameData+1704，命中record后返回record+8；缺失返回`Null TextIndex`文本 |

例如当前文本4435/4436/4437分别为“对所有目标的伤害/爆击率/爆击伤害”，5661为“主武器的伤害提高”，11530为“穿透伤害”。这组数组不能作为目标最终防御、闪躲输入。

`0x1406CC990` 和 `0x1406CCE00` 本轮有界读取是控件位置、尺寸与排列逻辑，不能据字段序号命名战斗属性。

## 排除一个错误的闪躲率入口

当前 `0x1406C4A50` 的真实读取为：PlayerData+12等级、+672的float转整数、当前Level记录+338，并通过Parameter1399..1403和`tanh`生成比率，再加PlayerData+548及条件分支+564/+580/+596的float缩放值。

`0x1406CD270` 的编号41分支调用它，编号41对应数组 `dword_1414DE400[41]=11530`，当前翻译为“穿透伤害”。因此本轮可以确认该面板调用与穿透伤害标签有关，**不能命名为DodgeRate，也不能用其+672源字段代替FinalDodge**。这里没有确认完整服务端穿透算法。

## C# 接入建议与剩余依赖

已有7项当前Biology候选战斗输入的读取、来源与合法性保持[B13接入](../scene/scene-ordinary-attack-inputs-adaptation-20261009.md)。V15普通命中/伤害公式仍是单独的[V15候选模块](../combat/ordinary-melee-damage-candidate-b14-20261009.md)，本轮不升级为当前算法证明。

玩家目标侧建议继续保留 `DerivedField36/40` 和原始wire来源。未来提供 `FinalDefence`、`FinalDodge` 的typed target snapshot时，应同时满足：真实PlayerData或最终业务getter、准确字段宽度/有符号性、当前数值消费者或标签连接三项证据。不得先把原名改掉，或在映射缺失时返回0并启动扣血。

本批当时的下一项最小依赖是（后续已由B15补证，不需重复同一搜索）：从已确认的CharacterWnd包装窗口继续闭合其基础属性子窗口真实构造器/vptr，以及防御值、闪躲值控件的更新来源；或获得直接读取这两个最终属性的当前战斗消费者。已读Level/HP/MaxHP getter、词条3195/3196、消息key7/8可以复用，但三者尚未连成最终属性证明。

## 原始输出与验证

新目录中 `manifest.json` 记录本轮每个MCP输出的SHA、isError、py_eval stdout JSON完整性、decompile cursor与规范库查询前后哈希。关键原件：

- `identity.json`：当前模块/base/完整输入SHA。
- `component-tail-1414c8a90.json`、`component-tail-1414cc6c8.json`：组件尾部实际函数与虚表边界。
- `character-wnd-instantiation-140580e20-windows.json`、`character-wnd-factory-callback-14057e5b0.json`、`actual-character-wnd-constructor-1406c1d80.json`：人物包装窗口真实工厂和vptr。
- `actual-character-wnd-and-comparison-tooltip-string-xrefs.json`：实际窗口和比较提示框字符串归属。
- `primary-stat-source-lines-and-label-ids.json`、`primary-stat-slice-0340.json`、`canonical-stat-label-rows.json`：真实PlayerData数组、当前label编号和规范库查询。
- `current-rate-helper-1406c4a50-055.json`、`current-rate-helper-1406c4a50-100.json`、`initial-stats-percent-case-0x1406cf03c.json`（复用同哈希旧原件）：穿透伤害面板调用与来源边界。
- `canonical-final-stat-text-keys.json`：按精确标签词查询的当前文本编号；未当作内存布局证明。

`reused-player-ui-index.json` 明确列出旧导出的覆盖范围；100行头部截断的大函数不当作完整证据。本轮新大函数只导出选定窗口或调用索引，未重复全量导表。未启动客户端、重启服务或执行项目整套检查。
