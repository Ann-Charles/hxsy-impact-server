# 地图生成与静态实体移动修正

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。状态：当前资料布局已映射；基础出生资格与普通怪巡逻作为本地候选策略接入。
自动资料审计、RSA/RC4 场景回归及统一检查已通过，实机尚待复测。任务、活动调度和完整战斗 AI 没有因本次过滤自动完成。

## 样本与证据

当前模块 `game.bin`，Impact 18.0.1.58，基址 `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
规范资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，索引 SHA-256：
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前类型、原始场景键与出生字段的同版本 MCP 证据见
[出生资格策略](scene-spawn-eligibility-policy-20261009.md)及[巡逻资料边界](../../research/impact/impact-patrol-policy.md)。
原始资料始终由现有只读 Catalog 读取，没有新建运行 CSV/JSON 数据源。

V15 参考模块 `ZoneServer`，ELF64，基址 `0x400000`，SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
参考包 SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
本次 root 原始 MCP 查询在 `work/exports/v15-server_ff7e039fe330/scene-ai-20261009/`。
分析前 `ida:check -- --port 13338` 成功；identity 核对实际模块、基址和完整输入哈希。
初次符号脚本有作用域 NameError，修正后身份输出完整；ProcessMessage 反编译失败保留原样，
仅通过同一 MCP 的定向汇编补读，未修改或关闭 IDB。

## 根因与改动

旧实现从所有能解析模型的布置生成常驻演员，再把所有带候选路线的活体交给统一距离插值。
`IsOffensiveTarget` 仅表示目标可攻击；当前 type2 机关、土堆、箱子同样具有该标志，不能用它授权移动。
巡逻引用还用于玩家地图查位，不能因为有引用就启动 NPC AI。

- `ClientSceneCatalog` 保留当前场景版本和完整原字段，附带 `SceneSpawnDefinition`。
  `ScenePlacementPolicy` 对未启用、条件未接入、寿命未接入、版型或定义无效的布置暂缓基础出生，
  并保存具体原因。col28/29 交互事件引用本身不作为禁生条件，普通商人正常保留。
- `ZoneSceneRuntime.CreateSharedScene` 在创建共享演员之前执行该决策；被暂缓的布置没有权威演员，
  不是仅在某个连接隐藏。模型、键歧义和协议宽度过滤继续保留。
- `LocalScenePlacement.PatrolEnabled` 默认为 false。共享 tick 和插值入口都独立检查此许可；
  type2 物件和 type3 NPC 保持固定坐标。只有当前 type5 普通怪与可用 mode3 多点路线进入候选巡逻。
- `ZoneSceneDefinition` 记录基础生成、暂缓原因、已启用巡逻的计数；运行服务启动时输出这些诊断。
  `IsVisibleAsync` 在场景更新锁下查询已发送出生消息的连接成员，供后续 NPC 交互验证。

## V15 AI 初始启用补证

`CAI::Init@0xA73A80` / RVA `0x673A80` 的 96 行完整反编译在 `ai-enable-control.json`。
它先检查 owner 虚类型：11、3083、1099、1291、9227、139、16395 才继续，其余直接返回。
构造器初始 FSM 为 Idle；不能把全部生物对象统一初始化为自动巡逻。
这些旧虚类型不是当前 C_Biology 的 interactionType 枚举，不复制数值映射。

已读普通调用链：

```text
CAI constructor: initial FSM = Idle; copy actual birth position into anchors
CAI.Init:
    if unsupported owner virtual type: return
    lookup CRebornMonsterInfo using body placement identity (+0x758)
    if info has patrol pointer (+0x28): bind AI patrol (+0x130)
    handle recovered mode/permission branches
    initialize movement-related state
    AI FSM (+0x360) = Roam
CAI.ProcessMessage:
    message.GetID() == 1 -> ToRoam branch
    clear owner state through its virtual function
    if prior FSM differs: select speed and call ChangeSpeed
    reset AI state word and write FSM = Roam
```

路线绑定见 `0xA73B5E–0xA73B7C`；最终 Roam 写入为 `0xA73C29`。
`CAIMsgToRoamAIFSM::GetID@0x9ACF40` 返回 1；ProcessMessage 的分派比较
`0xA77936/0xA77939` 转向 `0xA78158`，`0xA78187` 调 ChangeSpeed，
`0xA7819C` 写 Roam。`to-roam-dispatch-branch.json` 保存实际指令。
`Idle::Update@0xA82C00` 35 行完整反编译只显示配置/计时下的调度调用，不能将它改写为普遍移动消费者。

本次恢复了 B08 尚缺的普通 Init 路线绑定与 FSM 启动入口。
当前移动资格采用独立策略表达这一职责，不声称首次路线 cursor、等待单位、寻路、守卫和追击全部恢复。
顺序距离插值与统一速度仍是明确的本地候选；没有把玩家地图随机查位算法当作怪物巡逻算法。

旧 `ClientMobChangeAI` 的生产链本批另行闭合：广播器按观察者调用 `IsMyEnemy` 后写入关系byte，
与当前 S38043 的实体查找、关系字段和目标判断消费者对应；它不能代替Roam/Hunt/Combat状态。
当前类型门控为掩码 `(actorType & 0x13) == 0x13`，不是只接受type19。
独立样本、地址和完整边界见[攻击目标关系更新](../../snapshots/20261016/protocols/scene-attack-relation-update.18.0.1.58.md)。

## 当前 S002 自动审计

使用生产 Catalog 和共享场景执行器：

```powershell
uv run --frozen task client:scene:audit -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9_all-data-20261008 work/exports/<新的报告.json>
```

第一轮报告：`work/exports/18.0.1.58_21b311448cd9/scene-business-20261009/scene-audit-initial.json`。
从 459 条可解析布置编译 391 个基础演员，暂缓 68：53 初始候选未启用、14 未执行资格条件、1 数量无效。
源 col14=0 有 54 条，其中 placement204 的数量为0，因此先计入无效定义。

| 当前原生交互类型 | 基础演员 | 候选巡逻 | 五分钟后改变坐标 |
| --- | ---: | ---: | ---: |
| 2：物件/机关 | 38 | 0 | 0 |
| 3：NPC | 300 | 0 | 0 |
| 5：普通怪 | 53 | 41 | 41 |

这是本地策略的审计数量，不是官服在线数量；尚未按 MaxAmount 批量生成或执行活动日历。
杂货、武器、防具商人10209/10210/10211仍在基础场景。
当前本地出生坐标 `(466.198,437.207)` 周围100单位内，布置从28处基础候选减为26处；
被捕抓的步行鸟（placement158/biology20339）与步行鸟蛋（placement159/biology20340）
都位于玩家出生点旁，源col14为0，本次不再无条件创建。
这两个ID仅作可复核例子，过滤代码没有按ID或名称判断。

回归覆盖：同路线的物件/普通NPC/普通怪分离、条件NPC不进入共享注册表，
静态实体仍可进入连接视野、只向普通怪发送运动包，迟入场/多连接共享坐标，
HP、死亡、视野重入和重登状态保持。当前资料完整场景另验证338个静态演员五分钟位置不变。
完整版本报告另存 `scene-audit-verified.json`，增加实际巡逻许可、源坐标、HP/等级回退计数；
不能把坐标超出原生运动编码范围而被禁用的候选路线计作已启用巡逻。

`uv run --frozen task check`退出0，日志为
`work/logs/20261009/scene-business-check-verified.log`。
NPC交互追加取消与失效租约检查后，再次`server:test`和项目文件检查退出0，分别保存为
`scene-business-tests-final.log`及`scene-business-project-files-final.log`（同日志目录）。
56组已注册服务端验证全部执行，包括当前资料库完整场景、NPC原生TCP对话/商店、
伪造或重复选择拒绝，以及商店购买未实现时库存不变。
最新私有运行副本PID28092已监听6545–6548；启动记录在`work/runtime/local-server.json`，
当前只读资料库启动前后SHA-256均为
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
最终源码、协议记录、审计报告、日志和实际运行状态的哈希索引位于本批目录的
`batch-final-validation.json`；其中分别登记已实现、候选与实机待验证范围。

## 待验证

实机复测木箱、土堆位置，出生点条件NPC，普通怪巡逻及普通商人的对话/开窗。
暂缓布置今后需通过任务状态、事件、时间条件或实例调度显式启用；本次没有将其永久删除资料。
生成点数量、死亡补充、任务私人演员、可移动NPC、完整战斗FSM仍需对应消费者与当前映射。
