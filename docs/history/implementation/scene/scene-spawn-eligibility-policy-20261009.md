# 当前场景出生资格与物件巡逻修正

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。**已接入：出生资格和巡逻资格分开，木箱、土堆及普通 NPC 不再因为有位置路线或可攻击标记而自动移动；未启动及尚无消费者的条件出生不变成常驻实体。**
这是使用当前资料映射的有限本地候选策略。V15 普通生成器的跨服务初始启用、存活数量与补充排期尚未闭合，本文不把这些业务含义登记成 Impact 已确认字段。

## 样本、读取方式与原始产物

当前模块 `game.bin`，Impact `18.0.1.58`，base `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 以只读连接查询，先查 dataset、source_tables、source_layouts 与 field_dictionary，没有更新库或建立运行资料副本。

V15 参考模块 `ZoneServer`，ELF64，base `0x400000`，SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
参考包 SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
以下 V15 地址/RVA 只属于此样本，不能作为当前协议或字段偏移使用。

开始前分别执行 `uv run --frozen task ida:check` 与 `uv run --frozen task ida:check -- --port 13338`，均成功。
只通过项目 `ida:read` 显式访问 Impact 13336 与 V15 13338，identity 断言模块、完整哈希和基址。
没有修改、移动或关闭打开中的 IDB。

本批原始产物：

- 当前：`work/exports/18.0.1.58_21b311448cd9/spawn-ai-policy-20261009/`。
- V15：`work/exports/v15-server_ff7e039fe330/spawn-ai-policy-20261009/`。
- 共享运行与五分钟静态审计：`work/exports/18.0.1.58_21b311448cd9/scene-business-20261009/`。

`biology-loader.json` 和 `scene-biology-loader.json` 保留完整页的分页状态；本结论只使用已覆盖的对应标量窗口，没有宣称恢复其所有尾部分支。
`monster-template-loader.json` 的尾段另以 `monster-template-loader-tail.json` 补读。
V15 `CBiologyQuery::Deserialize@0xBD1A80` 的反编译失败仍原样归档，未用其缺失内容映射业务字段。
两个类型接口调用失败/无结果也原样保留；没有修改类型系统绕过，类型名猜测未进入实现。

## 当前布局已确认，生成业务为候选

当前 `0x1411FE550` / RVA `0x11FE550` 的 scene biology 读取器顺序读取以下源列。
`globe_data` 原列4保存 `V8` 等布局标记；S002 是 V8、30列，S201 是 V6、29列。
当前读取器在版本≥5插入原列8，在版本≥6插入原列18，在版本≥8追加原列30，因此 V6/V7 与 V8 的前29列位置相同。
本地只接这三个已映射版型；未知、缺版本、短行保留来源并拒绝基础出生。

| 原列 | 当前对象写入点 / 地址 | V15参考与本地采用边界 |
| --- | --- | --- |
| 4 | DWORD `+12`，`0x1411FE71A` | V15 `info+6` MaxAmount；本地仅要求正值并保留定义，仍不复制最大数量个实体 |
| 5 | DWORD `+16`，`0x1411FE73B` | V15 `info+8` RebornSeconds；本地保留非负值，不伪造死亡后补充排期 |
| 6/7 | float `+20/+24`，`0x1411FE74A/756` | 当前已确认绝对 XY，原点和巡逻目标分别保存 |
| 13 | DWORD `+52`，`0x1411FE7F3` | V15寿命秒数；正值需要实体期限消费者，当前基础常驻入口拒绝 |
| 14 | ushort `+56`，`0x1411FE814` | V15只确认转bool写`info+48`；本地候选采用1允许基础出生、0等待显式启用，其他值拒绝 |
| 17/18 | DWORD `+60/+64`，`0x1411FE84B/873` | 未恢复生成业务消费者；非零/坏值暂不作无条件出生 |
| 19/20 | DWORD `+152/+156`，`0x1411FE891/8B5` | 当前原数值有成对区间，未命名为月日或任务级别；非零隔离 |
| 21/22 | ushort `+160` / DWORD `+164`，`0x1411FE8D9/8FE` | 未恢复生成业务消费者；非零/坏值隔离 |
| 28/29 | vector `+168` / DWORD `+192`，`0x1411FEA96..B29` | 事件列表和原标量存在，但单凭此处不证明出生条件；保留基础出生、记录有hook |
| 30 | DWORD `+196`，`0x1411FEBB5` | V8附加参数，当前非零条目消费者未实现，隔离并保存原列 |

V15读取链 `CBiologyDBO::GetAllRebornMonsterInfo@0x880FA0` / RVA`0x480FA0` 的列映射与完整边界见[生成点定义](../../research/v15/v15-spawn-definition-reconstruction.md)。
该样本 col14 的实际初始/补充消费者仍在外部生成服务边界，**本地的 col14 gate 是保守候选，不是 V15 或 Impact 已完全确认的启用算法**。
未知控制参数隔离属于本地策略，后续读到消费者后应替换为对应通用状态机，而不是按具体NPC ID放行。

## 为什么木箱与土堆移动

修正前生成器将全部关联到定义的场景布置实例化，再将每个有 mode3 多点路线的存活实体交给统一时间插值器。
当前 `C_Biology` 原列11/type 的映射已由同样本加载器与224条官服生成包确认：type2含木箱、土堆等可攻击物件，type3是已观察普通NPC，type5是已观察普通怪物。
type2也可有攻击目标bit0，这个位参与目标关系，不能作为自主移动开关；见[目标关系](scene-target-relations.md)。

当前 mode3 路线的已读消费者用于玩家地图查位，它会随机选位置候选，不是服务器怪物AI执行器；见[巡逻边界](../../research/impact/impact-patrol-policy.md)。
V15 `CAI::Init@0xA73A80` / RVA`0x673A80` 则按生物虚类型筛选，只有满足具体类型分支的实体才绑定生成点路线并将状态切到 Roam（`0xA73C29`）；其余保留构造器的 Idle。
证据来自 `work/exports/v15-server_ff7e039fe330/scene-ai-20261009/ai-enable-control.json`。
不能把这些旧虚类型值直接转换成当前原列11的枚举，但已确认“路线存在”与“启用AI”是独立判断。

本地 `ScenePlacementPolicy.Evaluate` 先判断出生，再判断巡逻。
只有当前type5和已支持mode3的两处以上不同有效点启用现有候选巡逻；type2、type3及其他类型保持静止。
未知type仍保留固定基础实体，不猜NPC、敌对或AI类型。
`LocalScenePlacement.PatrolEnabled` 默认false，运行时及位置计算器都检查它，因此调用者即使提供路线也不会自动启用。
这是首批修正边界，带明确当前AI启动配置的移动NPC、独立随机游走、追击/战斗/返回仍应分别接消费者；现有mode3顺序循环仍是本地候选，不是官服AI复刻。

## S002审计结果与被抑制对象

复用生产 `ClientSceneCatalog` 和 `ScenePlacementPolicy` 的只读 C# 审计保存在 `policy-catalog-audit.json`。
S002原始470条中459条关联有效定义，11条缺定义沿用Catalog诊断。
有效定义对应的391条进入基础出生；68条抑制，每条保存placement key、原source_row、模板ID与reason。

| 分类 | 原关联布置 | 基础出生 | 候选巡逻 |
| --- | ---: | ---: | ---: |
| type2物件 | 38 | 38 | 0 |
| type3 NPC | 359 | 300 | 0 |
| type4未知/环境类型 | 9 | 0 | 0 |
| type5普通怪 | 53 | 53 | 41 |
| 合计 | 459 | 391 | 41 |

68处原因是：53处初始标量0；14处未实现资格参数；1处数量定义0。
源col14=0实际上共有54处，但placement204/source_row867、biology20335同时有col4=0，先命中数量校验，故记为 InvalidDefinition 而不重复记 InitiallyInactive。
这解释了54个原零值与53个单一抑制reason的差异。

典型可复核源行：

- placement52–58与177引用20269，col13=5、col14=0，是通过事件切换的短寿命伐木工；基础入口不再永久显示它们。
- placement49/52在原场景事件中存在 `Event_If_Monster 49 3 0 → Event_RebornMonster 52 5 7` 与后续52停用关联；本地尚无这个事件执行器，不能据宏文本直接完成开关。
- 9处冬幕树类布置col14=0全部等待显式启用，未按名称/模板ID硬编码。
- 12处有效初始NPC有col19/20非零，2处有col30非零，保留未知资格参数并抑制，而不把活动来源当永久开放。
- col28/29非零本身不抑制：placement89/event821是条件对白，placement90/event824是成就处理，其他hook含任务检查。它们不证明NPC只能条件出生，300处基础NPC因此仍保留。

当前type2土堆/箱子和300处基础NPC在共享实例五分钟推进审计中坐标不变，普通怪物41条路线仍被启用；原始位置覆盖与AOI规则没有因观察者移动而改写出生点。
真实客户端视觉与具体活动、任务显隐仍待复测，不能据五分钟本地审计宣称所有条件出生或NPC AI已还原。

附带版型审计：S001关联811→基础379，S101关联37→基础31，S201关联85→基础82（V6）。
这些数字说明当前保守策略覆盖及被隔离规模，不是官服在线数量。

## 实现和验证

- `Domain/ScenePlacementPolicy.cs` 定义typed候选生成参数、出生/巡逻资格、独立reason与原列诊断。
- `ClientSceneCatalog` 从同一规范库的globe_data和biology读取，不更改源表或字段字典；`SceneBiologyPlacement`同时保留原字段与typed候选。
- runtime只编译允许基础出生的定义，保留抑制诊断和数量，并显式传递PatrolEnabled。
- Catalog/策略合成验证覆盖对象攻击位与巡逻分离、NPC事件hook保留、初始0拒绝、未知资格/寿命/版型拒绝、V6/V7/V8列位与HP/等级独立读取。
- 服务端构建0警告0错误；策略与Catalog测试通过，综合check及共享runtime回归由主任务统一执行。

当前仍是一条基础布置对应最多一个初始actor，MaxAmount与RebornSeconds保留为有来源的候选字段。
本批没有实现生成器0..N存活集合、普通死亡补充、场景宏显式启用或按角色任务状态的私有可见层；这些应在既有共享权威/AOI边界上继续恢复。
