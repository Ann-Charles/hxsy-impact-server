# 13:55–13:56实机战斗卡顿日志核对

2026-10-12用户反馈部署后仍很卡，要求查看刚才战斗日志。本轮只读核对日志和对应源码，未修改业务代码、运行数据库或重启服务，未追加测试。

运行PID19120，DLL SHA-256 `9D68492FB349C75FBFC4031EC8AB5002893DFBBE2042BEDEC9DC4B84CE58F5B9`；启动日志确认PG及角色资产模式已启用，不是漏部署或未安装扩展。查看 `work/logs/20261012/local-server-135126-633.out.log` 的13:55:19–13:56:19，stderr为空。原日志快照及慢处理条目保存在 `work/exports/combat-latency-log-review-20261012/`；慢日志仅记录超过门槛的请求，不代表所有请求的统计分布。

## 已确认

| 时间/操作 | 日志 | 对应源码 |
| --- | --- | --- |
| 13:56:08普攻31053 | handler857.372ms，前面处理药剂2个恢复tick；13:56:06/09/14同类普攻约557–566ms，均先恢复 | `ZoneSession.HandleOrdinaryAttackAsync` 在攻击前await `AdvanceRecoveryAsync`；`CommitRecovery` 在场景健康提交回调内调用 `ItemUseStore.Advance`，仍是同步PG事务 |
| 13:55:48使用药剂21783 | gate1073.899ms + handler1006.195ms，总2080.095ms；13:56:02再用约1181ms | 旧物品施用仍走资产屏障及持久施用事务，未改成普通内存资产操作 |
| 13:56:13消息44639 | gate2131.645ms，处理仅20.413ms，然后作为unknown归档；44069等待最高988.529ms，37008等待363.430ms | `ZoneSession.HandleAsync` 默认把非战斗/非内存购买消息全部交给 `EnterAssetOperationAsync`，在知道是否有处理器前就等待保存、死亡完成和任务观察 |
| 多次普通奖励 | count1，database_commands10，persistence约336–581ms；另有commands0的内存奖励 | 启用资产模式后仍存在旧事务回退；`DeathRewardDispatcher`/`TrySettleDeferred` 要求资产可读，否则走后台严格结算 |
| 药剂期间52602/52603 | 多次 `source-skill-level-modifiers-unavailable`；13:56:14药剂结束后52603成功开始，下一次52602为正常SkillPending | `TryQualifyRegisteredSkillFormulaModifiers` 在物品效果集合非空时直接拒绝；`SetKnownSelfEffects` 把恢复Buff加入该集合，而 `PushItemBuffAttributes` 明确当前恢复族仅改变HP、不改变属性。不能把这类拒绝当网络延迟 |

`EnterAssetOperationAsync` 的等待虽在会话门外，但真实Zone连接逐条 `await zone.HandleAsync` 后才读下一条消息。因此当前连接一旦先收到这些unknown请求，就会被保存屏障阻塞，后续移动/攻击仍排在它后面。把保存移出场景锁本身不能消除这个连接上的等待。

药剂恢复不只拖当前普攻：`TryCommitPlayerHealth` 持场景门执行同步恢复事务；同场景其他需要该门的操作也可能等待。本轮日志没有其他玩家对照或完整锁时间分解，不能量化其他角色受影响时长。

## 源码已确认、实机触发链仍需区分的部分

旧资产事务退出会把该角色 `Loaded=false`，物品施用和恢复都走该事务入口；内存奖励准入又要求 `TryRead` 成功。这能解释恢复期间奖励退回commands10路径。实机日志已确认存在回退，但没有逐次记录Loaded/Paused及其最后失效来源，不能把每一笔回退都确定归因于同一写入。

13:56期间怪物58018也有 `monster-source-effect-damage-adapter-unavailable`，这是宏/能力接线缺口；不是本轮测得的PG等待原因，按对应战斗效果模块处理，不为单技能放行。

## 下一步修复范围

1. 按请求实际职责决定是否进入资产屏障；未识别消息应快速返回归档，不能为其等待资产事务。不能按本次几个消息ID加白名单，也不能猜未知协议并伪造成功。
2. 普通在线药剂恢复在内存调度和健康入口计算；消耗、可恢复日程与必要持久状态按统一资产职责保存。普攻不再先同步PG恢复，恢复也不能持场景门等待PG；保留刷新/到期/死亡和来源防重。
3. 旧事务后的角色资产快照在门外恢复，避免普通奖励反复退回事务路径；正常内存准入仍需版本/归属校验及有界背压。
4. 根据物品效果宏是否真的改变技能/属性进行资格判断，当前仅HP恢复族使用已有空属性贡献能力，不能因任何物品Buff存在就一刀切拒绝技能，也不能忽略未知效果。

本轮结论是实际服务器处理存在0.5–2秒级等待，并有额外技能拒绝。未做客户端帧时间采样，不能据此排除客户端渲染/网络的其它卡顿来源。


2026-10-12后续：上述四处已按[药剂内存与统一入口记录](../implementation/combat/combat-recovery-memory-20261012.md)修复、定向验证并于14:37部署。本页保留原日志证据和定位过程。
