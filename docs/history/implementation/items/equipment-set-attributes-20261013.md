# 套装资料与统一属性贡献接入（2026-10-13）

同日最新[攻击触发覆盖统计](equipment-set-attack-trigger-coverage-20261013.md)：102个去重攻击事件效果、21种/120槽直接事件宏；67个完整事件可接入，参数编译覆盖65.69%，实机仍待集中验证。

## 问题与结果

原装备重建只生产单件装备、等级、加点及冒险之路来源，没有读取 `C_EquipSet.ini` 的成员关系，
因此即使穿齐套装也不会加入套装贡献。原代码的拒绝诊断带有 `set` 字样，但并非根据套装成员标记拒绝装备。

本次增加 `ClientEquipmentSetCatalog`，在公共装备重建中按有效穿戴实例计算件数、逐档加入奖励模板。
`ClientStrengtheningAttributeCatalog` 将模板属性及已拥有消费者的效果宏送入同一个 `PlayerAttributeBuildPlan`，
面板、进攻、防御与技能输入继续消费统一快照。没有新增独立属性缓存、业务持久化表或套装数值配置。

## 当前 Impact 已确认资料与布局

| 来源 | SHA-256 | 布局 / 记录数 |
| --- | --- | --- |
| game.bin，base `0x140000000` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` | Impact 18.0.1.58 |
| packageindex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` | 当前资源索引 |
| C_EquipSet.ini | `798d74183d7095830306be5ec620f458bdf0bcac1e4ad0f5489c8d9061ab4df2` | 24列 / 591条 |
| T_EquipSet_cn.ini | `984266364191433f7a57a68e944529613be89d4546f18196eac65caca6f4cefc` | 2列 / 592条，保留既有文本源 |
| C_Item.ini | `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e` | 69列 / 26785条 |
| C_ItemMall.ini | `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1` | 同一物品布局 |
| C_Enchant.ini | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` | 63列 / 68061条 |
| C_ItemMallEnchant.ini | `6fa01074acda2ecbfdf741b365c498b87b36eebd3d10fe4de4e437ce3b59c280` | 当前共享效果读取布局 |

先核对 `source_tables/source_layouts/field_dictionary/source_payloads`，再按原始 `client_key/client_id` 查询。
IDA 分析前通过 `uv run --frozen task ida:check`，13336 MCP 返回 game.bin 和上述完整输入哈希。
uv 原默认缓存与临时目录拒绝访问，本次把 `UV_CACHE_DIR/TEMP/TMP` 仅在命令进程中指向 `work/cache/uv` 与 `work/tmp` 后完成规定检查；没有改用直接读取 IDB。

当前加载链：`0x1411D81E0 → 0x14123CCE0 → 0x14123BCF0 → 0x14123C6C0`。
`0x14123C6C0` 读取套装键和名称，原3进入 DWORD+40；随后15次调用 `0x14123CAA0`，
把原4..18的分号分隔部件候选写入15个向量（+48..384）。辅助函数也保存完整成员集合（+432）及每组首个成员（+456）。
最后原19..24保留六个原始奖励模板槽，写入+408向量，空槽不压缩。
`0x140EF9080` 在此前只是预留容量，不能把容量误作已经存在的六个奖励。
`0x1411DA470` 从 GameData+1112 按套装键取定义；本批未闭合 Impact 件数阈值的实际运行消费者。

当前奖励引用闭合到物品 type61 模板，再由原23 `effect_ids_raw` 引用效果定义。
591套共1687个不同成员模板，无跨套或同套重复成员；683个非空奖励槽引用677个不同模板。
所有奖励模板都在当前普通/商城物品表中，六轴及四项额外模板属性目前均为0。
6个奖励模板只在商城物品表，对应12个套装奖励槽的效果也需要商城效果表。
`ClientCombatEffectCatalog.Get` 在普通效果表无键时读取已核对哈希的商城效果定义，并保留实际来源哈希。
普通/商城效果共享读取证据为既有 `0x1411D81E0 → 0x14121CFB0 → 0x14121AFC0`。

同批完成22个物理列、字典、导入及来源限定迁移：

| 原列 | 当前 SQL 名 | 状态 |
| --- | --- | --- |
| 1 | client_key | 原始键，保持 |
| 2 | name_base | 已确认套装名称 |
| 3 | field_003 | 当前全空；仅 DWORD 布局确认，业务含义仍待验证 |
| 4..18 | member_group_1_item_ids_raw .. member_group_15_item_ids_raw | 已确认部件候选引用组，保留分号原文 |
| 19..24 | reward_slot_1_item_id_raw .. reward_slot_6_item_id_raw | 已确认奖励模板引用槽；不以列名宣称 Impact 件数算法已确认 |

使用既有 `ClientSemanticFieldNames.RefreshSources`，只迁移 `C_EquipSet.ini`。
实际返回 `Confirmed semantic columns renamed: 22; source bytes and row identities unchanged`。
未更改游戏/资源索引身份、归档 payload、原始值、原行号或静态资料库路径，未重导全库或创建备份。

## V15 已确认 / Impact 候选规则

复用 [V15装备属性还原](../../research/v15/v15-equipment-attribute-reconstruction.md#套装与装备效果) 的既有证据，未重新访问 V15 IDA：
ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`，
VA `0x9E9F70 → 0x9E5400 → RefreshEQBonus/RefreshEQEffect`。
V15 在件数跨阈值时增减对应奖励：第0槽对应2件、第1槽对应3件，以此类推；较高档不会替换较低档。
套装奖励作为普通公共属性输入，不套用武器强化/品质或武器专属跳项。

本次按当前六个奖励槽适配候选阈值2..7，当前非空槽分布为2件269档、3件315档、4件97档、5件2档。
件数来自既有装备资格检查后的 `Active` 实例，每个数量为1的有效装备实例计一次，背包、卸下或损坏装备不计数。
V15 普通路径只使用首个关联套装；当前资料无交叉成员，未来出现歧义会返回可定位缺口，未猜测优先级。
当前普通装备资格仍由既有入口控制；type7003等未映射特殊装备不因出现在套装表而获得穿戴/属性资格。
这些是已接入的候选控制规则，仍待当前客户端实机差异验证。

## 来源、重建与缺口

套装每档来源为 `Equipment/set/{setId}/pieces/{requiredPieces}`，不挂在某一件装备实例上。
完整计划替换会撤销已经不存在的档位，保留 Buff 和其他生产者；重建同一档不重复叠加。
套装贡献的加法顺序在装备实例之后、冒险之路和 Buff 之前，按套装及档位稳定排列。
六轴固定输入、比例、暴伤、条件伤害、移动等继续复用 `PlayerAttributeMacroFactory.Project` 的现有整类规则。
静态奖励定义可缓存，生效件数和来源始终从本次装备快照重算，不缓存角色状态。

普通效果表中的奖励包含47种不同宏身份，不能把整张表宣称为完整战斗支持。
例如普通2件奖励可同时包含2081固定六轴和2038未接通宏；2081进入贡献，2038保留诊断，完整战斗资格继续关闭。
收尾时共享装备入口已新增 `ClientEquipmentEventCatalog` 和计划的 `EquipmentEvents`，本次直接复用该入口。
原42事件宏单独编译为装备事件能力，已支持的触发程序进入计划；常驻部分只投影 `OrdinaryMacros`，不把事件当常驻属性。
编译不支持的事件保留 `equipment-set-event-unqualified` 诊断和原参数，不为套装另建触发器。
3个普通效果有非零周期参数，相应整效果保留为待生命周期所有者接入。
非数值宏保留原参数诊断，未猜成0或遗漏。
`UnappliedEquipmentEffect` 增加套装ID、档位和奖励模板ID；既有装备资格、武器资源及会话消费者继续通过原清单判断，
可明确定位套装缺口，而不是仅给虚构装备实例编号。

## 修改与验证

后续[攻击触发补接](equipment-set-attack-trigger-completion-20261013.md)复用公共事件编译、反伤/消耗及攻击宏；事件资格100/102，连同父效果常驻属性完整资格98/102。队伍选择、未知控制字段及2185仍有明确缺口，未部署，待集中测试。

- 新增 `Domain/EquipmentSetAttributes.cs`、`ClientEquipmentSetCatalog.cs`；更新装备公共生产者、计划来源撤销、未应用效果诊断及共用效果 Catalog。
- 共享装备事件入口的并行改动予以保留并接入套装；`PlayerAttributeMacroFactory` 新增2089/2123分支的一处可空性编译错误改为受前置资格保护的非空局部变量，没有改变该分支公式。
- 更新 `ClientSemanticFieldNames/ClientResourceImporter`，保持新导入、原子迁移和字段字典同一注册表。
- `ClientSemanticFieldTests` 的已有全字段夹具补齐本次套装来源，并补入其已引用但遗漏的装备等级来源。
- 原 `PlayerAttributeProducerIntegrationTests` 增加两件生效、同档重发、卸下到背包、无效实例、Buff保留、稀疏多档累积及未接通宏定位场景；没有新增检查任务。
- 资料迁移工具必要增量编译：`dotnet build src/tools/Impact.ClientData --no-restore`（带服务端依赖），0警告 / 0错误。
- 合并共享事件入口及可空性修复后，最终 `dotnet build src/server/Impact.Server --no-restore`，0警告 / 0错误；日志 `work/logs/20261013/equipment-sets-build.log`。
- 修改10个生产文件的 `server:reuse:check -- --files ... --database work/runtime/sqlite/impact_client_18_0_1_58.db` PASS，`semantic fields checked=True`。

未编译测试项目，未执行模块回归、联测、全量检查或压力/故障验证。新增夹具和真实换装/损坏恢复、
登录重建、套装与Buff合并、面板与战斗一致性、触发/周期缺口及商城定义来源校验均 **待集中测试**。
本次没有部署或重启服务，当前运行副本尚未包含此接入，实机未验收。

原始 MCP 输出及资料普查位于 `work/exports/18.0.1.58_21b311448cd9/equipment-sets-20261013/`；
轻量检查日志为 `work/logs/20261013/equipment-sets-reuse.log`。
