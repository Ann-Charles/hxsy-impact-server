# Mission 数量补足、启停与死亡补刷（B21）

日期：2026-10-09。先只读研究用户新指定的MissionServer MCP，随后按根代理明确授权新增独立候选生成控制器与测试；本分项没有修改规范DB、已有生产文件、协议、运行副本或在线服务。旧报告中Mission端点缺失是历史边界，本批不覆盖旧证据。

**已确认V15完整普通生成状态机：**CurrentAmount包含已发送但未成功回报的请求；mode3每个压缩点最多占用一次。构造器设置初始补量位0x04，首次执行可补Max−Current，后续通常每次补一只。填到Max或没有空点时立即取消事件。死亡/出生失败报告释放数量；无既存事件才从实际报告处理时刻排RebornSeconds秒，既有截止不推迟。初次零间隔可立即执行，仍有效的重复事件把零间隔提升为1秒。

**当前可接候选**是无脚本、无日历、当前type5、mode3、全部点range0且完整定义通过资格的固定中心生成器。当前资料审计第一子集只有placement436，容量3、6点、Reborn3秒；201虽range0，但原23/24列表非零，仍暂缓完整population。资格按原字段决定，不按这两个ID硬编码。随机范围的碰撞、高度和复杂活动副作用仍待当前适配；木箱/土堆与普通NPC不会因为MaxAmount被升为怪物AI。

## 样本、访问与覆盖

| 对象 | 身份 |
| --- | --- |
| 实际端点/模块 | `http://127.0.0.1:13339/mcp`，MissionServer，base`0x400000` |
| Mission输入SHA-256 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |
| V15参考包SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 复用ZoneServerSHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前Impact输入SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前规范SQLite | `work/runtime/sqlite/impact_client_18_0_1_58.db`，`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6` |

重读README、layout、reference-policy后独立执行`uv run --frozen task ida:check -- --port 13339`，实际身份由两份py_eval断言核对；所有新查询均通过`task ida:read -- <job> --port 13339`。未切换/关闭IDB、猜端口或绕过MCP。以下Mission地址为该样本VA，RVA=VA−`0x400000`。

新原件为`work/exports/v15-server_ff7e039fe330/mission-spawn-population-b21-20261009/`。索引按真实job输出枚举59份MCP响应，区分完整函数、分页、查询支持与身份；`validation.json`核对分页联合覆盖和原件哈希，`manifest.json`绑定报告/索引。没有把CLI显示截断误作原件完整，也没有把分页tail单独称完整函数。宽名称查询仅定位普通类/PVP派生类；其前60条查询不是全局不存在证明。

| 入口 | VA | 实际范围 |
| --- | --- | --- |
| MonsterDieReport Execute | `0x5BC900` | 完整60行 |
| MonsterServerMonsterReport Execute | `0x5BCBA0` | 完整83行 |
| InitRebornMonster | `0x4D2380` | 350+21，联合371行 |
| LoadRebornMonster | `0x628E60` | 500+400，联合900行 |
| Mission GetAllMobPatrolPoint/loader | `0x62A7C0` | 320+68，联合388行 |
| CRebornMonster constructor | `0x68FFB0` | 160+16，联合176行；完整161条ASM |
| InitState / Resume / Suspend | `0x68FE10/0x68F500/0x68F5E0` | 完整53/42/13行；前两者67/54条ASM |
| Born / OneDie | `0x68F610/0x68FB10` | 完整254/152行；290/180条ASM |
| Event ctor(default/delay)/Execute | `0x69D900/0x69D950/0x69D800` | 完整14/15/34行；Execute49条ASM |
| CEventQueue PushRealTime/Dispatch | `0x878B90/0x879010` | 完整75/371行；Dispatch410条ASM |
| 动态Set/Modify/Remove/UnReg | `0x5BDC40/0x5BBF70/0x5BE270/0x5BEB10` | 完整186/213/102/58行 |

普通虚表`0xB2D8D0`已核：+16OneDie、+24Born、+32Suspend、+40Resume、+48InitState、+56GetBornTime、+64SetAppear。PVP派生控制流未推广成普通生成规则。日历GetBornTime完整99行已读，用途保留但本地初版不执行日历。

## 资料到普通生成实例

`LoadRebornMonster@0x628E60`读取V8 biology/reborn_monsters，先查模板、CanBorn(Locate)及RDLimit；本批没有把这些旧资格直接换为当前type5或解释全部flags。普通生成handle是`(nodeTemplateID<<16)|u16原placement key`，不是运行actor ID。原patrol key采用同模板namespace。

| V8原列（1基） | 旧DB字段/类型 | 实际普通消费者 |
| --- | --- | --- |
| 1/2/3 | handle低16/模板ushort/patrol低16 | 定义身份、模板、路线 |
| 4 | DB+28 signed16 | MaxAmount |
| 5 | DB+32 int32 | RebornSeconds，事件秒数 |
| 6/7/8/9 | XY/Z/direction float32 | 定义中心与出生朝向；不是width/height |
| 10 | DB+48 int32组合事件key | DeathEvent，OneDie回调 |
| 11 | DB+52 int32组合事件key | BornEvent，发请求之后的回调 |
| 12 | DB+60 int32组合事件key | OutBattleEvent，传普通构造器保存 |
| 13 | DB+64 int32 | 此Mission普通构造链未传；不能改称OutBattleEvent，Zone寿命另有证据 |
| 14 | DB+68 bool，Atoi!=0 | initialRunning；构造器bit0x02 |
| 19/20 | DB+72/+76 int32 | AppearTime/DisappearTime日历输入 |
| 27 | DB+56 int32组合事件key | StartBattleEvent；Zone实际首次战斗触发复用B18 |

初始资格关键窗口：`0x6292E2/0x6292F6`保存原14非零bool；`0x4D26CF`直接读取DB+68传running；`0x68FFF2–0x68FFFD`按bool产生bit0x02。不存在把0翻转为true的操作，与当前basic原14==1一致。

`InitRebornMonster@0x4D2380`先加载定义和路线。找不到patrol时旧端建立mode0单点fallback，XY/Z来自定义，range0/probability100/walk0，再构造/register生成器；这一函数不直接Born。当前缺positive路线不能据旧fallback无条件放行，资格factory仍保持严格拒绝。

countReport执行`0x5BCC5D`调用名字为ResumeAllRebornMonster的函数，但`0x68BFD0`实际调用**虚槽+48 InitState**，随后每个handle只更新CurrentAmount为Zone报告amount。它不重建每点occupancy，不能把该恢复协议当已证明的完整跨服务重连一致性算法。

## 原槽、压缩index与范围

Mission V5 loader`0x62A7C0`每槽7列，最多16槽：

| 原列，i=0..15 | 旧Mission类型 | 消费 |
| --- | --- | --- |
| `2+7i/3+7i` | float32 | XY |
| `4+7i` | Atoi→float32 | deltaZ |
| `5+7i` | Atoi→signed16 | range |
| `6+7i` | Atoi→signed16 | probability，ordinary mode3 Born不使用 |
| `7+7i` | Atoi→signed16 | point event，ordinary Born不执行 |
| `8+7i` | int32 | walk_type，Born选点不使用 |
| 114 | byte | 模式 |

任一XY为0或−1的原槽被丢弃，其余按顺序追加到vector，重复XY不去重。因此发送Zone的pointIndex是**压缩vector索引**；原SourceSlot只用于来源追踪。current reader实际入点是`X>0 || Y>0`且col5为float32，需独立按当前映射读取，不能复制旧short转换；当前53行恰好保留一致不代表所有地图相同。

Born取point.range signed16→float并同时写请求width/height（`0x68F84C/0x68F859`）。旧Zone两者相等且非零时走圆采样，range为半径；range0只固定offset0，不绕过合法性检查。详细旧Zone抽样、最多11次、一次固定点、边界/半格阻挡/FakeBlock/GetZ见[出生锚点](v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)。当前碰撞/高度尚无typed接口，固定中心是明确本地候选策略。

旧Zone普通巡逻loader跳过原5/6；不能把Mission range反推成巡逻等待秒。当前巡逻rest继续使用已明确本地策略，不因同一个原表被另一模块消费而改写现有等待政策。当前资料布局、完整字段资格和436源坐标见[当前生成适配](../impact/impact-generator-adaptation-b21-20261009.md)。

## 初始状态与启停

构造器：CurrentAmount=0、CurrentPoint=0、每点计数0、NoPointCount=0、Event=null。`0x690066`明确OR`0x04`，初始bulk置位；此前推测“初始clear”不采用。runtime enabled bit0x01先清，initialRunning保存在bit0x02。bit0x08额外出生bool在普通构造链清0，未知其他writer不推广语义。

InitState在无日历且initialRunning时创建delay0事件；结束时把bit0x02复制到bit0x01，保留bulk和计数，NoPointCount清0。日历两端非零时另走GetBornTime，但最终enabled仍来自initialRunning。已有Event不替换。

| 操作 | 精确状态变化 |
| --- | --- |
| Resume | **仅Current<Max**；无Event创建初次delay0，有Event不重排；enabled=true、NoPointCount=0；满量时上述均不执行 |
| Suspend本体`0x68F5E0` | invalid旧Event、释放并置null；enabled=false；不清actor/count/cursor，也不设置bulk |
| CNode.SetSuspend`0x68C9B0` | 先Suspend，另OR bulk0x04 |
| SuspendAll`0x68C020` | 直接逐个虚+32Suspend；没有SetSuspend的bulk写入 |
| SetAppear`0x6902E0` | 只改AppearTime/DisappearTime；不自动启用或重排 |
| UnReg/析构 | 取消Event、删生成定义与handle；普通本体没有自动清全部现存actor |

文本`Event_RebornMonster(placement,5,7)`走Resume并保留实体，`(...,6,8)`先SetSuspend再另外ClearMonsterByHandle。typed动作直接虚+32的路径不能声称自动有wrapper的bulk效果。实际宏参数、条件和节点变量的实例作用域见[Mission场景事件](v15-mission-scene-events-b21-20261009.md)。定义Remove、生成暂停、清实体和死亡分别是独立职责。

动态Set建立新handle/生成器并显式Resume；Modify重建该handle生成器，不是原位修改旧counts；Remove/ReleaseAll另广播Zone变更模式，UnReg只注销生成器。当前初版不开放这些旧内部命令，不把其0/1/2结果位映射到当前宏5/6。

## Born与OneDie控制流程

省略日志、日历和脚本的普通流程如下；native变量是signed16，C#采用受限int以避免旧溢出/负索引缺陷。

```text
Born():
  interval = RebornSeconds
  if !enabled: return interval
  if NoPointCount > 19 or Current >= Max: cancel event; return interval
  budget = bulk && mode==3 ? Max-Current : 1
  bulk = false
  repeat budget times:
    mode2: uniform random slot (unweighted)
    mode3: first Count==0 in cursor+1..end, then 0..cursor
    other modes: slot0
    if mode3 has no empty slot: cancel event; return interval
    cursor = compressed slot; PointCount[slot]++
    if bothXY<=0: return interval       // native occupancy leak, not reproduced
    if calendar says wait: return delay // already reserved point, local initial hold
    Current++                          // before interface and actual Zone success
    send birth request with selected XYZ, range/range, compressed pointIndex
    if interface+BornEvent+NodeGod: dispatch type8 BornEvent
  if Current >= Max: cancel event
  return interval

Event.Execute():
  if valid: interval = Born()
  if still valid: deadline = actual gettimeofday now + (interval==0 ? 1 : interval) seconds

OneDie(report):
  Current = max(0,Current-1)
  run old death conditions/scripts using valid killer or NodeGod context
  if valid compressed pointIndex:
    PointCount[index] = max(0,PointCount[index]-1)
    if enabled:
      NoPointCount = reason==1 ? NoPointCount+1 : 0
      if Current<Max and Event==null: arm actual now + RebornSeconds
```

**满量在本次Born结尾就停表。** 完整ASM`0x68FAA0–0x68FAB0`比较Current/Max；满量跳`0x68F63D`，`0x68F646`清Event.valid并release/null。Event`0x69D83A–0x69D840`调用Born后再查valid，false直接return。因此不能保留一个“下次才发现满量”的事件，否则提前死亡会用错误的旧deadline。无空点同样跳cancel，不增NoPointCount；NoPointCount来自reason1回报。

初始cursor0使多点首次选压缩1，单点选0，随后绕回空点。Max大于点数时只生成可占用点数并停表，不能无条件乘Max。初始bulk消耗后普通补量每次最多一只；SetSuspend+Resume重新给一次bulk。满量Resume保留停用状态是旧端实际分支，不修饰成自动enable。

事件队列`0x879010`以秒/微秒deadline<=now出堆，IsValid后Execute，Continue真时先放独立pending容器，due循环结束后再合并；同一dispatch不会重复执行刚返回的事件。Reborn单位由真实`tv_sec += interval`闭合，原180对应180秒V15候选。迟到执行从实际时刻安排下次，不补播所有历史期限。负interval的旧unsigned/signed混合不作为当前默认政策。

Current是pending+成功实例，不是现场HP>0集合。interface为空仍会增reservation；没有此普通路径的success ACK。旧OneDie仅检查signed pointIndex<count，没有index>=0；重复旧报告也无ticket去重。这些缺陷不复制：本地使用生成器incarnation/sequence/压缩index/SourceSlot票据，旧回调、篡改及重复completion拒绝。

## 死亡排期、脚本上下文与当前consumer复核

复用同SHA Zone完整`Eradicate ctor@0xD06D00`55行/`Execute@0xD067F0`152行：构造`0xD06D84`加500000微秒；首期实际执行先phase=1，在`0xD06952`发送MonsterDieReport。普通实体随后注销；Boss在已报告后才以实际执行时刻再保留30秒。Mission`0x5BC900→CNode.HandleMonsterReborn@0x68CAE0→OneDie@0x68FB10`是真实非空接收链。

因此本地完整补刷从**500ms死亡清理首期实际执行**调用Complete，而非立即HP0或等Boss最终注销。若首期迟到100秒，下一出生从该实际100秒处理时刻起算；Boss可仍留尸体而生成占用已经释放。AOI移除、玩家离场和快照重入不能减少population。

Born的原11在请求发送后`0x68F8C3`调用ScriptEntry(type8)，actor为NodeGod.ID，节点参数读取Node+2 TemplateID，arg1/arg2/nodeGodId参数均0；不是actor0，也不是运行Node.ID。OneDie有效killer先调用`CSceneEventCmds.ExecuteCommand`，原10的type8脚本用killer；无有效killer走NodeGod。出生请求的Node.ID读取+0，与脚本template路由不同。411原11=885、432原11=895由通用出生回调进入，不能在ServerStart播放全部branch。

只读复核根代理当前`SharedSceneBiologyLifecycle.cs/SharedSceneGenerators.cs/SharedSceneInstance.cs`：首个due在共享gate写NotificationReadyAt=elapsed，调用CompleteGeneratorDeath(entry.GeneratorTicket,Death,elapsed)，随后普通删除或Boss延长；NotificationReady latch使第二阶段/同clock快照不重复释放。新生成actor保存独立ticket、incarnation和BornAt，ActorAge=worldElapsed−BornAt避免新AI追赶旧epoch。此有效输入路径未发现阻断；每个callback必须原子创建actor且提交后不抛异常，才能保持控制器预留与world一致。

这次复核是源码契约检查，不是该root接入已完成统一测试/实机验收；root独立验证事实由其总报告与最终清单归档。

## 独立候选实现与验证

新增`Domain/CandidateSceneGenerator.cs`及`tests/Impact.Server.Tests/CandidateSceneGeneratorTests.cs`，注册入口`CandidateSceneGeneratorTests.Run`。API：

```csharp
SceneGeneratorProfile(MaxAmount, RebornSeconds, InitiallyEnabled, Slots)
SceneGeneratorSlot(SourceSlot, Position)
CandidateSceneGenerator(profile, initializedAt)
Advance(now, Func<SceneGeneratorBirthRequest,bool> atomicBirth)
Complete(ticket, DeathOrBirthFailure, now) // exactly once
Suspend(); Resume(now); State
```

模块仅实现mode3；资格factory另由当前代理提供。它不查询INI/JSON、执行脚本、生成协议或自行开NPC。State返回immutable计数快照，SourceSlot与压缩SlotIndex分别保留，重复XY仍是独立槽。caller在共享gate串行调用；不是并发队列替代品。

**本地改进/差异明确：**输入Max1..32767、Reborn>=0、1..16个唯一原槽、finite且当前unsigned16/16可表达XY；拒绝时钟倒退/期限溢出与birthcallback重入；新ticket禁止重复或跨实例释放。同步birth false/throw意味着没有提交actor，立刻释放reservation，按实际dispatch+max(Reborn,1)安排重试；旧Zone异步reason1则由接收OneDie时初次Reborn排期，0可立即。同步失败时序是显式本地适配，不称字节一致的旧异步行为。callback若已提交actor再throw不满足合同，不能自动恢复这种外部状态。

定向隔离runner只编译新模块、新tests和精确ScenePoint(X,Y)值类型scaffold，不引用/重编译在线服务；`generator-isolated-test-stable.log`exit0、PASS。测试覆盖初始bulk顺序1→2→0、原槽/压缩索引、重复XY、满量与无空槽停表、500ms调用时刻的补刷、已有deadline不推迟、迟到不catchup、Suspend/fullResume、20次reason1后停表及Resume恢复、零间隔首arm/repeat下限、失败/throw释放和callback原子合同、旧/重复/篡改/跨实例ticket、immutable计数及非法输入/clock。

第一次定向执行在新增overflow测试上实际抛OverflowException而非预期输入错误，已加callback前deadline范围校验并再次通过；该修复没有修改其他业务。两个新文件单独whitespace format通过。未运行全套check或启动/重启服务，最终生产资格、数量审计与实机行为由根代理统一验证。

日历、非零range采样/当前SMP碰撞、失败网络请求恢复、动态定义修改、death/born/start/outbattle hooks和复杂活动整支事务仍保留缺口；独立生成器已闭合，不需要继续重复Zone空Execute搜索。后续按当前资料补这些职责，保留B20边界记录为历史。
