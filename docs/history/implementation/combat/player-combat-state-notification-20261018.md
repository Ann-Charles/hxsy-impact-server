# 进入／退出战斗原生状态通知

2026-10-18，用户指出客户端缺少进入与退出战斗通知。本批仅处理公共 Map 战斗状态和已有 S63709 出口，不改变资产事务或增加周期数据库保存。

## 证据及实施

- 当前 Impact 样本/消息/bit18/原生文本与窗口路径见[协议正文](../../../protocols/player-combat-state.18.0.1.58.md)。远程预检TCP10秒超时；未找到可用远程插件控制或主机通道，未假称重启。重新预检本地127.0.0.1:13336成功，核对game.bin、base和完整输入哈希后另开只读批次。原请求未发送分析工具，无副作用重放。
- `SharedScenePlayerCombatState` 复用原攻击、技能、AI/仇恨关系，增加统一已提交伤害期限；`CommitHealth`覆盖普通/技能/周期/转伤及准确源神/召唤owner，非伤害属性重算和自耗不入战。默认5000毫秒是本地候选策略，非已确认静态字段或官服算法。
- 场景观察携带同锁的nullable战斗状态，共同操作占用时不提前发布；视图合并战斗、死亡、复活flags并只在变化/发送成功后推进。新lease初始化清残留战斗位，不把在线状态写入Profile或PG。
- 采集及友方/自体技能准备仍拒绝菜单退出，但不再被当作进入战斗的通知来源。旧菜单事实的InCombat字段仍兼容承载这些退出占用，不扩大解释为纯战斗协议事实。最后审阅补保留所有目标技能准备的原退出门，必要生产增量构建再次通过，日志 `work/tmp/combat-state-final-build-20261018.log`；不是重复回归或测试编译。
- 未按职业、怪物、技能或地图ID添加例外。当前其它玩家原生可见登记没有因此补齐；只通知原生已注册的自身，不向未登记actor推送虚构状态。

## 检查和运行边界

生产方案必要增量构建通过，0警告/0错误，日志 `work/tmp/combat-state-build-20261018.log`。9个修改文件reuse与选定文件空白检查通过，日志 `work/tmp/combat-state-reuse-20261018.log`。最后修改文件复检首次因未切换工作区TEMP产生uv访问拒绝（`combat-state-final-reuse-20261018.log`）；设置工作区TEMP/TMP后同一复用检查通过（`combat-state-final-reuse-retry-20261018.log`），原失败保留。没有编译/运行测试项目，没有新建测试身份或修改真实持久业务数据；新增行为待集中测试，不将编译当作玩法验收。

首次运行只读核对在本批构建之前已见多个服务RecoveryRequired（启动TaskCanceledException）；再次核对出现Login新实例Ready、Game未运行、Map排空和Gateway启动SocketException，说明共享环境正有其它启停。原件 `work/tmp/combat-state-runtime-before-20261018.json`、`combat-state-runtime-recheck-20261018.json` 保留；本批不并发强制结束、清owner或覆盖未知启停。

等待前轮启停结束、无管理进程在途且五服务已Ready后，复核运行Core/Protocol仍旧，执行本批正常排空、刷新pins、完整依赖部署和启动。首次down日志自动归档了先前Map实例a5dd5c07的历史crash-drain并保留`safelyStopped=false`；这不是本批将历史异常伪装为正常保存。当前实例均stopped=true/forced=false。随后保留友方/自体准备退出门的最后调整，再按相同步骤更新最终构建，没有测试或数据库迁移。完整记录见[部署记录](../../../history/deployments/player-combat-state-20261018.md)。

## 待集中测试

使用现有真实持久账号/角色，保留库存和进度：普通攻击、敌方技能、零伤吸收与周期伤害、源神/召唤命中对owner通知；不同地图同类机制；自体/友方施法和采集无入战；真实AI仇恨保持与返回释放、最后伤害5秒边界及重复伤害续期；每个变化一次、重复刷新不刷屏、其他状态位保留、死亡清位及复活不带旧状态；共同操作占用期间无提前发布，原释放后恢复；发送失败不提前推进缓存、重登/换角不继承旧lease；原生提示、伤害窗口与退出菜单实际画面。正常断线与Committed/Confirmed释放仍须准确核对，不强清归属。
