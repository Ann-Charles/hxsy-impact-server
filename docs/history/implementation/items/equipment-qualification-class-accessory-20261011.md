# 特殊穿戴资格、原生选职与饰品强化

日期：2026-10-11。三类业务已接入公共入口；源码编译、模块定向及加密 TCP 验证通过。此批没有更新运行服或进行实机验收。继承的装备部位、双战利品和钓具映射见[剩余装备穿戴](remaining-equipment-wearing-20261011.md)。

## 样本与证据边界

- 当前 Impact `18.0.1.58`，`game.bin`，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`。
- 本轮当前端点 `13336`、V15 ZoneServer端点 `13338` 均完成 `ida:check` 与实际模块/输入哈希核验；只用 MCP 查询，没有访问 IDA 数据库或改动样本。
- V15 **业务候选**：`ZoneServer`，base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。其算法和状态机只作为实现参考，当前协议、布局、资料 ID 均有独立 Impact 证据。
- 复用此前 MCP 归档的 V15 `MissionServer` 奖励转发，base `0x400000`，SHA-256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，函数 `0x48BE90`、分支 `0x48CC48..0x48CCA5`；该样本没有在本轮重新分析。
- 本轮原件与定向输出位于 `work/exports/18.0.1.58_21b311448cd9/equipment-qualification-class-accessory-20261011/`，包含当前字段/加载器/消费者、请求工厂/发送器、V15算法与状态机。旧 MissionServer 原件位于 `work/exports/v15-server_ff7e039fe330/quest-lifecycle-20261010/mission-gain-reward-page400.json`。

## 特殊资格：当前含义已确认

当前 `0x1404ACD60` 与 `0x14055AE20` 消费物品定义的 signed DWORD `+408/+412`：

| 当前原字段 | 含义 | 判断 |
| --- | --- | --- |
| C_Item/C_ItemMall 原16 | 分数资格引用 | 0无该条件；-1装备分数；正数为原始 C_Partner ID |
| 原17 | 要求的资格分数 | 对上述引用的当前分数作下限比较 |
| type40 参数0 | 源神总分下限 | 比较全部账号持有源神分数的 unsigned 合计 |

引用-1读取 `PlayerData+80`，也是 S8825 object+84 的装备分数；不足使用 Text5571。正引用经当前 `GameData virtual1328 → 0x1411DC220` 查 C_Partner，再由 `0x1403C8200` 查账号持有记录，比较记录 DWORD+540，失败 Text5572。总分由 `0x1403C8AF0` 累加全部持有记录+540，失败 Text5925；不能用召唤队伍、人物等级或伙伴战斗攻击替代。

`ClientItemCatalog` 不再把原16/17非零或 type40单值参数标成无法穿戴。`EquipmentQualificationStore` 使用 InventoryStore 提供的同一 SqliteConnection/Transaction，读取角色、当前装备和既有 `account_eidolons`；所有穿戴、交换、自动入槽及转职后的装备检查共用该入口。资料引用缺失、参数数组不唯一或级别归一化缺口仍返回可定位诊断，无物品 ID 特例。

**V15候选装备分数** `0x988530`：依实际当前装备 group0、静态需求等级、实例有效品质、相应品质轴和强化等级逐件合成；品质2等级+3，品质3/5+7，品质6+5。

```text
itemBasis = pow(effectiveLevel, 1.3f) + 100f
qualityRate = armor/cape defenceQuality/100f, weapon attackQuality/100f, otherwise 1f
strengthRate = (strengthLevel² + 100f)/100f
sum = sum(itemBasis * qualityRate * strengthRate), using sequential float32 stages
score = truncate((pow(characterLevel, 1.1f)+100f) * sum / 10f)
```

零等级基数100，零品质轴按原候选流程取1；武器类型范围依据当前 type7..27，非V15旧范围。当前实例模型没有镶嵌生产者，明确按未镶嵌实例处理。成长装备及需求等级75以上不猜归一化值。重建、耐久和强化的公共属性保存同时保存 `PacketField180`，不能留下过期面板分数。

**V15候选源神分数** `0x988910`，`0x9A1650` 写分数；`0x9A79C0` 明确初始化等级1、星数1、六轴喂养0。公式：

```text
feeding = fedAttack + fedMaxHp + 3*(fedCritical + fedSpeed + fedDefence + fedDodge)
score = truncate(float32(feeding + level² + 100)) * (star + 2)
```

等级1/星数1/未喂养分数303，星数不能减1。既有源神持有模型只有等级和星数，没有喂养操作或喂养字段，因此此批接入的是**明确未喂养的现有原型**；没有把静态战斗属性冒充喂养值，也未声明源神喂养/升星/同步全系统完成。

## 原生选职、开放资格与公共事务

**当前协议已确认**：Zone ordinal226，C10781，factory `0x1410C8760` / RVA `0x10c8760`。当前 body writer `0x140384FE0` 固定写8字节：

| body偏移 | 类型 | 含义 |
| ---: | --- | --- |
| 0 | u16 | mode0选择，mode1交换主副 |
| 2 | u16 | mode0索引0主职/1副职 |
| 4 | u32 | mode0选中的当前 C_WeaponSkill掩码 |

发送链 `SetWeaponWnd 0x140943D70 → 0x140940170 → 0x14039BAC0`；交换 `0x1409441A0 → 0x1409404C0 → 0x1403AE7B0`。交换发送器只初始化 mode，其他六字节仍由 writer 发送，解析消费但不把其未初始化值当约束。当前读取器和 sender 是协议证据，V15编号不参与映射。

**首次开放资格已接线**：当前 C_Mission 原20含 `RewardCharacterStateFlags 0 1`，同类奖励当前用到位索引0..5。不是 `MC active_subweapon`；检索该旧转发文本没有命中不能说明当前任务没有资格生产者。

- 当前 `0x141086DC0@0x141086E7F..85` 将 S4038 object+172 拷贝至初始化+164；`0x1403C3970@0x1403C3AAA..AB1` 再写 PlayerData+2192。
- 当前 `0x140943B00` / `0x140944350` 使用 bit0与 P150 开放副职；`0x1409425A0@0x140942830` 使用 bit5开放无需转职道具的选职窗口。
- 自身虚表 `0x1414C27D0+368 → 0x1403D8610` 对 key1046写 `PlayerData + 4*1046-1992 = +2192`。S57191绝对 float 通道 `0x140415A50 → 0x1403F2090 → roundf → self integer setter`可精确传递当前位0..5；本地编码拒绝不能精确表示的完整标志。
- V15 MissionServer `GainReward` 将奖励转换为 `character_state_flags index active`；ZoneServer `TC_CharacterStateFlags 0x90E770` / `SetStateFlags 0x9D0210` 是置位/清位候选流程。旧 `active_subweapon` 命令 `0x8F9680`也是同一 bit0，但不当作当前任务指令。

新增奖励复用 `QuestNativeRules → QuestTransactionalEffects → CharacterProgressStore.SetCharacterStateFlag`；奖励、任务完成、装备/金币等同一拥有者事务提交，后置验证失败会连资格一起回滚。公共 `PlayerProgressPublisher` 在成功后发资格通知；重登 S4038从同一持久标志恢复。整条任务若含其他未支持宏仍整体拒绝，本批不对特定任务加成功白名单。

`CharacterProgressStore.SelectWeaponClass` 支持当前21种职业。角色表 `class_id`、Profile主副职/冷却、装备资格、完整属性重建共享一个事务；保留未知 JSON 和独立货币。新主职重建冒险之路免费中心，只换副职则保留主职节点。提交后发 S65017 mode0或mode1双职业map、公共装备/属性状态、冒险之路状态及普通主副职业技能登记。旧职业技能保留已学历史，使用资格仍按当前主副职业判断。怒气注册、回收复用原场景资源拥有者，避免旧职业比例带入新属性。

本地候选策略读取当前 P150=40、P535=10分钟；拒绝未入场、死亡、战斗、施法、退出中、陈旧拥有者、未开放资格、主副相同和冷却未到。自由主职选择要求 bit5，副职/交换要求 bit0。装备若不适配新槽位则整笔回滚，要求先卸下，未实现原生自动搬移旧武器。

范围：已接普通窗口 C10781与任务资格奖励；同日后续[当前副武器重置券](weapon-class-reset-scroll-20261011.md)已确认并接入type57→商城效果9002/2→S51692窗口→C10781选择，原type9002缺口判断已纠正；**跨观察者职业通知、全主线任务和真实客户端界面表现仍待验证或实现**，不因为当前协议子集通过就标全游戏转职完成。

## 饰品强化：当前公式与资料已确认

当前 `0x1404BE550` 的饰品分支经 `0x140481EA0` 取物品自身归一化等级、`0x140481E50` 取有效品质（实例品质非零覆盖模板），再经品质偏移查公式。实际源为 **C_SpellFormula.ini**，不是 C_EquipmentLevel。

- Loader `0x1411D81E0 → 0x14125D830`，行解析 `0x14125D250`为22列，原21/22写 row DWORD+76/+80。
- `GameData virtual1528 → 0x1411E27F0` 按原始等级 key取行；原21为攻击基数，原22为HP基数。
- 品质2→P698=3、3→P699=10、5→P701=10、6→P700=7，其余无偏移；此组当前值与上面的V15候选装备分数偏移不同。
- 披风type6→P725=94、项链37→P723=97、戒指38→P724=100、战利品39→P726=92；四类复用同一Catalog及公共完整装备重建。

```text
rowKey = ordinaryItemRequiredLevel + currentQualityOffset
addition = float32(additionPercent) * 0.01f
type = float32(shortTypeCoefficient) * 0.01f
attackAdd = roundAwayFromZero((attackBasis * addition) * type)
hpAdd     = roundAwayFromZero((hpBasis     * addition) * type)
```

逐阶段float32与当前native `lroundf` 对齐，仅给攻击和HP增量；基础六轴、品质和词条仍进入既有公共合成阶段，没有独立复制一套防具算法。成长/生成实例等级、高等级归一化、未知特殊族及未映射效果保留可定位拒绝。

## 字段数据库同步

已在现有 field evidence注册、导入/迁移、Catalog、消费者与测试同步更新，并对规范库执行选源幂等迁移；共六个物理列名改变，保留原序号、原文、来源行/ID/hash：

| 表来源 | 原列 | 新语义SQL列 |
| --- | ---: | --- |
| C_Item、C_ItemMall | 16 | `score_qualification_reference_raw` |
| C_Item、C_ItemMall | 17 | `required_qualification_score_raw` |
| C_SpellFormula | 21 | `accessory_strengthening_attack_basis_raw` |
| C_SpellFormula | 22 | `accessory_strengthening_max_hp_basis_raw` |

C_SpellFormula SHA-256 `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`，C_Parameter `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`，C_Partner `b5a6e7aea4b95f877ec9d337311b72e2d6093ae0aa3daff1bb0af6e0a772fca6`。Catalog核对所选样本/资源索引和对应来源布局，不另存并行 CSV/JSON定义。

## 定向验证与临时跨模块范围

当前处理者承担此请求必要的库存资格、属性、职业进度、任务奖励、公用发布及RMI注解变更，保留其他模块在途改动；无跨聊天审批或广播。编译与测试使用独立 `work/build/equipment-qualification-completion/`。

新定向组覆盖分数不足无库存变更、实际账号持有与阈值、任务资格与完成状态共同回滚、原生body严格消费、等级/资格/冷却拒绝、主副交换与陈旧角色拒绝、旧主武不适配时多表回滚、未知JSON保留、实际加密TCP会话、副职业技能登记、重建后的新主职基线和免费中心、重复重建属性不漂移。语义迁移组核对六列、来源原文、行身份及幂等。饰品强化组覆盖四类型、正强化、品质覆盖0的模板回退及六轴非强化部分不变。

最终编译0警告/0错误，12组定向通过：职业技能目录、冒险之路业务与加密TCP、二级成长/Fury、任务原子生命周期、RMI、角色Profile、21类主武器、剩余装备、新资格/原生选职、六列迁移及完整强化属性。27个修改服务端文件的server:reuse:check及规范数据库检查通过，所选文件git diff --check通过。没有全量检查、全量测试、运行更新或实机验收。
