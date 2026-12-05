# 技能flags bit40消费者续查

2026-10-14。用户要求确认当前技能表原31的bit40含义。本轮扩大了组合立即数、字节/高DWORD读取、直接QWORD来源追踪及V15加载边界核对；**仍未取得当前bit40的合格业务消费者，不能命名为动作循环、持续施放或其它具体开关。** 未修改业务、静态原值或运行服，未编译、测试、部署。

## 样本与来源

| 样本 | MCP / base | SHA-256 |
| --- | --- | --- |
| 当前Impact game.bin | 192.168.1.9:13336 / 0x140000000 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| V15 ZoneServer | 192.168.1.9:13338 / 0x400000 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |

两端分析前分别执行ida:check，实际MCP身份读取确认模块、基址与完整哈希。当前查询通过已有named mutex分批串行，V15查询显式选13338；没有改端点或绕过MCP。原件都在 `work/exports/spell-bit40-20261014/`。

SQLite MCP先检查data_spell结构及C_Spell原31字典。当前C_Spell源SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；原31仍为u64 flags / runtime定义+368。按原client_key核对，不使用库内id。

## 当前表内分布：97条带bit40

| skill_kind_raw | 记录数 | 同时带bit41 |
| ---: | ---: | ---: |
| 2 | 25 | 18 |
| 6 | 69 | 0 |
| 18 | 3 | 3 |

我流52409原flags为3298534883328=`0x30000000000`，仅bit40/41。原表中还有烈焰冲击、魔翼速射、魔狱蝙蝠及多条kind6记录带bit40，包含动作为空/-1的记录。这里只用于覆盖/反例核对，不靠名称、职业或共现率命名。数据摘要 `current-db-bit40-counts.json`，查询条件为CAST原flags后与1099511627776按位与。

## 扩查结果与排除项

1. 经MCP读取当前 `.text` 并验证指令头，查x64 movabs中所有正的、低于2^56且含bit40的立即数，取得245个原始候选。它们包含哈希乘数、字符串、资源编码、位域和其它对象的标志，245不是技能消费者数量。没有把机器码字节碰撞直接当作代码读取。
2. `1405CD750` 的 `0xF25F0000000` 用于快捷栏编码特定技能键（62047<<28），实际Spell判断是bit37；不是Spell bit40检查。`140309DD0/14040AA90` 的 `0xFC000000000` 来自客户端配置/角色状态；`140356EE0` 操作actorData+504位域；均不能当作Spell flags+368。
3. `1407D1420` 的 `0x10000008001`，以及 `1407DEB90/1407E6B30` 的 `0x18010000001`，是枚举分支压缩成的常量位集，再对枚举减去偏移后bt检查；并非以当前Spell flags作为位集。这修正了单看常量包含bit40会产生的误判。
4. `.text`中精确内存位移+0x174取得150条同偏移命中、+0x175取得0条；这些包含其它对象及栈变量，不代表150个技能flags读者。普通bit40可能落在高DWORD的bit8或高字节的bit0，所以本轮补了该方向，但没有确认相应合格Spell来源。
5. 取当前`.text`中1126个直接 `mov register,QWORD [base+0x170]`，在每个后续最多36条直线指令中跟踪寄存器搬移、常量移位及test/and/bt，得到5个保留/读取bit40的机器级候选。宽掩码保留该位不等于用它作分支；此追踪没有完整CFG、栈重载、调用后返回值或缓存视图资格，因此未将任何结果升级为bit40业务含义。
6. `.rdata/.data`中的精确2^40常量没有取得直接代码xref；只是这个常量模式的结果，不证明没有动态掩码、聚合读取、间接表或其它常量形式。

对应原件：`bit40-combination-immediates.json`、`ui-combination-mask-windows.json`、四份候选函数反编译、`high-dword-byte-accesses-v2.json`、`qualified-offset-bit-trace.json`、`bit40-data-constant-refs-v2.json`。

两次辅助脚本使用了当前IDA API不存在的常量，stderr明确报错；修正后的v2输出才计作证据。`py_eval isError=false`不保证脚本成功，本轮逐项检查stderr。无输出的失败原件不算阴性结果。

## V15加载边界：不建立47→40映射

此前确认本地V15 S_Spell我流原31为422212465065984，即bit47/48；当前C_Spell为bit40/41。仍无同版V15 C_Spell配对，该比较同时跨版本和C/S表类型。

本轮V15 MCP取证：

- `GameData::CSpellQuery::CheckVersion@C1C830`要求11，与本地S_Spell头V.11一致。`Deserialize@C1CD40`在分类后调用流读取器写native+168；本轮没有深入这个重载流读取器，不能据此宣布整个解析阶段完全无转换。
- `CSpellDBO::LoadAllSpellData@8C4940`将native+168直接复制至 `SSpellData+24`，该复制本身没有位移动。该大函数响应截断，另取成功的完整Hex-Rays文本中的限定flags窗口，不以截断尾部作证据。
- `SSpellData::Init@A99520`读取+24的低位组合构造派生伤害类别，没有在本函数中见到高位47/48统一重排。它与初始化伤害类型字段+252的操作不同。
- 有界复核SpellFactory、伤害与ISpell相关区间的47/48常量bt/移位操作，没有新的合格高位消费者；该限定搜索不穷尽整个V15，也不证明这些位未使用。
- `CSpellQuery::Init@C1F930`反编译失败，未据失败响应补造初始化语义。原件 `v15-parser-init.json`。

因此仍不能声称当前bit40等于V15bit47，更不能把V15运行保持事件bit36的流程直接叫作我流这两个原始高位的效果。

## 本轮结论与后续所需证据

当前bit41仍有独立合格证据：写actor+508并绕过普通命中顿帧。当前bit40没有取得对应消费者；此结论必须和“客户端未使用bit40”区分，后者本轮没有证明。

下一条有效证据应是：真正Spell getter或其合格缓存视图产出的flags，经动态/组合位检查进入明确业务分支，并闭合触发、停止或状态变化。仅找到同位数字、该位在表中出现、或原版技能能保持都不足以命名。

当前[原10等待期限](../implementation/combat/tachi-cast-interval-consumers-20261014.md)与[动作退出链](../implementation/combat/tachi-keeping-exit-chain-20261013.md)已有资格边界继续保留。我流仍未修好人物连续性；本轮没有用未知bit40添加服务端能力或更改客户端资源。
