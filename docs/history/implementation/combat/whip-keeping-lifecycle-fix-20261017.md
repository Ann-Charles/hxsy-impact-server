# 快鞭乱舞首命中、保持收尾与冷却续修（2026-10-17）

## 实机故障和当前日志

用户在[资格门修复运行更新](../../deployments/whip-keeping-runtime-verification-20261017.md)后确认技能能用出来，但特效一直存在、没有左右挥鞭动作，第二次释放失败。首次“能起手”不等于完成整次技能。

当前Map实例`512e0c1b-cdd7-45d3-8b2c-9c26579523f0`日志`work/logs/20261017/services/map/512e0c1bcdd745d38b2c9c26579523f0/stdout.log`：11:45:00与11:45:20发送keeping cycle0动作后，52555分别在cast2/6首命中中止，原因为`skill-ordered-adapter-error: Continuous pursuit requires a complete timeline, bounded lifetime and qualified target source.`；之后多次请求明确被Map的`Cooldown`门拒绝。此次没有再出现旧的selector不可用拒绝。

## 原因与公共修复

1. 有序伤害命中复核临时将`OrderedEffects`和Buff通知提供者清空，但保留`KeepingMaximumDuration/KeepingTargets`，全技能校验因此认为追击缺失执行源。改为携完整上下文验证已解析伤害；仅在此内部复核阶段允许已经解析出的元素/基础伤害输入，保持周期、寿命、目标、效果提供者、数值与原有资格检查仍全部存在。没有在技能ID或异常捕获处强行放行。
2. `RemovePlayerTargetSkill`在正常保持结束时只移除服务端计划，没有关闭已开始的原生循环。现由公共终止journal发出一次既有`Cancelled`事件供S63186清理；该事件在这里表示原生动作结束，不产生故障、伤害、资源退款或第二次扣费。硬期限正常到期也不再记录为不明取消故障。真实故障继续保留其原因并走既有取消链，不重复终止。
3. 之前所有保持周期均用S3857将快捷栏冷却归零，而有时限追击在服务端保留原普通冷却。现非零冷却首轮按真实值登记，后续周期byte114=1跳过重算且不发归零；零冷却形态保持保留原路径。没有删除或缩短服务端真实冷却，也没有重复施放消耗。

生产修改为Core的`SharedScenePlayerOrderedEffects.cs`、`SharedScenePlayerTargetSkill.cs`、`TargetedSkillEventPackets.cs`，现代Map和兼容入口复用同一公共链。保留工作区已有的控制中断诊断及异常取消改动。

首命中紧接起手即异常清理，能够解释动作没有完整播放；此次没有另造左右挥鞭动作、修改客户端资源或宣告动画已恢复。真实模型动作、特效收尾及重复施放仍以用户复测为准。

## 当前协议证据

IDA预检首次受本机uv cache/TEMP权限影响，改为进程范围`work/cache/uv`与`work/tmp`后规定的`ida:check`通过；没有绕过MCP。实际端点`192.168.1.9:13336/mcp`为`game.bin`，base`0x140000000`，完整SHA-256`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。身份与本批未截断函数原件在`work/exports/whip-repeat-20261017/`。

- S16863消费者`0x140436E50`的`0x140436FAA..FBC`明确按byte114控制是否调用冷却更新，值1只跳过冷却，不妨碍前面的`0x140473880`动作发布。因此后续周期不必再用S3857抹掉真实冷却。
- S63186消费者`0x1404374B0`对本地bit36技能调用`0x1404E0630`清待发/保持状态，匹配当前基础动作时调用`0x1404588C0`停止模型动作，再经`0x140475DB0 → 0x14052C040 → ACTOR232`清上下文和资源时间线。reason10有actor+229前置；既有清理包reason0不受该分支拒绝。
- `0x14052C040`调用ACTOR232成功后同样执行模型停止；`0x1404E0360 → 0x1404E0430`清技能状态及关联资源。沿用已确认的7字节S63186 body，没有新增协议号、字段或未知静态字段语义。

当前C表/动作来源沿用原接入记录，本批没有新确认字段、写静态库或引入V15布局。上述原生消费者为当前版本证据，追击随机目标、周期及最大时限仍保留原业务候选边界。

## 最小复现与检查

新增`PlayerSkillKeepingLifecycleTests`并登记集中测试入口；本轮只用`work/tmp/whip-keeping-lifecycle-repro/`独立引用既有生产依赖、编译该单个测试文件。用无技能ID例外的合成有界保持、真实共享场景/有序伤害/生命周期/包构造执行故障最小复现，不启动游戏会话或写数据库。

- 修复前准确重现与运行日志相同的首命中`Continuous pursuit requires...`异常，见`work/logs/20261017/whip-keeping-lifecycle-before.log`。
- 修复后覆盖首命中和第二周期、资源仅提交一次、期限/松开/目标耗尽/实际伤害源失败均只发一次原生停止、普通冷却期间拒绝且到期可再次施放，以及首轮普通冷却/后续跳过/零冷却保持的消息差异，见`whip-keeping-lifecycle-after.log`。这是故障最小复现，不是当前技能全资料、完整移动链或客户端表现验收。
- 一次必要完整生产宿主增量构建`dotnet build Hxsy.ServiceFoundation.slnf --no-restore -v:minimal`通过，0警告/0错误，未编译测试项目。3个修改生产文件reuse通过，选定文件diff检查通过；未跑全量或其它模块回归。
- 其余主/副武、不同体型/变体、控制/死亡/卸载/越距、真实5秒持续与松开时机、随机追击/血能、观察者/重连及用户报告的左右挥鞭和特效生命周期均待实机/集中测试。

## 运行更新

沿用用户本聊天“更新一下运行服，我再试试快鞭乱舞”的授权完成本次同技能修复更新。复用上述一次完整构建，Service.Manager down all共同退休并优雅停服成功，全部forced=false；刷新已停止宿主的build pins，deploy all复制完整构建及依赖，up all按依赖顺序启动。没有强杀、数据库迁移、额外备份或新业务探针。

11:52现场核对五服务均Ready且认证健康，Gateway 6545–6548监听正常。运行目录全部文件与构建SHA-256相同：Archive/Login/Game/Map/Gateway分别54/15/58/52/17个文件；PID分别9432/27176/29504/17780/34704。Archive/Game/Map共用Core hash为`a1dcd9d3dde2b4c8f097d80cfb20b174dc1e30c155234def0ee8ea5dd9615f3f`。

证据在`work/logs/20261017/whip-keeping-lifecycle-{production-build,reuse,stop,configure,deploy,start}.log`及`whip-keeping-lifecycle-{prestop,fleet-after,deployment}.json`。改写前在用正文保存在`docs/history/snapshots/20261017/whip-keeping-lifecycle/`。此次仅确认源码、最小复现及运行更新，等待用户重新登录后的动作/特效/第二次施放结果。
