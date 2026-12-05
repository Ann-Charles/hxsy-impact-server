# C16 普通攻击参与者预约与真实闭环等待

日期：2026-10-18。本文记录单文件公共入口修复及已完成的必要静态检查／增量构建。**五服务已按正常流程完成C16发布，见[独立部署记录](../../deployments/ten-profession-native016-20261018.md)；冻结022真实B队复验已启动，本实现记录未纳入结果。B006的具体拒绝原因仍未确认。** 不以源码缺口、构建成功或后续计划回填旧失败，也不宣布本修复已使真实并发普通攻击通过。

## 问题与因果边界

总负责人在B006记录到双刀2959的C31053明确拒绝，At786974956229。发送前本人实际点564.07166／526.66833，Boss实际点563.107／527.633，距离约1.364m，显著小于该次保守范围5.707044；不能继续把这次拒绝定为OutOfRange。旧运行只有通用S1978，没有导出此请求的具体server拒绝enum，故实际原因仍待新日志裁定。

源码能独立确认另一项公共缺口：`MapRuntime.Costs.cs`的旧`HandleOrdinaryAsync`调用不带`out pending`的`TryReserveMapAction`，预约返回null即发送通用失败。公共预约已经能在同一场景临界区内给出**实际占有这些准确参与者incarnation的原root completion tasks**，技能入口`ExecuteQualifiedSkillAsync`亦已复用该契约；普通入口却丢弃了这项区别。五owner并发可能暴露这类缺口，但“存在缺口”不等于“B006已经确定由它导致”。

仅修改 `src/server/Services/Impact.Map/Runtime/MapRuntime.Costs.cs` 的Ordinary区域及同文件小record／资格helper。冻结源码SHA-256：

`A86E5F879F9B2B3B908286677470D67CF218C7A89B22C36C7A3BB76B3C3045BB`

没有修改技能、场景公共算法、攻击公式、profile数值、Boss AI／概率、职业／技能／Boss ID特例、原S1978协议或测试策略。

## 同一原生输入的公共预约流程

1. 保留mode2／target0的原停止分支。mode0先核本ActorEntry的Active／Ready／Retiring／Transfer与原source lease，读取该连接真实已发布目标可见资格，再核实际活体、可攻击biology与当前target incarnation。完整资格还要求当前目标combat profile／有限body radius、当前`ProjectEquipment`及原普通Catalog的cache／action／range／timeline资格；原Catalog失败原因不再丢弃。
2. 为本次原生输入保留同一operation，按`MapOrdinaryTriggerParticipants`发现实际参与者，使用`TryReserveMapAction(..., out pending)`。若null且没有实际pending completion，则保留原拒绝；不为未知hold、缺失／死亡／退休参与者编造可等任务。
3. 只有存在这些真实原root completion tasks时，释放该owner的`actor.Commands`，等待`Task.WhenAll(pending)`的实际closure及原cancellation。finally以`CancellationToken.None`重新取得Commands，使外层原输入的锁归属保持配对；不在Commands内等待自己的成本共同完成，也不跳过原native输入的顺序／依赖位置。
4. 完成后重新核Entry及原source lease，再重新读取连接可见资格、原target incarnation和全部当前装备／profile资料。真实成本闭环可以合法改变asset view；后续成本请求使用重资格后的当前版本，仍走原共同完成栅栏，不能沿用旧weapon／cache或把新incarnation接到旧输入上。
5. 预约成功后在`reservation.Inspect`内再次执行完整资格，并将新的`MapOrdinaryTriggerParticipants＋source`集合与预约实际拥有的`Participants`比较。若集合变化，先`AbortBeforeCommit`再为同一输入重新发现；与现有技能入口相同，集合变更最多4次，持续变化则明确拒绝。没有扩张未持有的能力，也没有把全图所有actor纳入等待。
6. 集合稳定后沿原`PreflightMapOrdinary`／`PrepareMapOrdinaryTrigger`／安装／成本流水。预飞返回原`ScenePlayerOrdinaryAttackError`时，安装前Abort并记录准确enum；资格／预飞／trigger准备异常也在尚未安装时安全Abort。已安装或共同提交中的unknown不会被改写成pre-commit Abort。

本流程不使用sleep、时间间隔盲重试、全局batch等待、额外PG读取、asset flush或重做已提交事务。循环继续的依据是实际参与者closure或实际集合重新发现，不是时间过去即假定可用。

## 诊断与原提交链

新日志均包含准确`character`、请求`target`、原`operation`、`phase`与`reason`：

| 状态／阶段 | 具体含义 |
| --- | --- |
| `refused / qualification` | 原模式、Entry／lease、真实可见性、目标／profile／body radius或普通Catalog的明确资格失败 |
| `pending / reservation` | `participant-completion-pending`及实际task数量；它不是拒绝或成功 |
| `refused / reservation` | `participant-unavailable-without-pending-completion`；不猜它一定是busy或OutOfRange |
| `refused / requalification-after-pending`、`reserved-requalification` | 原身份／目标／资料已失资格，或真实参与者集合持续变化 |
| `refused / preflight` | 直接记录原enum，如AttackPending、Cooldown、SourceProfileChanged、OutOfRange、ResourceRejected；这些仅是可能返回值，不是B006结论 |
| `refused / trigger-preparation` | 原IOException预备拒绝，保留具体原因 |
| `faulted / participant-completion`等 | 原closure故障／取消或资格／预备异常，保留原异常；不冒充普通拒绝后自动重试 |
| `refused / asset-cost` | 原确定成本拒绝后仅增加诊断，仍由`AcceptRejectedCost`执行原共同Abort语义 |

正常拒绝继续发送同一个`RequestFailurePackets.Failure(C31053)`，没有新增协议字段。预飞异常与正常enum分列；真实pending不是准入成功，只有原closure后重新资格且原公共预飞通过才继续。

原磨损RNG位置不变：最终资格／集合稳定并完成trigger准备后，只对原main weapon按原`Random.Shared.Next(100)`一次抽样，再使用原耐久扣减比例；不在等待或重资格时重抽。原`CommitMapOrdinaryTrigger`、trigger先杀死目标时effect-only分支、`InstallProfile`、`TryBeginPlayerOrdinaryAttack`、`FixedCost`、`StartCost`、owner cost sequence、asset revision、`RequireCostCompletion`及共同完成publication绑定保留。没有削弱source／target incarnation、asset版本、防重、Committed／Confirmed或正常释放。

## 已完成检查与冻结构建

作者只做修改区域和文本检查，`git diff --check`无错误；Ordinary区没有新增`Task.Delay`，只有一处原磨损随机调用。必要selected reuse和单次完整增量构建由总负责人执行，没有自建夹具、专项测试、全量检查或额外构建：

| 固定证据 | 结果 | SHA-256 |
| --- | --- | --- |
| `work/tmp/ten-profession-native016-reuse.log` | 1 selected file PASS，semantic fields checked=False | `DE9A6BD4E3888BF5DBA103E2F6FA54ED0D67BCE203EAE1C0A0D782271C86F09B` |
| `work/tmp/ten-profession-native016-build.log` | 单次`services:build`，7.26秒，0警告／0错误 | `DE87F0963B46ED8A7B5FE68AD606A08205BA9F6F93FD8C7748B76DB91F1BCB1A` |
| `work/tmp/ten-profession-native016-build-fixed.json` | 完整构建及依赖冻结清单 | `8632C8CE77D5C02C27019A9297C3F8354AB01074AE6FDB208FD800B58D344F2A` |

冻结产物与实读构建文件相符：

| 产物 | SHA-256 | 边界 |
| --- | --- | --- |
| Gameplay.Core | `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718` | C15值不变 |
| Game | `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A` | C15值不变 |
| Map | `2C1A324C50FA0B994739A4CB9BC652AE9F3568FCD3EEEDCFF81A80D44637C6ED` | 本次Ordinary入口修复 |
| MapHost | `7A7EA1CD0E137F32C9C9C6D5E89000C45DD3BD97033470477665F43FD2C997D9` | 对应必要构建 |

## 已正常发布，实际验收另记

后续只读核对已确认C16正常发布：五服务forced=false排空、完整构建复制并认证Ready，47项固定依赖与实际runtime快照匹配，四端口由新Gateway监听；Core/Game沿C15值不变。准确PID／instance、Archive Pending1及不变原件SHA见[独立部署记录](../../deployments/ten-profession-native016-20261018.md)，不在本文重复运行流水。

冻结022真实B队复验已启动，本记录未读取在途原件或纳入结果。该批仍须保留每次真实请求、准确普通Started／结果与本人流Boss HP、当时位置／时钟／source／target身份，并读取新日志判断究竟是参与者pending、资格、预飞enum还是其它路径。即使后续普通输入通过，也只能按该批实际原因、等待闭环和效果证据验收，不能反推没有enum的B006已确定由预约null造成。

原B006明确拒绝、其它owner task按停止fence正常drain、五人正常释放，以及原scope／interference／stderr为0的事实分别保留；健康检查不抵消真实失败。既有A005四胜及B005死亡不被本次构建改写，完整5+5、阶段／定时／双本人HP、Siphon、自然Boss HP0／death及稳定性仍由后续指定真实批次逐项裁定。角色和全部业务数据继续保留，不以清owner、伪回执或GM战斗数值补齐结果。
