# 152寒霜陷阱仍拒绝：模板类别与普通战斗分类分离

node150/harness151的真实152没有通过陷阱效果。原件为`work/logs/20261019/remaining-pistol-frost-trap-retirement-left-152/`；角色2971的51904原生输入被接纳、Action1，但DamageResults0，实际敌方47941（actor `0xC0000330`）HP观察差0。释放原件为epoch9/v178、Confirmed=true、OwnerPresent=false；没有fresh PG复查。exit0和批次Completed只是诊断执行结束，不是效果通过。

本次只读核原日志、规范资料和源码，修正两个独立partial；没有构建、部署、native、业务PG或服务操作。原137及152失败不回填，node150部署事实也不撤换为新源码。

## 原事实和具体缺项

新Map实例`d607d5038024463d8d2d89f1227b0b55`原stdout第76行记51904实际父Buff，80–107共28行报`51212 area-child-rejected/owned-trap-retirement-reversed-root-or-exact-source-unavailable`。108行开始父51904自然移除，随后出生Buff移除。原input捕获实际trap actor `0xC0000335`的51211/51954出生Buff；它与敌方目标不是同一actor。45002ms观察窗中没有结果/伤害，父300t到期不能冒称命中退场。

准确原日志前缀1–111行另保存在`work/tmp/remaining-owned-trap-retirement-152-map-prefix.log`（12669字节）；每行失败、原件SHA、实际Buff帧和release保存在`work/tmp/remaining-owned-trap-retirement-152-derived.json`。原Map文件继续追加，不能把本前缀当作后来153/154/155的审计。

当前规范C_Biology38088为**模板category6、interaction4**。137新增proof却使用`entry.Placement.CombatClassification.TemplateCategory`作为category来源。`SceneBiologyCombatClassification.Create`只为interaction5创建普通战斗分类；interaction4陷阱依法没有这张分类。因此`?.TemplateCategory != 6`对真实陷阱必然拒绝。这是上一节点读取领域来源错误，静态复核漏掉了该构造边界。

152旧日志只记录聚合reason，不能据它断言已经走到类别门或排除另一个secondary缺项。上述类别错误由规范原值与实际构造规则确定，足以阻断这一整类路径；下面同时拆分精确诊断，以便下一真实批继续区分反向root、runtime、出生实例和寿命实例。

## 两个partial的公共修正

`SharedSceneOwnedTrapRetirement.cs`改从**实际出生时已登记的**`effectSummonDefinitions[准确PlacementId]`读取模板。继续要求登记存在、ClientId与实际actor.BiologyId一致、完整71列、category6和interaction4；没有借普通怪物分类或按38088放行，也没有补造模板、owner或instance。

原type8/stationary/非follower、准确incarnation、effect-summon placement、真实player lease、同Runtime绑定、原source effect/lifetime-owner instance、实际51211出生根instance及完整7001周期child、未到期/未退休/非他operation预约的门均保留。原出生代码给`born.Summon.Runtime`和birth queue传入同一个`summon.OwnerRuntime`，因此目前没有依据放宽runtime相等。新诊断明确区分lifetimeRuntimeMatch和birthRuntimeMatch；若后续真实失败出现不一致，按准确来源继续处理，不能把两个runtime合并或复制状态过门。

`CandidateCombatEffectRuntime.EmitterRetirement.cs`将reversed-root与scene proof失败分开。scene proof进一步区分实际actor、拥有placement、出生模板、controller、runtime、寿命、真实player owner、原lifetime实例、准确birth实例、模板birth引用、当前完整program及原periodic slot/child。诊断只读当前资格，没有副作用或成功回退。

原fixed-emitter自体路径及其deadline、退休出口不改；新owned-trap仍调用原`RetireOwnedSummon`，沿同一原提案/HP/world动作提交。当前反向1081/纯1092、真实area provenance及direct无instance的边界不变。新来源继续internal/JsonIgnore，未新增公开Runtime对象输出。

## 收口边界

两个文件清单为`work/tmp/remaining-owned-trap-retirement-152-public-files.json`，源码SHA和原失败证据见同批derived JSON。已做本功能区diff/编码/调用点静态核对；没有编译或运行。新修拟进入后续node160，不属于node150的173冻结清单和196发布snapshot。

下一批可保持单真实角色、单51904、单真实dummy及45秒观察：当前7001 mode4从准确trap位置直接遍历合格敌方actor，无51901选敌前置。必须另核新精确proof诊断、真实触发结果及HP/控制/DOT、准确陷阱首次退场、父自然结束和Confirmed。无伤害的152与后续成功若有分别记录；多目标触发、NoBuff/免控、替换、死亡/离线及完整职业/Boss稳定性仍不能由此推断。
