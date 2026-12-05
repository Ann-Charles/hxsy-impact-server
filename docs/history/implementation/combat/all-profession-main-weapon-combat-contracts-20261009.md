# 全职业主武器共用战斗契约

日期：2026-10-09。状态：21种当前武器定义、动作映射、技能主手选择和属性基线保存的定向验证通过；各职业正式基线、效果消费、模型时序及运行集成由相应负责人收口，不能据此宣称全职业实机战斗已通过。

穿戴拒绝的日志、修正及当时运行更新见[全职业主武器穿戴修正](../items/all-profession-main-weapon-equipment-20261009.md)。本页记录后续武器模块共用契约，不涉及其他日志错误。

## 当前 Impact 证据

- 模块：`game.bin` 18.0.1.58，image base `0x140000000`。
- 完整 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 资料来源：`work/runtime/sqlite/impact_client_18_0_1_58.db` 的 `C_Item` / `C_ItemMall`、`C_Enchant`、`C_StrengthEnchant`、`C_Parameter`，按原始 `client_id` 查询。Catalog 校验客户端和索引哈希，并核对来源列数、唯一行和来源哈希登记。
- 本轮 MCP 检查：`work/logs/20261009/all-weapon-combat-ida-impact-check.log`；端点 `http://127.0.0.1:13336/mcp`，实际模块及输入哈希一致。
- 本轮只读任务及结果：`work/exports/18.0.1.58_21b311448cd9/all-weapon-combat-20261009/current-21-families-job.json`、`current-21-families.json`。核对 `isError=false`、完整输出及无截断标记。

已确认当前函数和数据：

| VA | RVA | 当前用途 |
| --- | --- | --- |
| `0x140356D40` | `0x00356D40` | 普通武器 type7..27 映射 family1..21 |
| `0x1403558D0` | `0x003558D0` | 装备模型绑定读取definition类型，末尾调用family写入；并非完整普攻动作选择函数 |
| `0x1404B64E0` | `0x004B64E0` | type7..27 转换为 `1 << (type - 7)` |
| `0x1414CBCE0` | `0x014CBCE0` | family0..21 首个普攻动作表；family0 为1020 |
| `0x1404822C0` | `0x004822C0` | 武器原38/39/40字段进入波动、范围及攻击时钟 |
| `0x1404F95C0` | `0x004F95C0` | 原41..46六轴基础属性映射 |

上述动作查询本轮重新通过 MCP 验证；clone 字段复用已有当前版本资料证据。`CurrentMainWeaponActions`集中保存这张当前客户端动作表，后续类型不能套用旧职业的线性规则：

```text
type7..27 → family1..21
classMask = 1u << (type - 7)
actionIds = [1120,1220,1320,1420,1520,1620,1720,1820,1920,
             7002,7102,7202,7302,7402,7502,7602,7702,7802,
             7902,4701,8301]
```

类型范围外返回0，不赋予默认职业位或武器动作。源核炮110196为type27、family21、mask1048576、action8301；从表读取的范围25、攻击136独立于斧类。

### 2026-10-10 动作接口复核：正常family候选与执行选择分开

用户向技能模块反馈普攻画面动作不符，技能负责人发起接口复核。本模块重新读取既有当前MCP原件，未进行新的IDA查询、改动运行或用V15动作ID替换当前表。`CurrentMainWeaponActions.OrdinaryActionId`目前只交付正常family表的一项候选，既不包含连击序号，也不包含所有角色状态和资源回退条件；不能由已有8301测试通过推导最终画面动作正确。

当前完整getter原件在 `work/exports/18.0.1.58_21b311448cd9/player-melee-chain-20261009/current-player-model-bodytype-and-default-action.json`，`0x1404E6230`（RVA `0x004E6230`，虚表+184）共30行：

- manager+120状态位 `0x200` 时从 `0x1414CBCD8` 的两项随机选择；原交付21项表不包含这两项及该位语义。
- 状态位 `0x20000`未设置、manager+440的family有效时取 `0x1414CBCE0[family]`，并调用 `0x1404574F0`核对实际模型动作存在性；不存在返回1020。
- 其他路径随机选择1020或1120，1120也须通过模型存在性检查。这些位不能未经当前写入链证据命名为变身、双武或某个具体职业姿态。

`0x1403558D0`完整装备绑定原件还包含type31的原参数/actor+1634等类型替代分支，以及不同type的模型绑定差异；`0x140356D40`只把最终类型写入manager+440/+444。普通type7..27定义合同不包含type31替代来源。`current-21-families.json`读取的是从表地址起的110个DWORD原始窗口，只有已确认family0..21的22项作为本合同动作表；后续窗口含其他表和字符串数据，不能把其余值当作该family的后续连击动作。

已有V15参考另见[玩家空命中切片回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)：`CCharKfm.GetAttackIDCut@0x56A2D0`读取已集成family vector第一项，空切片转默认vector并改显示动作；`GetAttackID@0x5675E0`是另一条随机入口。该控制流程可作候选，当前ID和状态字段仍由Impact证据映射。

接口交接边界：装备模块继续提供正常类型的family/mask及当前基础动作候选；技能模块核对当前状态位、实际getter/切片入口、模型存在性与回退、连击状态及最终展示调度。当前尚无证据支持为所有family简单补 `baseAction+1/+2`或按V15表覆盖；若新的当前装备类型/状态字段确实需要扩充定义接口，再按已闭合语义接入。本轮只修正文档中的函数职责描述，未改变API或宣称动作问题已修复。

## 定义读取与强化节点

`ClientMainWeaponCatalog`统一读取全部type7..27/part9。`TryGetDefinition`保留拒绝原因；定义同时保留模板职业掩码、原六轴属性、基础效果全部原始宏、效果生命周期标志及通用参数。定义存在不代表该角色或效果已经获得战斗资格。

通用参数原34..37不能统一解释成强化效果ID。例如110196原35为1，这并不表示需要查找 `C_Enchant/1`。强化节点统一从当前 `C_StrengthEnchant/<原itemId>`及参数阈值读取：

- 当前 `0x1404BEF76`（RVA `0x004BEF76`）查询原itemId的强化资料。
- `0x1404BEFC4` 至 `0x1404BF037`（RVA `0x004BEFC4` 至 `0x004BF037`）选择阈值、比较实例强化值并插入效果。
- 阈值参数顺序为331..334、828..831、827；节点数量来自832，当前数量6。
- 已有当前 MCP 原件：`work/exports/strengthening-attributes-20261009/item-tooltip-attribute-tail.json`、`strength-enchant-definition.json`。

模板10002当前有6个节点，前4个效果为40031..40034。缺少该模板强化行时保留基本定义，并明确 `HasStrengtheningDefinition=false`；不能因此生成强化效果，也不能替完整属性适配器放行。定向样本type24/22063即包含这种缺口。

读取原始宏时不把未实现宏改成0或丢弃。Convenience百分比只聚合已映射的2085六轴率和2091命中率，其他宏及生命周期要求继续传给完整属性适配器。110196的76934/2043、部分职业的2051、2121均保留；具体消费由属性负责人处理。76934/2043的含义已由技能负责人依据当前资源文案及V15宏解码复核为爆击伤害提高5%，不能当作2085攻击率或一般伤害率。

### 2026-10-10 属性消费者交接

属性负责人已完成完整 `IPlayerEquipmentContributionAdapter` 的2043消费者：当前76934的5按百分比点加到捕获核心的暴击伤害，写入 `DerivedField48` 并同步攻防缓存及主武Attacker；损坏武器移除该贡献。限制其余参数为0，不放宽其他模式或2051/2121等宏。

该负责人私有r5定向验证：110196在其候选核心下攻击194、暴击伤害105、动作8301、距离25；外部攻击率8%后攻击210且暴伤仍105，重复重建不累计，损坏后恢复核心暴伤100和攻击58。纯候选消费者强制暴击输出204，对照核心暴伤100输出194。直接Catalog返回的能力已复制装备贡献及未消费效果，10004/2051仍拒绝双向战斗资格。证据及基线来源限制见[装备基线与强化属性消费](../items/equipment-baseline-strengthening-consumption-20261010.md)，日志 `work/logs/20261009/equipment-baseline-build-r5.log`、`equipment-baseline-short-r5.log`。此为对应模块定向交接，未另行重复该组检查或取得实机验收。

无玩家核心的旧 `TryCreateContribution` 合同不能输出暴击伤害，仍保留2043 pending；本模块r7校验继续拒绝该不完整贡献。不能据完整适配器已消费2043推导旧接口、其他效果或全职业真实战斗均已闭合。

### 2026-10-10 运行前置拒绝复核：旧构建未包含消费者

技能模块协作请求指出 `work/logs/20261010/local-server-001227-267.out.log` 491/505附近角色2的普攻及52333技能仍被装备效果前置资格拦住。普攻明确为 `instance14/effect76934/macro2043`，技能为 `source-equipment-effects-not-qualified`。本模块核对运行状态：PID41952，实际DLL `work/runtime/server/e66d4423cd184544b19dca57fdf1b6d6/Impact.Server.dll`，SHA-256 `9e773ca3e09c5df5bce08f85e5d837bda2a0d719202d54ff032236a50cc8bd52`。

已确认该运行DLL尚未包含2043完整消费者。新增临时只读诊断 `work/tmp/equipment-effect-runtime-probe/EquipmentEffect.Probe.csproj`，从规范库读取110196，以合成实例14、主手slot5、耐久100及默认候选核心分别运行当前私有构建和运行DLL的独立复制品。只读规范库，不打开或写入真实业务库，也不修改正在运行的副本：

| 同一输入 | 旧运行DLL | 当前私有构建 |
| --- | --- | --- |
| 完整投影暴伤 | 100 | 105 |
| 攻击 | 194 | 194 |
| 未处理效果 | 76934/2043 | 空 |
| 主武能力创建 | 拒绝，同实机日志原因 | 通过 |
| 双向战斗能力/技能主手选择 | 不授予 | 通过 |
| 动作/距离 | 因资格失败无能力输出 | 8301 / 25 |

当前诊断构建DLL SHA-256 `851366519a95582e900cb528acbc14ed64f00f17c415f94378cfe5af998a2d6f`，必要编译0警告0错误，私有输出 `work/build/equipment-effect-probe/`。日志 `work/logs/20261010/equipment-effect-probe-build.log`、`equipment-effect-probe-current.log`、`equipment-effect-probe-runtime.log`；旧复制品诊断退出2为预期复现，当前构建退出0。

当前生产接线 `Program.cs` 使用完整 `ClientMainWeaponStrengtheningAdapter`。技能模块的 `RememberCombatEquipment` 根据重算回执 `EquipmentProjection.UnappliedEffects` 设置资格；`CombatEquipmentIsCurrent`还要求装备实例快照一致。统一更新包含消费者的构建并在会话重新计算装备投影后，2043不再导致该前置拒绝；其他未知宏、陈旧装备快照或技能自身条件仍独立判断。这是模块接口与旧构建差异的定向结论，不是运行更新或用户角色攻击成功证据。无需删除效果、放宽guard或为110196增加专用算法。

## V15 候选逻辑与边界

V15 样本仅提供算法参考，不能充当当前 Impact 字段或动作证据：

- 模块 `ZoneServer`，base `0x400000`；完整 SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 端点 `http://127.0.0.1:13338/mcp`；检查记录 `work/logs/20261009/all-weapon-combat-ida-v15-check.log`。
- 只读任务/原件 `work/exports/v15-server_ff7e039fe330/all-weapon-combat-20261009/v15-selected-weapon-damage-job.json`、`v15-selected-weapon-damage.json`，任务断言实际模块及输入哈希。
- `0x9822B0`（RVA `0x5822B0`）MeleeDamage：主手slot5贡献、EQAttack，再经GetAttack得到最终攻击。
- `0x982360`（RVA `0x582360`）MagicDamge：技能武器掩码选择符合要求的主/副武器，再组合EQAttack及转换输入。
- `0xA99730`（RVA `0x699730`）CheckWeapon：mask0立即通过；非0检查类型位、signed耐久及等级范围；部分技能种类另有多武器条件。

本模块采用的单主手选择伪代码：

```text
TryComposeSkillAttacker(capability, skillMask, actualLevel, extraAttackRate):
    要求actualLevel与捕获profile一致
    skillMask != 0时要求主手family匹配、signed耐久>0及模板等级上下限
    要求所有影响战斗的装备效果已被消费者接收
    要求已捕获百分比前的攻击组合；拒绝NaN及超出映射范围的率
    在百分比前的组合上一次性合并基础率、活动率及技能率并舍入
```

mask0允许耐久为0的主手以核心/空手贡献施放无武器条件技能；非0拒绝。方法只覆盖当前持久化的一个主手，不能替代副手、种类3多武器、转攻击/转魔伤算法或完整技能条件。单主手且无转换输入时Melee/Magic基础值可相同，不泛化为全部职业的物理/魔法算法。

## 属性基线与资源事务

完整属性适配器通过显式 `PlayerEquipmentAttributeBaseline`提供核心值与来源，捕获到 `CharacterInitialProfile.EquipmentAttributeBaseline`，并纳入攻击/防御缓存资格。该核心由属性负责人管理；本模块不把非斧职业 `Create()` 的HP1等占位值认定为真实基础。

`PlayerWeaponResourceStore`将基线与最终缓存一起通过SQLite事务保存。`json_set(...,'$.EquipmentAttributeBaseline',json($baseline))`只更新相关路径，保留货币及未来未知字段。属性变化比较与提交前旧回执校验同时比较基线，即使最终数值恰好相同，来源变化也会拒绝过期回执。

共用流程为：装备快照→完整属性重建→捕获核心与百分比前组合→保存缓存和metadata→技能条件选择→资源验证→普攻/技能首命中磨损→重新投影。耐久归零恢复1020空手动作和核心攻击贡献，不继续使用原武器的范围、攻击或非0武器资格。

仅旧starter适配器时仍保留原class4/level1资格边界，明确拒绝额外六轴值、未消费宏及无法表示的实例贡献。不能通过删除旧guard掩盖缺失的完整属性核心。

## 定向验证与交接

私有runner：`work/tmp/all-weapon-combat-check/WeaponCombat.Check.csproj`。构建输出限定在 `work/build/all-weapon-combat-private/`，使用隔离业务数据库，不改实际账号或运行服务。定向组：

- `AllProfessionMainWeaponCombatTests`：从当前规范库挑选21种真实原ID；核对family/mask/action、全部六轴、范围/时钟/耐久、源核炮macro保留、强化节点正确来源及未知类型拒绝。
- `MainWeaponResourceTests`：原斧类组合、实际KFM/Motion、活动率一次舍入、技能主手mask0/非0选择、失效等级/NaN/未消费效果拒绝、耐久归零和过期回执回滚。
- `WeaponBaselinePersistenceTests`：显式合成class8核心的保存、重开、缓存资格、普攻磨损和技能首命中断武器、未知JSON/货币保留、仅基线来源变化拒绝旧回执。合成核心只用于隔离契约测试，不是正式全职业provider或实机证据。

三组检查通过记录为 `work/logs/20261009/all-weapon-combat-build-r5.log`、`all-weapon-combat-targeted-r5.log`。之后补充旧starter适配器不得丢弃未消费效果及额外轴的校验，仅重跑受影响的 `MainWeaponResourceTests`；必要编译及该组结果见 `all-weapon-combat-build-r7.log`、`all-weapon-combat-targeted-r7.log`。中间r6构建遇技能模块并发新增代码CS0675，由对应负责人修复，本模块未修改该文件。指定文件格式整理通过 `all-weapon-combat-format-r1.log` / `r2.log`。全量检查、统一运行更新及实机验收由总负责人安排。

交叉依赖：角色基础核心负责人负责正式核心provider和cache资格；属性负责人负责完整属性组合及宏消费者；技能/战斗负责人负责所有当前武器动作的模型时序、技能条件和ZoneRuntime接入。上述21种定义通过不能替代这些依赖的验证。副手持久化、未消费效果、真实角色重登录后的穿戴/攻击仍须分别记录验收结果。

2026-10-10源核炮空手/竖琴特效、斧类挥拳反馈仍未确认根因。本模块只读核对真实槽5、
运行版S4480编码及当前初始化/穿脱绑定链，未发现可证明的接口缺口，也未交付外观修复；
具体证据和实机判别点见[主武器外观绑定取证](../items/weapon-visual-binding-20261010.md)。

## 2026-10-10完整六轴比例快照保存

成长模块新增nullable `CharacterInitialProfile.DerivedAttributePercentages`，
用于已映射面板消费者的完整装备+活动效果六轴率；旧JSON缺字段仍为null，
不能把null直接解释为已经资格化的零比例。强化Catalog负责永久2085合计，
完整Adapter负责同一次重建的combined合计，不按职业或武器重写比例来源。

本模块在 `PlayerWeaponResourceStore` 补齐该既有字段的三处消费：
`AttributesDiffer`比较比例快照、`RequireExpectedProfile`拒绝比例变化后的旧回执、
`SaveAttributes`通过原SQLite事务中的`json_set(...,json($percentages))`保存完整JSON对象或null。
保留未知JSON和货币字段；不另建表、schema迁移或活动率平行副本。
当前HP仍按既有规则读新值，不要求HP与旧回执相等。

必要编译0警告0错误，定向仅运行 `WeaponBaselinePersistenceTests` 和直接受影响的
`MainWeaponResourceTests`，两组通过。新增真实规范物品+隔离合成核心回归覆盖：

- 完整永久六轴率写库，加入每轴0.001%的活动率后重开仍保留，不重复累加。
- 这次率变化未改变最终整数攻防缓存，仍必须触发保存。
- 相同最终数值、不同率的旧普攻回执拒绝；耐久提交在调用RNG之前拒绝，不改变实例或已存比例。
- 旧JSON缺字段读为null；资格化重建即使最终数值不变也会补入明确永久率，去除上次活动率；
  再次重建不重复保存。
- 原有基线/未知JSON/货币保留、磨损、首命中断武器和旧基线来源拒绝继续通过。

该测试夹具改为复用 `SqliteTestDirectory("weapon-baseline")`，
运行SQLite位于 `work/runtime/sqlite/` 的独立目录，成功后清理；
未打开真实业务库。公共测试入口原已登记该组，未新增或重跑全量入口。
临时runner `work/tmp/weapon-rate-persistence-check/WeaponRate.Check.csproj`，
私有输出 `work/build/weapon-rate-persistence-private/`；
日志 `work/logs/20261010/weapon-rate-persistence-build-r2.log`、
`weapon-rate-persistence-targeted-r2.log`。指定Store/测试文件格式验证通过
`weapon-rate-persistence-format-r1.log`。

本项是属性快照持久化与资源资格合同，不表示Fury面板通知、各职业实际公式、
武器外观问题或客户端实机已验收；尚未更新运行版，也未请求或执行服务重启。
