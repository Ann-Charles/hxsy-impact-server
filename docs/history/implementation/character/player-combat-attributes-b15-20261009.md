# B15 当前玩家防御、闪躲缓存字段与基础面板消费链

> 2026-10-09 文档校正：本批未开启自动扣血是当时交接；后续[B18](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)已接明确普通AI/HP提交子集。Defence/Dodge字段确认与V15候选公式、完整官服属性算法、实机数值分别判断。

本轮已把当前 `S8825.Field36/Field40 → PlayerData+36/+40` 分别连接到基础人物面板的“防御”“闪躲”数值控件。**两个缓存字段的业务标签已确认，可以作为后续 typed 玩家目标快照的来源。** 这不是对当前服务端完整最终属性算法的证明：面板在 `PlayerData+200 == 0` 时还会执行本地属性、点数预览运算，当前实际战斗 getter、所有装备/效果及特殊状态的最终算法尚未闭合。本轮仅研究和归档，未改属性源码、协议、资料库或测试，未启动客户端或重启服务。

## 当前样本与规范库

- 模块 `game.bin`，image base `0x140000000`，输入完整 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 开始分析前默认 `uv run --frozen task ida:check` exit 0；通过 13336 的 `task ida:read` 核对实际模块/base/完整输入哈希，各 py_eval 保留同哈希断言。收尾预检 `ida-check-final.log` exit 0。
- 新原件目录：`work/exports/18.0.1.58_21b311448cd9/player-combat-attributes-b15-20261009/`。旧 B14 和其他批次原件不覆盖。
- 规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 只读；本轮查询前后 SHA-256 都是 `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。

先复用 [B14 已读的 source/layout、玩家对象、缓存写入和排除项](player-combat-attributes-b14-20261009.md)，本轮仅查 source114/169 的元数据、字段字典及原文本编号494/495/496。这些小范围文本行仅用于证据归档，运行资料继续查询规范库。

| 原文本编号 | source114 C_TextIndex.ini | source169 T_TextIndex_cn.ini | 翻译 source_row（零基） |
| --- | --- | --- | --- |
| 494 | HP | HP | 4305 |
| 495 | 防禦 | 防御 | 4306 |
| 496 | 閃躲 | 闪躲 | 4307 |

当前 C_TextIndex 是 V.1 / 3列，表 SHA `d360d973d9d1dd82512c0a2941a4ab2ac0ab56183faa7028d28f55cbfe3fa45b`；T_TextIndex_cn 是 V.1 / 2列，表 SHA `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6`。查询按原 `client_key`，没有把自增id当文本编号。详见新 `canonical-exact-def-dodge-labels.json`。

## 实际窗口、控件与玩家数据来源

当前真实构造链已经闭合：

`CharacterWnd 注册工厂 140580E20 → callback 14057E5B0 → ctor 1406C1D80 / vptr 1414DE1C0 → 初始化 1406C1E70 → new(0xB68) → ctor 140C6CA10 → vptr 14151C008`。

`1406C1E70` 把这个子窗口保存到包装对象+304，并以 `EquipmentWnd` 初始化。`140C6CA10` 在 `140C6CA2D` 安装实际 vptr；slot16→`140C706D0` 初始化，slot32→`140C838C0` 处理消息，slot288（0x120）→`140C7FE00` 生成数值。

`140C706D0` 的精确绑定窗口证明：

| 控件 | 当前对象偏移 | 标签绑定 |
| --- | --- | --- |
| `/Def/Value2` | 子窗口+1320（0x528），绑定点 `140C72E76` | `/Def/Label2` → TextIndex495 → 防御 |
| `/Def/Value3` | 子窗口+1328（0x530），绑定点 `140C72F05` | `/Def/Label3` → TextIndex496 → 闪躲 |

`/Def/Label3` 直接位于 `1414FB9A8`，是内联字符串；不是指针再解引用。初次按指针探读得到 null 的原件保留，后续 `final-stat-display-getter-asm.json` 直接读取字符串已纠正。不能以这次 null 探读当作标签缺失。

玩家初始化 `140C84140 → 140C8B900`；后者遍历编号8..22调用 `140C88F30`。`140C88F30` 在 `140C88FA7` 调用该实际 vptr 的slot288，传入编号和两个输出地址；最后在 `140C8A43E/446` 使用 `child+1216+8*编号` 控件地址及 `14057B0E0` 写文本。因此编号13精确落到+1320，编号14落到+1328。`14057B0E0` 先比较控件+360的现有文本，变化时调用 `140F5A980`；这里是数值文本更新，不是仅根据词条名猜属性。

`140C7FE00` 经 `1403E1CE0` 得到实际自身actor，再取actor+24的PlayerData。此前 [B13 实际玩家构造/vptr证据](../combat/ordinary-combat-attributes-20261009.md) 和同哈希原件 `ordinary-combat-attributes-20261009/identity-actual-player-constructor-vptr.json` 可复用；没有用伙伴对象、比较提示框或高级加成数组替代玩家数据。

## 字段宽度、转换与两个预览分支

| 当前编号和标签 | 缓存读取 | 本轮精确指令 | 已确认范围 |
| --- | --- | --- | --- |
| 13 / 防御 | PlayerData+36，DWORD | `140C8014F mov eax,[r14+24h]`，随后 `cvtdq2ps` | 当前防御缓存，32位；UI按signed int32转float |
| 14 / 闪躲 | PlayerData+40，DWORD | `140C801B2 mov eax,[r14+28h]`，随后 `cvtdq2ps` | 当前闪躲缓存，32位；UI按signed int32转float |

在 `140C7FE00` case13/14 中：

```text
self = 1403E1CE0(...)
data = self + 24 指针
case13:
    primary = data.Field200 != 0 ? signed32(data+36) : 14053CCE0(..., mode3)
    baseline = 14053A390(..., self)
case14:
    primary = data.Field200 != 0 ? signed32(data+40) : 14053DDC0(..., mode3)
    baseline = 14053A7A0(..., self)
```

`Field200` 的业务意义本轮未命名。不能把它擅称普通/变身旗标，也不能说常规 `Field200==0` 面板总是直接显示两个缓存值。

`140C88F30` 会将 primary 小于0的显示值夹到0，再按当前数值和 baseline 选择颜色、格式化数值。`140C6BED0` 实际只是比较两项浮点输出、生成颜色字符串，不是新的战斗 getter。反编译的部分调用原型遗漏浮点实参；本轮保留 `player-def-dodge-format-actual-args.json` 与 `player-stat-value-virtual-dispatch-text-set-asm.json` 的实际参数/指令，避免把临时变量的误推类型当输入布局。

`Field200==0` 的两项完整有界 helper（127/129行）已读：`14053CCE0/14053DDC0` 获取当前Level记录并组合属性点、辅助数组、效果等资料进行运算；Level记录缺失时分别返回缓存+36/+40。第二输出 `14053A390/14053A7A0`（各50行）使用Level基准和PlayerData+5560/+5564等输入，Level缺失时也回退到缓存。它们证明当前同义运算及缓存回退，**不能把 baseline 当作最终 Defence/Dodge，也不能把面板预览公式直接称为当前服务器算法**。本轮不继续展开它们的全部递归依赖。

复用同哈希 `movement-minimal-function-0x1404D08C0.json`：S8825对象+36在 `1404D08ED` 写PlayerData+36，对象+40在 `1404D08F3` 写PlayerData+40。wire reader/现有codec保留u32；其原始32位宽度与UI的signed转换应分别记录。当前通用整数属性寻址 `+8+4*key` 也把key7/8定位到+36/+40，但本轮没有重新认定所有相关消息的完整业务执行链。

## 已排除的同窗口路径

同一个 EquipmentWnd 的伙伴更新 `140C8E080` 使用 `selfActor → 1403C7E90(child+2912)`。`1403C7E90` 实际查询actor+2096/+2112的槽位map，返回另一属性对象；后续 `1404F19F0/1404F1C50` 与 `1404F1A20/1404F1D30` 读取该对象的属性。虽然它们也更新相同防御/闪躲控件，不能用于证明PlayerData+36/+40；本轮正向结论来自独立玩家链 `140C8B900 → 140C88F30 → 实际slot288`。

包装对象另一个child由 `140CA5FA0` 创建，vptr `14151D510`。其初始化是SlotBG/RemainPointText等装备点数界面，本轮没有把它混同为基础数值面板。`CharacterInfo` 的实际注册callback `1405804D0 → ctor1406C3820 / vptr1414DE2E0` 也独立核对，保留B14高级加成与穿透率的排除结论。没有重新扫描比较提示框、高级47项数组或穿透公式。

## C# 最小接入建议与剩余边界

后续薄适配可从已保存的 `CharacterInitialProfile.DerivedField36/DerivedField40` 创建带来源的 `Defence/Dodge` target snapshot；保持原始wire字段和兼容持久化名，业务别名由本轮当前证据提供。建议保留raw uint32并显式校验signed int32及非负业务输入范围，溢出或缺来源时拒绝目标候选资格，避免照搬UI夹0而掩盖坏数据。合法0值和缺少映射必须区分。

现有58/49等初始化值仍是本地baseline策略，本轮**仅确认两个字段的标签，没有验证这些默认值正确，也没有证明所有职业和装备情况下缓存均已实时更新**。不支持的职业/资料来源、未同步的属性状态不能因两个业务名已闭合而自动获得完整战斗资格。

两项缓存布局和业务标签现在足以为 [V15普通命中/伤害候选](../combat/ordinary-melee-damage-candidate-b14-20261009.md) 提供明确的当前输入映射。V15公式继续单独标为业务候选；是否使用本地baseline、如何追踪属性更新与何时开启自动扣血由独立接入批次决定。本轮未修改或开启自动扣血。

## 原始归档完整性

新 `manifest.json` 校验本轮所有job声明的MCP原件及SHA-256、isError、stdout JSON完整性和decompile coverage，并记录规范库只读查询前后哈希。大函数仅导出索引/精确窗口；4645行初始化、914行行更新、1070行伙伴更新等未重复全量导出，没有把窗口称完整函数。关键正向原件：

- `wrapper-primary-child-allocation.json`、`primary-child-140c6ca10-constructor-vptr.json`：真实子窗口分配、ctor/vptr。
- `def-value-binding-2051.json`、`def-value-binding-2074.json`、`def-control-labels-binding-window.json`：两个控件与编号495/496。
- `player-panel-method-140c84140.json`、`player-basic-stat-loop-140c8b900.json`：实际玩家初始化与编号循环。
- `player-stat-value-actual-vslot288-index.json`、`player-stat-final-fields-window-0130.json`、`player-stat-final-fields-asm.json`：actual slot、PlayerData源和32位signed转换。
- `player-stat-value-virtual-dispatch-text-set-asm.json`、`player-value-formatter-14057b0e0.json`：动态控件寻址和文本写入。
- `player-final-named-getter-14053cce0.json`、`player-final-named-getter-14053ddc0.json`、`player-final-named-getter-14053a390.json`、`player-final-named-getter-14053a7a0.json`：完整有界预览/基准 helper与缓存回退。
- `canonical-exact-def-dodge-labels.json`：规范库source/layout/dictionary及三条精确当前标签。

本轮仅执行IDA预检、规定MCP读取及归档完整性校验；项目构建、测试、scene audit与运行副本由根代理统一验收，不用本报告的只读校验替代它们。
