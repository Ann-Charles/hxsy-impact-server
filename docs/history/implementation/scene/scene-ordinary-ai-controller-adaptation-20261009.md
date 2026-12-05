# 普通被动 AI 候选控制器接入（B11）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../combat/combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。已实现独立 C# 控制器、巡逻暂停/恢复和自动测试；共享世界装配及原生表现分别由实例接入与实机验证确认。控制器提供 **Roam → Hunt → CombatAwaitExecution → Return**，只推进状态与权威 XY，不生成技能、命中、伤害、冷却、掉落或网络消息。没有主动扫描。

## 依据与当前适配

V15 ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，imagebase `0x400000`。普通无选定技能 Hunt、双方 radius、完整/接近攻击范围、guard与Return的证据见 [Hunt/Return完整报告](../../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md)。旧44列 AI与主动概率/仇恨资格见 [AI 参数与选敌](../../research/v15/v15-ai-parameters-targeting-reconstruction-20261009.md)。已读代码按[参考政策](../../snapshots/20261016/project/server-reference-policy.md)作为 Impact 候选流程使用。

当前 game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。当前资料 prefix 原列/类型/来源见 [Impact AI 字段](../../research/impact/impact-ai-runtime-fields-20261009.md)。控制器只接 caller 传入的 typed profile 和共享世界目标；不读 RawFields、SQLite、旧对象偏移或旧协议 ID，不建立另一份静态资料来源。

当前坐标/速度/停止消息由已确认的 [S57191 key2 float 速度](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)、[S44113 mode101取消](../../snapshots/20261016/protocols/scene-motion-cancel.18.0.1.58.md)适配。这里的 Motion.Revision 是内部变化计数，不是旧客户端 revision或原生 actorFlags。

## API 与模块职责

- `SceneOrdinaryAiProfile`：runtime walk/run、最大攻击范围、出生时已选定模型 radius、guard radius，显式 guard default 与 return policy，以及由 caller 映射的候选业务 predicates。
- `SceneOrdinaryAiTargetIdentity(actorId, leaseToken)`：共享世界目标身份。相同 actorId 的另一登录租约是另一目标。
- `SceneOrdinaryAiTarget(identity, position, radius, isAlive)`：本次当前世界快照。控制器不拿 AOI 成员资格代替真实实体存活或敌我合法性。
- `SceneOrdinaryAiController(placement, profile, policy)`：每个合格普通实体一个实例，内部持有原巡逻控制器。只读输出 `Position`、`Motion`、`State`。
- `Engage(now,target)`：caller 已做被动仇恨与目标资格判定后提出目标；不是可见通知或主动索敌入口。返回是否进入 Hunt/攻击等待。
- `Advance(now,ownerAlive,target)`：使用单调世界时钟和当前目标推进；同 timestamp 也处理目标失效、租约替换与自身死亡。

共享实例负责资格、敌我、候选表/仇恨、目标租约和 HP 提交。当前若采用 actual damage 作仇恨增量，属于明确的本地候选政策，不能称为完整旧 AddHate 公式。连接 runtime 根据 Motion 变化发送新 goal、速度及 Stop，控制器不直接操作 transport。

## 输入政策与状态

`GuardRadius>0` 使用 caller 的当前数值；0只有显式 `V15Ordinary45` 或 `V15Boss75` 才回退45/75。这两个值来自旧P59/P60，当前相同 key 缺记录，枚举名保留候选来源。Unknown 默认在进入 Hunt 时 Hold，不能默认为无限追击；显式 DisableGuard predicate才绕过它。

`GroupNoneBirth` 表示 caller明确当前实体未绑定MonsterGroup，返 birth；`GroupAttackStart` 表示已具备相应组/运行来源，返首次 engage anchor。Unknown return policy在接受目标之前 Hold，不先追击再猜返回点。当前普通无组实体不能根据名字、ID或AI原列臆造组关系。

候选 predicates独立于当前网络标志：静态 NoAttack拒绝Engage并继续合法Roam巡逻；NoMeleeAttack在无技能执行器时停留 Hunt并记录原因，不虚构一次普攻。GuardFromBirth选择出生锚点，否则首次engage位置为guard锚；后续同目标或caller明确换敌不重新锚定。SkipReturnRecovery由caller在真实Return完成后决定恢复业务，控制器不改HP。

Hunt phase0先以 `selfRadius+targetRadius+maxRange` 做包含边界的攻击范围判断。已经在范围内则停止进入 CombatAwaitExecution。开始追击后接近边界是：

```text
adjusted = maxRange > 0.5 ? maxRange - 0.5 : maxRange
edge = selfRadius + targetRadius + adjusted
goal = self + (target - self) * (distance - edge) / distance
```

二维移动按 runSpeed×elapsed，并截到该边界。当前目标移动后重新计算方向/goal；goal变化超过平方距离1才发布更新，权威位置仍逐次朝最新目标推进。这是直线候选，没有恢复绕行、寻路、地形或 line-of-sight失败码。

CombatAwaitExecution保留有效目标和非零配置速度，重复快照不制造新的Motion revision，也不自动跳到一次命中/下一攻击循环。目标离开范围则重新Hunt；目标死亡、离开共享世界或租约改变则Return。自身死亡立即停止在最后已提交的位置并进入终态，不能用旧段向死亡时刻补跑。

Return按runSpeed向明确锚点移动。抵达后增加 `State.ReturnCompletions`，清锁定目标并恢复Roam；没有额外2秒返程休息。caller可据完成计数与SkipReturnRecovery处理已映射的恢复/关系清理，不能把重置HP、全部buff或全部技能CD塞进控制器。

## 巡逻连续性与时钟

`ScenePatrolController.Pause(now)` 先推进到当前活体位置，保留cursor、RNG、previousGoal和源槽。Hunt/Return期间不推进巡逻。`Resume(arrival,position)` 从最终位置选择下一源槽，不重新创建cursor0控制器，也不回放离开Roam的时间；重复源点仍使用已有previousGoal/RNG和原等待政策。

粗tick跨过Return抵达时刻时，按真实 `lastTime+remainingDistance/runSpeed` 恢复，仅把抵达之后的余量交给Roam。这样既避免暂停期巡逻补跑，也保证粗细tick的最终位置、源槽、目标与revision一致。全生命周期Motion revision累加巡逻内部变化与Hunt/Return转换，恢复时不回退至巡逻旧计数。

profile要求有限正速度、可在当前速度消息表达的centi值、非负有限radius/range/guard；出生与巡逻目标要求当前压缩坐标可表示。失效或不支持的目标位置进入返程/诊断，未将异常值变成无限范围。

## 验证与边界

`SceneOrdinaryAiControllerTests.Run` 覆盖：移动目标改goal、双方radius与0.5范围边界、同时间失效/死亡/租约替换、deathfreeze、暂停100秒后保留cursor/重复goal、Guard0的45/75/Unknown/birth锚、None/AttackStart/Unknown返程、NoAttack继续巡逻与NoMelee不伪造执行。粗细Return跨界3.5→10→25秒验证完整Position/Motion（含revision）/State相同。

独立输出 `work/build/ordinary-ai-check/` 构建零警告/错误；仅调用新FSM与既有ScenePatrolStateTests，两者PASS。日志为 `work/logs/20261009/ordinary-ai-controller-build.log` 与 `ordinary-ai-controller-tests.log`，测试入口与服务装配由整体检查统一验证。

本模块没有恢复选技能、攻击deadline效果、宠物/召唤/水中/魅惑、MonsterGroup生成关系、碰撞、buff或奖励业务。调用方只给满足普通core前提的profile；未知来源保持可诊断的拒绝/Hold。测试证明服务器状态与时间/几何关系，不证明当前官服算法相同或原生动画已实机验收。
