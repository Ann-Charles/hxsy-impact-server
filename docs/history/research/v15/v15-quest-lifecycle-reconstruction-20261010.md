# V15 任务接取、目标完成与交付调用链

日期：2026-10-10。范围：V15 普通任务的接取、目标计数、可交付判定、交付奖励及状态持久化。本文是参考服务端业务研究，不是当前 Impact 协议、字段布局或算法一致性证明；本轮没有修改服务端实现。

## 样本与验证方式

| 模块 | MCP | SHA-256 | 基址 |
| --- | --- | --- | --- |
| V15 ZoneServer | `http://127.0.0.1:13338/mcp` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `0x400000` |
| V15 MissionServer | `http://127.0.0.1:13339/mcp` | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` | `0x400000` |

开始前分别执行 `uv run --frozen task ida:check -- --port 13338`、`uv run --frozen task ida:check -- --port 13339`，再通过对应端点的只读 `py_eval` 核对模块、输入哈希及基址。批量查询使用 `task ida:read -- <job.json> --port <port>`。

下文地址均为上述样本的 **VA**，RVA 为 `VA - 0x400000`，不能套用到其他样本。原始查询、分页反编译及汇编位于 `work/exports/v15-server_ff7e039fe330/quest-lifecycle-20261010/`，下文以文件名标注证据。`SetFMS`、`GainReward` 的反编译有局部变量恢复警告，关键调用与顺序另查汇编；Zone 入口和命令消费者反编译失败处使用 MCP 汇编验证。

## 已确认的总体结构

ZoneServer 保存 NPC 对话操作上下文、检查谈话距离，将操作转发给 MissionServer；MissionServer 维护任务状态 FMS、逐目标进度 PMS、资格与完成条件，组织奖励命令；部分奖励交给 ZoneServer 执行。

普通流程不是“客户端报告完成就发奖”，而是：接取进入进行中，权威目标满足进入可交付，交付检查后发出奖励命令，再登记完成。

```mermaid
flowchart TD
    A[Zone 任务窗口操作] --> B[核对谈话距离、操作类型、任务 ID]
    B --> C[MissionServiceOp]
    C --> D[SetFMS 3 / FMSDoAccept]
    D --> E[接取动作、目标初始化、保存进行中]
    E --> F[FMSCheckReward]
    G[击杀事件 / 实际库存变化] --> F
    F -->|满足| H[FMS 4：可交付]
    H -->|物品目标失效| I[FMS 3：进行中]
    I --> F
    H --> J[交付操作 / FMSCheckComplete]
    J --> K[GainReward：本地效果及 Zone 命令]
    K --> L[SetFMS 1：完成登记、目标清理]
    K --> M[Zone 执行物品、经验等命令并显示完成窗口]
```

图中 `K→L` 与 `K→M` 是两个服务的路径，不能据此认定 Zone 已执行成功后 Mission 才登记完成。

### FMS 与窗口编号是两套状态

| 任务 FMS | 本轮确认的语义 |
| ---: | --- |
| 0 | 初始、重置或放弃后的状态 |
| 1 | 完成登记；重复任务可能随后重置 |
| 3 | 进行中 |
| 4 | 目标满足，可交付 |

`2` 在 `If_FMS == 2` 中是“可接取”的资格判定：已有状态为 0 或 2 时转查 `CheckApproval`，成功码为 6。它不能直接理解为普通任务接取后的持久化状态。另有禁用、失败及特殊任务分支，本表不是完整枚举。

窗口则使用 `mission-open=1`、`mission-reward=2`、`mission-on-going=3`、`mission-finish=4`、`mission-share=7`。窗口 4 表示完成结果窗口，FMS 4 表示尚待交付，二者含义不同。特殊任务列表在特定操作上下文下会将 `mission-finish` 改走 `mission_list-reward`，不应归并到普通窗口流程。

证据：Mission `If_FMS_Equal@0x54B090`、`CheckApproval@0x48E060`、`SetFMS@0x487CC0`；Zone `CMissionShop::OpenShop@0xBACCA0`、`TC_Shop@0x915910` 的局部汇编。对应 `mission-macro-0x54b090.json`、`mission-approval-wrapper.json`、`mission-0x487cc0.json` 及两份续页、`zone-mission-shop.json`/`zone-mission-shop-tail.json`、`zone-shop-finish-excerpt.json`/`zone-shop-current-op-excerpt.json`。

## 接取：资格判断、动作执行与立即检查

### 调用链

```text
ZoneServerMissionListOp::Execute                 Zone VA 0x766900
  → CMissionListOp::DoOperation                  Zone VA 0xBA5E40
  → CDBAgent::Command("MissionServiceOp ...")     Zone VA 0x87EBC0
  → TC_MissionServiceOp                          Mission VA 0x6C3050
  → SetFMS(actor, mission, 3, check=true, forced=false)
                                                  Mission VA 0x487CC0
  → FMSDoAccept                                  Mission VA 0x48AE10
  → 保存 FMS 3、FMSCheckReward
  → 若目标已经满足，再 SetFMS 4
```

Zone 普通操作类型 1～4 要求当前操作是任务窗口，核对谈话距离、窗口操作类型和任务 ID；不匹配会重置操作上下文，不进入业务调用。不能将这组检查泛化到所有特殊操作类型。`DoOperation` 的反编译签名存在参数归属偏移，使用调用端汇编核对了角色、任务、操作及选择项参数。

证据：`zone-entry-asm.json`，特别是 `0x766B20` 的距离检查、`0x766B35`～`0x766B4D` 的上下文匹配及 `0x766B67` 的业务调用；`zone-0xba5e40.json`、`mission-0x6c3050.json`、`mission-critical-calls-asm.json`。

### 接取前的资格与接取时检查不能混为一处

`CFileDataFactory::ConvertMissionList@0x442A80` 将任务数据生成 NPC/物品触发脚本：接取脚本使用 `If_FMS <mission> == 2`，再 `Service 10000 <mission> 0`；进行中、领奖分别使用状态 3、4 和 `Service 10002`、`Service 10001`。

`FMSCheckApproval@0x470D60` 判定可接资格，包括已有状态、等级、性别、节点、日期/循环限制、声望、前置任务及武器等。前置完成任务 `NeededFinishML` 是 **组间 AND、组内 OR**；`NeededOpenML` 要求列出的任务处于 3 或 4。数据宏 `MC_IfFMS@0x5580B0` 的 `done` 生成前者，`open` 生成后者，不能把它与运行时 `If_FMS_Equal` 当成同一个解析器。

本轮读到的普通 `TC_MissionServiceOp → SetFMS → FMSDoAccept` 没有直接调用完整的 `FMSCheckApproval`。因此已确认的是“脚本可接资格判断”和“实际接取的执行检查”两条路径，不能宣称普通接取请求必然重新执行全部资格条件。

证据：`mission-convert-list.json`、`mission-0x470d60.json`、`mission-macro-0x5580b0.json`、`mission-0x6c3050.json`。

### FMSDoAccept 的业务顺序

已确认：检查部分日期/账号/循环限制、对应任务类别的进行中数量限制、接取所需背包空间、同一时刻的限时任务限制等；`check=true` 时逐条执行 `Accept.Conditions`，条件解析失败或结果为假就拒绝。

随后执行 `Accept.Commands`，初始化目标位图和物品关注索引，执行接取触发及记忆相关处理；外层 `SetFMS` 保存进行中状态，并立即检查目标。没有目标、或接取动作已使目标满足的任务可以立即进入 FMS 4，无需等待下一次击杀或物品事件。

物品目标位图以 `ushort(0xFFFF << 目标数)` 初始化；有效目标位逐个补齐，`0xFFFF` 表示全部满足。该实现宽度及目标数约束是 V15 数据结构，不应直接成为当前 Impact 的字段定义。

接取动作的执行返回值没有统一用于回滚前面动作，且后续步骤仍可失败；本轮没有发现整个接取流程的原子事务证明。

`MC_AcceptInventoryItem@0x556C80` 将数据转换为运行时 `InventoryItem <item> <mode> <count>`：mode 9 同时生成所需背包容量预检信息；mode 10 还生成库存接取条件。本轮没有读清最终 `InventoryItem` 消费者，**不能把 mode 9 简化为背包页编号**。`MC_AcceptCloseMission@0x558340` 则生成其他任务的 `FMS <id> disable`，并登记放弃重开及部分重复任务的重置列表。

证据：`mission-0x48ae10.json`、三页 `SetFMS`、`mission-macro-0x556c80.json`、`mission-close-parser.json`。

## 完成：事件计数与实际物品状态共同判断

### 击杀目标的独立进度

```text
MC_FinishMonsterKilled                         Mission VA 0x554A90
  → GetMonsterKilledPMS                       Mission VA 0x5523D0
  → QuestPMS[key] = requiredCount
  → GenMonsterKilledMission                  Mission VA 0x447C40
      场景类型 3 + monsterID；要求 If_FMS == 3
      → TC_MonsterKilled                     Mission VA 0x5637E0
      → IncPMS(actor, mission, key, num=0)    Mission VA 0x48A8B0
      → SavePMS / 通知客户端 / FMSCheckReward
      → 满足时 SetFMS 4
```

V15 的击杀进度 key 为 `(ulong(missionId) << 32) | 0x10000 | monsterId`，此处两个 ID 为 V15 的 16 位值。它只能作为 V15 样本格式，不能代替当前 Impact 的 64 位进度键映射。

生成脚本只在 FMS 3 时计数。`IncPMS` 验证 key 属于该任务且存在计数阈值；当前值低于阈值时递增，`num=0` 表示加 1。**该函数只有递增前的阈值检查，没有把递增结果统一截断到目标值**；另一函数 `SetPMS@0x489E10` 有截断逻辑，二者不能混写。数据宏接收的第三个 `MonsterKilled` 参数在 V15 这条解析路径未被消费，不代表当前版本同参数无意义。

证据：`mission-monster-parser.json`、`mission-macro-0x5523d0.json`、`mission-macro-0x447c40.json`、`mission-monster-event.json`、`mission-inc-pms.json`、`mission-0x489e10.json`。

### 物品目标不是只增不减的事件计数

`UpdateQuestItemStatus@0x48A9E0` 根据变化物品的反向关注索引找到任务，重新读取实际库存和仓库数量，设置或清除对应目标位；装备目标也有重算分支。所有目标满足时设为 4，持有物品不足或位图不再满足时可设回 3。

因此“曾经拿到过目标数量”与“现在持有足够物品”是不同事实；可交付状态不是不可逆的完成标记。

证据：`mission-update-item.json`、`SetFMS` 的 `4→3` 分支。

### FMSCheckReward 的判定

`FMSCheckReward@0x4801B0` 检查已登记任务的物品位图是否为 `0xFFFF`、全部 QuestPMS 是否达到阈值，并检查完成等级、buff 比较条件和要求装备等。部分特殊类型会触发脚本后再查进度，本轮不将其归纳成无副作用的纯函数。

该函数本身不是完整的“是否处于进行中”守卫，正常调用者另有状态/任务登记约束。不能脱离调用上下文，仅凭它返回真就接受客户端任意任务完成请求。

证据：`mission-0x4801b0.json`。

## 交付：先预检，再组织奖励，最后登记完成

### 普通交付调用链

```text
TC_MissionServiceOp（操作 2 或 11）             Mission VA 0x6C3050
  → FMSCheckComplete(actor, mission, choice)    Mission VA 0x472A10
  → GainReward(actor, mission, choice)          Mission VA 0x48BE90
  → SetFMS(actor, mission, 1, true, false)      Mission VA 0x487CC0
      → RemoveFinishItem                       Mission VA 0x4733A0
      → CheckBlackOutTexts                     Mission VA 0x457B70
      → FMSClear                               Mission VA 0x473AA0
      → 完成次数、循环/位图等更新、SavePersonalFMS、客户端同步
  → 推荐活动、成就等完成处理
```

`FMSCheckComplete` 明确要求 **FMS 4**，重查部分 buff 条件以及固定/选择奖励需要的实际背包和可堆叠空间。它没有直接调用 `FMSCheckReward` 重算全部目标；选择奖励的合法性还由 `GainReward` 核对，不能只用前者判断选择项已经合法。

`GainReward` 对非 `0xFFFF` 的选择项要求它存在于奖励列表；`0xFFFF` 跳过选择奖励部分。本轮证据不能推导为“所有带候选奖励的任务都强制选择一项”。

### GainReward 与 Zone 的执行顺序

`GainReward` 生成有序文本命令，包括金币、`mission_gain_exp`、`gain_family_exp`、固定及选择物品的 `clone_reward_item`、buff 等。部分触发、积分、其他任务重置等在 Mission 内直接执行；奖励宏先尝试 Mission 的转换命令执行器，未被识别的命令加入 Zone 命令列表。

尾部加入 `shop mission-finish <finishNPC> <missionID> <oldCompletionCount>` 和 `flush_dba_data`，通过 `CNC_ZMis_ZoneServerTransitionCommands` 投递至 Zone；其中次数在外层完成状态更新前读取。找不到 Zone 时 `GainReward` 返回失败；不能把“已投递”视为“物品已成功加入背包”。

Zone `ZoneServerTransitionCommands::Execute@0x873EF0` 按顺序调用 `IZoneServerTextCommand::Execute`；未识别命令会记录并通知错误，随后继续下一条。`TC_CloneRewardItem@0x91E8E0` 创建物品、检查堆叠/空格并放入库存；容量不足等存在停止分支。`TC_FlushDBAData@0x8F8BA0` 调用角色保存，不是跨服务事务提交。

交付物品回收在外层 `SetFMS 4→1` 的 `RemoveFinishItem` 中另行投递 `drop_item ... -f -s`；需回收的 buff 使用 `remove_enchant`。随后 `FMSClear` 清除物品关注、进行中登记及对应 PMS，保存并发送进度清零通知。

证据：`mission-0x472a10.json`、`mission-gain-reward.json`/`mission-gain-reward-page400.json`/`mission-gain-reward-page750.json`、`mission-critical-calls-asm.json`、`zone-consumer-asm-0x873ef0.json`（全 188 条）、`zone-clone-reward-asm.json`、`zone-consumer-0x8f8ba0.json`、`mission-cleanup-0x4733a0.json`/`mission-cleanup-0x473aa0.json`。

### 事务与重复执行边界

**已确认**：MissionServiceOp 在 `GainReward` 返回成功后调用 `SetFMS 1`；这条调用链没有等待 Zone 奖励执行成功的应答。Zone 的未知命令分支继续执行后续命令，未见批次回滚。

**推测**：跨服务执行中断可能形成奖励、回收和完成状态的不一致窗口。仅凭这条链不能断言 V15 实际必然丢奖励或可刷奖励，也不能宣称它具有跨服务原子交付、崩溃恢复或严格一次发奖保障。

另外，`SetFMS` 的若干非法/重复转换会记录错误但返回真；不能把这个 bool 单独作为“状态实际发生变化”的凭据。

## 持久化与业务伪代码

`SavePersonalFMS@0x63CA60` 将每十个任务的状态打包到一个整数槽，每个状态占三位：`index=(missionID-1)/10`、`shift=3*((missionID-1)%10)`；维护内存索引并写 V15 的 `final_mission_state` 分表。禁用任务另行维护。完成位图依照任务总表中的顺序索引，不能直接采用 `missionID/8`。

`SavePMS@0x63C620` 写 `personal_mission_states` 的角色、64 位目标 key 和进度。其 SQL 写失败日志没有作为返回失败一路上传；这再次限制了对事务性的推断。V15 使用的数据库表及压缩形式不是当前 SQLite 结构要求。

```text
普通接取：
  校验 Zone 对话上下文
  SetFMS(3, check=true)
    检查允许的状态转换；FMSDoAccept 检查并执行接取
    初始化关注目标；保存进行中；通知
    若 FMSCheckReward 成立：SetFMS(4)

目标变化：
  击杀 → 按生成脚本、所属任务和 key 更新 PMS
  物品/装备变化 → 重算实际持有事实和目标位
  重新判定 → 可交付；物品目标失效 → 退回进行中

普通交付：
  要求 FMS==4，检查附加条件与奖励空间
  GainReward 校验选择项，执行 Mission 效果并投递 Zone 奖励批次
  成功后 SetFMS(1)，投递回收，清理目标，登记完成与次数
  重复/每日任务另有重置分支
```

证据：`mission-save-fms.json`、`mission-save-pms.json`、三页 `SetFMS`。伪代码概括普通链，不能代替特殊任务的完整状态机。

## 当前 Impact 的适配边界

当前证据仍取自[任务系统线索](../../implementation/quests/quest-system-clues-20261008.md)及规范资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`。当前 `game.bin` SHA-256 为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；`C_Mission` 原始资源 SHA-256 为 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`，30 列、3,391 条。此次没有重复提取或建立另一份任务数据源。

| 当前已有证据/实现 | V15 带来的候选参考与约束 |
| --- | --- |
| 当前任务 3261 官服进度观察为 `3→4→1` | 普通状态含义吻合；不据此补出当前全部枚举 |
| C59378 为 `u16 + u32 + u32` | 保留当前任务和参数宽度；不能套 V15 的 16 位 ID/选择项 |
| S13039 的 kind 0 状态、kind 1 目标进度已分开 | V15 证明分开管理合理；其 packed key 仍不是当前 key 证据 |
| 当前原始字段 12/15/16/20 对应接取条件/动作、完成条件、奖励 | 按当前 ClientQuestCatalog 和原始 client_id 查询；V15 宏语义可作候选处理器 |
| 当前 If_FMS 前置、MonsterKilled、AcceptInventoryItem 等宏尚未原生接入 | 候选分别补组间 AND/组内 OR、权威事件计数、接取容量预检；逐项核对当前数据参数 |
| 当前 QuestEngine 接取后仅保存 Active；刷新只处理 Active | 可参考接取后即时判定、Ready 在物品条件失效时回退；尚未实现 |
| 当前 QuestEngine 允许 Active/Ready 交付并重查目标 | V15 普通交付要求 4；未来网络行为需要当前映射及实机核对，不在本轮改变原型策略 |
| 当前 QuestStore 已采用同一 SQLite 事务和一次性奖励保护 | 保留现有事务设计；V15 异步奖励链只作业务顺序参考，不能覆盖现有一致性保障 |

当前任务 3227、3261 等资料仍按当前客户端原始 ID 消费；例如当前宏中的物品 ID 超过 65535，不能强制转为 V15 ushort。

## 待验证与下一步范围

1. 当前 C59378 参数、选择奖励及 S13039 kind 1 key 的映射；在当前客户端 MCP 和官服数据中验证，不能由 V15 补猜。
2. 完整死亡事件生产端到场景类型 3 的投递、组队击杀资格及共享计数范围。本轮读清了生成脚本到 PMS 的消费者，未将队伍归属策略宣布为已确认。
3. 运行时 `InventoryItem` 对 mode 9/10 的最终消费，以及当前同名宏参数对应关系。
4. 每日、循环、共享、限时、自动接取、失败等完整状态机；本轮只记录普通链涉及的分支。
5. 将已读清逻辑转为 C# 原生宏适配时，定向验证：接取即满足、击杀多目标、库存减少回退、奖励选择/空间、重复交付及异常回滚。当前网络接入与实机验收仍未完成。

本轮验证仅为两个 MCP 的身份检查、只读函数/汇编交叉核对和研究文档检查，没有运行全量项目检查或全量服务端测试。
