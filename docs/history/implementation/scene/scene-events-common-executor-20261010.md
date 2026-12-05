# 任务工具故障与场景事件共用执行器

2026-10-10。用户反馈任务锤使用无效，并要求参考 V15 将事件通用化。本次实现覆盖道具触发、生成器死亡、巡逻点事件三条已有业务链；变量、延时排期、Buff 等仍有单独边界，不宣称整个 V15 事件系统已经实现。

## 实际故障及修复

20:21运行日志已收到当前 C21783，目标 `0xC0000044` 对应 S002 布置49、模板40338；拒绝原因为 `tool-target-lifecycle-not-qualified`，没有扣物。不是客户端没有发请求。

当前原event601恢复布置52；布置52的mode4巡逻25中，第三保留点的原列5为601。旧资格工厂误把mode3出生散布范围必须为0的限制也套给mode4巡逻，导致52不合格，依赖闭包继而排除49。原列5不能因为数值恰好与event601相同就解释成事件号；巡逻事件仍来自原列7。

`CandidateSceneGeneratorProfile`现在按消费者区分：mode3固定出生点仍要求合格范围；mode4单体在布置XY出生，验证已完整解析的路线、坐标与WalkRun，不将Zone巡逻不消费的原列5/6作为Mission出生范围门槛。适用于整类mode4路线，没有对49、52、物品30297或模板40338加成功例外。依据复用[当前生成器字段记录](../../research/impact/impact-generator-adaptation-b21-20261009.md)及[V15巡逻字段](../../research/impact/impact-patrol-runtime-fields-20261009.md)，不是新确认原列5的当前业务语义。

此前任务TCP样本只用了布置44，没有覆盖各后继路线的差异。本次按规范库实际模板查询全部8个睡着工人：44、45、46、47、48、49、50、176；关联醒来布置及事件全部从当前资料推导。全部验证使用、数量/Ready、醒来动作/台词、寿命和刷新新身份；TCP另覆盖实际失败的49。

## V15实际事件调用链

研究前检查指定13338/13339端点，并通过每个端点的identity核对实际加载模块。下列地址都是VA，base均为`0x400000`，仅属于这些V15样本，不作为Impact协议、字段或ID证据。

| 模块 / MCP | 完整SHA-256 | 本次读取 |
| --- | --- | --- |
| ZoneServer / `http://127.0.0.1:13338/mcp` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `CSceneEventCmds.Initialize@0x8F1040`，转交入口`ExecuteCommand@0x8F0C70` |
| MissionServer / `http://127.0.0.1:13339/mcp` | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` | `TC_CheckTrigger@0x6C2450`、`ExecuteCommand@0x5203C0`、`ExecuteCondition@0x5205D0`、`ExecuteAction@0x520630`、文本编译`ConvertEventOneCmd@0x443620` |

本次Mission五个函数与Zone Initialize的反编译输出均完整、未截断。Zone转交的本次反汇编是前100条，完整算法复用[既有事件边界研究](../quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md)，不把前缀当完整函数。原件与SHA索引：`work/exports/18.0.1.58_21b311448cd9/scene-events-common-20261010/`。

已确认的V15算法：Zone按场景原key定位，转交CheckTrigger与执行者上下文；Mission先尝试typed ExecuteCommand，再进入type8文本ScriptEntry。typed条件列表顺序短路AND；全通过后动作按原顺序执行，false停止当前支，继续后续支；空列表通过。文本`#`拆条件/结果、`:`拆宏。实际文件加载的文本链和不完整typed工厂并非两套都需要执行的业务，不能对同一脚本重复执行。文本真实状态机及生成/死亡入口复用[Mission完整研究](../../research/v15/v15-mission-scene-events-b21-20261009.md)。

V15文本输出不是SQLite原子事务；本地“全事件预检、调用者事务、提交后公共状态出口”是本项目适配合同。没有复制旧跨服务命令和成功返回假设。

## 当前资料与统一实现

Impact 18.0.1.58 `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。唯一运行资料仍是`work/runtime/sqlite/impact_client_18_0_1_58.db`的只读Catalog。

读取source_tables/source_layouts/field_dictionary/source_payloads，并核对S002归档BLOB与登记SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`一致。当前event是原key、Open、N、N条脚本、备注；当前event108等确实含两条脚本，不能沿用三处各自仅接受一条的限制。保留原字段序号与候选语义，没有静态资料迁移、字段确认改名或并行JSON数据源。

`SceneEventCompiler`统一读取完整事件、N个branch、宏参数与资料引用，产出不可变typed `SceneEventProgram`。任何分支包含未知宏、参数、缺失引用或超出调用者能力，整个event不产生计划，诊断携带scene/event/branch及原宏。备注不作为脚本执行。

`SceneEventExecutor`执行前再次验证场景与完整能力，之后共享AND短路、多支遍历和动作顺序。当前宏工厂登记：

| 宏 | 类型与权威后端 |
| --- | --- |
| Event_If_MissionCheck | self13、26/27/28；原调用者SQLite事务读个人任务 |
| Event_If_Level | V15候选比较模式1≥/2≤/3=/4≠；同事务权威等级，第三参数按已读消费者不参与比较 |
| Event_If_Monster | 当前实例生成器CurrentAmount，含其reservation责任；不改成现场alive实体计数 |
| Event_ScreenMessage | 当前TextIndex资料；事务内生成回执，提交后现有通知出口 |
| Event_RebornMonster | 当前实例生成器Resume/Suspend与独立Clear，复用公共controller |
| Event_MonsterAction | 当前布置、动作、固定时间和完整台词引用；复用运动冻结与动作journal |

死亡与巡逻的场景上下文共用`ExecuteGeneratorEvent`及`ApplyGeneratorEventAction`，允许组合已支持的生成控制/动作。关联生成器仍必须通过完整依赖闭包。道具1076使用同一编译器/执行器，但其事务上下文只声明个人条件和屏幕文字能力；混入生成器动作完整拒绝，不能在扣物后临时打开另一连接或修改世界。场景gate/玩家lease/incarnation、同SQLite事务扣物/任务收据、IsToolRemoval、无掉落和提交后状态发布保留既有公共入口。

S002/event18仍检查当前原任务1010，没有改成3235。条件false仅跳过该事件；后面的独立工具移除/任务目标仍按自身宏执行。没有旧任务号映射或无条件成功提示。

## 验证、交叉变更与剩余范围

定向入口`server:scene-events:check`登记4组事件/工具/固定点/共享生成器检查；`server:quest-tools:check`增加共用事件组。本次执行日志在`work/logs/20261010/quest-tool-placement-fix/`，最终构建与验证结果、运行副本另在下方登记。新增事件测试验证多支、AND短路、先恢复再动作、动作失败只停止当前支、未知后继支完整拒绝、跨场景和无权威能力时零回调；任务测试覆盖全部8个目标及44/49 TCP。

编译阶段发现并自主修复直接阻断构建的在途GM接口：非装备实例使用现有nullable品质/组合属性，HTTP库存异常使用`InventoryOperationException`。保留发物模块作者随后采用的零品质结构值策略与其他有效改动，未替该模块宣布整体验收。直接受影响发物定向检查一并记录。

剩余宏按能力扩展，不按单个event成功例外：节点Variable/EventState需实例状态与完整生命周期；TriggerEvent需单调时钟队列、epoch/lease取消和循环边界；Buff、效果、成就、传送、复杂对白需各自完整公共后端及原子提交方案；随机台词仍需合格随机策略。V15已有消费者证据不自动等于当前适配已经完成，这些组合仍明确诊断拒绝。当前NPC动画、台词及真实任务工具效果仍须客户端复测。

## 最终验证与本地运行

独立构建`work/build/quest-tool-placement-fix/`：`build-final.log`与后续直接GM联测的`build-gm-link.log`均0警告/0错误。`directed-final.log`中事件/工具/固定点/共享生成器/物品路由五组PASS，包含全部8个工人及44/49 TCP；GM组当时因旧测试选取不存在的补零key记录失败，发物模块在途测试改用实际商城来源后，`gm-link.log`中GM及事件组PASS。不抹去失败日志，不将第一次六组说成全通过。10个选定服务端文件`reuse-final.log`通过，没有全量检查/测试。

20:45更新窗口与另一项本地运行更新重叠：本次先核对并停止原PID29816、完成业务库一致性备份；本次启动进程随后退出，原始`runtime-update.log`保留。最新状态已经由另一项更新指向PID34436，因此没有再停它、没有覆盖最新指针或重复部署。

20:46起实际运行副本为`work/runtime/server/6e92be7c612f4dfd9d9df5fab587f83c/Impact.Server.dll`，SHA-256 `f099c90e2e8f309b121ab301eee6299fb804857307bc143721178f16862b42db`。核对PID命令行包含精确DLL和工作区根；6545/6546/6547/6548均由PID34436监听，stderr为空。为确认接替副本确实含本次修改，将其8个核心方法的托管IL逐个与已测试独立构建比对，均一致（编译器、执行器、生成资格、世界事件入口、死亡/巡逻入口、道具事件加载、事务使用）。最初只读比对因未加载SQLite依赖报错，显式加载依赖、启用异常即停止后完整重跑成功，最终证据`concurrent-runtime-methods.json`只登记成功结果；不是根据整个DLL不同就误认实现丢失。

新构建包含在途GM模块schema16迁移，运行前业务库为15。备份`work/runtime/sqlite/backups/scene-events-20261010-204515-dd21463eb5474480844a583d43b4c88d.db`只保存在忽略目录；更新后schema16、30张业务表，原29张表的全部行计数/内容摘要与备份一致，新增GM收据表。没有重置任务、角色、库存或写回规范资料。最终收据`work/logs/20261010/quest-tool-placement-fix/scene-event-runtime-ready.json`绑定实际运行身份、端口、备份与迁移后核对、方法比对及测试范围。运行就绪不等于客户端动画或任务效果已验收，用户重新登录后复测。
