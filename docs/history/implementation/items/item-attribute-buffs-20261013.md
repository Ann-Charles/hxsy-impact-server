# 一般属性Buff药剂：公共生命周期接入（2026-10-13）

用户要求先接入一般属性Buff药剂，并按资料统一处理消耗、持续时间和CD。本批已补源码与集中待测入口；最终服务端增量编译0警告/0错误，8个指定生产文件轻量复用检查通过。**未编译测试项目、未运行回归/实机、未部署或重启，未改业务/商城/规范库数据。**

此前[149/14685的覆盖率](item-use-coverage-20261013.md)绑定旧运行版本，本批没有重新跑目录覆盖审计，不能将源码接入直接加进旧运行服覆盖率。

## 阻断与共用入口

既有ClientSelfEventItemCatalog完整编译自身道具效果，却要求必须有且仅有一个场景地图；纯属性药水的场景根为空，因此被multi-map-or-excessive-roots拒绝。扣物、CD、效果持久化、公共属性/Buff发布和绝对期限重入已经存在，无需另建一套药剂效果系统。

新增SelfBuff路由与RequiresSceneEvents派生能力：无场景根的完整属性图走SelfBuff；原带根的道具继续走SelfEvent。二者共用SelfEventItemDefinition、原C21783会话施法入口及ItemUseStore.UseSelfEventItem事务，内部类型名保留以兼容已有调用者。

```text
C21783 → ClientItemUseCatalog.Plan → SelfBuff / SelfEvent
 → 同一Begin/AdvanceSelfEventItem（开始预检，施法后重新检查精确实例）
 → 公共Runtime.PrepareBatch → 属性/Buff完整提案及绑定
 → SharedScene.TryCommitItemEffectState
 → 同一PG业务事务：归属/库存/要求/CD → 公共扣物 → 保存CD及实际效果期限/叠层
 → 公共场景提交/属性贡献/Buff状态 → InventoryStatePublisher
```

纯属性图不再要求任务SceneEvents服务；事务的scenes参数允许为空，只有真实场景根才需要该服务。重登恢复与检查点也在任务入口资格之前执行，因此无任务服务的会话仍能恢复属性药剂。消费完成若没有实际效果提案则拒绝；发送失败不重做消费。

## 字段与规则

| 来源字段（原列） | 处理 |
| --- | --- |
| item_type_raw / static_flags_raw（9/11） | type57且使用bit0；bit1继承既有可重复使用候选，否则公共消费一件；不按名字或ID分支 |
| use_target_mode_raw（12） | 原生自身/无目标1、2；纯属性分支允许actor0或本人；其他目标拒绝，任务事件仍保留target2 |
| required_level / maximum_level / class_mask（14/15/69） | 同一事务以权威角色与实例模板复核 |
| use_cast_time_raw（19） | 复用已有道具准备时序；移动、受伤、死亡或NoItem控制中断不扣物 |
| use_cooldown_unit/value/group_raw（20/21/22） | 单位0/1每值100ms，2秒、3分钟、4小时、5天；值决定CD，与Buff期限独立；非零组共享，组0沿用不与u16组重叠的物品专属候选键 |
| effect_ids_raw（23） | 全部根及显式子效果完整编译；缺失、重复、未知宏、空/零属性载荷、来源冲突拒绝 |
| field_024 / field_025（24/25） | 复用CandidateItemEffectDuration：候选单位0为原tenths/直接哨兵，1秒、2分钟、3小时、4天、5永久；当前DWORD不截断成旧WORD；纯属性图须正期限或明确永久，直接/缺失期限的属性不成功扣物 |
| lifetime_unit/value_raw（26/27） | 是物品模板期限，不当作Buff期限；非零的普通属性药剂保留未映射期限诊断 |
| type_parameter_0..3_values_raw（34..37） | 完整边界保持：0/2/3非零拒绝；参数1非零仅允许既有完整资格的准备专用Spell壳 |

属性值、百分比、元素属性、叠层、互斥、优先级、刷新和到期撤销全部由公共效果编译器及公共属性贡献/场景生命周期决定；药剂入口不另算属性。保存实际接受的期限/层数，重登不重放Once、不重新给满持续时间。日历期限沿用公共候选换算。

纯属性子图只允许Kind1、持久属性能力和已递归资格的显式子效果；移动、召唤、控制、职业资源、HP载荷、触发/周期/结束动作等混合能力不能在本分支丢掉后半执行。原任务事件能力继续保留其既有完整预检。普通Buff不通过C5016成倍应用。

普通与商城效果必须和公共Runtime编译的原始行完全一致；如果Inspect使用商城覆盖而公共编译器得到不同来源，则返回item-effect-source-conflict，不能执行另一套参数。没有为了本批修改全部战斗效果的全局来源优先级。

## 当前资料示例与证据边界

当前规范库只读SQLite MCP核对data_item、data_item_mall、data_enchant结构及字段字典。名称仅用于展示例子，生产入口依据能力。

| 当前物品示例 | 资料效果与时长 | 使用CD |
| --- | --- | --- |
| 12688 猛击药水 | 35791/2081，攻击+726，原24/25=1/60，即60秒候选 | 单位1/值10/组2，即1秒共享CD |
| 12689 狂野药水 | 35792/2081，暴击+186，60秒候选 | 单位1/值10/组2，即1秒共享CD |
| 12690 迅捷药水 | 35793/2081，速度+372，60秒候选 | 同组2 |
| 12691 体魄药水 | 35794/2081，最大HP+1450，120秒候选 | 同组2 |
| 12692 灵活药水 | 35795/2081，闪避+186，60秒候选 | 同组2 |
| 12693 坚韧药水 | 35796/2081，防御+121，60秒候选 | 同组2 |
| 15016 猛击药水·长效 | 36460，2081与2085完整六轴图；原24/25=2/15，即15分钟候选 | 同组2，不以15分钟充当CD |

表格是字段查询与实现支持形状说明，**没有执行这些物品的使用/发放或实机验证**；职业伤害药剂2111、快速攻击药水2052等尚无已接通公共能力，不因名字含“药剂”宣称已支持。

样本为Impact 18.0.1.58，game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。C_Item `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`，C_ItemMall `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`，C_Enchant `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。

当前布局/原列顺序沿用既有Impact reader `0x1411E6360`、使用入口 `0x1404BFD30`与冷却消费者 `0x140C42DD0`证据；本批没有新增IDA分析。原24/25仅布局已读，单位/哨兵沿用已记录的V15候选：ZoneServer `4A2EB0 InvokeItemEffect → 45FA60 EffectToLife`及`B4AAB0 ConvertDurTime`，样本SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。不把旧地址或业务解释提升为当前已确认语义，所以不臆测重命名field_024/025。详见[生命周期证据](../quests/quest-item-effect-lifecycle-20261011.md)。

## 编译、静态检查与集中待测

最终`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore`成功，0警告/0错误；DLL SHA-256 `D696EFB8D6A3D37CD3005969A7FCCE4AE1AB1EEEA685D246793258AE3FBF5E51`。日志：`work/logs/20261013/item-attribute-buff-build.log`。修改文件限定reuse检查通过（8生产文件，不带数据库语义检查，因为没有字段确认/迁移）：`item-attribute-buff-reuse.log`。

过程中遇到其它在途武器专精字段尚未落入主partial的短暂编译错误，后续作者已完成字段接线；未覆盖该实现。公共PlayerAttributeMacroFactory新2088分支的nullable编译问题仅以局部非空变量修复，保留原tenths计算。uv主缓存/Temp权限失败后，按约定执行doctor并改为单次进程内工作区缓存/临时目录及现有venv运行，doctor完成（13336握手正常），未修改机器级策略。对应日志`item-attribute-buff-doctor.log`。

已新增AttributeBuffItemTests并登记Program入口：消费/重复、共享与专属CD、秒/分/时/天/永久、DWORD期限、自身mode1、属性子图、缺/重复/未知/零载荷、未知CD与期限、商城来源冲突、资格/模板期限和批量拒绝。**未编译测试项目或执行此入口，全部待集中测试。**

集中阶段还需在共用PG开发库及实际会话覆盖：无任务服务的普通药剂使用/重登；扣物、CD和效果记录同事务失败回滚；实际攻击/暴击/速度/最大HP/防御/闪避数值与面板/战斗一致；叠层/互斥/刷新/到期撤销；CD跨模板和重登保持；消费一件与重复实例保留；准备中移动/受伤/死亡/换槽中断；发包失败不重做消费；Buff图标与剩余时间；原HP药剂、货币、任务工具的直接受影响路由。按用户安排执行，不能将编译和资料示例记为功能通过。

结束读取运行指针仍为PID29984、DLL `D483341B890941CD22D559EE9BF2AE58DE276CD7D9A6178C1754B9FA3EB0788B`，本批属性药剂代码尚未在该进程生效。
