# 镰刀专精混合授予与1823来源清理（2026-10-17）

## 故障与当前资料

正常选择镰刀任一分支时，`ClientWeaponExpertEffectCatalog.Project`将1823送入纯属性工厂，出现`weapon-expert-effect-unqualified/23/50894/slot2:macro1823:attribute-macro-consumer-unmapped`。此前原失败保留在`work/tmp/axe-scythe-scene-repro-failed-scythe-expert1823.log`。

本轮只查当前规范库`impact_client_18_0_1_58_idx_f6ca849d0efe.db`，不新增V15研究。game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_WeaponExpert SHA `9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3`，C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。

| 原始来源 | 当前原值/说明 | 归属 |
| --- | --- | --- |
| C_WeaponExpert行23，class2048、branch0 | 首道`50894$99`；第二道50895/50896/50897对应上界29/59/89 | 当前专精来源与档位 |
| C_WeaponExpert行24，branch1 | 首道`50901$99`；第二道50902/50903/50904对应上界29/59/89 | 另一分支来源 |
| C_Enchant50894「怨魂侵襲」 | kind1、flags2101344、period0；2301(52510)与1823(52503,52512,51336) | 资产owner授予技能；场景owner清除效果 |
| C_Enchant50901「嗜血咒法」 | 同形，2301(52511)与相同1823向量 | 同一公共能力 |
| C_Enchant52503/52512/51336 | 均含三条2077召唤、conflict12503；51336另有2087 | 实际召唤来源，不是要撤销的技能注册号 |

当前说明确认50894/50901分别授予新技能，1823原值明确引用三个旧召唤效果。选择专精时清理这些旧效果采用现有1823效果移除语义；何时执行按本地公共永久来源准入生命周期解释，不据原C位号宣称官方生命周期已确认。

## 公共实现

`ClientEffectCommandFactory`对无周期/事件、kind1、只含2301/2304授予与1823移除的整类混合来源，生成显式`PassiveSourceLifecycle`。投影保留同一effect ID、原RawFields/SHA及原1823向量，pin为只含真实移除命令的RuntimeProgram。额外能力、无资料移除引用、未完整编译的移除保留缺口，不默认丢弃。普通整效的2301未映射诊断保留，不能据来源投影直接把普通施法判为支持。

专精Catalog继续由原`ClientPassiveSkillGrants.Accumulate`完整资格化授予/替换，并输出既有`passive.root-effect`来源标记。`CandidateCombatEffectRuntime.PreparePassiveRoots`仅在真实来源安装时选择上述投影，复用既有detached proposal、1823 `RemoveIds`、来源实例、Buff/属性提交和召唤依赖退休。相同已安装来源不重放Once；撤销来源只移除该来源标记，不重放准入清理；重新选择才再次执行。没有按50894/50901或三个召唤ID写生产例外。

1823仍须实际执行。与同期Passive属性资格修复的边界为：`effectId + SourceSlot + MacroKind`实际属性贡献只能证明相应已消费属性宏；本次生命周期marker无MacroKind，不能据此吞掉1823或2301。实际清理投影经既有KnownState的pinned程序通道参与后续技能资格。资产技能授予继续归其owner，运行投影不包含2301，不自行重复授予。

## 定向离线结果

`ScytheExpertSourceRemovalTests`使用真实Catalog、85级镰刀15382完整属性构建、公共Map内存profile提交和有实际怪物资料的SharedScene。逐一挂52503/52512/51336（同冲突组不伪造同时共存）到两个独立owner，每个owner均生成三只真实召唤，然后安装/重复/撤销/重入两个专精：

- 六组均清除本人旧根并退休本人三宠，另一owner的同ID旧根及三宠全保留。
- 同一专精profile再次提交，来源实例不换，后续新召唤仍存活；撤销专精不重放清理；重新选择才清除本人的后续召唤。
- 来源在既有帧顺序中的被动阶段安装，下一场景帧按准确source instance退休召唤；测试推进两个100ms帧等待此公共边界，没有手动杀宠或直接清表。
- 当前52510经合法专精投影、实际武器/时序/公共适配和47941目标，产生本技能正伤害与真实HP cut。52511走公共辅助适配，产生准确自身根Buff与cut。全场景无effect/skill fault。
- 八个专精授予集（两分支×1/30/60/89）均完整投影；同期斧镰负责人另有24组合（class4/2048×branch0/1×1/29/30/59/60/89）精准grants/swaps通过记录，未在本专项重复运行该矩阵。

最终结果`work/logs/20261017/scythe-expert-source-repro.log`全部通过，增量独立构建`scythe-expert-source-build.log`为0警告0错误。五个生产文件的`server:reuse:check`通过。过程夹具修正包括：按已有world/pasive顺序等待下一帧退休、辅助技选择正确TryAttachSelf、注册实际Map同类移动速度基线；它们不是额外生产成功例外。

独立工程仅放`work/tmp/scythe-expert-source-repro/`，输出隔离在`work/build/scythe-expert-source-repro/`。重复运行命令为：

```powershell
dotnet build work/tmp/scythe-expert-source-repro/ScytheExpertRepro.csproj -p:HxsyBuildRoot=F:/AI/hxsy/work/build/scythe-expert-source-repro/ --nologo -v:q
dotnet work/build/scythe-expert-source-repro/ScytheExpertRepro/bin/Debug/net8.0/Impact.Server.Tests.dll
```

## 可复用授予集与边界

| 分支/专精等级 | 新授予 | 替换 |
| --- | --- | --- |
| 左1–29 | 52510、52845 | 52507→52845 |
| 左30–59 | 52510、52846 | 52507→52846 |
| 左60–89 | 52510、52847 | 52507→52847 |
| 右1–59 | 52511 | 无 |
| 右60–89 | 52511、52513 | 52505→52513 |

未新增服务协议、PG结构或部署。源码本轮冻结后由根负责人统一构建/更新；原生专精请求、native注册向量、完整分支技能、同队成员/宠物真实受益和客户端表现仍分别由协议矩阵/实机证据验收。本专项的52510/52511结果限当前离线公共链，不冒充native技能授予或客户端动画验收。
