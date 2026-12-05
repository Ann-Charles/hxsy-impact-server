# V15普通出生位置与巡逻策略（B08）

日期：2026-10-09。本批只读研究ZoneServer，以出生坐标、AI锚点和巡逻目标三个不同状态为边界。
**已确认：普通出生先采样并验证真实位置，再保存本次出生锚点；普通游走随机选目标并夹在锚点附近。**
普通巡逻则按运行cursor选点，所读完整SetNewGoalPatrol中没有random调用；
首次绑定cursor和启动状态尚未闭合，不能把“必先走路线首点”当作旧端规则。
旧端的生成点最大数量、初始启用和普通死亡补充计划仍有外部服务消费者缺口。
本批没有修改C#源码、资料库、运行服务或IDB；V15布局只作为业务参考。

## 样本与规范资料

- 参考ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，SHA-256
  `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 输入ZoneServer、ELF64，base`0x400000`，完整SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  下文VA属于该样本，RVA=VA−`0x400000`，不是Impact地址。
- 分析前执行`uv run --frozen task ida:check -- --port 13338`，实际握手成功；
  identity断言完整输入SHA、模块和基址。读取仅使用显式项目`ida:read --port 13338`。
- 本批raw：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-08/spawn-patrol/`。
  以下短文件名均相对此目录；复用B02/B03/原AI输出另给完整相对路径。
- 两轮共14项MCP响应全部无isError或output_truncated，保留1项py_eval作用域NameError，
  以普通循环修正后完整身份核对成功；这不是MCP握手失败。
  3项DWARF反编译失败原样归档：Patrol@A84955、RoamUpdate@A86217、PatrolLoader@882DBF。
  Patrol补读128+128+9共265条唯一汇编，完整覆盖；Roam仅读调用/分派窗口，Loader未补全。
  CAI构造器两页200行与offset190的77行覆盖全部267行；尾页truncated因offset存在，cursor已done。
  `evidence-index.json`登记失败、分页边界、实际指令数及原始响应SHA；未改IDB类型绕过失败。
- 当前规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`以mode=ro查询，先查来源/布局/字典。
  game SHA为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
  packageindex SHA为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
  `current-db-source-probe.json`保存来源、各scene分节布局及字段字典。

| 当前来源 | 原文SHA-256 | 读取边界 |
| --- | --- | --- |
| S002.ini | 7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40 | biology470条、mob_patrol_mode455条 |
| C_Biology.ini | 10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450 | 71列/27,006条；原始键关联 |
| C_Ai.ini | bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d | 48列/5,119条；不凭数值猜范围 |

S002巡逻和biology的非键字典仍保留unverified；已有同版本位置/模板/路线证据见
[场景协议](../../snapshots/20261016/protocols/scene-entities.md)。旧端同名列或枚举不自动升级当前字段含义。
当前源行示例重新从同一规范库查询，保存于`current-source-examples.json`，没有建立运行资料副本。

## 已复用：出生范围与数量职责

[B02普通出生报告](v15-monster-spawn-reconstruction.md)已经读取
CNode::BornMonster@`0xA4DB20` / RVA`0x64DB20`的实际抽样和校验汇编。
本批复用`reconstruction/batch-02/spawn/position-constants.json`、
`born-position-and-report-pages.json`及`spawn-index-retry-and-delay-loop.json`，没有重复读取该函数。

普通非负width/height的抽样是：

```text
if width == 0:
    offset = (0,0)                  // 此分支也忽略height
else if width != height && height != 0:
    dx = fmod(random(), width * 10000) / 10000 - width / 2
    dy = fmod(random(), height * 10000) / 10000 - height / 2
else:
    angle = fmod(random(), 62831.854820251465) / 10000
    radius = fmod(random(), width * 10000) / 10000
    offset = (cos(angle)*radius, sin(angle)*radius)
candidate = commandCenter + offset
```

这不是以玩家位置为中心；圆形半径也不是均匀面积的`sqrt(U)`抽样。
随后验证地图边界、地形/动态阻挡、fake block；非固定点普通分支最多11个候选，
不能在失败时把对象退回玩家脚下。范围条件见`0xA4DBE3–0xA4DC42`，
矩形与圆形取值见`0xA4E788–0xA4E9C7`，失败重试见`0xA4E5C8–0xA4E68B`。
具体浮点/随机取整和特殊天空塔分支延用B02边界，未扩展负范围或异常浮点。

CNC_ZM_ZoneServerRebornMonster::Execute@`0x8233C0` / RVA`0x4233C0`
从命令`+28/+2C/+30`取中心XY/Z，`+38/+3C`取width/height，调用BornMonster返回一个对象或null。
场景读取器CBiologyDBO::GetAllRebornMonsterInfo@`0x880FA0`已在B03确认
原列4→info+6的MaxAmount、原列5→info+8的RebornSeconds，普通行初始化info+18/+1C为0。
不能把场景原列8/9当成出生宽高，或直接声称每行按MaxAmount无条件生成。

当前S002例子来自`scene_biology`原始client_key，按[B03读取契约](v15-spawn-definition-reconstruction.md)列出候选：

| placement / 当前source_row | 模板 / 巡逻 | 原col4 | 原col5 | 原col14 |
| --- | --- | ---: | ---: | ---: |
| 29 / 711 | 40323 / 2 | 4 | 0 | 1 |
| 59 / 739 | 40323 / 32 | 4 | 0 | 1 |
| 60 / 740 | 40323 / 3 | 4 | 0 | 1 |
| 211 / 876 | 40323 / 210 | 2 | 0 | 1 |
| 49 / 729 | 40338 / 20 | 1 | 5 | 1 |
| 52 / 732 | 20269 / 25 | 1 | 3600 | 0 |

四条兔布置的col4合计14，当前逐行1对象只有4个；这是两种模型存在数量差异的证据，
不是官服此刻必有14只的证明。原列14在V15读取器转成bool并写info+48，
但实际初始启用/补充调度消费者未读，不能把原col14=0直接命名为已确认的“停用”。
49→52的事件切换可复用既有资料关联，但事件消费者与生成器应独立恢复。

## 已确认：实际出生锚点独立于中心与巡逻首点

BornMonster位置通过校验后，在B02旧汇编`0xA4DFD6/0xA4DFEA/0xA4E007`
写入mob+F0/F4/F8。随后`0xA4E027/0xA4E035`复制到mob+730/+738，
`0xA4E02E/0xA4E03C`另复制到+120/+128。
`reused-born-position-windows.json`仅筛选这些已经归档的指令并登记原输出SHA。

本批CAI构造器@`0xA744E0` / RVA`0x6744E0`进一步确认：

- `0xA748C0`把FSM指针设为CGlobalInfo::IdleAIFSM。
- `0xA748C7/0xA748F5`把body+F0的XY复制到AI+80。
- `0xA748FC/0xA7493D`把body+F8后续坐标复制到AI+88。
- 同一构造器会从body当前坐标初始化goal；没有在这些初始化处使用路线首点。
- 尾页`0xA74AED–0xA74B24`将body+730/+738复制到AI+A0/+A8，保留另一份出生锚点。
  构造时AI+130巡逻指针为null，cursor字节AI+138为0，AI+99标记为1；
  后续绑定路线是否覆盖cursor未读取，不能只据这几个初值宣布实际首个目标索引。

因此SpawnDefinition中心、Actor实际出生点、AI本次anchor和Patrol目标必须分别保存。
固定点下中心与出生点可相等，随机范围下则不同。
死亡后下一次BornMonster仍按新命令选择真实位置，再初始化新的锚点；
本批没有读到普通死亡后复用旧actor最后位置的契约。
外部服务是否重发相同中心/重新抽范围尚未闭合，不能保证下一次刷新精确重用旧anchor。
脱战Return也不是死亡复活，既有AI报告包含MonsterGroup::GetReturnGoal和特殊分支，不能统一替换为placement。

## 已确认：无巡逻目标时的普通游走

CAIFSMRoam::SetNewGoalNormal@`0xA84160` / RVA`0x684160`，
`roam-new-goal-normal.json`为130行完整反编译。
令current为body+F0/F4，anchor为AI+80/+84，r为CMonsterTemplate+148的float，
普通有限非负范围表达式为：

```text
if 2*r == 0:
    goal = current
else:
    goal.x = current.x - fmod(random(), 2*r*10000)/10000 + r
    goal.y = current.y - fmod(random(), 2*r*10000)/10000 + r
goal.x = clamp(goal.x, anchor.x-r, anchor.x+r)
goal.y = clamp(goal.y, anchor.y-r, anchor.y+r)
goal.x = clamp(goal.x, 0, mapWidth)
goal.y = clamp(goal.y, 0, mapHeight)
```

实际随机使用double/FPREM，中间回float的顺序见`0xA8433E–0xA843FA`；
位置夹界见`0xA8422B–0xA842E8`。
GetZValue调用与目标Z还涉及body偏移，本批不恢复地形高度完整处理。
r字段的源列及当前Impact对应未验证，不按名称给C_Ai或C_Biology的数字候选字段命名。
该函数先把目标持有计数AI+96设20；计数的时间量纲不能只据数字推成20秒。

## 已确认：巡逻是独立目标选择器

| 消费者 | VA / RVA | 本批证据 |
| --- | --- | --- |
| CAI::CAI | 0xA744E0 / 0x6744E0 | ai-constructor-000/190.json，完整拼接 |
| CAIFSMRoam::SetNewGoalNormal | 0xA84160 / 0x684160 | roam-new-goal-normal.json，完整130行 |
| CAIFSMRoam::SetNewGoalPatrol | 0xA844D0 / 0x6844D0 | roam-patrol-asm-000/128/256.json，完整265条 |
| CAIFSMRoam::Update | 0xA85670 / 0x685670 | roam-goal-dispatch-windows.json，仅调用与普通分派窗口 |
| GetAllMobPatrolPoint | 0x882310 / 0x482310 | patrol-loader-000.json，反编译失败；未恢复字段加载 |
| GetRandomTarget | 0xA85040 / 0x685040 | roam-random-target.json，完整52行，但不是巡逻选点函数 |

SetNewGoalPatrol先检查AI+130指针，并通过实际对象虚函数判断类型11或139；
不满足返回false（`0xA844F5–0xA84543`）。以下偏移只指V15已读运行结构：

| 字段 | 位置 | 实际用途 |
| --- | --- | --- |
| patrol指针 | AI+130 | 运行绑定，不是有静态route引用就自动启动 |
| cursor | AI+138 byte | 指向点与事件/速度数组；普通小索引分支恢复 |
| 事件处理标记 | AI+99 byte | 非零时先检查当前cursor的事件，再推进；完整写入/到达语义未读 |
| 坐标数组 | patrol+8..+10 | 元素16字节，选择后复制至goal AI+60/+68 |
| 事件数组 | patrol+20..+28 | 每项int32，非零且有MissionServer连接时构造事件命令 |
| 速度模式数组 | patrol+38..+40 | 0/1选择walk/run并调用ChangeSpeed；当前枚举与字段尚未映射 |
| 模式byte | patrol+50 | 决定越界与重复目标分支，不假定其源列与Impact一致 |

### 普通非4/5/6模式的cursor推进

对有效非空点数组、索引在普通小值域的路径：

```text
if AI.eventFlag99 != 0:
    event = events[cursor] if in bounds else 0
    if event != 0 && MissionServerConnection exists:
        send cross-service command(node, event, type=8, ...)
    cursor++
else:
    cursor++

if cursor >= points.count:
    cursor = 0                      // 普通非4/5/6模式
goal = points[cursor]
goal.z = GetZValue(goal.x, goal.y) + body.offset834
AI.anchor80_88 = AI.savedAnchorA0_A8
AI.eventFlag99 = 0
apply speed entry for this cursor if present
return true
```

递增/边界见`0xA84555–0xA845D0`及事件后`0xA847B7–0xA847DE`；
goal复制与锚点恢复见`0xA845E4–0xA84641`。
事件命令构造和发送在`0xA846C9–0xA847B2`，本批只确认跨服务调用和原生参数，
未把旧type8改写成当前RMI或完整任务完成事件。
run/walk路径在`0xA84667–0xA8468D`、`0xA84840–0xA84868`、`0xA84960–0xA84970`。

此函数完整汇编没有random调用；模式3也走上述普通选点路径。
因此不能为了分散当前怪物而声称“V15 mode3随机挑路线点”。
GetRandomTarget虽然名字含Random，其实际读的是对象集合并做距离/守卫范围筛选，
不在已读SetNewGoalPatrol调用链，不能代替巡逻的cursor算法。

### 特殊模式与首次目标的边界

- mode4到末端进入关联对象/标志清理并返回false，`0xA84870–0xA848A5`；
  关联对象方法及事件后续未展开，不将其直接命名为当前“一次性路线”。
- mode5越界把cursor设为count并返回false，`0xA849B0–0xA849B8`。
- mode6越界改为count−1；mode5/6另有“当前goal XYZ等于选中点则false”的分支
  `0xA847E8–0xA8482B`。它们在事件标记为0时也保留先前cursor，见`0xA848B0–0xA848B9`。
  这些组合不能全部归纳成普通闭环巡逻，也未据此补当前模式枚举。

SetNewGoalPatrol写的是AI目标，**没有把actor当前坐标写成route[0]，也不无条件选择首点**。
不过移动前依旧需要选定合法goal；绑定路线时cursor如何初始化、谁使Idle→Roam，
以及首次选点是否为0/1/其他位置仍缺实际写入者。
不能把构造器cursor=0与该函数递增拼成“所有怪首次必去第2点”，
也不能声称旧端出生后永远站在出生点不移动。

Roam::Update有限窗口确认两种目标消费者都实际调用：
`0xA85E6C`调用SetNewGoalNormal，`0xA86002`调用SetNewGoalPatrol并检查返回值。
后者返回false时`0xA86011–0xA8602C`使用body当前XYZ作为本轮位置输入；
不是强制把它替换为路线首点。后续模式4处理、移动门槛、到达判定和计时分派没有完整读取，
不能省略它们直接按固定秒数循环所有活体。

## 初始启用、数量与复活仍存在外部边界

`reborn-command-gate-windows.json`复核CNC普通创建前的实际条件：
命令+4C非零时检查node.IsAutoPVP，不满足返回；这不能当作场景原col14→info+48的启用门槛。
该普通调用返回一个BornMonster对象，已读额外数量分支依赖node+E0，
不是已确认的info.MaxAmount消费。

本批没有定位到外部生成服务的初始批量创建、存活数量、info+48启停或死亡补充算法。
**MaxAmount、col14、等待参数都可保存为有来源的候选定义，但不自动转换成无条件执行策略。**
“一条布置对应一个常驻actor”与“按照生成点管理0..MaxAmount个actor”是不同模型；
后者还需要生成器状态、启停、失败上报、actor集合和补充计划。
普通死亡后生成点决定下一次命令，不能复用旧actor当前位置或把AOI重入称为复活。

## 当前接入边界与可安全修复范围

不能把完整原始路线已有入库等同于已恢复服务端执行器。
当前[LocalScenePatrolPosition](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/LocalScenePatrolPosition.cs)
从placement先走向points[0]，随后按源顺序闭环；
[共享场景](../../../../src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneInstance.cs)把所有活体的目标按统一epoch和本地速度推进。
这些仍是本地策略，不是V15或当前官服路线规则。

可安全保留/整理的是共享权威实例、每连接AOI，以及本次出生锚点与当前goal的独立状态。
应将现有“先走首点”和统一速度明确放在本地策略入口，并增加原始placement、route、mode、
实际anchor、初始cursor和启动来源诊断，避免位置混乱时只有最终坐标而无法区分哪层选错。
改变首次目标、生成数量或过滤col14之前仍需当前字段映射及可验证的规则；
本批不会将V15未读的启用/排期语义作为已确认当前规则，也不自行改变运行行为。

当前mode3的16槽/七字段格式和筛点已有Impact MCP证据，
客户端随机查位已确认；怪物实际目标顺序、等待、动作、到达事件、首次目标及生成点启停
仍需要各自的执行消费者。
可以保留共享场景权威状态和每连接AOI；不应把距离插值器同时承担出生排期与AI状态机。

## 剩余边界

- MaxAmount、RebornSeconds、info+48的初始/补充消费与跨服务排期，普通Zone创建一次不恢复整个生成器。
- GetAllMobPatrolPoint@882310的完整旧字段读表，及当前模式/等待/事件参数映射。
- 无巡逻、特殊跟随、战斗/返程中断、寻路失败及不可达路线目标；普通坐标插值不能代替这些状态。
- Event_RebornPatrol、普通死亡下一次中心/范围选择、动态切换路线时是否更新anchor。
- 普通外服生成器未在现有IDB中打开，本批不切换数据库或执行旧程序补足它。
