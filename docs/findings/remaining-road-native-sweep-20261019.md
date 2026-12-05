# 十一职业冒险之路原生学习与保存覆盖入口（2026-10-19）

本批仅新增 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.RemainingRoadSweep.cs`，入口为 `FiveServiceLiveProtocolTests.RemainingRoadSweep()`。未改 Program、Task、原有 SixProfessionBatch 或服务端。本记录是实现与待执行边界，没有构建、live、PG 操作或启停结果。

入口只打开既有 `remaining-professions-experts60` 持久身份 journal，核全部十一账号/角色后复用；不创建夹具、角色或新身份，不删除收尾。职业来自当前21类 Catalog 排除已覆盖前十类，不另配 mask。规划读取真实等级，调用当前 `AdventureRoadDefinition.Budget` 和 `ValidateSelection`，以当前格邻接和中心到各格的路径组成多个不超预算的合法连通配置。全部职业的“职业/位置”并集必须是630，不能把同位置跨职业去重，也不能同时学习630格。当前 C_Parameter337 原值75，85级角色的预算为26（含中心）；最终以实际持久等级和 Catalog 为准。

当前静态身份沿用规范 f6ca SQLite、game `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、PackageIndex `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。Road11字段 SHA `24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af`，Parameter3字段 SHA `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`；运行 plan.json 还保存 Level、Spell、Enchant 当前来源记录与 Catalog provenance。既有 provenance 的候选标签原样保留，不升级为官服公式。

每个配置在真实 owner 释放、前一代实际 Confirmed 后读取当前选择/库存/金币，对拟学习配置执行 Road `RequireLearnable/Project` 和完整永久属性投影。源码资格失败保留可定位原异常，不发原生学习、不计覆盖；中心 pending 效果仍明确保存，不能当效果通过。需要替换已有格时只复用 `Role.ApplyNativeAdventureRoad` 的真正 C5233 重置及 C56332 学习。当前与目标完全相同时，原 helper 不发输入；新入口另发同一公共 Learn 的完整旧集合幂等重放，取得实际 S52112，不为取证额外重置扣金。

一配置一原生会话，保留实际 next owner epoch、全部入站原帧、S2初始注册、S41655/S49406/S61419/S26144注册以及 S8825/角色状态/属性变化。原生学习成功后正常断线，复用 `WaitReleased/HasConfirmedArchiveRelease` 核准确 epoch 的实际 Confirmed，再读最终 PG selection 与真实重置金币。只有这些事实全部相符才记该配置及其位置并集通过。中途失败保留原帧、失败与释放结果，不把未发输入或无法退出的配置算通过，不强制清 owner。

已核现有库存和材料能力边界：当前公共 Road store 的学习消耗点数，重置消耗 C_Level 原值金币，没有物品材料；入口只通过现有 InventoryStore 读当前库存并用于完整属性投影。真实金币不足时输出缺口，不改余额、不写自建 PG 补料。若后续机制确需其他材料，应另复用既有 roster 准备或完整 GM grant 资格/提交入口，不增加直接 PG 捷径。

可用环境参数：

| 环境变量 | 含义 |
| --- | --- |
| `HXSY_REMAINING_ROAD_EVIDENCE` | 本批证据目录；默认 work/logs/当日/remaining-road-sweep-UTC时间 |
| `HXSY_REMAINING_ROAD_PROFESSION` | 逗号分隔中文职业名或既有稳定 journal key；省略时全部十一职业 |
| `HXSY_REMAINING_ROAD_CONFIG_START` | 每职业规划中的1起配置序号，1–81，默认1 |
| `HXSY_REMAINING_ROAD_CONFIG_COUNT` | 从起始序号取多少配置，1–81，默认81（覆盖实际全部配置） |
| `HXSY_REMAINING_ROAD_OBSERVE_MS` | 学习后原帧观察250–5000毫秒，默认750 |
| `HXSY_REMAINING_ROAD_PLAN_ONLY=1` | 只保存当前真实身份/级别规划，不连接原生服务、不学习 |

分批有意只声明所选职业/配置的并集覆盖，summary 同时列全域630、请求范围、Confirmed配置/位置及未覆盖。所有批次证据由根目标按真实 class/position 合并；单次过滤批次不宣布全域通过。

学习、注册与属性原帧不等于逐效果验收：攻击/受击/击杀事件、条件、治疗、护盾、移动、授予技能的可用性、伤害/属性数值及生命周期若未单独触发，均保持 `EffectsIndividuallyTriggered=false`。本入口不创造战斗目标或战斗输入，不发GM无敌/HP，不恢复旧选择；最终真实选择、库存、进度及所有原始证据保留，后续职业/Boss验证使用这些实际业务数据。

待集中执行：必要增量构建后先查看全十一规划，再按职业/配置批次进行真实原生学习；核精确 S52112、注册/属性帧及 Confirmed 后的最终选择和金币；合并已执行范围的职业/位置并集，所有失败保留原记录。逐效果战斗资格与三队Boss各至少两轮另验，不能用本入口学习成功替代。

2026-10-19 原生013批余额基线修正（源码已改，尚未执行修正后批次）：原件 `work/logs/20261019/remaining-road-other-ten-013/class-512-config-01-{before,native,confirmed,release-failure}.json` 记录战弓2974首次入场前金币0、Confirmed后10000000，重置费0；实际 selection、owner epoch 与 Confirmed 均相符，原验收仍因把入场前余额当作操作前余额而中止。该失败及已保存道路选择原样保留，不改写通过。

当前公共来源已只读核对：Game 的 `LocalServer.MapBridge.cs` 在 Map attach 前调用 `CharacterSessionInitialization.Initialize`，现代路径经 Archive 准备与同一新 owner 冷加载事务完成初始化；`StrengtheningStore.EnsureInitialGold` 仅在 `character_strengthening_initialization` 插入成功时经公共 `CharacterCurrencyStore.Credit` 入账，`ON CONFLICT DO NOTHING` 防止复跑重复发放。`StrengtheningConfiguration` 的当前建表默认值为10000000。此处仅确认现行开发初始化源码与原生批次的金额变化相符，未直接查询该角色初始化行，也不将固定10000000当作道路公式或验收补偿。

修正后的辅助入口分别保存 `GoldBeforeAdmission` 与 `ActualPreInputGold`。后者在该角色原生 Connect 和 Ready 完成后、任何道路输入前，从完整捕获中的原始 S57005 初始化币种向量及随后 S30580/key1 金币更新按原序取最新值，另写 `pre-input.json`，保留所用精确原帧、采集时刻与单独的 admission 后PG观察。重置余额守卫及 Confirmed 后余额等式均使用这一本次真实输入前基线；不能固定减去初始化金额、忽略差额或放宽余额相符门。原已提交的选择可经既有原生幂等学习分支复跑，是否通过仍待修正后真实批次验证。该次修正未构建、未执行live、未直接写PG或启停服务。
