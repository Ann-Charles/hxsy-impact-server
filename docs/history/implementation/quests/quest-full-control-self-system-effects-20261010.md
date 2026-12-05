# 3236完整领取链与2055本人系统子效果（2026-10-10）

## 当前结论

真实规范资料3236的`MC Event_TriggerEvent 2 1 0`已通过完整TCP领取、剧情和交付验证。
原先将隐藏系统子效果视为必须找到当前客户端ID才能接入，阻断过严；本批纠正该判定。
没有改任务根、跳过GiveBuff、补单任务白名单或手工修改真实角色进度。
该结论为自动验证；客户端画面的黑屏、过场表现与落点仍待实机验证。

## 样本与证据

当前Impact18.0.1.58，`game.bin` base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前任务、Buff、场景和线包依据现有只读Catalog与同版协议证据。
规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`未增加旧版ID或伪造系统定义行。

V15参考`ZoneServer` base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
规定的13336/13338 MCP检查通过，实际13338模块与输入哈希逐项断言。
以下地址仅属于该V15样本，作为候选业务控制流程，不当作Impact对象布局或当前ID证据。

- `AddSystemEffectData@0x8C64A0`完整构造窗口：`0x8CA5A7`写data+0x10=1，
  `0x8CA639`写data+0x14=0x20，`0x8CA640`写data+0x2E4=2。
  **纠正旧记录：kind=1、flags=0x20，另外的显示标志=2；不是kind=0x20、flags=2。**
  `+0x302` WORD=2仍保留为未知元数据，不猜成层数上限。
- `DecodeEffectCommand@0x8B46C0`完整2055生成子效果概率100、时长120十分秒、继承等级；
  子效果在Magic后、后续NoBuff之前执行，追加父级禁止重复策略及NoDodge。
- `CEC_AttrAntiStunRate::Init@0xAC7C80`保存WORD50；CanExecute `0xAC7B70`限定双方玩家或
  特定其他生物类别。Execute `0xAC7C30`返回true，Rollback `0xAC7C40`无操作。
  `CEffectFactory::Execute@0x45F810`只调用命令CanExecute和Execute。
  本批保留50元数据，没有将其解释成当前50%抗控制数值。
- `CEC_StateNoDodge::Execute@0xB35140`返回true、Rollback `0xB35150`无操作；
  `CanExecute@0xB35100`要求有效存活目标。本人的现有控制资格覆盖此判定。
- `CEnchant::IsHideIcon@0xB49940`读取data+0x2E4位2或实例hurtType位0x1000。
  `ILifeEntity::AddEnchant@0xA37F60`在`0xA38043/0xA3804A`命中隐藏判定后返回，跳过即时Buff通知。
  `ILifeEntity::GetUpdateEnchants@0xA3E120`完整函数也过滤IsHideIcon，仅收录非隐藏有效实例。
  所以该生成子效果既不进入即时发布，也不进入全量恢复列表。
- `CEC_EffectNextID::Invoke@0xAF5270`忽略子效果拒绝而返回成功；Rollback `0xAF5D00`无操作。
  子效果到期独立于父效果撤销和自然到期。

原件在`work/exports/18.0.1.58_21b311448cd9/quest-2055-20261010/`：
`system-construction-window.json`、`factory-execute-command.json`、
`life-add-enchant-asm.json`、`get-update-enchants.json`等。
另行获取的`enchant-mgr-add-asm-full.json`按原MCP metadata的同端点download URL恢复547条完整指令；
初始截断页、错误地址辅助函数及反编译失败不计作成功证据。

## 公共实现与范围

编译器按2055能力生成类型化`CandidateGeneratedSystemEffectCommand`，不分支任务/物品ID。
公共Runtime保留本人资格、概率消费、继承等级、独立12秒到期、父级禁止重复、事务回滚和实际命令顺序。
生成实例使用服务端业务枚举，没有当前客户端uint ID；因此不会进入公共Buff线包、已知当前Enchant集合或静态资料库。
正常45132父Buff仍复用原公共状态出口，并实际施加/撤销移动、攻击、施法控制。
事务预检捕获生成资格，执行时使用同一结果；已知子拒绝不拒绝父级，未知资格整图拒绝。

正式适配器仅给当前已登记玩家的本人施加提供该资格。
异体玩家、其他生物和PvP等未映射对象仍返回可定位缺口；外部仅有父Buff的投影不能冒充完整生成图。
不是宣布全技能完整2055或抗连续控制数值已完成。
任务剧情队列仍使用原始MC根、schema17事务收据和公共SceneEventExecutor。

## 定向验证

`QuestSceneEventTests`已删除旧的根25替换fixture，直接使用规范任务3236及根2闭包：
事务异常回滚、重复领取拒绝、延时根2、S17501父Buff、移动门控、NPC动作分派、
事件25黑屏S21882、事件23过场S8155、事件4传送及位置保存、控制到期、NPC Ready与TurnIn均通过。
同图区域22中心206.033/346.401仍为明确的本地候选落点，不宣称复现导航/随机落点。

系统控制定向验证覆盖：准备阶段无副作用、提交失败回滚、只有父级原生发布、子等级与12秒生命期、
重复拒绝、异体缺资格拒绝、父到期后子保留、已知子拒绝仍保留父级、后续NoBuff执行顺序和父撤销不回滚子。
编译与直接受影响技能/移动联测结果见本批日志；未运行全量检查。

日志：`work/logs/20261010/quest-2055-build-final.log`、`quest-2055-directed-final.log`。
最终构建0警告/0错误；本批5个相关组通过：任务事件TCP、公共效果生命周期、
当前本人技能公式、正式目标技能会话及升级/重连、2055移动控制。
8个本批修改服务端文件的`server:reuse:check --files`通过，未运行全量检查或全库审计。

## 本地运行更新

23:19更新前核对运行指针未变，SQLite在线备份保存到
`work/runtime/sqlite/backups/quest-2055-before-20261010-231945.db`。
schema仍为17，真实角色2没有3236记录；本批未修改真实任务进度。
独立运行副本`work/runtime/server/5880860952ae4a1f8157c608d089c647/Impact.Server.dll`，PID37612，
SHA-256 `99ec683f02a413aa9c6f7159c49d0ce7c1c9cd074588295a6d83073d6788fd03`与本批构建一致。
6545/6546/6547/6548监听属于同一PID，stderr为空；场景和普通战斗tick正常启动。
启动日志`work/logs/20261010/local-server-231946-044.out.log`。
自动任务链验证通过，用户可重连后按原任务入口领取；实机画面与后续任务单独验收。
