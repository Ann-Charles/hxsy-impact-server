# 当前实现与 V15：战斗、技能、属性和移动审计

> 2026-10-09 文档校正：V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续[B18自动攻击](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../../implementation/combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../../implementation/combat/combat-live-fixes-b28-20261009.md)及[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。

日期：2026-10-08。结论：**普通战斗主链尚未实现，差异很大；当前初始化、消息适配、持久化和跳跃不是需要推倒的工作。**
技能面板登记、敌对光标、跳跃的 `S8941` 以及药水回血都不能当作普通攻击已经接入。
本轮只读检查 C# 源码并复用已有 V15 MCP 证据；未追加 IDA 查询，未修改代码、数据库或 IDB，也未进行实机测试。

依据 [服务端参考与适配约定](../../snapshots/20261016/project/server-reference-policy.md)：已恢复的 V15 业务逻辑可参考实现，
当前 Impact 的消息、字段布局、数据定义及原始 ID 继续使用当前证据和规范库。
本文 P0 表示阻断普通战斗闭环，P1 表示明显影响规则或扩展，P2 表示局部候选策略待完善；
这是实现完整度评估，不把尚未承诺的功能称为已发生的线上故障。

## 来源

- V15 ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- V15 `ZoneServer` SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；
  image base `0x400000`。下文地址均为该样本 VA，不能用于当前客户端。
- Impact `.58` 客户端身份：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
  当前运行资料库仍是 `work/runtime/sqlite/impact_client_18_0_1_58.db`；本轮不建立旧表运行副本。
- 源码起点快照：`work/exports/v15-server_ff7e039fe330/implementation-audit/source-snapshot-start.json`。
  行号对应本轮阅读版本。主要旧端依据为 [施法处理链](v15-combat-server-authority.md)、
  [射程与范围](v15-spell-range-code.md)、[伤害与 HP](v15-combat-calculation-code.md)。

## 差异清单

| 级别 / 分类 | 当前实现与具体位置 | V15 已确认依据 | 实际缺口或适配结论 |
| --- | --- | --- | --- |
| P0 / 未实现 | `src/server/Impact.Server/Hosting/ZoneSession.cs:231` 只记录选目标；`:248` 只处理跳跃短请求；`:290` 未匹配返回 false。`Hosting/LocalServer.cs:269` / `:325` 仅归档未知包 | `CNE_CZ_ZoneServerSpellCastToLife::Execute 0x793D60` 按当前 node/目标 ID 查实体，在 `0x793E6A` 调 `CastToLife` | 当前没有 `C59811` 解析与普通技能执行入口；点击普通技能不会进入已有跳跃链。不是“固定命中/简化伤害”，而是主链缺失 |
| P0 / 未实现 | `Domain/PlayerSkillDefinition.cs:5` 只有职业/学习条件；`Persistence/ClientData/ClientSkillCatalog.cs:28` 读取对应列。`ZoneSession.cs:248` 没有通用施法对象、计时或技能冷却状态 | `CheckCanCast 0x5EE350` 检查定义、职业、技能拥有、状态；`ISpell::CastTest 0xAA13D0` 检查武器/冷却；`PutInDownTime 0x9DBCF0`；`OnCast 0xAA47D0` 和 `CEventSpellCasting::Execute 0xD0EDF0` 调度施法 | 未建立技能等级/引用、合法性、冷却、施法开始/完成/打断/生效生命周期。物品冷却表不等于技能冷却已实现 |
| P0 / 未实现 | `ZoneSession.cs:260` 调用的是跳跃专用 `SkillResult`；`Protocol/JumpPackets.cs:55` 明确只发送无伤害结果。`Domain/LocalSceneState.cs:13` 的实体仅有 ID/模板/位置，无 HP | `HitMagicSkill 0xA99FC0` 实际随机命中/暴击；`CalculateMagicSkillDamage 0x9878D0`；`OnHitLfeDamage 0xA9E8B0` → `GetHurt 0x9441F0` → `KilledBy 0x940280` | 尚无普通攻击/技能伤害计算器、目标 HP 写回、死亡交接及仇恨提交；不能由当前飘字或敌对光标推定存在 |
| P1 / 行为简化 | `Domain/CharacterInitialProfile.cs:36` 的派生数值为初始固定值；`:56` 其他职业为一级 1/1 HP；`:66` 双手斧为观察到的 362/351 快照。`Persistence/CharacterProgressStore.cs:20` 首次创建，`:30` 后续读 JSON | `CCharFormula` 已读函数依赖等级、攻防属性、效果数组、技能组、武器和元素修正；`GetMagicDamage(spell)` / `GetDefence` 等 getter 有实际虚表证据 | 保存和初始化已实现，基础属性/成长/装备/效果合成计算尚未建立。现有模型不是全职业属性公式；V15 初始成长算法本轮未恢复，不能判断 351 等初值与 V15 的确切差额 |
| P1 / 未实现 | `ZoneSession.cs:339` 装备移动成功仅发送格位更新；`:379` 强化后更新 profile/格位/金币/结果，未重算属性。`Persistence/StrengtheningStore.cs:135` 及 `:175` 只改金币扩展值。`ZoneSession.cs:477` 回血只更新 HP 和 buff 显示 | `CItemFactory::Equip 0x49BCB0` 的 `0x49C973` 调 `RefreshEquipChange 0x9EBFF0`；其 `0x9EC0D4` / `0x9EC171` 减/加装备属性，`0x9EC1FC` 调 `NotifyRefreshAttr` | 装备/buff/强化与 profile 派生属性没有通用联动。现有格位交换、强化倍率持久化、HP 恢复可保留；需要补装备和效果变更后的计算/刷新，不重新实现这些事务 |
| P1 / 行为简化 | `ClientSkillCatalog.cs:54` 只生成已观察初始登记；`:67` 仅双手斧一级普通技能；后续等级也保留该基线。`Domain/InitialPlayerAbilities.cs:15` 无资料库时只回退两跳技能 | `CCharacter::HaveSpell 0x9DBB80` 在服务器技能组查找；`CheckCanCast` 实际取得 `GetSpellLv` 与 `SpellReference` | 已读 21 职业的定义不等于各职业已学习/可施放。无学习/升级/主副武技能运行状态。固定 RawValue=1 是有意保留观察登记，不应直接改名为已证明的技能等级 |
| P1 / 行为简化；旧算法无法完整比较 | `ZoneSession.cs:219` 接受移动报告，只保存 SourceX/Y、回复源位置、更新观察点；`Protocol/MovementRequests.cs:37` 仅检验有限数；`Hosting/ZoneSceneRuntime.cs:52` 仅更换 observer | `IGameObj::HowClose 0xA2DDA0` 从服务端实体 XY 比较距离；`CSpellToLife::CastTest 0xAB8980` 使用双方尺寸和最小/最大射程 | 已有的是当前客户端移动 ACK，不是权威移动模拟。缺当前/目标位置随时间推进、移动状态/速度、地图合法位置及共享实体位置；将来射程应使用服务端状态。V15 玩家移动/碰撞函数未读，不能声称已找到其准确算法差异 |
| P2 / 行为简化；旧算法无法比较 | `Domain/LocalJumpState.cs:12` 固定平地重力/冲量，`:85` 二跳保留上行速度、下行重新给冲量；`:111` 预计平地落地。`:18` 报告新鲜度为本地 250ms 策略 | 现有 V15 报告没有恢复地面/二段跳的服务端函数；当前 `.58` 物理消费者和官服抓包有独立证据 | 二段跳真实实现且已有空翻实机确认。不能标为 V15 算法不一致；地形落地、动态二跳力度及网络时序是本地策略边界，用户反馈“二段高度略低”尚无受控轨迹验证 |

装备联动补证的原始 MCP 输出在
`work/exports/v15-server_ff7e039fe330/implementation-audit/items/`：
`use-equip-calls.json`、`enchant-equip-use-windows.json`、`refresh-equip-change.json`、
`refresh-equip-full-and-item-spell.json`。首份刷新反编译为 180/183 行；关键调用另以完整汇编复核。
刷新函数证明属性更新职责存在；装备属性、强化和 buff 全部内部公式仍未由此恢复。
当前装备回包也可能驱动客户端本地展示，不将“服务端未重算”扩大成“所有 UI 数字都不变”。

## 已有工作应保留

1. **当前 wire 和初始化顺序。** `ZoneSession.cs:156` 的场景完成顺序、控制标志解除、
   `Protocol/InitialStatsPackets.cs:25` 的 S8825 字段映射、`CharacterInitialProfile.cs:31` 的 HUD 默认 1
   均是当前版本适配。不能拿 V15 对象偏移或初始化消息覆盖它们。
   362/351 是观察快照，后续官服最大 HP 变化尚有装备/账号混杂；本审计不要求改成随意的 V15 初值。
2. **HP 权威值与表现分开。** `Protocol/ActorStatePackets.cs:23` 编码当前 S53742 有符号 delta，
   `ZoneSession.cs:479` 先采用已提交恢复结果，再发 HP 增量/绿字/buff。
   V15 此处属性通知发送绝对值；这是明确版本适配，应保留当前 delta 消费语义。
   药水 HP 提交能力可用于统一 HP 服务，但不能替代负伤害、目标生物状态和死亡处理。
3. **资料库及持久化边界。** `ClientSkillCatalog.cs:17` 校验当前 87 列并使用原 client ID；
   `CharacterProgressStore.cs:8` 首次创建/后续读回防止重登重置；
   `ZoneSession.cs:80` 既有操作 gate 可保留到变更提交顺序中。通用技能业务资料可以扩展接口，
   不把学习面板资料接口强行当成完整施法定义，不建立旧版并行 CSV/JSON 运行资料源。
4. **移动与跳跃的当前客户端兼容层。** `MovementPackets.cs:22` 确认源 XY，
   `JumpPackets.cs:30` / `:42` / `:58` / `:71` 的开始、602/603 动画、无伤害结果、mode4 物理回复
   由当前证据支撑。`LocalJumpState` 的单次预报、时钟/高度校验、一次空中跳和落地复位可以保留，
   更准确的冲量/地形规则作为业务策略替换。不要把跳跃方法放宽成未经映射的通用战斗编码器。

## 三项优先补齐建议

1. **先建立实体状态与普通请求入口（P0）。** 给玩家和生物共享可查的 map/instance、位置、存活、HP、
   尺寸和关系；保留现有可见性/模型代码。把当前 C59811 映射成业务请求，按已认证角色和目标 ID 查实体；
   以双手斧 51501/51502 为首批范围。移动报告先进入明确的坐标校验/状态推进规则，
   再供距离算法使用，避免只用未经约束的 source XY 声称射程已经可靠。拒绝请求使用当前失败协议。
2. **接入通用施法生命周期（P0）。** 从当前资料库映射技能类型、射程/形状、职业/武器、施法时间、
   冷却和效果引用，按 V15 的检查→创建→冷却→调度→生效阶段还原 C# 业务。
   已登记技能、技能值和实际拥有关系分别建模；物品冷却/跳跃额度不能冒充通用技能冷却。
3. **补属性合成与伤害/HP 提交（P0/P1）。** 将当前基础值、装备/强化、效果修正合成业务属性，
   装备/buff/强化变更触发重算；参考已读 V15 命中/暴击/伤害顺序、取整和 HP 判死链，
   未读 helpers 用明确的候选策略或拒绝分支。提交后映射当前结果与 HP delta，再触发死亡/仇恨。
   旧常数/上限集中记录为 V15 参考策略；已明确模块可先接入，不要求全部官服采样后才开始。

跳跃力度和真实地形落地适合随后做局部完善，不是当前战斗主链的第一阻塞项。
V15 普攻、全部形状、资源消耗、死亡奖励/掉落和完整等级成长仍有证据缺口，不在本审计中伪报为可全部移植。

## 验证边界

现有 `tests/Impact.Server.Tests/ClientSkillCatalogTests.cs:49` 验证初始登记隔离，
`CharacterProfileTests.cs` / `InitialStatsPacketTests.cs` 验证持久化与字段，
`MovementProtocolTests.cs` 验证源 XY ACK，`JumpProtocolTests.cs:124` 验证当前有界飞行策略，
`Program.cs:422` 验证 TCP 跳跃顺序。这些可以保留并作为以后新增业务验证的基础。
它们没有证明普通攻击、战斗公式或 V15 与 Impact 行为相等；本轮未重新运行这些已有测试，
只检查代码与已有研究，文档完成后单独运行 pre-commit。
