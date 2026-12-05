# S622首领体型与护血施法资格修复，运行更新受阻（2026-10-18）

## 当前结果

用户报告进副本后首领体型错误、无法对其放技能。源码公共修复与必要生产依赖图增量编译完成（0警告/0错误），8个选定服务端文件reuse通过；没有运行旧夹具或伪造账号/状态测试。

默认授权下尝试正常排空时，旧Map此前的Buff显示异常阻断角色退出，Map进入RecoveryRequired，Gateway保留未知退出，正常down失败，尚未刷新pins/复制/启动新构建。随后询问异常恢复授权，用户明确选择“先保留现状”；没有终止旧进程、清归属、造回执或继续异常恢复。**修复未上线；旧进程保留，Gateway/Login/Game正在排空，新准入暂停。**

## 实际运行证据

原始认证身份与路径在`work/logs/20261018/quest-boss-inspect.json`。用户角色2807在任务3243活动状态进入S622；Map记录多次：

`targeted skill refused: skill=52552, target=0xC0000002, field24=0, reason=effect113181: source-spell-modifier-consumer-unavailable`

同一原因还覆盖52551、52555、52556、52557、52561。请求已进入服务端资格链；不能只解释为客户端选不中。

当前规范S622 placement1为生物41165（遗迹巨人奎达），模型`M071010$150`、当前交互类型5；55712为守备队员类型4，并非此首领。前批正常链记录中的首领55712表述不能继续作为当前目标身份，实际生产/资料以placement1→41165为准。

## 资料与当前客户端证据

- 当前规范库：`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，先核source_tables/source_layouts/field_dictionary，再按client_id读取C_Biology/C_Enchant及S622；没有复制运行定义为并行数据源。
- Impact game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base`0x140000000`；当前13336 MCP预检与实际模块/完整SHA核对成功。本批不连接V15。
- 独立原件在`work/exports/quest-boss-20261018/`。C_Biology reader`0x14120F780`的memchr(...,36,...)切分`$`，前半段生成PictureID向量，后半生成并行WORD向量；缺后缀填100。`biology-picture-{178,220}.json`及`biology-scale-vector.json`保留实际函数片段，1001行函数没有宣称整函数本批读完。
- 当前生物初始化`0x14045A9C0`将S36124 object+160传入模型初始化；`0x14045E080`将模型配置record+40乘传入倍率。原件`biology-spawn-scale-call.json`、`biology-scale-consumer.json`；既有当前协议S36124固定+160=float32保持不变。
- 并行WORD默认100及当前`$150`等原值支持**本地百分比映射**：所选候选后缀/100写相对倍率。此映射不是官服服务端定义确认，也没有因此给SQL/字段字典升级confirmed或触发迁移。模型基础倍率继续由当前客户端模型配置相乘，不重复套用。

## 公共修复

### 模型编号与倍率成对选择

LocalSceneAppearance新增SceneModelAppearance/SelectModel，仍沿原M/N首个合格候选策略，N加1000000；所选PicID和后缀倍率绑定，不从另一候选借参数。无后缀100→1，合法正WORD后缀/100；坏后缀、0或未知前缀不冒造成功。

SceneDefinitionFactory→ZoneScenePresentation.ModelScale→每次真实AOI Spawn传S36124；固定地图、副本生成器、效果召唤与临时生物共用同一选择。Eidolon独立外观路径不套入生物模板假定；现有碰撞/攻击距离公式未因视觉倍率擅自改变。

当前C_Biology有5561行包含`$`后缀，是数据影响范围，**不是5561种完整玩法验证通过**。实际奎达发送候选应为Picture71010、ModelScale1.5。

### 护血参与技能资格，但不免除伤害裁定

113181当前为7022/mode1/29%、阈值子效果113182；113267为7022/mode1/1%。原效果运行时已经接护血/实例结束，但CurrentSkillEffectCatalog的施法修正资格未接这一类，导致角色持护血时所有相关技能被拒。

新增真实运行时归属集合HealthFloorInstances，在实际效果安装/克隆/移除/发布时维护，发布RuntimeHealthFloorEffects到不可变已知状态。源/目标资格要求该归属证据，外部仅声明一个护血ID仍拒绝；程序匹配的HealthFloor命令仅证明它不改技能等级/根时长。不是给113181、某个职业或技能加白名单。

实际伤害仍沿原吸收/锁血/HP/阈值子效果/End/死亡入口；本次没有撤掉锁血或把未知宏当中性成功。当前有15个7022定义，均走这类公共命令与归属要求，附属宏/完整场景仍按原缺口判定，未宣布15项实机全通。

## 检查与待实机

生产依赖图增量构建日志`quest-boss-build.log/.err`为0警告/0错误；`quest-boss-reuse.log/.err`为8个选定文件通过（含原编码器审阅），修改文件diff --check通过。规范库只读结构/资料审查在`canonical-family.json`，中途辅助查询拼写/列数错误未变更数据库，也没有拿失败输出作结论。

遵守2026-10-18约定：本次未创建/运行模拟夹具、未删除真实账号/库存/进度；没有把构建或静态审查当成功施法/伤害证明。实际角色2807复入后需确认1.5倍率、113181存在时多技能起手/命中/伤害、29%与1%护血仍按原伤害链触发、重新AOI出生和同类召唤体型；新RuntimeHealthFloorEffects跨五服务值传递及移除后的发布也待真实持久角色验证。

## 未完成的运行更新

正常down原始根/阶段见`quest-boss-down.log/.err`：Map drain `ff56c946-01e6-4bfe-b9eb-2f18b9aaec45`进入RecoveryRequired；Game drain `161f7520-0749-4ed5-af4e-ccccbc83804c`保留Draining。管理器失败诊断`work/logs/20261018/service-manager/failure-1634571099693-7446b5c8bbe44991bcd20458f2e91d04.json`保留，未当正常保存成功。

旧Map的MapRouteClose原根`f21394c090d14f41a07b4d2944307aeb`沿BuffDisplayLifecycle.Prepare:80 → BuffStatePublisher.SynchronizeAsync → PublishCombatBuffsAsync → TickAsync → StopObservingAsync → StopObserverAsync → CloseRouteCoreAsync报InvalidDataException。当前route.Closing缓存原失败任务，StopObserving又await原故障ticking；没有可将这条原根直接转成已退休的公开热修入口。没有修改或清除旧账本/owner来越过它。

用户选择保留后的实际快照：

| 服务 | PID | 状态 |
| --- | --- | --- |
| archive | 41192 | Ready |
| login | 28520 | Draining |
| game | 44824 | Draining |
| map | 32532 | RecoveryRequired |
| gateway | 33452 | Draining |

`quest-boss-drain-failed-inspect.json`保留精确实例/健康/队列；Map和Gateway各有未决1，不能写成Ready或已全量更新。Archive仍保留服务以维持持久化/解析通道。没有执行新pins、deploy/up、异常kill或数据恢复，未运行全量测试、DB探针、迁移或备份。

改前模块/协议/状态正文在`docs/history/snapshots/20261018/quest-boss-scale-guard/`，此前来源/失败记录保持原位。后续只有用户解除“先保留现状”限制后才能继续异常恢复或部署。
