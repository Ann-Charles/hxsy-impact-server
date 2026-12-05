# 乱舞首段资源回执后误取消修复（2026-10-17）

## 运行现场与根因

用户反馈“乱舞放不出来了”。先核对当前五服务健康与Map实例`fc3e2553-9b85-4cb1-82b2-caf0d3f8a157`日志：15:57:32.971，52555/cast6血能1→2，15:57:32.977发布cycle0动作，15:57:33.018以`skill-cancellation-cause-unclassified`取消；cast17同样先增加血能5→6，发布动作后约85ms取消。因此并非施放资格或资源生产门未接纳。

来源为公共首命中资源阶段：`SharedScenePlayerTargetSkill.DispatchPlayerTargetSkills`对`KeepingArea`使用施法角色作为范围结算锚点，但资源回调后的身份校验仍以`plan.TargetActorId`（最初选中怪物）查找Actor，再与该施法角色引用比较。两者必定不同，导致真实Map的`DeferredWear.Resolve`成功返回后立即取消。生产无扣耐久随机结果也会经过该回调，故不是仅实际扣耐久时触发。

此前范围八个最小用例只带施放回调，未带Map实际使用的`impactObservationCommit`，遗漏了这个生产分支。此次为同一用例加入首命中资源回调：修改前引用实际旧生产DLL（Core SHA-256 `8ebf500a896b0ce3b5bb8148bc9e8ec4a5909366c9b1982fcB170d2f0b05137b`），稳定得到同一取消原因并失败于首个范围切片未命中两个目标。证据为`work/logs/20261017/whip-refusal-before.log`，原运行日志路径由`whip-refusal-inspect.json`记录。

## 公共修复与边界

资源回调后按此前实际捕获的结算锚点ActorId查找并校验引用，不再混用资源原始敌人身份。普通单目标仍校验同一原受击者；有界范围保持校验施法者锚点，之后继续每键重新选择当前范围目标。资源输入仍保留原选中敌人及cast/source身份，兼容Map现有固定费用请求、防重和共同完成，不更改协议、静态资料、技能ID准入或控制/死亡门。

本轮只修改一个生产文件及已有范围测试。没有新IDA分析、V15研究、字段确认或数据库修改。Catalog采用当前统一`ClientResourceIdentity`：game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，规范库`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。没有把旧索引资料与当前身份混用。

## 验证与运行更新

`PlayerSkillKeepingAreaTests`原八个故障最小场景全部改为经过首命中资源回调，断言资源输入仍为原敌人/施法者、首命中回调一次、范围多目标/空集合跨轮/晚入incarnation、只一次原生动作、费用/血能各一次以及松开/到期收尾。修改后`work/logs/20261017/whip-refusal-after.log`八例通过。只编译该独立最小复现文件并引用生产依赖，未编译整个测试项目或跑模块/全量回归；真实PG扣耐久异步等待、各中断组合和网络画面仍待集中测试/实机。

五宿主与管理工具的必要增量构建通过，0警告/0错误（`whip-refusal-build.log`）；一个修改生产文件的reuse通过（`whip-refusal-reuse.log`）。本次沿用当前对话乱舞修复/更新运行服授权，按优雅停止、刷新停止构建pin、复制完整构建及依赖、依赖顺序启动执行，所有停止`forced=false`。完整文件与构建一致，五服务Ready且认证健康，原生6545–6548监听核对通过。

更新后Archive/Login/Game/Map/Gateway PID为7928/33260/28100/30752/34588，依赖文件数54/15/58/52/17，共用Core SHA-256 `67e222ec18e334d29af08abd251c15e85f097ff4d153a7a7b8403f95b2c5c86f`。流水为`work/logs/20261017/whip-refusal-{prestop,stop,configure,deploy,start,fleet-after,deployment}.{log/json}`实际存在文件。部署健康不替代用户重登后的乱舞画面与伤害验收；未迁移数据库、建备份或强杀进程。改写前在用正文保留于`docs/history/snapshots/20261017/whip-first-impact-anchor/`。
