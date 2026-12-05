# 当前普通技能目标距离与资料接入（B12）

日期：2026-10-09。**已确认原列40是当前客户端目标距离路径的基础最大距离输入。**
本批补齐此前未绑定的实际对象、构造器、虚表和两actor比较。
服务端已从规范库提供typed目标模式、基础最大距离及未命名列41；
动态效果、最终服务端施法规则、命中和伤害仍未接通。

## 当前样本与方法

仅研究Impact `18.0.1.58` 的 `game.bin`，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
以下为此样本VA，RVA=VA−base，不把V15地址或结构用于当前映射。
开始前读取README、目录规划与服务端参考政策，执行 `uv run --frozen task ida:check`，
随后 `task ida:read -- <job.json>` 通过 `http://127.0.0.1:13336/mcp` 核对实际模块、完整哈希和base。
所有IDA访问只走该MCP；未改IDB、切换数据库或替换样本。

资料先查现有规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，URI `mode=ro`。
数据库SHA-256前后均为
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`；
packageindex SHA-256为
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
`C_Spell.ini` source107、V.16、87列、18135行，表SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
原列号从1开始；始终用原 `client_id/client_key`，不用SQLite自增id。

复用[B06当前技能布局](skill-combat-data.md)、[B07输入调度与动态传递](ordinary-skill-inputs.md)
及[B11模型尺寸](../scene/model-bounds-catalog-20261009.md)同哈希raw。
这些历史报告保留当批覆盖边界；本报告补齐B07列出的下一入口。

## 实际调度对象与虚槽

调用链不是由函数名或相邻虚表猜测得到：

```text
普通目标输入 1403DB050
  -> (global 141749DB8 + 24).virtual104
  -> 140454DB0
  -> local-player.actor+2768 的 action-manager.virtual232
  -> 1404783C0
  -> local-player.actor+80 的 1404EBA60
  -> 1403C1950(actual self actor, actual target actor, minimum, maximum, field39)
```

global `141749DB8` 的123处完整xref中，初始化写入 `14032503E` 属于
`140324F30`（完整75行），值来自 `a1[2]`。
该对象构造器 `140315520`（完整48行）在子对象+24写入vptr `1414B3C98`；
实际slot104位于 `1414B3D00`，目标是 `140454DB0`（完整41行）。
它按技能ID经GameData虚槽832取得当前技能定义，并按目标ID查询实体。
目标有特定类型/模板flag时另走slot376；普通路径走slot232，不能推广至所有对象。

`1403E1CE0`（完整19行）取得本地玩家，fallback全局 `14174C830` 的写入
由 `1403DEDC0` 生命周期代码确认来自 `1403B9140(new 0xF40)`。
玩家构造器707行中+2768唯一命中窗口确认该成员来自 `1404EECC0(new 0x10)`；
该构造器完整6行写vptr `1414CC6C8`。
实际slot232位于 `1414CC7B0`，指向 `1404783C0`（完整10行），再取实际玩家+80进入
`1404EBA60`（完整383行）。本批没有把只读到190/264行的生命周期页或构造器命中窗口称为全函数。

`1404783C0` 的反编译把技能定义指针暂写成int，且出现未初始化整数寄存器占位；
完整汇编与下游函数共同确定其转交模板指针和目标ID。没有照反编译错误原型截断指针。

## 原列40到实际距离比较

当前 `1404EBA60` 的相关路径有前置状态门控，
只有本地玩家+80的virtual392返回非零时才进入以下模板模式4..6的距离分支。
该predicate在本报告保留未命名；其为零会跳过这次输入距离检查。
因此这里证明当前输入消费者与几何，**不证明所有状态下客户端强制校验，亦不证明官服接受规则**。

关键实参已由汇编核对：

| VA | 当前操作 |
| --- | --- |
| `1404EBCE9` | 属性helper `1404CEF30` selector11，以原列75共享键取得整数修正；内部聚合规则另待恢复。 |
| `1404EBCF1` | `movss xmm7,[skill+198h]`，即原列40→float32+408。 |
| `1404EBD7E` | 特定键条目允许时，以效果slot14的float+104覆盖原值；未找到效果时修正项处理另有分支。 |
| `1404EBD91` | 另一分支加键条目float+32。 |
| `1404EBD97..1404EBDA3` | float32整数修正+上述值，再减常量float32 `0.1`；常量bits `3DCCCCCD`。 |
| `1404EBDE9` | 目标组件+209非零时乘float32 `0.8`，bits `3F4CCCCD`；该组件predicate业务名未恢复。 |
| `1404EBE1C` | 原列39→DWORD+404，特定条目可用效果slot8的+100覆盖。 |
| `1404EBEAF/EB2` | 最大值送xmm3，最小值送xmm2。 |
| `1404EBEBB` | 调用 `1403C1950`，当前target actor作为第二参数；第五实参为上述原列39/覆盖值。 |

最小值默认0。源码保留了调用 `14022A340` 后取Parameter85的支路，
但本样本 `14022A340` 的完整反编译及完整汇编均为**恒返回0**，所以这条直接调用路径中不启用该支路。
当前规范库Parameter85=2（source_row55），不把未启用的值当作普通技能最小距离，也不把原列41当最小距离。

`1403C1950` 完整23行及完整汇编确认：

```text
selfXY   = self.actionManager.virtual40()
targetXY = target.coordinate()
distance = float32(sqrt(float32(dx*dx + dy*dy)))
edge = float32(distance - target.virtual200())
if field39 == 0:
    edge = float32(edge - self.virtual200())
edge = fmaxf(edge, 0)
if edge > maximum:
    return 2
return minimum > edge ? 1 : 0
```

只读XY，不读Z。等于最大/最小阈值时分别不判过远/过近。
调用者在此路径只拒绝返回2；不能把返回1自动提升为此调用者的拒绝规则。
模式5另调用 `1403C1A30`，本批没有展开，不把本helper通用于地面技能或AOE。

caster action-manager实际slot40由同一vptr确定是 `140477E30`（完整16行），
它取得实际本地玩家并复制其坐标。
`1403EC620`（完整7行）由actor+32组件调用 `14047A150`（完整4行），
返回组件+428坐标；缺组件时使用静态fallback。
target虚槽200在B11当前biology vptr `1414C7AE8` 中已绑定为 `1403EC3A0`，
实际返回模型+52，来源为当前BoundInfo原列8；这次比较增加了该尺寸参与当前客户端距离的直接证据。
V15 Hunt/Return自己的范围公式仍是独立候选，不能由客户端输入几何证明服务端公式相同。

## 规范资料与最小接入

`ClientSkillCatalog`继续经既有 `ClientResourceCatalog` 直接读同一SQLite，
在既有 `PlayerSkillDefinition` 末尾追加可空 `SkillTargetingDefinition`：

- 原列33保留 `SourceTargetMode`，按当前解析器把7/8归一为4/5；其余值保真。
- 原列40保存 `BaseMaximumRange`，明确是模板输入，尚未应用上述效果与整数修正。
- 原列41保存中性 `Field41`，不命名为AOE半径、最小距离或伤害。
- 两float的精确空串记录native0及WasEmpty；原key/row/table/version/SHA/resourceHash与87列原值一并保留。
- 非uint32模式、非有限/负最大距离、非有限Field41逐列诊断，仅省略该技能的typed目标输入。
  学习定义、初始登记、中文覆盖与原始规范资料保留；中性Field41的有限负数仍保真。

严格解析是本地资料策略，不宣称复刻当前CRT的所有数字前缀、符号或非法文本行为。
未知模式虽保留，并不因此获得C59811处理器。
`SkillAuditReport`展示新增输入和诊断；报告是查询结果，不能替代SQLite作为运行资料源。

| 当前client_id | source_row | 原列33 | 原列39 | 基础最大距离40 | 未命名41 |
| --- | ---: | ---: | ---: | ---: | --- |
| 51501 | 9500 | 4 | 0 | 6 | 空 |
| 51502 | 9501 | 4 | 0 | 2 | 5 |
| 58018 | 14869 | 4 | 0 | 4 | 空 |
| 58076 | 14927 | 4 | 0 | 30 | 空 |
| 62005 | 17796 | 1 | 0 | 空→0 | 空 |
| 62006 | 17797 | 1 | 0 | 空→0 | 空 |

全18135行原列40按当前finite/nonnegative/float32值域审计为0..300，没有问题行；
全量数字值域核查不等于所有技能的业务可执行性证明。
普通伤害系数WORD+516..528、C_SpellFormula实际消费、当前最终属性与技能成功提交仍缺证据。
现有普通C59811处理器继续原生拒绝；本批不把旧2.5距离补偿或旧伤害切片移入当前协议。

## 验证与证据目录

新增目标输入测试覆盖原列邻字段诱饵、7/8归一、空与非空0、uint32/float32边界、
中性负数、NaN/Infinity/溢出及逐列诊断，验证坏目标输入不删除已学习定义，
初始登记和readonly数据库哈希保持。统一检查与规范库实际查询结果见B12最终验证索引。

新raw：`work/exports/18.0.1.58_21b311448cd9/ordinary-skill-runtime-20261009/`。
`current-source-context.json`为readonly来源/字典/选定行和数值审计；
`evidence-index.json`登记全部实际查询、函数页覆盖、响应状态和SHA-256。
从构造器/虚表到目标helper的查询与常量/实参完整汇编均保留。
不能将局部context查询的匹配窗口宣称为完整函数，也不由未匹配列41认定它没有其他消费者。
