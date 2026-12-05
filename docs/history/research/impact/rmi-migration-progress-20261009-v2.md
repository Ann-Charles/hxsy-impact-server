# RMI全量归类与独立进度轴（B22）

> 2026-10-09 文档校正：本页是标题所示导出快照，注解数、codec/handling轴和待实现清单不随当前JSON回填。本轮校正快照115注解（后续以版本绑定JSON为准），见[RMI目录](../../snapshots/20261016/protocols/rmi-catalog.md)；1140注册、各批connected和成功业务子集独立计数。需要新统计时生成新批次，保留本批CSV/manifest及哈希。

日期：2026-10-09。
本报告由 `task rmi:progress` 重复计算。全量表保留当前身份及精确scope；候选、codec、拒绝处理和实机子集不合并成整体移植完成率。

## 独立分母与百分比

| 轴 | 分子/分母 | 百分比 | 含义 |
| --- | ---: | ---: | --- |
| 登记清单 | 1140/1140 | 100.00% | 只计注册清单覆盖；Inventory coverage, not handlers. |
| 已确认业务对应 | 12/863 | 1.39% | 职责对应不等于实现完成；Business correspondence, not implementation. |
| 业务研究含候选 | 58/863 | 6.72% | 排除结构顺序候选及未知项；Confirmed plus business candidates; excludes sequence candidates and unknowns. |
| 当前注解 | 107/1140 | 9.39% | 包括各种确认状态；Annotated entries, any status. |
| 线格式确认 | 100/1140 | 8.77% | 不授权相应游戏业务；Confirmed wire layout only; does not authorize gameplay. |
| codec声明 | 98/1140 | 8.60% | 以每项实现范围为准；Catalog codec declarations; exact implementation.scope applies. |
| 实机子集 | 62/1140 | 5.44% | 仅限已登记验收范围；Only the recorded clientValidation.scope; not whole feature acceptance. |
| 报文观察 | 12/1140 | 1.05% | 不等于界面或业务验收；Packet observed, not UI acceptance or successful business. |

整体移植完成率：**未定义**。业务对应只证明职责匹配；结构顺序候选不能用于生成当前消息编号、codec或处理器。
本次V15 corpus是ZoneServer内五张注册表，不代表全部V15服务端；独立MissionServer注册表研究不自动并入或扩大这里的分母。
MissionServer新发现的Mission 287项与Central 7项暂记futureInputs/pending；前者的类名集合与Zone Mission表相同，仍待核对角色、方向、wire和完整样本身份。它们没有加入本次1212项，不按跨模块factory地址去重，也不预先宣称全服务端已登记。

## 精确登记状态

- `wireStatus`：`{"confirmed": 100, "partial": 7}`。
- `semanticStatus`：`{"confirmed": 5, "partial": 99, "unknown": 3}`。
- `direction`：`{"c2s": 50, "s2c": 57}`。
- `channel`：`{"login": 6, "world": 26, "zone": 75}`。
- `implementation.codecImplemented`：`{"False": 9, "True": 98}`。
- `implementation.handling`：`{"parsedOnly": 2, "partial": 93, "rejectOnly": 2, "unimplemented": 10}`。
- `clientValidation.status`：`{"confirmedSubset": 62, "packetObserved": 12, "pending": 33}`。

这些状态来自107项注解的精确scope，不是新的全业务完成声明。未注解1033项保留unknown，而非默认认定已有codec或安全回复。

## 实际源码入口

- Login：显式入口 2/4（50.00%）；只计分派覆盖，仍需看处理范围。
- World：显式入口 15/61（24.59%）；只计分派覆盖，仍需看处理范围。
- Zone：显式入口 36/414（8.70%）；只计分派覆盖，仍需看处理范围。
- 全部当前C2S：53/479（11.06%）有显式分支；包含拒绝与只接收。

源码观察记录直接比较/is入口、初始化序列、CharacterSession与源神谓词；它不是完整C#语义分析。Login默认异常断连，World/Zone未处理项进入opaque归档，不能算业务处理。

当前源码存在限定子集：商城事务、背包/穿脱、强化kind7、普通药水、无条件NPC对话/商店开窗、登录/建角/初始化及本地跳跃。普通玩家C31053、定向技能C59811、NPC购买C56923、批量物品C5016与五个源神请求仍拒绝；C51826偏好kind7只保留接收，其余动作拒绝。

两项登记/源码差异需单独保留：World38752注解handling=unimplemented，但CharacterSession已经发送列表；C31053/C59811注解partial包含strict解析和拒绝scope，不能因此算成功攻击。工具不偷偷修改注解。

## 表与用途边界

V15五表 1212 项，其中PC 863；其余 349 项单列内部接口分母：`{"GMTool": 11, "Mission": 287, "PC": 863, "Ticket": 4, "ZoneWorld": 47}`。内部接口不是当前客户端遗漏，也不能复刻旧ID直接接线。

B21已接的本地生成候选模块见[当前生成输入](impact-generator-adaptation-b21-20261009.md)与[Mission数量控制参考](../v15/v15-mission-spawn-population-b21-20261009.md)。本地模块复用业务不等于349项旧内部消息已经逐条移植，不能据此提高packet完成率。

当前按channel+ordinal及channel+wire唯一身份登记，跨channel同wire允许；当前注册总1140不等于1129个全局不同wire编号。所有annotation必须匹配当前工厂、方向、ID、样本与原map hash；输入漂移即停止。

业务分类仅按已有analysisName/V15 class_name词法产生候选，保留匹配term/basis；它不新增业务语义。未命名保持unknown。每个当前1140项及旧1212项保留身份、对应状态、codec/handling及clientValidation精确scope。

产物目录：`work/exports/18.0.1.58_21b311448cd9/rmi-progress-b22-20261009-v2`。`impact-progress.csv`、`v15-progress.csv`可筛选；`progress.json`包含分母、来源SHA、全量记录及源码观察。新输出目录与报告均不得覆盖历史文件。

本工具不执行IDA、SQLite写入、codec生成、网络发包、运行服务或部署；未实现消息需要当前独立映射及业务模块资格后再逐项接入。
