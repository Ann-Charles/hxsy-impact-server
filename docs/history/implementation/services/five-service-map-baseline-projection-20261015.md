# Game/Map 入场基线与日常增量：Map 消费及属性阶段

日期：2026-10-15。本文记录本次源码改造；总范围见 [Game/Map 基线及增量整合记录](five-service-game-map-baseline-delta-20261015.md)。未据此声明运行切换或性能验收。

后续实际部署、来源校验 / 容量公共修复、属性定向检查和百人恢复测量见[本轮集中复验](../../validation/five-service-baseline-delta-concentrated-retest-20261015.md)。下文未测描述保留源码交付阶段的边界，实际覆盖以该报告为准；真实客户端和混合战斗长测仍单列。

## 边界与公共契约

- `MapAssetProjection.CreateView/Freeze` 将输入规范为 Map 所需的角色战斗/职业/复活点投影和已装备实例，不镜像普通背包、余额、角色经验及在线 HP。永久装备、成长和被动的已资格来源仍由 Game 编译，保留来源、阶段、条件、规则、`EvaluationOrder`、`MacroKind` 与缺口诊断。
- 入场通过原固定 admission 建立该 actor incarnation 的完整投影基线，独立 `ProjectionRevision` 从 0 开始。Game 的 `AssetRevision` 只是顺序/保存水位；不以普通经验、余额或普通背包变化驱动 Map 属性重算。
- 日常 `MapCommonPrepareRequest.AssetUpdate` 携带 `MapAssetUpdate`：绑定原 operation、owner、actor，带原/新资产水位及原/新投影版本，仅替换变化的 Profile、Equipment、AttributeSources、EquipmentEvents、RegisteredSkills、事件额度 facet。业务输出帧、场景变化和地面投影另带明确值。普通更新不再携带完整 `ProposedAssets`；完整值只供 admission。
- Map 使用 `ApplyUpdate` 对真实基线核对 incarnation、归属、投影版本和单调资产水位。相同原根重放需匹配原固定更新，基线不匹配保持失败，不以收到/入队伪造安装或持久成功。
- `CharacterInitialProfile.AttributeBuildPlan` 原已标记 `JsonIgnore`，本次没有把它描述成旧协议重复发送字段。实际去除的是日常完整 Profile/Inventory/Sources/Events 传递，以及 Map `FreezeView` 的 JSON 序列化/反序列化来回；重建运行 plan 改为 typed freeze。

## 属性计算与发布

Map 不再调用完整装备强化目录重扫、生成 Game 已经生成的永久贡献。`PlayerCombatEquipmentProjection.QualifyTransferredIdentity` 核对主手实例、当前规范资料定义与组合元素身份，`ComposeQualified` 复用原公共属性工厂和最终取整，合成 Map 当下 Fury 百分比并构造主手/空手能力。原 `ClientMainWeaponStrengtheningAdapter` 同样反向复用这一公共合成与能力构造，避免另建 Map 公式。

每角色保留最多四个投影缓存条目，完整依赖包含规范 Profile、永久 plan、装备实例与显式 Fury 百分比，不以全局资产版本或不完整 Buff 版本代替。只改非破损耐久时可复用相同永久输入和活动百分比的属性结果，重新绑定真实装备实例；破损、换装、成长、被动贡献或 Fury 改变会使对应依赖失效。HP 不进入该缓存，每次从 Map 真实角色重新绑定。

Prepare 的资格计算、Finalize 的安装和 Release 的发布复用同份依赖结果。若永久输入未变化，`InstallProfile` 不再重复发布相同属性来源；有变化时仍通过原 `InstallMapAssetProfile` 合成真实运行 Buff、处理升级生命规则和更新场景缓存。运行 Buff 生命周期、HP、Fury 时钟及实时场景属性工厂继续归 Map，不能用脱离场景的缓存替换运行 Buff 快照。

缺失消费者继续保留诊断和未应用效果，不因从 Game 接收来源而视为已实现；不能抹掉未知宏后授予战斗资格。

## 无场景变化的 Game 资产完成

`MapGameLocalCompletionRequest` 引用真实冻结的 Map 原始业务来源，携带真实单 Game 参与者的 `CommonCoordinatorSnapshot` 与无投影变化的更新。公共 `Validate` 检查完整 Prepare/Commit/Applied/Finalize/Finalized/Confirmed 链，或实际唯一 Game Abort 终态；不制造 Map participant。

Map 的 `CompleteGameLocalAsync` 对原 root/source/binding/owner/actor 和固定完成体核验后，只推进资产水位、按原输入前缀发布固定业务帧、关闭原真实场景预约。Abort 只收回原预约，不应用候选状态或输出帧。NPC/非战斗资格来自该原始预约保留的事实，不在 Game 已提交后改成新的实时资格判断。接收端观察账本、保存前缀与退休归集由公共 adapter 收口，详见整合记录。

普通道具来源不再依赖 Map 镜像整个背包：Map 提供原包绑定的场景/effect cut，未开读条时 `SourceInstanceId=0` 表示 Map 不持资产身份；Game 在自己的真实 slot/instance 权威中核验，已开读条的完成仍绑定原实例。固定 Map effect cut 的 hash 不被 Game 改写。

成本与自然奖励的背包变化输出由 Game 根据真实前后库存生成固定帧；Map 不再对其装备投影假装进行普通背包差分。完成响应也不靠冗余完整资产 View 充当成功证据，而是核对原共同 proof 以及真实 Map action 已安装、已发布的状态。

## 本次验证边界与待集中测试

本模块未自行运行测试、部署、服务重启或数据库操作。必要生产编译与修改文件检查由总负责人统一执行并写入整合记录；编译通过不代表以下行为或性能已经验收。

- 入场、跨图及重入分别建立新 incarnation 基线；错 owner/actor/版本更新拒绝；同根相同更新重放不重算、不重复发结果，改体重放拒绝。
- 普通经验、金币、购买、背包和快捷栏操作走真实 Game 单参与者终态；连续操作保持角色顺序、精确扣物/加物、防重和异步保存水位。普通购买 NPC 资格从原场景事实核验，不在提交后任意拒绝。
- 换装、强化、耐久非零递减、耐久归零、升级、属性点、道路/专精/时装被动替换与移除，比较旧公共算法、Game 永久贡献和 Map 最终 Buff/Fury 合成结果；各阶段顺序、取整及未实现宏诊断保持一致。
- Fury 档位切换、Buff 叠层/过期/回收与 HP 在 Prepare/Finalize/Release 间变化，确认没有旧缓存覆盖 Map 实时状态；升级回复、复活和降最大 HP 继续使用公共生命规则。
- 普通道具、读条道具、带事件/效果的自用道具及读条中移动/受伤/复活/来源实例变化，验证 Game 真实 slot 绑定与 Map 原 effect cut 的一致性。
- 单 Game Commit/Abort、输出连接关闭、完成响应丢失、重复 closure、保存前缀修剪、满载退休、跨图与正常停服恢复；不能丢失原 Game-only 根的观察证据。
- 后续集中压测对比入场及日常消息字节、JSON 来回次数、永久属性目录重扫次数、Prepare/Finalize/Release 各阶段耗时，以及百人突发 p95 和不同角色公平性。本次未给出新 p95 或性能达标结论。

## 混合协议预检发现的装备事件身份修复

2026-10-15 的两角色 v5 原生混合预检，在实际 Map 实例 `56629410-a094-4f61-8d7e-e351f0c3355b` 的 `stdout.log:436`，19:10:09.7988521+08:00 记录角色 1987 的 `equipment-event/40318: effect-event-program-identity-unqualified`。该轮预检最终因药剂观察超时失败；原错误证据保留在 `work/tmp/five-service-mixed-combat-20261015/fixed-probe-v5/`，不能计为混合测试通过。

规范资料链为 `C_EquipSet` 套装 1 的装备 10067/10068/10069 → 奖励物品 37001 → 效果 40318，当前事件头为攻击时 5% 概率、持续 150 个十分之一秒，事件宏 2081 提供防御 +6。公共事件编译器已完整编译此类事件，实际缺陷发生在跨进程：`CurrentCombatEffectDefinition.RuntimeProgram/IsEventProjection` 是进程内属性，公共 JSON 不传递；原 Map typed freeze 仅重建属性 plan，导致事件首次触发时缺少规范编译器固定的运行程序身份，公共 Runtime 正确拒绝了该 override。

源码增加 `MapGameplayCatalogs.FreezeTransferredAssetView`，入场基线、最终入场结果及共同操作 typed replacement 通过同一 `FreezeView` 消费。每个事件按 `SourceEffectId ?? EffectId` 从当前 `ClientEquipmentEventCatalog` 取完整规范能力，对收到的整个公开事件值作规范 JSON 哈希比对，覆盖事件头、源 SHA、资源索引、原始行及编译程序；全部一致后才替换为本进程规范缓存中的能力。运行 Runtime 的原身份 guard 保留，归属、共同根、投影版本、提交与防重协议继续沿用原入口。

新增独立 `MapRuntimeProductionRetirementTests.EquipmentEvents.cs`，接入现有属性投影组：真实套装事件通过 `ArchiveJson` 往返、未重绑程序被原 guard 拒绝、重绑后的真实执行与属性保留/到期回收、typed 事件 facet 替换复用规范身份，以及事件头、源哈希和原始行变更的拒绝。模块作者仅完成源码与修改文件检查，未运行构建、测试、部署或数据库操作；统一编译、定向验证及后续百人混合测试结果由主整合记录补充。
