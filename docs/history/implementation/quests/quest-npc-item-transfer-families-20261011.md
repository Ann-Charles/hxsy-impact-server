# 任务物品公共转交与领取（2026-10-11）

本轮接通 `ItemGiven` / `ItemGot` 的实际 NPC 生产链，延续已接入的采集、自动任务掉落、
主包数量同步和交付回收。没有按任务 ID 添加成功例外，也没有重跑全任务审计。

## 当前资料与证据

规范库仍为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，通过现有只读 Catalog 查询原始 client ID。
本轮核对 `source_tables`、字段字典和原始列序列；没有新增已确认字段或数据库迁移。

- Impact game.bin：SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
  基址 `0x140000000`，独立 MCP13336。
- packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Mission.ini V.3：`47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
- 当前 `ItemGiven`：50任务、95指令；`ItemGot`：42任务、60指令，合计92任务。

**当前客户端已确认**：

| 当前地址 | 映射 |
| --- | --- |
| `0x1412064F0`、`0x141206641` | ItemGot：NPC u16、item u32、quantity word；PMS `(mission<<48)|(3<<32)|npc`，目标值1 |
| `0x141206720`、`0x14120680A` | ItemGiven：NPC u16、item u32；PMS `(mission<<48)|(4<<32)|npc`，目标值1；显示持有条目为数量0 |
| `0x1412061E0`、`0x1412062FE..445` | MonsterTreasureGot按item保留首次登记的数量和PMS，重复来源不再追加目标 |
| `0x1412068F0`、`0x141206A1C` | ItemCollect仍为type10/item；本次未将其改成NPC事件 |
| `0x140830690`、`0x140407FA0` | 复用S19722对白结构；菜单以服务器列表索引供C58997选择 |

协议字节由当前客户端与现有编码器决定，V15的旧ID宽度、packed PMS和消息号没有搬到线上。
本轮选项使用当前资源中的正数对白ID；任务名菜单、对话图标等呈现细节仍需当前客户端实机复测。

## V15业务参考（独立样本，不能证明Impact协议）

各次分析前MCP检查通过，并分别核对模块和输入哈希：

- MissionServer，MCP13339，SHA-256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，基址`0x400000`。
- ZoneServer，指定MCP13338，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，基址`0x400000`。

| 调用链 | 已读清的控制流程 |
| --- | --- |
| MC_FinishItemGiven `0x556AA0` → GenItemGiveMission `0x441AF0` | 每个交付目标追加接取InventoryItem；生成Active、未完成PMS、持物足够的NPC对话；选择后PMS+1、InventoryItem模式10扣物 |
| MC_FinishItemGot `0x554FF0` → GenItemGotMission `0x442070` | 生成Active、未完成PMS及库存容量资格的NPC对话；选择后PMS+1、模式9入包；登记完成时持有检查与回收 |
| TC_InventoryItem `0x55C620` | 模式9转为clone_reward_item，模式10转为drop_item；业务候选复用当前公共入包/扣物，不使用旧命令字符串 |
| MC_MonsterTreasureGot `0x555200`、`0x555306..398` | 同item只登记第一次持有数量、PMS和回收，每个怪物来源仍生成独立产物脚本 |

伪代码：

```text
accept:
  对每个正数量ItemGiven生成待交物品（事务内）；PMS保持未完成
open NPC:
  从本人Active任务生成该NPC尚未完成的菜单；Give还要求主包足量
select:
  消费一次性菜单；重新验证可见、存活、范围、scene/lease/NPC incarnation
  验证任务revision、source slot及完整资源描述
  同一SQLite事务：Give扣物 / Got入包 → PMS=1 → 重新评估Ready → 提交
publish:
  公共库存出口 → type3/4进度 → 受影响任务刷新 → 当前对白
turn-in:
  Given不重复扣物；Got重新检查仍持有、与奖励一起回收
```

**待验证**：Zone `TC_CloneRewardItem 0x91E8E0`本轮反编译失败；零数量的下游业务含义没有读清。
因此没有猜测默认发1、全量扣物或直接成功。`AcceptInventoryItem`其他模式/零数量也未在本轮开放。

## 公共实现与交叉改动

- `QuestNativeRules`按宏解析NPC/对白/item/quantity；ItemGiven每个源目标派生接取发物，ItemGot登记持物与完成回收。
- `ClientQuestCatalog`核对当前type3 NPC、合法问候与回复对白；同一任务同kind/NPC多个动作因共享原生PMS而明确诊断。
- `NativeQuestStore.GetItemTransfers/ExecuteItemTransfer`读本人Active任务，比较revision和完整描述。
  入包、扣物、目标行与Ready共用一个事务；满包、缺物、错误角色、陈旧菜单整体不提交。
- `SceneNpcInteractionContext`绑定scene、player lease及NPC incarnation；场景gate内重新验证后执行数据库回调。
  回调不调用场景、不发送网络，维持operation gate → scene gate → SQLite顺序。
- `NpcInteractionState.Take`及既有C27827/C58997消费一次性菜单。动态任务选项与合格普通商店选项一起发送。
  任务物品动作优先于旧未完成任务开窗，避免同一个NPC只显示任务窗口而无法触发取物。
  NPCTalk生产移至公共合格NPC交互入口，避免物品菜单优先时绕过其他任务的对话目标。
- `InventoryStatePublisher`发布提交回执；S13039 kind1和S18443 C恢复type3/4的持久PMS。
  Receive进度与持有数量分别验证，丢失物品会降回Active，但不重发一次性NPC物品。
- `QuestNativeRules.RegisteredObjectives`统一掉落目标首次登记，目标评价、回收、PMS和产物上限使用同一登记。
  当前382个掉落任务没有同item重复来源配置，新增边界由隔离两怪物夹具验证，不能计作实际任务新增接通数。
  ItemCollect及其他宏与掉落共享同item时仍保留明确混合语义诊断。

本轮必要跨模块范围包括NPC菜单、场景提交资格、任务协议和共享定向入口；保留其他模块有效改动，
未修改商店购买算法、技能伤害、运营配置或资源数据库，未替其他模块宣布验收。

## 定向验证与覆盖边界

入口：`uv run --frozen task server:quest:items:check`；独立构建`work/build/quest-item-transfer/`。

- 92份当前转交/领取任务资料均进行整类资格与失败原子性验证。
  84份目标族完成接取、145次NPC选项执行、持久PMS、Ready、完成回收与重放拒绝。
  **这一测试投影掉其他任务阶段，只证明物品目标公共能力，不表示84条完整任务或实机验收。**
- 当前3240原始任务完整TCP：接取生成3份30294、三个NPC选择、普通商店菜单保留、越距拒绝、重放拒绝，
  type4重登恢复、最终Ready、经验/金币交付及3241后续开窗。3239完成状态是测试前置夹具。
- 当前1079原始任务完整TCP：菜单打开不发物、选择后30044入包/type3，NPC incarnation/可见性拒绝、
  重登交付、原物回收及12429奖励。1078完成状态是前置夹具。
- 当前1686目标族：数量2、满包回滚、清包重试、物品丢失后Ready降级，禁止再次领取；
  当前2110多种接取发物在后续容量失败时回滚此前入包及任务父行；高于u16的ItemGot物品在整类测试保留u32。
- 既有72例当前采集生命周期，以及任务掉落自动入包/满包拾取、3238→3239衔接、库存奖励和普通NPC交互链直接联测。
- 新共享掉落夹具验证第二怪物能产物、只同步首次登记的type2怪物键、首次数量决定Ready和上限、只回收一次。

剩余8份转交/领取目标族诊断：

| 类别 | 当前任务 |
| --- | --- |
| 装备创建仍超出现有品质资格 | 2388、2785、2868、3012、3092、8337、9024 |
| 零数量的三个ItemGiven下游含义待映射 | 3113 |

完整任务中的其他前置/宏继续独立资格检查；没有全量服务端测试或全量历史审计。
实机菜单文字、NPC标记及任务日志刷新尚未由用户验收。

原始MCP输出、SQL研究和验证日志位于忽略目录
`work/exports/18.0.1.58_21b311448cd9/quest-item-transfer-20261011/`，不作为第二份运行资料源。

## 运行更新与最终结果

最终`tests-final2.log`退出0，7个公共注册组全部PASS，编译0警告0错误；11个修改生产文件的
`server:reuse:check --files`通过。本轮没有资源字段迁移，因此未启动资源数据库全量检查。
所选已跟踪文件`git diff --check`通过；没有提交他人的在途改动。

15:15:40更新服务端前，重新核对实际运行PID4368、DLL
`857B542406CE2B83CF8D89F64B50AC10330F5CD72EDA2F961BF1A2C2678D22F9`及命令行，
保留此前15:06运营配置更新。新独立构建包含最新共享源码，确认没有晚于验证产物的生产源码修改；
测试目录、发布目录与复制后的DLL SHA一致，再消费当前指针停止旧实例。

- SQLite一致备份：`work/runtime/sqlite/backups/impact-before-quest-item-transfer-20261011-151540.db`。
- 新PID：38424；独立副本：`work/runtime/server/97756f8a57d54646888eedcf1a0665f9/Impact.Server.dll`。
- DLL SHA-256：`8EB0A4853DE1393500694674EB3272BB22542B9F2FB1684AF4E80646DD51AD1D`。
- 15:16:07核实6545—6548四端口均属该PID，`/health`返回ready，stderr 0字节，实际进程持有正确DLL。
- 更新/核验回执：上述忽略目录内`runtime-update.json`、`runtime-health.json`。

运行更新不等于客户端画面验收；本轮任务菜单、标记与日志呈现仍待重登实机确认。
