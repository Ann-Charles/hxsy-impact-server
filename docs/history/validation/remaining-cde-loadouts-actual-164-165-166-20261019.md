# C/D/E真实装备与源神准备164—166有限验收

2026-10-19，C/164、D/165、E/166三批真实离线loadout准备均exit0；保存的`prepared.json`为Complete/PreparedWholePlan/Retained=true、CombatTested=false，11个原角色完整覆盖C4/D4/E3。总负责人`check-remaining-cde-prepared-073.ps1 -RequireWholePlan`审阅PASS；本次另从原073计划、实际快照和六个固定原件独立逐项核对，没有重新调用准备或连接业务库。

**通过范围是实际保留身份的装备实例、Owned与slot0准备。** 尚未原生入场，没有本批独立新epoch或新Confirmed回执；未验套装/饰品战斗事件、源神自然成长、实际出生/独立贡献、Boss或稳定性。先前角色释放是准备前置，不能借来捏造一次新的入场/释放。当前更高成长保留策略和既有库存/进度保留约定继续有效，本次不降级、不删除身份或收尾清库。

## 同一计划与真实结果

PlanId `cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85`。实际`planned.json.Plan`与073原计划**整个对象完全相同**，包括全部Assignments和来源，不只比较PlanId字符串。`prepared.Members`11项的账号/角色ID、class mask、GlobalIndex、Team、三组套装、武器、实际源神及slot0均逐项对应。

每人9件，共99个正且全局不同的装备InstanceId；每件CharacterId和Quantity1正确，ContainerId1，Slot与073每个物品的Slot逐项相同。每人槽位为1/2/3/4/5/7/8/9/10，实际装备没有额外或缺失项。对应随机品质、词条及强化字段随原99个实例保存，不是仅有模板清单；但这些字段的存在不构成战斗数值或概率验收。

| 队/角色/账号ID | 职业mask | 三组套装 | 主武器 | 实际Owned/slot0源神 |
| --- | --- | --- | --- | --- |
| C 2971/5539 | 双枪16 | 304/305/241 | 17390 | 2 |
| C 2972/5540 | 火炮32 | 306/307/242 | 17391 | 3 |
| C 2973/5541 | 拳刃256 | 308/309/312 | 17394 | 4 |
| C 2974/5542 | 战弓512 | 310/311/313 | 17395 | 5 |
| D 2975/5543 | 太刀1024 | 369/370/314 | 17396 | 6 |
| D 2976/5544 | 手里剑8192 | 371/372/315 | 17399 | 7 |
| D 2977/5545 | 撼魂弦32768 | 280/281/320 | 19917 | 103 |
| D 2978/5546 | 幻龙偶65536 | 282/283/321 | 21489 | 106 |
| E 2979/5547 | 升龙棍262144 | 284/285/329 | 36416 | 109 |
| E 2980/5548 | 星天球524288 | 286/287/336 | 23074 | 112 |
| E 2981/5549 | 源核炮1048576 | 322/323/337 | 110098 | 115 |

11个实际选定Owned均Level80/Star1，Experience0/GrowthVersion0；快照与073参考80/1及编队slot0一致。开发准备通过公共钥匙拥有/编队入口，再以显式开发level设置达到80；这不是喂养、经验、升星、守护或自然成长的验证。当前helper使用GREATEST保留更高level且不降低star，本轮没有实际高于80/1的选定对象，故不能把“更高成长保留”列为本批已实测案例。

公共准备在原身份上等待既有释放/离线门，使用既有发放单、InventoryStore.EquipOwnedTemplates和Strengthening.Rebuild，并要求完整属性投影CanCalculateCombat；实际Owned也重新经当前GetCombatAppearance核图后才保存成员行。成功说明这些准备门完成，不表示激活奖励已在战斗中触发或累计属性数值已逐轴实测。原账号、角色、其它库存/拥有和更高进度保留，没有创建夹具或自动删除收尾。

## 合并快照与审阅边界

最终`PreparedWholePlan=true`依据同PlanId和准确身份合并的11个Members。最终`SelectedGlobalIndices=[8,9,10]`只表示最后E批，不能把它误解为只准备了3人；反过来，最终`Preparation`里的发放RequestId流水也仅为最后E批，不能宣称它保存了C/D/E三批完整发放账本。C/D行是此前实际准备后保存并合并的成员快照；本次没有在E结束后对全部11个业务账户做一次新的数据库读取。

三份控制台分别包含C4、D4、E3的`LOADOUT actual`结果，六个原件哈希全部复核一致。完整独立派生`work/tmp/remaining-cde-loadout-164-165-166-derived.json`，SHA-256 `082bafff94d23c97ea47aa1e8895c154ea3e37e2773f24fcde640c0a5f8c0b57`，脚本`work/tmp/derive-cde-loadout-164-165-166.py`；包含99实例/模板/槽位逐项核对、实际Owned/slot0、源奖励一致、身份分组、所有原件摘要和所读准备源码哈希。

| 固定原件 | SHA-256 |
| --- | --- |
| 073纯计划`cde-loadout-plan-073.json` | `b1402fb8f0f52d06573d09a1ab2ccd3799a350926a630c2f6df095c7164f1e22` |
| `cde-loadouts-073/planned.json` | `398d35dc516310ce37bfef53bb38ce176ed1664e25a617420282fd06aaa41e31` |
| `cde-loadouts-073/prepared.json` | `a52e4cb4e3a22f1a089db43f240387636107ff78cc723216056bb50f85cfa473` |
| C164控制台`remaining-cde-loadout-C-164-console.log` | `cba547485adefc67cbd371f420eac7bd03f2607d7a2e7461e4d23f562a7cbca3` |
| D165控制台`remaining-cde-loadout-D-165-console.log` | `8f1b4a2cb75b017209aec656c7822b586a9ce948acc292acba193476c8ee5844` |
| E166控制台`remaining-cde-loadout-E-166-console.log` | `55229cef97ede1d9bda78ece341021fbd89aedc206a8c4d90824edb0ac54ef57` |
| 总负责人审阅`remaining-cde-prepared-073-review.json` | `6e94a25cd0e7fa89abf185fd52fb2e2a14e936e4923c0be5821fe3dde2b0d4e3` |

计划和prepared位于`work/logs/20261019/cde-loadouts-073/`；073纯计划原件位于`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/`；控制台和审阅位于`work/tmp/`。六原件原摘要清单`work/tmp/remaining-cde-loadout-164-165-166-originals.json`保持不变。

## 文档与后续验收

两份CDE准备说明将旧“尚无actual equip”更新为本批实际快照范围；改写前全文保存在`docs/history/snapshots/20261019/remaining-cde-before-actual-164-166/docs/findings/`，前像摘要`work/tmp/remaining-cde-loadout-164-165-166-doc-preimages.json`。073原纯计划报告、064失败和之前旧说明完整保留，不回填旧批实际拥有。

本次没有改产品/测试源码，未构建、服务操作或native，未访问PG或journal，仅核保存原件、源码和文档。四个共享模块入口暂不修改，等待新运行节点及Boss统一收口。下一真实战斗仍需从当前实际身份/装备/Owned读取，核原源神实际出生及逐人独立贡献、机制Boss完整时序、生存/正常释放和背景稳定性。Boss入口目前不内置消费PlanId或prepared JSON，外部计划一致审阅通过不能代替它自己的真实来源门。
