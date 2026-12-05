# 普通AI返程恢复与战斗输入适配（B12 / I08）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](../combat/four-request-chain-b23-20261009.md)及[B28战斗修复](../combat/combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。继续用户授权的V15业务对照与当前Impact服务端改造。
本批接入完成返程后的共享HP恢复候选，补齐当前生物战斗输入和技能目标距离资料接口，
并在生成审计中明确数量与刷新缺口。完整普攻、死亡补刷及原生实机交互尚未完成。

## 当前结果与原需求

S002基础场景维持391个实体、68条暂缓；38个可攻击物件和300个普通NPC静止，
42处普通怪具备独立巡逻/被动Hunt/Return候选，特殊或未支持路线不自动获得AI。
简单NPC对话和商店开窗继续使用现有当前协议与同一规范资料库。
新增恢复作用于共享实体，只有完成Return且候选SkipReturnRecovery未设才恢复当前MaxHp；
开始返程、死亡、未知返程能力和标志排除分别保留。

RMI对照继续复用comparison-v6：V15网络注册1212项，当前1140项；
V15 PC863项、当前Zone992项，11确认对应、46业务候选、769序列条件候选、37未映射。
本批未新增RMI编号、成功战斗响应或注解，当前105项注解与旧输出保留。

## 样本与资料约束

| 样本 | 完整SHA-256 / 地址范围 |
| --- | --- |
| 当前Impact `game.bin` 18.0.1.58 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；base `140000000` |
| 当前packageindex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| V15参考 `ZoneServer` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；base `400000` |
| V15参考ZIP | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 当前规范SQLite | `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949` |

每条IDA研究均先执行实际端口的 `ida:check`，通过 `ida:read` 核对实际模块及完整输入哈希。
当前固定13336，V15 Zone固定13338；不切IDB、不使用UI/文件绕过MCP。
静态资料先查当前规范SQLite与字段字典，以原client_id/key查询；库及字典未改。
V15算法、当前布局和本地实现策略分别记录，详见[参考政策](../../snapshots/20261016/project/server-reference-policy.md)。

## 业务接入与依据

| 模块 | 本批接入或确认 | 边界 / 报告 |
| --- | --- | --- |
| Return HP | 观察ReturnCompletions严格增加，在共享gate内用现有CommitHealth恢复当前MaxHp；各视图复用S53742实际增量 | V15恢复候选；不重算动态MaxHp、不恢复BloodArmor、不清buff/CD。[接入](scene-return-hp-business-adaptation-20261009.md) |
| 生物输入 | 当前原17 word、18/22 DWORD、空值/WasEmpty、原key与完整来源 | 业务间隔/攻击/防御为V15候选；最终间隔含RecoverRate和效果，不按raw17定时扣血。[当前证据](biology-attack-defence-inputs-20261009.md) |
| 技能距离 | 构造器与实际vptr闭合到1403C1950的两actor XY/尺寸比较；原40为基础最大距离输入 | 当前客户端条件分支，不等于官服或本地最终施法接受规则；原41未知。[当前距离](../combat/ordinary-skill-target-distance-20261009.md) |
| 普攻执行 | V15 Combat deadline→Attack起手/结果计算→动作切片事件→到期重查alive→HP提交 | 当前命中/最终属性、动作资料与切片依赖尚缺；本批不启用普通扣血。[V15执行](../../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md) |
| 当前动作 | S219非FFFF的实际MATK命令、模型验证与textkey时钟调度 | 起手不消费Amount、不改HP；客户端表现时钟不能代替服务端伤害调度。[动作表现](../combat/melee-action-presentation-20261009.md) |
| 死亡生成 | V15 type36静态事件、0.5秒普通注销、Boss额外30秒、报告序与node注销职责 | 没有生成器liveCount或Reborn排期；Zone同类Execute为空，Mission非空消费者仍缺。[死亡生成](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md) |

`ClientSceneCatalog`和`ClientSkillCatalog`只消费现有readonly资源接口；
新增typed输入保留原值与source SHA，非法值产生诊断而不删除独立可用的基础实体或学习定义。
测试覆盖width边界、空与0、小数/负数/溢出、原列邻值诱饵、特殊模板和原client key。
本地strict uint策略保存源/存储范围，未声称完全复刻当前CRT signed-result饱和或数字前缀。

## 生成数量仍是实质缺口

当前391条已启用布置中63条原列4大于1，其V15候选MaximumAmount合计574。
物件38条候选合计138，NPC300条合计310，怪物53条合计126。
当前一布置一实体，不把391称为完整按数量生成，也不把574当无条件复制目标。
`SceneAuditReport`新增完整生成定义、多数量布置数、候选数量合计和明确本地策略。

14条正寿命布置都未启用，继续暂缓。死亡上报在注销前，且同一报告还承载出生失败；
node实体数减少不能当生成器liveCount。下一轮需要Mission实际非空消费者，
或在与现有授权一致的范围内明确设计本地生成策略，才能接数量/位置分配和补刷。

## 验证与继续项

62组注册服务端测试及统一 `uv run --frozen task check` 退出0。
实际S002审计仍391/68/42，338物件/NPC五分钟静止，53处type5对应22个生物定义的typed战斗输入全部有效。
实际职业审计21职业/514定义、目标输入诊断0；初始斧登记仍51501/51502/62005/62006/62009/62029。
最新独立运行副本PID39508，ready与6545–6548监听已核对，运行DLL与已验证构建哈希一致、stderr空。
规范库实际S002/职业资料查询、共享返程恢复及双观察者TCP/AOI/重登结果，
连同本地独立运行副本身份保存在
`work/exports/18.0.1.58_21b311448cd9/ordinary-ai-combat-business-20261009/batch-final-validation.json`。
前批失败/成功raw和manifest均保留，不覆盖既有B09/B10/B11输出。

本批没有实际游戏客户端画面；木箱/土堆、地形移动、返程回血动画和NPC对话/商店UI仍需实机验证。
普通命中/技能、地形导航、主动扫描、复杂条件脚本、商店购买事务、生成数量与死亡补刷继续保留明确缺口。
