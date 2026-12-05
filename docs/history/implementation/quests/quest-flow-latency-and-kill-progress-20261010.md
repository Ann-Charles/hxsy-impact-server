# 任务延迟、后续开窗与跳跳兔数量更新（2026-10-10）

## 实际问题

用户报告接取/完成有延迟、交付后没有衔接下一任务、击杀跳跳兔后进度不涨。
**已确认**：`work/logs/20261010/local-server-quest-142139-123.out.log`记录角色1在14:29完成3261并接取3234。
NPC开窗耗时2382/1730/998毫秒，首次职业任务交付3391毫秒。只读在用业务库显示3261 Completed、3234 Active、原始目标slot1计数1、40323死亡收据1；第二目标40324尚未完成。
因此这次跳跳兔击杀已入库，阻断在数量通知：原实现只发kind0整体任务状态，没发kind1目标数量。
原实现还只在收到下一条玩家请求时消费后台死亡，未在会话周期任务中消费。

## 当前客户端证据

本轮先执行默认 `uv run --frozen task ida:check`，通过MCP13336重新核对实际输入为game.bin，基址`0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前任务资料仍从规范SQLite/ClientQuestCatalog读取；C_Mission SHA-256
`47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
本轮未重新分析V15，既有业务候选来源和完整样本身份见[职业任务记录](quest-starter-branches-20261010.md)。

**已确认的当前Impact数量链**：

| 当前地址 | 证据 |
| --- | --- |
| `0x14120BAA0` GetMonsterKilledPMS | key=`monster | (((mission<<16)|1)<<32)`，两ID均u16，FFFF拒绝；即mission位48..63、类型1位32..47、怪物模板位0..15 |
| `0x14120BA10` | 反汇编连续右移32/16，取出key最高16位任务身份；避免按反编译HIWORD文本误读成低DWORD高字 |
| `0x140417390`/kind1分支`0x1404174A2` | S13039将u64 key及word48写入自身任务组件+32的目标map，再按该key刷新任务/追踪UI |
| `0x1406BA0B0`/调用点`0x1406BA28A` | 追踪窗口用当前GetMonsterKilledPMS为当前任务/怪物构造key，再查询数量 |
| `0x1406B1340` | 按完整u64 key查询上述目标map，缺失返回0，存在返回u16数量 |
| `0x1406C1140` | 定位对应追踪目标并更新`%d/%d`数量文本；数量受目标上限限制 |

原件在 `work/exports/18.0.1.58_21b311448cd9/quest-flow-20261010/`：
`identity.json`、`goal-factory-key2.json`、`goal-key-mission-asm.json`、`goal-count-query.json`、`trace-build.json`、`trace-goal.json`。
S13039旧读取器/完整消费者原件见前批`quest-clues-20261008`。本轮错误候选地址`goal-query-candidate.json`及名字不准确的探索文件不作结论证据。

3234两目标当前key为`0x0CA2000100009D83`（40323）及`0x0CA2000100009D84`（40324），各需要1只。
线上测试时只完成第一种，整体任务应保持Active，同时第一项目标显示1/1。

当前官服既有抓包记录交付3261之后S14457窗口1/3234，随后C59378窗口1确认并保存任务状态3，见[原始任务线索](quest-system-clues-20261008.md)。
因此衔接实现为**自动打开下一任务接取窗口，仍等待玩家确认**；不是无确认代接取。未知自动接取Flags没有按猜测扩展。

## 实现

1. ClientQuestCatalog按同一个hash-checked ClientResourceCatalog保存不可变任务快照；各次Live奖励Store复用定义。QuestSessionServices缓存固定后端的NPC预检结果，仍逐次从业务库验证角色前置/状态/禁用分支。
2. QuestStarterEffects缓存合格物品创建策略，复用成长Catalog和已有技能Catalog；Program复用登录/穿戴使用的装备适配器，启动时预热首NPC任务后端和首次XP阈值。缓存不保存玩家状态，不把资源复制成并行文件。
3. S13039追加当前已映射的MonsterKilled kind1数量。接取先发0、权威死亡后发当前数量、重登入场恢复持久化数量；仍以原始slot持久化，网络key依据当前任务/类型/怪物生成。同怪物多个slot合并取当前最大计数，其他目标PMS类型未扩展。
4. 同一operationGate中的250毫秒周期也消费死亡journal，不要求再移动/点击。持久化incarnation去重、本人直接击杀限制和旧事件防重保持；增加当前lease核对，旧连接不能认领替换连接的死亡。
5. 交付提交/奖励通知完成后，重新验证同一附近NPC，选择其StartNPC匹配、含刚完成任务done前置、尚未接取且完整后端/角色条件通过的后续任务，自动发window1；确认才接取。接取后目标已满足且仍在NPC附近，直接发奖励window2。复杂NPC多任务选择和远程自动接取仍待恢复。

没有修改任务前置、绕过品质/活动属性资格或代完成在用角色；没有新增迁移。
非MonsterKilled目标kind1、S18443未知集合、其他任务家族和完整自动接取策略仍待研究。

## 定向验证

编译 `work/logs/20261010/quest-lifecycle/quest-flow-build-07.log`：0警告/0错误。
任务组 `quest-flow-directed-02.log` PASS；覆盖3227交付自动开3261、3233/3261交付自动开3234且仍需确认、重复交付不影响下一窗口、真实穿戴/品质/奖励。
只调用服务端真实死亡提交，不发送任何玩家请求，周期自动发布第一种兔子1/1且任务仍Active，第二种发布1/1并进入Ready；重登恢复两目标，接取前/他人/重放死亡不重复计入。
按Program相同预热和装备Store组装，两个职业夹具各8条NPC/任务操作的最大耗时分别21.92及3.01毫秒，预热不在点击期间；此为本机隔离TCP测量，不宣称所有实机网络耗时达到同值。

`quest-flow-related-01.log`：菜单退出/周期清理、快捷栏、死亡journal、经验成长四组PASS。未运行全量check或全量测试。
新的kind1显示、自动后续开窗和实际延迟改善仍待用户在更新运行副本上确认。

本模块RMI67/532/534范围说明更新后，`quest-flow-rmi-directed.log`注解定向组PASS；仅既有3227用户验收保留ConfirmedSubset，新增数量UI与自动开窗不据TCP登记实机通过。

## 本地运行更新（14:47）

按保存PID/精确DLL命令行核对后，从已验证的隔离构建复制独立运行快照；不覆盖公共build目录，不新增迁移，不重置玩家任务。
新PID54328，DLL `work/runtime/server/22c77fcbca2c453a9fdcf90b0ad4a1a7/Impact.Server.dll`，SHA-256
`67e7e8a63a5fb49603b8a91f1f152453a72fc5a3ca339b067977f589076d4c48`。
日志 `work/logs/20261010/local-server-quest-144720-278.out.log`，stderr为空；启动首NPC静态预热1045.6毫秒，移出点击流程。四端口6545/6546/6547/6548均由该进程监听。
就绪记录 `work/logs/20261010/quest-lifecycle/quest-flow-runtime-ready.json`，clientVerified仍false；未提交/推送Git。
在用角色1已记录的40323计数保留，重新登录会按kind1恢复第一项目标，不需重新击杀这一种；40324仍需正常击杀。
