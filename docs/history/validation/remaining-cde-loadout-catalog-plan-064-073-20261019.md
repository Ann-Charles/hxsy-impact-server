# C/D/E配装纯Catalog计划064—073有限验收（2026-10-19）

073真实纯计划CLI成功，Qualified=true，70套装、11职业武器池、16源神、3798条候选拒绝，11分派及全局Gaps均空；PlanId为`cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85`。**没有本11角色actual equip、源神实际编队或C/D/E Boss战斗验收。** 本次仅读取保存原件及源码维护文档，未重新构建/运行CLI、访问PG、连接native或启停服务。

## 来源与资格范围

当前Game SHA为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，PackageIndex SHA为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；完整Sources及各表来源/布局均在073原件。只有只读ClientResourceCatalog输入，未构造PersistentCombatRoster、未调用LoadExisting或打开BusinessRuntimeSettings。报告导出JSON不是业务运行时并行静态定义。

合格池按照70–85级普通group0、85级可用定义处理，套装各原组全候选、公共grant/generation/strengthening、全部可能品质及强化档位效果图、可激活奖励/type61完整图和全部源神完整GetCombatAppearance/六轴成长经原公共门分类。按完整11职业固定GlobalIndex0..10再分派；真实身份仍是已有C4/D4/E3，原journal及账号/角色不替换。073选择武器19917、源核炮322/323/337与115不是数据特判；旧形状前缀及113/2004拒绝保留。

资料合格只证明现行完整定义可由这些公共能力消费。实际随机实物、角色限制、累计重建、已有源神更高level/star及模型/动作/技能运行还需真实准备与战斗核准；80/1只是计划参考，不等于当前Owned。

## 原失败、捕获修复与构建关系

064使用此前harness063运行，实际因`InvalidDataException: outside-level70..85-group0-equipment-scope`提前终止，保存Qualified=false与原stack，未取得完整合法池或PlanId。`InvalidDataException`直接继承SystemException，原IOException捕获未覆盖它。公共候选拒绝分类器显式增加InvalidDataException，其余资格不变；没有用SystemException全捕获或忽略未知错误把整个计划强行变合格。

071c必要harness构建实际24.16秒、0警告、0错误；随后073控制台明确qualified=True、70/16/3798与PlanId，073 JSON11项无Gaps。071b曾在**retained owner recovery prepare**读取enum字符串时失败，071c修复JSON枚举约定后重试成功，详见[保留身份恢复记录](remaining-puppet-expired-owner-recovery-070-20261019.md)。该恢复故障不是064装备资格故障，071c构建不是实际配装/Boss成功；两条原失败分别保留。

| 保存原件 | SHA-256 |
| --- | --- |
| `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cde-loadout-plan-064.json` | `0d20ab62d97ad128a768478ad1e1ddbb6ae7560d70d6513ea9fae14e2689fdf3` |
| `work/tmp/remaining-cde-loadout-plan-064-console.log` | `42fab508b63039fa564c7fb54faa35c6a2901f4c9b484c55d675e1ed0a80d1fb` |
| `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cde-loadout-plan-073.json` | `b1402fb8f0f52d06573d09a1ab2ccd3799a350926a630c2f6df095c7164f1e22` |
| `work/tmp/remaining-cde-loadout-plan-073-console.log` | `1933c7fa1c782f78dd6878080e161bd0a469d4afe01aeba9e42a5993fcace449` |
| `work/tmp/remaining-professions-test-harness-build-071c.log` | `113215260e40a792e357c84e2b4162bd449ffd95d6927c826a89cdc827db40f2` |

本次没有重新运行073，不宣称两次独立CLI的PlanId重复一致已实际验证。实际prepare会重算完整计划并在打开roster前比较预期PlanId，这是现有代码门；保存073原件核定与跨次执行实证有区别。

## 后续真实执行与当前未验

[准备与Boss执行计划](../../findings/remaining-cde-loadout-preparation-plan-20261019.md)给出C/D/E分批过滤、同PlanId证据合并、准确身份和全计划PreparedWholePlan核对，以及43680/43460/45903三类真实机制、每队每类外部两次共18独立CLI参数。每次内部Round1，外部repeatOrdinal/独立目录/实际admission才证明两次，不能改写内部Round为2或宣称同次入场连续耐久。

Boss未内置消费PlanId/prepared，须外部核对应真实实例与Owned；每场保留原生Boss死亡、完整阶段/时间/AoE/汲取、每队员及原绑定源神独立贡献、全员存活、准确epoch正常Confirmed和药水库存闭合门。药水只在真实HP<75%且合格库存/CD允许时用，续场要求≥90%；单场独立CLI沿用战斗前一次开场heal，不向战斗中补HP。作用范围外背景NPC fault另审完整Map新增日志，Boss exit0和Ready不证明全场景稳定。

截至本报告：纯资料计划通过；actual equip、套装/饰品事件逐项触发、真实源神独立效果、18场Boss、连续战斗恢复和整场景稳定性均未由073证明。未fresh PG核查，不能断言业务中绝无人为准备。旧十职业实测、旧失败与后续源码修复不得回填本批。

## 文档归档与轻检

本次改写前两份完整findings存于`docs/history/snapshots/20261019/remaining-cde-plan-073/docs/findings/`，preimage SHA清单为`work/tmp/remaining-cde-plan-073-doc-preimages.json`；只更新两份cde findings并新增本报告。status/combat/goal/validation README未修改。本次仅核修改文档UTF-8、冲突标记、代码块、相对链接、原件摘要及快照保真，没有运行测试或更新服务。
