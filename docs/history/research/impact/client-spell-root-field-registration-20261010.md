# 当前技能根效果字段证据登记

日期：2026-10-10。仅维护当前规范库 C_Spell.ini 原64/65两条字段字典及重建导入证据。

## 已确认与待验证

复用“角色技能、buff、战斗修复主负责人”的当前 MCP 证据，见
[根效果概率、持续时间与当前列映射](../../implementation/combat/all-profession-skill-combat-repair-20261010.md#根效果概率持续时间与当前列映射10日追加)。
本模块未新增 IDA 查询或修改技能业务代码。

| 原始列（从1开始） | 保留的 SQL 列 | meaning_status | 登记结论 |
| --- | --- | --- | --- |
| 64 | field_064 | unverified | 当前读取器确认为 BYTE+560；运行概率及 signed 比较仍待 Impact 证据，仅有 V15 候选 |
| 65 | field_065 | confirmed | 当前 DWORD+564；正值经 tooltip token49 乘0.1并以 %.1f 显示，时间单位为十分之一秒 |

第64列的 unverified 指运行语义尚未确认，evidence 明确区分“布局已确认”和“概率语义待验证”，
不增加新的状态枚举，也不把布局证明升级为概率公式证明。
第65列的负值、永久状态、直接命令等运行含义仍待验证，不能由 tooltip 的正值映射推断。
原值，包括空串和 -2，均保持原样，不转换、过滤或截断。

来源与地址只适用于以下当前样本：

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Spell.ini SHA-256：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
- V.16、87 列、18,135 条，资源哈希 `4de60e7808a82c91`；规范库 source_id=107。
- 模块 game.bin，base=`0x140000000`，证据通过 MCP13336 取得。
- 读取器 `0x1411EC750`：原64调用 `0x1411EE364..0x1411EE36E` / `0x1411E55C0` 写 BYTE+560；
  原65调用 `0x1411EE373..0x1411EE37D` / `0x1411E5680` 写 DWORD+564。
- Tooltip `0x14079EDF0`：token49分支 `0x1407A0522` 读取+564，
  `0x14079FD65` 从 `0x14144AD64` 加载单精度0.1，`0x1407A0530` 执行乘法后显示 `%.1f`。
- 当前 T_Spell_cn 的52333效果说明使用 `#49#` 秒，C_Spell 原65=50映射为5.0秒。
- 原件目录：`work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`；
  `spell-root-window.json`、`spell-root-consumers.json`、`spell-duration-tooltip.json`、`spell-duration-unit.json`。

## 实现及定向验证

`ClientSpellRootFieldEvidence` 按完整 game/index/source SHA 限定证据，原列零基序号63/64分别返回状态和证据。
`ClientResourceImporter` 在重建时保留两条登记，其他样本不自动套用这些地址或单位证明。
已有技能资格字典刷新不包含这两列，因而不会误把原64改成 confirmed。

`RefreshSpellRootFieldEvidence` 校验 schema5、源表版本/资源哈希/行列数及归档 BLOB 的 SHA，
使用 BEGIN IMMEDIATE，精确定位 source_id、原列号、SQL 表名和列名，预期恰好两条。
任何身份、映射或锁错误即结束；事务失败回滚整批，不再次启动更新。
Microsoft.Data.Sqlite 的零超时表示无限等待，本入口采用一秒锁超时；没有应用层重试循环。
保留 data_spell.field_064/065、原数据、client_id/client_key、自增ID和其他字典；不写业务库。

CLI入口：

```powershell
dotnet work/build/client-spell-root-evidence-20261010/Impact.ClientData/bin/Debug/net8.0/Impact.ClientData.dll spell-root-evidence work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9_all-data-20261008
```

直接使用 CLI 前先协调写窗口并制作一致 SQLite 备份；本次实际执行使用下述辅助入口将备份和读回一起完成。
私有工具与定向项目编译0警告/0错误，测试只针对这两列：

- 重建语义登记、BYTE布局与概率未确认状态分离、正值时长证据和负值边界。
- 更新恰好两条，私有资料库内所有源行/原文字节/ID/自增序列不变，以及重复刷新。
- 第二条映射失败时整批回滚、源BLOB篡改拒绝、客户端哈希隔离。
- 持有并发 BEGIN IMMEDIATE 时，在有限超时内报 SQLite 锁冲突，不重启更新。

测试原件与项目：`work/tmp/spell-root-evidence-directed-20261010/`。
日志：`work/tmp/client-spell-root-directed-build.log`、`client-spell-root-directed.log`。
测试数据库仅在 `work/runtime/sqlite/tests/spell-root-*/`，未执行全量检查或历史审计。

## 规范库写入

总负责人已确认窄写窗口：先保存一致 SQLite BackupDatabase 快照，再事务更新两条字典并读回原读取器。
实际执行命令：

```powershell
dotnet work/build/client-spell-root-directed-20261010/SpellRootEvidenceDirected/bin/Debug/net8.0/SpellRootEvidenceDirected.dll --apply
```

窗口已完成并释放；source_id=107，仅 dictionary_id=3254/3255 的状态/证据发生预期变化。
一致备份：`work/runtime/sqlite/backups/impact_client_18_0_1_58.spell-root-20261009193112854-86006965.db`，
文件名时间使用 UTC，SHA-256：
`a1a85224f80d2edb4caf3ca8f5e8612de18f0cb9c6202594bc00f58b347f13f5`。
写前/后目标源表、归档、原键/自增ID、相关序列、列定义与代表性正/负值记录摘要一致：
`AD86A772AA0BD1B32204F7D6E4E7C716AC7787DDEB5DDB3D7E252F710861B7FE`。
同源其他85条字段字典不变。ClientResourceCatalog 读回52333/52334/52335的87字段及原64/65值正常；
原65的 -2 未改写，相关运行含义没有借本次登记确认为当前规则。
实际命令与验证结果见 `work/tmp/client-spell-root-evidence-applied-20261010.log`。
本次不全量重导，不修改技能业务、运行游戏或服务进程。

## 2026-10-11：根效果引用及执行字段语义同步

用户指出已消费的原63仍为`field_063`，属于确认后遗漏物理列/字典同步。
现扩充当前样本绑定的证据、`ClientSemanticFieldNames`、新导入布局及原子迁移，
同时补齐已有当前证据的动作、基础冷却、基础距离和两项公式系数：

| 原列 | 当前物理SQL列 | 范围 |
| ---: | --- | --- |
| 4 | skill_action_id_raw | 模型动作选择输入，不是武器模型或动画文件序号 |
| 38 | base_cooldown_tenths_raw | 基础值；单位0.1秒，最终冷却另有修正 |
| 40 | base_max_cast_distance_raw | 基础最大施放距离，不是范围伤害半径 |
| 56 | attack_coefficient_percent_raw | 乘实际攻击输入，按100缩放 |
| 59 | formula_coefficient_percent_raw | 乘选定SpellFormula记录+4，按100缩放 |
| 63 | root_effect_ids_raw | 分号分隔C_Enchant根效果ID向量，不是宏ID或展开后的Buff全集 |

全部为`meaning_status=confirmed`，原序号/原文/来源保留；原41、原64仍`unverified`。
原65此前已命名为`effect_duration_tenths_raw`，原75为`spell_group_key_raw`，不是本次新增。
根字段专用刷新现在覆盖原63/64/65三条，并同事务改名根引用与正值时长；概率字段不改名。

证据沿用同样本的当前动作通知/KFM消费、CoolDownInfo@0x140C42DD0（+400×0.1）、
两actor距离1404EBCF1→1404EBEBB→1403C1950，以及伤害输入1407B0240的实际汇编。
本轮MCP13336检查并断言`game.bin`完整哈希成功；parser1411EC750原63按';'切分，
非零整数存到definition+536向量，原件`work/exports/skill-field-names-20261011/current-field-consumers-scoped-v2.json`。
第一次完整输出被MCP裁剪，之后限定范围；一次脚本索引异常的失败原件保留，不用失败输出作证据。
当前客户端、packageindex与源SHA-256仍为本页上文同一组，没有借V15布局命名这些字段。

规范库写前在线备份`work/runtime/sqlite/backups/impact-client-skill-fields-20261011-170837.db`，
quick_check=ok；公共工具仅对C_Spell执行`semantic-names`，本次恰好改名6列。
全部18,135条技能的id/client_key/client_id/source_row/87个原字段前后摘要一致：
`082ac2fbbd251a3f42333fb3e0e66aad325c468f5a34fed2aae739ef2644d655`；
source_payloads原BLOB哈希仍`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
52336读回为动作2364、基础冷却40、基础距离20、两系数160/160、根120685。

Catalog仍经字典选择具名SQL列并重建原始顺序；目标技能消费者改用已登记的具名索引常量，
转换成typed定义。战斗不按字符串查字段，也不读取数据库或原始字段宏。
这次是资料命名与消费表达修正，技能数值未改；兼容已有字典读取链，无需重启正在运行的服务。

编译0警告/0错误，5组定向通过（迁移、职业学习、公式选择、火技能TCP与冰技能多段TCP）；
专用根刷新补充后单独重验通过。测试覆盖旧列改名/新导入布局/幂等不改写/后续冲突整批回滚/
来源不符拒绝/原始顺序与typed攻防输入保持。4个修改生产文件与规范库reuse通过。
日志`work/logs/20261011/skill-field-{build4,apply,readback,final5,root-refresh-test,reuse}.log`，
定向入口`server:skill-fields:check`。没有全量检查、重导整个资源库、运行重启或提交推送。

## 2026-10-11：全87列复核与整批语义迁移

续用户要求，技能表全部87列重新对齐当前解析器和消费者，完整矩阵与缺口见
[全87列复核](../../implementation/combat/skill-generic-executor-field-map-20261010.md#2026-10-11全87列复核)。
该整批完成时28列confirmed、58列unverified、1列source_key；前一批14个确认字段继续保留，
本批新增14列如下。准备动作原3列包含同批采集模块的当前线索，并另经本模块MCP复核。

| 原列 | 新物理SQL名称 |
| ---: | --- |
| 3 | cast_preparation_action_id_raw |
| 7 | cast_preparation_visual_raw |
| 27 | name_raw |
| 28 | name_color_code_raw |
| 33 | target_mode_raw |
| 37 | cast_warning_base_tenths_raw |
| 39 | area_shape_mode_raw |
| 41 | area_shape_extent_raw |
| 55 | element_code_raw |
| 77 | description_raw |
| 78 | effect_description_raw |
| 85 | cast_warning_visual_raw |
| 86 | cast_warning_offset_tenths_raw |
| 87 | tooltip_tier_code_raw |

本次实际通过Impact MCP13336继续读取解析器、目标派发、提示框、预警几何、资源键编码与准备动作。
身份仍为页首Impact `.58` game/index/source完整SHA；地址与原件目录列于完整矩阵。
原41是形状尺寸：当前模式16会按角度换算，不能全表叫AOE半径；原87选择三档提示标签，
不表示伤害段数。原55的0..6枚举读清，代码7尚无此消费者的标签证据。

`ClientSpellFieldEvidence`统一新导入及既有库的87条证据/缺口，
`ClientSemanticFieldNames.RefreshSources(...,["C_Spell.ini"])`同事务校验全部映射、更新字典与DDL。
所有确认列均为真实列名，不是查询别名；原序号与源BLOB保留。
两张技能Catalog、Variables Catalog、场景和怪物的直接读取同步具名索引及
`AreaShapeMode`/`AreaShapeExtent`属性；伤害、选敌与动作时间线数值策略未因命名改变。

规范库迁移日志为`work/logs/20261011/skill-remaining-apply{,2}.log`：先13列，再原3列1项，
重复执行0项，数据库LastWriteTime不变。备份为
`work/runtime/sqlite/backups/impact-client-spell-full-fields-20261011-173245.db`。
按原字段顺序逐行编码`id/client_key/client_id/source_row`及87个值，以UTF-8 JSON紧凑数组加LF计算摘要，
前后18,135条记录均为`7ff4695c38ec52b91268676daaf94875b12237bb4f01152af927272ee318d1fb`；
源BLOB前后均为`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
此摘要格式与前一批不同，不能把两种编码方式的摘要直接比较。

编译0警告/0错误；8个直接相关定向组通过，覆盖整批命名/原数组保持/新导入布局/
样本不符拒绝/重复迁移不改写/字段字典冲突拒绝/最后一列物理DDL冲突时前序DDL和元数据整批回滚，
以及职业学习、公式选择、火技能TCP、冰技能多段TCP、怪物AI动作与Fury资料消费者。
准备动作并入后重验字段迁移与公共语义迁移，最终物理冲突场景再次通过。
12个本模块修改服务端文件及规范库`server:reuse:check --database`通过；资料工具显示表头同步编译。
定向入口`server:skill-fields:check`现登记8组，dry-run确认调用正确；本轮复用已有构建目录按组执行，
没有重跑全量、重导库、重启运行服或提交推送。
日志见`work/logs/20261011/skill-remaining-{before,after}.json`、
`skill-remaining-{build-final,tests1,tests-direct,tests-atomic-final,repeat,reuse2,task-dry2}.log`。

## 2026-10-11：原79列死亡应对提示续追

用户提供原79列“請閃避技能／穿戴对应属性身體裝備”的截图后，继续通过当前Impact MCP13336追实际显示入口。
`140410640`转发提示类型与技能ID给`ReviveMenuUI`内部事件1059；`140629BF0`派发到`1406298A0`，
type0通过已资格的Spell目录虚槽+832读取string+696，显示到复活窗口`/Background/Embed/InfoBG/content`。
这是死亡后的应对建议，已确认入口不属于Boss施法前提醒；无Boss类型过滤。完整样本、VA/RVA与证据原件见
[原79列消费链](../../implementation/combat/skill-generic-executor-field-map-20261010.md#2026-10-11原79列死亡应对提示)。

统一注册`death_hint_text_raw`并更新`ClientSpellFieldEvidence`，因此既有库真实SQL列、全部87条字段字典、
新导入布局和`ClientResourceCatalog`原顺序读取同时生效。只确认文本用途，没有把内部事件号1059当成网络消息号，
也未在本批新增死亡提示网络发送或Boss施法广播。

规范库实际改名1项，现为29列confirmed、57列unverified、1列source_key；原79非空2,751条。
前后18,135条记录摘要仍为`7ff4695c38ec52b91268676daaf94875b12237bb4f01152af927272ee318d1fb`，
原文、原始字段顺序和ID均不变。重复迁移0项且文件时间不变。
编译0警告/0错误，整批字段迁移/Catalog及公共语义迁移两个直接定向组通过，包含新导入、旧匿名列兼容、
实际DDL整批回滚及证据不越界断言；对应服务端文件及规范库reuse通过。没有运行重启或全量检查。
日志`work/logs/20261011/skill-warning79-{before,after}.json`及
`skill-warning79-{ida-check,build-final,tools-build,tests,apply,repeat,reuse-final}.log`。

## 2026-10-11：剩余57列四组优先续追与5列迁移

本轮当前Impact实际消费者确认原32特殊执行分支及80..83四个上下文参数，
注册真实列`special_execution_selector_raw`、`special_parameter_0_raw`至`special_parameter_3_raw`。
详细范围几何、当前参数消费者、三种getter区别及V15参考链见
[优先续追证据](../../implementation/combat/skill-generic-executor-field-map-20261010.md#2026-10-11剩余57列优先续追)。

当前源码、字段字典、导入／原子迁移、Variables Catalog和定向验证一起同步；
规范库改名5项，目前34 confirmed、52 unverified、1 source_key。
不是给全部参数冠以Buff ID／技能ID／MP：相同key随selector、weapon mask或kind切换作用，
整数向量还保留顺序／零槽，原字符串在native另一map中保留。
范围局部参数仍有kind19复用，V15暴击／关联条件未找到当前合格消费者，不据此强行改名。

备份`work/runtime/sqlite/backups/impact-client-spell-priority57-20261011-before.db`。
前后18,135条原记录摘要保持`7ff4695c38ec52b91268676daaf94875b12237bb4f01152af927272ee318d1fb`，
源BLOB保持本页C_Spell完整SHA；重复迁移0项且LastWriteTimeUtc不变。
独立构建0警告/错误，当前字段迁移、公共语义迁移及完整当前Fury资料三个直接组通过；
两个修改服务端文件与规范库reuse通过。未重启运行服、全量检查或提交推送。

13336初始检查／读取成功并核对game.bin完整哈希，随后新查询握手超时；
已通知用户并停止依赖此端点的新分析，没有绕过MCP。
独立13338握手／ZoneServer完整哈希通过，补充V15参考，不混用样本证据。
日志`work/logs/20261011/skill-priority57-{before,after}.json`及
`skill-priority57-{ida-check,v15-check,build,tools-build,tests,apply,repeat,reuse}.log`。

## 2026-10-11：MCP恢复后6列表现字段迁移

恢复13336并核对当前game.bin完整哈希后，确认原16源挂点、17表现速度、22目标挂点、43路径重复间距、44动作保持时长、45动作保持ID。真实SQL名及实际消费链见[续追依据](../../implementation/combat/skill-generic-executor-field-map-20261010.md#2026-10-11-mcp恢复后的弹道与动作保持续追)。

`ClientSpellFieldEvidence`登记当前样本绑定的六个语义名，现有`ClientSemanticFieldNames`、新导入、字段字典与`ClientResourceCatalog`复用其统一布局。定向迁移验证扩展到全部40个确认字段，检查真实DDL、导入、原始数组及战斗投影不变；未知46列继续保留原序号与可定位缺口。没有增加并行静态资料副本或按技能ID例外，没有调整战斗伤害调度。

规范库`C_Spell.ini`范围迁移6项；当前40 confirmed、46 unverified、1 source_key。迁移前备份`work/runtime/sqlite/backups/impact-client-spell-priority52-20261011-before.db`；前后18,135条记录原ID/顺序/字段值摘要同为`7ff4695c38ec52b91268676daaf94875b12237bb4f01152af927272ee318d1fb`，归档BLOB仍为本页C_Spell完整SHA。全87列表名/状态与文档矩阵一致。

构建0警告/错误，两个直接组通过：当前技能字段迁移/原子回滚、公共语义迁移/字节幂等。本次1个修改服务端文件及规范库reuse通过，指定C#格式核对通过。构建期间战斗模块并行改动补齐原缺失的`ReadCommittedSpellGroupRate`；本任务短暂补入的同名函数已移除，保留该模块现有实现，无额外战斗行为变更。未重启运行服、未运行全量检查或提交推送。

日志`work/logs/20261011/skill-priority52-{before,after}.json`以及`skill-priority52-{build,tools-build,apply,tests,reuse,repeat}.log`。此次范围只确认字段及同步资料，不宣告对应动作、射线或整职业技能已在服务端接通。

本批重复迁移确认0项且数据库LastWriteTimeUtc不变；规范库无WAL/SHM/journal残留。
