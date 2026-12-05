# 普通攻击提交与玩家HP同步接入（B14/I10）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../combat/combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。本批补入普通命中/暴击/物理伤害候选模块、共享攻击切片提交、SQLite玩家HP事务和连接自身HP同步。
它们尚未组成自动攻击执行器：当前玩家最终Defence/Dodge、普通结果缓存及动作资格仍待闭合。
原始目标继续包含RMI对照、生成/AI修正与NPC对话/商店，不因本批模块通过测试而缩小或完成。

## 样本与当前资料

当前Impact `game.bin` 18.0.1.58 SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`，MCP13336。
V15 ZoneServer SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`，MCP13338。
参考ZIP：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
规范SQLite：`work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256仍为
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
每次IDA阶段按规定检查端点、核对真实模块和完整输入哈希；没有切换、移动、关闭或直接读IDA数据库。
当前资料读取、字段位置和协议依据独立于V15算法候选；规则见[参考约定](../../snapshots/20261016/project/server-reference-policy.md)。

## 当前原14与候选伤害

同hash完整Biology读器`0x14120F780`的1001行按token顺序复用；新MCP汇编窗口证明
`0x14120FDFC`整数解析→`0x14120FE01`写DWORD+248→`0x14120FE08`前进token，随后原15 float+252。
原14现新增`WaveRaw`/`WaveWasEmpty`，与17/18/19/20/22/25/26组成八项输入，保留原key/row/raw/hash。
严格非空uint32解析仍为本地存储政策，不宣称复制所有当前CRT符号、饱和与数字前缀行为。
坏值只省略combat profile，不影响出生、HP、等级、移动；原24保持未知。

只读查询规范库来源、布局和字典后核对S002已编译53处type5的22个模板：原14全为精确空串，
按当前原生整数读取为0；并非把未知或非零波动替换成0。原字典未修改，Wave业务名称采用V15候选。
查询、两次DB字节哈希和完整原行保存在本批`canonical-wave-inputs.json`。

`CandidateOrdinaryMeleeDamage`纯计算显式final属性；支持普通mob→player、双方普通低等级、已知无战斗效果和正常非觉醒/非免疫目标。
保留float32、lroundf、signed阈值`>=`、命中后随机最低1..4、真实signed64暴击乘积，再转float32。
参数P12/P834/P835/P915明确为V15候选，非零Wave、未知玩家最终属性或复杂分支拒绝。
结果是业务枚举与数值，不能直接充当当前wire flags；实际算法链、完整82条暴击汇编和验证见
[近战候选模块](../combat/ordinary-melee-damage-candidate-b14-20261009.md)。

## 共享攻击计划与受控SQLite提交

`SharedSceneOrdinaryAttack`扩展同一个`SharedSceneInstance`：

1. 仅存活、有当前普通AI资格、处于`CombatAwaitExecution`且目标是有效玩家租约的生物可预留计划。
2. 计划由实例持有引用，绑定Entry新GUID incarnation与目标lease；跨实例同名地图/同数值actor仍不能复用。
3. 从服务器合格动作输入复制非负、非递减hit delay并生成共享绝对deadline；不填默认命中。
4. 每个incarnation只持有一个计划，cut按原顺序到期提交；等时cut分别消费，重复index不能再写库。
5. AI离开攻击等待阶段、源死亡、目标死亡/换租约或离开范围使计划取消；回到范围不能复活旧计划。
6. 同一gate重验计划、cut、deadline、目标租约和HP，再同步执行受控SQLite事务，最后提交共享HP、实际伤害及一次死亡事件。

`CharacterCombatStore`使用既有SQLite业务结构，BEGIN IMMEDIATE内校验owner与MaxHp，以共享CurrentHp为权威，
只`json_set`更新CurrentHp，保留未来JSON字段；不因旧保存HP而抵消伤害，MaxHp冲突明确拒绝。
源或目标数据、伤害数值、计划能力均不能从客户端包直接构造。
本批没有生成器重生、攻击起手/命中表现、攻击间隔调度或成功普通施法处理器调用这些入口。
计划与cut去重是当前进程的实例能力，未宣称持久化战斗事件或跨重启恢复计划。

事务callback合同限于受控同步实现：全部验证与返回结果构造须在SQLite commit前完成，commit后直接返回匹配HP。
事务提交前异常会回滚，切片与共享HP保留，可重试；任意第三方callback若先commit再throw/null/错误返回，
已经写库的状态不能被外层撤销，不在可重试合同内，需对账。
若世界HP/cut提交后内部clock/profile invariant异常，状态可能已经消费；同样不能把所有异常理解成未提交。
两份独立源码复核未发现正常System TimeProvider、已验证profile、当前受控Store下的实际阻断路径。

## 连接自身HP的同步职责

`ZoneSceneRuntime`现在持有该连接初始玩家HP基线，与生物HP一样发送实际final-minus-sent增量。
任意uint32变化按原生signed int32拆分；同一updateGate下推进已发基线，重复刷新不重发。
旧lease的view不发布替换登录的HP，新连接从自己的初始包重新建立基线。

`ZoneSession.AdvanceRecoveryAsync`通过场景刷新同步HP，随后发送原回血表现和buff状态。
它不再第二次按原恢复量加HP；同步提交与网络I/O分开，消息仍采用已有当前S53742 key0。
该变化可同步后续持久化伤害并避免与药水相互覆盖，但本批没有伪造攻击起手或命中表现。
其他玩家演员/血条广播与完整死亡动画仍属于后续职责，不用自身HP测试作更广泛证明。

## 出生阶段与交互的实际进展

当前客户端已确认精确`[event]` loader和宏解析操作码、`[born_area]`前三列读取及索引。
这些证明资料参数如何保存，仍不证明Reborn参数5/6、7/8的执行含义、作用域、初次入队或活动开放日历。
411/432的阶段切换、数量/point分配与死亡补刷仍缺实际消费者，本批没有改391基础生成或把活动NPC全部禁生。
见[当前事件消费者](../quests/scene-event-consumers-b14-20261009.md)与[具体布置复核](generator-eligibility-b13-20261009.md)。
简单NPC对话/商店开窗保持已有当前协议和数据库菜单；复杂条件效果与购买仍有独立缺口。
当前玩家最终属性的追查继续保留证据缺口，不以DerivedField36/40的58/49、装备比较提示或加成标签猜Defence/Dodge。
真实CharacterWnd工厂、47项高级标签与穿透面板计算的有界新证据见
[玩家战斗属性追查](../character/player-combat-attributes-b14-20261009.md)；这些新增证据排除错误输入，没有闭合最终防闪。

## 验证及原始目标完成审计

最终`uv run --frozen task check`退出0，66组已注册服务端回归全部执行成功，canonical用例没有SKIP。
日志`work/logs/20261009/scene-ordinary-attack-b14-check-recheck.log`；首轮nullable编译错误日志完整保留。
定向共享攻击测试已验证12个并发重复cut仅一个提交、SQL触发器失败回滚、stale保存HP、未知JSON字段、owner/MaxHp拒绝、
等时顺序、未到期、取消、跨实例、换租约、源死亡、离开并返回范围，以及死后恢复不复活。
新增自身HP TCP回归验证负/正signed拆分、重复刷新与替换登录；药水原生顺序与重登由统一检查实际执行。

生产Catalog新`scene-audit-v1.json`退出0：391基础、68暂缓、338静态、42普通AI移动/休息保持；
53处type5/22模板都有八项输入且原14empty0，53模型/47基础1020/44候选切片、63多数量布置/574容量保持。
更新前核对旧PID41876准确DLL归属、0个Established连接、没有game/launcher；只停止本任务运行副本。
最新独立副本PID11896，ready、6545–6548监听、stderr为空，运行与构建DLL SHA-256同为
`4c46aaba1a1cfbe101cfbf729509bf11e63454af661123aa65b3d1aeb9cd41d5`。
规范DB与comparison-v6/105项当前语义注解未变；没有游戏客户端画面，不将TCP回归当作实机动画/店窗/出生阶段验收。

| 原始要求 | 当前权威证据 | 尚未完成 |
| --- | --- | --- |
| 两版RMI数量及能对应项 | V15 ZoneServer五表1212，Impact1140；PC863/Zone992；v6的11确认/46业务候选/769结构候选/37未映射 | 结构候选不能用于当前生产ID，未分析的V15其他模块不假称已计数 |
| 木箱土堆移动 | 当前38物件、300普通NPC静态，AI资格独立；现有五分钟审计与原生Stop回归 | 当前真实客户端位置/动画与地形验收 |
| 出生点任务活动NPC常驻 | 68布置暂缓；158/159不存在actor；411/432原阶段资料及新宏解析链具体记录 | 实际宏执行、作用域、活动排期、生成器补刷与真实出生选择 |
| 普通怪AI混乱 | 42普通怪巡逻/Hunt/Return/恢复；本批候选伤害、共享cut提交与自身HP同步 | 最终玩家属性、模型动作资格/结果缓存、间隔调度与自动执行、技能/导航 |
| NPC对话与开店 | 当前简单无条件菜单、距离/AOI/租约重验、原生对话与店窗，保持TCP验证 | 实机UI、复杂脚本与普通商店购买 |

最终清单保存`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-commit-b14-20261009/batch-final-validation.json`。
原始目标仍active，没有以候选计算器、事务单测或TCP包通过宣称完整战斗/生成/交互实机完成。
