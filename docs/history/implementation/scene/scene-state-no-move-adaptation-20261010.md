# 2055 StateNoMove 场景、移动与 AI 消费

日期：2026-10-10。职责仅为2055的移动消费；控制计数、效果提交及普攻/施法由技能负责人维护。
状态：移动实现及正常场景观察/tick自然到期定向验证通过；未更新运行副本、未重启、未实机验收。

## 证据及支持范围

**已确认（V15参考）**：ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
复用[技能控制报告](../combat/all-profession-skill-combat-repair-20261010.md)的13338证据：
`DecodeEffectCommand@8B46C0 → 8B4A60/8B4E30/8B5260/8B5298/8B52A9`
将2055 p1生成Start的StateNoMove；`NoMove.Execute@B35970`除增加计数外清移动并发通知。
原件`work/exports/v15-server_ff7e039fe330/skill-effects-20261010/control-*`。
本模块未重复读取V15或将旧通知编号用于当前协议。
AntiStun特殊子图、native kind11免计数资格、其它控制分支由控制owner明确资格；
本模块不解释AntiStun，不将未映射2164/Sleep或整个2055宏宣布已支持。

**已确认（当前Impact）**：18.0.1.58 `game.bin`，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本轮执行`uv run --frozen task ida:check`，13336 MCP握手通过，再同端点核对模块及完整输入哈希。
`work/exports/18.0.1.58_21b311448cd9/control-movement-20261010/identity.json`绑定本轮实际会话。
同目录`player-and-biology-mode101.json`为完整297行，无截断；`positive-id-stop-dispatch.json`为完整17行。

`S44113 → 14116D9C0 → 14116C130 → 140421F40`的mode101路径不只服务biology：
`14116C155/157`按有符号ID选择缓存分派，随后共同bridge+40；
`140421FF2..140422015`识别自身玩家类别15并清移动pending及管理器上下文；
`140422065/06D/078`取消模型并清当前/排队移动；
`140422150..1404221D3`包含自身玩家ID/特殊控制体检查并写入消息源XY。
因此复用[当前mode101编码](../../snapshots/20261016/protocols/scene-motion-cancel.18.0.1.58.md)停止自身玩家与可见biology。
这不扩大成通用技能中断消息。其它玩家的外观/广播仍没有合格注册链，未随本批补齐。

资料优先读取规范SQLite `work/runtime/sqlite/impact_client_18_0_1_58.db`，通过
`ClientResourceCatalog → ClientCombatEffectCatalog → ClientCombatEffectProgramCatalog`核对客户端完整哈希与索引
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本轮可支持移动控制的定向fixture取原始client_id37201/37423，非库自增id：

| 当前定义 | 来源行 | 实际字段 |
| --- | --- | --- |
| C_Enchant 37201 | 3498 | Kind2，Flags0，Period0，slot1宏2055，p1=1，p2..6=0，ConflictGroup0 |
| C_Enchant 37423 | 3720 | 相同控制参数，ConflictGroup392 |

来源`C_Enchant.ini` V.3、63列，SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`，resource hash `07a4a602fa79a04e`。
Catalog读取结果见同目录`catalog-evidence.log`。定义/参数未另建运行资料副本。
用例中的持续50/100 tenths、技能等级替换和ordinary资格是合成时序，不宣称是这些定义的实机持续时间。

## 场景契约及状态机

技能owner提交HP/效果图后，在同一场景gate中写`Entry.CombatControls`，调用
`ApplyCommittedMovementControl(CombatEffectEntity, CandidateEffectControlSnapshot, executeNoMove)`。
玩家身份为`ActorId + lease.Token`，biology为`ActorId + Entry.Incarnation`；移动入口再核对一次。
`TryGet(NoMove)`完整且count=0才允许移动，未知不作为0；实际Start执行的正向计数变化通过executeNoMove传入。
同一图每个owner一次消费；同级饱和刷新只有Once时不制造Start，较高等级替换实际执行Start则再次清移动。

```text
效果提交 → 发布准确owner最终控制计数 → 立即更新AI/Patrol Stop
         → 若实际NoMove Start，增加该actor MovementStopSequence
场景观察 → 控制未知或count>0拒绝source位移
         → AI仍更新目标合法性/阶段，但delta移动=0
         → Patrol冻结segment/rest时钟、游标、RNG、目标、事件/完成状态
到期提交 → 最终完整count>0保持停止；完整count=0释放移动暂停
         → 下一观察从保留目标/返程/巡逻片段继续，不重放受控时间
```

AI的NoMove不替换Hunt/Return/Hold/Dead状态：追击保留准确enemy身份；失去目标可进入Return，
但取消Motion不意味着到达出生点；只有实际距离为零才完成Return。
独立未知Guard Hold、NoMelee、死亡和巡逻的战斗Pause保留。
巡逻新增movementBlocked独立于既有paused；到期恢复原segment/剩余rest，
不调用旧`Resume`去重选源槽。mode4的独立OneMoveInvulnerable及终点状态不被控制到期清除。
死亡actor发布的终止Stop不会被私有巡逻残留片段覆盖。

恢复采用**Impact候选时序**：直到效果owner实际在场景时间提交到期状态都保持冻结，
提交时消除整个已观察受控间隔，之后才推进移动。尚不声称迟到tick会精确补算deadline之后的剩余时间。
计数生命周期/资格失败由效果owner处理，本模块不缓存自定义deadline或重建另一套控制台账。

## 请求与通知

`SharedSceneInstance.ObservePlayerMovement`在同一gate内检查lease、推进场景、检查控制、
返回是否接受与最终权威actor；旧`MovePlayer`继续返回bool并调用此入口。
`ZoneSceneRuntime.ObserveMovementAsync`串行处理自身请求ACK/停止及tick游标。

- 接受请求：保存已接受source XY，并发已确认S65238；destination仍不直接作为到达坐标。
- 受控请求：S65238确认原权威XY，继而S44113 mode101 Stop；拒绝的source不保存到位置库，
  `reportedX/Y`也取权威值，防止后续跳跃上下文继承被拒绝的坐标。
- 实际NoMove Start：下一正常场景refresh向准确自身lease和可见biology各发一次mode101；
  重复快照不重复发送，新的实际Start仍发停止。无需等待玩家再发送移动。
- biology恢复：复用保留速度/源槽/目标的mode7消息；不把速度置零或编造恢复通知字段。
- 控制短于本连接观察间隔：保留Start实际停止序列，若本次快照已恢复合法移动，则先Stop再发恢复目标；
  避免丢失瞬时取消，或发送Stop后记录了同一revision导致客户端再也收不到目标。

mode101坐标仍为已取证u16×1/16范围0..4095.9375；S65238使用float32。
碰撞/完整玩家路径模拟/跨图/其它玩家广播不在本批支持范围。未修改跳跃协议或其业务门控。

## 实现、验证与交叉依赖

本模块文件：`SharedSceneMovementControl.cs`；`SharedSceneInstance.cs`的MovePlayer/UpdateActors移动区与actor停止序列；
`SceneOrdinaryAiController.cs`、`ScenePatrolController.cs`；`ZoneSession.cs`的C46982分支；
`ZoneSceneRuntime.cs`的移动ACK/停止同步区域。未改SharedScenePlayer*、HP/技能效果提交或控制算法。

定向build使用独立`work/build/scene-control/`，0警告/0错误。
新增`tests/Impact.Server.Tests/SceneMovementControlTests.cs`，通过当前Catalog真实2055图与实际场景提交入口，覆盖：
玩家已接受位置后停止/后续source拒绝、饱和刷新与较高等级Start、两独立控制到期不误释放、
准确旧incarnation拒绝、七种巡逻模式保留状态/目标、Hunt保留enemy及受控Return、Hold/NoMelee/死亡、
TCP自身立即Stop及ACK→Stop、biology停止/恢复目标、短控制Stop→恢复目标与重复通知抑制。
定向通过：SceneMovementControlTests、SceneOrdinaryAiControllerTests、
ScenePatrolStateTests（含ScenePatrolModeTests）、MovementProtocolTests、ZoneSceneRuntimeTests。
最终自然tick结果`work/tmp/scene-control/verification-natural-tick.log`，独立runner `work/tmp/scene-control/Scan.csproj`仅链接受影响组，
未运行全量检查、全量服务端测试或额外历史审计。

**已接线/定向确认**：技能owner在`SharedSceneCombatControls.ApplyCommittedCombatEffectControls`登记已提交Runtime，
`UpdateActors`在`elapsed=now`后调用其`AdvanceCombatEffectRuntimes`，只推进有due的实例，提交到期状态后消费移动恢复。
每个准确实体只绑定一个Runtime；旧登录/移除实体从运行时剔除；准备失败保留原控制并写`ReadCombatEffectFaults`。
上述fixture最终仅推进场景时钟并调用正常Snapshot/Refresh，不再手动提交到期图；
玩家刷新deadline、两独立控制、七模式巡逻以及正常TCP观察均验证自然恢复、无受控时间补跑、无效果时钟fault。
该生命周期实现属技能owner，本模块只消费、复核其移动时序；先前手动提案测试日志保留为阶段结果。
公共测试Program/Task入口由逆向总负责人登记；本模块作者不改公共入口。
攻击/施法拒绝与施法中断验证由技能负责人负责。未更新运行副本；需后续集成后实机确认原生停止、
受控持续输入拒绝、到期继续移动与巡逻；小兔子2164冻结链不随本模块验收。
