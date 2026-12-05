# 任务 Buff 观察公共能力与后续生产者缺口（2026-10-11）

本批按 CheckBuff 参数族接入，不针对任务 ID 放行。接取、刷新和交付复用 NativeQuestStore，
效果数量取权威场景所有者状态；没有客户端上报数量入口。需要回收 Buff 的参数族继续拒绝，
不能以取消图标或写一个已完成标志替代原子效果回收。

## 已确认资料与 V15 候选

当前 Impact `18.0.1.58`，game.bin SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
定义只读自 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 Catalog、来源及字段字典。
C_Mission V3/30 的 SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；
C_Enchant V3/63 为 `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
没有新增字段语义或数据库迁移。

V15 MissionServer SHA-256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，
独立 MCP 13339、本批已核对模块及输入哈希：

- `MC_FinishCheckBuff 0x5563D0` 读取比较方式、效果 ID、数量、名称/定位引用、节点、坐标、回收标志。
- `TC_CheckBuff 0x55D1B0` → `CheckBuffPMS 0x48A0F0`，实际叠层变化更新 PMS，FMS 可在进行/完成之间反转。
- `FMSCheckReward 0x4801B0` 遍历 EnchantDBA，匹配 ID 的实际数量，无匹配为 0；模式 1/2/3/4 为 >=、<=、==、!=。
- 第四参数是 V15 名称/定位元数据，不能因数值等于一个当前 biology ID 就作为目标身份。

这些是 V15 控制流程候选，当前效果 ID、宏及场景根来自当前规范资料库，不把 V15 字段宽度或协议作为当前证据。

## 整类实现

`QuestNativeRules.CheckBuff` 支持四种数量比较和 `recycle=0`，参数完整校验。
`ClientQuestBuffCatalog` 复用公共效果编译器，递归检查全部子效果，拒绝未知命令、缺失子链及未合格循环，
不会仅因 C_Enchant 有一条记录就放行。图遍历上限 128 是本地防护策略。

`NativeQuestStore.WithEnchantFacts` 复制只读快照，未知完整性不等于数量零。接取/交付缺事实时拒绝；
刷新缺事实时保留状态；死亡掉落只读取必要的持物事实，避免无关 Buff 状态阻断同类事件生产者。
宿主合并公共战斗 Runtime 和既有个人恢复效果；重复来源数量未确认时标记未知，不猜测相加。

`SharedScene.CaptureCommittedPlayerEnchants` 是健康持久化回调允许的只读入口。
交付进入公共进度提交的场景锁，先推进效果到期，再复制事实并在同一 SQLite 奖励事务内检查，
不在回调中重入 UpdateActors。操作及 250ms 串行 tick 比较效果快照，新增/移除/到期触发公共目标刷新。
奖励继续沿用公共扣物、货币、装备及状态出口，发送失败不重做已经提交的奖励。

## 同类扫描结果

共 650 个当前任务引用 CheckBuff，754 个不同参数集合。26 个任务的 CheckBuff 目标全部通过本批资格，
其中 19 个仍因其他阶段缺能力而阻断，7 个新增完整静态预检通过。
3391 条任务完整静态结果从首批 `1176/2215` 变为 `1183/2208`；最初为 `663/2728`。
755 条 CheckBuff 槽位诊断保留，包括 608 个任务引用原子回收缺口、未知生产者和参数缺口，数量有交叉。

新增完整静态通过任务为 8048、8554、8556、8559、8564、8588、8591。
这是报告结果，不是代码白名单，也不表示这些任务的效果来源、活动场景、完整生命周期或实机已验收。
报告 `capabilities-buff-observer-final.json` 位于
`work/exports/18.0.1.58_21b311448cd9/quest-families-20261010/`，只读分析，不作为运行定义。

## 主动定位的后续公共链

当前 3237 原始目标为 `CheckBuff 1 45134 1 20207 0 0 0 1`；30300 原始道具为本人目标、非零 CastTimeRaw=15、
效果 45138，后者宏 1076 参数 2/1。道具发动、施用时长/打断、1076 触发、场景条件、完整效果和回收要作为一条公共链实现。

当前 S002 原始 event1 已只读核对，SHA-256
`7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`：
条件 `Event_If_MissionCheck 26 3237 13`；给本人 45132/4 秒与 45134/36000 秒；屏幕消息 20640；
怪物动作 10/823/20215/3/0/0；再触发 event12 延时 2 秒。条件码 26/13、45132 与后继闭包也须完整资格，不能只挑 45134 发出。
45134 的 404 是已映射冲突组，不是场景事件号。

V15 ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
独立 MCP 13338，最新检查与身份核对通过：

- `DecodeEffectCommand 0x8BB487` 比较宏 2051，`0x8BB49F` 装载 AttrMovement；反编译不保留该字面量，使用 MCP 反汇编确认。
- `CEC_AttrMovement.Init 0xAD6870` → Execute `0xAD6E80` / RollBack `0xAD6BB0` → Notify `0xAD6A00`。
  涉及叠层差值、速度属性和限制列表，不能仅发送 Buff 图标。
- `CEC_ItemTriggerEvent.Execute 0xB13CE0` 把地图/事件键交给公共事件触发；仍须按当前宿主施用及事务规则接入。

当前玩家速度缓存/出口、施用时间与打断的映射仍待确认，不能借用只确认过的负 ID 怪物速度出口。
本批没有宣告 3237、全部 Buff、全部任务道具或完整新手链修复。

## 定向验证

`QuestBuffObservationTests`：四比较、已知数量零、未知状态拒绝、叠层增减导致 Ready 反转、
旧快照隔离、到期后健康提交回调内重读、失效 lease、未合格生产者/回收诊断、满包后续奖励回滚，及全部 650 同类定义扫描通过。
此测试使用隔离任务 fixture，不替代 7 个活动任务的完整实机验证。

`server:quest-families:check` 九组通过，包括原始 3238→3239 TCP、事件队列、普通掉落/拾取及货币迁移。
直接受影响的场景健康事务与玩家技能/效果两组通过。最后只针对子链资格补强重编译并重跑 Buff 定向与能力报告；
0 警告/0 错误，6 个修改服务端文件复用检查通过。没有运行全量服务端测试或全量 check。
最后补充未知 Buff 不干扰同任务地面掉落的回归，再跑 Buff 及四类事务测试。
日志位于 `work/logs/20261011/quest-families-buff-final.log`、`quest-buff-scene-direct.log`、
`quest-buff-observer-tests-final-2.log`、`quest-buff-reuse-final.log`。

## 本地运行更新（2026-10-11 00:48）

更新前核对实际指针 PID35812、命令行及 DLL `b24d3dc3467e4900a3b9a43b9f6126d7`，
旧 SHA-256 `a6dbd0b6d23d1e056ac8b268be458bd3c5654802a569ecbb5b5921cb8e7d1787`。
该产物已包含观察入口，但尚未包含最终子链资格和未知 Buff 不阻断地面生产者的补强。
保留共享源码有效改动，仅更新已核对的本地游戏服副本。

- 备份 `work/runtime/sqlite/backups/quest-buff-before-20261011-004814-1ba40493.db`，schema17、integrity_check=ok、8 条任务记录。
- 新 PID36880，DLL `work/runtime/server/dbe8ed96af944b1c978e59a3f7230bae/Impact.Server.dll`。
- SHA-256 `6338668b1f5884f6308f74cc58ad7b630a8661fe98ecd29895f7f8d9b7e485f5`。
- stdout `work/logs/20261011/local-server-004839-526.out.log`；stderr 为空；实际命令行、6545..6548 监听及场景启动完成均已核对。
- 没有新增 schema、人工改写角色任务或代替实机验收。用户需重新登录；后续共享运行更新可能改变指针，继续操作时重新检查。

源码、自动验证、运行产物、实机范围分别记录。
