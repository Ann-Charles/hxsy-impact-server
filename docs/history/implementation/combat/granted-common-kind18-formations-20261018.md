# 合法授予的通用 Kind18 技能与阵法（C9）

日期：2026-10-18。范围：合法授予后 mask0、Kind18 技能的按需定义、公共学习/公式/施放/消耗入口和阵法来源互斥。本文仅记录源码与当前资料审计；未部署、未操作账号、未运行真实战斗，不计职业玩法验收。C8 的可见性七文件与既有失败原件保持不变。

## 当前资料与原值

规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；Game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引 SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本次沿只读 `ClientResourceCatalog` 获取定义、翻译和来源，同时读取库内字段字典；不读取 IDA、不引入 V15 对照或服务端静态表假设。

当前 C_Spell SHA-256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`，87 列。当前 `Kind18 && weapon_mask0` 共四条，三阵法之外还有 61987「戰神守護_測試用」。只补类别定义并不授予第四条，真实捕获中该条无注册，公共 `AssessLearning/GetRegistered` 仍返回 NotRegistered。

| 技能 | 当前名称 | 完整根 | 共同原值 | 当前说明所列业务 |
| --- | --- | --- | --- | --- |
| 52357 | 锋矢阵 | 120864 | Kind18、mask0、selector0、flags0x10020、target3、shape0、范围10、action2024、CD400t、根100%/18000t、消耗11110 | 对头目伤害+5%，属性技能伤害+10%，日/月/星技能伤害+5% |
| 52358 | 重门阵 | 120865 | 同上，独立 group52358 | 最大HP+15%，暴伤上限+10%；被攻击使攻击者承伤+10%/100t |
| 52359 | 疾蛇阵 | 120866 | 同上，独立 group52359 | 移速+20%，主武器伤害+5%，穿透5000 |

三根 `C_Enchant` 的 flags 均为 `0x800040`，ConflictGroup 原值0；不能凭旧冲突组算法宣称三阵互斥。120864 的完整宏为 `2033(5,5,2)`、`2142(8,10)`、`2185(0,50)`；120865 为 `2002(15)`、`2096(10)` 和 event slot3 的 `2034(10,10)`（事件4，概率100%，持续100t）；120866 为 `2051(20)`、`2180(5000)`、`2111(0,5)`。其余参数保留当前空值/零。三根均经既有公共编译得到 Gaps0；没有忽略未知 slot，也没有新建属性数值或事件消费者。

四种当前角色模型 `char/g,b,l,s.kfm` 均有 action2024。当前 Motion 均含 hit≈0.402s、end1.5s，特殊参数 map 为空。无需伪造 action0、准备条、资源或技能登记。此为来源/布局与时序检查，不是实际动作已执行的证明。

## 授予、学习与消耗链

剑盾 class2 左分支0 的60专精包含50754。其当前普通宏 `2301(51410)` 与 `2301(52357,52358,52359)` 经 `ClientWeaponExpertEffectCatalog → ClientPassiveSkillGrants` 形成实际 grants。`GameWeaponExpertBusiness.PrepareSkills` 先比较前后完整专精和 Road 投影，再将当前仍有合法来源的 grant 注册为角色等级；现代入场接线在 `LocalServer.MapBridge` 使用同一入口。真实 `six-shield-road3-native-001/sources-2962.json` 已捕获这三项 learned85；旧版 `Skills` 面板定义集合遗漏它们，不能据此宣布未授予或该职业覆盖完成。

本次改 `ClientSkillCatalog.GetByClientId`：对当前 mask0 的 Kind13/Kind18 采用按需缓存、完整来源与87列解析；`Definitions/Classes` 和 `GetInitialAbilities/GetLevelAbilities` 的面板/自动授予集合不扩张。持久 utility 入口仍只允许 Kind13。`AssessLearning` 先核实际正注册，空注册或0撤回值不能施放。当前捕获的三阵 learned85 经 `CurrentPlayerSkillFormula` 选择 Formula85；职业 GroupLevels 不作用于 mask0，这与现有公式分支一致。

`ClientTargetedSkillCatalog.GetRegistered` 继续重验当前注册来源、Kind 和选中的 Formula key，再完整解析目标、准备字段、表现和所有根。新增 mask0 Kind18 类别入口不跳过运行时图、队友、HP 或来源快照资格。带 bit16 的通用定义若不满足本次完整有限阵法候选形状，明确返回 `common-formation-source-lifecycle-unqualified`。

原列36 required item 是当前11110，T_Item 名「防卫号角(限定)」；C_Item type57、class2、required level30、stack limit100，实际 GM Catalog 来源资格可通过。道具说明与技能说明称「防卫号角」，执行以当前技能明确11110为准，不替换成名称类似的另一个模板。

已有公共扣物链保持不变：

1. Map 的 Timing 输入只在当前物品 Catalog 存在该模板时确认 required item；这不是背包拥有证明。
2. `MapRuntime.Costs` 在完整公共预检和场景预约后创建同一 operation 的 `MapAssetCostKind.CastItem`，固定数量1、真实武器实例/耐久、准确角色归属和观察HP。
3. Game 的 `GameMapBridge.Assets` 重验当前武器与提案，进入 `PlayerWeaponResourceStore.PlanFixedSnapshotSkill`；通过 `InventoryConsumptionStore.PlanByTemplate` 从真实背包 container0 消耗1，空堆移除仍走公共算法。
4. Map 仅在既有共同 Finalized 安装施放。无道具、失配或共同提交失败不能成为免费效果。在线HP仍由公共 Map HP/MaxHP 投影持有，不将暂时阵法HP写入永久 Profile。

本次未另建扣物事务或连接，未改持久数据或库存。

## 阵法互斥的显式本地候选

三条当前正式说明均明确「只能选择其中一个阵法」。原 bit16 的通用官方语义仍未知；本次不改字段命名或 confirmed 状态。采用严格候选域：`Kind18/mask0/target3/shape0/正有限范围/bit16/selector0/纯非伤害顶层/非空根/100%正有限根期限/无附加根`。完整根图的消费资格仍由原公共入口裁定。该限定不是技能ID白名单。

`CandidateEffectSkillOrigin` 增加独立 `GrantedCommonFormation` 来源族。成功实际安装根后，原 `ReplacePartyBuffSources` 仅替换同一准确 caster、同一来源族的旧 group；旧范围外队友也纳入既有公共参与者与移除提案。普通职业 bit13 队伍技保留 Profession 族，可与阵法共存；它们不会仅因这次分类而互相误删。

退休、换武、准确来源消失和旧 follow-up 清理由既有 party-buff/bit23 生命周期负责。根的原值、期限、属性、事件投影和实例来源保持不变。候选互斥只在成功应用后生效；未注册、无道具、未知图、未提交或被抑制的输入不能先删除旧阵法。

## 源码、必要检查与产物

生产仅三文件的对应功能 hunk：

- `ClientSkillCatalog.cs`：按需定义与缓存，持久 utility 仍限Kind13。
- `ClientTargetedSkillCatalog.cs`：通用Kind18资料类别与有限阵法资格。
- `CandidateCombatEffectRuntime.SkillSources.cs`：独立阵法来源族与同族替换，复用公共生命周期。

隔离输出 `work/build/granted-common-skills-c9/`，未写默认 build。必要 Core 增量构建及只读 Catalog 回放完成：最后生产重编 build006 为0警告0错误；仅审计程序追加空注册/0注册拒绝断言后的 build007 同为0/0。修改三文件的 `check_server_reuse.py --files` PASS，`git diff --check` 无内容错误。没有全量测试、Scene/actor夹具、服务启停、PG写入或 live。

固定产物：

- `work/tmp/granted-common-skills-c9-checkpoint.json` 与 `...-source-files.txt`：三源文件和DLL SHA、日志入口。
- `work/exports/20261018/granted-common-skills-c9-raw.json`：当前原值及字段字典。
- `work/exports/20261018/granted-common-skills-c9-catalog.json`：公共 Catalog、真实已捕获学习值、完整宏图、四模型时序、11110取得资格。SHA-256 `f5badb7e28090369a979b3b411df4ec622fd77b34dfde157641c57363e90fa99`。
- Core DLL SHA-256 `62ca2ef2a9e9793d08db7a76d0a4d4354a72f7e8b490b4da2ed093515857a3de`。
- 原先临时审计 JSON 数组形状错误及访问 internal DatabasePath 的编译失败分别保存在 run001/build004；已修正审计工具，没有以此放宽生产资格。

## 待真实验收与可执行参数

复用六职业真实 journal `six-profession-party-experts60` 的剑盾2962，实际左60分支0。先从实际 native 学习登记获取三阵法，再通过 `GetByClientId` 取当前定义。`SixProfessionBatch` 现有候选仅遍历职业 `Definitions`，故只设 `HXSY_SIX_SKILLS=52357,52358,52359` 会出现0输入；总负责人应将确已实际学习的 grant 通过按需入口纳入候选，或直接复用 `PartyCast`。本模块没有修改该共享测试文件。

推荐 batch 参数：`HXSY_SIX_PROFESSION=shield`、`HXSY_SIX_BRANCH=0`、`HXSY_SIX_SKILLS=52357,52358,52359`、`HXSY_SIX_OBSERVE_MS=4000`。三者均 target3，以既有 centered target0/Field24=0 原生请求输入；按公共真实动作/CD等待，不能把0.402s效果点当1.5s动作完成。

在普通原生入场前，经现有公共物品取得入口准备 container0 的真实11110至少3个，并保留前后库存实例/数量、共同操作、native库存帧及最终Confirmed。不得给隐藏根或阵法作额外登记，不得直接改Buff/资源/HP，结束保留角色、未用号角和进度。

| 场景 | 必须核对的实际证据 | 当前边界 |
| --- | --- | --- |
| 无号角输入 | 实际请求拒绝、无新根、旧阵法未删、无虚扣 | 待真实验证；不得仅看Catalog物品存在 |
| 顺序施放三阵 | 每次实际扣1，本人及R10内同队的正式root/准确sourceKey/instance，旧阵只剩新阵 | 待真实验证；源码Gaps0不算效果 |
| 范围/参与者 | 同队范围内有效、外圈无新根；旧阵受益者移出范围后仍被同源替换正确清理 | 待真实验证，按实际native位置和准确lease |
| 重门阵HP | 当前MaxHP与自然HP公共账，移除后正确夹取，无永久Profile污染 | 待真实验证；+15%最大值不冒称即时恢复 |
| 重门受击事件 | 自然敌人实际攻击后产生准确原slot3投影，攻击者承伤+10%/100t及正常到期 | 待真实验证，不以event注册为命中 |
| 属性与数值 | 三阵各属性贡献、条件/作用轴、后续真实伤害与移动；独立隔离数值测量 | 待真实验证，不以说明直接宣布官服公式 |
| 共存/来源撤销 | 普通51410与阵法不互删；真实分支撤回、换武、离场后来源/旧队友清理 | 待真实验证；不直接删Buff |
| 未授予同类 |61987仍无正注册，拒绝输入、不扣物、不产生根 | 已做纯学习资格回放，原生输入待测 |

