# V15 怪物战斗 AI 原生代码参考

状态：2026-10-08，完成少量关键函数的只读 MCP 复核。没有执行参考包程序、修改服务端或资料库，
也没有修改、保存或关闭 IDA 数据库。本页说明旧包的服务端职责，不能作为当前 Impact 地址或协议证据。

## 结论

**V15 的怪物巡逻、选择目标、追击、攻击计时、技能调用及脱战回归都由 ZoneServer 驱动。**
本轮已经得到一条实际代码链：
`Roam 选择目标 → ToHunt → 进入攻击范围并等待计时 → ToCombat → 技能工厂或普攻延迟伤害事件`；
目标丢失或越过守卫范围可进入 `Return`，返程状态负责回归点、关系清理及恢复巡逻。

这意味着本地 C# 服务端需要维护怪物状态和调度器。客户端资料中的 AI、技能、巡逻配置可以提供参数，
但不会替服务端执行这条链。这里没有证明“所有怪物都按最高仇恨值选择目标”：
读到的 `Roam::SelectEnemy` 确实存在候选过滤后随机选人的分支。

## 样本和复核边界

- ZIP：`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`。
  SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
  “V15.001.01.16”仍为发布者标注，不视为包内独立确认的构建号。
- 模块：`ZoneServer`，64 位，基址 `0x400000`。
  SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- MCP 样本核对：`work/exports/v15-server_ff7e039fe330/combat-code/survey-13338.json`，
  记录模块、基址、哈希及当前 IDB 路径。
- 本轮按已授权的旧包分析端点 `http://127.0.0.1:13338/mcp` 查询；
  每批由 `uv run --frozen task ida:read -- <job> --port 13338` 检查 MCP 连接。
  当前 Impact 客户端仍使用工作区规定的 13336，不复用这里的地址。
- 以下地址均为此 SHA 的 VA；RVA = VA − `0x400000`。对象偏移只针对此原生样本。
- 原始查询、失败反编译、分页输出和反汇编窗口全部保存在
  `work/exports/v15-server_ff7e039fe330/combat-code/ai/`。

`Attack`、`Return::Update`、`CheckUseSpell` 的反编译分别在调用点
`0xA808F1`、`0xA83C80`、`0xA773C7` 失败。本轮没有修改类型或 IDB，
改用同一 MCP 的 `py_eval` 读取带地址的反汇编窗口及调用指令。
`Roam::SelectEnemy` 的 246 行反编译用首 200 行和 offset 190 的尾页合并复核，
没有把分页的 `truncated=true` 当作完整单页输出。
所引用窗口的 `stdout` 能完整解析，未发现 `_meta.ida_mcp.output_truncated`。

## 函数入口

| 函数 | VA | RVA | 本轮证据 |
| --- | --- | --- | --- |
| CAIFSMRoam::SelectEnemy | 0xA851B0 | 0x6851B0 | 完整分页反编译 |
| CAIFSMRoam::Update | 0xA85670 | 0x685670 | 选择目标与消息分支窗口 |
| CAIFSMHunt::Update | 0xA81610 | 0x681610 | 攻击范围、计时和状态消息窗口 |
| CAIFSMCombat::Update | 0xA809F0 | 0x6809F0 | 完整 187 行反编译 |
| CAI::CheckUseBattleSpell | 0xA76180 | 0x676180 | 完整 54 行反编译 |
| CAI::CheckUseSpell | 0xA76AA0 | 0x676AA0 | 目标/技能字段与实际工厂调用窗口 |
| CAIFSMCombat::Attack | 0xA802F0 | 0x6802F0 | 触发调用与延迟伤害/广播窗口 |
| CAIFSMReturn::Update | 0xA82D50 | 0x682D50 | 回归点与清理分支窗口 |

## 已确认：巡逻目标、追击和战斗迁移

`Roam::SelectEnemy` 使用 `AI+0x10` 指向自身生物，
`owner+0x368` 保存当前目标。已有目标时存在直接保留目标的分支；
没有目标时遍历自身候选对象集合，检查 `IsAlive`（`0xA85288`）和
`CheckOutOfGuardArea`（`0xA852ED`）。
候选不空时，`0xA854CF` 调用 random，`0xA854EB` 按候选数取模，
`0xA854FC` 将选择结果写入 `owner+0x368`。

这个结论仅针对读取的候选分支：实体类型 139、1099、1291、3083 等还有额外分支，
部分会检查主人是否可伤害目标。候选集合如何加入、伤害仇恨如何排序，本轮没有展开。

`Roam::Update` 在 `0xA8571E` 调用 SelectEnemy；失败分支跳回巡逻处理，
成功分支在 `0xA85774` 构造 `ToHunt` 消息、`0xA8577E` 发送，
随后 `0xA85783` 调用 `ResetAttackStartCoord`。
因此巡逻发现目标后首先进入追击，而非立即播放攻击。

`Hunt::Update` 在 `0xA827FF` 以自身和 `owner+0x368` 目标调用
`InAttackRange`，成功在 `0xA82806` 跳至 `0xA829F2` 的计时判断。
判断读取 `ICurrentTime::Timer` 与 `AI+0x100/+0x108`；
满足后 `0xA82A34` 广播当前位置，再在 `0xA82A4D/0xA82A57` 发出 `ToCombat`。
同一函数还包含守卫越界、视线、靠近/绕过目标等分支；本轮未完整复原寻路算法。

状态名不是从匿名 `off_*` 猜出的；通过消息虚表前的 RTTI 指针核实：

| 消息虚表地址点 | RTTI | 确认类型 |
| --- | --- | --- |
| 0x11368B0 | 0x11369D0 | CAIMsgToHuntAIFSM |
| 0x1128FF0 | 0x1129170 | CAIMsgToCombatAIFSM |
| 0x1136930 | 0x1136A10 | CAIMsgToReturnAIFSM |
| 0x1128FB0 | 0x1129150 | CAIMsgToRoamAIFSM |

这些是状态迁移消息，不是状态对象本身的虚表。

## 已确认：战斗中先处理技能，再决定普攻或追击

`Combat::Update` 的实际主要分支：

1. `0xA80A66` 检查 `owner+0x368`：目标为空且 `owner+0x3A0` 也为空，
   在 `0xA80C27/0xA80C31` 发出 ToReturn；后一个字段非空时走 ToRoam。
2. `0xA80AE5` 调用 CheckOutOfGuardArea；越界先在 `0xA80C0E` 广播移动，
   再走上述 ToReturn 消息路径。不能把其他特殊实体分支中的距离常量当作所有怪物的脱战半径。
3. `0xA80B2A` 先调用 CheckUseSpell。返回真时不继续本轮普攻分支。
4. 未执行技能时，`0xA80D48` 检查普攻范围；在范围内且计时已过，
   `0xA80E9A` 才调用 Attack。计时存于 `AI+0x100/+0x108`，不是每 tick 一次攻击。
5. 不在普攻范围时，`0xA80D87/0xA80D92` 调用 GetNowPhase 和 CheckUseBattleSpell，
   随后通常在 `0xA80DE4/0xA80DEE` 发出 ToHunt。特殊实体配置会改变这条路径。

`CheckUseBattleSpell` 明确接受 0、1、2 三个阶段，其他值拒绝。
`0xA7620B` 生成一次 random % 100，同一次值用于后续回退检查：
阶段 2 尝试配置块 +248，阶段 1 尝试 +136，最后尝试 +24；
对应运行时覆盖块为 `AI+744/+632/+520`，存在各自启用标志。
每个块读取 +16 的技能 ID、+12 的有符号字节门槛，
通过 GetSpellData 取得定义，并要求实体虚函数 +0x1B0 返回 0xFF。
成功后 `0xA76350` 存入 `AI+0xB8`，`0xA7635A` 调用 CheckSpellRandomTarget。

这里确认的是“阶段、概率门槛、技能存在性及实体检查”的选择算法；
虚函数 +0x1B0 的完整约束、配置字段到当前 `C_Ai` 列的映射，以及概率边界，
必须在当前样本和资料库复核后才能接入。配置块 +104 被写入 `AI+0xD0`，
本轮不把它自行命名为冷却或施法时间。

## 已确认：选择技能会进入实际施法工厂

`CheckUseSpell` 在 `0xA76B08` 读取 `AI+0xB0` 目标 ID，
`0xA76B12` 检查 `AI+0xB8` 技能数据存在，
`0xA76B2B` 在自身节点取得目标对象。后续按技能类型分派：

| 调用点 VA | 实际调用 | 已读到的参数 |
| --- | --- | --- |
| 0xA77215 | CSpellFactory::CastToLife | 自身、目标 +0x38 的对象 ID、技能数据首 ushort ID、AI+0xE0 标志 |
| 0xA771F0 | CSpellFactory::CastToLocation | 自身、目标 X/Y、技能 ID、标志 |
| 0xA76C9F | CSpellFactory::CastToAnnulus | 自身、目标 X/Y、技能定义/技能引用、标志 |

还存在扇形、方向、十字、链等工厂调用，详见调用清单；本页不重复范围研究。
这证明怪物技能也进入服务端的共享施法执行体系，不仅向客户端发送一个动作。
技能选择、施法成功、命中、伤害、buff 是不同步骤，不能在选择成功时直接视为已经命中。

## 已确认：普攻触发、动画节拍和延迟伤害

Attack 中 `0xA80468/0xA80478` 调用双方 OnTriggerBefore，
`0xA80497` 调用 TargetTrigger，`0xA804D0` 调用 AttackTrigger，
之后有 OnTriggerAfter 及 CheckTriggerBattleEvent/CheckTriggerBattleTimer。
这些是实际函数调用证据，具体触发参数和效果宏处理留给战斗/事件研究。

`0xA80874` 读取 CKfm::GetMotionEndTime；随后按动作结束时间计算 rate。
`0xA808F1` 构造 CEventDelayDamageCut，参数包含自身、当前目标、
已算出的 damage/result、hurt_type=1、动作文本 key、fly_time、delay_time 和 rate。
`0xA80900` 将该事件传入自身虚函数 +0x80。
`0xA80974` 再调用 BroadCastToCanSee，广播命令对象含双方 ID、damage/result、动作 ID。

已确认存在延迟伤害事件和可视范围广播；本轮未单独解析 +0x80 的方法身份、
延迟事件取消规则或广播命令线格式。不能把动作播放时间等同于实际扣血时点。

## 已确认：返程目标和脱战清理

Return::Update 的首次状态分支在 `0xA82D86` 调用 CBiology::DoReturn；
该小函数 `0x93F140`（RVA 0x53F140）仅清除实体 +0x7C4 的 0x40 标志，
不是完整的“回满血”函数。

一般有怪物组的分支在 `0xA82DCF` 调用 CMonsterGroup::GetReturnGoal，
`0xA82DDB/0xA82DE3` 将返回坐标复制至 `AI+0x60/+0x68`；
`0xA82E25` 广播该移动目标。组不存在、特殊实体类型、事件动作等还有分支，
因此“返程永远是原始出生点”尚未得到证明。

清理路径的实证包括：

- `0xA839E2` 调用 UnhookAllFightingRelation。
- `0xA83A41` 将当前目标 `owner+0x368` 清零，
  `0xA83A4C` 删除 owner+0x7D8 的 int→int map；该 map 语义尚未确认。
- 若实体 +0x75C 非零，`0xA83A16` 调用 ChangeOwner(..., 0)。
- 清除多个 AI 状态标志后，`0xA83AC6/0xA83AD3` 发出 ToRoam。
- 如有收集到的同步命令，`0xA83B1B` 向可见对象广播；
  生物指针非空时 `0xA83B29` 调用 ClearAllDownTime。
- 完整调用列表还可见 RemoveAllEnchants、EffectToLife 等；
  未复核其所有条件，不将其简化为“脱战无条件移除所有 buff 或回满 HP”。

本轮窗口确认返程状态承担上述工作，尚未复原所有子阶段的到达条件和执行顺序。

## 对当前实现的可用模型与待验证项

可先按配置组织 `Roam/Hunt/Combat/Return` 运行时状态；对象维护目标、候选关系、
进入战斗坐标、返程目标、攻击计时、选定技能及技能目标。
战斗 tick 先处理正在执行的技能，再做普攻范围/计时检查或追击。
普攻、技能分别进入统一命中/伤害事件，最后向兴趣范围发送动作和结果。

这属于参考实现建议，不是当前 Impact 的实机验收结论。
以下缺口仍要补证据后接入，避免把旧偏移或规则直接复制：

- 当前版本 C_Ai 各阶段、目标规则和门槛字段的准确映射。
- 候选加入、伤害仇恨累计、仇恨切换及特殊怪物目标优先级。
- 当前技能工厂请求和事件的协议布局、动作与命中节拍。
- 守卫范围、地形寻路、不可达目标、返程抵达和 HP/buff 重置的完整条件。
- Boss 阶段事件、死亡事件、召唤生成器和副本结算；另见
  [V15 副本配置参考](v15-dungeons-reference.md)。

## 原始输出索引

原始目录：`work/exports/v15-server_ff7e039fe330/combat-code/ai/`。

| 结论 | 输出 |
| --- | --- |
| 完整 Combat 分支 | combat-update.json |
| 目标过滤与随机选择 | roam-select-enemy.json、roam-select-enemy-tail.json |
| Roam 迁移、实际技能调用 | roam-spell-branches.json、spell-roam-calls.json |
| Hunt → Combat 与计时 | hunt-combat-transition.json、hunt-combat-timing.json |
| 消息 RTTI、Attack/Return 调用清单 | attack-return-calls2.json |
| 阶段与技能选择 | check-use-battle-spell.json、get-now-phase.json |
| 延迟普攻与返程清理窗口 | attack-return-windows.json |
| DoReturn 仅清标志 | biology-do-return.json |
| 反编译失败证据 | combat-attack.json、return-update.json、check-use-spell.json |
