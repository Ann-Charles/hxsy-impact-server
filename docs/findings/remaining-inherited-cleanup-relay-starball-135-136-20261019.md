# 星天球135/136：有限自体祖先End的嵌套清理资格

2026-10-19，源码修复节点晚于已运行node130/harness131。真实135左53315和136右53323均接纳后取消，原失败保留；不把下面源码资格改动写成已实打通过。仅只读既有原件及当前规范静态库，未构建、原生运行、业务PG或服务操作。

## 实际故障与完整当前图

Map实例 `6869ede348254e818eeb863262c28c3b` 在14:28:56的53315/cast52报告 `self-skill-effect-preparation: ordinary-buff-batch-rejected: inherited-child-complete-ancestor-end-unavailable/effect122622`。本次父53315的两个1082子根122622和122512使用−3有限祖先期限，End7002(100,1,1,0,122623,1)负责结束清理。右53323也复用这类结束包装。135最终Confirmed epoch11/v193；136应取release原件epoch12/v204，不能沿用早先误读的v200。当前总负责人核五服务authReady、Pending0、Unresolved0，无共享Degraded，不凭单职业图拒绝推定队列失败。

规范库仍为当前f6ca修订，按source_tables/source_layouts/field_dictionary和原client_key查找；C_Enchant SHA256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。原始第38列是既有Catalog的period候选输入，未重命名或升格未知字段；本批不用旧版资料。

122623是完整Kind1、非事件、period0清理wrapper。前三槽1823移除包括53315/122622/122623/122667..669、53323/122640..642、122643..646/122697..698。第四槽为1082(100,122597,1,0,0,0)；122597又有四条完整1823，清理122569..584及122512。122512自身End也指向同类122623；这是移除后的原始生命周期图，不能因为它出现在移除ID里而把移除列表当成“新施加子节点”无限遍历。

旧`TryReadInheritedCleanup`只接受End下一层全部1823，所以虽然完整图明确清理122622/122512，仍因第四条有限清理relay误拒。不能只删1082/第四槽，或硬列两个释放ID成功。

## 公共资格改动

仅修改 `CandidateCombatEffectRuntime.InheritedChildLifetime.cs` 的清理资格小区。原有完整直接1823 wrapper路径保持，不因新增relay缩小既有合法Kind/metadata范围。混合清理wrapper另要求：当前63列/完整来源SHA、Kind1、非事件、period0、无条件/属性/周期/控制/移动/形态/授技/生成或其他能力；所有原宏槽必须与Once完整一一覆盖。

每条命令只能是已有typed移除，或100%概率、单子、正有限时长、非随机、非交换、不强制level0且不保存永久self状态的typed普通子根。递归核全子图并汇总其所有实际移除ID；上限32层、256节点是显式本地有界资格，不是官服结构上限。子图循环、未知/混合命令、缺失来源、条件清理、无限边及未完整编译图继续返回原定位拒绝。

这只是完整清理证明。原始End/Once命令、原移除顺序、caster/target、真正的子根执行和NoBuff门不变；没有把图投影成只执行移除的副本。原有限祖先Owner/SourceInstance/SourceEffect/Deadline绑定、同源重入与重叠拒绝、固定Clock截止和末次周期处理均未改。普通End清理wrapper若后续被真实NoBuff拒绝，既有准确GUID依赖撤除仍按原公共Cleanup处理，不能宣称所有副作用已执行。

## 验证边界

选1文件reuse、编码/空白/冲突及diff轻检另存稳定清单；未编译、部署或实打。下一节点只需复验实际失败的左53315、右53323：合法正值登记与真实命运点、准确主/子Add、相同source/有限期限Remove、无取消/重复结束/重加，资源增长和被动时钟另分账。不要为此重跑已有效的全部十二解放，也不把缺11128条件的合法suppressed当终端+6成功。

原件、全当前纯清理relay源候选盘点和源码hash保存在 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/remaining-inherited-cleanup-relay-135-136.json`；它是研究证据，不是新运行数据来源。其原值候选盘点不代替C#完整编译资格或真实战斗。
