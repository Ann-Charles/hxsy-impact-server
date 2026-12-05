# 目标任务道具动作、读条与到期结算（2026-10-16）

## 问题与根因

用户确认任务锤使用时无动作、无进度条。前批快捷按钮修复只调整发物与任务通知顺序，不覆盖道具施用。当前Game目标工具分支直接执行`PlanMemoryUse`，移除目标并记任务目标，随后只发`InstantStart`：时长0、准备动作标志false。`ClientTargetToolCatalog`虽读取物品参数1引用的技能，但此前只验证技能存在，没有消费准备动作和准备期。

本批核对当前Map／Game运行日志和typed物品路线；所查Map stderr有其它未迁移消息，未以这些无关条目冒充本次锤子触发日志。根因由实际生产源码与当前客户端消费者确认，不声称捕获了该次每个使用帧。

## 当前Impact证据与候选边界

先查规范静态库`source_tables/source_layouts/field_dictionary/source_payloads`及当前技能行；随后执行默认LAN `ida:check`，通过MCP核对game.bin、基址0x140000000、SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。端点为`http://192.168.1.9:13336/mcp`，成功查询原件在`work/exports/quest-tool-cast-20261016/{identity,preparation-consumers}.json`，stderr为空。

- 当前30297参数1引用62068；C_Spell.ini的准备动作是510、准备特效E05411、原列37是16，执行动作／伤害／效果负载为空。羽毛32692引用62053，原列37为19；同一技能也由自身任务道具30181复用。
- C_Spell来源107、V.16／87列、SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。准备动作列3已确认，原列37现名`cast_warning_base_tenths_raw`，是预警基础值，不能称为最终服务端施法时长。
- `0x140437D50`读取S40994字段+36交给castingbarwnd事件222，字段+40传目标上下文、+45控制准备动作；`0x140475E20`继续分发ACTOR，`0x1404D95E0`仅在准备开关为真且动作／特效存在时调用动作组件virtual224和`0x1404E2C20`。因此原瞬时通知不可能显示此准备阶段。
- 结束／取消复用既有S63186确认链：见[采集准备状态证据](quest-gather-motion-20261011.md)与现有SkillCastPackets，不捏造客户端动画编号或新的进度条协议。

**计时候选保留**：这类纯准备型道具技能壳沿用既有自身道具的原列37／10秒规则，锤子为1.6秒、羽毛1.9秒；不是本次从Impact独立证明的最终服务端时长。V15既有道具→技能／施用生命周期参考继续见[自身施用链](quest-self-item-event-chain-20261011.md)，ZoneServer样本SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`、DoUseItemToSpell 0x4A3100；本批未新增V15查询或提升该候选的证据等级。

## 公共实现

- 从自身道具Catalog抽取共同的`ReadItemSpellPreparation`，统一检查当前纯准备技能壳；保留拒绝非空伤害、效果、资源、冷却和未知阶段的保护。`ItemUseSpellPreparation`同时供自身道具、目标工具及Map施用值使用。没有道具／任务ID运行白名单。
- 目标工具开始仅预检真实Game所有者、包槽、实例、等级职业、冷却及Map目标事实，保存Map瞬态施用值并发S40994：资料时长、原目标上下文、准备动作true。开始不扣物、不记目标、不移除目标、不启动道具冷却，不持有跨整个读条的场景预约或数据库连接。
- 原有Map推进到期产生新的有序ItemCastCompletion；Game复查原始请求、物品实例、玩家位置／HP／复活／停止移动序列、技能阶段，以及目标actor+incarnation。Map重新验证距离、场景、目标生命周期并预约实际参与者，完成后复用原扣物／冷却／任务／目标移除公共提案。严格实例检查同时补到工具内存消费者，不能同格换一把道具绕过原施用来源。
- Map安装开始施用时复用公共StopPlayerActions，清原自动攻击／技能／采集；维护阶段检查目标仍可用。移动、受伤、死亡、控制禁止、目标失效取消。原HP／位置观察继续锁存打断，移回或回血不恢复。主动跳跃／攻击／技能／取消准备先清原道具准备再执行新动作，避免下一维护帧清掉新技能。
- 完成或拒绝均用S63186清准备状态，再发原公共库存和任务增量；不补发新的瞬时开始。自身道具准备入口及其第二阶段同步启用资料准备动作。无PG新增读写、表迁移或数据库轮询。

## 最小验证与待测

显式入口`server:quest:tool-cast:repro`，仅执行`Target tool native preparation and exact completion lifecycle`：扫描规范资料中6024／1076／1092候选，当前仍有15个完整合格定义；逐一定向验证真实Game业务规划的开始帧时长／目标／动作开关、开始无资产或任务结算、到期结束及目标移除提案，以及提前结束、位移、掉血、目标换代、同格换实例拒绝。30297实际3235到期Ready；复用的30181自身技能壳映射保持。拒绝完成清准备包也有断言。

最终`selected=1 passed=1 failed=0`；不访问业务PG或创建SQLite业务库，不启动服务。测试必要编译、五服务生产图增量编译0警告／错误，14个生产文件reuse通过。日志`work/logs/20261016/quest-tool-cast-{repro,fleet-build,reuse}.log`。初次新增夹具编译发现测试类型名与目标identity取值未同步，修正后只重跑本组；没有全量回归。

上述验证是Game实际规划／codec的最小复现，不是Map时钟、断线恢复或真实UI端到端验收。锤子动作观感／读条实际时长、移动与受伤中断、目标被他人先用、连续使用与跨观察者动画，以及自身道具第二阶段实机表现待集中测试。其他未资格化目标道具、非零物品施用期、复杂技能负载仍保留诊断，不据15个规划通过外推全任务可玩。

## 运行更新

沿用此前任务修复更新授权，01:03～01:04按正常排空停服→刷新构建pin→完整复制五宿主及依赖→启动完成发布。Archive最后正常退出，PendingOperations／UnresolvedOperations均0，没有强杀、结构升级、数据库探针或部署后重复测试。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 35620 | 0467c39a-3c20-41ce-aafb-26dae012f79d |
| Login | 33268 | cbff2073-f8a7-46b1-a92c-c8c8855c9a8e |
| Game | 13004 | 6144a3f4-15e5-4259-a268-499ec316d6fb |
| Map | 34976 | 1bdcb517-b036-4264-a002-18833a937fba |
| Gateway | 26868 | a2e72879-3074-4359-92bc-76f78ca20dfc |

五服务认证Ready／AdmitsNewWork=true、无未决操作；6545–6548归Gateway26868，HTTP健康ready。逐文件比较五个运行快照196文件与构建一致，Game及Core与本次最小验证实际依赖一致；进程命令行均从服务快照启动，五实例初始stderr为空。

Game.dll SHA-256 `c2659b08dc1230aea3b9e6be2020da670ef0c23bc4479fa0c4d143b9e41c345e`；Map.dll `7dd62cea5a9b0e37565b0a5af2be590a6b10e83e3f95349b4c335ef2a52befa4`；Archive／Game／Map的Core均为`152dd59c728bc70ac26a7e4c3ce57494a6eba6531c7627bee5a6a029cf475bdf`。证据为`work/logs/20261016/quest-tool-cast-{fleet-before,fleet-after,runtime-verification,process-identities}.json`及`quest-tool-cast-{fleet-down,refresh-pins,fleet-deploy,fleet-up}.log`。健康与hash不是实际动作／进度条验收，前述实机边界保留。
