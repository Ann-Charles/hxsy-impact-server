# 源神成长映射修复与真实持久账号验证（2026-10-18）

本批完成当前Impact成长表六轴、星级段和档位的核准，并修复旧映射的攻击/最大HP颠倒与已编队源神初始六轴缓存缺失。84项字段已同步物理SQL列名、字段字典、公共Catalog与导入证据；更新已发布至五服务。十个保留的真实账号及十种已拥有源神分别通过本轮成长同步、出生生命与自动实打核对，覆盖等级80/90/100、星级1..4。

002、003、005的原失败保留。005暴露的Gateway已退休输入观察循环按公共终态修复；最终运行检查为五服务Ready/认证通过、未决0、47项依赖匹配、Gateway四端口匹配。此次结果不追加旧Boss胜场，也不把旧战斗数值当作正确成长基线的重测。

## 当前样本与确认范围

同版解析器、六个getter、星级属性和中文UI消费的地址/原序号见[成长研究](../research/impact/eidolon-growth-mapping-20261018.md)。本轮遵守远程优先MCP：`192.168.1.9:13336`的预检、模块、base与完整输入哈希核对通过，同批读取没有切换端点、重启IDA或修改IDB。

| 身份 | SHA-256 |
| --- | --- |
| game.bin，base `0x140000000` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997` |
| C_Partner.ini，178行/137列 | `f61900332c461dd0871d199da8dac43366638a8106dc1b92319479e5a36e2905` |
| C_PartnerGrow.ini，150行/61列 | `95b5d3456ee91e0bf056a083da8dc7c6edcb21d700de112582d432251cee602c` |

轴序0..5是攻击、暴击、速度、最大HP、防御、闪避。星1..4读取Partner原12..35的四组六轴grade；等级key选Grow行；grade1..10直接选该轴十档中的一项：

```text
Partner原列 = 12 + (star - 1) * 6 + axis
Grow原列    = 1 + axis * 10 + grade
```

SQL的`dodge`与业务值`Evasion`均指闪避。当前全部Partner选择器原值是2..10；这不否定Grow中档1存在，也不把档位当成星级。当前静态Catalog支持等级1..150、星1..4；公共生物战斗仍限定等级1..100。

这里只确认表基线。客户端普通非银行槽的最终getter读取S2962缓存，另有显示路径按主人等级限制Grow查询；完整最终攻击/HP还存在运行附加值、百分比、平值及分支。当前服务端按真实持久等级选成长基线，再接既有公共战斗工厂；它不因此成为完整官服最终公式。

## 字段、实现与必要检查

`ClientEidolonGrowthFieldEvidence`以当前game/index/两表SHA精确绑定84项语义：Partner的24个`star_{1..4}_{axis}_grade_raw`与Grow的60个`{axis}_grade_{1..10}_raw`。原键、原序号、来源、原文及未知字段保留；没有扩大确认其他模型、技能或养成字段。

规范SQLite为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。沿原`Impact.ClientData semantic-names`入口仅迁移两表，第一次84项、第二次0项。`static-before.json`与`static-after.json`核对来源哈希、行数、原键、原序号值及载荷未变；84项实际列和字典证据一致。前后原值/身份指纹分别保持：

- Partner：`b2b2fbabc15ae6c0c47da27b4568c684b6a8e152eed54687777853fc251171fd`。
- Grow：`f8d9bc1de292874ebb2b2918871ac403c1fa055672dacb61d97603d6d12d68d2`。

`ClientEidolonGrowthCatalog`返回六个具名值、grade、原Partner/Grow列号与两表SHA，缺行/非法档位/样本不符直接给诊断；没有单源神例外或数值回退。`GetCombatAppearance`修正攻击/HP，并由原公共生物工厂接入其余轴。Game沿同一owner入场快照，在S62569建槽后发布等级key0、星级key22、攻击5、暴击6、速度7、最大HP4、防御8、闪避9，共八个成长S2962；原待机属性3另计。Map安装六轴日志只作为准备值，真实Finalize和出生另核。

| 必要检查 | 实际结果与本地产物 |
| --- | --- |
| 五服务方案增量构建 | 24.63秒，0警告/0错误；`work/tmp/eidolon-growth-services-build.log` |
| 真实账号专用入口构建 | 初次11.50秒；失败清理改进后23.62秒；正常迁图读取属性修正后8.49秒，均0警告/0错误；分别见`*-wire-build.log`、`*-wire-repro-build.log`、`*-wire-transfer-build-002.log` |
| Gateway故障窄修构建 | 1.41秒，0警告/0错误；`work/tmp/eidolon-growth-routing-build.log` |
| 修改生产文件复用检查 | 11文件PASS；`work/tmp/eidolon-growth-reuse-files-002.log` |
| 规范库语义字段检查 | PASS；`work/tmp/eidolon-growth-reuse-database.log`，该次0源码文件，不能代替上行 |
| 迁移与幂等 | 84→0；`work/tmp/eidolon-growth-field-migration.log`、`*-field-idempotent.log` |

首次源码检查使用错误的Importer路径被拒，原`eidolon-growth-reuse-files.log`保留；迁图读取器首次构建因嵌套Role的private map访问失败，原`eidolon-growth-wire-transfer-build.log`保留，随后通过公共只读`NativeMap`修正。没有运行全量测试或另造测试schema。

## 真实账号与逐项结果

入口为`server:eidolon:growth:wire`/`--live-eidolon-growth`。直接复用`four-profession-party-right60`及`six-profession-party-experts60`两个忽略日志中原有真实账号，账号5526..5535、角色2958..2967、原各职业及装备继续保留。没有创建夹具、删号、删除库存、清owner或伪造回执。

为覆盖不同星级，2959原拥有源神保留提升到90级/星2，2960到100级/星3，2961到100级/星4；其余仍80级/星1。设置仅由既有Offline事务在当前owner为空、准确epoch的Archive ReleaseOwner已Confirmed、无源神active/pending时执行，锁定真实Owned行，只升不降。三个`progression-setup-*.json`保存前后值；这些是授权的开发进度设置，不是自然升级/升星消费验收，提升结果没有回滚。

表内六轴及grade顺序均为攻击/暴击/速度/最大HP/防御/闪避。每个出生的HP与最大HP都等于第四轴；八项S2962均逐值匹配。直接伤害仅来自准确源神actor与合法技能，所有其他直接伤害为0；S53742目标生命变化与之逐点相等，S45144额外HP变化为0。

| 角色 / Partner | 等级 / 星 | 六轴grade | 六轴实际基线 | 直接伤害 / 目标HP增量 | 释放epoch | 成功批次 |
| --- | --- | --- | --- | --- | --- | --- |
| 2958 / 2 | 80 / 1 | 5/2/3/2/4/2 | 131654 / 3215 / 4823 / 64565 / 13583 / 3215 | 43010 / -43010 | 28 | 001 |
| 2959 / 3 | 90 / 2 | 2/6/3/6/3/2 | 134755 / 9756 / 6098 / 102998 / 15854 / 4065 | 56683 / -56683 | 24 | 002 |
| 2960 / 4 | 100 / 3 | 7/5/7/5/6/4 | 224923 / 10532 / 13541 / 120480 / 24448 / 10030 | 61756 / -61756 | 25 | 002 |
| 2961 / 5 | 100 / 4 | 5/8/6/7/6/8 | 205364 / 15045 / 12036 / 133658 / 24448 / 20060 | 72779 / -72779 | 25 | 002 |
| 2962 / 6 | 80 / 1 | 4/2/2/3/4/3 | 125385 / 3215 / 3215 / 68789 / 13583 / 4823 | 38721 / -38721 | 49 | 004 |
| 2963 / 7 | 80 / 1 | 2/2/2/5/4/3 | 106577 / 3215 / 3215 / 77237 / 13583 / 4823 | 33797 / -33797 | 45 | 006 |
| 2964 / 103 | 80 / 1 | 3/5/3/2/3/2 | 119116 / 6752 / 4823 / 64565 / 12539 / 3215 | 43048 / -43048 | 25 | 007 |
| 2965 / 106 | 80 / 1 | 5/3/3/2/3/2 | 131654 / 4823 / 4823 / 64565 / 12539 / 3215 | 37391 / -37391 | 29 | 007 |
| 2966 / 109 | 80 / 1 | 5/3/3/2/2/3 | 131654 / 4823 / 4823 / 64565 / 11494 / 4823 | 43670 / -43670 | 34 | 007 |
| 2967 / 112 | 80 / 1 | 3/5/3/2/2/3 | 119116 / 6752 / 4823 / 64565 / 11494 / 4823 | 50014 / -50014 | 27 | 007 |

以上是十个不同源神的横向样本，不是同一源神全部四星的纵向消费实验。本轮真实选择器覆盖档2..8；档9/10有当前表和getter索引证据，但没有本批真实账号样本，档1也没有被当前178行Partner选择。所有目标初始HP为1999999999，各最终HP由表内负增量准确得出。每个成功案例均核真正拥有/编队、出生owner/level/model/HP、实际伤害、收起及正常退出；前后Owned/Level/Star/Guardians/Team相同。007的四个账号经正常GM从3迁到1251，核对新owner恰好+1并重新读取完整八属性，最终地图进度保留；没有直接改PG位置或忽略旧代次。

001/004/006/007的`complete.json`为各自完整PASS；002只完成前三角色，整个文件仍`Passed=false`，不能把它改为整批成功。最终派生审计`work/logs/20261018/eidolon-growth-audit/summary.json`只聚合明确成功成员，逐项独立复核十个不同账号、全部缓存/出生/伤害账/前后拥有与释放；`raw-files.json`保存原始文件SHA与字节数，原帧未改。

## 原失败、公共修复与恢复边界

1. **002/2962目标出生超时。** 等级、星级、六轴同步和68789出生HP通过；GM确已返回S003目标`0xC0000353`，观察没有取得该目标出生，不能说创建未执行。正常退出epoch47已Confirmed。003重连实际地图1251，按原证据精确清目标被公共“当前可见敌对实例”门拒绝，epoch48仍正常释放；没有绕过可见/代次门。004在实际1251原地重放通过。原002缺包与场景变化的完整因果未闭合，没有把它归因为成长数值或宣称AOI修复。
2. **005/2963自动伤害与共享Gateway故障。** 八属性、77237出生HP、目标`0xC0000355`可见均通过，但45秒内直接伤害和HP变化均0；后续killtarget取消。角色epoch44正常Confirmed释放，Gateway却Degraded/未决1，其余四服务Ready/未决0。同批Map stderr记录`MapRouteInput`根`5f144379322c4dcf99e61fcda5429d58`在`FindRoute`拒绝；该条未单独携带character/binding，因此根号本身不是完整角色关联证据，也不是宠物“攻击通过”。当时立即停止2964..2967依赖验证。
3. **公共终态遗漏。** Map `ResolveInput`在原请求结束、同binding已退休时返回`Finalized=true/Unresolved=0`及最终接收prefix；Gateway `ResolveMapInputAsync`原来只消费Accepted/Rejected，遗漏该终态而持续等待。修复保留binding、原ReceiveSequence及prefix单调/不超过收到前缀的校验，仅允许终结这个观察，不标记该输入执行成功；随后`CloseMapZoneAsync`仍必须核准确prefix、非entry的RetirementCompletion并执行`binding.RequireCompletion`。没有伪造Accepted、持久成功或伤害，也没有按角色/技能加例外。
4. **按授权恢复原故障实例。** 正常down使Map/Game/Login按原根停止，均`forced=false`；Gateway正常drain未完成，原错误和日志留存。复用已有只读取证核十角色当前epoch真实Confirmed、owner为空、saved=confirmed后，按“后续全部授权”及PID/启动时间/实例/主DLL哈希精确保护，仅异常终止Gateway PID9952、实例`fadf85f3-faf2-48b5-98f7-eb806b4882c9`，启动UTC ticks `639278907768270313`。既有`recover-crashed gateway`保存异常退休，**不是正常停服成功**；Archive随后最后正常停止。脚本及计划在`work/tmp/eidolon-growth-routing-recover.ps1`、`*-retirement-plan.json`，没有改owner或业务回执。脚本首次因管理状态已从Draining转RecoveryRequired而保护拒绝，原`*-recovery.log`保留；核对新状态后第二次才执行。
5. **修后真实重放。** 完整依赖发布后006/2963在1251通过，007四账号正常迁图及战斗均通过，最终五服务未决0。它们不回填005伤害或002出生为成功；没有主动强造已退休输入的全部竞态组合。旧临时目标没有取得killtarget销毁回执；随后旧Map已正常停止，临时内存场景随实例终止，不属于删账号或库存收尾。

## 发布与最终状态

最初发布前inspect显示旧五进程已经退出，但原正常停服未解决；既有`recover-crashed all`只退休已退出旧登记，记录`crashRetired=true/safelyStopped=false`。本批没有把该历史状态写成正常排空。之后按已有完整构建、pin刷新、完整依赖复制、启动和健康核对执行，原`eidolon-growth-pre-fleet.json`及`*-crash-retirement.log`保留。

005后第二次只必要增量编译GatewayHost，复用其它有效构建，正常停止与单Gateway异常恢复如上；`eidolon-growth-routing-pins.log`、`*-deploy.log`、`*-up.log`保留完整发布结果。最终2026-10-18 11:52（北京时间）核对：

- 五个所选服务Running、Ready、Authenticated，全部`UnresolvedOperations=0`；47个实际Impact依赖DLL与各自构建匹配，6545/6546/6547/6548均由所选Gateway监听。见`work/tmp/eidolon-growth-final-{fleet,dependency-hashes,ports}.json`及`*-fleet-check.log`。
- 已有十角色专项只读入口再次核得10/10当前代次真实Confirmed、owner为空、租约0、Archive saved=confirmed。见`work/tmp/eidolon-growth-final-owners.json`；非全库巡检或额外备份。
- 最终源码/生效运行与专用协议验证已完成；图形客户端页面没有启动验收。服务启动期间的GameConfigurationRead保留诊断与环境NPC未资格效果不能据Ready写成全局零诊断。

## 验收边界与正文同步

已验：当前两表六轴/四星段/十档索引及84字段语义，公共Catalog/攻击HP修正，原生等级+星级+六轴缓存，十保留账号各自准确出生与至少一段合法源神直接正伤及HP账，正常收起/释放与保留进度，指定修后地图迁移、运行身份/依赖/健康。

未验：全部178源神/150等级的实际战斗、同一源神四星纵向变化、自然升星/升级消耗、全部30招、暴击/速度/防御/闪避实效的独立定量隔离、完整额外养成与守护/装备修饰、官服最终公式、等级大于100战斗、图形UI、同账号跨角色占用竞争、所有已退休输入竞态以及新成长基线下两队Boss重复稳定性。以前的[十职业Boss验收](ten-profession-eidolon-boss-20261018.md)与22次自然胜利仍属于其原构建和旧数值，不能自动覆盖本次修改。

在用正文同步至[源神模块](../../modules/eidolon.md)、[协议](../../protocols/eidolon-requests.md)、[字段查询](../../project/client-data-query-schema.md)与[模块状态](../../project/status.md)。改前完整正文保存在`docs/history/snapshots/20261018/eidolon-growth-mapping/`，manifest保留原字节/SHA。原始MCP/静态指纹在`work/exports/18.0.1.58_21b311448cd9/eidolon-growth-20261018/`，真实帧按001..007批次原位保留；凭据和本机配置继续在忽略文件中。
