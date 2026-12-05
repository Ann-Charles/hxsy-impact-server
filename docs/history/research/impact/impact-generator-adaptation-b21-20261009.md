# Impact 生成点资料与固定中心候选适配（B21）

日期：2026-10-09。**当前巡逻原列5已经独立确认保存为 float32，可作为 V15 Mission 生成范围的候选输入；它不是逐点等待，也不是原列7的事件字段。** S002 的53处当前type5布置中，42处mode3具有212个保留点，数量上限合计115。仅201与436的所有点范围为零；201另有未实现的原23/24列表参数，完整资格筛选后第一子集只有436，Max3、6点。

本批先做只读研究，随后按根代理明确授权新增一个独立资料资格factory及专用测试。没有修改规范DB、已有生产文件、协议、运行副本或进程；共享生成器状态机与实际接入由根代理及另一分项负责。本报告不把数据资格通过写成已经完成实体补刷或实机验收。

## 样本、来源与访问

| 对象 | 本批核对身份 |
| --- | --- |
| 当前模块 | Impact 18.0.1.58 `game.bin`，base `0x140000000`，默认MCP13336 |
| 当前输入 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范DB前后 SHA-256 | `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，一致 |
| S002 | source193，`data/scene/S002.ini`，resource hash `24679f16d884470a` |
| S002原文 SHA-256 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| C_Biology | source17，V.11 / 71列 / 27006行 |
| C_Biology原文 SHA-256 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| V15 Mission参考 | `MissionServer`，base `0x400000`，独立MCP13339；SHA-256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |

先重读README、layout、[参考适配规则](../../snapshots/20261016/project/server-reference-policy.md)，复用[B10槽布局](impact-patrol-runtime-fields-20261009.md)、[B13生成资格](../../implementation/scene/generator-eligibility-b13-20261009.md)和[B20当前生成标量](impact-spawn-fields-b20-20261009.md)。`uv run --frozen task ida:check`成功，再经`task ida:read`核实际模块/base/完整SHA，三个断言通过。本批没有访问或切换IDA数据库，没有打开游戏、登录器或重启服务。

原始目录：`work/exports/18.0.1.58_21b311448cd9/impact-generator-adaptation-b21-20261009/`。
先查询`dataset/source_tables/source_layouts/field_dictionary`，再以SQLite URI `mode=ro`读取规范DB。S002 globe版本V8；biology为30列/470行，mob_patrol_mode为115列/455行。字段字典除原key外仍保留未确认状态，本批没有改字典。

53处选择依据为同source193的`scene_biology`，按原`field_002`关联source17的`data_biology.client_key`，其当前原列11=`5`；巡逻按scene原列3关联同source193的`scene_mob_patrol_mode.client_key`。没有使用SQLite自增id作为游戏ID。归档只保留53处所需生成字段、对应保留槽和聚合分布，未再次导出完整AI、全部场景或资源副本。运行数据仍必须直接经hash-checked `ClientSceneCatalog/ClientResourceCatalog`读取规范库。

## 当前巡逻读取布局与参考用途

当前`0x1411FDDF0`完整193/193行、cursor.done=true，复用B10原件`patrol-runtime-20261009/patrol-parser.json`。本批只补三个小范围ASM窗口，见`patrol-current-field-windows.json`，没有重导整个函数。以下当前地址只属于上述game.bin，RVA为VA减`0x140000000`。

| 原列，i=0..15 | 当前实际布局与VA | 生成适配解释 |
| --- | --- | --- |
| `2+7i` | point+0 float32，`0x1411FDF74` | 当前绝对X，查位消费者已确认 |
| `3+7i` | point+4 float32，`0x1411FDF7D` | 当前绝对Y，查位消费者已确认 |
| `4+7i` | V>=5读临时float32，`0x1411FDEF7` | 28字节点未将它复制到point+8；不能称已确认运行高度；固定中心子集要求零 |
| `5+7i` | point+12 float32，`0x1411FDF03`读取、`0x1411FDF87`写入 | **V15 Mission range候选**；不能把当前float截为旧signed short |
| `6+7i` | point+16 float32，`0x1411FDF91` | 当前玩家地图查位非零gate；旧Mission probability候选，mode3 Born选点不消费它 |
| `7+7i` | point+20 float32，`0x1411FDF9B` | V15 event候选；当前精确类型是float，固定中心子集要求零 |
| `8+7i` | point+24 DWORD，`0x1411FDF38/0x1411FDFA3` | V15 WalkRun候选；当前经uint32 helper保存原值，子集支持0/1 |
| 114 | record+32 DWORD，`0x1411FE004` | 当前原始模式；此模块只选择3 |
| 115 | record+40字符串，`0x1411FDFFF` | 当前用途未知；子集要求原文为空 |

float helper `0x141291A30`推进一个token并保存float。复用B11的完整CRT链：无数字空串在`0x14020BA7D`返回status7，writer在`0x140204F8A`写float0。因此exact空float可保留原生零；非空非法、NaN/Infinity、溢出由本地资格策略拒绝，不能说原生也执行同样严格校验。整数helper `0x140201E08`是uint32转换，DWORD不能依据反编译局部变量名称直接改称旧byte/short。

当前vector仅接纳`X>0 || Y>0`的原槽，28字节分配见`0x1411FDF59`，16次循环见`0x1411FDFD2`。没有独立点数列，没有XY去重。生成点需同时保留**原SourceSlot**与列表中的**压缩point index**；二者不是运行actor ID。跨服务旧报文的pointIndex也不能当作当前wire契约。

V15 Mission的完整V5读取器`0x62A7C0`独立确认XY为float、原5 range为signed16、原6 probability/原7 event为signed16、原8为int、原114为byte。它按任一XY为0或-1筛除后压缩；当前读取器的正值条件与之并不完全相同。此次53处、全部16原槽的保留结果恰好一致，不推广为全库规则。C#固定子集在当前vector接纳后另要求XY均正且当前移动wire可表示，属于显式本地更窄资格。

当前`LocalScenePatrol`的`start=1+7i`，`EventCandidate=RawFields[start+5]`是**原col7**。它只参与普通巡逻事件门控；到点等待由`ScenePatrolController`的`PatrolRestSeconds/SameGoalRestExtraSeconds`政策供给。原col5与原col7都不能被写成这里已经执行的逐点等待。旧Zone普通巡逻loader跳过原5/6，与Mission生成器读取它们是不同模块职责，并非同一消费链自相矛盾。

## 53处资料分布

`s002-type5-generator-selected-inputs.json`保留原key、source_row、数量、重生输入、资格字段与保留槽；`s002-type5-generator-summary.json`聚合以下结果。

| mode | 布置 | 当前保留槽 | 原数量上限和 | 原col5范围分布 |
| ---: | ---: | ---: | ---: | --- |
| 0 | 2 | 9 | 2 | 0×8、2×1 |
| 1 | 1 | 1 | 1 | 0×1 |
| 2 | 4 | 4 | 4 | 0×4 |
| 3 | 42 | 212 | 115 | 0×7、2×133、13×72 |
| 4 | 4 | 4 | 4 | 0×4 |
| 合计 | 53 | 230 | 126 | 0×24、2×134、13×72 |

53处关联22个Biology原key、53个patrol原key，36处数量>1，全部通过现有basic出生政策；寿命候选原13全0、启用原14全1。重生候选原5分布为0×31、3×1、6×15、10×3、20×1、180×2。上述是定义参数，不是当前已经存活126个actor。

848个原槽中当前保留230、丢弃618，没有本批严格解析错误、没有重复保留XY。230槽原col4全0、原col7/8全0；原col6为0×7、1×223。mode3的212槽原col6全1、原col7/8全0，所有42处MaxAmount均<=保留点数。其点数分布为1×1、2×2、3×6、4×5、5×17、6×2、8×9。

230点XY范围为X174.435–569.627、Y223.439–671.076，均在globe原896×896范围内，均可表示为当前unsigned16 / 16移动坐标。这只证明数值与传输资格，不能证明没有墙、台阶或地形高度差。

## 零范围完整定义审计

| placement/source_row | Biology/current类别 | patrol/source_row | 点数 / Max / Reborn候选 | 额外源字段与结论 |
| --- | --- | --- | --- | --- |
| 201 /873 | 41072 / category4，type5，flags=`0x1000000000001` | 200 /415 | 1 /1 /180 | 原23、24均40328；不支持该列表副作用，**不进入生成子集** |
| 436 /1115 | 48365 / category2，type5，flags=`0x3808200110A93` | 433 /655 | 6 /3 /3 | 原10/11/12/13、17..27、29/30全0；28空；mode3全部点range0，**固定中心候选输入通过** |

完整30列原生物布置和必要Biology类别/flags/AI引用在`range-zero-full-spawn-qualification.json`。201不是因为category4数值被自动禁生；拒绝来自独立保留的非零23/24列表。其现有单实体出生资格与新增完整population资格应分开，不能借该审计静默移除现有演员。436的category2是当前原字段，V15 Boss类别解释及全部template flags用途仍保持独立候选/未知边界，不能把type5作为完整全局CanBorn算法的证明。

Mission本批已闭合原10 DeathEvent、11 BornEvent、12 OutBattleEvent、27 StartBattleEvent和19/20 Appear/Disappear日历参数的职责；当前source loader独立保存这些原列的布局，业务名字仍标V15候选。固定子集要求它们全零，并一并拒绝原17/18/21/22/30未支持条件、23..26未实现列表及28/29交互hooks。此局部门控比basic出生政策窄，不修改NPC初始资格，也不解除411/432的阶段互换及158/159事件抑制缺口。

436六个原槽SourceSlot0..5的XY依次为：(332.998,224.035)、(326.572,223.439)、(325.493,227.751)、(329.760,232.111)、(332.656,235.597)、(337.203,233.203)。原placement XY为(338.559,227.827)，两套坐标不是同一位置。V15 mode3初始cursor0先选择压缩point1，随后查空并回绕；不能把原placement、巡逻第一个目标和每次实际出生锚点混为一个值。

## 独立C#资料资格

新增`src/server/Impact.Server/Domain/CandidateSceneGeneratorProfile.cs`：

```csharp
CandidateSceneGeneratorPoint(int SourceSlot, ScenePoint Position, float RangeRaw)
CandidateSceneGeneratorProfile.ReadPoints(ScenePatrolDefinition patrol)
CandidateSceneGeneratorProfile.Create(SceneBiologyPlacement source) // SceneGeneratorProfile?
```

`ReadPoints`保留原槽及重复XY，range按当前float解析；非零正range仍能作为typed资料返回，`.5`不会先被旧short截为0。`Create`另外要求range全0，并验证hash-checked catalog提供的现有V6/V7(29列)/V8(30列)来源版型、原key/引用一致、type5、普通模板初始化资格、basic出生、Max正且<=点数、Reborn非负、initial1、上述未支持副作用全零、mode3、原槽4为0、事件0、WalkRun0/1与当前wire XY范围。未知patrol字符串尾部拒绝。

factory返回另一分项的`SceneGeneratorProfile(MaxAmount, RebornSeconds, InitiallyEnabled, Slots)`；每个`SceneGeneratorSlot`只含原SourceSlot与XY，零范围在该执行资格中已明确限定。来源完整原字段仍归`SceneBiologyPlacement/ScenePatrolDefinition`持有。factory不查询新JSON、不硬编码placement/Biology/AI ID、不触发出生，也不把客户端地图查位col6 gate当生成许可。

新增`tests/Impact.Server.Tests/CandidateSceneGeneratorProfileTests.cs`，测试组名`CandidateSceneGeneratorProfileTests`。测试覆盖容量等于/超过点数、原槽孔洞/重复XY、float范围与事件分列、fractionalrange保真、exact空float、player-map gate不影响生成、未支持hooks/日历/资格、type2/type3/未知类型、未知版型/mode/tail、缺路由、来源键和stale派生值，以及负数/小数/溢出和wire坐标边界。没有修改Program注册或其他源码。

隔离build目录`work/build/b21-generator-profile-isolated/`，定向harness调用该组并直接用实际hash-checked `ClientSceneCatalog.GetMap(2)`验证规范S002：**仅436通过，Max3/Reborn3/6点，201拒绝**。最终format、build及group/canonical执行均exit0，build零warning/error；两项PASS分开打印，没有运行全套检查或把canonical PASS当作另一个注册组。

首次`dotnet run`因自定义buildroot导致CLI启动默认路径不存在，未执行测试；`profile-tests-v1.log`原样保留。随后显式`dotnet build -p:HxsyBuildRoot=...`和`dotnet <实际harness.dll>`成功，最终证据为`profile-build-stable.log/profile-tests-stable.log`。这次失败不是源码测试断言失败。

## 已可参考业务与剩余边界

[V15 Mission生成控制](../v15/v15-mission-spawn-population-b21-20261009.md)独立核对`Born@0x68F610`、完整source/point loader及死亡/失败回报：mode3按压缩point占用，每点最多一个在途/活体；CurrentAmount发送前递增，涵盖pending+active；首填bulk尝试Max−Current，重复事件零间隔有1秒下限，OneDie释放数量及对应点。它是V15业务候选，当前資料资格完成后可按[适配规则](../../snapshots/20261016/project/server-reference-policy.md)建设本地共享生成器，无须先证明客户端会执行服务端数量控制。

**range0仍不是V15免碰撞分支。** V15 Zone零范围仅使offsetXY为0、一次候选采样；仍核node边界、截断坐标/半格阻挡、可选FakeBlock，并在出生资格通过后查询GetZ。使用436当前原始固定中心，必须明确为本地已选的固定位置政策，不能声称旧Zone地形/碰撞已经适配。另40处mode3的range2/13要等当前碰撞/高度输入及其候选adapter；不能用邻近随机偏移填满115容量。

当前globe原第5列引用`S002.smp`。规范`source_tables`本批定向查询未找到以该名或collision/terrain/navmesh命名的来源；source193 dynamic_block section为0行/1列。现有server的场景资料/共享运动代码没有提供已加载地形高度/半格阻挡接口。这个查询范围不证明同版本资源包不存在SMP，也不把空dynamic_block当作“地图没有碰撞”。需要后续按当前资源定位、版型和消费者补typed地图输入，避免重提取已入库INI或把V15旧位图布局当当前证据。

共享接入还必须由authority保留generator定义与SourceSlot/压缩索引、每次actor identity/incarnation、死亡或出生失败的一次释放、取消和停用后的旧回调隔离。AOI隐藏、尸体尚在和实际数量释放是不同阶段；每连接视野不能独立补刷。实际出生锚点应传给新实体/AI，不能继续从旧placement固定XY反推全部子actor的Home。本分项没有修改这些执行职责、协议编号、RMI归档或当前运行服务。
