# 当前 S002 生成资格、出生参照与 V15 生成器边界（B13）

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。本批只读规范 SQLite、既有 MCP 原始证据和当前源码；未改生产、协议、字段字典、运行服务或 IDB。

**本地初始门控仍为 391 个 actor；63 个多数量布置的原 col4 合计不能直接变成 574 个出生请求。** 已归档 V15 Zone 证据没有给出普通生成器的初次补满、point index 分配、死亡补充或事件启停消费者。本批未找到可以据此安全放开的批量生成规则。

**NPC 常驻还有具体事件生命周期缺口。** 当前测试落点旁的 placement158/159 已在创建世界前抑制。原资料 BORN 区域旁的 411/412、432/433 各有初始 1/0 的两种布置和互换宏，当前只创建初始阶段，无法执行后续切换。资料证据不能把 411/432 判成“初始默认禁生”，也不能仅凭 `5/6/7/8` 写出启停枚举。

## 样本、方法和产物

| 对象 | 身份 |
| --- | --- |
| 当前 Impact | `game.bin` 18.0.1.58，image base `0x140000000` |
| 当前模块 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SQLite URI `mode=ro` |
| S002 原始来源 | source_id193，`data/scene/S002.ini`，resource hash `24679f16d884470a`，1580 总行 |
| S002 源表 SHA-256 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| 当前生物源表 | `C_Biology.ini`，V.11 / 71 列 / 27006 行，SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| V15 参考包 SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| V15 Zone 模块 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000` |

开始前阅读 README、layout 和 server-reference-policy。先查询 `dataset/source_tables/source_layouts/field_dictionary`，再查询原始场景行。所有关联使用原 `client_key/client_id` 和源行；source_id 只定位源表，SQLite 自增 id 不当客户端身份。

新产物在 `work/exports/18.0.1.58_21b311448cd9/generator-eligibility-b13-20261009/`：

- `current-generator-audit.py` 与 `canonical-query-provenance.sql`：可复现的只读查询和统计。
- `current-generator-eligibility-audit.json`：470 原 biology 行、原事件引用、两处参照的距离、关键阶段的完整原行和来源证据。是研究快照，不是运行资料来源。
- `evidence-index.json`：新产物、复用 raw 和本批源码快照 SHA-256、实际阅读/已有覆盖边界。

本批没有新增 IDA 调用；复用已由规定 MCP 核对过完整样本身份的原响应，不声称本批重新检查 13336/13338。没有访问/猜测 Mission 端点，没有重读 Zone 的空 Execute。以下旧地址均仅指上表 V15 样本；当前布局地址仅指上表 Impact 样本。

## 当前初始资格重算

S002 globe 原文声明 V8，biology470行都是30列。按当前 `ScenePlacementPolicy` 重算，并与归档 `ai-motion-business-20261009/scene-audit-v2.json` 的459条可用源行逐条校验，placement、模板、disposition 全匹配。该归档的旧“尚无回血”等说明不作为本批当前功能结论；本批只复用行级初始资格和类型。

| 分组 | 布置行数 | col4>1 行数 | 原 col4 合计 |
| --- | ---: | ---: | ---: |
| 原始 biology | 470 | 65 | 656 |
| Catalog 可用 | 459 | 65 | 645 |
| BasicPlacement / 当前初始 actor | 391 | 63 | 574 |
| Basic type2 静态可攻击物件 | 38 | 23 | 138 |
| Basic type3 静态 NPC | 300 | 4 | 310 |
| Basic type5 普通怪资料 | 53 | 36 | 126 |

可用行抑制原因仍为 InitiallyInactive53、EligibilityConditionUnimplemented14、InvalidDefinition1；最后一条是原 placement204/source867，qty0优先于activation0。缺模板的11行未作为可用出生来源。

当前 reader `0x1411FE550` 的布局是已确认的；col4/5/13/14 的业务解释仍按 V15 候选，规范字典未升级。政策仅允许 qty>0、Reborn>=0、lifetime>=0、activation恰为0/1的有效定义；activation0、正寿命以及未实现的17/18/19/20/21/22/30非零或坏值在创建世界前暂缓。正寿命14条全部activation0，本批不放行。

`CreateSharedScene` 对未允许的行直接 `continue`，没有加入 `LocalScenePlacement`；`SharedSceneInstance` 仅为已编译 placements 分配实体。因此这些抑制是 authority 不存在该 actor，不是 AOI 隐藏。338条物件/NPC没有 AI 或巡逻启用，普通怪路线资格另行决定；本批没有改巡逻42条的现规则。

基础出生并非官方完整资格：旧 loader 还检查模板 `CanBorn(CGlobalInfoLocate)` 与 RDLimit。本批复用完整 `GameData::CBiologyData::CanBorn@0xBD16D0` 的11行代码：读取 **旧 BiologyData+328 DWORD**，若 `(value & 0xBFFFFFFF)==0` 允许，否则检查 `value & (1 << locale)`。它不是 CAIData 的 GuardRadius，也不是当前71列已映射的出生字段。旧该值来源和当前对应、locale及RDLimit业务仍有缺口，不能根据旧偏移补当前门控。

## 两处“出生点”必须区分

| 参照 | 当前原始来源 / 原文 | 本批解释 |
| --- | --- | --- |
| 本地测试落点 | `[position]` key11，source_row225，`11,466.198,437.207,20.4526,2,2,0,830,...` | `ZoneSession.SpawnX/Y` 正使用 XY；不是从 born_area 选出的出生点 |
| 原资料 BORN 候选 | `[born_area]` key1，source_row3，原field3=`97`；`[event_area]` key97，source_row210，`97,515.188,298.706,-8.48516,4,4,BORN,2.35619,...` | 同源原 key 关联和数值坐标；本批没有新增 born_area 原生消费者证明，不声称客户端必在这里出生 |

距离使用初始源 XY 和本地 `SpawnRadius=100` 作审计窗口，不是新游戏规则，也没有模拟巡逻后的 AOI。第二处单独标候选几何。

本地落点100范围有28条可用布置：26Basic、2InitiallyInactive；其中17条NPC，15Basic、2inactive。被拦住的两条恰在玩家脚边：

| placement / source_row | Biology / patrol 原 key | XY | 距本地落点 | col14 | 原事件引用 |
| --- | --- | --- | ---: | ---: | --- |
| 158 / 835 | 20339 / 156 | 467.15,438.231 | 1.398 | 0 | event825/source1369：`Event_RebornMonster 158 5 7` |
| 159 / 836 | 20340 / 13 | 466.93,438.229 | 1.257 | 0 | event830/source1374：158 `6 8`、159 `5 7`；833/source1377：两者 `6 8` |

这些是当前原文事件关联，不能把5/6自动解释为enable/disable。当前两者都不生成已经解决“所有布置无条件常驻”在此处的直接实例。

附近两条Basic NPC有hook：125/source802（Biology21387）、126/source803（21369），均col28=`821`、col29=`1`，距落点50.023/50.600。event821/source1365的内容是 `Event_If_Level 1 1 0` → `Event_RebornDialog ...` / TriggerEvent，没有 `Event_RebornMonster` 指向125/126。不能为了任务关联把它们一律禁生。其他15条Basic NPC的完整原列已列在新audit；本批未证明其中哪条因当前原生条件而应在首次创建前被抑制。

## BORN 区域附近的两组阶段资料

按原event_area97数值XY100范围有184条可用布置：156Basic、24inactive、3条件未实现、1invalid；其中NPC177条。直接 `Event_RebornMonster` 引用的Basic NPC中有7条在这个范围：279、289–292、411、432。后两条距参照仅6.364/2.438。

以下表中所有 biology/event 行均来自同一个 S002 来源、同一个上表完整源 SHA。备注文本里的活动名/年份不作资格依据。

| placement / source_row | Biology / patrol key | 初始XY | col10 / col11 | col13 / col14 | 当前 disposition |
| --- | --- | --- | --- | --- | --- |
| 411 / 1090 | 14314 / 407 | 519.077,293.668 | 0 / 885 | 0 / 1 | Basic |
| 412 / 1091 | 14315 / 408 | 519.086,293.706 | 0 / 887 | 0 / 0 | inactive |
| 413 / 1092 | 14313 / 409 | 502.475,295.01 | 0 / 0 | 0 / 1 | Basic |
| 432 / 1111 | 14858 / 430 | 516.791,296.869 | 0 / 895 | 0 / 1 | Basic |
| 433 / 1112 | 14859 / 429 | 519.474,294.265 | 0 / 897 | 0 / 0 | inactive |
| 434 / 1113 | 14857 / 431 | 499.103,291.884 | 0 / 14857 | 0 / 1 | Basic |

六行的qty=1、Reborn=0，17–27与30皆0。原 col10/11→当前native DWORD+36/+40的布局已读；这里保留列号，不宣布它们的具体触发时机。

关键宏原文（第4列）是：

```text
event881 / source1538:
#:Event_If_Monster 413 1 1:#:Event_RebornMonster 411 6 8:Event_RebornMonster 412 5 7:
event882 / source1539:
#:Event_If_Monster 413 1 1:#:Event_RebornMonster 411 5 7:Event_RebornMonster 412 6 8:

event891 / source1547:
#:Event_If_Monster 434 1 1:#:Event_RebornMonster 432 6 8:Event_RebornMonster 433 5 7:
event892 / source1548:
#:Event_If_Monster 434 1 1:#:Event_RebornMonster 432 5 7:Event_RebornMonster 433 6 8:
```

另外，event883/884（source1540/1541）检查411、读写变量881、触发881；event893/894（source1550/1551）对应检查432、变量891、触发891。事件885/886、887/888/889引用411/412动作并互相Trigger；895/896、897/898引用432/433动作并互相Trigger。新audit保存881–900实际存在的完整原行，不把Trigger中的180或4直接命名为已确认单位。

**已确认的数据事实：**两组使用不同placement、模板、巡逻、检查对象和变量，初始每组一个1、一个0；原文本安排相反的 `5 7` 与 `6 8` 动作。可称为两组独立阶段资料的候选，不能合成一次全局NPC开关。

**仍待验证：**`If_Monster 1 1` 检查的是存活数、状态、某玩家条件还是其他值；`If_RebornMonster 5 0` 与5/6、7/8实际枚举；触发是否全场景共享、角色私有、区域事件或任务路由；活动开放日历、首次事件入队者、外部启停是否更新原col14。原col14=1本身不支持把411/432默认禁生，循环动作文本也不证明它们应永久存在。

**当前缺口：**authority创建411/432和413/434、不创建412/433；没有场景宏执行器改变这些关系，所以无论后续玩家行为或事件状态如何，初始实体会保持存在。只清AOI、按名字过滤、把受击死亡计数直接当 `If_Monster` 的值，均不能还原该业务。

## 全场 Basic 的事件与未知参数边界

369条原scene_event中，`Event_RebornMonster` 出现122次，引用58个placement key；其中14个Basic（全为type3）受到直接动作引用：

```text
269/source952
279/source967; 289/source968; 290/source969; 291/source970; 292/source971
362/source1041; 364/source1043; 366/source1045; 368/source1047; 370/source1049; 372/source1051
411/source1090; 432/source1111
```

这是原字符串关联，不是这14条初始出生全部错误的证明。没有直接动作引用也不证明没有跨表/动态条件。本批不按这些key建黑名单。

Basic有70条原col28非空/非0、69条col29非0，合并hook的NPC64条。hook可以控制对话、成就或其他行为，不能泛化为出生条件。Basic未消费的原23/24列非零仅placement200/source872、201/source873（type5，各为40323/40328重复列表）；25/26/27均0。该列表在旧端写入RebornInfo vector+0x68，在当前读为DWORD槽和vector+200，本批未恢复业务；不称附属数量、随机出生点或补刷限制。

当前 source col8为float+28、col9为float+32，旧普通对应Z与朝向，**不是出生width/height**；col15/16在当前读为字符串+88/+120，不能按`M001`或备注名称决定活动门控。已由生物类型限制物件/NPC不自动移动，不能靠猜这些字符串继续删常规NPC。

## 纯 Zone 已有证据能确定什么

| 职责 | 已读 V15 消费者 | 可实现边界 |
| --- | --- | --- |
| 定义身份 | `GetAllRebornMonsterInfo@0x880FA0`，既有普通加载窗口 | handle由map16/placement16打包；模板、巡逻独立。仅参考身份分离，不复制16位到当前 |
| 每条命令的出生数量 | incoming Reborn `0x8233C0` 普通窗口 | 调一次BornMonster，返回一个actor或null；没有MaxAmount补满公式 |
| 命令位置与point index | `0x8233FA–0x823441` | 中心XY/Z、direction、width/height和point_index来自已收到的命令；**Zone不是这些point index的分配者** |
| 位置抽样与校验 | BornMonster `0xA4DB20` 普通位置/失败窗口 | width0固定中心；矩形/圆形和最多11候选；边界、地形、fakeblock验证，失败反馈reason1 |
| actor身份与锚点 | `0xA4DEB4–0xA4E07E`、`0xA4E4E2–0xA4E52D` | 独立分配actorId；保存point index、实际出生点、回程锚点和handle，登记索引、AI/OnAddDone |
| 特殊额外数量 | `0x8238AF–0x823940` | 依赖node+E0等资格，writer未闭合；不是MaxAmount普通批量入口 |
| 显式召唤amount | `CEventDelayBornMonster@0xD05810` 的既有完整普通循环窗口 | 已有明确amount的召唤命令；ctor来自SummonMonster，不能拿作静态placement补满 |
| 删除/清理 | SetRebornResult `0x825D40`、ClearMonsterByHandle `0x60D850` | 真实add/modify/remove回包及按handle清实体；不能凭其0/1/2解释场景5/6/7/8 |
| 下一次出生排期 | 死亡报告serializer `0x7D6120`，Zone同类Execute `0x7D57A0`为空 | live/pending/数量/失败/下一deadline职责停在Mission非空消费者 |

当前 `SceneBiologyPlacement` 保留原key/source_row、XY、模板、巡逻和完整RawFields；`SceneSpawnDefinition`保留数量/重生/寿命/初始值及unsupported列。当前Runtime只将一次固定XY和placementId送入world；world constructor拒绝重复PlacementId，用局部nextId连续创建一个actor。它没有generator registry、动态出生API、pointIndex、birthGeneration或pending状态。因此现在同时缺“排期算法”和“多个generation的authority接口”，不能只把构造foreach变为qty循环。

已确认的源XY可以继续作为现有单次固定点本地出生候选；不能宣称随机范围/碰撞地图已经恢复。Patrol.SourceSlot是路线槽，不是generator point_index，出生不能写成路线第一个目标。缺Mission数量控制时，本批不新增一个只有固定XY但没有实际调用者的生成模块。

## 精确下一消费者与安全后续

既有 `spawn-event-runtime` 的精确符号/字符串研究未定位 `Event_RebornMonster`、`Event_If_Monster` 的非空宏消费者。本批复核这些归档和报告，没有新的精确Zone入口可直接补读。不能据搜索未命中宣布整个Zone不存在宏，也不能把控制命令`TC_SetRebornMonster@0x902720`与宏同名部分当同一个消费者。

最短后续契约仍是实际Mission模块中的命令注册/非空Execute和宏表：

1. **死亡/出生失败输入**：已证旧serializer `0x7D6120` 写 server ushort、node ushort、handle int32、reason char、killer int32、pointIndex short。必须读Mission如何维护live/pending、分别处理reason0/1、何时补满/起算/取消。Zone Deserialize `0x7D60B0`可作接口定位，不能代替实际执行。
2. **初始生成和启停**：Set/Modify/Remove生成器实际消费者，包括col14首次读取/写回、MaxAmount/RebornSeconds、locale/RDLimit资格、pointIndex产生、失败重试。Zone Set `0x7D5820` / Remove `0x7D5880`为空；main已证连接实际使用MissionServerIP/Port。没有端点就不猜Mission VA或切IDB。
3. **411/432宏分派**：从实际Event_RebornMonster、Event_If_Monster、Event_If_RebornMonster注册和参数解码，证明5/6、7/8、1/1、5/0；跟到宏如何影响generator与existing actors，以及scope和事件变量881/891。只有该链闭合才接通一般事件/死亡计数，不能先按宏名造枚举。
4. **本地authority生命周期**：已有死亡报告/注销控制流足够支撑独立死亡终态journal、关系清理和延后注销候选，见[B12报告](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md)。新生必须新actorId/new controller/new HP与threat状态，跟原source identity独立；这些本地职责不等于补刷。

当前可以保留原数据诊断、单次固定出生和已有资格过滤，并新增“受生成宏动作引用 / 尚未执行事件生命周期”的审计项。不能把诊断直接变成全部抑制。若后续明确采用本地替代排期，应另写本地策略（初次数量、pointIndex、位置、零延时、失败重试、取消、instance终止），不称V15完整还原；本批没有实施该替代策略。

验证：只读脚本运行成功，459条源行资格与归档逐条一致；记录源哈希、原key、完整关键phase原文和源码快照。没有生产变更，不运行重复全套测试。本批停止在已有跨Mission边界，未重复扫描空入口。
