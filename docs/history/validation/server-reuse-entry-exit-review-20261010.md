# 服务端公共入口、出口与硬编码审查

本页保留2026-10-10静态审查现场；后续实现现状见[首次整合](../implementation/tools/server-reuse-integration-20261010.md)与[2026-10-11整合续批](../implementation/tools/server-reuse-followup-20261011.md)，不将本页旧源码描述继续当作当前缺口。

2026-10-10 16:25 实施更新：本审查的授权整合已落实公共事务、实例工厂、状态出口、快捷栏及15个资源字段改名，
见[实施记录](../implementation/tools/server-reuse-integration-20261010.md)和[强制约束](../snapshots/20261016/project/server-reuse-contract.md)。
下文保留审查时点事实；货币 JSON 保存问题已被现有独立账本取代，不再作为当前未修复项。

日期：2026-10-10。范围：当前工作目录的 C# 服务端（包含未提交修改），重点检查物品、货币、任务/掉落成长、Buff 与角色初始化调用链。仅静态审查，没有修改业务代码、访问业务数据库、执行 IDA、部署或运行全量检查；不是全服务端正确性验收。

## 结论与边界

已确认：已有公共底座，但部分业务仍分别负责实例创建、扣除、状态写入和通知编排。优先统一事务内操作与提交结果，再统一相同状态的通知出口；不同业务的资格校验、事务范围和原生 ACK 必须保留。

本次证据是源码路径与调用关系，不产生新的客户端/旧端逆向结论。源码中的当前版本证据与 V15 候选注释只用于说明实现边界，未重新核验二进制。以下“风险”是维护和扩展风险，不等同于已复现故障。

## 1. 金币增减及保存策略分散（优先）

- `Persistence/NpcShopPurchaseStore.cs:51` 读取 coin1，随后自行检查余额、修改 JSON 键 `"1"`。
- `Persistence/QuestTransactionalEffects.cs:95` 的 `GrantGold` 另写读取、上限、增量与 JSON 保存。
- `Persistence/StrengtheningStore.cs:86` 另算金币，`:177` 起通过 `WithGold/SaveProfile` 整体序列化保存 Profile；初始化赠金也有独立逻辑。
- `Persistence/ItemUseStore.cs:89` 起有另一套按奖励定义上限合并货币的循环。
- `Domain/CurrentCurrencies.cs` 已集中当前货币身份，但尚不是通用货币事务入口。

风险：上限、保留未知 Profile 字段的策略和错误处理分别演进。强化整体序列化与其他路径的局部修改不一致；当前任务字段已经在 Profile 声明，不能据此断言它们现在会丢失。

建议：增加可接收调用者 connection/transaction 的货币变更原语，统一身份、余额检查和局部写回，返回余额回执。具体额度策略按币种与业务显式传入；不要把商城账号余额、公会余额和角色 coin1 合并为同一存储。

## 2. 入包已复用，物品创建尚未统一（优先）

- `Persistence/InventoryStore.cs:259` 的 `AddMallDelivery` 自行创建基础实例。
- `Persistence/NpcShopPurchaseStore.cs:57` 起创建基础实例，再按商品策略设置随机/固定品质。
- `Persistence/QuestStarterEffects.cs:29` 起独立资格解析与实例创建，复用部分 `CandidateNpcEquipmentCreation`。
- `Persistence/ClientData/ClientMonsterRewardCatalog.cs:49` 起独立创建掉落原型，属性品质使用明确的本地中性值 `100`，没有复用商店随机品质。
- 上述分支最终通过 `AddMallDelivery/AddNpcShopDelivery` 汇入同一个私有 `AddDelivery`；堆叠、寻找空槽并没有四份实现。

建议：统一基础实例工厂，由商城、商店、任务、掉落传入各自已确认的创建策略；复用耐久、默认字段、资料来源优先级和实例校验。不能直接令掉落采用商店随机算法。将 `AddNpcShopDelivery`、`ReadMallSnapshot` 改为业务中立命名属于次级整理，不是重新实现入包。

## 3. 扣物缺少对称的公共事务入口（优先）

- `Persistence/QuestTransactionalEffects.cs:116` 的 `Consume` 自行遍历背包、分摊数量、删除/更新库存。
- `Persistence/StrengtheningStore.cs:115` 起自行扣除强化材料。
- `Persistence/ItemUseStore.cs:105` 和 `:178` 起分别处理批量/单次消耗。

风险：数量前置检查、预期数量条件和删除空堆的行为分散。任务按模板跨堆扣除，物品使用/强化按指定实例扣除，是应保留的选择差异。

建议：统一 `ConsumeInstance` 和 `ConsumeByTemplate` 两个事务内操作，输出消耗回执；业务层仍决定可选容器、材料资格与扣除顺序。不得通过调用另一个自行开启事务的 Store 破坏奖励/强化的原子性。

## 4. 公共编码器已有，提交后通知编排仍重复

- `Hosting/ZoneSession.Quests.cs:61` 起和 `Hosting/ZoneSession.MonsterRewards.cs:39` 起分别发送背包、升级、派生属性、HP、经验通知。
- 商店、强化、物品使用也在 `Hosting/ZoneSession.cs` 各自遍历 `InventoryPackets.Updates`。
- `Protocol/StrengtheningPackets.cs:55` 的 Gold 和 `Protocol/ItemUsePackets.cs:25` 的 Currency 重复编码相同的货币键与 uint64 余额结构，通用状态协议仍挂在具体业务名称下。
- `Hosting/PlayerDerivedStatsPublisher.cs`、`CommitPlayerProgressCoreAsync`、`InventoryPackets.Updates` 已经是可复用出口/入口的一部分。

建议：先抽出成长回执发布器及通用货币编码器，按提交前后状态生成升级/HP/经验/余额通知，逐步收敛背包状态发布。任务窗口、商店完成、强化结果保留各自协议和顺序。所有状态更新通知在持久化成功后发送，发送失败不能重新执行业务事务。

排除的误报：掉落升级通知写 `U32(1)`、任务写等级差，表面不一致；当前 `CharacterExperiencePolicy.Advance` 明确每笔奖励最多升一级，因此没有证据证明掉落目前漏报多级。仍适合统一为读取实际回执。

## 5. 任务快捷栏绕过 HotbarStore

- `Persistence/HotbarStore.cs:20` / `:48` 已有读取、槽位验证、二进制序列化与 upsert。
- `Persistence/QuestStarterEffects.cs:87` 起再次写 upsert，`:135` 起再次读取并解码；任务版本返回填满空槽的数组，普通 Get 在没有行时返回空列表。

建议：给 HotbarStore 增加事务内读取/保存方法。空表返回语义必须显式保留或通过选项区分；任务“只填空位”的业务留在任务层。不可直接调用当前公开 Save，因为它会开启另一笔事务。

## 6. 物品恢复 Buff 与战斗 Buff 仍有两套生命周期/显示状态

- `Persistence/ItemUseStore.cs:228` 起独立推进持久化恢复 tick、到期与 HP 写回。
- `Hosting/ZoneSession.cs:1324` 起维护物品 Buff 的显示到期、revision 和移除后刷新。
- `Domain/SharedSceneCombatBuffs.cs` 与 `Hosting/ZoneSceneRuntime.cs:462` 起维护战斗效果实例及显示同步。

建议：先统一通知描述、来源身份与显示出口，再评估把物品恢复接为通用效果来源。不能直接删掉物品持久化调度；离线/重入、来源键、叠加、到期和死亡语义需要定向验证。

已确认已有复用：物品恢复通过场景健康提交桥接，`AdvanceRecoveryAsync` 明确由场景发送最终 HP 差值，S219 只负责治疗表现。不能把本项描述为“物品完全绕过场景 HP 权威”。

## 7. 运行链上仍有样本硬编码和分散策略

- `Domain/StarterInventory.cs:8` 固定 classMask=4 的 `10067/10068/10069` 和槽位，其余职业返回空；`Program.cs:111` 仍将它接入 LocalServer。这是运行来源，不只是测试夹具。
- `Domain/CharacterInitialProfile.cs:38`、`:62`、`:73`、`:94` 等保留职业4样本字段、默认双攻击190及初始HP362/351。后续装备/成长重建可能覆盖部分值，不能直接当作最终战斗属性。
- `ClientCandidateEquipmentBaselineCatalog` 已使用当前 C_Level，并明确职业4为样本锚点加成长差值；多个属性/武器消费者仍有样本资格分支。
- `MonsterRewardStore.cs:78` 的掉落寿命120秒、`ZoneSession.MonsterRewards.cs:79` 附近的可见范围80，以及多个消费者的等级上限100，是可集中管理的本地策略。

建议：样本值隔离到显式的样本 Profile/初始装备 provider，业务消费统一接口；完成当前资料映射再替换，禁止拿旧版数据填补。等级与运营限制集中成已有策略常量/配置。协议编号、资源字段序号、当前货币映射、已确认职业能力限制不应因“出现数字”而一律改成配置。

## 建议实施顺序与验证边界

1. 货币变更、物品工厂、扣物事务原语：验证余额不足、满包、部分堆叠、扣除失败回滚及未知 JSON 字段保留。
2. 成长/余额/库存通知出口与快捷栏事务接口：验证奖励、升级、重入、发送失败不重奖、任务保留自定义快捷栏。
3. Buff 公共显示出口：验证相同 effect 不同来源、到期、重入和死亡；再处理生命周期共用。
4. 样本 provider 和策略集中：按职业初始化及直接受影响成长/装备链验证；资料不足保持明确候选边界。

本次仅交付审查，不自动发起上述重构，也未运行编译或测试。工作区已有大量在途修改，结论针对本次读取状态，不代表其他模块验收。
