# 共享生物死亡终态与注销候选接入（B15/I11）

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。本轮接入已明确的普通生物死亡清理职责。首次存活→HP0时记录独立死亡身份和最终状态，
普通实体最早死亡后0.5秒注销；Boss候选在第一次实际清理执行后再保留30秒。
连接较晚刷新仍从终态发送实际HP差值、必要的原生Stop、Remove；新连接不显示已注销实体。
生成器数量、补刷、活动阶段和普通攻击执行仍是独立缺口，本轮不以死亡清理代替它们。

## 样本与证据

| 对象 | 身份及用途 |
| --- | --- |
| 当前Impact `game.bin` | 18.0.1.58，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，MCP13336 |
| V15 `ZoneServer` | base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，MCP13338；仅业务参考 |
| V15参考ZIP | SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范SQLite | `work/runtime/sqlite/impact_client_18_0_1_58.db`，只读查询前后SHA-256 `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949` |

开始IDA阶段分别执行规定的13336/13338检查，两端握手成功；实际MCP响应内断言模块、base和完整输入哈希。
没有猜测Mission端口、切换或直接读取IDA数据库。使用[参考政策](../../snapshots/20261016/project/server-reference-policy.md)。

当前新原件在 `work/exports/18.0.1.58_21b311448cd9/scene-death-cleanup-b15-20261009/`；
V15新原件在 `work/exports/v15-server_ff7e039fe330/death-cleanup-candidate-b15-20261009/`。
`evidence-index.json`登记新响应完整性、复用范围及源文件哈希；`batch-final-validation.json`登记最终实现与验证。

当前Biology原列7的有符号int32布局复用同哈希1001行完整parser，新增汇编窗口证明
`0x14120FD2E`整数解析→`0x14120FD38`写DWORD `+0xAC`，随后的原列8独立读取。
该窗口只有局部14条指令，不称全函数；本地严格解析政策保留，不复制所有CRT前缀/溢出行为。

V15本轮重新完整反编译：

| 函数 | VA / RVA | 实际覆盖 |
| --- | --- | --- |
| `CEventEradicateMonster`构造 | `0xD06D00` / `0x906D00` | 完整55行，基准时刻加500000微秒 |
| 同事件`Execute` | `0xD067F0` / `0x9067F0` | 完整152行，首次阶段报告→普通注销或Boss保留 |
| `CMonsterTemplate::IsBoss` | `0x93E210` / `0x53E210` | 完整4行，旧类别4或11 |

死亡生产、type36唯一任务、due队列和关系注销复用[B12实际控制链](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md)。
旧函数内部地址、对象偏移与旧内部消息不用于当前协议或资料读取。

## C#接入与边界

`SceneBiologyDeathCleanupProfile.Create`只接受当前已映射interaction type5、普通模板及有效非负当前类别。
类别4/11采用V15 Boss候选，其他有效类别为普通候选；未知/非法类别、物件、NPC和特殊63499/63500不自动清理。
该工厂独立于巡逻路线，因此静止的普通怪也可有死亡生命周期，物件可攻击资格仍不等于怪物AI或清理资格。

`ZoneSceneRuntime.CreateSharedScene`把此profile交给既有`LocalScenePlacement`。
默认政策集中在`LocalScenePolicy`：`BiologyDeathDelayMilliseconds=500`、`BossCorpseSeconds=30`。
这些时间是V15候选默认值；.NET单调elapsed、当前实例的gate和业务记录是本地实现，不复制旧墙上时间溢出。

共享实例流程：

```text
CommitHealth alive -> HP0:
    先停止AI/清仇恨/取消攻击计划
    创建一次 DeathSequence + entry.Incarnation + 不可变最终Actor
    有清理资格: deadline = deathElapsed + 500ms
    无清理资格: Unscheduled，保留未知职责，不猜清理

AdvanceBiologyCleanup due:
    第一次: NotificationReadyAt = actualElapsed
    Boss: CorpseRetention，nextDeadline = actualElapsed + 30s，本轮不重入第二阶段
    普通: 从live registry删除，保留terminal Actor，RemovedAt = actualElapsed
    Boss第二次: 只注销，不再次通知
```

清理只在实例更新时推进；实际执行可以晚于截止，与先前lazy shared clock一致。
Boss的30秒严格从首次实际执行时刻起算，不能用`death+30s`或迟到时立即跳过两阶段。
同一gate保护并发死亡、阶段更新及registry删除；任务绑定incarnation，旧数值actorId不能跨实例复用。
player死亡不进入生物清理，不删除玩家租约。

`ReadBiologyDeaths`返回不可变进程内观察记录，phase变化沿用同一death sequence。
`ReadBiologyDeathNotifications`仅返回已经进入首次清理阶段的记录，供未来消费者按sequence读取就绪通知，
未到期/不支持的死亡不能提前推进通知cursor。它不是Mission送达确认，也没有掉落奖励或持久化事件事务。

`SharedSceneSnapshot.RetiredBiology`只保留注销实体的不可变HP0终态，供已有连接补同步。
当前有限地图实例不回收actorId，终态和journal保留至实例结束；未来动态大量出生需要独立消费确认/归档策略，
不能把这份进程内journal宣称为持久化、无界生成器或跨重启恢复。

## 连接同步与当前资料审计

连接继续只管理自己的AOI与已发基线。刷新时按live biology与retired terminal合并查询HP，
对已经显示过的actor发送实际final-minus-sent signed增量；移除时同样可从terminal取得最终位置。
无已发基线的新连接不会发送终态HP，也不会将terminal作为出生候选。
这解决晚于注销刷新的连接漏HP0/Stop的问题，保留当前HP→Stop→Remove顺序，无新RMI编号或线格式。

规范库先查sources/layouts/field_dictionary及实际schema，按原client_id/key读取，不使用自增id。
当前原列7在物理SQL中已命名`category_raw`；首次辅助查询误用`field_007`失败后按实际schema修正，
没有写库、重提取或另建运行数据源。新研究归档保留源行/原值与schema。

当前S002编译53处type5、22模板均有有效类别，2处进入Boss候选。14条正寿命布置原列14全部为0，仍未启用。
本轮不放行它们，也不凭事件引用永久禁生411/432，不复制63处数量字段生成574实体。
391基础/68暂缓、338静态、42普通AI移动/休息、53模型/47基础timeline/44候选切片保持。

## 验证与原始目标

`uv run --frozen task check`退出0，67组已注册服务端回归全部通过；canonical分支没有SKIP。
日志：`work/logs/20261009/scene-death-cleanup-b15-check-first.log`。
生产`client:scene:audit`退出0，新报告`scene-audit-v1.json`实际登记53处清理资格及既有生成/AI统计。

新回归覆盖12个并发致死提交仅一次死亡、499ms不删/500ms注销、断线不推迟世界截止、
旧snapshot不变、就绪cursor、未知类别/静态对象隔离、玩家死亡隔离、跨实例incarnation、
Boss首执行迟到100秒后保留至130秒，以及晚AOI刷新HP→Stop→Remove、新登录不重生终态和重复刷新不重发。

本轮不会把候选注销通过测试当作完整战斗或活动生命周期完成。原始目标继续包含：

| 要求 | 当前状态 | 下一依赖 |
| --- | --- | --- |
| 两版RMI及对应项 | 1212/1140；v6的11确认、46业务候选保持 | 未闭合项不能用序号候选充当生产ID |
| 木箱/土堆移动 | 38物件、300普通NPC静态保持 | 实机位置/地形/动画验收 |
| 任务活动NPC常驻 | 68暂缓、当前初始阶段保持 | Mission执行/宏参数作用域、活动时间、生成器补刷 |
| 普通怪AI | 42处候选巡逻/Hunt/Return，本轮53处死亡清理 | 最终玩家属性、动作/结果缓存、间隔与攻击执行、技能/导航 |
| NPC对话/商店 | 简单菜单/原生开窗TCP保持 | 实机UI、复杂脚本及购买事务 |

新运行副本PID20804，DLL位于`work/runtime/server/6057e759ec534562b5faa04aa947aa9d/Impact.Server.dll`，
运行/构建SHA-256同为`aee08a9793881c03e111b31746454128684e4cdc5537c5ea6faae599b97f18bd`。
ready、6545–6548监听、stderr为空、0个Established连接及无game已实际核对。
停止前两次核对旧PID11896准确DLL归属与无游戏连接，只更新本任务副本；规范DB及comparison-v6/105注解未变。

并行[当前事件消费者](../quests/scene-event-consumers-b15-20261009.md)闭合真正EventMap读取者，仅用于Transport坐标/地图列表，仍不证明活动执行。
[V15位置与寿命](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)补足真实采样点作为birth anchor、默认无地形高度采样及当前缺口；
`0x823890`与`0x6FFAF0`实为函数内部地址，后者不再命名Configure。
[当前玩家缓存属性](../character/player-combat-attributes-b15-20261009.md)沿真实EquipmentWnd闭合防御/闪躲标签，
确认PlayerData+36/+40缓存语义及signed显示；本轮尚未接typed目标快照或服务端最终属性构造，不复制UI本地预览算法。
运行、并行研究与独立源码复核的最终记录在统一验证清单中；未取得游戏客户端画面，不声明实机完成。
