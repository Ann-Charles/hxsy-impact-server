# C/D/E配装纯计划与分批准备接线

2026-10-19，073纯Catalog CLI已实际成功，取得70套装、16源神、3798条候选拒绝及11项无Gaps分派；PlanId为`cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85`。064失败保留，见[纯计划有限报告](../history/validation/remaining-cde-loadout-catalog-plan-064-073-20261019.md)。后继164—166已按同一计划完成C4/D4/E3实际离线准备，99装备实例与11个实际Owned/slot0均匹配，详见[实际准备有限报告](../history/validation/remaining-cde-loadouts-actual-164-165-166-20261019.md)；尚未Boss验收。纯073入口未打开业务PG，实际准备与本次只读文档审阅分别记录；本次没有重跑构建、准备、native、PG/journal或服务操作。原源码阶段全文保存在[073前像](../history/snapshots/20261019/remaining-cde-plan-073/docs/findings/remaining-cde-loadout-plan-implementation-20261019.md)，本次改写前全文另存[164—166前像](../history/snapshots/20261019/remaining-cde-before-actual-164-166/docs/findings/remaining-cde-loadout-plan-implementation-20261019.md)。

## 同一计划与纯入口

新增`FiveServiceLiveProtocolTests.ProfessionLoadoutPlan.cs`，从原共同`PrepareProfessionLoadouts`抽取选择；旧十职业准备和新十一职业准备均消费此函数的结果。输入只有当前只读ClientResourceCatalog和完整职业顺序，没有roster、credential journal、BusinessRuntimeSettings、PG、InventorySnapshot、角色假数据或RNG实例。实际准备不会把导出JSON当静态定义读取。

新CLI `--plan-remaining-profession-loadouts`，Task `server:remaining-professions:loadouts:plan`。CLI分派在测试Program通用后续逻辑之前返回，不构造PersistentCombatRoster或调用LoadExisting。只读Catalog后输出JSON；`HXSY_REMAINING_LOADOUT_PLAN_EVIDENCE`可指定文件，否则在`work/exports/20261019/`生成独立报告。全局规范来源失败也保存失败报告；池不足或分派不完整保存全部池/拒绝原因后返回非零，不能继续准备。

报告包含当前source/hash、完整合格套装池及各原成员组合法选择、每职业合法主武器池、完整源神池及替代钥匙、逐类别/原ClientId/阶段/原因拒绝、固定11职业GlobalIndex和分派、Gaps/Qualified及确定性PlanId。全部物品、属性、技能和成长仍来自公共Catalog，没有复制成功物品清单或样本数值回退。

装备维持70–85级、85级可用、普通group0；共享套装成员无职业限制，武器按当前武器family及实际静态职业限制匹配。按原成员组顺序选择首个完整资格项，保留该组全部合法项；池按最低等级降序/套装ID排序，武器按等级降序/ID排序。公共GM Resolve、生成策略、强化定义、所有可能词条/强化档位引用效果均核准；效果图复用现有Factory完整图walker和EquipmentEventCatalog，不只检查根宏。可激活奖励模板经当前Item Catalog/type61及完整效果图核准；奖励数值模板、实际随机词条、角色限制与累计属性仍由真实准备的同一Strengthening.Rebuild终判，纯计划不伪造角色/装备实例来冒充该验收。

源神不再Take11截断，遍历当前全部候选钥匙，逐项公共grant及GetCombatAppearance(80,1)/六轴GetGrowth核准；按Partner原ID排序，保留合格替代钥匙。未知2004等完整图拒绝原文保留，不按113或其它成功ID例外。合法池至少两个、队内搭配有差异即可；第11行允许取模复用合法源神，不要求11个全局唯一。80/1只是沿用的准备参考，实际已有更高level/star不降低，实际准备后再用真实Owned重新核战斗图。

## 分批准备参数与身份

`--prepare-remaining-profession-loadouts`先对全部11职业按当前Catalog升序固定GlobalIndex0..10与C/D/E的4/4/3，再过滤。过滤不会把D或E从索引0重新分派：

| 参数 | 用途 |
| --- | --- |
| `HXSY_REMAINING_LOADOUT_TEAM` | 可选C、D、E，大小写不敏感 |
| `HXSY_REMAINING_LOADOUT_PROFESSION` | 可选一个当前职业名、rem key或原class mask；与队伍取交集 |
| `HXSY_REMAINING_LOADOUT_PLAN_ID` | 分批过滤时必填纯计划报告的PlanId；不匹配在打开roster前拒绝 |
| `HXSY_REMAINING_LOADOUT_EVIDENCE` | 实际准备证据目录，沿用原参数 |

不设team/profession仍准备完整11人。每次只使用原完整journal，明确要求文件已有；调用LoadExisting，未接PrepareAsync或新建/领养身份。完整计划与真实11身份按class绑定，执行只遍历所选GlobalIndex。公共WaitReleased/Offline、原发放单、InventoryStore.EquipOwnedTemplates、Strengthening.Rebuild、EidolonStore.Acquire/SetTeam均沿用；不会清空owner、删库存、重置进度或伪造Confirmed。

planned报告写完整计划、所选索引及实际无密码身份。prepared逐人保存真实装备实例、源奖励、Owned/star/level及编队；Complete表示本次选定范围完成，PreparedWholePlan另表全部11行是否已在同目录准备。显式复用证据目录时，先核相同PlanId和既有账号/角色身份再合并各队既有成员；不同/旧无PlanId拒绝且保留原prepared。重复失败使用独立后缀保留旧failure。新目录的不同PlanId仍是新计划边界，不能拼成同一轮验收。

原公共准备并非一个跨账号原子事务，部分已提交装备/钥匙/成长保留；失败继续原身份复跑。既有“模板在仓库但不在bag，公共批量穿戴会拒绝”的边界不在本节点另造搬运或复制库存规避。

## 首次纯计划执行064与候选拒绝修复

harness063必要增量构建通过（22.87秒、0警告、0错误），复用已构建公共依赖，没有编译或运行全量测试。随后实际运行纯计划064，未构造roster或访问PG；因首个超出70–85级范围的装备候选抛出`InvalidDataException`而提前失败，未取得完整合法池或合格分派。失败报告为`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cde-loadout-plan-064.json`，完整控制台原件为`work/tmp/remaining-cde-loadout-plan-064-console.log`。

本机类型反射确认`InvalidDataException`直接继承`SystemException`，不在原`IOException`捕获范围内。已在同一个候选拒绝分类器显式纳入它，使已知范围/资格拒绝按原ClientId和原因记录并继续其它候选；没有放宽任何装备、源神或效果资格。候选分类器只显式纳入`InvalidDataException`，没有广泛捕获全部`SystemException`，也未放宽资格。该改动进入后续harness；071c必要构建实际通过（24.16秒、0警告、0错误），随后073纯计划实际成功，不把064失败回填为通过。071b的retained recovery prepare枚举读取失败与071c修复另见[恢复记录](../history/validation/remaining-puppet-expired-owner-recovery-070-20261019.md)，不是073资料资格的玩法证明。

## 073纯资料实际核准与后续门

073原件为`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cde-loadout-plan-073.json`，控制台`work/tmp/remaining-cde-loadout-plan-073-console.log`。`Qualified=true`、Gaps空、11个GlobalIndex0..10各自Gaps空；70套装、11职业武器池、16源神、3798拒绝均完整记录。PlanId固定为`cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85`。本次读取确认保存原件，没有重新运行CLI或宣称跨两次CLI的PlanId复现已验。

最终分派见[准备与Boss执行计划](remaining-cde-loadout-preparation-plan-20261019.md)。相较早期Python形状前缀，撼魂弦实际主武器19917，源核炮套装322/323/337、源神115迦楼罗；113/2004仍经公共图门拒绝。没有把早期静态首项强行变成成功例外。

164—166已传同一PlanId完成C/D/E实际准备，原身份、每人9个真实装备实例/槽位、激活奖励源和真实Owned/slot0逐项对应；实际Owned均80级1星。最终`PreparedWholePlan=true`与11身份通过独立原件审阅；`SelectedGlobalIndices`和发放流水仅末批E，Members合并C/D/E实际快照，没有fresh PG重读。公共重建门完成不等于战斗数值/事件触发。离线准备没有native入场，不产生新epoch或Confirmed；未借旧释放回执补造。本轮没有更高成长样本，自然成长未验，部分已提交业务及原数据保留。Boss入口目前不读PlanId，执行前外部核准完整prepared与073原件；不能声称Boss内置了该证明。

三机制×三队×外部两次的18独立CLI方案、内部每场Round1、75%药水/90%续场门、每队员与原源神独立贡献和背景fault独立审计均在准备计划固定。164—166实际配装快照已核，但效果、自然成长、源神独立贡献、Boss和稳定性仍待真实验证；本次没有修改四个共享模块入口。
