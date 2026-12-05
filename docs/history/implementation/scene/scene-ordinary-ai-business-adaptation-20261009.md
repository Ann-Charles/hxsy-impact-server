# 普通追击、返程与原生止动接入（B11 / I07）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../combat/combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。当前资料读取和止动线格式已确认；普通状态机按已读清的V15业务接入C#候选。
这批完成被动追击、警戒返程和巡逻恢复，尚未接入普通攻击命中、技能选择、导航或返程生命恢复。
TCP与规范库审计记录的是服务端结果；客户端动画、地形、对话及商店显示仍需实机验证。

## 样本与证据分工

| 来源 | 身份及端点 | 本批用途 |
| --- | --- | --- |
| 当前Impact | game.bin，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；MCP13336 | 当前字段、原键、模型尺寸和Stop消费链 |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` | 校验只读ClientResourceCatalog身份 |
| 当前规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256 `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949` | 唯一静态业务资料源，未修改 |
| V15参考 | ZoneServer，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；MCP13338 | Hunt/Return算法、范围与选敌滞回候选 |

V15完整Hunt `0xA81610`、Return `0xA82D50`、Guard `0xA71E70`、InAttackRange `0xA71D40`、
运行组来源与返程目标见[Hunt/Return还原](../../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md)。
旧参数59/60为45/75，当前Parameter缺这两键；不能称为当前官方默认。
选敌流程与当前前十列映射见[V15参数与目标](../../research/v15/v15-ai-parameters-targeting-reconstruction-20261009.md)、
[当前AI字段](../../research/impact/impact-ai-runtime-fields-20261009.md)。所有旧地址仅绑定页首参考样本。

## 当前映射与资格

`ClientAiMovementCatalog`按原AI键读取当前C_Ai V.3/48的前十列，保留原字段、来源行、完整hash。
浮点空文本保持已确认的native0与WasEmpty标记；非空非法值不能变成0。
无效runtime prefix只取消候选Runtime，独立合法Walk/Run及基础出生仍保留。
`ClientSceneCatalog`追加Biology原列7的int32类别、列12的完整ulong flags、列15的float攻击范围。
类别4/11首领、NoAttack/NoMelee与Guard相关掩码的用途明确属于V15业务候选；未声称当前客户端已证明相同语义。

`ClientModelBoundsCatalog`复用现有只读资源Catalog，查询已经选定的picture ID。
BoundInfo原列8→record+20→model+52→当前虚槽200 getter的读取链独立闭合；七个float位于原列3..9。
m/n biology模型树与r坐骑树分开；保留前导零、源行及重复/缺项诊断，不用自增ID、不虚构size0。
模型scale未乘入尺寸；V15双方size的射程几何作为候选消费。详见[模型尺寸资料](model-bounds-catalog-20261009.md)。

`SceneOrdinaryAiProfileFactory.CreateForPlacement`只给type5普通怪构造候选Profile：

- 基础出生仍须独立通过现有启用、条件、数量与寿命资格，不能由AI重新创建暂缓演员。
- 已存在路线须为完整mode3、event0、WalkRun0/1，所有目标适配当前unsigned运动坐标。
- 明确无路线只接受Patrol为空且原键为空、0或-1；缺失正数键、异常或特殊路线不能静默变成普通无路线。
- 需要有效Walk/Run、Runtime、类别、64位flags、攻击范围及biology模型尺寸；Field9非0的保持距离分支暂缓。
- type2可攻击物件、type3普通NPC不取得Profile。物件仍可接受现有内部伤害入口，位置与AI保持静态。

本地world没有MonsterGroup，普通候选明确使用GroupNoneBirth。公共控制器另外表达GroupAttackStart与Unknown；
Unknown在追击入口进入Hold，避免先发目标后才发现没有合法返程策略。

## C#调用链与状态

```text
当前规范库 -> ClientSceneCatalog / ClientAiMovementCatalog / ClientModelBoundsCatalog
  -> ZoneSceneRuntime.CreateSharedScene：出生、路线和Profile资格分开
  -> SharedSceneInstance：每actor唯一SceneOrdinaryAiController、Threats与共享状态
TryDamage：共享时钟推进 -> 服务器范围校验 -> 实际HP提交
  -> 正数实际伤害累计本地hate -> 选当前有效玩家及lease -> Engage
UpdateActors：Roam / Hunt / CombatAwaitExecution / Return / Hold / Dead
  -> 当前Position + Motion revision + AiState快照
ZoneSceneRuntime每连接视野：HP差值 -> 速度变更 -> 新目标或原生Stop
```

本批Threats只从正数实际提交伤害创建，金额为明确本地damage-as-hate，不冒称已实现V15 AddHateFormula。
看见玩家、AOI进入、零伤害均不产生目标。当前S002所有53个type5的ScanChance为0，未开启主动扫描。
V15候选Think保留当前敌人原始hate作滞回基线；其他目标按XY距离平方小于2除1.1、否则除1.3，严格大于才替换。
先清理死亡、离场与旧Guid租约，角色ID相同的新登录不继承旧关系；所有观察者共享同一个目标、位置与HP。

Roam沿用B10逐槽选择、速度和休息。首次Engage保留实际战斗起点、暂停巡逻及源槽游标。
Hunt使用最新共享目标，双方尺寸加最大攻击范围；开始追击后最大范围大于.5时内缩.5。
在实际delta内按Run推进，目标变化距离平方大于1时发布新goal；到范围内Stop并进入CombatAwaitExecution。
该状态没有施法、命中、伤害、动画或CD副作用。NoAttack继续Roam；NoMelee保持Hunt并止动，不伪造攻击成功。

Guard使用显式当前范围，0则采用注明来源的V15普通45/首领75；候选DisableGuard与Birth锚点按完整u64读取。
目标失效或越界进入Return。返程到birth后清理本地threat，恢复Walk和保留游标的下一源槽。
追击/返程时间不会补跑旧巡逻；跨过实际返程抵达时刻的粗delta只把抵达后的剩余时间用于Roam。
死亡立即冻结当前坐标；同时间戳的死亡/离场/租约变化也执行失效检查。
ReturnCompletions可供后续生命、buff与CD消费者接入；本批不重置HP、奖励、效果或冷却。

## 原生Stop

当前S44113 mode7完整目标保持；mode101经当前handler进入biology控制桥接，取消模型位移并清理移动命令队列，
随后应用源XY。包为34字节，目标位清零，五个尾DWORD为0；最后一项0禁用可选效果。
Stop不改基础速度，避免speed0路径重新消费剩余队列。链与原始证据见[止动协议](../../snapshots/20261016/protocols/scene-motion-cancel.18.0.1.58.md)。

连接在到点、休息、攻击等待与移动中死亡时发送Stop；死亡HP先发、Stop在Remove前。
迟入视野时剩余距离不足原生1单位阈值不发无效mode7，最终Stop补齐共享坐标。
静态物件不产生运动包，存活演员离开视野沿用Remove。未把S38043敌对关系byte当作FSM同步。

## 自动验证与实机边界

生产路径五分钟600×500ms审计为`work/exports/18.0.1.58_21b311448cd9/ai-motion-business-20261009/scene-audit-v2.json`：
391基础演员、68暂缓、338静态物件/NPC；42普通怪持续巡逻与休息且取得候选Profile，11特殊/不支持路线保留静态。
53/53 type5有当前有效Runtime，42/42支持普通路线有尺寸；ScanChance非零0、巡逻速度资料回退0。
每条记录保存源路线、runtime字段、模型半径来源、候选Profile与初始AiState，没有另外复制运行静态资料源。

回归包含prefix异常隔离、模型键/字段/hash、Hunt尺寸边界、Guard/未知策略、死亡/租约、粗细时钟跨Return一致、
暂停后保留源槽、共享被动hate、物件受击静止、特殊路线资格与原生Stop顺序。
统一检查和运行副本的最终结果由本批`batch-final-validation.json`登记，失败首轮日志保留，不以此前B10检查替代。

实机需验证木箱/土堆、出生点暂缓演员、普通巡逻停步、NPC对话/商店开窗与关闭后移动。
普通成功战斗、地形/碰撞/路径、动态技能范围、主动扫描、刷新数量/时钟、任务活动启停和复杂NPC脚本仍有独立缺口。
事件生成跨服务送MissionServer，不能将Zone入口或暂缓生成策略当作完整任务/活动调度。
