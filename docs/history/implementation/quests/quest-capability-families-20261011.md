# 任务公共能力整类补齐：首批与缺口台账

2026-10-10开始，2026-10-11首批验证完成。用户授权主动按类补齐、同类一起验证。
本批接入币种奖励、等级目标、NPC交付物品及怪物任务掉落；没有宣告全体任务或完整新手主线验收。

## 当前结果

读取规范库全部3391个原始任务ID，以生产`NativeQuestStore.CreateCurrent.Check`完整四阶段预检。

| 范围 | 本批前 | 本批后 |
| --- | ---: | ---: |
| 整条任务静态预检通过 | 663 | 1176 |
| 至少一个宏、参数或后端缺口 | 2728 | 2215 |

这是静态后端资格，**不是1176条任务已完成生命周期验证**。报告保留每条任务、阶段、宏槽位、原因，以及全部参数组合对应的任务ID。
原始报告/MCP查询位于`work/exports/18.0.1.58_21b311448cd9/quest-families-20261010/`；编译与测试日志为`work/logs/20261010/quest-family-*`。

| 宏类别 | 引用任务数 | 本宏仍阻断任务数 | 已实现公共能力 |
| --- | ---: | ---: | --- |
| RewardGold | 3227 | 0 | 当前金币及冒险币按原始币种键奖励，同事务公共余额账本及提交后绝对余额通知 |
| PlayerLevel | 66 | 0 | 最低/最高等级，权威事实、Ready反转、交付重新检查，周期观察已提交等级 |
| NPCItem | 60 | 10 | 目标宏派生接取发物/PMS、持有检查和交付回收，全部在任务事务内 |
| MonsterTreasureGot | 382 | 12 | 本人权威死亡、任务资格、概率、地面实例、公共拾取、库存目标和交付回收 |

条目重叠，不相加。残留主要是未知当前物品、未映射装备/工具创建能力，以及超出当前uint16地面物品字段的ID。
掉落12条任务包含15项槽位诊断。重复怪物来源共用同一物品只回收一次，冲突数量预检拒绝，不添加成功ID例外。

## 当前证据与V15参考

当前仅研究Aura Kingdom Impact **18.0.1.58**，game.bin，基址`0x140000000`。

- game SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`；先查来源、布局、字典与payload，按client_id读取。
- C_Mission V.3/30列：`47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
- C_Item V.10/69列：`908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`。

沿用当前任务解析`0x141215740 → 0x14120BEA0`和Catalog映射；币种/地面协议沿用既有当前版本证据。
未新增平行运行资料或确认未知字段语义。

V15单列为**业务参考，不能证明当前协议或ID**。本轮MCP检查及实际模块/输入哈希核对通过：

- MissionServer，`http://127.0.0.1:13339/mcp`，基址`0x400000`，SHA-256
  `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`。
- ZoneServer，指定`http://127.0.0.1:13338/mcp`，基址`0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- Impact MCP13336核对当前game.bin；各端点身份独立断言，未代用其他会话。

| 类别 | V15已确认调用链 | 当前候选映射 |
| --- | --- | --- |
| 币种 | MC_RewardGold `0x555580`保存(key,amount)；GainReward `0x48BE90`前部币种分派 | key1原有金币，key6公共角色账本，其他所有权独立资格 |
| 等级 | MC_FinishPlayerLevel `0x551AA0` → GenPlayerLevelMission `0x444D10`；FMSCheckReward `0x4801B0`正阈值>=、负阈值<= | 当前模式1/2比较，不复制V15字段布局 |
| NPCItem | MC_FinishNPCItem `0x556070` → GenNPCItemMission `0x441160`追加InventoryItem与PMS；RemoveFinishItem `0x4733A0` | 当前目标参数生成grant/objective/consume，父行/FK目标行和库存共同回滚 |
| 任务掉落 | MC_FinishMonsterTreasureGot `0x555200` → Gen `0x445A60` → TC `0x55BE50` → MonsterDropQuestItem `0x487320` | Active资格、持有数量未足、本人死亡来源，clone_quest_treasure映射公共地面实例 |
| 概率 | GetShortRand `0x55BC90`取rand%100，TC比较ratio>=draw | 保留0..99及包含边界；75参数有76个成功抽值，未猜测改为标准百分比 |

parser/generator/drop已取得完整反编译。GainReward返回500行且truncated，只将其有界前部币种分派作为证据，未宣称完整读取。

## 公共事务与状态出口

`QuestNativeRules`按宏/参数处理，`QuestEngine`派生接取动作，`QuestStore`在Accept私有事务暂存Active父行。
发物、目标行、最终Ready及revision共同提交；后续发物、余额、事实读取失败整体回滚。
入包、扣物、货币均复用公共事务入口，提交后复用库存/成长/币种状态出口。发送失败不重做奖励。

`QuestCurrencyRewards`读取当前币种Catalog和候选上限；UI上限不是官服业务上限证明。
账号/公会生产者不因客户端存在名称便变为个人币；C5016原有立即奖励范围没有扩大。

任务掉落在`RecordOwnedDeath`拥有的一次事务中：

```text
确认权威死亡与本人直接击杀
插入incarnation事件回执；重复则不抽取、不发物
更新已有击杀目标
对合格Active掉落目标检查主包数量，并抽取候选概率
GroundTreasureTransaction.Stage写入地面实例
提交后既有场景出口发布；PickUp/AddItems沿用公共拾取
目标刷新读取已提交库存；交付ConsumeByTemplate回收
```

无匹配任务时也保存事件回执，接取前死亡不能重放；工具移除不产生地面掉落。
公共地面暂存替换普通怪物满包fallback重复SQL；寿命120秒、本人拾取是既有本地候选，party/共享资格待映射。
任务掉落与普通XP生产者各自拥有事务/回执，没有通过另开连接嵌入对方事务。
等级目标由现有250毫秒串行tick观察已提交等级，仅变化时刷新。

## 已提前登记的剩余整类缺口

同一次报告生成，按影响任务数排序，重叠条目不能相加：

| 能力 | 任务数 | 下一依赖 |
| --- | ---: | --- |
| CheckBuff | 650 | 权威Buff数量、比较、移除/到期反转和交付回收；生产者同批资格 |
| RewardMonsterNum | 535 | V15奖励数量语义及当前消费者 |
| If_AcceptDay | 326 | 日历资格、时区/日界线和持久化 |
| If_CharLevel模式2 | 225 | V15AbandonLevel上限及持续生命周期 |
| AcceptTime | 212 | 超时/放弃/重登时钟和回收 |
| NPCTalk带参数 | 208 | 服务端对话选择能力，首次点击不等同选择 |
| RewardFamilyExp | 201 | 组织/队伍经验所有权 |
| AcceptTPA | 183 | 公共跨图/副本入场与事务事件出站 |
| AreaTravel | 148 | 权威移动/区域进入生产者 |
| RewardBuff一般事件 | 147 | 完整Buff执行与后续事件；另83条为参数家族缺口 |
| RewardChooseItem | 137 | 当前选择参数与原子授予 |
| RewardResetOtherMission | 99 | 重复任务状态、计数和历史重置 |
| AcceptInventoryItem其他参数 / 空目标 | 63 / 63 | 原始库存模式 / 明确即时或脚本完成政策 |
| MonsterKilled其他参数 | 57 | 额外参数及权威生产者 |
| ItemGiven / ItemGot | 50 / 42 | NPC动态菜单、发收物和进度同事务 |

本轮已读CheckBuff链：MC `0x5563D0` → Gen → TC `0x55D1B0` → CheckBuffPMS `0x48A0F0` → Reward检查。
比较模式1/2/3/4为>=、<=、==、!=，无匹配Buff时数量0；第4参数在V15是名称/定位元数据，不能因数值碰巧等于biology ID便认定为目标。
当前3237的45134目标与30300→45138/1076、施用时长和场景触发仍缺生产者。
3237、3240送物、3242装备奖励、3243入场已经进入台账，没有等待逐条报障，也没有放行未支持链路。

## 验证与复现

- `server:quest-families:check`八组直接相关检查通过，编译0警告/0错误；修改12个服务端文件复用检查通过。
- 首次货币迁移联测发现隔离fixture降到schema13/14时遗留schema16/17表，只修正fixture，未修改生产迁移。
- family覆盖并发一次交付、满包/余额超限与后续奖励回滚、等级升降重新检查、旧/外来/重复死亡、75/76概率边界、抽值失败回滚、拾取和同物品多来源回收。
- 同批扫描全部3227/66/60/382当前引用，不隐藏其他阶段缺口。
- 当前原始3238→3239 TCP：击杀→地面包→拾取→即时Ready→交付回收→下一任务开窗→NPCItem派生发物→重连→跨NPC交付通过。
  隔离库预置3237完成前置，明确**不验证3237或完整新手链**。自动验证、运行更新和实机验收独立登记。

```powershell
uv run --frozen task client:quest:capabilities -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9 work/exports/18.0.1.58_21b311448cd9/quest-families-20261010/capabilities-next.json
uv run --frozen task server:quest-families:check
```

报告只读，JSON是检查结果，不是运行定义；每批比较宏/参数集合，再验证事务、生产者、TCP衔接和重入。
未运行全量服务端测试、全量check或历史审计。

## 本地运行更新（2026-10-11 00:12）

更新前重新检查实际运行指针：另一模块刚启动PID2024，使用23:54编译的旧任务产物，
SHA-256 `30248d0c21ffbc9698451ec197d32917251982c4a97df7d02afc9897533a1cbf`。
没有沿用先前PID37612，也未关闭其他进程。保留共享源码有效改动，更新到本批验证后的完整编译副本。

- 备份：`work/runtime/sqlite/backups/quest-families-before-20261011-0013.db`，schema17、integrity_check=ok、8条任务记录。
- 新PID8272；DLL `work/runtime/server/8d119f845e424af7bb8f0bde476db076/Impact.Server.dll`。
- SHA-256 `50fdf5c9a26255b0452e106b86b187d3ec2de973a3e2b1db10f715c6d9e6d692`。
- stdout `work/logs/20261011/local-server-001254-632.out.log`；stderr为空。
- 实际PID/命令行、6545..6548监听和启动完成日志已核对；没有新增数据库迁移或人工改写角色任务。
- 本批只完成源码/自动验证/运行更新，当前3237等剩余能力及实机视觉不随同宣告验收。
