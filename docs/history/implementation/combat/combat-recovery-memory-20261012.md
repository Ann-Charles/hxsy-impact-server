# 药剂内存恢复、未知请求和奖励入口修复

2026-10-12。对应[13:55–13:56战斗日志定位](../../validation/combat-latency-log-review-20261012.md)。按用户授权完成四处同类入口修复，不扩大到其它战斗宏或高价值业务。

## 已确认的实现

- `ItemUseStore`普通回血族复用同一份纯使用/恢复算法，在线接入`CharacterAssetCoordinator.Mutate`。扣药、同组冷却、同效果刷新、剩余次数和下次时间都属于角色资产序列；冻结批次与库存一起提交，重试使用原批次ID。SQLite兼容/离线恢复复用算法并保留原事务原子性。未支持或混合效果仍拒绝，不按物品ID放行。
- 当前HP及临时上限由场景健康入口提供。内存路径不触发HP checkpoint，不持场景门等待PG；角色快照中的HP可以落后于伤害，因此在线投影只校验成长/装备基线并采用当前场景HP。资产状态保留持久属性输入，后台保存不覆盖实时HP或临时上限。无到期tick不增加保存序号；死亡/满血仍消耗到期次数。显示来源统一按角色/效果键，刷新及重新加载不会发生行ID与临时ID碰撞。
- Zone先按完整已实现请求族分类，再决定屏障。未知消息直接返回既有归档入口，不等待角色资产、奖励或任务保存，也不猜协议/回成功。普通药剂与普通购买复用内存准入，只持短会话门。已实现请求族新增时需同步维护`ZoneSession.Routing`。
- 活跃角色快照失效时，奖励工作者在场景/会话门外重新加载，再走公共内存奖励及后台批次。加载/有界准入失败保留原意图和掉落，不改走普通SQL结算。无在线负责人时的启动恢复，以及旧负责人已保存后的防重回执解析，仍保留数据库恢复路径。
- 纯HP恢复的类型能力随`ItemBuffState.HpRecoveryOnly`传递，资格和施法提交两阶段复用同一检查；未知物品效果不因存在Buff被忽略。当前纯回血族继续使用空属性贡献撤销/同步入口，不进入额外增伤算法。
- 周期恢复可在普通资产保存未完成时推进；兼容事务引起的快照重载发生在会话门外。两张已有表`character_item_recoveries`、`character_item_cooldowns`补入同一资产归属/版本触发器，防止绕过归属或用旧版本覆盖计划。无运行数据迁移。

## 对应验证

七个不同定向组通过，零编译警告/错误，12个修改生产文件`server:reuse:check --files`通过。公共入口：`uv run --frozen task server:recovery-assets:check`；本次各组分阶段运行后复用结果，部署不再次运行此Task。

| 验证组 | 结果 |
| --- | --- |
| PG memory recovery health bounds, cooldown refresh, expiry and reconnect | 临时HP上限不进入持久属性；当前伤害、冷却拒绝、重复时间、两效果刷新、死亡到期、保存/重连均通过 |
| PG potion memory recovery, unknown routing and skill isolation during blocked save | 当前资料10534真实C21783在PG角色行阻塞时约50.6ms完成；纯回血Buff下真实51501施法、首击及一次耐久仍完成；44639/44069未知请求立即返回；计划/冷却与库存保存成功 |
| PG deferred combat assets, ordered purchase consumption wear XP drops pickup and journal replay | 原购买/扣物/经验/掉落/拾取、防重及负责人更换恢复通过；新增失效快照重载后收到内存奖励preview，未退回普通SQL路径 |
| PG character asset versions, owner fencing, batch replay and legacy writer refresh | 新触发器兼容既有版本、归属、回放及严格写入重载 |
| PG encrypted item recovery, Buff, cooldown, inventory and reconnect | 原生加密请求、Buff出口、冷却、库存、重连兼容通过 |
| Item use atomic consumption, durable recovery, cooldown isolation and rollback | 共用纯算法的SQLite/离线事务、时间边界、死亡/满血、刷新、失败回滚通过 |
| Item use capability routing, whole-effect rejection, reusable cooldowns and normal/batch currency | 原恢复/可重复使用/其它物品路由及整体拒绝边界通过 |

阻塞PG联测中的首次技能处理约433.9ms，属于测试进程的冷资料/能力准备时间；证据仅证明它未等待尚未完成的资产事务，并不据此宣称所有技能处理已达到毫秒级。原有严格丢弃请求仍等待前序持久化，这是明确的资产屏障，而非未知消息或药剂所占用。

## 保留边界

普通异步药剂沿用普通购买的未保存窗口；PG WAL只保护已经提交的批次，当前尚无覆盖所有普通资产操作的统一应用WAL。正常离线沿用健康checkpoint/资产drain，异常退出可能损失最后一批普通操作。商城、充值及其它高价值事务未降级。怪物效果适配缺口、其它严格业务持锁I/O及客户端帧时间问题不属于本次已修复范围。

## 运行更新

14:37停服后显式安装恢复/冷却表的资产归属与版本触发器；复用最新完整服务端构建和依赖，14:37:42就绪。PID33540，6545–6548全部由该进程监听，health为ready，stderr为空；启动日志确认角色资产模式启用。

运行副本：`work/runtime/server/21cc677105634c4092affe07e8b43237/Impact.Server.dll`。SHA256：`6F5BE0C524F421B670E49688E2A1A99A1C648BC254D0BB067FC0FC181B112B1F`，与复制源一致。运行日志：`work/logs/20261012/local-server-143726-830.out.log`；部署身份：`work/exports/combat-recovery-memory-20261012/deployment.json`。部署阶段未重复测试、迁移运行数据或用生产角色做功能探测。喝药后连续普攻/技能及画面反馈待用户实机测试。
