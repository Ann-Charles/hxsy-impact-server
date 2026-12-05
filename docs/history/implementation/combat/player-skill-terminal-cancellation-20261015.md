# 玩家技能中止终态与生物效果归属退休（2026-10-15）

## 运行证据与边界

本轮真实五服务百人战斗预热 v4 尚未进入三个主测量窗口，99个角色返回伤害或未命中；角色2355的51501已收到起手和cast140，目标`0xC00001F1`，45秒未收到命中/HP结果。实际Map实例`559dd55a-cc39-4804-a9bd-3c2fff4bafc0`的stdout第4077行，UTC `12:35:23.4458909`，明确记录`skill-effect-control-owner-state-mismatch`。此故障不能归为合法控制或测试通过。

预热的3次managed stack采集均在named pipe连接阶段返回`UnauthorizedAccessException`，没有可用调用栈；未用这些失败采集推断CPU占比，也未重试attach或绕过权限。

已确认的公共遗漏：故障记录后直接移除pending；原取消仅给准备尚未完成或keeping写入Cancelled，codec又只支持准备技能Cancelled。因此已起手的普通instant技能失败或合法控制中断时会静默消失。

## 统一出口

- 所有真实取消从同一`CancelPlayerTargetSkill`删除精确租约pending并记录一次Cancelled；重复清理不再产生终态。
- `RecordPlayerSkillFault`保留真实原因，并只终止同源租约、同cast的当前技能；旧故障不能取消新技能。真实资源拒绝、来源Fury故障或目标已死等提前终止也复用取消出口。
- 控制判断的bool入口委托同一`out reason`重载，原判断顺序与阻挡结果不变。Prune和直接浮空发布取消均由公共Cancel记录精确原因；已有故障优先，内部`recordReason:false`防止重复记录或把故障掩成合法浮空。明确浮空/匹配控制沿用`skill-interrupted-by-control-effect`，未知计数及未知技能分类分别保留`skill-control-state-unqualified`、`skill-control-classification-unqualified`，不能计为合法控制。
- 正常完成继续走Remove，不发送取消或伪造失败。取消不创建S8941、不提交伤害或HP。
- 原生取消复用已有S63186：`u32 sourceActor / u16 skill / byte reason0`。准备技能保留master skill，其他技能用实际definition skill。既有Impact证据`1404374B0 → 140475DB0 → 14052C040 → ACTOR232`及真实中断边界见[圣剑松开与中断记录](holy-sword-held-release-20261012.md)。没有新增协议ID或取消伤害值。
- Zone已有own-lease取消分支可在目标离开可视集后继续发送真实取消，不把A的取消送给B。

## 生物退休与效果归属

按帧推进先处理effect runtimes、后处理生物死亡清理/活动退出/生成器清场。此前三处移除actors后，已退休的effect owner可能保留到下一帧，导致同帧新的完整提案包含不可用归属而被严格拒绝。

三类退出统一`RemoveBiologyActor → RemoveDepartedCombatEffectOwner`，同一场景轮次移除actor和精确incarnation效果归属，释放该owner周期预约、Buff绑定及相关状态，原runtime版本变化使旧提案失效。没有放宽完整提案资格、版本、防重或归属验证。v4旧日志未提供具体失配owner，**该同类缺陷不能反推为v4该cast的已证实唯一根因**；公共资格诊断由独立修复补齐。

## 证据夹具与验证状态

新增`VerifyTerminalCancellation`定向native夹具：已起手效果准备失败无HP/命中且只发一次S63186；真实NoMagic中断、其他角色隔离、到期后恢复真实伤害；准备技能保留master取消身份。

追加直接浮空、公共外部控制状态为Unknown、NoMagic但技能分类未知三项：均保持阻挡且唯一native取消，精确Map原因分别区分合法控制和两种资格失败，后两者不通过原因分析。

新增`SceneBiologyEffectRetirementTests`：真实scheduled场景中，普通死亡、死亡事件触发生成器清场、活动关闭三条路径在同帧清理owner；旧提案失效，保留生物/玩家的新提案可提交，死亡证据和活动非击杀语义保留。

真实混合协议夹具显式限制每角色一个cast在途；S63186只在own actor/skill且已观察start/action时接收，独立记录`skill-cancelled`和原始帧。分析按实际Map source/cast/target/skill核原因；只接受已记录的`skill-interrupted-by-control-effect`为合法控制。未知或控制归属失配仍失败，取消不计damage，每角色每主窗口至少一次真实移动和伤害的要求保留。

本模块只做修改文件检查和Python AST解析，未独立构建、运行测试或部署；统一编译、定向执行与后续百人重跑由本轮总记录登记。当前不得把v4预热或待执行夹具记成通过。

## v8取消原因的独立审计与诊断补齐

`hundred-v8`夹具本身通过，三主窗口、100角色最终保存与owner释放均有见证；独立审计仍保留两条原因缺口：2781/mixed/cast1639/目标`0xC000020B`与2715/A持锁/cast2032/目标`0xC00001C9`均有真实S63186，但精确Map实例`0578cc6f-1d4f-4804-96cd-fd54b4f02306`没有对应fault原因。两角色均非商店、药剂或拾取角色；夹具的51501单命中且无keeping，每角色仅一个cast在途。该协议帧没有cast字段，夹具按当前已观察起手绑定，不能把诊断缺失反推为已证实合法控制。目标全程有正HP，未发现目标死亡证据；具体历史分支仍未证实。

已确认公共缺口：`CommitWorldEffects`的foreign ground displacement会取消玩家动作，但不增加Float/NoMagic控制量；原`CancelPlayerTargetSkill(null)`只能通过这些控制量推导原因，因此会产生有native取消、无原因记录的终态。58078实际按Float再knockback提交，不能仅凭其具有knockback就证明上述两个历史cast的原因。Buff属性改变造成source revision不一致、源/目标资格失效等其他null取消分支亦不能从旧日志排除。

此次只补诊断，不改变技能资格、时序、伤害、控制或原生帧：foreign ground displacement在实际提交入口传`skill-interrupted-by-forced-movement`；Float仍按原控制guard给精确原因；剩余未提供原因的真实取消明确记录`skill-cancellation-cause-unclassified`，该值不能归为合法控制。既有已记录故障沿`recordReason:false`保留原始原因且不重复记录。

既有`Targeted skill terminal cancellation`聚焦组新增开放碰撞图上的实际纯ground位移断言（无Float，唯一取消，无HP/命中），并验证缺原因的准备技能取消保留显式未分类诊断。源码在本次父任务统一构建前冻结；本代理只做修改文件检查，聚焦执行与部署由总负责人登记。未重跑百人，不将新诊断或聚焦结果冒充对v8两条历史原因的证明。

总负责人后续统一构建的 `focused-cancellation-diagnostic-report.json` 已通过该组及真实浮空公式资格两组；必要生产编译0警告 / 0错误，修改文件复用检查通过。最终构建已部署并关闭临时诊断，五服务认证Ready、未决为零，详见[集中记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)。没有重复执行百人，也没有将旧两条原因缺口改记为通过。
