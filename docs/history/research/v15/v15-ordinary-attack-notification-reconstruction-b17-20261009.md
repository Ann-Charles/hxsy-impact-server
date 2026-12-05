# V15 普通攻击通知与当前最小接入候选（B17）

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

日期：2026-10-09。本批只读研究，无生产、测试、数据库、运行副本或公共状态文档变更。

**V15 普通近战使用两阶段的 ClientMeleeAttack：起手携带已裁定总伤害，延迟切片提交 HP 后，每个切片发送 motion=FFFF 的直接结果。普通空效果分支不需要 ClientEffectReport 的资源 key，也不需要为当前 S45144 合成 Field40。** 当前 HP 与 S219 的布局、消费者来自 Impact 独立证据；旧结果掩码和排期作为 V15 业务候选，不能称为当前原生服务端生产规则已证明。

## 样本、核验和覆盖

参考模块为 V15 `ZoneServer`，image base `0x400000`，完整输入 SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
下载包 SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。

开始前读取 README、layout、server-reference-policy 以及 B12/B13/B14/B16 战斗报告。
本批执行 `uv run --frozen task ida:check -- --port 13338`，再通过同一显式端点的
`task ida:read` 实际读取 module、base 和完整输入 hash；均匹配上述样本。
没有访问 IDB 文件、切换模块或使用其它 IDA 会话。

新原件目录：`work/exports/v15-server_ff7e039fe330/ordinary-attack-notification-b17-20261009/`。
`evidence-index.json` 登记新响应、复用原件、日志及报告的路径、SHA-256 和完整性。
地址均为该 V15 样本 VA，RVA=VA−`0x400000`。

复用已读完整函数，不重复导出：

| 真实消费者 | VA | 已保存覆盖 |
| --- | --- | --- |
| CAIFSMCombat::Attack | `0xA802F0` | B12 完整 362 条汇编，两页合并 |
| CBiology::Attack | `0x93D700` | B12 完整 193 条汇编 |
| CEventDelayDamageCut 构造 | `0x646B30` | B12 完整 176 条汇编及反编译 |
| CEventDelayDamageCut::Execute | `0x646660` | B12 完整 129 条汇编及反编译 |
| CBiology::AttackResult | `0x943A70` | B12 完整 226 条汇编、167 行反编译 |
| ClientMeleeAttack::Serialize | `0x5A5BA0` | B12 完整 9 行反编译及 26 条汇编 |
| ClientUpdateAttr::Serialize | `0x5A5240` | B10 已保存完整汇编；单 actor/key/value |
| CCharacter::GetHurt → ILifeEntity::GetHurt | `0x9C8E80 → 0xA3D4A0` | B05 完整 413 / 467 条汇编 |
| CEC_HP::Execute | `0xB07680` | B02 完整分页汇编；本批复核通知字段窗口 |

新读取 ClientEffectReport::Serialize `0x6781C0` 全 27 行、generator `0x670BA0` 全 15 行，
以及构造器 `0x94BD90` 全 26 行 / 28 条汇编和实际 vtable 生产者引用。
构造器反编译带 local-allocation 警告，栈参数/最后 flags 以同 MCP 完整汇编为准。
首次 symbol job 的 Python 作用域错误响应保留，不作证据；修正后的大结果有 MCP
`output_truncated` 标记，随后从该 MCP 明示 `/output/...json` 下载完整导出，保留两个原件。
完整 stdout 为可解析 JSON，共 761 项符号，不把初始 4023 字符截断文本称为完整结果。

## 起手的实际职责

普通无技能的 Hunt/Combat 调度、范围、deadline 和 flags 门复用
[B12 执行链](v15-ordinary-attack-execution-reconstruction-20261009.md)。
Hunt 接近后进入 Combat；Combat 在合法范围、目标存在、NoAttack/NoMelee 未禁止、
没有优先技能且 `now > attackDeadline` 时调用 `CAIFSMCombat::Attack`。
本地 FSM 的 `CombatAwaitExecution` 是显式候选接口，并不自行等于命中或扣血。

`0xA80716` 调 owner 虚槽 +328，实际为 `CBiology::Attack@0x93D700`。
这一步计算总 damage/result，尚未写目标 HP。普通分支：

1. 目标 `LifeEntityCanDo(action0)` 和状态资格失败可返回特殊 result `0x20`。
2. `CalculateHitRate` 的 signed16 阈值与 `GetShortRand(10000)` 比较，阈值 **>=** roll 才接受；失败 damage=0、result=8。
3. 命中计算物理 damage，result 带 `0x01`；物理暴击阈值 **>=** roll 且暴击伤害为正，附加 `0x02`。
4. 觉醒额外闪避为独立 `0x800` 路径，不在已实现 ordinary/low-level/empty-effects 候选子集。

以上结果数值来自 V15 实际 producer，不用它证明当前 S219 的全部 flags 含义。
精度、随机与最终属性分别复用
[B14 纯伤害候选](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md)和
[B16 最终属性候选](../../implementation/scene/biology-final-attributes-candidate-b16-20261009.md)。

动作选择和模型 keys 得到后，`0xA808F1` **先**构造 DelayDamageCut，`0xA80900` 经 owner
虚槽 +128 加入事件容器。随后 `0xA80974` 向可见范围广播 ClientMeleeAttack 起手：

| V15 object 字段 | 起手写入 | producer VA |
| --- | --- | --- |
| +8 / +12 u32 | source / target 实例 ID | `0xA8093B / 0xA80952` |
| +16 i32 | 本次已裁定的 **总 damage** | `0xA8095F` |
| +20 u16 | 已裁定 result 原始低 word | `0xA80966` |
| +22 u16 | 选中的普通 motion 原始低 word | `0xA8096E` |
| +24 u16 | 0；本字段完整跨路径语义未知 | `0xA80959` |

该旧 serializer 写 source DWORD、target DWORD、amount DWORD、三个 short，body=18。
这个长度不是当前证明；当前 S219 的独立 reader 已确认同宽布局。
起手 amount 是“本轮总裁定值”，不是单 cut 的 actual HP delta，也不是客户端伤害事务。

## DelayCut 排期与 HP 提交

构造器保存 source/target ID、总 damage/result/hurtType、模型 keys，复制 keys 后生成 cut 数组。
普通 result 带 miss `0x08` 且 keys>1 时只保留首 key。
对实际剩余 N 个 cut，用 signed 整数除法均分 totalDamage，余数加在最后一个 cut。
keys 为空的旧异常除法不作为 C# fallback；当前缺 hit/end 必须拒绝创建计划。

首 deadline 为事件构造 now 加 `首 key.time + flyTenths`，时间为 tenths；旧 Monster 的
GetHitDelayTime `0x566E20` 恒 0。动作 key 缩放、攻速、signed16 窄化和具体边界见
[B13 时间候选](../../implementation/combat/ordinary-combat-adaptation-plan-20261009.md)。
当前 Motion.ini 是 float seconds，转 tenths 是已明确记录的本地适配；不能再按 rate 把每个 deadline 乘一次。
另有明确差异：旧 `0xA80789..0xA80832` 对普通 Attack 也按双方 XYZ 距离和 DefaultFlySpeed
求 flyTenths，首 cut 加此偏移；当前 `CreateSlices` 只返回缩放后的模型 key deadline，没有 flight 输入。
如采用纯近战无 flight 的本地候选策略，应明示该差异；复用旧飞行算式仍需该默认速度的真实初始化来源、
当前 XYZ 或合法落地位置策略，不能称现有 timing API 已逐项复刻旧首 deadline。

Execute `0x646660` 每轮只执行一个 cut：

```text
source = Zone.GetLifeEntity(savedSourceId)
target = Zone.GetLifeEntity(savedTargetId)
if source/target 缺失或死亡: remove event
else:
    source.AttackResult(target, cuts[index], savedResult, hurtType,
                        first=(index==0), totalDamage, key[index].reaction)
    index += 1
    if 已末cut或任一方死亡: remove event
    else:
        delta = keys[index].time - keys[index-1].time
        if delta <= 0: log and remove event
        else: 在原deadline上增加delta与已读delay项，等待下轮
```

没有在该 Execute 重新随机命中、重新选动作或重新检查距离，也没有在一次晚 tick 内补扣全部切片。
当前候选支持等时 keys、但每 dispatch 仍只提交一个 cut，是明确的本地差异；旧 `delta<=0` 会终止事件。
当前实例 incarnation、玩家 lease 和 combat-cache revision 是本地更严格的失效键，不声称 V15 携带 Guid。

`AttackResult@0x943A70` 先再次执行目标 `LifeEntityCanDo(action0)`。
通过后 `0x943B55` 调目标虚槽 +344 GetHurt；角色为 `0x9C8E80 → 0xA3D4A0`。
无吸收/护盾/濒死保护的分支写 `HP=max(0, oldHP-max(damage,0))` 并返回死亡 bool。
GetHurt 可以改写 damage 引用；普通 overkill 没有强制把它夹成实际 HP 减少。
例如 HP10、damage100，HP0、修正 damage 仍可为100，actual HP delta 为−10。

## 每个切片的两个通知

GetHurt **写回 HP 后**，`0x943B88` 在死亡 bool 为真时将 result OR `0x04`。
随后构造如下旧消息，再广播，最后执行死亡与首次命中/闪避触发器：

| 旧通知 | 真实字段与 producer |
| --- | --- |
| ClientUpdateAttr | target ID、key0、**当前绝对 HP**；`0x943B5B` 读 target+320，`0x943B9B` 写 value，`0x943BA5` 写 key0 |
| ClientMeleeAttack | source/target，**本 cut 经 GetHurt 修正的 damage**，result 低 word，motion=`0xFFFF`，该 key 的反应参数低 word；`0x943BED..0x943C1E` |

反应参数来源由 Execute 的 `0x646702` 读取 `key+16`、传 stack argument，并由
`0x943BFB / 0x943C1E` 装入结果最后 short。这里不能据旧参数给当前 S219 最后 word 命名或赋非零值。

目标虚槽 +840 `0x943C3E` 控制是否将 HP command 加入可见广播 vector；HP 另向队伍过滤广播。
ClientMeleeAttack 结果始终加入该 vector，`0x943CAD` 从 source 的可见范围广播。
死亡时 `0x943E23` 调目标 KilledBy；first cut 控制 HitTrigger/MissTrigger 仅触发一次。
这些通知不是 GetHurt 自带，旧团队过滤规则也不是当前每连接 AOI/HP 基线的映射。

**没有另外一个“整次攻击结束才发”的统一 FFFF 包。** 每个成功执行的 cut 都产生上述直接结果，
最后一个仅因序号/死亡终止事件。动作结束和下一 Attack deadline 是另一套调度。
Attack 共同尾部按实际当前 now 设置下一 deadline，并消费调度机会；不能由观察次数补跑逝去的攻击。

## Field40：用于排除效果链，而非普通攻击前置依赖

V15 `ClientEffectReport::Serialize@0x6781C0` 写 source、target、resourceID、attributeKey、
signed-positive count、signed vector、flags，body=`20+4N`。
构造器 `0x94BD90` 实际参数为 casterID/victimID/resourceID/type/value/state，初始 vector 含一个 value。
其真实 vptr `0xFCE378` 的调用者主要为 CEC_Damage、CEC_HP、反弹、转换、吸血等效果宏。

复用完整 CEC_HP 汇编的 `0xB078CD / 0xB078D8 / 0xB078FC`：资源 ID 取 macro 持有的
definition 首 DWORD，经 object+16 入 ClientEffectReport；key0，vector 保存治疗正 delta 或伤害负 delta。
`0xB07951` NotifyClient，`0xB07979` 可见广播。角色濒死保护也能发送 EffectReport，
因此结论只覆盖 ordinary **empty-effects、无保护** 分支，不能声称所有 GetHurt 永不发效果结果。

当前 [B17 资源研究](../../implementation/combat/ordinary-result-resources-b17-20261009.md) 已独立确认 S45144 Field40 查
**C_Enchant.ini / C_ItemMallEnchant.ini 的共享 holder**：真实 ctor `0x1411AA380` / vptr
`0x1415952E8`，manager 虚槽 +864 为 `0x1411DA420`，从 manager+1584 树按 key 查找，
缺项使用 manager+1600 默认记录。实际 loader 分别绑定两个当前资源来源。
官服那8条 Field40=51245 在当前规范 C_Enchant 中为“狂怒霸气 LV4”，不能作为 ordinary 多段攻击的示例。

所以当前 ordinary 候选可以选择已支持的 HP+直接结果组合；无需 invent Field40=0、复制51245，
也不把当前 S45144 的效果缓存 deadline 当 ordinary 的 server damage deadline。
若未来支持具体附魔，才依据当前该效果 key/flags 的资格单独生产 S45144。

## 当前可实施接口与剩余资格

Impact 样本 `game.bin` SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 本子任务开始时／B16读取快照 SHA-256：
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
该值是历史快照，不能当作 root 本批 KFM 导入后的最终规范库整体 hash；最终值由 root 发布清单登记。
本批静态来源查询由当前 B17 资源/模型代理完成，不另导表或建立替代 runtime 数据源。

| 输入 / 资格 | 当前已有 | 本批最小策略与边界 |
| --- | --- | --- |
| 普通 actor / 目标 | 共享 type5 普通来源、alive、位置、被动仇恨目标、lease/incarnation | 起手与 cut 均核资格；特殊活动、未知 Return、NoAttack/NoMelee 保持拒绝 |
| 最终怪物攻/暴击/命中/Recover | 八项当前 typed 原列和 B16 calculator | caller 明确 low-level、empty combat effects；不把 raw base 直接当 final，不把审计假设自动当 live 资格 |
| Wave | 53普通布置/22定义原14精确空串，typed0+WasEmpty=true | wave0 当前合法候选；非零显式 unsupported |
| 玩家最终 Defence/Dodge | B16 PlayerData+36/+40 实际 UI 消费与来源受限 cache | 仅已资格 Level1/Class4/provenance；known0可用，unknown不代0；ValidLevel单独由server验证，不从Level或sentinel推断 |
| 间隔 | typed raw17、final Recover、候选真实参数和 calculator | 不用 raw17 直接当 deadline；最终 signed tenths 校验 |
| 动作 / keys | 当前 Motion.ini catalog、实际默认家族证据；本批 KFM→实际NIF映射见 [B17模型报告](../../implementation/scene/model-ordinary-action-family-b17-20261009.md) | 静态NIF/key关联不等于实例动态family已资格；未知dynamic family仍hold，缺 timeline/hit/end 拒绝，不补1020/默认hit |
| 伤害与切片 | pure damage/timing calculators、共享有序 plan | 一次起手裁定 totalDamage/result；miss仅首cut；均分/尾余数；不每tick重roll |
| HP提交 | CharacterCombatStore + shared gate、target-cache revision | 先耐久提交再产生发布记录；失败前不消费cut，commit后throw不是可回滚契约 |
| 当前发布 | S53742 自身玩家HP实际 delta、既有biologyHP同步；S219 body18 起手/FFFF direct | 合格视图对同一HP变化只发一次；不同时S45144(key0)重复扣HP；显示flags采用当前消费者已确认子集的显式候选映射 |

建议 caller 在权威实例内生成不可重放的 attack plan，记录 outcome、totalDamage、选中 motion、
typed keys/deadlines、target lease 和 cache revision。起手只发布动作+总裁定值。
到期按顺序一个 cut，经现有 SQLite/共享提交拿到 actual HP delta 和 death transition，再发布一次
既有合格视图的当前 HP 同步和一次 S219 FFFF direct 数字/反应；修正 damage 与实际 HP delta 分别保存。
overkill 显示修正 damage 是 V15 行为候选，选择 actual loss 则是本地政策差异，不能混称。

目前 ZoneSceneRuntime 集中同步本连接自身玩家 HP，并同步已出生 biology 的 HP；
本批没有证明任意别人的正 ID 玩家可以走同一属性路由，也没有新增完整多玩家场景广播。
攻防交接只要求目标所属连接拿到一次 HP 变化，其他观察者的数字/动作仍需明确当前目标可见与路由资格。

当前 S219 nonFFFF Start `0x14052B790` 完整 137 行不读取存量 amount+20，也不扣 HP。
queue pump `0x14047703D..0x140477051` 在 IsActive=false 后调空完成槽 +16 并析构，
不会正常调用 Force 槽 +32。Force `0x14052AB00` 显示存量 amount、做反应但不提交 HP；
实际调用者是积压>4、优先队列冲突/待执行队列清空等异常清理路径。
当前 active command 的 queueClear 分支只析构，不因此自动产出结果。
正常多段 cut 应由 server 明确发 FFFF 结果，不依赖客户端结束时自行推断命中。
当前普通 flags 的真实显示组合以并行 B17 资源/结果报告为依据，不因旧mask相同就升级为当前证明。
当前最后 word 仍须保持明确的本地值/不支持边界，不复制旧 key+16。

当前 FFFF direct 将 raw flags 原样填入结果 record+8，随后分别进入数字和反应消费者。
并行当前 MCP 已核的最小显示子集如下；这只是当前消费行为，生产选择仍是显式 V15 候选：

| 候选 raw flags | 当前实际数字/反应分支 | 保留边界 |
| --- | --- | --- |
| 1 | `0x1404DD490` 的 mask0x01 数字分支，style0，按观察者关系红/白 | 可承载普通已裁定数值；不自行扣 HP |
| 3 | 先匹配 `0x102`，黄色 style1/8；`0x1404E2970` mask0x02 选择另一反应/声音 | 与 V15 暴击候选对应，不冒充当前 server producer 证明 |
| 5 | 数字仍走 mask0x01/style0 | 本链没有证明 mask0x04 为当前死亡；死亡只能以共享 HP/transition 为权威 |
| 8 | `0x808` 数字分支 style2，反应 helper 返回单独资源 | 对应 V15 miss 候选表现；不能用 flags 伪造命中/HP事务 |

`0x1404E2970` 当前完整 105 行没有消费 mask0x04；不为旧 death mask 自动赋当前语义。
精确当前窗口、样本/原件与 flags 其它分支见并行 B17 资源报告。

本批不新增纯模块：现有计算器和计划接口足够承载已读普通流程。
接入时所需新增的是 caller 资格、权威调度与发布协调；旧效果 resource key 不再是普通分支阻断项。
本报告没有证明装备/附魔/免疫/觉醒/元素/PVP/动态成长等复杂分支，也没有开启自动近战或真实客户端验收。
