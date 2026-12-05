# 当前显式普通动作与共享攻击接入边界：B18

日期：2026-10-09。**当前 S219 的显式正动作可以通过真实动作登记表检查；动态 family 不是所有显式动作的前置条件。** 服务器可在当前 KFM 确有该 AnimationID、同一选定模型有对应 Motion hit/end 时间线的前提下，选择 1020 或 1120 作为明确的普通攻击候选动作。模型缺失、动作未登记、正在重复使用该动作以及额外状态覆盖仍可能令客户端拒绝或替换它，不能把静态资源存在说成实机一定播放。

本子任务的生产研究保持只读，不修改生产、规范库、协议语义、RMI 历史归档或运行服务。根代理新增自动攻击实现后，又授权本子任务新增一组独立 TCP 测试并审阅其代码；最终生产验证由根代理负责。本报告的源码观察以 evidence-index 中的审阅快照为准。

## 样本与归档

Impact 18.0.1.58，实际模块 `game.bin`，基址 `0x140000000`，完整输入 SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

已读 README、layout、参考政策及[当前 B17 资源/起手责任](ordinary-result-resources-b17-20261009.md)。本轮默认 `uv run --frozen task ida:check` 通过；独立 `task ida:read` 经 13336 MCP 核实际模块、基址和完整哈希。复用同哈希的已归档完整函数，只补两个短函数的完整 ASM、实际 vslot/数组读取及四个明确字段写入窗口，不重扫 RMI 或提取大型函数副本。

新证据目录：`work/exports/18.0.1.58_21b311448cd9/ordinary-explicit-actions-b18-20261009/`。`evidence-index.json` 记录具体 MCP 原件、复用路径、地址及源码快照；`manifest.json` 记录文件 SHA-256 和响应有效性。规范库当前整体 SHA-256 为 `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`；这是根代理 B17 导入原始 KFM 扩展后的库，不用旧 `9908…e949` 历史快照代替。当前原始动作表的读取/资格另见[独立 B18 KFM 登记](../scene/kfm-action-registry-b18-20261009.md)。运行定义仍从 hash-checked catalog 查询规范库，本报告和原始导出不是并行运行数据源。

## 显式 action 的原值与默认转换

当前起手链：`141136600(reader) → 14116C580(dispatch) → 1404235E0(bridge) → 1404736B0(command) → 14052B790(Start) → 140471710(selector) → 140457A80(model registry check)`。

| 当前入口 | 精确行为与证据 |
| --- | --- |
| bridge `1404235E0` | wire action 是 u16，非 FFFF 时按 signed16 扩展到 command+28 的 DWORD；1020/1120 保持正原值。目标必须存在且其 manager+120 bit0 未设，来源也必须存在，才排普通命令 |
| 自身动作改写 `140472290` | bridge 仅在 source ID 等于自身玩家且 model+209 非零时调用；普通 Biology→玩家不满足自身来源条件，不能把 1020→1021 等玩家改写推广给普通怪 |
| Start `14052B790` | 将 command+28 原样传 `140471710`；flags+24 的 0x40 只决定另一个布尔选项；本函数不读取 amount+20、不提交 HP |
| selector `140471710`，24行/50条ASM | `140471728..140471741` 仅当 action==-1 或 manager DWORD+120 的 0x200 设定，才用 manager.virtual184() 替换动作。其余路径使用原 action，`14047174C` 调登记检查，`14047176B` 登记 action/mask512 |
| 普通 manager 实际 +184 | 实际 vptr `1414CD578` 的槽值为 `140517FB0`。getter 用 byte304 的 0x10 选择两组数组：`14172CF00=[1020,1020,1120,1020]`、`14172CF10=[1220,1220,1320,1220]`。这是上述 fallback 分支的默认选择，不是对所有显式 action 强制加200 |
| wire FFFF | bridge 直接走结果显示分支，不进入普通 Start。内部 selector 的 action==-1 不能证明 wireFFFF 是默认普通起手 |

因此显式选择 1020/1120，且没有 manager+120 的覆盖状态时，**不依赖动态 family0x10，不发生该 family 的默认数组转换**。其他正动作也要按当前模型实际登记和具体业务资格选择，不能用这项结论批准任意动作编号。当前最小普通发送子集可限制为当前资料确认的 1020/1120，远小于 wire signed16 可表达的全部正值。

## 实际动作登记验证与两个状态字段

`140457A80` 当前完整48行/58条ASM确认：model+8 必须有 NiActor，model 所属 actor+664 的 byte 必须为0；action 若等于 model+64/+68/+88/+96/+104/+100/+120 的已有动作则拒绝。随后按 `action % DWORD(NiActor+216)` 查询 NiActor+224 的 bucket/链，节点 DWORD+8 必须精确相等且 node+16 的 sequence 指针非空。

检查成功后调用 `1404588C0` 取消旧动作；有旧 model+120 时还会清除并回调 `1403ED030(owner, oldAction, 2)`。`140457B27` 将**原始 action**写入 model+120。此函数没有 family0x10 分支或加200转换。服务器静态资格应同时检查当前 KFM AnimationID 与相同选定模型的 Motion timeline；客户端当时加载完成、node+16 非空、重复动作状态仍是实机边界。

必须分清以下两个 manager 字段，不能将相邻偏移合并命名：

| 字段 | 当前真实写入/清理 | 意义边界 |
| --- | --- | --- |
| QWORD+112 (0x70) | `1404763A0@1404764AA` OR 动作登记 mask；`140472B60@140472BD1` 清匹配节点 mask。普通 action 登记参数为512 | 动作活动登记，与完成回调直接关联 |
| DWORD+120 (0x78) | base ctor `14046FCB0@14046FD64` 初始0；`140471E20@140471F25` 从传入状态 word 整项覆盖；selector 读该字段 0x200 | 默认动作覆盖条件。其全部生产来源和精确业务名称未在本批闭合，不称为“上一动画的活动 bit” |

构造初值、真实 setter、动作登记和完成清理四个窗口同时存于 `manager-state-vs-action-registration-windows.json`。这里没有证明全程序再无 +120 间接写入；也没有证据要求因为全部 setter 未穷尽，就暂停已经明确的显式动作候选模块。实施时不应主动下发未定义的覆盖状态，运行差异需单独记录。

## 本次只读源码审阅与最小集成

先审阅 `SceneOrdinaryAiController`、`SharedSceneOrdinaryAttack`、`SharedSceneInstance`、`ZoneSceneRuntime`、`LocalSceneState`、`CharacterCombatStore`、`PlayerCombatCacheSnapshot` 及已有候选计算器，给出下面的接入建议；随后审阅根代理本批新实现并执行单组测试，结果见下一节。建议本身与最终全套生产验收分开记录。

1. **资格在权威实例内。** 现有 AI 到 `CombatAwaitExecution` 只表示 alive、合法目标 lease、范围和 NoAttack/NoMelee 等条件通过。共享 target 当前来自实际提交伤害的被动仇恨，不能因 AOI 可见就把所有 type5 改为主动攻击。复用当前普通 typed source、已选模型、明确 KFM action、同动作 hit/end timeline、1..100低等级和 empty-effects/零Wave 候选分支；资料缺失只排除对应实例，不改变基本出生/巡逻。审计中的 empty-effects 假设不能自动变成在线资格。

2. **共享一次起手、一次裁定。** 在共享 gate 内验证 source incarnation、target actor/token、目标缓存 revision，然后裁定一次 outcome/total damage、选择一次动作和当前 keys。保存不可变 cut 列表、结果、动作、plan 和冷却；一只怪只留一个 pending plan。多个连接的 Refresh 仅观察，不能分别裁定/扣血。可由单个共享100ms调度器驱动；这个频率是本地调度政策，不称为当前客户端 AI 周期。

3. **切片和下一次起手分离。** 当前 `CandidateOrdinaryAttackTiming` 使用候选最终 signed interval，budget=`max(5, interval-4)`，只有 end 比 budget 长才缩短 hit 延迟；原始秒截断为候选十分之一秒是显式本地适配政策。miss只保留首cut、整数均分加尾余数以及每次调度至多执行一cut，依据[独立 V15 B17 业务](../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)。当前相同时刻的 hit 原序保留，不一次循环补全部超期HP；最后hit结束不能令下一次起手立即越过最终 interval 冷却。第一批可显式限制纯近战/无飞行延迟，不冒充已实现 V15 飞行距离支路。

4. **每cut再验 lease/cache/范围。** `TryBeginOrdinaryAttack` 固定 incarnation、token、revision 和 deadlines；`TryCommitOrdinaryAttackSlice` 在共享 gate 下先 UpdateActors/Invalidate，再核 exact plan、index、due、目标 alive。缓存变化、离开、死亡、换目标/返程等使 pending 失效。保留这些能力，不用 client action包或 transport 重试重新触发 damage。

5. **SQLite成功后才消费cut与记录结果。** 持久化 callback 必须绑定服务器已验证的 accountId/characterId/lease，复用 `CharacterCombatStore.CommitDamage` 的 owner检查、同MaxHP与 JSON局部更新；不能从来包拿 account 或把同 actor ID 的新 lease 当旧目标。callback在共享 gate内同步提交，无 network await/重入。预提交失败不发cut结果、不递增cut；受控 store须提交前构造并验证返回值，commit后throw不能解释成可回滚。共享HP以提交后的值更新，实际损失/死亡transition来自 `SceneHealthCommit`，无damage却仍可提交并显示合法miss。起手事件仅表示已建立计划，无需伪造一次HP事务。

6. **按事件顺序发布，每连接有游标。** 共享端在起手计划成功后记录 start；仅在耐久cut提交成功后记录 cut，附 sequence、source/target、token/incarnation、commit前后HP及实际loss。连接在自身 updateGate 内读不可变事件，不持有共享 gate 发送。S53742自身HP delta使用实际已发送基线，cut的 S219 FFFF只作数字/反应，不再同时发 S45144(key0)重复改变HP。需要每cut可见时先送该cut对应HP，再送其结果，最后将其它已发生HP变化追到当前快照；不能先把最终多cut快照合并送完，再把每cutHP重新送一次。传输失败不回滚或重做已提交damage。

7. **当前安全AOI子集是自身target。** `LocalSceneState.Advance` 只让 Biology进入场景可见集合，其他玩家外观协议尚不由该view登记。初始广播可限定“本连接 lease仍有效且 target是自身、source Biology已知”，各连接独立游标；旁观连接只看到source不证明它也知道target玩家ID。已知source仍要在当前出生/移除顺序内判断。晚加入或source刚出现的view以当前SpawnHP/自身HP基线开始，不回放历史cut抵扣；日志截断也需明确基线重置政策，不能重复结算或凭空补旧起手。

8. **当前玩家目标快照保持范围限制。** `PlayerCombatCacheSnapshot.TryCreate` 仅接受 Level1/Class4/`Impact58ObservedLevelOneClass4` provenance 与非signed-negative raw36/40；Defence/Dodge来自已确认当前缓存语义。`ToCandidateTarget` 的 ValidLevel须另行由服务器验证1..100，不从缓存存在或sentinel推断。HP-only提交保持同缓存revision；修改level/缓存使旧plan失效。不要为缺少资格的其它class/level填0扩大支持。

网络正文继续使用当前 S219 已确认布局：source/target、signed amount、raw flags、u16 action和末尾word。起手 amount 可用一次裁定总值，直接结果使用本cut数值；生产选择仍按独立 V15候选与当前已确认消费子集记录。raw1普通数字、raw3黄色分支、raw8特定结果表现已确认；raw5中的死亡bit4尚无当前语义闭合，不把旧死亡mask自动升级为Impact事实。实际死亡以共享HP/transition为权威。最后word的本地取值需明确，不复制旧尾字段含义。

## 根代理新增实现的独立审阅与定向测试

新增实现 `SharedSceneAutomaticCombat`、`SceneAutomaticOrdinaryAttackProfile`、`OrdinaryMeleePackets` 与 host/session/runtime 接线已只读审阅：共享实例 timer驱动、一次裁定与一个pending plan、一次调度至多一cut、HP事务成功后才记录结果、own lease+已知source过滤、每view独立游标，与上述最小资格一致。显式动作只从已绑定 KFM 的1020/1120和唯一匹配timeline选择，缺项不造hit或默认1020；单个可用动作直接采用，两个动作时按当前base数组3:1作显式本地候选选择，未声称恢复了动态family。

审阅反馈与根代理修正：S219编码原来允许32768..65534，现限制为1..32767；journal游标落后已截断历史的边界时，现跳过残缺结果，只同步HP并追平游标。还发现 `CharacterCombatStore` 的坏JSON原本直接抛 `JsonException`，不属于原dispatcher的quarantine捕获范围；根代理已在commit前捕获并转换为 `InvalidDataException`，能够进入该lease隔离路径，避免一个损坏profile退出整个共享定时任务。这项新增修正已静态核实，真实坏JSON事务测试由根代理统一执行，不能混入本子任务的三项TCP结果。

当前 `ZoneSceneRuntime` 采用**多个cut的HP合并观察策略**：先发当前快照的final-minus-sent自身HP，再顺序发journal中的S219；不重复发每cutHP。因此它保证实际HP先于结果、各变化只同步一次，但不是逐cut的HP/结果成对即时发布。每cut事件仍保存自己的权威Before/After/ActualDamage；起手和cut的表现amount保留裁定值，overkill表现与HP实际loss分开。网络500ms观察周期与共享100ms调度周期是本地政策，不能声称等于客户端播放时钟。

新增 `tests/Impact.Server.Tests/ZoneAutomaticCombatRuntimeTests.cs`，不改Program注册。三项独立TCP测试使用合成typed资料和真实握手/加密帧，验证：自身target+已知source起手、其它未知player target不收S219、实际HP先于结果、重复Refresh/dispatch不重复、新view及首次appearance不重放历史、未来cut由各view独立消费、SQLite busy无提交/无cut事件且恢复后沿原plan重试。测试只用内部 `TryDamage` 建立已提交被动threat，不证明玩家C59811或其它普攻请求已经接入。

独立构建目录 `work/build/rmi-b18-zone-auto/`：locked restore、build、执行与单文件format均exit0，build零warning/error。日志保存在本批raw目录的 `isolated-test-{restore,build,execution,format}.log`。没有自主运行全suite、重启服务或启动游戏。最终总测试数、生产审计和运行PID由根代理最终清单登记。

## 结论与准确缺口

本轮新增实证足够解除“未知dynamic family必然阻断显式1020/1120”的全局限制，保留真实动作registry和状态覆盖边界。接入先使用当前原始KFM具备的正AnimationID及同模型/动作timeline，不依赖 wireFFFF默认动画，不造Field40默认资源。

仍待实机验证：当前实例的动作registry加载/重复拒绝/状态覆盖、播放速度与服务端候选切片的同步、其它 flags组合及死亡表现、多玩家已知target外观、装备/效果改变最终属性等扩展分支。这些缺口分别约束对应分支，不阻断已映射的 ordinary、被动仇恨、限定目标快照、显式动作、耐久HP和直接结果的候选实现。本报告仅证明定向合成测试与当前消费者，未宣称生产运行已验收、玩家攻击请求已接入或两处出生参照/411–432阶段互换已完成。
