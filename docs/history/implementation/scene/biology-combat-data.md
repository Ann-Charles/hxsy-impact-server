# 当前Impact生物战斗资料映射（B06）

> 2026-10-09 文档校正：本批只接模板HP。模板等级后续在[等级映射](biology-attributes-and-level.md)确认，攻防输入与候选合成见[B13](../combat/ordinary-combat-attributes-20261009.md)、[B16](biology-final-attributes-candidate-b16-20261009.md)及[B18提交](automatic-ordinary-combat-adaptation-b18-20261009.md)。当时Level1占位不代表当前普通模板仍全为1；完整官服成长公式仍未知。

日期：2026-10-08。状态：**生物表第21列的32位存储来源及同版本出生HP对应已确认；
已按有限本地策略接入模板初始HP。本批等级、攻击、防御与怪物成长算法尚未确认；后续等级及攻防输入证据见页首，完整官服成长仍未闭合。**
研究阶段只读；随后在用户授权范围完成最小C#接入和定向自动验证。
没有修改资料库、运行进程或IDA数据库，实机HP显示及战斗仍待验。

## 样本与证据范围

- 模块：Aura Kingdom Impact `game.bin`，18.0.1.58；镜像基址 `0x140000000`。
- 完整SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 先执行`uv run --frozen task ida:check`，13336 MCP握手成功；随后显式项目
  `ida:read`核对模块、完整输入哈希及基址。其余查询也断言完整哈希一致。
- 规范SQLite：`work/runtime/sqlite/impact_client_18_0_1_58.db`，以`mode=ro`访问。
  `dataset`样本哈希与MCP一致，资源索引SHA-256为
  `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 同版本官服对照复用`scene-entities-official-spawn-safe.json`：224条S36124，
  其`sampleSha256`一致、`strictEnd=true`。原始采集来源和解码边界见
  [场景生物协议](../../snapshots/20261016/protocols/scene-entities.md)及
  [官服采集](../../research/impact/official-initialization-capture-20261007.md)。未重新提取客户端资源。

本轮8项MCP查询全部成功，没有错误、握手失败或MCP输出截断。
大函数采用明确筛选的伪代码行或有限地址范围汇编；这些结果不是大函数全覆盖证明。
原始结果、查询JSON、SQLite来源/字典及哈希索引位于
`work/exports/18.0.1.58_21b311448cd9/combat-data-20261008/biology/`；
`evidence-final.json`逐项登记实际执行查询及SHA-256。

## 先查资料库的结果

| 当前原始资料 | source_id / 版本 / 列 / 行 | 原文SHA-256 |
| --- | --- | --- |
| C_Biology.ini / data_biology | 17 / V.11 / 71 / 27,006 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Level.ini / data_level | 75 / V.34 / 97 / 150 | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| C_MonsterStep.ini / data_monster_step | 81 / V.1 / 4 / 560 | `cca538d694c6a000d150b104e67e487301c11461e4bc7a62f975b1591f0ec783` |
| C_Parameter.ini | 85 / V.1 / 3 / 976 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| S002.ini / 场景分节 | 193 / scene / 最大115列 / 合计1,580行 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |

字段字典当前只把C_Biology的原键、列6名称和列7类别标为已知来源/语义，
其余68列仍为`unverified`。C_Level、C_MonsterStep非键列及S002 biology非键列亦未升级语义。
既有文档已经核实的模型、交互和位置来源仍可复用；本报告不直接改库内证据状态。
全部比较按原始`client_key`/`client_id`关联，不把自增`id`当生物编号。

## 第21列：模板HP来源和运行HP不同

当前C_Biology读器`0x14120F780` / RVA`0x0120F780`顺序消费原始字段。
列21在`0x14120FF01`取定义地址`+0xF4`，`0x14120FF0B`调用
`sub_1411E5680`，将其写成**DWORD，32位原始整数存储**。
对应SQL字段为`data_biology.field_021`，现有资料接口索引为`RawFields[20]`。

`sub_1411E5680@0x1411E5680` / RVA`0x0111E5680`每次消费一个原文token，
调用`0x140201E08`后写DWORD并把token游标推进8字节。
数值转换函数`0x140201E08` / RVA`0x00201E08`实际调用CRT
`parse_integer<unsigned long, c_string_character_source<char>, 1>`并返回32位存储。
这证明输入不是float或64位HP；**尚未读CRT解析核心，不据模板参数或反编译返回类型
断言负数、溢出、空串和错误尾缀的完整转换规则，也不称它等价于C#严格uint解析。**

出生消息来源独立：`sub_14045A9C0` / RVA`0x0045A9C0`在
`0x14045AE9E`将S36124对象`+68`复制到actor数据`+8`（当前HP），
在`0x14045AEA9`将对象`+72`复制到actor数据`+32`（最大HP）。
当前客户端显示/缓存使用服务器下发值；不是在这两处从第21列自动重算运行HP。
S36124的可选`+72`未提供时由reader默认取`+68`，详见既有协议。

本轮因此采用`TemplateInitialHp`或`TemplateHpBase`作为接入名称；
运行实体的`CurrentHp/MaxHp`仍由共享场景权威状态负责。
静态列的出生对应不证明实例缩放、受伤、buff或副本变化时的最终上限算法。

## 官服224条交叉验证

逐条使用生物模板编号连接规范表，并比较第21列与S36124有效最大HP：

| 分组 | 对应数量 | 结果 |
| --- | --- | --- |
| 全部出生 | 216 / 224 | 8条差异的模板列均为空 |
| 列21可用的出生 | 216 / 216 | 全部相等 |
| type5怪物 | 66 / 66 | 全部相等 |
| type3 NPC | 150 / 157 | 7次酣睡的伐木工为空→官服1 |
| type2机关样本 | 0 / 1 | 卷心菜为空→官服1 |

这224条均未显式提供可选`+72`，所以比较的有效最大HP是reader从`+68`采用的默认值。
不能把它写成224次独立下发“显式最大HP”的证据。

| 当前模板 | 列21 | 捕获次数 | 官服出生 当前HP / 有效最大HP / +152 |
| --- | --- | --- | --- |
| 40323 跳跳兔 | 140 | 35 | 140 / 140 / 1 |
| 41071 跳跳兔老大 | 4149 | 2 | 4149 / 4149 / 1 |
| 48365 | 74465 | 3 | 74465 / 74465 / 1 |
| 15791 史坦森 | 5 | 1 | 5 / 5 / 1 |

8条差异的准确名单在`hp-domain-and-exceptions.json`：41047卷心菜1次，
40338酣睡的伐木工7次，运行type分别为2和3，列21均为空，官服HP均为1。
本轮没有出现“正数模板HP因动态缩放而不相等”的样本；这不是所有实例都无动态缩放的证明。
“有效值为空则本地1”能覆盖这份捕获的8条差异，是有证据支持的有限本地fallback，
不是完整官服异常值处理函数。

## 值域与S002覆盖

全27,006条C_Biology第21列按原文分类：26,790条正数且在uint32范围内，210条空串，
5条明确0，1条超uint32；没有NULL、负数或非整数字符串。
超范围模板44965的原文是`4799233439`，必须保留原文和问题记录，
不能静默截成32位、夹到uint最大值或据此证明当前客户端/官服采用哪种溢出行为。
零值模板为47727–47731（type3）；未捕获其官服生成，不能用它们推导死亡初始状态。

S002有470条布置、303个不同原始模板键，292个模板有唯一可查询定义，11个缺定义。
其中282个模板列21为正数，10个为空；按布置计为433条正数、26条空、11条缺定义。
正数范围为1–138,229,200，均在当前uint32及signed32正数范围内。

| S002运行type原值 | 当前唯一模板数 | 正数 / 空 | 正数HP范围 |
| --- | --- | --- | --- |
| 5 | 22 | 22 / 0 | 5–74,465 |
| 3 | 238 | 237 / 1 | 5–138,229,200 |
| 2 | 23 | 14 / 9 | 1–99,999 |
| 4 | 9 | 9 / 0 | 5–5 |

NPC的巨大数值不能按“看起来不像NPC”丢弃；类型按当前原列11独立确定。
空模板包括40334–40338、41047/41048/41063、45899/45900。
完整缺定义键、分类和异常例均保存于原始统计；延用现有资料接口的问题记录，
不另建怪物JSON/CSV运行资料源。

## 等级、攻击、防御与成长的边界

| 原始列 | 当前reader写入位置/格式 | 本轮状态 |
| --- | --- | --- |
| 15 | 定义+252，`14120FE17`调用float读器`141291A30` | 不是已确认的整数等级；不把兔3/老大4叫等级 |
| 17 | 定义+260，`14120FECF`调用16位读器`1411E5620` | 语义未知；不能因是word就叫等级 |
| 18 | 定义+264，DWORD | 数值候选，未确认攻击消费者 |
| 19 | 定义+268，DWORD | 数值候选，未确认防御/其他属性消费者 |
| 20 | 定义+272，DWORD | 数值候选，未确认防御/其他属性消费者 |
| 21 | 定义+244，DWORD | 模板初始HP对应见上；最终上限算法未知 |
| 22 | 定义+276，DWORD | 数值候选，不能仅从量级命名 |
| 23 | 定义+280，DWORD | 数值候选，不能仅从量级命名 |

float、word、DWORD辅助读取函数本轮均通过MCP反编译，读表顺序另由原始汇编补证。
没有根据V15结构偏移给当前列命名攻击/防御。

224条官服S36124的已知`+152`字段均为1，既有协议把它作为生物运行等级字段。
没有一列C_Biology能全量对应它。S002布置列14虽常为1，当前scene reader将该项读成word，
本轮**未追到等级消费者**；不把“一样都是1”当作场景等级字段的证明。
等级本期应继续保留明确本地1占位，不能假称任意地图的真实怪物等级已对齐。

C_Level有玩家成长候选值（例如第1行列7为351），但它不是已确认的怪物成长表。
本轮有限字符串检索`C_Level.ini/Level.ini/CLevelData/LevelQuery.cpp`没有命中加载入口；
不能据此说客户端没有该表或其权威成长算法不存在。未恢复当前等级选行、职业/怪物类型
倍率、攻击/防御最终计算及参数装载。

C_MonsterStep的样例含模型键M001、float1.13/8.6。
当前MCP命中`MonsterStepQuery.cpp`及模型查询缺失日志，既有模型消费者
`0x14045E080`也引用它；这些线索不能把表名里的Step解释为怪物等级成长。
本轮只登记该来源，没有把它接成HP/攻击/防御数据。

## 最小HP接入（已实现，实机待验）

`SceneBiologyDefinition`增加nullable `TemplateMaxHp`，`ClientSceneCatalog`按当前原键
读取`RawFields[20]`，以`NumberStyles.None`/InvariantCulture严格接受十进制正uint32。
空、0、负数、错误文本或溢出返回null，保留原始字段，并按每条有效布置登记
`SceneLoadIssueKind.InvalidTemplateMaxHp`及源编号/原文。该严格规则是本地策略，
没有声称逐位复刻CRT解析；字段字典元数据仍待另行补证登记，本轮未改DB。

`ZoneSceneRuntime.CreateSharedScene`把typed值传入`LocalScenePlacement.InitialMaxHp`；
`SharedSceneInstance`**首次建立实体时**以正数同时初始化CurrentHp/MaxHp，否则使用1。
直接输入typed0也不会生成0HP，`TemplateHpFallbackPlacementCount`统计实际编译布置的回退数，
运行视图可读取同一计数。当前完整canonical S002为459实体、26次回退；
此前原文总470条中的11条缺定义仍由既有catalog问题记录解释，未补造模板。

视野重入、重登或换观察者使用共享现值，不重新灌模板HP。
定义值与运行状态分开，不重复死亡或恢复已死亡实体。B06运行Level1当时继续占位（B07已采用普通模板等级），
没有接入攻击/防御、技能伤害、成功结果、公式或冷却；特殊实例倍率及成长仍待独立映射。

当前占位位置见
[SharedSceneInstance](F:/AI/hxsy/src/server/Impact.Server/Domain/SharedSceneInstance.cs:76)，
现有只读查询接口见
[ClientSceneCatalog](F:/AI/hxsy/src/server/Impact.Server/Persistence/ClientData/ClientSceneCatalog.cs:70)。
代码注释记录当前.58读器、原列21及DWORD来源。没有新增并行JSON/CSV静态资料源。

### 定向验证

扩展三个已注册测试组，不修改总入口：

- `ClientSceneCatalogTests`：实际SQLite导入→只读catalog，保留空/0/负数/小数/溢出/符号/空白原文，
  正数140及uint32上限正确；异常值仍保留可用布置、记回退、不生成0HP，数据库字节哈希不变。
- `SharedSceneInstanceTests`：140/4149初始化、缺失及typed0回退和计数，受伤后新增观察者及
  外部布置替换不会覆盖权威130/140。
- `ZoneSceneRuntimeTests`：从本机规范库核对全部S002459实体/26回退，读取真实40323/41071/40338，
  经实际RSA/RC4 TCP链验证共享快照与出生线包140/4149/1一致；伤害后发-10 HP增量，
  离开视野并等淡出延迟后返回，仍为相同actor及130/140。

canonical分支在未安装本地样本的环境明确输出SKIP，不把忽略样本变成可提交测试依赖。
**本轮该分支实际执行并通过**，记录
`work/tmp/biology-hp-validation/targeted-tests.log`。
辅助定向驱动只位于忽略的`work/tmp/biology-hp-validation/`，反射调用上述已注册测试组，
没有另改Task入口。隔离构建目录为`work/build/biology-hp-validation/`。

验证命令：

```powershell
dotnet restore work/tmp/biology-hp-validation/Validation.csproj -p:HxsyBuildRoot=F:/AI/hxsy/work/build/biology-hp-validation/
dotnet build work/tmp/biology-hp-validation/Validation.csproj --no-restore -p:HxsyBuildRoot=F:/AI/hxsy/work/build/biology-hp-validation/
dotnet work/build/biology-hp-validation/Validation/bin/Debug/net8.0/Validation.dll
```

构建0警告/0错误，三个定向测试组通过；修改文件单独格式检查通过。
完整`task check`由根节点统一执行，本轮未重复运行；合成验证不代替实机画面/战斗验收。
`implementation-validation.json`保存5个源码/3个测试文件的最终哈希及验证日志索引。

## 原始证据索引

| 文件 | 用途 |
| --- | --- |
| identity.json | 当前13336模块、完整哈希与镜像基址 |
| db-context.json | 源记录、字段字典及当前规范表样例 |
| biology-reader-scalar-order.json | 当前C_Biology顺序读取/结构写入选行 |
| typed-readers-and-runtime-hp-level.json | 16/32位/float读器及生物网络HP复制 |
| hp-width-numeric-parser-and-level-candidates.json | 列21实际汇编、32位解析函数、有限等级线索搜索 |
| official-spawn-column-comparison.json | 224条逐列HP/等级比较及模板例 |
| hp-domain-and-exceptions.json | DB身份、全部/S002值域、8条差异原始索引 |
| hp-zero-overflow-examples.json | 5个0值和1个溢出原文 |
| evidence-final.json | 8项已执行MCP、结果哈希及冻结状态 |

`biology-property-getters.json`还核对了**actor本身**虚槽408/416，实际读的是关系矩阵/运行type，
并非动作/数据组件的HP getter；该结果没有用作HP getter证据。
不要把不同对象的同一虚槽编号互换，也不要把函数名或V15地址当当前语义证明。
