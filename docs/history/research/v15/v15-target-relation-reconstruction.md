# V15技能目标与敌我关系还原（B04）

日期：2026-10-08。本批闭合`CanCastTarget`分派、阵营矩阵、普通角色/生物敌我资格，
以及队伍和宠物友方辅助入口。完整PVP模式、特殊地图工厂与当前Impact字段映射仍分开登记。
本批没有改业务实现、数据库、客户端或IDA数据库。

## 样本与验证

- 参考包SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：ELF64 x64 `ZoneServer`，SHA-256：
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，imagebase `0x400000`。
- 先执行`uv run --frozen task ida:check -- --port 13338`，再用同显式MCP端点读取模块、哈希和基址。
  所有VA均属于该样本，RVA=VA−`0x400000`，不能应用到Impact PE。
- 原始证据：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-04/target-relations/`。
  批次中另一分项握手超时后暂停新增查询；根节点重新预检成功才继续，并错开各分项查询窗口。
  没有改用UI、直接读IDB或切换数据库。

当前Impact游戏SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
先以SQLite只读模式查规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`，
来源、布局、310个字段字典条目及schema保存为`current-relation-metadata.json`。

| 当前来源 | 版本 / 列数 | 原始来源SHA-256 |
| --- | --- | --- |
| `C_Biology.ini` | V.11 / 71 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| `C_Enchant.ini` | V.3 / 63 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| `C_Node.ini` | V.23 / 89 | `918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7` |
| `C_Spell.ini` | V.16 / 87 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |

## 消费者索引

| 入口 | VA / RVA | 覆盖与用途 |
| --- | --- | --- |
| `CEffectFactory::CanCastTarget` | `0x45F540 / 0x5F540` | 完整139行反编译、167条汇编；以汇编校正原型与OpFlag位宽 |
| `ILifeEntity::IsAlignmentEnemy` | `0xA33580 / 0x633580` | 完整9行反编译、17条汇编；15×15矩阵访问 |
| `CCharacter::GetAlignment` | `0x9C4040 / 0x5C4040` | 固定返回1 |
| `CBiology::GetAlignment` | `0x94AD30 / 0x54AD30` | 读取实体`+0x7D0`的signed short，再返回为unsigned int |
| `CBiology::IsMyEnemy / IsMyFriend` | `0x93CE00 / 0x53CE00`、`0x93CC60 / 0x53CC60` | 完整反编译与126/101条汇编，包括Familyfield返回方向补证 |
| `CCharacter::IsMyEnemy / IsMyFriend` | `0x9DAF90 / 0x5DAF90`、`0x9D1EF0 / 0x5D1EF0` | 完整分页反编译426/234行；普通入口状态检查限定汇编窗口 |
| `CCharacter::IsMyTeam` | `0x9C43C0 / 0x5C43C0` | 反编译失败保留；完整116条汇编还原普通成员与type1099主人分支 |
| `CCharacter::IsPetFriend` | `0x9C4D10 / 0x5C4D10` | 完整61行反编译、91条汇编；竞技场尾部校正 |
| `CBiology::IsMyTeam / IsPetFriend` | `0x94AB90 / 0x54AB90`、`0x94ABA0 / 0x54ABA0` | 两入口固定false |
| `CCharacter::IsInPVP` | `0xA201B0 / 0x6201B0` | `+0x17CC != -1`或`IsInPVPNode`；后者内部本批未展开 |
| `CNode::IsSafePoint` | `0xA4BE00 / 0x64BE00` | 转交节点模板`IsSafePoint@A599D0`；模板几何未展开 |

实际角色虚表符号`_ZTVN5lapis10CCharacterE`位于`0x112FC60`，address point为符号+16；
生物虚表位于`0x11212A0`，同样+16。实际槽`+0x110/118/120/128`依次为Enemy/Friend/Team/PetFriend，
`+0x130`为`ILifeEntity::IsNPC@94AB30`，`+0x138`为矩阵helper，`+0x330`为GetAlignment。
`+0xC0`实际为IsInPVP，不能只据布尔返回就猜成死亡或隐身检查。

`relation-virtual-slots.json`曾探测错误候选地址`0x112F7D0`；该角色探测结果弃用，
只用`actual-character-vslots-alignment-table.json`的精确符号地址。失败探测原样保留，不当业务证据。

## 已确认：技能family分派和额外门控

实际符号原型为`CanCastTarget(ILifeEntity*, ILifeEntity*, short, unsigned long long, bool, bool)`，
含隐式this。SysV调用中family来自CX，OpFlag来自R8，offensive来自R9，retErr来自栈。
反编译曾误列额外参数并将OpFlag显示为int；以下按完整汇编还原。

前置条件要求caster、victim非空，且victim的IsNPC返回false。
已读`IsNPC`基于GetAlignment是否为3，不能当作死亡检查，也不能与当前资料category直接等同。

| signed short family | 普通关系条件 | 失败通知ID（retErr为true时） |
| --- | --- | --- |
| -99 | caster.IsMyEnemy(victim) | 1457 |
| -98 | caster.IsMyFriend(victim) | 1458 |
| -97 | Team或PetFriend；offensive为false还必须Friend | 1462或1458 |
| -96 | Team、指针自身或PetFriend；offensive为false还必须Friend | 1462或1458 |
| -95、-94 | offensive为true用Enemy，否则Friend；两family在此同一分支 | 1457或1458 |
| -93 | 双方实体ID（`+0x38`）相等，直接返回 | 本入口未发该通知 |
| -92 | caster type7、`+0x1E88`伴侣对象存在，且IsMember(victimID)>0 | 6360 |
| 其他 | 不在此施加上述family关系条件 | 继续额外门控 |

除-93直接返回以外，关系通过者还经过公共额外门控：

```text
if (opFlag & 0x80000000) != 0
   and caster.IsA() == 7
   and caster.IsInPVP():
    if victim.IsA() == 7 or (victim.IsA() & 0x40B) == 0x40B:
        return false
return true
```

关键汇编`45F725 test r13d,80000000h`测试的是**64位OpFlag的bit31**，并非bit63，
也不是整个u64按signed负数判断。OpFlag仍应完整保留64位，其余消费者可能读取其他位。
-93绕过这项额外门控，不能把它简化成所有技能统一禁止某类对象。
本入口通知的error code为-105；委托的IsMyEnemy自身还可能发PVP通知，
所以retErr=false不保证整个委托链完全无副作用。

这个helper不处理范围、概率命中、伤害或HP写回；那些层继续见[技能范围](v15-spell-range-code.md)。
它委托的Enemy含部分运行状态检查，不能推导所有状态已在这里统一解决。

## 已确认：15×15阵营矩阵与数值边界

`AlignmentEnemyTable@0x1673BA0`实际类型为`bool[15][15]`，大小225字节。
MCP读取225字节并离线按行解析，以下为样本中的非零列：

| 自身alignment行 | 敌方alignment列 |
| --- | --- |
| 0 | 无 |
| 1 | 2、5、6 |
| 2 | 1、7、8、9、10、11 |
| 3 | 无 |
| 4 | 5、6 |
| 5 | 1、4、6、7、8、9、10、11 |
| 6 | 1、4、5、6、7、8、9、10、11 |
| 7 | 2、5、6、8、9 |
| 8 | 2、5、6、7、9 |
| 9 | 2、5、6、7、8 |
| 10 | 2、5、6、11 |
| 11 | 2、5、6、10 |
| 12 | 13、14 |
| 13 | 12、14 |
| 14 | 12、13 |

helper只接受目标alignment1..14，其他返回false；自身alignment通过虚槽读取，
以`row*15+target`寻址，本体没有再检查自身row合法性。
因此行0/列0虽有字节，列0不会被helper视为敌方；负signed short自身转为u32的无效状态也未受本体保护。
矩阵的直接xref只发现本helper读取，不据此声称已排除一切间接写入或运行初始化。
除角色固定行1、NPC判定3以外，本批没有给所有旧枚举数值命名，也未将矩阵标成当前Impact规则。

## 已确认：普通生物Enemy与Friend不能统一求反

`CBiology::IsMyEnemy`按顺序：

1. 同实体ID、目标IsNPC、**自身节点**IsPeaceful、目标type9227，均返回false。
2. 自身AI的IsBewitch为true时，目标type11、定义`+0x688`存在、
   定义AI指针`+0x310`的byte`+0x59` bit2置位，会返回false。
3. 自身或目标byte`+0x102` bit0置位返回false；
   目标`+0x104` bit0/bit5、`+0x103` bit6亦拒绝。
   目标type7且signed byte`+0x1332 > 0`拒绝。
4. 自身节点Colosseum、Battlefield、Familyfield依次委托对应工厂CheckIsEnemy。
   工厂返回的是“已处理”，结果另通过bool引用传回；未处理才回落矩阵。
5. 普通地图最终调用自身IsAlignmentEnemy(target.GetAlignment())。

`CBiology::IsMyFriend`同ID或type9227立即true；type11且alignment3亦true；
type11定义word`+0x30==5`或**目标节点**IsPeaceful为true时true。
普通地图其余对象返回矩阵判定的取反。它没有把Enemy上述运行状态资格逐个求反；
“不可攻击”不能自动解释为“可治疗”，最终动作仍需要自己的状态/技能过滤。

特殊工厂的返回契约由完整汇编补证：Colosseum/Battlefield已处理时，Enemy返回outEnemy，
Friend返回`outEnemy ^ 1`；Familyfield却不同：

```text
if Familyfield.CheckIsEnemy(..., outEnemy) handled:
    Enemy:  outEnemy ? node.IsSafePoint(self.x,self.y) : false
    Friend: outEnemy ? true : node.IsSafePoint(self.x,self.y)
```

`93CFE9–93D00E`与`93CD99–93CDBE`明确了返回方向与XY实参。
不能凭IsSafePoint名字改写成看似更自然的`!safe`，也不能将Friend这里自动改成`!Enemy`。
Node helper只转交模板几何，模板`A599D0`及各工厂内部如何给outEnemy赋值留下一批验证。

## 已确认：普通角色状态、宠物和地图分支

角色Enemy入口首先拒绝同ID、目标AI`+0x139`非零、任一方IsNPC、
**自身**type9227、目标byte`+0x102` bit0，以及目标`+0x104` bit0/bit5、**目标节点**IsPeaceful。
随后若自身`+0x104` bit6且目标type7，或目标同byte bit6置位，直接true。
这个true在后续目标type7的signed byte`+0x1332 > 0`拒绝之前，不能重排为统一前置过滤。

普通怪物分支针对type11/4107：目标int`+0x138 != -1`或alignment3返回false。
若自身节点不属于Territory/Colosseum/Battlefield/Familyfield/BattleRoyale，
最终用角色固定alignment1查矩阵，正常敌方列为2/5/6。
其余非玩家、非这两类且非选定宠物类型，则查询角色FightingCandidateInfo指针树，
不能无条件沿用普通怪物矩阵路径。

角色Friend开头对任一方NPC、同ID、目标type9227或目标和平节点立即true。
宠物类type mask满足`IsA() & 0x40B == 0x40B`且owner存在时，有独立主人分支；
自己的owner为true，其他owner进入PVP/地图/模式分支，发生在后面的目标`+0x104` bit6检查之前。
普通非宠物对象的该bit置位才返回false。
普通怪物type11/4107、`+0x138 == -1`且非NPC，在所选普通地图回落`!IsAlignmentEnemy`；
其他类型、`+0x138 != -1`或alignment3在该分支返回true。

已取得两函数全部分页，特殊地图、玩家/宠物PVP分支会调用camp side、
PK对象、开关57/65、IsPVPServer、PVPCheck、角色mode word`+0x2200`等。
本批只记录其存在和调用点，未逐个恢复PVPCheck、地图工厂、模式含义及通知语义，
不宣称完整PVP业务已闭合。Friend普通回落也没有完全复刻Enemy的死亡/AI/状态检查。

## 已确认：队伍成员与PetFriend是两个不同契约

角色IsMyTeam首先要求自身team指针`+0x448`存在；普通有效目标按成员虚槽`+0x28`返回的ID，
与目标实体`+0x38`比较。它没有在最开始把自身直接true，自身是否命中取决于成员记录。
对type1099的特殊分支先要求owner指针`+0x878`存在，再通过owner ID`+0x880`重查全Zone角色：

- 重查成功但与保存指针不一致时，记录日志后false，不能静默接受陈旧owner。
- 重查成功且指针相同，成员ID等于宠物ID或ownerID都可true。
- 重查未找到时回到普通成员ID比较，只可能按宠物自己的ID命中。

完整116条汇编中，非空team下的nullptr目标会落到普通比较并解引用，
不能把这个函数描述成对任意空输入安全返回false；上层CanCastTarget已要求非空。

角色PetFriend拒绝任一方NPC、同ID，并只接受type1291或1099且满足`0x40B`mask。
owner指针存在且等于自身则true，否则队伍成员ID等于ownerID则true。
未命中后的竞技场分支虽调用双方camp getter，`9C4E55`实际直接跳false，
没有比较两次getter结果；不能由反编译调用名字补出“同阵营宠物友方”规则。
生物Team/PetFriend两辅助入口固定false，不能替换成自己的生物编队推测。

## Impact适配与本地差异

当前`LocalSceneInteraction.cs`根据同版本C_Biology列11取type，
type2/5给运行flags `0x80000003`、type3给`0x80000002`，并从bit0提供攻击光标资格。
这有当前包/官服出生数据与当前客户端消费者证据，详见[当前目标关系](../../implementation/scene/scene-target-relations.md)。
它没有本批服务器完整Enemy/Friend、队伍、owner、阵营矩阵和地图策略状态。
**光标正常仍不能计作攻击/治疗关系已经实现。**

当前C_Biology列7 category与列11 runtime type不同；列12静态flags与S36124的运行flags也不同。
不能把V15alignment枚举直接塞进这些已知字段，或用旧矩阵改变当前协议载荷。
本批未查询当前13336，未新增当前字段字典confirmed项、RMI定义或实机结果。

可复用的本地设计候选：定义/运行状态/地图/owner与team分别建模，
以行动者和目标共同计算Enemy/Friend/Team/PetFriend；技能family与额外OpFlag约束再消费这些结果，
状态/距离/命中仍分别处理。当前字段未知时明确拒绝或记录缺口，别由对象名称硬编码规则。
无效输入及旧端异常路径在C#中可先校验，但要标注这是本地健壮性处理，而非V15原有保护。

后续入口：当前13336的完整目标关系消费者及alignment来源；V15 PVPCheck、IsInPVPNode、
各特殊地图CheckIsEnemy/GetCampSide、CNodeTemplate::IsSafePoint@A599D0，
以及FightingCandidateInfo树的增删消费者。当前地图、职业、技能与消息仍通过规范资料接口映射。

## 原始证据索引

- `initial-job.json`：健康/样本身份、符号、CanCastTarget与角色/生物敌我入口。
- `relation-gates-job.json`：CanCastTarget两页完整汇编、角色Enemy/Friend中页、矩阵helper；
  `relation-virtual-slots.json`的错误角色候选已明确弃用。
- `relation-completion-job.json`：角色Enemy尾页、GetAlignment、精确虚表及225字节矩阵、Team失败反编译、PetFriend。
- `relation-asm-closure-job.json`：生物Enemy/Friend、角色Team/PetFriend完整汇编，普通角色限定窗口、IsInPVP槽与矩阵xref。
- `relation-helper-job.json`：IsInPVP与Node安全点转交入口。

上述MCP正文没有`_meta.ida_mcp.output_truncated`；角色分页与完整汇编均核对done游标。
原始失败`character-is-my-team.json`已由同端点完整汇编补证。
角色限定窗口并不代表完整PVP汇编覆盖，已按本批确认范围标注。
独立离线复核记录见`offline-review.json`，核对参数/bit31、自目标绕过、矩阵逐行、
Familyfield返回方向、队伍主人和PetFriend尾部，未发现需修正的误读；未新增IDA访问。
统一工程检查由[B04进度](../../records/project/server-reconstruction-progress.md)汇总，
格式/回归通过不代表本批算法已接入或当前目标关系已实机验收。
