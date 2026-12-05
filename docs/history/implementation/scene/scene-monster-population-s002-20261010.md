# S002普通怪数量与补刷现状查询

2026-10-10，依据用户询问当前普通怪数量与刷新时间进行只读核对；未改配置、代码或运行进程。

## 当前运行身份与查询方式

`server:status`确认当前PID37700，运行程序集
`work/runtime/server/33029908ad81408ab4f438ea3ce9844b/Impact.Server.dll`，SHA-256
`0e4dc21c3c8e11324b73f41e4ff7c7a3bd5a9a625d02abaf7b2e7673670ee975`。
日志`work/logs/20261010/local-server-213909-267.out.log`登记S002启动：286处启用布置、361个实体、42个生成器，
123处活动布置关闭。42不是普通怪生成器数，包含可交互目标。

先查询规范SQLite的source_tables/source_layouts/field_dictionary，再通过**正在运行的同一份程序集**的
ClientSceneCatalog/ClientResourceCatalog/ClientSceneActivityCatalog与CreateSharedScene离线重建初始场景。
未读或改变当前游戏进程内存；下表为当前部署代码和当前资料/运营配置的启动数量，不是查询时击杀后的存活数量。
原件`work/tmp/scene-population-query-20261010/source-query.log`与`runtime-population.log`，
只读辅助源码及独立build位于该work子目录和`work/build/scene-population-query/`。

客户端18.0.1.58 SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，包索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，由Catalog核对。
S002来源SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`，biology分节30列。
C_Biology来源SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`，V.11、71列。
数量上限/重生秒为既有SpawnDefinition的V15候选解释；库中原列4/5仍标unverified，
本次没有新增当前字段语义确认或改名，不宣称当前Impact服务器单位算法已由客户端证实。

## 已确认：当前部署的出生及生成器资格结果

| 原始biology client_id | 怪物 | 资料数量上限合计 | 当前启动生成 | 资料重生秒候选 |
| --- | --- | --- | --- | --- |
| 40323 | 跳跳兔 | 14 | 4 | 0 |
| 40324 | 捣蛋跳跳兔 | 16 | 4 | 0 |
| 40325 | 垂耳羚羊 | 16 | 5 | 大部分0，布置140为20 |
| 40326 | 花叶妖精 | 5 | 3 | 0 |
| 40327 | 森林妖精 | 5 | 3 | 0 |
| 40328 | 森林步行鸟 | 15 | 5 | 0 |
| 40329 | 淘气小妖 | 13 | 4 | 0 |
| 40330 | 草叶小妖 | 10 | 4 | 0 |
| 合计 | 上述八类常规野怪 | 94 | 32 | — |

上述全部32处布置的当前runtimeGeneratorState缺失，即尚未取得生成器资格；初始化仅各生一个。
这解释了数量低于资料上限，而非统一配置了低数量倍率。
原始type5定义启动总计46只，还包含考古目标、两只区域Boss及3只肥嫩跳跳兔，不能将46全部称为普通野怪。

## 补刷时间及缺口

**已确认（本地实现）**：正常生成器死亡清理约500ms后释放票据；从实际释放时刻按RebornSeconds设置下一次事件。
首次arm允许0秒，持续补齐缺口的repeat事件最少1秒；满量时不保留补刷timer。
时间还受场景tick观察间隔影响。证据入口CandidateSceneGenerator.Complete/ScheduleRepeat及SharedSceneBiologyLifecycle。

**当前缺口**：上述八类普通野怪及两只区域Boss都未注册生成器。
共享死亡清理对没有GeneratorTicket的实体不建立重生事件；因此不能把资料中的0/20/180秒说成当前已经执行的补刷时间。
普通怪击杀后目前不会沿此链自动补刷，待生成器资格与范围/条件支持接入。
两只区域Boss（41071/41072）各配置1只、180秒候选，当前各出生1只且无生成器。
**当前已接入**：肥嫩跳跳兔48365布置436，上限3、启动3，注册生成器，配置3秒；
实际死亡到补刷约3.5秒并受tick调度影响。未对本批重生进行实机逐次计时，公式来自当前运行程序集相同实现及既有证据。

本次没有按某个怪ID增加白名单或成功回退；后续修复应按生成模式/范围/能力处理整类资料，
遵循server-reuse-contract，而非修改这些样本的独立数量与计时例外。

## 后续修复与定向验证（2026-10-10 21:59）

用户随后要求一次处理完整并更新可用运行服。上述只读结论保留为修复前部署事实。

**已接入（本地候选）**：mode3的有效非负范围不再排除整个生成器；保留每槽SourceSlot、
当前float RangeRaw和绝对中心XY，按资源MaximumAmount生成独立演员。此次采用明确的
source-center出生策略，未实现范围内随机采样或地形/动态碰撞，不宣称官服出生分布已还原。
单体普通怪的已映射非mode3巡逻在Max=1、完整源字段及无未支持事件时，也进入生成器，
出生仍用placement XY；巡逻点不当作数量槽。NPC mode4继续要求既有完整事件/寿命资格。
负数/非法范围、超槽数量、未知模式、未知尾字段及未支持源副作用仍拒绝。

没有修改资料数量、秒参数、活动运营文件或规范数据库，没有按怪物ID添加成功例外。
代码改动位于CandidateSceneGenerator、CandidateSceneGeneratorProfile和SharedSceneGenerators；
既有票据、500ms死亡清理、满量取消、首次零秒/后续1秒底限与公共AOI发布链继续复用。

当前运营配置下离线重建为286处布置、432个演员、89个生成器、117个type5演员。
八种常规野怪按上表资源容量生成94只，32处布置都有生成器；跳跳兔14只，四处分别4/4/4/2。
同一生成点同时死亡两只：0.499s仍占票据，0.5s第一只补上，1.5s第二只补上并取消满量计时。
单体布置140保留资源20秒候选，从清理时刻计时，测试2s清理→22s重生。
新演员使用新ID、140/140血量及等级3；旧actor不能借补刷重新获得身份。
两只区域Boss的23/24列表副作用仍未实现，继续保持原资格边界，不能把本次普通怪修复扩称全Boss补刷。

六组定向验证分两批通过：生成器预约/排期、资料资格、共享数量/死亡、活动门控、TCP多人同步、2055控制。
TCP生成fixture增加非零range，两个连接都收到同一份新ID，并正确消费旧ID死亡/移除。
原canonical测试391/393等断言已落后于NPC生命周期接入，本批校正为当前不带运营门控的
409定义/568演员/104生成器；只检查仍存活的同一静态actor不移动，保留限时及mode4NPC合法行为。
HP/Return TCP fixture显式设为单体，源容量另由94只canonical测试验证；停止包只在原演员移动时要求。
编译0警告/0错误，3个修改服务端文件的server:reuse:check通过，没有运行全量检查。
新增Task入口`server:scene-population:check`，只运行这六组。
日志：`work/tmp/scene-population-fix/verification.log`、`tcp-control.log`、`population.log`；
构建隔离在`work/build/scene-population-fix/`，研究工具仅留work。

**运行更新**：21:59通过既有local_server.ps1停止旧PID37700并启动PID13524，
私有运行副本与对应server单项目构建DLL的SHA-256相同：
`57ab3d2cab357880ce611acf5e88593bf09854d215314c726ec98d66ee42a790`。
启动日志`work/logs/20261010/local-server-215905-897.out.log`。
21:59:37启动记录确认为286定义/432演员/89生成器，123活动布置关闭；
6545–6548全部由PID13524监听，stderr为空，运行副本与对应构建哈希一致。
此快照纳入当前工作区源码；本报告只宣布本模块及直接受影响链路定向通过，不替其他模块宣布验收。
运行启动与实机画面分开判断，真实游戏中的连续击杀观察仍待用户重登复测。
