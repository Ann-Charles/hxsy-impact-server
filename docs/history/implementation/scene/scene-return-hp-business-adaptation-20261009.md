# 普通生物返程完成后的共享HP恢复候选

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../combat/combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。已实现：普通AI返程完成后，存活且未设置候选跳过恢复标记的biology
恢复到当前共享 `MaxHp`，并清除本次威胁。返程开始和途中保留受伤HP；死亡、未知返程策略
或跳过恢复标记不回血。当前真实客户端的返程表现仍待实机验证。

## 证据与候选边界

V15独立样本为 `ZoneServer`，base `0x400000`，输入SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
旧端 `CAIFSMReturn::Update` 在 `A835AA` 检查BiologyData `+94` 的mask `0x04`；
未设时 `A83C95` 调GetMaxHP虚槽 `+584`，即 `94AF40→MaxHP@980940(this,true)`，写actor HP `+320`。
邻接 `A83CAC` 恢复的是BloodArmor，当前没有完整对应资料和协议，不作为SP或HP的一部分实现。
旧端恢复还伴随部分enchant/冷却处理；本次没有复制这些未映射业务。

完整旧端控制流与MCP方法见[Hunt/Return重建](../../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md)
及[普通攻击执行研究](../../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md)。本次接入复用这些
已保存的MCP结果，没有新增IDA操作。普通攻击研究的新索引为
`work/exports/v15-server_ff7e039fe330/ordinary-attack-runtime-20261009/evidence-index.json`，
SHA-256 `f765ba3219b14765b181343485e1545fee8f29c3dc1f3de275c30a500f7698ef`；
其中48份新响应和26份复用证据分别保存哈希，包含返程HP实际getter/消费者。

当前Impact样本 `game.bin` 18.0.1.58 SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
资料仍由规范SQLite、现有ClientSceneCatalog和原始client_id读取，不另建运行定义来源。
当前Biology原列12的uint64布局已核对；其mask `0x4000000000000` 对应旧业务
`SkipReturnRecovery` 是明确V15候选解释，未宣称当前服务端flag语义已确认。
当前模板HP原列21已映射；共享MaxHp仍使用创建时已验证基线或已有本地fallback，
没有套用旧MaxHP动态属性算法。

## 共享提交与协议

生产变更仅位于 `SharedSceneInstance.UpdateActors`。仍在同一 `gate` 内处理：

```text
before = ai.State.ReturnCompletions
按已有目标/时钟推进AI
if ai.State.ReturnCompletions > before:
    清除该biology威胁
    if actor.Kind == Biology && actor.IsAlive && !SkipReturnRecovery:
        CommitHealth(actor, actor.MaxHp, actor.MaxHp, killer: null)
更新权威位置、motion和AI state
```

完成依据是controller单调增加的完成计数，进入Return或仅观察到Roam均不能触发恢复。
已经位于合法返程目标时，controller可在同一权威时刻完成，恢复也在该完成提交中发生。
死亡冻结不增加完成计数；未知返程能力进入Hold，不制造完成。完成后的威胁清除沿用原业务，
不依赖是否需要HP恢复。

`CommitHealth` 在HP实际改变时更新共享版本；HP不变不产生健康增量。后续同一时刻的
重复Snapshot或不同观察者无法重复消费同一次完成，因为controller状态与HP已经存入同一共享实例。
位置/AI/motion改变仍可能独立更新共享版本，不把这些正常变化误作二次回血。

无需新RMI或transport入口。已有 `ZoneSceneRuntime` 比较最终HP与各连接最后已发送HP，
用当前已确认的S53742发送signed实际增量。恢复发生在到达时，HP先于已有速度/Stop目标校正发送；
死亡仍沿原HP→必要Stop→Remove顺序。alive AOI移除只改变该连接视野，不影响共享HP。
视野重入、晚加入及重新登录从同一权威snapshot编码HP，不重新加载出生基线。

## 回归验证

`SharedSceneAiTests` 覆盖：

- 追击中与Return开始/半程仍90/100，合法到点才100/100；保留巡逻游标并继续恢复后的巡逻。
- SkipReturnRecovery仍90/100；Return途中死亡保持0，未增加完成计数；未知策略保持90并Hold。
- 已在birth的近距离目标退出，在同一时刻完成并恢复；没有伪造攻击结果。
- 三次重复共享观察完全保留完成后的HP、actor集合和scene版本，目标身份已清除。

`ZoneSceneRuntimeTests` 使用两条独立加密TCP连接观察同一生物：伤害各收到一次−10，返程开始
仅收到return目标，半程无HP包，到达后各一次+10，且顺序为HP→walk speed→Stop。
重复Refresh无HP或版本增量。一连接移出视野仅Remove，另一连接保留状态；fade延迟后重入
和同actorId换lease重登均沿用恢复后的100/100，旧lease不能继续发包。
既有移动中死亡HP→Stop→Remove和alive AOI退出回归继续保留。

规范S002测试仍明确断言兔子40323受伤后130/140；追击不扣新HP，合法Return完成后140/140。
AOI重入和重登保留恢复后的140/140、当前普通等级3及独立wire字段策略。

本次三个修改文件的局部 `dotnet format whitespace` 退出0。已启动的必要C#测试使用独立
`work/build/return-hp-20261009/`，restore/build/runner退出0，日志
`work/logs/20261009/return-hp-server-test.log`。父任务统一check日志为
`work/logs/20261009/ordinary-ai-combat-b12-check.log`，最终退出状态由父任务记录。
没有重新启动服务、开启普通攻击、写运行数据库或提交/推送。
