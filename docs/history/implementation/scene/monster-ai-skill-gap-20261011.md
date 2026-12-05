# 跳跳兔老大不放技能：当前怪物 AI 接入边界

2026-10-11，按用户实机反馈核对当前运行程序集、当前规范资料库及源码。结论：基础追击、普通攻击、脱战返回已有候选实现；怪物 AI 自动选技能与施法链没有接入。此次为诊断，没有修改业务代码、资料库、运行状态或角色数据。

## 已确认：当前运行与资格

`work/runtime/local-server.json` 登记 PID35812，运行 DLL 为
`work/runtime/server/b24d3dc3467e4900a3b9a43b9f6126d7/Impact.Server.dll`，SHA-256
`a6dbd0b6d23d1e056ac8b268be458bd3c5654802a569ecbb5b5921cb8e7d1787`。
只读探针直接引用该快照程序集，并用相同 SHA 的探针依赖执行 Catalog/场景工厂；没有读取运行进程内存，以下是同版代码和当前运营配置重建的初始资格，不是在线当前仇恨或存活状态。

S002 布置200 → biology41071“跳跳兔老大” → AI1484。该布置有普通 AI、普通攻击资格，模型普通动作1020/1120；重建场景中存在1个存活演员。普通兔40323/AI2358的布置29、59、60、211同样具有基础 AI/普攻资格。

该运行程序集的场景调度方法是 `DispatchOrdinaryCombat`、`DispatchPlayerOrdinaryCombat`、`DispatchPlayerTargetSkills`、`DispatchPlayerFury`。玩家技能执行入口要求玩家租约、玩家攻方缓存及资源事务；不能据此宣称怪物已共享同一施法入口。

源码 `SceneOrdinaryAiProfileFactory.Create` 明确保留 special skill decisions 缺口，`SceneOrdinaryAiController` 的 Hunt/CombatAwaitExecution 按普通攻击距离调度，`SharedSceneAutomaticCombat.DispatchOrdinaryCombat` 只选择普通动作并提交普攻伤害。`LocalServer.RunSceneCombatAsync` 没有怪物技能计划/选技调用。通用地图接入复用的是这些已有能力，未补齐 Boss 技能。

## 已确认：当前资料引用；字段语义仍待验证

先检查规范库 `source_tables/source_layouts/field_dictionary/source_payloads`，再使用只读 ClientResourceCatalog/ClientSceneCatalog；客户端与索引身份由 Catalog 核对。

| 当前来源 | SHA-256 |
| --- | --- |
| Impact 18.0.1.58 客户端 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 包索引 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| C_Ai V.3/48列 | `bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d` |
| C_Biology V.11/71列 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Spell V.16/87列 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |
| S002 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |

当前 C_Ai 原始键1484/source_row504：原列15为58078、原列18及28为58076；C_Spell/T_Spell_cn 存在原始键58078“爆发”、58076“跃击”。普通兔 AI2358/source_row826 的原列15为58018“闪光”。这些当前原值关联与[既有跨版本资料核对](../../research/v15/v15-combat-reference.md)一致；不是本次新增当前 AI 参数语义确认。

AI 邻接列14/17/27中的35/10/10仍标 unverified，不能将其直接当作秒数、概率或 HP 阶段阈值，更不能写成“每10秒放技能”的单怪补丁。怪物技能的选技条件/目标、施法时序、冷却、范围与效果、控制中断及原生表现需要通过整类当前资料映射接入公共战斗执行能力。既有 V15 控制流可以作候选参考，当前协议、字段布局和 ID 仍须遵守[参考政策](../../snapshots/20261016/project/server-reference-policy.md)。本次未开展 IDA 分析。

## 验证记录

后续：本记录的“未接入”只指 PID35812 核查时点。2026-10-11 已新增通用怪物技能候选执行与模型资料入库，当前范围、证据、定向验证和未实现位移效果见[接入报告](monster-skill-ai-adaptation-20261011.md)。

只读辅助源码、项目和最终输出位于 `work/tmp/monster-ai-check-20261011/`，隔离编译位于 `work/build/monster-ai-check/`。探针编译0警告0错误，最终直接执行该 build 下的 Inspect.dll 后完成元数据、原始资料、运行快照资格及方法核查。未跑全量检查或服务端测试，未重启服务；用户反馈“不放技能”与当前执行能力缺口一致。
