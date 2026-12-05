# AI保持距离退避与场景传送门事件字段闭环（2026-10-16）

## 本批结果与边界

挥空继续保留待验证，不推测触发、不加入普通技能选择。本批实际完成：

- 当前客户端直接消费者确认`scene_gateway_area`原3是首个事件编号，物理列具名为`first_event_id_raw`；同库914条字典登记、现有导入/升级入口及公共事件槽读取同步。
- C_Ai原9继续是`field_009/unverified`，补全V15退避的上层阶段资格、概率、时间、参数与移动结束证据；纠正前批“模型width”表述。读清的参考控制流程已接入普通怪物公共AI，不按怪物或地图ID加例外。
- 目标和实际退避步进都走当前`SceneCollisionMap.ClipMove`；缺碰撞、缺阶段输入或不合格目标返回可定位状态，退避期间不进入技能/普通攻击执行。

这是源码及规范库更新，未部署、未重启、未进行游戏内验收。保留本地候选的XY、基础攻击范围、场景单调时钟及受仇恨资格约束的选敌；没有宣称恢复Impact完整AI、动态攻击范围公式、三维地形移动或主动扫描。

## 样本与证据

开始分析已执行`uv run --frozen task ida:check`及`-- --port 13338`，并通过相同端点读取实际模块身份：

| 样本 | 端点 / 基址 | SHA-256 |
| --- | --- | --- |
| Impact18.0.1.58 game.bin | 192.168.1.9:13336 / 0x140000000 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| V15 ZoneServer | 192.168.1.9:13338 / 0x400000 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |

当前packageindex SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；C_Ai V.3/48 SHA-256为`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。

原始MCP任务、身份、反编译、汇编及规范库修改前后摘要分别位于：

- `work/exports/impact58_21b311448cd9/ai-retreat-scene-events-20261016/`
- `work/exports/v15-server_ff7e039fe330/ai-retreat-scene-events-20261016/`

目录名沿用既有样本归档根，样本身份以本批端点返回的完整输入SHA为准。`GetAwayAngle`反编译返回None后已读完整汇编；两次Python局部作用域报错保留在原始JSON，均改用普通循环重读成功，不把工具层报错当作函数语义。

## 当前确认：传送门首个事件引用

`LoadGateway@0x1411FD2E0 / RVA0x11FD2E0`先读原1记录键、原2几何引用。版本<=1读原3为事件编号，隐式kind0；版本>1读两组(ID,kind)，依次是原3/4、原5/6，仅signed ID>0时入向量。记录+64的向量每项8字节，low DWORD是kind，high DWORD是事件编号，不能颠倒。

`0x140CDA950 / RVA0xCDA950`遍历传送门记录，选向量中第一个kind0项，用high DWORD查询`SceneData+352`的事件程序，再查其事件动作。因此原3的事件引用用途有当前读入与直接消费双向证据。

规范库实际布局核对：6列对应V1一份；9列对应V3/V4/V5/V6共102份；13列对应V7/V8共811份。另61个空的1列区段没有原3，不纳入本字段确认。原3在所有914份适用布局中稳定；原4在V1是后续参数，在后续版本才是事件类型，不能一并具名为统一kind列。

`ClientSceneCoreFieldEvidence`增加原3的名字/证据/最小列数；既有`ClientSemanticFieldNames.RefreshSceneAndAi`及新导入均复用该定义。`ClientSceneGatewayEventSlots`按6/9/13列读取类型化事件项，保留源槽号和原编号；非kind0的读取不授予执行资格。`ClientSceneGatewayCatalog`采用该公共读取，再应用既有自动触发家族的资格限制；未知触发flags和旧版本自动执行范围没有借本次确认扩开。自动事件的重复引用按数值原键比较，保留原文。

## V15参考：退避资格、计时与参数

| 函数 | VA / RVA | 本批用途 |
| --- | --- | --- |
| CBiology初始化时钟 | 0x949977 / 0x549977 | 当前Timer写入owner+0x7CC，退避计时属于出生实体 |
| DetermineAutoSpell | 0xA76690 / 0x676690 | 没有匹配HP阶段时尝试保持距离，匹配时进入定时技能分支 |
| DetermineAttackMode | 0xA767A0 / 0x6767A0 | 无HP阶段时尝试退避；存在阶段时走阶段喊话/效果及技能选择 |
| Combat::CheckBehavior | 0xA80230 / 0x680230 | 旧普通怪、HP百分比>=任意阶段门槛后才尝试退避 |
| CheckKeepDistance | 0xA727B0 / 0x6727B0 | 近身、运行bit、signed概率及严格时间门 |
| CBiology::GetAttackRange | 0x93C6C0 / 0x53C6C0 | 虚槽736返回min与max两个输出，max走CCharFormula::AttackRange |
| GetAwayAngle | 0xA72570 / 0x672570 | 成功概率后额外消耗random%7，旧方向用于旧移动辅助 |
| SetOppositeEnemyGoal | 0xA72640 / 0x672640 | 沿owner-enemy归一化方向生成目标；极近重叠有XY对角回退 |
| TryMoveAwayFromEnemy2 | 0xA7B710 / 0x67B710 | 按实际delta与移动速度推进，NoMove/地形/返回码结束 |
| Hunt::Update | 0xA81610 / 0x681610 | 运行bit互斥；距离/移动完成后停止并清bit |

关键伪代码：

```text
上层满足无阶段分支，或战斗行为HP门槛；普通类型且已有敌人
maxRange = owner.GetAttackRange().max
halfRange = 0.5 * maxRange
if XYDistanceSquared > (halfRange * 0.95)^2: 拒绝
if runtime retreat bit已设 or signed AI原9<=0: 拒绝
if integer now <= lastCheck + 3: 拒绝
lastCheck = now                    // 概率失败也消耗间隔
if random%100 >= signedChance: 拒绝
angle = random%7                   // 第二次随机只在概率成功后消耗
goal = owner + normalize(owner-enemy) * halfRange
广播目标；设置运行bit；后续Hunt推进退避并排除普通攻击
```

不能把虚槽736误叫GetSize：`0x93C6C0`明确给max输出写入攻击范围公式结果。前批记录中“width/模型一半”的表述在本批得到纠正，同库原9证据和现行文档均已替换，旧报告保留历史原文。

还不能照抄反编译调用参数：`0xA7294E`加载0.5，`0xA72956`乘maxRange输出，`0xA7295C`才调用目标计算。传入的是halfRange，反编译显示的距离平方是寄存器沿用错误。原生`0xA726C4`以三维长度平方0.1分支；本地仅有XY权威，采用对应的平面归一化与重叠回退，明确不冒称三维复原。

`TryMoveAwayFromEnemy2`在剩余XY平方<1时完成，Hunt还用基础模板攻击范围作离敌距离上界。原生helper包含旧地形高度、角度与滑动/返回码处理；本地复用当前格点碰撞直线截停，不移植旧地形数据和未映射的native标志。当前基础范围适配尚不包含旧公式的效果加成及全局最小值，继续作为有界参考差异保留。

## 实际通用接入

`ClientAiMovementCatalog`以当前已映射BYTE截窄规则读取三组HP门槛为signed候选输入，不借技能是否可执行删掉阶段。`SceneOrdinaryAiProfileFactory`保留原9 signed概率和三阶段输入，取消过去“正概率必须有技能追击资格”的整体AI拒绝门；原来模型/速度/路线/类型等独立资格继续有效。

`SharedSceneInstance.UpdateActorsCore`在同一权威场景门内先推进旧运动，再尝试新退避，使用已有场景随机源；不在每个观察者视角维护计时或移动。已有技能、待提交普通攻击、生成动作、浮空/外力移动与NoMove不抢占。Hunt无匹配HP阶段可尝试，CombatAwaitExecution按HP>=任意阈值判断；未知阶段输入诊断拒绝。定时/普通技能仍由既有调度器消费。

`SceneOrdinaryAiController.KeepDistance`保存该incarnation的检查时间、目标与碰撞绑定。新目标先通过公共`ClipMove`截断再广播，步进再次裁剪；无碰撞输入拒绝，保留`KeepDistanceIssue`。缺资料、受阻过近和越警戒范围的目标不会变成穿墙、静默默认或无限运动。死亡、目标离开/死亡/租约更替、改选仇恨目标、Return/Hold及外力位移均清理退避。NoMove保留段但停止发布移动，解除后从当前时刻推进，不补走被控制期间的距离。

退避期间处于Hunt并由`IsKeepingDistance`共同阻止`MonsterCanCast`及普通攻击续行；目标失效走原Return/仇恨生命周期。退避结束发布Stop，后续由原Hunt/技能/普通攻击流程继续。行为按当前类型、AI参数和场景能力启用，适用合格地图布置及复用相同普通怪入口的临时出生；独立玩家召唤物不因此被宣布改成普通怪AI。普通追击/Return原有直线移动没有因本批退避碰撞接线宣称已恢复完整寻路。

## 实际入库与验证

规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`已通过既有`scene-ai-fields`入口实际执行：首次物理列改名1列，914条字典记录更新为confirmed；第二次仅同步本批进一步核实的原9时钟/阶段证据，DDL改名0列。未创建全库副本、备份或另一份运行资料。

原始值摘要按`SELECT * ORDER BY id`、UTF-8无空白JSON计算，修改前后保持：

| 表 | 行数 | SHA-256 |
| --- | --- | --- |
| data_ai | 5119 | 455bf24f904b384748555d987fd95bae413fb5bb2de2b64f3f9c10f14770fa48 |
| scene_gateway_area | 11925 | c368b9847ec41936a84fe2f9622e342fe1c925d3cb185c762f48b05afacd1eb2 |

原序号、原文、源行/源key、source_payloads均保留。AI仍为9个confirmed、1个source_key、38个unverified；原9与原阶段字段没有借V15实现升级为当前业务confirmed。已具名字段的新导入与既有库升级共用同一证据定义。

生产/资料工具必要增量编译通过，0警告0错误；14份修改的服务端文件`server:reuse:check --database`通过。首次把测试文件也传给该工具被其“仅接受服务端源码”的参数规则拒绝，随后按支持范围重跑通过；测试文件另做轻量文件检查，不以此代替执行。未编译/运行测试工程，未跑模块回归或全量检查，未操作服务进程。构建、迁移、复用检查日志保留在`work/tmp/ai-retreat-scene-events-*.log`。

已接现有测试入口、待集中测试：

- 严格整数秒门、失败概率消耗时钟、相等概率失败、signed非正值和第二随机数顺序。
- 基础范围半径与模型尺寸/距离平方混淆、重叠回退、阶段门与缺阶段输入诊断。
- 退避碰撞目标及实际步进、缺碰撞拒绝、NoMove暂停恢复。
- 死亡、目标丢失/死亡/租约替换、仇恨切换、外力位移取消；同场景双观察者不重复抽样。
- 正概率模板公共资格、当前Catalog阶段BYTE读取；6/9/13列事件ID/kind顺序与signed正值门。
- 新导入的语义列/字典一致性、未知触发模式保留诊断；客户端实际移动/停止/技能互斥及地图障碍表现。

四份现行文档改前完整版本保存在`docs/history/snapshots/20261016/ai-retreat-scene-events-before/`，保真清单在`work/tmp/ai-retreat-scene-events-doc-snapshots.json`。旧证据不回填为本次功能验收。
