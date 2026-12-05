# 场景脚本演员与效果子图公共生命周期

2026-10-18，新持久账号新手村至圣城旅程的直接相关修复。当前Impact规范库索引`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，game.bin SHA-256`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base`0x140000000`。本批没有新增V15分析或移植。源码、组件重放、运行发布和GUI分别记录。

## 当前资料与原阻断

`S11074.ini` source379，SHA-256`c21e09d8c3aa5b8659b8a0defbade32751fc682a74398c8e09f319d3cc64588a`。201先执行演员2动作/对白28269，给予玩家113297，再3秒触发202；202对白28270并触发203。203原值`Event_RebornPatrol 3 4 0`，真实抵达后204原值`Event_RebornFaceDir 3 45 0`，延时1秒205清理表演演员3并恢复真实55720战斗人口1。

自然死亡来源为出生点1的死亡事件301。301给予10957、清理战斗人口1、恢复表演人口5，再302→303让演员离场，306提示出口。失败分支308恢复人口3并经309进入同一303；**本批只确认308图定义，不确认其真实生产者，不伪造失败来源**。同一个303同时向3和5发巡逻动作，是成功/失败互斥人口的共同离场；当前为空的一支只有实际已经执行过暂停/清理才允许明确跳过。

巡逻第二参是引用出生点，须再读该出生点的patrol key。当前203为3→引用4→patrol3→到达事件204；303为2→引用6→patrol6→304，3/5→引用7→**patrol10**→305。直接把第二参7当patrol7会走向墙体演出点并丢失305。原路线模式和槽、速度选择、事件ID保留，运行的有限单程解释属于明确本地候选，不宣称官服调度算法。

RebornDialog文本来源为`T_TextIndex_cn.ini`/`C_TextIndex.ini`，不是同号C_Dialogue。28269为“竟然特地跑来送死。”；28270/71/72同属当前演员台词。本批准入原族`placement,text,31,24`，其它受众/模式保留诊断。规范场景同族扫描有3097条RebornDialog，其中2135条为31/24；1580条RebornFaceDir均为第三参0，度数原值0..350且以45度分布密集；2935条RebornPatrol均为第三参0。扫描原值不等于所有整图闭包或实机通过。

原实现缺少三种宏消费者；事件准备只检查当前Buff本层Once/End/周期命令，漏掉护血与子效果生产的1076。部分非战斗演员因没有可攻击清理资料而没有人口控制器；若放宽所有友好NPC，会改变普通商店/回报NPC的固定初始身份，本批没有采用该方式。

## 公共实现

- `SceneGeneratorWorldAction`提供对白、独立朝向、引用路线三种typed动作，Catalog全图收集巡逻到达后继，保留64定义/64动作/1024回调预算。到达边保守按零延迟参与循环资格，不能用同点路线伪装严格延时闭环。
- 固定演员身份和人口控制器依赖分开：对白/朝向允许当前真实固定演员；Reborn/数量/控制仍需实际控制器。仅当前场景原文有合法`Event_RebornMonster`引用、友好type3且SpawnDefinition/脚本生命周期合格的演员增加人口控制；保留原初始Enabled/Born、固定出生XY和真实incarnation，不授予可攻击、掉落或击杀奖励。普通商店/回报NPC不因type3转换。真实战斗人口86400秒寿命复用同一非负int寿命入口，撤销原任意3600秒资格上限。
- 演员动作沿Game固定步骤、Map实际actor/generator预约与共同完成释放；节点回调沿既有NodeEventRun、实际时钟和场景推进，不加轮询或定时器。路线从当前actor位置和当前actor年龄开始，不追赶历史时间，不在选择第一槽时提前发到达事件；原移动倍率/控制保留。战斗中的AI不被强制抹去以换路。
- 没有演员时：原来源已经恢复且出生在途则等待；没有实际演员且无明确暂停/清理来源则诊断失败；仅明确暂停/清理且当前人口为零时记录`SceneGeneratorScriptSkip`及原Control后跳过，不能一般性空成功。到达回调只按该出生身份建立节点来源，不选择附近玩家代替。
- `CandidateSceneEffectEventClosure`先有界遍历Once、End、周期、普通/条件/目标child、护血、死亡保护、盾破/到期和命中子来源，再准备完整事件图。重复定义/循环只做元数据去重，不执行子效果；缺失程序/图、预算或原owner不成立仍诊断。实际1076执行继续核对原caster/target/incarnation，提前准备不授予替代owner。

113297的7022原值(1,51,113298,30)，子效果113298含控制2055与1076(11074,410)。**410真实存在**，原数值脚本为`410,5,1,#:Event_If_EventState 410 5 0:#:Event_ScreenEffect 31 49 1 3:,<原注释>,`。该source payload注释含编码替换符，不将概述当原注释引文。410只有屏幕效果，没有308引用；递归准备不把51%门转换成失败308，也不吞掉不存在的图。

## 当前原生转向依据

远程MCP`192.168.1.9:13336`同批预检及完整样本身份已核，原件在`work/exports/quest-holy-city-completion-20261018/script-actions-job*.json`与相邻结果，预检/查询日志在`work/logs/20261018/quest-holy-city-completion/ida-script-actions-*.log`。早先批量输出超过MCP上限的`heading-stores`原件保留；最终采用另行小批读取，未把截断输出当完整结果。

独立朝向为Zone ordinal576/S50128，注册`0x1411535AC`原ID`0xC3D0`，factory`0x1410F1B30`，reader`0x141129850`连续读两DWORD；message本地+32为actor、+36按float读取。dispatcher`0x14116FA70`→控制器虚表56→`0x140427C30`，生物分支`0x140427D01`读角度入XMM1并经模型虚表+48调用朝向setter（`0x140457E10`）。正文为`u32 actorId,f32 radians`；NPC-only发送入口无XY、无玩家移动epoch字段。原生普通移动Start`0x14052B5C0`在距离小于1单位时先拒绝，零距离S44113不能代替独立转向。

转向沿既有精确出生身份/AOI动作journal发布；晚进入视野时出生包使用当前保留朝向。对白复用已有ActionId0纯文本journal及S41006，禁止发动作0。S41006的type9保留既有历史候选标签，不因本次三宏接入升级为全部原生气泡表现确认。

## 验证及发布边界

最小入口`scene-actor-proposal`：规范201/301/308/410闭包与实际引用、TextIndex台词、S50128 NPC-only线格式、113297护血子图、Once/End/周期普通child与缺失/循环元数据；实际世界从120秒晚时刻换路，真实到达才执行204朝向，再实际1秒触发205生成55720，并检查初始无演员、待出生和明确清理空人口。它不连接角色、不创建或清理账号夹具、不写PG，不冒充真实客户端战斗或GUI验收。

首轮编译通过后组件`scene-actor-replay1.log`暴露只认generator而非实际固定演员的资格错误，原失败保留；据此补实际演员/非战斗脚本人口，不删除失败记录。新增源码轻静态`reuse-scene-actors.log`16文件、`reuse-scene-actors-population.log`9文件通过。正常依赖增量构建`scene-actor-tests-build3.log`零警告零错误，最终`scene-actor-replay2.log`及`scene-actor-proposal.json`通过上述最小组；另用同一已编译Impact.Client.Protocol.dll的真实`RmiCatalog.Load`核当前注解，`Find(Zone,50128,S2C)`返回ordinal576/factory0x10f1b30，证据`scene-actor-rmi-catalog.json`。已通过Owned/旧cycle/startup组没有因本次重复执行。上述日志均位于`work/logs/20261018/quest-holy-city-completion/`，场景JSON由当前私有Evidence目录保存。

上述三宏已随总负责人build7正常更新发布；Map609后续新增不在该批中。真实S11074自然战斗、51%原控制/410、正常死亡301→出口及GUI依旅程单独核验，失败308真实producer仍待当前依据。组件直接调用实际世界动作验证公共生产，不等于客户端入口、跨服务共同完成或正常技能击杀验收。

### 同轮出生与对白发布补充

后续审阅发现：同一轮Refresh出生后立即生成的首句对白原要求`previouslyKnown`，但随后推进cursor，导致首句永久丢失。总负责人已在`ZoneSceneRuntime`原journal发布区修正为实际Spawn成功、精确incarnation、Alive及Viewer门；保留view创建时的journal边界，晚进入不重放历史对白。Audience13的Viewer只允许原玩家，Audience31保留节点实际观察者。

正常依赖增量`mount-publication-tests-build1.log`零警告零错误；`scene-actor-publication1.log`及相邻JSON通过：纯读真实持久2969/2807身份，PG连接关闭后在分离规范世界执行；实际收包BirthIndex0、SayIndex7，同轮Spawn先于Say，重复Refresh不重发，晚view不重放，Viewer仅本人。该组没有PG写入，不是GUI或真实Map609整链验收，也不替代后续演出完成回报和自然战斗验证。

生产范围：`CandidateSceneEffectEventClosure`、`SharedSceneScriptActions`；`SceneGeneratorScriptActions`、`SharedSceneGeneratorScriptActions`、`SharedSceneGeneratorActions`；`SceneEventProgram`、`SceneEventGraphQualification`、`SharedSceneEventState`、`SharedSceneMapEventSteps`、`SharedSceneMapGmCapabilities`；`CandidateSceneGeneratorLifecycle`、`CandidateSceneGeneratorProfile`、`SharedSceneGenerators`、`SharedSceneInstance`、`ScenePatrolController`、`SceneOrdinaryAiController`；`ClientQuestSceneEventCatalog`及`.Actions`；`SceneDefinitionFactory`、`ZoneSceneRuntime`、`SceneEntityPackets`，另GameSceneEventBusiness只增加typed公共actor动作白名单。不包含部署、角色连接或任何角色数据操作。
