# Impact 场景生成字段与限时 NPC 能力边界（B20）

日期：2026-10-09。本批只读规范资料库、当前源码与规定 MCP；未改生产、数据库、运行进程或既有归档。

**当前原列4/5/13/14的装载布局足以继续作为生成配置的 typed 输入；数量、重生秒数、实体寿命与初始启用的业务含义仍分别标为 V15 候选。** 新增当前实证是：原列14的 WORD 非零参与 NPC 地图列表准入。该列表分支没有创建实体、修改生成器、维护活体数或安排补刷，不能升级为当前生成器启停算法。

**14条正寿命候选来自原列13，全部原列14=0，且全部属于当前 type3 NPC。** 原列18是另一个 DWORD，S002 全470行均为0；它不是寿命字段。现有 type5 死亡清理不覆盖这14条，不能在未来解除启用门控时顺带宣称限时 NPC 注销已经实现。

## 身份与读取范围

| 对象 | 本批核对身份 |
| --- | --- |
| 当前模块 | `game.bin`，Impact / 源神启动18.0.1.58，image base `0x140000000` |
| 当前模块 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 当前规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SQLite URI `mode=ro` |
| 本批规范库前后 SHA-256 | `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，一致 |
| S002 来源 | source193，`data/scene/S002.ini`，resource hash `24679f16d884470a` |
| S002 原文 SHA-256 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| Biology 来源 | source17，`C_Biology.ini`，V.11 / 71列 / 27006行 |
| Biology 原文 SHA-256 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |

先读 README、layout、[参考适配规则](../../snapshots/20261016/project/server-reference-policy.md)与B13–B19生成缺口；执行 `uv run --frozen task ida:check` 成功，然后 `task ida:read` 在默认13336查询实际模块、完整输入哈希和基址，三个断言均通过。没有访问 V15 新端点、IDB 文件、游戏进程或客户端 UI。

先查询 `dataset/source_tables/source_layouts/field_dictionary`，再按同一 source193 查询 `scene_biology`。S002 globe 原列4=`V8`，biology 470行、30列。SQL只归档聚合分布、14条限时来源与其3个生物定义，没有全量复制场景或AI资料。字段字典未升级；运行定义继续由现有 hash-checked `ClientResourceCatalog/ClientSceneCatalog` 查询规范库。

新原始目录：`work/exports/18.0.1.58_21b311448cd9/scene-spawn-fields-b20-20261009/`。原件、窗口范围与SHA见 `evidence-index.json`；校验见 `validation-manifest.json`。

## 当前装载与存储布局（已确认）

复用B14完整897行的 `SceneQuery::LoadRebornMonster` 读取器 `0x1411FE550`，本批只重新查询需要核验的精确汇编窗口。下面 VA/RVA 都只属于上述当前样本，RVA为VA减`0x140000000`。

| 原列 | 当前写入点 | 当前已确认事实 | 候选业务与限制 |
| --- | --- | --- | --- |
| 1 | record DWORD+0 | 原 placement key，登记 SceneData+240 map | 不等同运行 actor ID |
| 2 | record DWORD+4 | 原 Biology key，另登记 SceneData+256 分组 | 定义引用与实体数量分开 |
| 4 | `0x1411FE71A`，DWORD+12 | `EAX`写入；没有在此按数量创建actor | V15 MaximumAmount候选；不能继承旧ushort宽度 |
| 5 | `0x1411FE73B`，DWORD+16 | `EAX`写入；此装载链没有重生排期 | V15 RebornSeconds候选；当前时间单位/起算点未闭合 |
| 13 | `0x1411FE7F3`，DWORD+52 | `EAX`写入，和原列18分开 | V15出生后寿命秒数候选；不是补刷截止 |
| 14 | `0x1411FE814`，WORD+56 | 取`AX`保存；下述当前NPC列表检查非零 | 本地初始0/1启用门控仍为候选；UI非零不等于服务端启用规则 |
| 18 | `0x1411FE873`，DWORD+64 | 版本≥6才读取，独立`EAX`写入 | 未命名，不能改称寿命 |

精确装载窗口在 `exact-spawn-stores-and-activation-gate.json`。对应整数转换 `0x140201E08` 本批完整39行：实际调用 CRT `parse_integer<unsigned long,...>`，返回uint32，再由各写入点保存DWORD或低16位。不能把这个 helper 简写为已证明的 signed `atoi`；本批没有复刻它的所有坏值/空串转换分支。本地严格非负int解析与0/1门控是更窄的接入政策，不是原生转换的完整复制。

完整原件的行657–714说明 record按其首DWORD插入 SceneData+240 的 tree，节点+40保存该record；同key已有record会先销毁旧值再替换。行726–823又按record+4的Biology key加入SceneData+256的指针vector。加载的资料索引和当前在线实体索引不能混用，资料key数/指针vector长度不能当活怪数。

## 原列14的实际当前消费者

复用B15完整302行的 `0x140CDB630` 与真实 SceneData 转发包装，新增本批局部反编译和精确ASM交叉核对：

1. 遍历 SceneData+240；tree node+40取出同一biology record，record+4查询当前生物定义。
2. 生物 type排除5、2，模板flags排除mask`0x4000`，随后检查record WORD+56非零；还有当前资料/客户端状态资格helper，本批不替它们命名。
3. 原生 `0x140CDB733` 为`xor eax,eax`，`0x140CDB735` 为`cmp ax,[rsi+38h]`，`0x140CDB739` 为`jz 0x140CDBB38`，零值直接跳过该列表项。`rsi`对应上述record。
4. 后续构造88字节地图列表项，保存名称、XY、列表分类结果等；不是实体创建、RMI出生发送、死亡注销或调度操作。

这条路径是**NPC地图列表资格**。当前另一完整322行的 `0x140CDAFC0` 怪物资料列表使用同一biology map，但没有该WORD+56门控；不能把前者推广为所有生物的出生规则。

当前NPC列表还将record+152/+156（原列19/20）拆成三个整数分量并保存原值，表达式包括`value/100%100-1`和`value%100-1`。这是新增可复核的分量保存证据；本批没有读到最终日历比较/有效日期规则，不据数值形状解除现有非零资格隔离。

原始 `npc-list-activation-word-consumer.json` 中v1汇编定位把`xmmword`列表写入误当`word`候选；v2严格匹配又漏掉由`AX`确定宽度的`cmp ax,[...]`。两份结果原样保留，不作缺失/语义证明。准确门控依据 `activation-native-v3.json` 的`0x140CDB735`窗口以及对应反编译。函数开头`[rcx+38h]`的byte标志属于窗口对象，也不是source record。

## S002资料与能力资格

| 范围 | 原资料统计 |
| --- | --- |
| 原列4数量 | 0×1、1×404、2×13、3×20、4×14、5×8、6×1、7×8、8×1；65条>1，原总和656 |
| 原列5参数 | 374条0、96条正值；值含1/2/3/4/5/6/10/20/30/180/3600/108000，不凭值大小推单位 |
| 原列13寿命候选 | 0×456、5×8、6×5、10×1 |
| 原列14门控值 | 0×54、1×416；没有其他原值 |
| 原列17/18 | 各470条0 |
| 当前B19已编译范围 | 391实体；63处数量>1，候选容量574；仍为一布置一实体 |

391/574沿用哈希绑定的B19生产审计及[B13逐行资格复核](../../implementation/scene/generator-eligibility-b13-20261009.md)，不将470行总量656、459可用资料量645与已编译容量574混为同一口径。本批没有运行新scene audit或全套测试。

14条正寿命来源均qty1、activation0、原17/18为0；原placement与source_row如下：

| placement / source_row | Biology /当前原type | 原列13 | 原列5 |
| --- | --- | ---: | ---: |
| 52–58 /732–738，177/852 | 20269 / type3 | 5 | 3600 |
| 268/951 | 21429 / type3 | 10 | 0 |
| 303–307 /982–986 | 44583 / type3 | 6 | 0 |

3个Biology定义分别是source17的6080、7204、18625行；其原列11全部3、原列7全部1。精确查询、相关字段字典和来源在 `positive-lifetime-biology-capability-audit.json`。这里的type来自当前已确认的Biology读取映射，不用V15虚类型11替代当前type3。

## 可接入范围与独立控制缺口

已有 `SceneSpawnDefinition` 可以继续承载原4/5/13/14的候选参数，来源须绑定map key、placement原key/source_row、scene版型、源字段数、game/packageindex/source hash及原字段。未来若扩展纯资料record，可分别保留DWORD原值和WORD原值、原串/空值标记；非空坏值、溢出、重复key与不支持版型应保留诊断，不通过截断意外变成允许出生。当前支持V6/V7的29列与V8的30列仍按当前装载版本分支，不能单凭相同列数开放新版型。

业务可按[参考适配规则](../../snapshots/20261016/project/server-reference-policy.md)采用已经闭合的V15模块，不要求客户端自身实现服务端AI/调度后才做C#候选。可复用的寿命规则见[V15定义与期限](../v15/v15-spawn-definition-reconstruction.md)及[普通死亡/期限](../v15/v15-death-spawn-runtime-reconstruction-20261009.md)：寿命属于一次已允许出生的incarnation，由期限事件进入统一结束链；刷新等待属于生成定义/补充排期，两者独立。旧整秒严格比较、特殊类型/状态位与旧单位均须明确标注候选，不提升为Impact已确认算法。

但本批仍没有当前/已授权参考的完整普通生成器数量补满、pointIndex分配、死亡后补刷及场景Reborn启停参数switch契约。B15 Transport消费者不补作这些证据，既有411/432阶段互换与158/159抑制状态保持。

以下缺口可以独立审计或建设本地控制接口，不需要继续泛扫客户端：

- **能力审计**：在出生决定之外，单列“限时实体结束能力”和“补刷能力”。本次14条虽然首先因activation0暂缓，仍应显示type3且缺限时NPC结束能力，避免未来显式启用时变成永久演员。不能直接挂目前仅type5的死亡清理profile。
- **数量审计**：同时展示原配置容量、已编译实例数和已存活/已注销实体数；AOI隐藏、尸体、资料表条目与注销不能混算。现有574容量只作诊断，不自动复制为574个actor。
- **受控资格**：未来enable接口须由共享authority执行，重验当前源hash、完整版型、模板、未命名资格和所需生命周期能力；disable需取消未结算攻击/寿命/补刷并按已确认当前Remove链同步。只改连接AOI列表或静态地图列表不能关闭共享实体。
- **来源交接**：`ZoneSceneRuntime.CreateSharedScene`目前先执行策略，再生成不带`SceneSpawnDefinition`的`LocalScenePlacement`；`SharedSceneInstance`只为已通过的有限布置各建一个实体。这足够当前固定初始世界，但未来generator controller必须另持规范资料来源与候选定义，不能从现有actor外观/HP反推生成配置。
- **重复与失效**：本地控制应以map/placement及incarnation区分定义与实体，重复enable/disable幂等，过期deadline和旧generation回调不影响新实体。当前没有此动态生成接口，本项是具体接入约束，不宣称发现现有接口正在误补刷。

结论：本批增加当前NPC列表非零门控的实证与14条type3限时能力审计；没有足够证据放开其初始资格或新增补刷。生产、协议注解、公共进度及运行状态均未改。
