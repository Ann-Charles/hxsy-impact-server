# V15 ZoneServer：施法距离与范围目标代码

日期：2026-10-08。状态：下述旧端函数的距离比较、圆形候选枚举和过滤调用已由
IDA MCP 只读代码核实；完整状态/阵营矩阵、视线遮挡和当前 Impact 对应规则待验证。
本轮没有修改 IDB、类型、名称或服务端代码，没有保存/关闭数据库，也未执行包内程序。

## 样本和证据边界

模块：V15 参考包中的 Linux x86-64 ELF `ZoneServer`。当前 IDA 输入为
`work/database/v15-zoneserver_363784bd6787/ZoneServer`，完整 SHA-256：

```text
363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f
```

镜像基址`0x400000`。本文地址均为该样本 IDA VA；相对地址为 VA 减`0x400000`。
参考包 SHA-256 为`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
作者所称 V15 构建号尚未包内独证；旧端配置是否经过修改也未确认。

本轮依根任务指定，先执行`uv run --frozen task ida:check -- --port 13338`，
握手通过，再用`ida:read -- <job.json> --port 13338`访问
`http://127.0.0.1:13338/mcp`。`symbols.json`和后续 MCP 只读输出核对模块、基址和输入哈希。
没有调用可能连接其他数据库的内置绑定工具。

原始 job、反编译及汇编摘录都保存在
`work/exports/v15-server_ff7e039fe330/combat-code/range/`。
初次大函数反编译分页截断；后续尾页反编译失败，失败响应同样保留。
尾部筛选结论使用 MCP `py_eval`读取当前指令、虚表项和常量补证，
没有用不完整反编译稿补造缺失代码。

当前研究目标版本仍为 Impact `18.0.1.58`，`game.bin` SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
**本文确定的是旧端实现，未据此确认或修改当前算法、字段字典与协议。**

## 关键函数与已核实职责

| VA | 函数 | 实际证据 |
| --- | --- | --- |
| `0xAB8980` | `CSpellToLife::CastTest` | 公共校验→目标关系→移动效果特殊分支→最小/最大施法距离 |
| `0xABD570` | `CSpellToLocation::CastTest` | 公共校验→移动效果特殊分支→对指定坐标做距离检查 |
| `0xA2DDA0` | `IGameObj::HowClose` | XY距离平方与两个浮点界限比较，返回0/1/2 |
| `0xABF860` | `CSpellToNearby::GetNearByVictimFirst` | 圆形空间候选枚举→关系筛选→选第一个合格对象 |
| `0xAC0690` | `CSpellToNearby::HitTest` | 公共HitTest后检查已选对象状态，必要时重选；空目标路径可成功返回 |
| `0xAB9FE0` | `CSpellToLife::HitTest` | 同地图确认；零半径单目标，正半径围绕目标枚举，再做关系/状态/浮空过滤 |
| `0xABE770` | `CSpellToLocation::HitTest` | 按坐标调用地图候选查询，然后关系/状态/浮空过滤 |
| `0x45F540` | `CEffectFactory::CanCastTarget` | 非空、NPC类别排除、技能family与敌我/队伍/自目标等判定 |
| `0xA9A720` | `ISpell::CheckHitLifeFloat` | 浮空状态、当前高度、PVP与剩余浮空时间条件；不是命中概率 |
| `0x573CA0` | `CPlayerFactory::LifeEntityCanDo` | 转交实体状态控制器`CanDo`；本轮未展开完整状态规则 |

`CSpellFactory::CastToLife@0x5EFE40`确实按`TargetType`路由到多个实现；
例如6调用Sector，10/23调用Chain，11调用Annulus，13调用AnnulusFly，
17调用LifeCross。这里证明分派关系，不证明这些名字所指几何的完整计算。
本轮优先完成单目标距离和一类圆形候选枚举，没有宣称已还原所有形状。

## 已确认：最小和最大施法距离分开

`HowClose@0xA2DDA0`反编译很短，代码只读取双方坐标的X/Y。
实体坐标来源偏移`+0xF0/+0xF4`，没有在这个函数读取Z。
在有限、正常非负输入下可表达为：

```text
d2 = (target.x - caster.x)^2 + (target.y - caster.y)^2
if d2 > maxRange^2: return 2
if d2 < minRange^2: return 1
return 0
```

依据为`0xA2DDCA`的平方和、`0xA2DDD1`的最大界限比较及
`0xA2DDE1`的最小界限比较。等于正常最小/最大边界时都落入0。
调用方在`0xAB8B2F/0xAB8B38`及`0xABD64C/0xABD655`分别比较返回1/2，
拒绝过近或过远，其余路径通过。游戏单位不能直接称为米。

### 对实体施法的最大界限包含双方尺寸

`CSpellToLife::CastTest`先调用公共`ISpell::CastTest`，缺目标时拒绝，
并调用`CanCastTarget`确认关系。相关代码还包含玩家可见性虚调用和目标为自身的分支，
完整可见性条件未在本轮展开。

普通有射程分支在`0xAB8AB0–0xAB8B2A`实际汇编构造：

```text
minRange = SpellData.CastMinRange
maxRange = SpellData.CastRange
         + caster.GetSize()
         + target.GetSize()
         + 2.5
         + GetSpellGroupData(caster, kind=11, SpellGroup)
HowClose(caster, target.coord, minRange, maxRange)
```

这是原代码计算顺序的数学整理；单精度加法、转双精度后的补偿、最终转回float的舍入顺序
仍以汇编为准。关键证据：

- `0xAB8ABF`读取`SpellData+0x54`；两次虚调用`+0x30`在
  `0xAB8ACD/0xAB8AE3`，与射程相加。
- `0xAB8B02`读取双精度常量`0x11392B0`，MCP读字节确认值为2.5。
- `0xAB8B1D`将`SpellData+0x58`送入`xmm0`，合成的最大界限送入`xmm1`；
  `0xAB8B2A`调用`HowClose`。部分反编译变量/参数名错置，本文按寄存器与被调函数代码确定顺序。
- 角色和生物虚表的`+0x30`分别实际指向`CCharacter::GetSize@0x9C4950`、
  `CBiology::GetSize@0x94ABB0`。生物getter读取实体`+0x850`的float；
  角色getter在无代理/特殊尺寸时返回1.5。实体尺寸不是固定给所有对象同一个数。

当`CastRange<=0`时普通分支拒绝，但存在更早的`MoveEffect.CommandsMove`非空分支，
执行移动命令后直接通过。不能把普通射程公式强行套入所有位移技能。

### 对坐标施法的界限少一个目标尺寸

`CSpellToLocation::CastTest@0xABD570`对技能坐标检查：

```text
minRange = SpellData.CastMinRange
maxRange = SpellData.CastRange + caster.GetSize() + 2.5
         + short(GetSpellGroupData(caster, kind=11, SpellGroup))
```

依据`0xABD5FC`的16位符号扩展、`0xABD60D`的尺寸getter、
`0xABD62C`的2.5补偿及`0xABD647`的`HowClose`调用。
同样有移动效果提前通过分支。
因此这版端区分“指向实体的施法距离”和“指向地面的施法距离”，
并且**施法距离CastRange与命中范围Radius是不同字段、不同流程**。

## 已确认：圆形范围通过空间候选后再筛选

### Nearby 的候选几何

`GetNearByVictimFirst@0xABF860`在`0xABF89A`取得技能组kind12修正，
`0xABF8C0`与技能`Radius`相加，得到本轮变量`AttackRadius`。
先清除旧候选链；非正半径转入空列表结束路径。

候选来源是当前技能`Coord`和`NodePtr`，不是全服扫描。
代码按X/Y上下界计算网格索引并夹在节点边界内；`0xABF9A2/0xABF9CA`等处按8单位划格，
网格中心带4的偏移，另有`5.6568542`界限值参与整格/逐对象分支。
这些数值表明存在网格加速，不能把5.6568542解释为技能伤害半径。

在部分边界网格逐对象检查，`0xABFCB5–0xABFCE9`的条件明确为：

```text
(AttackRadius + candidate.GetSize())^2 > dx^2 + dy^2
```

通过才插入候选链；这一分支的精确边界是严格小于合成半径。
另有整格批量纳入候选的分支和第二套对象网格。本轮没有逐项确认网格成员类别，
也没有把整格快捷条件数学化为完整可复制索引算法。

这已证明“范围不是简单把目标中心点与Radius比较”：至少边界分支包含对象尺寸。
最小实现可以先用全地图对象的同一圆形判据验证，再加入自己的空间索引；
不能把旧端某格子的容器指针布局直接移植到C#。

### Nearby 选第一个合格者，不保证最近

后段反编译失败，汇编补证在`exact-filter-tail.json`：

1. `0xAC04B4–0xAC04CD`遍历链，跳过空指针，并要求对象类型`IsA() & 3 == 3`。
2. `0xAC04F3`将caster、candidate、`FamilyType`、64位`OpFlag`与是否攻击送入`CanCastTarget`。
3. 首个通过者在`0xAC04FC/0xAC0509`保存实体ID，在`0xAC0513`写入技能`Victim`。
   随后清空临时候选链并返回1。
4. 无合格者在`0xAC060D–0xAC061D`清空候选和Victim，返回0。

所读代码没有按距离排序，所以不能把函数名字中的“NearBy/First”解释成“选最近敌人”。
结果由候选链遍历次序决定；网格插入/更新顺序可能影响选择，仍需进一步确认。

`CSpellToNearby::HitTest@0xAC0690`在有Victim时执行`LifeEntityCanDo(action=0)`；
没有Victim时可以重新调用上述选择。查无目标路径记录
“No victim be found as casting nearby spell”，但仍返回1。
`CastTest@0xAC0740`也在公共校验成功后，即便选择失败提示1469，仍返回成功。
因此**技能流程成功不等于已经选出或命中对象**。

### 以实体为中心的范围在命中阶段重新检查

`CSpellToLife::HitTest@0xAB9FE0`首先调用公共HitTest，目标为空则失败；
`0xABA02C`要求目标`Node.Ptr`等于技能`NodePtr.Ptr`。

- `0xABA0DF–0xABA105`计算`Radius + GetSpellGroupData(kind=12)`。
- 非正半径在`0xABAE1C`只对主目标做`CanCastTarget`，通过则加入目标链；
  函数返回值可以为1但目标链仍为空。
- 正半径围绕**主目标坐标**枚举，`0xABA4B3–0xABA4E7`同样使用目标尺寸修正的圆形距离。
- 后段在`0xABAD38`过滤关系，再在`0xABAD8C`过滤`LifeEntityCanDo(action=0)`，
  `0xABADA3`执行浮空兼容性检查；失败者会置空并从链移除。

`Location::HitTest@0xABE770`按技能坐标调节点虚方法取候选，然后有相同的
关系`0xABE905`、状态`0xABE9F1`及浮空`0xABEA09`过滤。
其虚调用的完整范围参数、`FamilyType==-90`特殊分支及节点几何暂未全部展开。

## 已确认：敌我关系与状态属于独立过滤

### CanCastTarget 的关系分支

`0x45F58F`首先要求caster/victim非空，并拒绝victim虚槽`+0x130`为true。
角色/生物实际虚表中该槽都指向`ILifeEntity::IsNPC@0x94AB30`；
该函数代码调用`+0x330`分类方法，比较结果是否等于3。
**这个检查是旧端NPC类别检查，不能误写成“检查目标死亡”。**

对虚调用的实际表项读取还确认了：

| 虚槽 | 生物实现VA | 角色实现VA | 表项对应 |
| --- | --- | --- | --- |
| `+0x110` | `0x93CE00` | `0x9DAF90` | `IsMyEnemy` |
| `+0x118` | `0x93CC60` | `0x9D1EF0` | `IsMyFriend` |
| `+0x120` | `0x94AB90` | `0x9C43C0` | `IsMyTeam` |
| `+0x128` | `0x94ABA0` | `0x9C4D10` | `IsPetFriend` |

`CanCastTarget`调用和比较代码对应：family -99走Enemy，-98走Friend；
-97/-96带Team及PetFriend判断，-96还有目标等于自身的路径；
-95/-94按攻击/非攻击选择Enemy或Friend；-93直接比较实体ID；-92有伴侣成员判断。
默认分支继续检查OpFlag、玩家/PVP和对象类型，不能用一个`Hostile=true`替代全部规则。

本轮范围研究只证明分派到这些实际实现，未将family值映射到当前Impact原表列。
后续[B04目标关系](v15-target-relation-reconstruction.md)补读普通Enemy/Friend、阵营矩阵和Team/PetFriend，
完整PVP工厂仍有边界。
相关反编译把OpFlag部分显示成int，实际调用汇编从`SpellData+0x18`读取QWORD，
应保留64位标志，不因伪代码类型错误截断高位。
B04完整汇编校正了本入口的额外分支：`45F725 test r13d,80000000h`只测试u64中的bit31，
配合IsInPVP及目标玩家/宠物类型；family -93直接比较ID返回，绕过此分支。
不能把该测试误作u64符号位bit63，也不能把所有family共用一个最终门控。

### 状态、浮空不是概率命中

`LifeEntityCanDo@0x573CA0`实际转交实体`+0x110`状态控制器的`CanDo`。
上述范围HitTest传action=0。本轮没有展开控制器，因此确认“有状态门控”，
尚未独立证实其与HP、死亡、无敌等状态的完整关系。

`CheckHitLifeFloat@0xA9A720`读取技能标志、目标字段、双方`IsFloating`和高度；
有5.2高度界限、PVP与剩余浮空时间1.0的条件，并可提示4370和清标志bit7。
它没有在所读函数执行随机命中率计算；名字里的Hit不能作为概率算法证据。
对应的随机命中、闪避、格挡和实际伤害需要另外追到效果执行链。

## 未确认的部分与接入顺序

所读距离、候选和过滤环节没有看到明确的射线/墙体遮挡查询，但其公共校验、节点虚调用、
移动效果和其他形状仍未全部展开，**不能据此宣称所有技能无视墙体**。
也不能将XY距离函数理解为没有高度限制：浮空状态另有独立门控。

可复用的实现结构是：

1. 区分施法距离、候选范围和最终状态/关系过滤，分别保留策略与拒绝原因。
2. 单目标和地面技能分开计算距离；中心点距离与实体尺寸明确区分。
3. 先在当前规范资料接口中识别字段，查当前Impact消费者/官服实测后再填入规则。
   旧端的2.5、1.5、5.2、网格8和family枚举暂不能声称是当前官服值。
4. 范围测试覆盖边界、体积不同对象、目标跨地图/死亡、无合格目标、浮空差异、
   候选次序和同一对象去重；施法成功与有受击对象分别记录。
5. 副本所需Sector/Annulus/Chain等特殊几何及完整LOS另列验证任务，
   不按函数名直接把所有技能都降为圆形范围。

本轮没有实现这些规则。野怪数据和版本差异见
[V15野外资料对照](v15-wild-monsters-reference.md)；Impact实体协议仍以
[场景生物协议](../../snapshots/20261016/protocols/scene-entities.md)与
[当前目标关系研究](../../implementation/scene/scene-target-relations.md)为准。
