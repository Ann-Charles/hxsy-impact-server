# 任务追踪物品行未刷新：公共库存依赖通知

2026-10-16，用户报告角色191的羚羊血已经自动入包2件，但右侧任务追踪仍0/2。用户明确指出任务列表进度不等同于追踪栏进度；本批据此以QuestTraceWnd实际消费者为边界，没有把PMS收包当UI验收。

## 运行事实与分层定位

运行Game PID34952、Map PID5548，实例沿用本轮GM重测发布。日志 `work/logs/20261016/services/game/d899116eebfd4807b2f840b39475ae77/stdout.log` 显示20:39:17角色191进入；20:43:19World关闭。定向持久化读取3238为Active/Revision1，主包30298数量2，仍缺30299；不再次重置用户进度或补发物品。该结果不是追踪UI证据。

原始当前3238目标：`MonsterTreasureGot 40325 100 30298 2`及`MonsterTreasureGot 40334 100 30299 1`。当前纯内存算法自动入包后快照/发包为1、2，五服务临时单角色原生连接也收到type2/40325的S13039计数1、2。它们只排除了该最小条件下的PMS丢失，不证明真实追踪行刷新；早期围绕PMS的排查没有覆盖用户所指UI，已修正验证范围。

## 当前Impact证据

开始执行 `uv run --frozen task ida:check`，同一 `192.168.1.9:13336/mcp` 查询确认 `game.bin`、base `0x140000000`、SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。原始输出在 `work/exports/18.0.1.58_21b311448cd9/quest-held-progress-20261016/`；没有修改打开的IDB，也没有新借用V15协议。

| 当前链 | 确认含义 |
| --- | --- |
| `1406BA0B0` case2 → `1406B8070` | QuestTraceWnd物品行读取客户端kind0+kind4库存计数 |
| `1406B4AA0` | 该行PMS键+32=0，物品ID位于+40 |
| `140417390` kind1 → QuestTraceWnd事件88 → `1406B3870` → `1406C1140` | PMS更新按行PMS键匹配，不能刷新上述物品绑定行 |
| S17962 dispatch `14116EED0` → bridge+656 → `140431670` → `1404B74B0` | 更新物品后只通知InventoryWndV2，无物品追踪事件93 |
| S52719（Zone ordinal442）reader `141137060` → dispatch `14116D260` → bridge+56 → `1404310B0` | 五u16：kind/slot/raw56/raw58/group；u8 refresh。写绝对值，按模板通知QuestTraceWnd事件93 |
| QuestTraceWnd事件93 → `1406B84E0` | 按物品ID重算持有量，刷新数量文字和勾选 |
| S8831（Zone ordinal426）reader `14112D7E0` → dispatch `14116C630` → bridge+32 → `14042F050` | 三u16：kind/slot/group；u8 refresh。保留旧模板身份，清除后通知依赖 |

包号沿当前RMI规范映射核对，不使用IDB中尚未运行初始化的`word_141F5E9C8`（读取值FFFF）猜号。raw56与DataItem一致，为数量或耐久；`1404BA0E0`是赋值，不是增量加物。raw58保持已有值，不因本批扩大其业务含义。其它库存kind消费者存在，但本轮仅接主包kind0通知。

这解释了“背包窗口数量正确，任务列表PMS也可以正确，但追踪物品行仍是0”：当前公共库存只发S17962，缺少物品依赖通知，PMS不能补上这种绑定。

## 公共实现

`InventoryPackets.Updates`补完整主包变化顺序：

1. 已删除/替换模板的槽位先发S8831，让原生回调仍能取得旧模板并清理它的追踪行。
2. 安装全部S17962权威槽位。
3. 对仍存在的变更物品发S52719绝对raw56/raw58，再由客户端重读最终库存计数。

新增、叠加、减量、整叠消耗、模板替换和移动共用入口；原有移动确认仍先于权威更新。不可堆叠物品的删除不用数量0冒充移除。`InventoryStatePublisher`及现有自然奖励、手动拾取、任务交付/扣物、GM发放等调用者直接复用；没有指定任务/物品/怪物ID例外、SQL查询、轮询、S18443追踪全量替换或S8383重复激活。没有改任务判定算法或重放奖励。

## 定向验证

- `QuestNaturalInventoryTests`：当前3238纯算法/自动入包/PMS计数1、2原本通过；加入按已确认原生绑定规则的独立物品行通知模型后，修改前明确失败为“bag/PMS正确但item-bound QuestTraceWnd为0”；修改后通过新增、叠加、替换、消耗。模型是消费者契约验证，不冒充真实客户端执行。
- `InventoryProtocolTests`直接相关组通过：保留DataItem/严格输入/移动ACK顺序，并核8831→17962→17962→52719变化序列。
- 最小五服务单角色原生复现（修复前运行版）：S13039计数1、2通过。首次因夹具未选择可见目标导致GM拒绝killtarget，加入原生出生可见屏障及目标选择后通过；两次PG夹具账号/角色均已清理。没有据此放宽生产GM资格。
- 原生连接测试增加必须观察准确30298槽位的S52719及数量1、2。2026-10-16用户明确回复“现在更新”后发布并执行，新断言已通过，不使用旧PMS成功冒充追踪通知通过；真实UI仍独立待验。
- 必要增量五宿主构建及测试源码编译均0警告/错误；修改生产文件reuse通过；未做全量测试/压力/故障注入。

入口：`server:quest:trace:repro`仅本次纯消费者契约组；`server:quest:trace:wire`仅选定运行五服务上的一个临时角色原生复现。开发期不默认启动整套联测。

输出：`work/logs/20261016/quest-trace-native-before.log`、`quest-trace-native-after.log`、`quest-trace-inventory-protocol.log`、`quest-trace-fleet-build.log`、`quest-trace-tests-final-build.log`、`quest-natural-wire-repro-2.log`及`quest-natural-wire-pms.json`（后者为修复前PMS记录，后续成功/失败应另存批次，不能覆盖原证据）。

## 发布与实机边界

2026-10-16用户明确回复“现在更新”后完成五服务更新。复用上一阶段完整构建和有效最小验证，没有再次构建、迁移、全库巡检或全量测试。正常down all，Archive最后排空，PendingOperations=0、UnresolvedOperations=0、forced=false；刷新build pin、复制完整依赖、up all。五服务鉴权Ready、接纳新工作，196个运行文件与构建逐一一致，Core/Game与定向测试依赖一致，6545–6548及6601–6605端口已核。

| 服务 | PID | instance |
| --- | --- | --- |
| Archive | 32788 | 4739f662-58f0-485d-8be9-ee06768f4980 |
| Login | 27992 | 7270da1b-8771-4a96-b311-4e386a2d27cd |
| Game | 30780 | 2137c885-90ad-46ec-a005-5330f4256fda |
| Map | 34584 | a816b06e-3437-4657-b7a6-a8d5f687e656 |
| Gateway | 30272 | a79dc08d-4ac9-47e0-9656-652e653c447f |

运行Core SHA256 `a7037c10effb39dd0410b10b89bc2673d9770de72db598e1eed2f3b45d433953`，Game `e96a078a921af2a29491ba01e1d898b21eb10e18003e8cb2b6cd67bd19fa442b`，Map `370e0ccf20e8fbd570311556e4b3dcd4ea2829d407582d193e7b060a06adb6d5`。GM未重启，状态读取connected=true、storageProvider=archive/postgresql；不扩展更新GM/登录器/客户端。Game原有GameConfigurationRead拒绝日志和商城资料FormatException仍存在，本批不声称清除了这些独立问题。

发布后仅执行 `Live five-service natural inventory quest wire reproduction`，**selected=1 passed=1 failed=0**。开发PG临时角色2799经Gateway/Login/Game/Map/Archive原生链路自动得到两瓶羚羊血，收到准确30298槽位的S52719绝对数量1、2及S13039计数1、2；退出并确认保存释放后清理一组测试账号/角色。没有修改、重置或补发用户角色191的任务/物品。原始包为 `work/logs/20261016/quest-natural-wire-native-134820061-2799.json`，输出 `quest-trace-wire-after-deploy.log`；部署/完整依赖核对为 `quest-trace-fleet-down.log`、`quest-trace-refresh-pins.log`、`quest-trace-fleet-deploy.log`、`quest-trace-fleet-up.log`、`quest-trace-fleet-after.json`、`quest-trace-runtime-verification.json`、`quest-trace-listeners.json`。

上述收包证明真实五服务发布了所需通知；没有运行真实客户端UI，不能宣称追踪画面已验收。S8831删除/替换由前一阶段消费者契约和协议最小组覆盖，本次没有扩展为删除/移动/整理实机验证。用户稍后检查当前角色右侧追踪的羚羊血数量，任务列表不替代它。

另记录两项在途公共缺口：现有Map自然来源只注册普通Type5奖励，实际40334采集死亡日志因没有普通奖励定义被拒绝；手动拾取PlanCost尚缺服务器任务目标刷新。这两项本批没有修改，不用其源码缺口解释用户已确认的“自动入包”现象。

正文同步quests、任务协议、库存协议及RMI工作台对应两项；修改前版本在 `docs/history/snapshots/20261016/quest-trace-item-notifications/`。本报告由findings定稿归档；许可到达前的报告、模块/status原文另保存在 `docs/history/snapshots/20261016/quest-trace-publication/`，不覆盖原失败和原始证据。
