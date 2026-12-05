# 交付任务升级后断线：运行时属性回执缺失

## 已确认的现场与复现

当前 Impact `game.bin` SHA-256 为
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范资料继续读取 `work/runtime/sqlite/impact_client_18_0_1_58.db`。

运行日志 `work/logs/20261011/local-server-151540-562.out.log`：15:19:26 收到
C59378/3239 交付，之后没有 Zone 返回日志，15:19:27 World TCP 被客户端关闭。
这是 15:15:40 更新重启之后的交付故障。运行进程 PID38424 仍存活。
只读核对业务库：角色2的3239已经是 Completed/1，30295已扣除，等级6、经验616、HP522/522。
保持这些已提交数据，不重置任务、不补发奖励。

隔离复制更新前 SQLite 备份并使用当前武器、技能、冒险之路及任务服务重放3239，
稳定得到 `SharedSceneInstance.TryCommitPlayerHealth` 空引用（本批修复前第490行）。
异常时持久等级和场景等级已升级，工厂的 `baseline.level` 仍是旧等级；
`uncommitted-combat-core` 诊断撤销了可用Core，随后读取Core.MaxHp失败。
与现场一致的异常机制已复现；现场没有该堆栈，因为连接处理只捕获指定异常种类，
未捕获的连接Task随后被移除。现场完整调用栈的直接日志证据缺失，不能把隔离复现堆栈写成现场抓到的堆栈。

## 公共原因与修复

`AttributeBuildPlan` 是有意不写入JSON的运行时输入。原生任务按所有奖励宏执行后
重新读取JSON构造回执，丢失成长/装备/加点/冒险节点的构建计划。
此前只测不带完整生产服务的任务TCP组合，未覆盖任务升级与已有统一属性工厂一起运行。

- `NativeQuestStore.CreateCurrent` 提供具名的完整回执投影。
  在原SQLite事务内，从所有宏执行后的最终Profile与最终库存重建当前构建方案；
  核对持久等级、职业和攻防Core一致，仅恢复运行时计划，不覆写持久数值。
  复制Enchant观察器时保留投影，活动属性继续由scene gate内已捕获的不可变来源提供。
- `ValidatePlayerAttributeProfile` 在等级切换时拒绝已有工厂但缺少新计划的回执，
  调用者可在提交前失败，不靠空引用或旧等级属性继续运行。
- 任务日志区分已落库的 `quest durable commit` 与完成状态发布的 `quest committed`。
  发送失败不会重做事务。
- `LocalServer` 记录意外连接异常及堆栈后沿用既有清理链，避免连接Task静默丢失。

没有任务/道具ID成功例外，没有新增协议、静态资料语义字段或业务schema。
本次未新增IDA结论；沿用已有当前Impact消息映射和
[V15成长控制流程与当前经验实现](../character/character-experience-growth-20261010.md)的既有实现依据。
V15 ZoneServer样本 SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
GainExp `0xA05970` 只作为成长控制流程参考，不能充当Impact消息或字段证据。

## 定向验证与边界

新增 `QuestTurnInPublicationTests`：当前3239物品交付、3227对话交付均从临界经验升4→5，
再测3239不升级。使用当前职业炮、已装备武器、节点40/41及已分配属性点，
检查提交、一次升级、XP/面板/技能通知、属性Core等级/HP/来源、同连接后续请求、
后续3240开窗、防重领奖和重连恢复；接受任务和初始等级是隔离夹具，不声称验证这些任务的全部前置。
永久测试不依赖真实账号、业务库备份或现场角色ID。

同时定向联测NPC任务转交族、完整NPC转交TCP、冒险之路、Buff回收TCP、
采集掉落至NPC交付链、原生库存/货币/XP奖励、打怪奖励TCP。
活动属性测试不再断言投影调用次数，而验证真实攻击加成和新等级运行时输入均被保留。
复测入口 `server:quest:items:check` 已加入新的组合回归。

原始复现、修复后副本重放、运行诊断和定向日志保存于
`work/exports/18.0.1.58_21b311448cd9/quest-turnin-disconnect-20261011/`。
运行更新和最终结果在下方追加，客户端实机复测单独登记。

## 本批最终结果与运行更新

- 独立构建 `work/build/quest-turnin-disconnect/` 编译0警告/0错误。
  最终固定DLL的上述8组定向全部PASS；仅修改测试断言以验证真实输入而非getter调用次数，
  后重新执行原生任务组并核对最终产物。4个修改业务文件的 `server:reuse:check --files` PASS。
  未运行全量check、全量测试或历史审计。
- 15:37:51部署PID8244，运行快照
  `work/runtime/server/7991ded26f0a46a9899c53b0a49e6f82/Impact.Server.dll`，
  SHA-256 `8A3AFC50D4647082D223ADAB25092EFE384768DF2AA2CFE342D83BDE0FDEBB7E`。
  源码和测试程序集内的服务端DLL哈希一致，保留工作区已有其他有效改动，
  本批不替其他模块声明验收。
- 停服后SQLite在线备份API保存
  `work/runtime/sqlite/backups/impact-before-quest-turnin-disconnect-20261011-153751.db`。
  首次脚本在停服后即时进程检查退出，复核旧PID确已退出且四端口均空闲后，
  从已校验运行快照继续备份/启动，没有重做事务或覆盖运行数据。
- 15:38复核四端口6545–6548归属新PID、health ready、stderr为0；
  角色2的3239仍为Completed/revision2，等级6、经验616、HP522/522，30295未恢复。
  客户端重新登录恢复持久状态，交付后的下一任务可通过原NPC菜单重新打开。
  用户下一次真实交付及客户端画面尚待实机确认。
