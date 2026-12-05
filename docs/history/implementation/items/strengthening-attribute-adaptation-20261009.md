# 强化实例到装备贡献与玩家属性的适配接口

日期：2026-10-09。交叉协作范围：新增强化专用 Domain/Catalog/Store 与短检；
不修改主负责人正在处理的战斗入口、ClientItemCatalog、Program 或两份 RMI JSON。
不更新真实账号、不重启服务、不写规范资料库。
后续交叉任务授权本会话修正 StrengtheningStore 原生资格与 InventoryPackets 编码；
这两处现已修改，公共属性投影/战斗接入继续由主负责人处理。

## 结论与支持范围

后续2026-10-10已新增[显式基线与2043暴击伤害消费](equipment-baseline-strengthening-consumption-20261010.md)：
其他20职业位的level1可用明确本地候选核心，当前主武动作从完整定义取得，源核炮2043进入暴伤缓存。
下文 class4/type9 为本批原始阶段范围；高等级成长和其他未消费宏仍未放行。

已提供完整快照重建 API：装备实例 → 单件主属性/效果 → 玩家属性 → 当前攻防缓存，
以及能够参加调用方现有SQLite事务的属性保存接口。公共主武/技能/普攻路径已通过适配器接入，
但不能登记已实机通过；kind7强化提交与派生属性重建仍是两次事务，见下文当前调用关系。

当前实际可用的是正常 class4/level1、本地既有 Profile 基线、普通 type9/part9 斧类主武
（10002、真实购买110178已短检）以及现有ClientItemCatalog已映射的三件初始防具10067/10068/10069。
阶数 0..30、非零潜力、持久化配置倍率、耐久降至零、穿脱后完整重算均可消费。
防具不要求耐久型编码：这三件是数量型装备，Quantity=1、Field58=1。
后续[B26](../combat/quality-combo-combat-adaptation-b26-20261009.md)已消费六品质和四槽已映射词条的六属性、效果与攻击属性0..6；
其他职业/等级、副武、饰品、成长装备、未映射附加属性/加工/进化、套装、变身及外部属性效果仍不在本接口成功范围。
Catalog可读取普通防具六属性，但没有当前部位映射的装备不允许装备重建。

2085 六项属性比例与 2091 命中比例进入最终缓存；当前 C_StrengthEnchant 的六档
（5/10/15/20/25/30）累积激活，不只读取 C_Item 的前四档。
2044/2123/2911 等其他宏保存在 `UnappliedEffects` 中，包含实例、效果 ID、宏和六参数。
它们尚未进入减暴伤/治疗/奖励消费者，不能把本次的攻防贡献接通描述成全部强化效果已生效。
尤其三件防具+5即出现2044；该宏不阻止主防御增量的重建，也没有被悄悄丢弃，
但会使整套装备的双向完整战斗资格失败，不能把属性投影成功当作这些档位已可战斗。

## 当前 Impact 已确认

模块 `game.bin`，18.0.1.58，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，imagebase `0x140000000`。
当前 MCP `http://127.0.0.1:13336/mcp`；开始前执行 ida:check，identity job 重新断言模块/hash/base。
原始查询在 `work/exports/strengthening-attributes-20261009/`，未直接读取 IDA 数据库。

| 消费者 VA / RVA | 已确认用途 |
| --- | --- |
| 0x1404AD6E0 / 0x4AD6E0 | 当前类型分类：1..5/71/99 为防具主分支，7..27/110..111 为武器，其他独立分类；没有复制 V15 的 7..24 范围 |
| 0x1404B4EA0 / 0x4B4EA0 | 模板/成长六属性 +592..612 映射到临时属性 +8..28；顺序攻击、暴击、速度、HP、防御、闪躲 |
| 0x1404BE6E0..1404BE701 | 实例 +144 中阶数为 bits11..16；增量百分比为有符号 bits1..10，前置条件阶数>0、增量>0 |
| 0x1404BE714..1404BE7B6 | 武器基础攻击 × +136 百分比因子 × 增量 /100，lroundf 后加单件攻击 |
| 0x1404BE7CA..1404BE86D | 防具基础防御 × +140 百分比因子 × 增量 /100，lroundf 后加单件防御 |
| 0x1404BEF76..1404BF037 | C_StrengthEnchant 对应效果与 P832 档数、P331..334/P828..831/P827 阈值逐档加入 |
| 0x1404BA1C0、0x1404BA830 | 当前客户端还按装备预算/等级/参数重分配模板六属性；本次已识别并归档，未把该预览预算公式冒充当前服务端官方算法 |

规范库是 `work/runtime/sqlite/impact_client_18_0_1_58.db`，只读查询 source_tables、source_layouts、
field_dictionary 和原始 client_id。PackageIndex SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
字典里相关多数列仍标未验证，本报告记录新消费者证据，未在线修改规范库。
运行服务只经现有 ClientResourceCatalog/ClientItemCatalog 查询，没有建立静态定义的并行副本。
原始 SQL 审计在本批 catalog-audit/effects-audit 文件中。

实值：10002 攻击142；10067/10068/10069 防御17/11/10。P832=6，
P331..334=5/10/15/20，P828/P829=25/30；后两档效果必须来自 C_StrengthEnchant。
当前攻防缓存字段沿用 B15/B19 的 S8825→PlayerData→EquipmentWnd 证据：
+72/+76 攻击，+32 暴击，+80 速度，+36 防御，+40 闪躲，float+48/+52/+56 为比例。

## V15 参考与本地策略

V15 ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`。
复用已经读清的 [B01 装备重建](../../research/v15/v15-equipment-attribute-reconstruction.md) 与
[B03 最终属性](../../research/v15/v15-dynamic-attribute-reconstruction.md)，本批没有重新分析旧样本。
单件强化取整链为 0x4AAAAA..0x4AAB16 / 0x4AAB54..0x4AABC0；
RefreshEQBonus 0x9C8560 的公共汇总不重复加入武器攻击；
MeleeDamage 0x9822B0 另加所选主武，Attack 0x97ED20、Defence 0x983610 消费贡献。
当前上述实例消费者独立确认了同形单件强化算法。

本接口采用 V15 普通、无属性互转/外部效果候选公式和当前原始模板基础值。
它**没有**复刻当前客户端的装备预算归一化；当前服务端官方最终数值仍待实机对齐。
本地初始 Profile 已有 190 攻击/58 防御等值，不拿历史重算结果作为新基数。
每次从 CharacterInitialProfile.Create(4) 和当前初始装备模板/基础比例校准一次整数核心，
再重建全部当前装备；例如防御核心为 58−(17+11+10)=20。
HP 核心按三件装备 3% 的基础效果反求并验证正算能回到351（本次341→351）。
这是保持既有本地基线的明确策略，**不是已恢复的官方 C_Level/C_Class 成长公式**。
增加 MaxHP 不回血；下降时钳当前 HP；MaxHP 未变时保留已有的362/351初始观测差异。

现有 StrengthMultiplier 的语义是本地配置设计，V15 没有该 C# 字段。
适配策略把它转为独立的强化增量：`rate=round(multiplier*100)−100`。
后续已接入实例六品质；null旧实例按100消费，详见[品质合成补充](strengthening-quality-attribute-adaptation-20261009.md)。
统一在 `StrengtheningAttributeFactors.FromLocalInstance` 做一次整数百分比量化，
按持久化实例倍率重算，不因配置后来热加载而重估旧实例。
使用 float32 分步相乘、MidpointRounding.AwayFromZero 计算单件增量。
概率/费用仍为此前获准的本地配置，未宣称它们与 V15 或官服相同。

## 已提供接口与当前调用关系

新增源码：

- `src/server/Impact.Server/Domain/StrengtheningAttributes.cs`
- `src/server/Impact.Server/Persistence/ClientData/ClientStrengtheningAttributeCatalog.cs`
- `src/server/Impact.Server/Persistence/StrengtheningAttributeStore.cs`
- `tests/Impact.Server.Tests/StrengtheningAttributeTests.cs`

初始化：

```csharp
var weaponDefinitions = new ClientMainWeaponCatalog(resources);
var equipmentAttributes = new ClientStrengtheningAttributeCatalog(resources, items.GetItem, weaponDefinitions);
var attributeStore = new StrengtheningAttributeStore(databasePath, equipmentAttributes);
```

1. 用 `equipmentAttributes.Rebuild(profile, inventory)` 或 TryRebuild 做**整套装备**重建；
   返回 Profile、OffensiveCache、DefensiveCache、MainWeapon、单件 Contributions 与 UnappliedEffects。
   单件入口为 `BuildItem(profile, equipmentGroup, instance)`，资料入口为 GetDefinition(clientId)。
   不用旧的“strength/potential 必须全零”资格，也不把 +5 等效果省略后塞进只有攻击字段的 adapter。
   后续 ClientMainWeaponStrengtheningAdapter 已消费完整贡献及命中字段，主负责人完成公共路径接入。
2. `StrengtheningAttributeStore.RecalculateInTransaction`与
   `PlayerWeaponResourceStore.RecalculateInTransaction`均可在调用者事务中保存完整重建结果。
   当前kind7实际是`StrengtheningStore.Strengthen`提交扣物/金币/实例/审计后，
   `ZoneSession.HandleStrengtheningAsync`发送库存、金币和结果，再独立`RefreshWeaponAttributesAsync`重建。
   后续重建失败不能回滚前一笔消耗；该原子接线缺口已交主负责人协调。
   若接入同事务接口，应使用重建receipt的Profile，避免重算前profile整体保存覆盖派生字段。
3. 当前公共路径提交后同步共享场景攻防revision，并由`PublishWeaponReceiptAsync`发S8825；
   HP变化经共享场景健康事件同步。接口契约要求失败/回滚不发布缓存，不能将接口短检当作kind7生产路径同事务已完成。
   主武资格可使用 projection.MainWeapon；无主武从 projection.OffensiveCache 建攻击输入，
   继续复用 TryCreateQualified 的当前模型/动作资格，不返回原来的未强化装备资格分支。
4. 登录读取完整 inventory/profile 后可调用 `attributeStore.Recalculate(accountId, characterId)` 恢复缓存。
   当前PlayerWeaponResourceStore的Calculate/SaveAttributes已消费同一整套投影，
   耐久重建保留强化、六品质、词条及完整攻防字段。
5. **中央 InventoryPackets 实例编码已修正**：bit16 写 factors.PackedState；后续bit27改为
   实例六品质依序组成的两个DWORD，品质不再从单个factors.QualityPercent复制。
   原 `level<<11` 和倍率字节编码让 native addition-rate=0，客户端实际不加强化主属性。
   例如 +1、配置1.02、六品质100应写 packed=2052、0x64646464/0x00006464；旧版写2048/102/102。
   SlotUpdate 与 S4480 共用这套编码，相关旧线格式测试已更新。
   B27后StrengtheningStore.Strengthen按当前实例形态校验：耐久型Field58为模板最大耐久，
   signed当前耐久>0且不超过模板初始值；数量型Field58=1且单件数量为1。
   旧Field58=0已被[当前除零证据](../../research/impact/client-entry-durability-crash-b27-20261009.md)否定。
6. 统一runner已注册`StrengtheningAttributeTests.Run`与主武强化集成定向组；RMI仍按实际子集登记并保持强化实机待验收。

公共战斗与现有事务中的投影调用按交叉分工留给主负责人；没有更改其正在编辑的文件。
没有创建或改动实机账号/道具，没有操作真实运行数据库；验证仅使用 work/tmp 隔离fixture。

## 验证

独立 build：`work/tmp/strengthening-attributes-build.log`，零 warning/error。
短检运行器仅在忽略的 work/tmp 下，记录 `work/tmp/strengthening-attributes-short.log`。
检查了当前库 10002/三件防具、packed增量、半值取整、潜力无属性变化、
335 攻击缓存、81 防御缓存、+25/+30 累积效果、耐久零移除贡献、完整重建幂等。
持久化检查使用 work/tmp/tests 下新建隔离数据库：
同事务修改实例并重建后回滚，两者都恢复；再提交/重连仍为正确属性；
HP、金币、未知 JSON 属性保留，越权账号不能保存。
尚无本批实机观察；公共请求生产者后续接入记录见[主武与强化集成](main-weapon-strengthening-integration-b23-20261009.md)。

阶段执行了 `uv run --frozen task check`，在 C# 格式检查中停止。
本批新增文件的空白问题已按限定 include 修复并单独 verify 通过；
当时共享战斗与其他协作者正在新增的文件也有格式差异，未越过分工修改这些文件。
该记录是当时阶段的失败，不能用作后续全量状态；后续集中回归由“逆向总负责人”统一安排。

后续原生资格/编码补检记录：`work/tmp/strengthening-native-fixes-build.log` 编译零warning/error；
`work/tmp/strengthening-native-fixes-short.log` 中三个短检组通过，包含 StrengtheningAttributeTests、
既有 StrengtheningTests 和 StrengtheningSessionTests（使用忽略目录中的独立运行器）。
真实定义10002耐久斧/11028武器卷在隔离SQLite中完成 +1、扣一卷/7金币、绑定及重连保存；
错误Field58、耐久0、signed负耐久、超过模板最大耐久、数量2全部拒绝且未扣卷/金币。
该阶段曾验证2052/100/100；后续六品质改为2052/0x64646464/0x00006464并重新短检，
S17962与S4480的DataItem字节一致；既有数量型强化、
批量/潜力保底/热加载/回滚及会话格位→金币→结果顺序均保持。
涉及共享代码并行编辑时曾短暂编译缺少HandleTargetedSkillAsync，未修改该文件；
对方补齐后重新构建并完成上述短检。未据此宣称全量阶段检查或实机验收通过。
