# 任务、经验成长与玩家死亡运行更新

日期：2026-10-10；当前版本：Impact `18.0.1.58`。本页记录已有模块实现的集成与运行更新，
不新增协议取证，也不把自动验证或服务启动登记为客户端实机通过。

## 问题与解决范围

旧运行快照没有任务3227点击入口和本批玩家原生死亡同步，业务库仍为schema11。
本次运行更新纳入以下已实现子链：

- 任务3227：window9只读打开卡片，window1接取，合格NPC对话完成目标，window2交付，
  保存奖励及复活点，重入恢复已有状态；任务3234的经验奖励同事务消费。
- 普通经验与成长：当前64位余经验、C_Level阈值、资格限定的普通成长、装备属性及在线缓存提交。
  普通1..100、一次一级和余量钳制仍为本地/V15候选，不提升为当前官服算法证据。
- 玩家死亡：HP/result、权威停止、原生死亡flag及死亡菜单的有序发布，死者移动、跳跃、普攻和技能门槛，
  准确租约与重复通知隔离。此次不实现复活请求或死亡角色重登安全点复活。
- 资料消费：KFM动作SQL扩展及当前经验阈值字典已在规范资料库登记；消费者按原始ID读取。

业务证据与限制分别见[3227点击修复](quest-click-3227-network-20261010.md)、
[经验消费与成长](../character/character-experience-growth-20261010.md)、
[玩家死亡修复](../combat/player-death-repair-20261010.md)和[动作SQL入库](../../research/impact/client-model-action-sql-20261010.md)。
共享入口登记、schema12迁移和任务会话组装均已纳入本次构建。

## 验证记录

既有定向结果保留，不因功能交付重复执行：

| 范围 | 实际结果 | 日志 |
| --- | --- | --- |
| 任务迁移、相关旧版本夹具、动作SQL | 14组均获得通过结果；首次KFM读检查与补库窗口重叠失败，原失败保留，窗口结束后仅重跑该组通过 | `work/logs/20261010/quest-migration-registration/` |
| 经验、奖励事务、属性缓存、升级战斗TCP及RMI | 同构建14组定向通过，0警告/0错误，374份源码与测试前后指纹一致 | `work/logs/20261010/growth-quest-integration/` |
| 玩家死亡及直接受影响场景/战斗/移动 | 4组定向通过，编译0警告/0错误 | `work/logs/20261010/death-integration/` |
| 3227实际点击载荷、接取/NPC/交付/重入 | 既有任务组包含新TCP子链，通过；最终编译0警告/0错误 | `work/logs/20261010/quest-lifecycle/quest-click-directed-02.log` |

用户最新要求功能交付只检查对应模块，交叉改动只补直接受影响链路；总负责人同样遵守，
不因集成、运行更新、阶段收口或提交自动启动全量检查。
此次按旧规则已经启动的全量检查在新要求处理前已结束，exit0，119个公共注册组均有PASS、无FAIL；
145条PASS日志包含内部明细和其它工具结果，不当作145个服务端注册组。
该既成结果原样保存，不继续或重复全量检查，日志为
`work/logs/20261010/task-growth-death-runtime/full-check.log`、`verification-final.json`。

本次构建前登记760份项目文件指纹，运行更新前仅五份协作规则/导航文档因用户新要求改变；
编译源码、Task及RMI数据未变。服务端定向构建0警告/0错误，日志为同目录`runtime-build.log`。
规则文档仅对修改文件执行格式检查，不运行全量pre-commit。

## 已确认：运行与数据库

旧服务PID53828已通过项目脚本核对命令行并停止。停止后用SQLite一致备份保存真实业务库，
再从已构建DLL创建独立运行快照；没有手工设置真实角色经验、等级、物品或HP。

| 项目 | 本次核查结果 |
| --- | --- |
| 新进程 | PID51960，2026-10-10 12:55:46 +08:00启动 |
| 运行DLL | `work/runtime/server/9f42123b8c284eb68aca66ae6041bb2a/Impact.Server.dll` |
| DLL SHA-256 | `5254fc6b993af10c3d85167e8da7b81518cbe91b266ef9c0d7f5eb54ddeb2148` |
| 就绪 | 12:56:07记录场景ready及登录/World/Zone监听；同一PID监听6545/6546/6547/6548 |
| 日志 | `work/logs/20261010/local-server-125546-821.out.log`；对应stderr在核查时0字节 |
| 业务库迁移 | schema11→12，25张原表的结构及完整行摘要保持一致，新增2张空任务表 |
| 新表 | `character_quest_objectives`、`character_quest_event_receipts` |
| 完整性 | 迁移前后quick_check及foreign_key_check通过 |
| 一致备份 | `work/runtime/sqlite/backups/task-growth-death-runtime-20261010.impact.db` |
| 备份SHA-256 | `93ae007668fd8b3d79bf06c28abcd709d30263bb254ffc79057fcb6d62309e4f` |

运行核查原件为`work/logs/20261010/task-growth-death-runtime/runtime-ready.json`。
逐表摘要在`work/tmp/task-growth-death-runtime-20261010/business-database-before.json`与`business-database-after.json`。
首次启动中的只读快照仍为schema11，保留为`business-database-startup-pending.json`；
就绪后另取schema12快照才进行迁移比较，不把启动命令返回当作迁移完成。
上述PID、端口及摘要仅描述核查时刻，不保证后续进程状态。

## 待验证与后续范围

任务卡/追踪/NPC标记、经验条/升级表现、原生倒地/死亡菜单仍待客户端复测。
任务复活点已能保存，复活请求、地点/费用、死亡Buff清理及死亡角色重登1血安全点复活尚未计入本批。
其它任务家族、3261 close/buff/装备奖励、kind1及S18443集合保留缺口，不宣称完整新手任务完成。

运行更新完成，本批源码冻结解除，后续死亡→复活及相关跨模块改动可按用户授权直接处理并记录。
采用最新自主协作规则，不发送例行交接、登记请求或释放回执；下一批只验证相关模块及受影响链路。
