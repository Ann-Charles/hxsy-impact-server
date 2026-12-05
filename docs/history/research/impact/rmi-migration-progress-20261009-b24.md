# RMI全量归类与独立进度轴

> 2026-10-09 文档校正：本页是标题所示导出快照，注解数、codec/handling轴和待实现清单不随当前JSON回填。本轮校正快照115注解（后续以版本绑定JSON为准），见[RMI目录](../../snapshots/20261016/protocols/rmi-catalog.md)；1140注册、各批connected和成功业务子集独立计数。需要新统计时生成新批次，保留本批CSV/manifest及哈希。

日期：2026-10-09。
本报告由 `task rmi:progress` 重复计算。全量表保留当前身份及精确scope；候选、codec、拒绝处理和实机子集不合并成整体移植完成率。

## 独立分母与百分比

| 轴 | 分子/分母 | 百分比 | 含义 |
| --- | ---: | ---: | --- |
| 登记清单 | 1140/1140 | 100.00% | 只计注册清单覆盖；Inventory coverage, not handlers. |
| 已确认业务对应 | 12/863 | 1.39% | 职责对应不等于实现完成；Business correspondence, not implementation. |
| 业务研究含候选 | 58/863 | 6.72% | 排除结构顺序候选及未知项；Confirmed plus business candidates; excludes sequence candidates and unknowns. |
| 当前注解 | 114/1140 | 10.00% | 包括各种确认状态；Annotated entries, any status. |
| 线格式确认 | 107/1140 | 9.39% | 不授权相应游戏业务；Confirmed wire layout only; does not authorize gameplay. |
| codec声明 | 105/1140 | 9.21% | 以每项实现范围为准；Catalog codec declarations; exact implementation.scope applies. |
| 实机子集 | 62/1140 | 5.44% | 仅限已登记验收范围；Only the recorded clientValidation.scope; not whole feature acceptance. |
| 报文观察 | 13/1140 | 1.14% | 不等于界面或业务验收；Packet observed, not UI acceptance or successful business. |

整体移植完成率：**未定义**。业务对应只证明职责匹配；结构顺序候选不能用于生成当前消息编号、codec或处理器。
本次V15 corpus是ZoneServer内五张注册表，不代表全部V15服务端；独立MissionServer注册表研究不自动并入或扩大这里的分母。
MissionServer新发现的Mission 287项与Central 7项暂记futureInputs/pending；前者的类名集合与Zone Mission表相同，仍待核对角色、方向、wire和完整样本身份。它们没有加入本次1212项，不按跨模块factory地址去重，也不预先宣称全服务端已登记。

## 精确登记状态

- `wireStatus`：`{"confirmed": 107, "partial": 7}`。
- `semanticStatus`：`{"confirmed": 5, "partial": 106, "unknown": 3}`。
- `direction`：`{"c2s": 55, "s2c": 59}`。
- `channel`：`{"login": 6, "world": 26, "zone": 82}`。
- `implementation.codecImplemented`：`{"False": 9, "True": 105}`。
- `implementation.handling`：`{"parsedOnly": 2, "partial": 103, "unimplemented": 9}`。
- `clientValidation.status`：`{"confirmedSubset": 62, "packetObserved": 13, "pending": 39}`。

这些状态来自114项注解的精确scope，不是新的全业务完成声明。未注解1026项保留unknown，而非默认认定已有codec或安全回复。

## 实际源码入口

- Login：显式入口 2/4（50.00%）；只计分派覆盖，仍需看处理范围。
- World：显式入口 15/61（24.59%）；只计分派覆盖，仍需看处理范围。
- Zone：显式入口 36/414（8.70%）；只计分派覆盖，仍需看处理范围。
- 全部当前C2S：53/479（11.06%）有显式分支；包含拒绝与只接收。

源码观察记录直接比较/is入口、初始化序列、CharacterSession与源神谓词；它不是完整C#语义分析。Login默认异常断连，World/Zone未处理项进入opaque归档，不能算业务处理。

本轮四条Zone请求的处理与验证范围直接来自本次 `progress.impact` 登记：

| 当前身份 | handling | codecImplemented | implementationScope | clientValidation | clientValidationScope | sourceDispatch |
| --- | --- | --- | --- | --- | --- | --- |
| Zone:5/C31053 | partial | true | Successful mode0 ordinary class4 level1 player-to-qualified-current-type5 biology candidate, with mapped real type9 main axe or qualified unarmed equipment projection. Current body KFM1020/1320 and Motion hit keys, full gear/strengthening/Fury attack composition, pure pre-trigger validation, Fury trigger/alive check, actual atomic wear and post-receipt timed HP/threat/death/S219 are connected. Mode2 cancels own pending cuts. Mode1, other weapon/effect/level families and full rewards remain gaps; real-client acceptance is pending. | pending | Focused current resource/atomic wear/ordinary planner checks support this successful subset. Final integrated task check and local real-client weapon/strengthening/Fury combat acceptance are pending; no complete ordinary family or full official formula equivalence is claimed. | explicit_branch |
| Zone:9/C59811 | partial | true | Successful qualified normal learned skill51501 (狂斩): class4 level1 with an actual eligible type9 two-handed axe, current master/formula/animation/timing inputs, cast validation, cooldown and actor gate, native start/action, first-impact Fury trigger and atomic weapon wear, post-receipt damage/HP/threat/death, current result and V15-adapted Fury resource/tier/decay/area/reduction consumers. This is a partial gameplay family; skill51502 area casts, other classes/levels and complex effects remain unsupported; refusal branches are not completion. | pending | Current Impact MCP/resources/capture mapping and focused candidate-core/transport checks support this real successful subset. Final integrated task check and local real-client skill/Fury acceptance remain pending; no whole-family or full-suite pass is claimed. | explicit_branch |
| Zone:21/C56923 | partial | true | Ordinary coin1 purchases: plain current type57/58 and mapped quality4 ordinary weapons type7..27. Canonical global-mask native indices, saved live NPC context, independent six quality bytes, weighted unique-key combo selection (empty pools valid), durable SQLite instance/gold transaction, then S17962/S30580/S49136. NPC10210/store514 has 18 native goods and axe110178 at index2. Other grades, currencies, nonzero unmapped conditions, lifetime branches, sale and buyback remain gaps; equipment combo combat consumers are a separate pending chain. | pending | B24 isolated native TCP checks cover NPC10210/store514 index2, slot/gold/completion ordering, full-bag rollback and unchanged random instance on reconnect. A separate store identity reuses canonical goods/policy to verify that the engine is not hardcoded to store514. Actual Impact purchase/display acceptance remains pending; the old runtime rejected these clicks as UnresolvedIndices. | explicit_branch |
| Zone:342/C5016 | partial | true | Successful current type57 zero-cast/zero-cooldown self-use with empty controls and only fixed positive instant macro8006 personal currency rewards. SQLite atomically consumes the full quantity and updates current key2/4/7/14 balances; S17962 and S30580 follow commit. Experience/mastery/account rewards, mixed effects, type62/type104 and other quantity-use families remain gaps. | pending | Current selector/fields/currency consumer MCP evidence and independent atomic short checks passed; real Impact quantity dialog, inventory and CoinWnd refresh remain pending. | explicit_branch |

上述声明按当前注解输出，不预设成功或拒绝。World38752及其他记录也以全量表中的handling、implementationScope、clientValidationScope与源码观察为准；工具不自动判定登记与源码的语义差异，也不把显式分派或partial登记计为整条业务完成。

## 表与用途边界

V15五表 1212 项，其中PC 863；其余 349 项单列内部接口分母：`{"GMTool": 11, "Mission": 287, "PC": 863, "Ticket": 4, "ZoneWorld": 47}`。内部接口不是当前客户端遗漏，也不能复刻旧ID直接接线。

B21已接的本地生成候选模块见[当前生成输入](impact-generator-adaptation-b21-20261009.md)与[Mission数量控制参考](../v15/v15-mission-spawn-population-b21-20261009.md)。本地模块复用业务不等于349项旧内部消息已经逐条移植，不能据此提高packet完成率。

当前按channel+ordinal及channel+wire唯一身份登记，跨channel同wire允许；当前注册总1140不等于1129个全局不同wire编号。所有annotation必须匹配当前工厂、方向、ID、样本与原map hash；输入漂移即停止。

业务分类仅按已有analysisName/V15 class_name词法产生候选，保留匹配term/basis；它不新增业务语义。未命名保持unknown。每个当前1140项及旧1212项保留身份、对应状态、codec/handling及clientValidation精确scope。

产物目录：`work/exports/18.0.1.58_21b311448cd9/rmi-progress-b24-final-20261009`。`impact-progress.csv`、`v15-progress.csv`可筛选；`progress.json`包含分母、来源SHA、全量记录及源码观察。新输出目录与报告均不得覆盖历史文件。

本工具不执行IDA、SQLite写入、codec生成、网络发包、运行服务或部署；未实现消息需要当前独立映射及业务模块资格后再逐项接入。
