# C队43460批192：拉怪前碰撞队形拒绝

2026-10-19，生产/Core190、harness191、新Map实例`59551046731844f29712a9ce4537e5b2`，C队2971–2974对43460的独立外部repeat1、内部Round1，外层17:09:14.731—17:10:17.684实际exit1。**本批在拉怪前失败，未发生Boss战斗，也未覆盖189的零方向技能缺口复测，不计胜场。**原件`work/logs/20261019/cde-boss-C-43460-repeat1-192/`完整保留，未用准备完成或无运行fault冒称战斗通过。

## 实际进展与停止边界

四个原真实账号连接正常进入map3，先按实际MaxHP选择2973为前排。开场各自公共GM heal只把原HP38405/29433/67856/26335分别补至Max48688/52790/68474/40143，不当作职业治疗，也没有战中HP修复。正常Move把四名主人聚到实际leader坐标，随后原Owned slot0逐个真实出生，C41931/op2防御控制均发送并有对应Map记录。

本批四个原宠为2973=`C000033F`、2971=`C0000340`、2972=`C0000341`、2974=`C0000343`。本次召唤后的准确出生/owner/slot0绑定成立；四条控制只有defense，尚未进入phase后的attack或自动operation101–103配置。不存在这些原宠的战斗动作或对Boss伤害，出生和跟随不是攻击贡献。

43460本次实际出生为`C0000345`（3221226309），四个连接均捕获其S36124，实际位置 **(460.33026123046875,643.6427612304688)**，初始HP/Max均1037156。该位置与聚集后的实际leader位置重合；这是出生位置事实，不能据此声称已触发或通过零方向施法。

队形辅助在该实际Boss位置尝试原八方向完整near/safe站位，未取得全成员均满足当前碰撞资格的方案，抛出：

`No complete collision-qualified near/safe formation fits the actual current Boss position.`

原异常来自`BossTacticalFormation.RefreshCore`，在首个真实pull输入之前。`Engagements`、`Encounters`、`Casts`、`Pacing`、`ContributionPacing`全部为空，没有Boss来源或本次原宠的S47988战斗动作、没有Boss负HP。四份Boss出生都满血，没有自然死亡、阶段/定时/AoE、贡献、奖励或完成记录。这里仅证明这次有限方向搜索失败，**不能证明地图不存在其它合法完整队形**；更细角度搜索或真实移动策略须另行处理，不能放松碰撞或伪造坐标。

本批没有删除Boss、GM改Boss HP或人工复位；原Boss满血活着，后续若复用仍须核本次actor和实际位置。Core190公共修复的构建或发布证据不等于本批零方向技能已运行；[189](cde-boss-C-43460-repeat1-189-20261019.md)原cast65失败继续保留。

## 生存、原库存与准确释放

| 角色 | 本人原生末HP | 14320本次前→关闭后 | 本次准确释放 |
| --- | --- | --- | --- |
| 2971 双枪 | 48688 | 200→200、0次使用 | epoch19/v234 |
| 2972 火炮 | 52790 | 192→192、0次使用 | epoch22/v303 |
| 2973 拳刃 | 68474 | 195→195、0次使用 | epoch16/v259 |
| 2974 战弓 | 40143 | 199→199、0次使用 | epoch15/v222 |

逐本人S4038基线和HP变化重建的末值与实际准备相符，四个自身流没有dead位。此为未开战会话的存活，不替代Boss战斗生存验收。四项DurablePotionInventory.ActualConfirmed与NativeAndRetainedPotionQuantitiesMatched均true；正常关闭后owner absent、lease0，药品数量没有重置或消耗。release.Failure保留原队形异常，准确释放不抹去测试失败；原账号、角色、装备、Owned、库存及进度保留，没有夹具或自动删除收尾。

## 固定原件边界

Map stdout固定 **[2310,10484)**、8174字节、原行25–110，SHA-256 `6e111006ebaf2ea2740ee15b33ea39e027a53145f21a1dd6472c066528a18de3`。wrapper完整追加、team raw和原Map固定slice逐字节一致。该窗无fault/unknown/Degraded/unresolved/rejected/exception/aborted或skill deferred标记，stderr0，ScopedMapFaults为空；本次原生尚未开战，不能由此证明技能修复或整体场景稳定。

h191记录23项测试源、必要构建exit0，Core SHA `aa805b2b45ff18c96c5eec3af96b9bd1cd6bca232fc94eb8dae4b036b41f731f`，测试DLL `e496f8f59017864f0356d1dd193baa38f5582dda4c8f9c97edb1e5ff9baf4a12`。本报告只读既有原件；独立脚本`work/tmp/audit-cde-boss-C-43460-formation-failure-192.py`、派生`work/tmp/cde-boss-C-43460-repeat1-192-derived.json`保存8个原文件SHA、1171帧范围、准确Boss出生/位置、各本人HP账、四个原宠及防御控制、库存与释放、固定全Map边界。没有fresh PG/journal、重新native、构建或服务操作；当前四份功能正文未因本失败追加流水。
