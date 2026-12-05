# 死亡奖励 PG 往返收敛（2026-10-12）

用户授权优化死亡掉落/奖励切换PG后的延迟。本轮是当前C#事务实现优化，不新增Impact字段或V15算法结论；继续读取既有当前版本只读Catalog。持久化遵守[高价值事件约束](../../snapshots/20261016/project/high-value-event-persistence-contract.md)，不延迟确认资产、不将旧SQLite恢复为业务权威。

## 已确认的瓶颈与实现

奖励仍实时写库：经验、入包/落地物品、死亡防重回执及经验倍率审计在有界批次的一次事务中提交，提交成功才更新内存和发送通知。现有死亡批次及地面投影见[上一批](../services/business-high-frequency-write-optimization-20261011.md)、[场景掉落投影](../tools/postgres-login-ground-optimization-20261011.md)。

旧SettleBatch虽只有一次Commit，但每个死亡仍重复读取完整库存、查询/插入回执和插入审计；有实时属性时经验初始投影和每笔永久/实时重建也重复读取库存。公共AddItems此前入包前后各读库存，容器和实例各是一条查询。远程PG使这些串行往返成为等待。

- `InventoryStore.RewardBatch`在已锁定角色的同一事务内读一次库存。每次成功的公共入包按实际UPDATE/INSERT结果生成下一份快照；INSERT通过RETURNING取得真实实例ID。失败不替换快照，公共DeliverOrDrop先回滚部分堆叠，再落地，下一笔继续使用正确状态。不是跨事务/会话资产缓存，没有新增库存权威。
- 普通AddItems也复用同一AddDelivery算法，取消入包后的整份重读；不另写奖励专属堆叠或扣物SQL。其他库存入口保持原有职责。
- `CharacterExperienceStore`批次允许内部传入该事务的当前库存来源，永久和实时属性仍通过原重建器计算，每笔经验仍独立执行升级、截断和回血顺序。公开单笔/批次入口保持原签名，未传事务快照的调用者继续读取权威库存。
- 死亡回执用一次参数化多行INSERT ON CONFLICT DO NOTHING RETURNING预留；仅对本事务新插入的incarnation结算。唯一输入按incarnation排序，业务执行顺序仍按原死亡输入。同批重复只结算第一次，已提交重复不重抽、不重审计；最终资格失败时预留行与资产一起回滚。
- 经验审计复用公共AuditRewards，一次多行INSERT保存每个新死亡的原值、倍率后值及配置修订；单笔AuditReward也调用此入口，审计行没有省略。
- 批次回执记录DatabaseCommands和PersistenceMilliseconds，会话写脱敏日志。命令数是公共BusinessCommand调用次数，不包含连接准备、Begin/Commit等驱动操作；耗时包括本次Store租用连接至提交，未包含外层HP checkpoint、任务奖励、请求排队或通知。

## 锁与技能的边界

`ZoneSession.HandleAsync`持operationGate，先CreditQuestDeaths/CreditMonsterDeaths再HandleCore；250ms恢复tick也持该门。成长提交经`TryCommitPlayerWeaponAttributes → TryCommitPlayerHealth`，在共享场景gate内调用数据库回调。因此一次奖励的PG等待可以挡住本人的下一技能，也可能挡住同场景其他战斗。

本轮减少这段持锁事务的数据库往返，**没有把数据库等待移出会话门/场景锁**。任务死亡链、外层成长前读取及HP保存屏障也没有合并进本轮事务。完整异步解耦需要另行处理场景状态版本、并行受伤/死亡、升级回血与属性变化、提交结果未知和断线恢复，不能直接去锁或先发布尚未提交奖励。现状问题登记见[数据库问题](../tools/database-operation-issues-20261012.md)。

## 定向验证

入口：`uv run --frozen task server:death-rewards:check`，仅10个对应组，PG使用夹具生成并清理的独立GUID schema，不写运行schema。

新增SQLite和PG夹具实际比较1笔与16笔纯经验奖励的命令次数：两者均9次（含配置审计、实时属性和一次Profile合并），不再随死亡数量线性增加。PG本次16笔采样336.363ms；首笔冷启动832.280ms含首次计算/JIT，不把两者作为加速比例或整体技能延迟。SQLite采样分别515.031ms冷启动、43.667ms，亦不作数据库速度横比。

最终回执锁序调整后重新编译并复核新增SQLite/PG两组：PG16笔359.652ms、命令仍9次，首笔冷启动681.440ms；SQLite16笔44.462ms、命令仍9次。见`final-reservation-tests.log`。最终构建0警告/0错误（`build-final.log`），Task解析及指定文件diff检查通过。

覆盖16笔逐次升级、并发重复与同批重复、完整倍率审计、部分堆叠失败后下一笔继续入包、满包落地投影、真实实例ID和库存字段一致、最终资格拒绝全部回滚及合法重试。既有PG高频写入/批次及PG场景投影组通过；库存、商城领取、任务库存/货币和死亡奖励TCP直接依赖通过，保留原防重、满包和重连断言。当前资源真实图纸创建和经验成长组通过。

日志：`work/logs/20261012/death-reward-pg/pg-tests.log`、`dependencies.log`；独立构建`work/build/death-reward-pg-20261012/`。5个修改生产文件server:reuse:check通过，无新资源字段确认，不运行资源库历史审计或全量测试。

未更新运行副本、未重启游戏或GM。本轮成果需运行更新后生效；实际技能排队分位数和多人负载没有验收。
