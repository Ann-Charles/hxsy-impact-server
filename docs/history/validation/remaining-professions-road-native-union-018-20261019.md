# 余下十一职业道路630位置原生学习保存与独立审计（2026-10-19）

本报告只验收余下十一真实职业的合法道路配置、原生学习/必要重置、实际金币及正常释放后的选择保存。汇总018包含34配置、630个职业/位置组合（含11自动中心）；全部配置的原生响应、最终选择、真实余额、准确owner epoch与当次记录的Archive Confirmed相符。各道路效果逐项触发、职业全部技能/专精、装备/源神与三队机制Boss均未由本报告验收。当前运行仍为[node014五服务](../deployments/remaining-professions-public-node014-20261019.md)；017使用harness015，文档与只读审计不触发服务器构建或更新。

## 原件与合并范围

完整原件仍保留在 `work/logs/20261019/`，没有覆盖、删除或把失败改写为通过。

| 原始批次 | 接受配置 | 职业/位置并集 | 纳入范围 |
| --- | ---: | ---: | --- |
| `remaining-road-knuckle-011` | 3 | 57 | 拳刃全部三配置 |
| `remaining-road-other-ten-013` | 6 | 114 | 仅双枪、火炮各三配置；战弓首次基线失败排除 |
| `remaining-road-eight-017` | 25 | 459 | 战弓及其余七职业全部配置，含战弓真实精确重放 |
| `remaining-road-union-018` | 34 | 630 | 按准确class/position及配置合并，不跨职业合并同一个位置号 |

独立规划原件为 `remaining-road-plan-001/plan.json`；汇总原件为 `remaining-road-union-018/summary.json`，SHA-256为 `29b29cfc5a11b7c9e5ea085ed4ed4c3e559bff0044c0ec199b6b800a0bab16c2`。每配置对照同批 `class-<mask>-config-<序号>-{before,admission,native,confirmed,frames}.json`；017另有 `pre-input.json`。这34行恰好等于规划001的全部配置，没有重复、漏项或未入场记录混入。

| 职业 | mask | 保留角色 | 配置数 | 位置数 | 各次Confirmed epoch | 最后AssetVersion |
| --- | ---: | ---: | ---: | ---: | --- | ---: |
| 双枪 | 16 | 2971 | 3 | 57 | 3/4/5 | 163 |
| 火炮 | 32 | 2972 | 3 | 57 | 3/4/5 | 156 |
| 拳刃 | 256 | 2973 | 3 | 57 | 7/8/9 | 181 |
| 战弓 | 512 | 2974 | 3 | 60 | 2/3/4 | 149 |
| 太刀 | 1024 | 2975 | 3 | 57 | 1/2/3 | 146 |
| 手里剑 | 8192 | 2976 | 3 | 57 | 1/2/3 | 143 |
| 撼魂弦 | 32768 | 2977 | 4 | 60 | 1/2/3/4 | 180 |
| 幻龙偶 | 65536 | 2978 | 3 | 54 | 1/2/3 | 138 |
| 升龙棍 | 262144 | 2979 | 3 | 57 | 3/4/5 | 155 |
| 星天球 | 524288 | 2980 | 3 | 57 | 1/2/3 | 145 |
| 源核炮 | 1048576 | 2981 | 3 | 57 | 2/3/4 | 149 |

原件中十一职业分别属于11个不同账号和11个不同角色；复用 `remaining-professions-experts60` 的既有真实身份。表中版本是相应批次正常释放后的历史快照，不代表后续其它批次运行后角色的即时状态。没有创建夹具、清owner、伪造回执、恢复旧选择或删除收尾，实际库存、金币、最终选择与进度保留。

## 当前静态来源与合法配置

只读规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。独审先核source_tables/source_layouts/field_dictionary，再按原始client_key复核：11职业对应C_AdventureRoad的99原始行与规划位置逐项一致；配置皆含中心40、仅取当前非空位置、四邻连通且不超过实际85级预算26。630是分批合法选择的职业/位置并集，不是同时装配630节点或发出630次独立Learn。

game SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；PackageIndex SHA-256：`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。dataset、规划、各批规划及汇总身份一致；以下五表布局与来源SHA均与当前库一致。

| 表 | 列数 | SHA-256 |
| --- | ---: | --- |
| C_AdventureRoad.ini | 11 | `24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af` |
| C_Level.ini | 97 | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| C_Parameter.ini | 3 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| C_Spell.ini | 87 | `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` |
| C_Enchant.ini | 63 | `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` |

当前C_Parameter/client_key337原值75、C_Level/client_key85重置金币原值13000，与这批执行使用值相符。现行开放/点数预算算法中的既有候选来源标签保持不变，Catalog仍明确 `opening=V15-candidate`；本批85级正例不验证3级开放边界、所有等级预算或官服公式，没有新增V15研究，也不将历史V15来源改称当前确认。

## 原生输入、扣费与保存独审

逐配置独立复解原始请求和S52112成功响应，核响应节点与规划、native Actual、最终PersistedSelection一致，并确认响应hex位于本角色原始捕获且在对应请求/响应时段内。34次实际C56332 Learn包含战弓一次精确重放；23次实际C5233 Reset各扣13000，均有唯一对应S30580/key1原帧，合计299000。未发现接受配置的失败产物或原始S1978失败帧。121条注册帧、158条属性帧及每配置的S2装备状态原帧按原件保留；这些发布不自动证明每节点战斗后果。

每配置记录均有 `NativeCompleted/SelectionMatched/GoldMatched/OwnerEpochMatched/HasActualConfirmedReceipt=true`、OwnerPresent=false及lease0；入场准确取得前一epoch+1，后续同角色配置与上一配置最终选择/金币/owner基线连续。独审也核对现行公共 `HasConfirmedArchiveRelease` 查询按账号、角色、当前owner_epoch、cold/ReleaseOwner、非空confirmed时间及result status=Confirmed匹配，不能用owner为空或旧epoch回执代替。此次独审只读取原文件、源码与静态SQLite，没有fresh查询PG，也没有重新导出完整业务回执；本报告对Confirmed的结论限定为执行时保存的事实和相应公共查询契约。

## 首次入场余额与战弓精确重放

013战弓2974第一配置已实际保存，但原校验器把Connect前的PG金币0作为Road操作基线，入场初始化后10000000导致GoldMatched=false。原 `remaining-road-other-ten-013/class-512-config-01-{before,native,confirmed,release-failure}.json` 继续保留且未纳入接受行。015在入场前遭登记锁冲突，证据目录没有任何配置原件，亦未纳入。

公共Game admission在Map attach前经 `CharacterSessionInitialization`、Archive准备及新owner冷加载事务执行初始化；`StrengtheningStore.EnsureInitialGold` 仅在初始化标记插入成功时通过公共货币Credit入账，`ON CONFLICT DO NOTHING` 防重。修后017全部25配置记录 `GoldBeforeAdmission` 和 `ActualPreInputGold`：从本次Connect/Ready后的原始S57005及后继S30580/key1按原序取得最新余额，精确原帧在完整捕获中且采集时刻早于第一条Road输入。余额守卫与最终余额等式都使用该真实输入前值，没有固定减去10000000或忽略差异。

太刀2975、手里剑2976、撼魂弦2977、幻龙偶2978和星天球2980的首配置，均见旧epoch0、入场前0、原生输入前10000000、重置费0、最终10000000，证明新基线覆盖本次真实首登。旧011/013已通过的9配置虽然没有新pre-input文件，但其各自原S57005初始化金币与当时旧基线恰好相等，故可复用，不用新源码回填旧证据。

017战弓config1入场已取得013保存的完整26节点，因此公共Apply无reset/learn步骤；驱动仍实际发出包含同一26位置的C56332，收到对应S52112、相同完整选择，未重置、未扣金币，最终准确新epoch2/Confirmed。该精确重放证明本次原生幂等选择与零扣费，不证明整个登录会话资产version不变：本次会话记录为35→37。仅凭整会话版本变化也不能反推Road重放产生了重复资产变更；本报告未隔离其它入场/会话保存来源。

## 有限验收与本轮文档维护

34配置630位置的学习、必要重置和保存覆盖已成立；11中心属于自动保留选择，不各自计一条显式Learn。所有配置 `EffectsTriggered=false`，汇总 `EffectsIndividuallyTriggered=false`：事件概率/条件、属性精确幅度、恢复/护盾/控制、技能授予/替换可用性、生命周期及三队Boss后果仍须逐项触发验证，不能由学习、静态资格、注册或属性帧补验。

本轮只新增本报告，并定点更新目标工作账、status及combat的余下十一职业段；水晶详细阶段另由独立报告记录。没有编辑server/tests、运行测试、构建、读写业务PG或启停服务。正文改前完整版本保存在 `docs/history/snapshots/20261019/remaining-road-native-union-018/` 下对应完整路径；本报告为这些修改提供当前证据引用。修改文件的编码、冲突标记、代码块、相关新链接、快照哈希和空白差异轻量检查通过；没有进行全量文档巡检。

| 当前文件 | 改前SHA-256 | 改后SHA-256 |
| --- | --- | --- |
| docs/findings/remaining-professions-three-teams-20261019.md | `b7ed0310e42161c011ff3aa21de355a1c4e05772e27470e45e941e4a6f856f88` | `375fc2642c78384240a6d31205ba6f79370f2dcd01dd2f74ecd7afc74c06ae3a` |
| docs/project/status.md | `5b472fc6bd97521d040a55ec012cbd2bbbb6e0282b802d907556f117d08ec424` | `34fc1f5239673699cc2bbdabb17514f215d760cc619a9a211da201cc6e801489` |
| docs/modules/combat.md | `00ec328d3b7e96356df5b1c7dacd84d9d8aef264c10234bad9774455d40c2fff` | `5c7d8930f38bac1f8985531b3314b68e6d7928c2f603d879ef41e179d6711594` |
