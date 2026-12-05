# 后续任务3236接取阻断与任务场景事件入口（2026-10-10）

## 后续修复结论

真实规范资料3236根2已通过完整TCP领取、剧情控制、NPC动作分派、黑屏、过场、
传送及交付；测试不再替换接取根。隐藏系统子效果改为有资格的服务端生成状态，
没有向当前客户端发送旧版ID。具体证据、公共实现及剩余边界见
[完整2055本人控制修复](quest-full-control-self-system-effects-20261010.md)。
下文保留上一阶段阻断及根25隔离验证历史，不作为后续当前状态。
实机视觉仍待验证，运行更新另记本页末尾。

## 前一阶段结论（历史）

**上一阶段真实3236未修好。** 用户此前3235已交付，3236接取脚本为
`MC Event_TriggerEvent 2 1 0`。旧入口未注册MC；本批通用入口和事件后继已实现，
但完整预检仍在事件2的`Event_GiveBuff 13 0 45132 10`拒绝：效果45132含三项全开的2055，
当前程序诊断`control-antistun-start-child-needs-current-mapping`。
没有删除这个分支、按任务ID放行、改真实任务为事件25或手工修改真实角色进度。

任务3236仍留在未接取状态，不能把下述隔离测试计作实机修复或完整3236验收。
本模块未执行运行更新、重启或真实账号库迁移；其他模块可能纳入共享工作区构建，
运行身份以`work/runtime/local-server.json`及对应更新记录为准，不沿用开始研究时的PID。

## 样本与证据边界

当前Impact18.0.1.58模块`game.bin`，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范资料仍只读`work/runtime/sqlite/impact_client_18_0_1_58.db`，从原始client_key/场景section查询。

V15参考模块`ZoneServer`，base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；
`MissionServer` SHA-256
`b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`。
分别使用13338/13339独立MCP，当前客户端为13336；本轮均先执行指定端口ida:check并核对模块/哈希。
V15仅供控制流、动作参数和时序候选参考，不作为当前消息布局、系统ID或客户端算法证据。

原始job和结果位于
`work/exports/18.0.1.58_21b311448cd9/quest-event-accept-20261010/`。
无效工具名strings_regex、失败的py_eval指针读取以及有限字符串空结果不作为语义证明；
工厂/reader与反编译失败函数的指定汇编页分别保存，不将局部汇编页计为完整函数还原。

## 当前任务资料与完整事件图

3236 StartNPC10213，3235 done前置；接取MC根事件2延时1秒。
资料闭包如下，每支首先检查当前任务3236 active/ready、本人选择器13：

```text
MC -> event2 (+1秒)
  GiveBuff(13,0,45132,10秒)
  MonsterAction(placement9,822,dialogue20216,3秒,0,0)
  TriggerEvent(25,+2秒)
event25
  BlackOut(text20652,3秒)
  TriggerEvent(23,+5秒)
event23
  PlayCutScene(NewcutsceneEV_002_05,13,0)
  TriggerEvent(4,+1秒)
event4
  Transport(map2,area22,0,0)
```

当前normal_area的候选关联将area22连至event_area15，中心XY为206.033/346.401。
同图中心落点是明确本地候选，未声称随机范围、碰撞修正或跨图传送完成。
当前3244的MC根33及其单步同图传送通过静态完整预检，仍不等于3244实机验收。
3237 CheckBuff45134等后续目标缺口没有被此批自动解决。

## V15候选调用链与当前协议证据

MissionServer `MC_Command@0x552100`负责脚本命令输出；
`TC_Event_GiveBuff@0x560170`、`TC_EventBlackOut@0x55ECB0`、
`TC_Event_PlayCutScene@0x55E1E0`、`TC_Event_Transport@0x55C970`处理相应动作。
ZoneServer `PlayBlackOut@0x619B20 -> CharacterPlayBlackOut@0x9D4F10`，
使用`2+sum(seconds+2)`的总时长候选；
`PlayCutScene@0x619A00 -> Character@0x9CF0B0`类型1及首次播放标志候选；
`TransportArea@0x8FAB30 -> TransportCharacterToArea@0x5F8980`关联区域并选择位置，
`QueryEventArea@0x60CBC0`为旧注册索引查询，不复制其打包ID到当前。

当前消息ID之后body由同版factory/vtable reader直接核对：

| 身份 | 当前factory/reader VA | 当前body |
| --- | --- | --- |
| Zone730/S21882 | `0x1410D0C90` / `0x14112AC00` | u32 context、u32 duration、u16 type、u32 count、count组(u32 textId,u32 seconds) |
| Zone741/S8155 | `0x1410E5D20` / `0x141137EB0` | string16 file、u16 type、u8 flag |

其handler为`0x141173DD0`/`0x141173FB0`，分别分派主虚表1648/1664。
宽度和顺序已确认；业务字段命名、context0、type/flag及播放总时长使用V15候选，实机尚未验。
另查S14600 reader`0x141131580`为u16列表再u32，S47983 reader`0x141134390`为四u32再u16；
二者没有作为XY包复用。传送提交后仍使用当前公共位置确认与Stop出口。

## 通用实现与事务边界

`QuestNativeRules`注册接取/奖励动作阶段MC的严格TriggerEvent子集，
`ClientQuestSceneEventCatalog`按StartNPC确定唯一原始地图/场景，递归预检所有后继。
不支持的动作、引用缺失、多义来源和循环都拒绝整个图；限制64定义、每事件64动作及最多1024回调。
事件仍复用SceneEventCompiler/Executor的完整预检、AND短路与动作顺序，调用方按能力隔离。

接取记录与`character_quest_scene_events`根收据在调用者同一SQLite事务提交，schema16→17。
提交前会话再确认本人lease、活着、原地图、位置持久化和Buff公共执行器资格。
断线后的未结束根从新lease重启；仅允许控制/显示/同图位置类，不包含物品或奖励重放。
已完成根先保存完成标记再发送，发送失败不重做已提交奖励事务。

SceneEventSchedule以**实际派发时刻**加子延时，保持同期限顺序；一次tick只派发一层，防止递归重入。
Buff复用场景公共effect owner及CurrentOrdinaryEffectBuffBindings，不另建图标Buff。
NPC动作复用场景gate/journal；同图传送先保存公共位置检查点，再改场景XY并取消本人战斗等待。
失效lease/死亡不会在旧上下文继续执行。

NPC开窗新增诊断：确实满足接取前置但被完整能力预检拦下时，日志记录任务、阶段、slot及具体缺口，
发送原生失败结果，不再静默回落普通NPC对白。诊断前置方法不能生成领取计划。

## 未闭合的2055系统效果

V15 `DecodeEffectCommand@0x8B46C0`全开2055生成Start AntiStun子效果并追加NoDodge/父级不重复策略。
V15 `AddSystemEffectData@0x8C64A0`启动生成它，其样本静态ID18位于`0xF07A18`。
当前C_Enchant/C_Parameter没有对应18资料行；当前Buff缓存可保存缺失模板的正ID，
不能据此把V15的18发给当前客户端。
V15 AttrAntiStunRate Execute本身不改属性，真实统计消费者和当前系统身份仍未闭合。
详见[系统子效果研究](../combat/skill-control-system-effects-20261010.md)。
这既是任务45132又是同类完整2055的共同依赖，不做单任务成功例外。

本批追加`CEC_StateNoMove::Execute@0xB35970`的完整227条汇编（cursor.done=true）；
反编译失败以原件保留。它递增NoMove计数、通知并停止移动，未直接消费AntiStunRate，
因此这条追踪没有闭合系统抗连续控制统计路径，不据此删子效果。

22:42左右只读检查运行指针已由其他更新推进至PID14412，运行DLL包含QuestSceneEventStore、
业务库schema17，真实角色2仍只有3235 Completed、没有3236记录。
这些是该时刻运行快照观察，不是本模块执行了部署，也不是3236接取成功。

## 定向验证与限制

隔离构建输出`work/build/quest-scene-event-tests/`；日志位于
`work/logs/20261010/quest-event-accept/`。未运行全量测试或全库能力审计。

- 新任务事件组通过：真实3236保持拒绝且任务/根收据未改变；真实3244静态预检通过；
  故意的事务校验异常回滚任务和根；调度使用实际时刻并不提前触发子事件。
- TCP隔离定义**明确把3236接取动作替换为根25**，仅验证当前后继25→23→4的黑屏、过场、
  位置保存/通知、收据完成、NPC Talk/Ready/交付；规范库和真实任务未改。
  该fixture无法证明事件2的GiveBuff或完整3236成功。
- 共用事件编译/执行器组与任务库存/货币生命周期组通过。
- 新schema迁移及RMI注解组通过；迁移旧库fixture补删schema17表以恢复真实旧布局，
  未用IF NOT EXISTS隐藏生产迁移冲突。
- 正式目标技能链的联测首次在fixture建场失败：当前生成器人口扩展后，同布置有多个actor。
  本批将该技能fixture的普通AI目标明确限定为单体静止目标，非AI复现保留原始路线；
  人口/巡逻资格仍由各自测试验证。复测`adapter-final-2.log`通过，包括正式技能、原生TCP、
  首击磨损及升级/重连；前两次失败日志保留，不算通过次数。

最终构建0警告/0错误；上述6个直接相关组分批通过，18个修改服务端文件的
`server:reuse:check --files`通过（未确认新语义字段，因此未执行全库--database审计）。

该阶段实机完整领取、剧情控制、动画/黑屏/过场表现和正式落点待验证；当时3236阻断尚在。

## 后续完成与运行记录

以上为前一阶段历史。后续修复已使用真实规范根2通过完整领取、控制、NPC动作分派、
黑屏/过场、同图传送和交付TCP，不再使用根25替换fixture。
5个相关定向组、0警告/0错误构建及8文件复用检查通过。
23:19本批已更新独立本地运行副本PID37612，6545—6548监听正常、stderr为空；
真实角色进度未手改，实机表现仍待验证。
完整V15证据、更正、候选范围、备份及DLL身份见
[本人控制修复记录](quest-full-control-self-system-effects-20261010.md)。
