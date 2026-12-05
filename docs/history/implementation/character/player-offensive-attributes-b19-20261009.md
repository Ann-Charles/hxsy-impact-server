# B19 当前玩家进攻缓存字段与独立共享快照

当前真实人物面板已闭合两个武器伤害值、暴击、速度及爆伤／命中机率／治疗比例字段；服务端从已持久化的一级双手斧本地基线建立独立不可变快照。进攻缓存与防御／闪躲缓存分别修订，进攻变化不会使已计算的怪物攻击失效。这些字段标签不等于完整最终属性、武器选择或成功普通攻击已经实现。

## 当前证据

模块`game.bin`，base`0x140000000`，完整输入SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本批先执行默认`uv run --frozen task ida:check`，再通过13336的`task ida:read`
核对实际模块、base及完整哈希；新py_eval均带同一哈希断言。

规范SQLite库SHA-256`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，
本轮只读查询前后相同。先查source/layout/dictionary，再按原`client_key`490..515查询source114/169，
自增id未当文本编号。C_TextIndex.ini表SHA`d360d973d9d1dd82512c0a2941a4ab2ac0ab56183faa7028d28f55cbfe3fa45b`，
T_TextIndex_cn.ini表SHA`7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6`；
原件`canonical-offensive-labels.json`保留来源、布局、字典和行，只有研究证据用途。

复用[B15真实EquipmentWnd构造、玩家对象和数值更新链](player-combat-attributes-b15-20261009.md)：
`self actor → actor+24 PlayerData → EquipmentWnd实际vslot288=140C7FE00`，
`140C8B900`遍历8..22、`140C88F30`更新`child+1216+8*index`控件。
本轮新`140C7FE00`完整287行、536指令中的精确汇编窗口，与初始化`140C706D0`精确控件窗口交叉核对；
初始化4645行仅选窗口，未称全量导出。

| 面板文本原键／中文 | 控件／index／child偏移 | PlayerData | S8825对象／body偏移 | 持久化字段 |
| --- | --- | --- | --- | --- |
| 491／伤害 | `/Atk/WeaponValue1`，8，+1280 | DWORD+68 | +72／42 | DerivedField72 |
| 491／伤害 | `/Atk/WeaponValue2`，9，+1288 | DWORD+72 | +76／46 | DerivedField76 |
| 492／暴击 | `/Atk/Value2`，10，+1296 | DWORD+24 | +32／0 | DerivedField32 |
| 493／速度 | `/Atk/Value3`，11，+1304 | DWORD+28 | +80／4 | DerivedField80 |
| 497／爆击伤害 | `/Extend/Value1`，19，+1368 | float32+44 | +48／20 | DerivedField48 |
| 498／命中机率 | `/Extend/Value2`，20，+1376 | float32+48 | +52／24 | DerivedField52 |
| 499／治疗比例 | `/Extend/Value3`，21，+1384 | float32+52 | +56／28 | DerivedField56 |

标签通过实际`/Atk/Label1..3`以及`/Extend/Label1..3`绑定TextIndex原键，后者内联字符串直接位于
`1414FB9B8/9C8/9D8`，已按字节读取，未当成指针再解引用。
两个武器值不叫`Atk/Value1`，不能从列顺序推断`DerivedField32`是伤害或把`DerivedField80`作攻击时间。
本轮还未证明哪个武器值会被当前普通攻击业务选择，因此业务别名保留`WeaponDamage1/2`。

复用同哈希完整复制函数`1404D08C0`：对象+72/+76在`1404D0923/929`写PlayerData+68/+72；
对象+32/+80在`1404D08DB/E1`写+24/+28；对象+48/+52/+56在`1404D08F9/8FF/905`写+44/+48/+52。
四项DWORD由面板按signed32转float（`140C7FF91/FFEE/C80026/C80089`及`cvtdq2ps`）；
浮点由`movss`读取（`140C8050B/C80602/C8064C`），显示时乘float32 0.01。
线格式仍保持u32或float32原位，body位置来自当前54字节codec和同哈希读取器`141129FA0`。

## 分支和限制

整数case8..11只有`PlayerData+200 != 0`直接读取缓存；零分支执行本地点数／装备预览helper，第二输出是baseline。
Field200仍未命名，不能把预览运算或baseline当完整服务端最终属性。
爆伤case19读取原float+44乘0.01后，还根据+1612、窗口+2456和参数1098/1099处理上限；
命中case20显示负夹0，治疗case21只缩放。快照保存原始百分比及位值，不移植这些显示夹值作为伤害算法。
主副武、特殊形态、HitRateExt、武器攻速／范围／动作与耐久仍单独缺映射；速度面板数值不是攻击时长。

## 已接入

`Domain/PlayerOffensiveCacheSnapshot.cs`仅接受`Impact58ObservedLevelOneClass4`、class4/level1来源，
四项signed可用DWORD及非负有限float；合法0与缺映射区分，float32原始bits保留（包括负零）。
本地190/4/100等初值保持原策略，没有宣称官服基础正确或另建资源来源。

`ZoneSession`登录时从同一已持久化profile注册快照；`SharedSceneInstance.ApplyCommittedProfile`
在同一gate内更新`OffensiveCache/OffensiveCacheRevision`，防御缓存使用独立修订。
HP-only receipt保留两个缓存；相同profile不增修订；新lease不继承旧缓存。
不支持等级移除本地资格，坏进攻字段不删除仍合法的防御／闪躲资格。
原JSON属性名和S8825字节顺序不改，没有自动赋予玩家普通攻击能力。

新增回归覆盖字段区分、原float bits、来源/宽度/非有限拒绝、独立修订、旧观察不可变、
进攻改变后仍可提交既有怪物cut、HP-only保留、等级变化与lease替换。
全批统一检查、RMI、静态地图和运行副本事实由B19最终清单登记，不能用本报告替代实机。

原始目录：`work/exports/18.0.1.58_21b311448cd9/player-attack-attributes-b19-20261009/`，
`evidence-index.json`登记七项MCP输出、只读查询和复用B15/复制函数哈希；最终代码与验证见
[B19接入汇总](../combat/player-ordinary-attack-adaptation-b19-20261009.md)。
