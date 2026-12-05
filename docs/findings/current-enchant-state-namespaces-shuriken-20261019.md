# 普通与事件效果的共享状态身份：手里剑032/033有限审计

日期：2026-10-19。原运行为node023/harness024；本稿修复尚未自行编译、部署或真实复测。账号与角色保留，未读写业务PG、启停服务、操作客户端或增加IDA分析。

## 实际证据与拒绝边界

角色2976左分支032实际发送52709，UTC03:32:40.8439877，目标3221226320，原生请求`A3E9E5CD500300C00000`。无Action、无该技能结果，Map记录`source-spell-modifier-state-unavailable`。观察窗HP−7908全部来自仍在运行的52733两次−3954，不能记为52709伤害。

右分支033的52709登记值为0，未发送该输入，没有`input-2976-52709-*.json`。实际替换52720为中心技能且已Accepted；52789另因linked52790/target4/shape13拒绝。不能把右分支归为第二次52709实打失败。

032拒绝时目标同时存在：

| 身份 | 原C_Enchant ID | 当前原生身份 | 叠层 | Map实际生存窗口 |
| --- | --- | --- | --- | --- |
| 普通实例 | 52733 | 正52733 | 1 | 11:32:32.204加入，11:32:42.748移除 |
| 事件实例 | 52733 | signed−52733，即uint4294914563 | 2 | 11:32:35.719已达2层，持续刷新，11:32:44.254最终移除 |

原Map日志为`work/logs/20261019/services/map/2b4f45f848404b2480143430927e529e/stdout.log`。结构化提取与原件哈希在`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/shuriken-enchant-namespace-audit-032-033.json`，SHA256 `782a3a8ea0555ff21f506de5ec975cd2557da1d86c27131e92368469d02b75cf`。原失败与原始输入文件不改写。

## 根因与证据等级

当前规范库`impact_client_18_0_1_58_idx_f6ca849d0efe.db`：先核source_tables/source_layouts/field_dictionary，再按client_key查询。C_Enchant来源42，V.3/63列，SHA256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；C_Spell来源107，V.16/87列，SHA256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。

52733原值：ordinary flags1048576，ordinary宏3001与1084，event slots原42为3，slot3宏2034参数3/3；event原43=3、44=100、45=50、48=2、49=0、58=2。现有编译器据完整event header构成接收攻击触发、5秒、上限2层的事件实例。字段字典仍保留这些匿名字段的原语义状态；本稿不将业务映射升级为confirmed。

已确认的源码错误：`CandidateCombatEffectLifecycle.ApplyCore`按`(EffectId, IsEventProjection)`分别登记/刷新；旧`Known()`却只按EffectId分组。普通1层与事件2层被错误合成一个异层组，使IsComplete=false。当前Buff正/负身份的原生证据沿用[当前事件Buff身份研究](../history/implementation/combat/event-buff-native-icon-20261018.md)，没有改协议或canonical client_id。

诊断还有一处公共歧义：`TryQualifyOrdinarySpellTarget`原样调用source资格方法，目标失败也输出source前缀。Map先核source，再核target，因此仅凭原日志不能反推第一项失败一定来自source。已观察到的目标双实例必然触发旧投影错误，足以定位公共缺陷；旧批没有转储当时Runtime对象，不倒填“已观察到目标IsComplete=false”的实测结论。

52708是中心技能，跳过这项敌对目标资格；其后52709为target4输入，才经过目标门。52709的selector为0，不是手里剑selector9资源消费技能。自体120140无event slots、非MultipleSources，实际1→2→3层属于同一普通实例。harness024确实漏观察S37551，但该通知无客户端回执参与Map状态完整性，漏帧不能解释上述拒绝；观察器修复和Map修复分别验收。

## 公共实现

本地服务端读取策略将`SceneKnownEnchantState.Stacks`的键明确为typed `SceneEnchantIdentity.StateKey`：普通为正canonical ID，事件为signed负ID的uint位模式；所有Catalog查询先解码回正canonical ID，再按ordinary/event取各自精确程序。状态键不作为C表client_id写入静态库或业务库。

生命周期按namespace键分组；不同namespace的叠层可独立存在。同namespace不同来源且叠层不等仍IsComplete=false，保留全部RuntimeInstances中的instance、caster/incarnation、stack、定义/程序、时间，不取max、sum或任意赢家。刷新/Reset条件也按实例namespace恢复；310x的正ID仍查普通身份，负参数原有SubjectCaster意义保留，不能把负参数重新解释为event namespace。仅编译器已经核准的ActiveEventInstanceOnly自防重门仍使用活event集合；该视图也保留同namespace的异层歧义，不再合成层数。

Catalog逐个实际Runtime实例核程序，避免同namespace同层但不同phase时只选第一程序；事件投影不得借同ID永久Passive的属性行跳过资格。临时技能、物理技能的纯修饰器资格、2164是否存在的预检、Boss来源状态核对以及外部shield/death-protection/transfer/linear-block/group/class-change检查均复用namespace解析。仅外部同ID元数据不能冒充另一namespace实例的消耗/计数所有权。

RuntimeInstances为只读观察视图且JsonIgnore，不扩跨服务载荷；原正ID持久Buff存取不改写。source首门仍报source，target失败改为target前缀；同namespace异层额外列出namespace/id。普通存活时event结束、event仍存活时ordinary结束各自保留自己的状态键、程序及原生命周期。

范围清单：`work/tmp/remaining-enchant-namespace-files.json`。保留root在Adapter增加的finiteOwnerEndGraph与AdditionalOwnerEnd接线；未改SharedSceneCombatControls、协议通知、测试驱动、Program/Task。

## 已做检查与待集中验证

14个修改文件的`server:reuse:check`通过，semantic fields checked=False。首次工具因系统uv缓存拒绝访问失败，改用workspace内缓存后重跑通过；不把环境失败改写为源码检查失败。仅做改动文件静态检查，未执行构建、测试、部署、PG或原生输入。

集中验证需要：

1. 在同一保留账号左分支实际建立普通debuff和其2层event重叠，再发送targeted技能；分别观察真实目标资格、Action、准确效果/HP结果。52709无自己的结果时不能以其它DOT的HP窗冒充成功。
2. 普通1层+event1层、普通1层+event2层、event结束而ordinary继续、ordinary结束而event继续，验证两个身份独立保留/撤销与属性回滚。
3. 同namespace两来源同层应保留两个实例；异层仍诊断不完整，不能因namespace修复自动通过。检查source/target拒绝前缀与具体歧义身份。
4. event自身带属性、临时技能、2164等已支持程序的完整资格逐类验证；不能借canonical普通整图或同ID被动投影跳过event槽。
5. 同步复核S37551实际0..5、消费/补充与冷却；该项证明资源业务，不能用其通知替代52709目标机制验收。

本稿证明源码错误及修复策略，保留032/033既有失败。修复后的可编译性、运行部署、客户端输入与战斗效果须由后续集中批次分别记录。
