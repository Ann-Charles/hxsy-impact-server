# 公共效果执行器按实际 owner 发布

本批延续 [Map 按帧推进](map-scheduled-frame-advancement-20261015.md)。百人混合战斗 v3 已确认每实际 Tick 的 `worldUpdateCount` 为 1，但仍在主窗口前发生 Map 排队与输出超时，失败证据保留于 `work/tmp/five-service-mixed-combat-20261015/hundred-v3/`；不能记录为百人通过。

源码确认效果执行仍有放大：空注册会 fork 全 runtime；一次 execution 在起始、ApplyBatch、Absorb 后分别为全部 owner 预览属性；每个提案再为全部 owner 构建属性来源，提交时逐角色调用属性桥。怪物、玩家和装备事件使用同一公共链，不能按特定技能绕过。

本批仅修改三个生产文件：

- `SharedSceneCombatControls.cs`：空注册对请求中每个实际 incarnation、runtime 绑定、enchant stacks 和 control counts 做只读精确相等证明；不 fork、不修改版本、不放宽资格。
- `CandidateCombatEffectRuntime.cs`：execution 的属性按被读取 owner 延迟预览，同阶段复用；ApplyBatch 和 Absorb 的原阶段边界分别失效。预览失败使该 execution 不可提交，拒绝预览重入正在执行的命令，避免读到半阶段状态。完整 runtime 图、全图 CAS、Known/Control 校验和重试/随机结果契约保留。
- 同一提案只投影、发布实际变更 owner 的属性来源；最后一个 effect/shield 删除仍带该 owner 的空列表，清理旧 sink。首次场景绑定保留完整初始 owner 发布；持久 Buff revision stamping 在已绑定提案提交时仅处理实际变更 owner。`SharedSceneBuffAttributes.cs` 还将显式 complete-plan owner 纳入同一次嵌套属性提交，覆盖效果图不变但换装/角色计划变化的情况。

没有实现完整 COW：Fork、Known/Control 完整提案及验证仍随共享 runtime owner 数量增长，不能把本批称为整体 O(K)。本批去掉的是重复预览、空注册整图构造和无关 owner 的属性发布。视图快照、目录程序缓存及生命周期只读缓存由各自批次处理，未在本批修改。

新增聚焦组：`Effect executor owner-scoped publication, staged lazy attributes and exact registration`。源码覆盖阶段懒读、跨 owner 不污染、删除/吸收后的属性阶段、空注册不编译程序/不破坏待提交图、精确状态/租约反例、全图 CAS、重复提交拒绝、多 owner 后段失败不发布前段、初次绑定，以及空 effect delta 的完整计划原子提交。

本代理按本轮协作要求未编译、未运行测试、未部署、未操作 PG；源码静态检查与冻结清单见 `work/tmp/five-service-mixed-combat-20261015/effect-executor-scope-freeze.json`。后续由总负责人统一构建、执行上述组及直接相关组，再安排 v4 百人复验；在取得结果前均为待集中验证。
