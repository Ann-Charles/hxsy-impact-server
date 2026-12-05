# 普通怪巡逻业务接入与地图复核（B10 / I06）

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。继 B09 修正生成资格、静态物件与 NPC 交互后，替换统一速率的演示循环。
本批接入 V15 普通 Roam 的逐实体路线状态、走跑基速与到点休息候选；当前协议和资料身份独立映射。

后续已扩展至mode0..6，S002巡逻/普通AI为53处；最新支持范围、特殊终点与独立缺口见
[全模式巡逻接入](scene-patrol-all-modes-adaptation-20261009.md)。以下保留B10历史实现及审计。

## 样本和证据

| 来源 | 身份与访问 |
| --- | --- |
| 当前 Impact | 18.0.1.58 `game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；MCP 13336 |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范 SQLite | `work/runtime/sqlite/impact_client_18_0_1_58.db`，只读 Catalog；文件 SHA-256 `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949` |
| V15 参考 | `ZoneServer`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；独立 MCP 13338 |
| V15 包 | SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |

两端开始分析前分别执行 `ida:check`，查询实际核对模块和完整输入哈希；没有通过数据库文件或 UI 绕过 MCP。
地址均绑定对应样本；以下结论分为当前布局/消费已确认、V15 逻辑已确认和 Impact 候选接入。

- [V15 普通巡逻状态和完整伪代码](../../research/v15/v15-patrol-runtime-reconstruction-20261009.md)：
  `SetNewGoalPatrol@0xA844D0`、`Roam::Update@0xA85670`、`TryMoveCloseToGoal@0xA7DD20`，
  loader 673 条、Roam Update 602 条、CAI Update 470 条完整覆盖。
- [当前路线、AI 引用和速度单位](../../research/impact/impact-patrol-runtime-fields-20261009.md)：
  loader `0x1411FDDF0`、Biology reader `0x14120F780`、模型推进 `0x1404596E0`。
- [当前参数读取](../../research/impact/impact-patrol-runtime-parameters-20261009.md)：当前 `C_Parameter` 原 key 70 缺失，
  不从 `C_SpellFormula` 的同号战斗行取值，不写入伪造参数。
- [当前变速协议](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)：
  S57191 reader `0x14113FB60`、bridge `0x140415A50`、float setter `0x1403F2090`。
- [生成事件的外部职责](../../research/v15/v15-scene-spawn-event-reconstruction-20261009.md)：
  Zone 的生成/移除请求实际送往 MissionServer，事件消费者尚未闭合。

当前速度 raw 为 `work/exports/18.0.1.58_21b311448cd9/patrol-motion-runtime-20261009/`；
`absolute-speed-callsite.json` 在 `0x140415AE0` 明确从消息 field40 读入 XMM2，
`0x140415AE9` 调用 actor 虚槽 +352，纠正反编译省略浮点参数造成的整数推测。

## 数据读取与启用

`ClientSceneCatalog` 从当前 C_Biology 原列28读取 DWORD 原 AI 引用，
再交由 `ClientAiMovementCatalog` 复用现有 hash-checked `ClientResourceCatalog`，
按 C_Ai 原 client_id/client_key 查 V.3、48 列记录。原列4/7严格读取正有限 float，分别作为候选 walk/run。
每项带来源表、版本、行号、原键、来源 SHA 和原字段；资料缺失、歧义、布局错误及非法速度产生 SceneLoadIssue。
没有另建 CSV/JSON 运行资料源，没有修改规范库或字段字典的未验证语义。

C_Ai 的 walk/run 语义依据 V15 服务端消费者和当前资料关联，尚未声称是当前客户端 AI 执行链。
Biology 原列15在 V15 的实际消费者是攻击范围，不参与本地移速。

巡逻仍要求当前 interaction type5 和通过独立生成资格；type2 物件与 type3 普通 NPC 保持静态。
当前 16 个七列槽按 loader 的 `X>0 || Y>0` 保留源槽身份与重复坐标；原列6不作为 AI 资格，
原列5不作为等待秒数。mode3 可以只有一槽，走到该槽后进入重复目标休息。
mode1/2/4/5/6、非零事件候选和 0/1 之外的 WalkRun 保留具体诊断，不能套用普通回绕。
负坐标或超出当前 unsigned 1/16-unit 运动字段的路线不启用运行巡逻。

## 逐实体状态与网络下发

`ScenePatrolController` 保存每个 actor 的 source-slot cursor、当前目标、当前速度、段起点、到达时间与等待期限。
SharedSceneInstance 持有同一 controller，连接只持有视野与已经发送的运动版本：

1. 出生位置保持当前场景原 XY。普通初始 cursor0 的有效选择先前进到槽1；一槽路线回绕到槽0。
2. 实际经过秒乘当前槽的 walk/run 速度推进位置；到达后休息默认2秒，然后选择下一槽。
3. 重复目标或距离不大于0.1的槽保持原位置，休息 `2+5+rand(0..4)` 秒。
   随机源属于实体，连接加入/退出不消费随机数；路线事件没有被静默执行。
4. SharedSceneSnapshot 包含独立的当前位置与 PatrolMotion，晚入视野从共享当前位置继续前往同一目标。
5. S36124 初始速度为 `float(场景单位/秒)`；每个有效新目标发送一次 S44113。
   中途视野 tick 不再反复发送小位移。走跑变速先发送 S57191 key2 的 `float(速度×100)`，再发送目标。
6. 死亡不再推进共享位置，PatrolMotion 停止；既有 HP delta 和视野移除继续使用统一实体死亡提交。
   原生 fade 期间的停止表现仍需实机确认，不据此假称完整死亡动画已验证。

本地启动在 shared instance 建立时明确激活候选巡逻；V15 mode3 Init 自身不安排首次 Wakeup，
因此本地启动不是旧端已闭合的唤醒消费者。采用连续时间直线积分、跨段时间结余，
没有复制旧15Hz调度债务、900次路径尝试预算、碰撞侧移和 Node 地形查询。
无重复/近点的确定闭环可跳过长时间无人观察的完整圈数，保持目标、速度、cursor及运动版本；
有随机等待的路线仍逐段推进。自动验证比较离线一天与每10秒观察的结果，不用耗时阈值代替状态验证。
当前 C_Parameter 原 key70 缺失，当前 SleepTime 业务绑定仍未确认；LocalScenePolicy 显式保留 V15 候选2秒。
普通休息依赖客户端走到已发目标，活体中途强制停止/取消移动及原生表现尚未闭合。
缺少 AI 时的速度3也只是本地策略，
通过 fallback 计数暴露，不写回资料定义。普通战斗选敌、仇恨、Hunt/Return、技能和碰撞导航尚未接入。

## S002 生产路径审计

通过生产 Catalog、CreateSharedScene 和 SharedSceneInstance，每500ms采样，持续五分钟：

| 类型 | 实例 | 运行巡逻 | 全过程出现移动 | 观察到到点休息 |
| --- | ---: | ---: | ---: | ---: |
| type2 物件 | 38 | 0 | 0 | 0 |
| type3 普通 NPC | 300 | 0 | 0 | 0 |
| type5 普通怪 | 53 | 42 | 42 | 42 |

基础实例仍为391；68条暂缓包含53初始未启用、14尚未实现条件与1无效数量。
338静态实例在全部600次采样中均未移动；不是只比较起点与终点。
另有11处type5没有支持的路线而保持静态，所有静态实例合计349；338专指物件与普通NPC。
42处巡逻的当前 walk 基速为2×41、4×1，资料速度 fallback 为0。
多槽路线最短相邻边约4.445单位，没有不足1单位的完整边；晚入视野时剩余不足1单位仍受原生门槛影响，待实机确认。
相比 B09 的41处，多出的单槽路线恢复普通“一次走到槽0再休息”候选，没有增加任务/活动常驻实例。
出生点附近暂缓布置和普通商人保留规则继续沿用 B09。

原始初次审计：`work/exports/18.0.1.58_21b311448cd9/patrol-business-20261009/scene-audit-v1.json`；
最终生产审计同目录 `scene-audit-verified.json`，保留初版没有覆盖。
57组已注册 `server:test` 通过，真实 S002 模板/AOI/重入/重登用例实际执行，无 SKIP；
统一 `uv run --frozen task check` 退出0，日志 `work/logs/20261009/patrol-business-check.log`。
测试包括源槽保留、首目标、停留、实际delta/离线一天、独立状态、死亡冻结、资料异常、
原生速度fixture、变速→目标次序以及晚入/视野重入恢复。
最新独立运行副本PID39648健康接口ready，6545–6548监听，DLL SHA-256
`ce934b2fa5faf7197beb4698b4a228b753d5cb8162d46ca385deb6e654682639` 与正常构建一致；规范资料库SHA前后保持一致。
最终源码/证据哈希及实际运行状态记录在本目录 `batch-final-validation.json`。
实机木箱/土堆、休息节奏、NPC 对话和商店窗口尚待复测。
