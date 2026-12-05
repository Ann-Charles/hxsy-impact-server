# 放弃任务公共生命周期（2026-10-16）

## 故障定位

用户报告任务日志中点击放弃没有反应。先读当前五服务日志和源码：角色191已进入地图，
任务3238仍为Active；现有日志没有记录解析后的任务操作5及其参数，因此不声称抓到了这次按钮的独立请求。
当前`GameQuestBusiness.PlanOperation`只接9、1、2，操作5落入“No matching Game-opened task window”；
任务类资格拒绝也没有RejectionFrames，形成无可见反馈。旧模块记录明确没有放弃公共能力，
不是本轮采集资格修改把已实现的放弃删掉。

## 当前Impact与V15证据

本轮分别执行13336、13338、13339的`ida:check`，经相同LAN端点MCP读取输入模块、完整SHA256及base。

| 样本 | SHA256 | base |
| --- | --- | --- |
| Impact game.bin，192.168.1.9:13336 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 | 0x140000000 |
| V15 ZoneServer，192.168.1.9:13338 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f | 0x400000 |
| V15 MissionServer，192.168.1.9:13339 | b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b | 0x400000 |

当前客户端已确认：

- `MissionLogWnd`确认回调`140C99670`在用户确认1时调用`14038CF20(missionId,5,FFFFFFFF)`。
- `14038CF20`经构造器`14035C4E0`及发送`14107EB40`发送原C59378结构，
  u16操作5/u32原任务ID/u32FFFFFFFF；不依赖NPC对话或服务器先打开的任务卡。
- S13039消费者`140417390`的kind0把状态写入历史映射，仅3/4进入活动映射；其它值移出活动映射，
  再通知MissionLogWnd/QuestTraceWnd。新增明确的网络状态0重置入口，不把0加入持久QuestStatus或伪造Completed。

V15业务参考：Zone `CMissionListOp::DoOperation@BA5E40`把操作5转MissionServiceOp；
Mission `TC_MissionServiceOp@6C3050`拒绝改变FMS1，非已完成调用SetFMS0。
`SetFMS@487CC0`的check=true路径对3/4→0检查Flag bit0，之后
`RemoveAbandonItem@472F50 → FMSAbandon@474130 → FMSClear@473AA0`。
MCP汇编核对回收向量mission_list+438、生成`drop_item <id> <count> -f -s`，
重开向量+418、清物品关注/活动登记/PMS。反编译失败处保存MCP汇编，没有换端点或直接读样本绕过。

当前规范库source78、C_Mission.ini V.3/30列/3391行，表SHA256
`47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
先查source_tables及field_dictionary，原6为已确认raw mission_flags，原23仍field_023/unverified。
沿上批原23列表的生命周期回收候选用于放弃，bit0作为V15业务候选接入，
不升级字段/bit为官服语义，也不把C表当当前S端定义。本批没有字段命名、导入或迁移变化。

全部原始MCP作业、身份及结果：`work/exports/18.0.1.58_21b311448cd9/quest-abandon-20261016/`。
一次py_eval局部生成式作用域错误保留，修正后继续同端点读取；部分V15函数反编译失败改用该端点汇编。

## 公共实现

`NativeQuestStore.PlanAbandonMemory`处理所有资料合格的Active/Ready任务，不按ID放行：

- Game当前角色资产源规划，不开启PG连接，不先发包，不额外Flush。
- 拒绝改已交付任务；保护正在共同完成的传送；不满足标记或回收资料时给出定位诊断。
- 删除该任务进行中记录及目标计数，保留历史、经验、货币、其它任务、旧事件回执和死亡水位。
- 原回收列表经共享消费能力按实际主包持有量和资料上限扣物；其它包组/装备不清扫。
  没有实例任务来源证据的共用模板及Buff保守保留给其它活动任务，不按模板误删其它任务资产。
- 清该任务追踪偏好，回收当前已映射的任务Buff能力；只有其接取关闭、尚未接取且无其它记录任务继续关闭的分支才重开。
- 该任务场景出箱、可归属道具场景来源、已编译图及待回调转终态。Map经原共同完成的登记替换停止旧来源，
  其它角色/任务/未归属运行图不清扫。

Game识别操作5后不要求NPC/原任务卡窗口，库存依赖通知先发布，再清目标PMS、发S13039任务状态0及重开分支0。
不用S18443反复替换十槽，也不用任务完成窗口冒充放弃。任务资格拒绝补请求失败包、可见服务器提示及定位日志，
避免再次静默拒绝。所有发布仍在原共同完成之后。

### 异步合并保存与立即重接

`QuestSceneEventStore`允许已经终态的同任务/阶段/slot产生新SourceIdentity，原活动来源仍拒绝覆盖。
增加有界`RetiredQuestSceneSources`（最多512），保留准确旧出箱身份。
Archive原角色PG事务先按任务key、原来源token/旧row、NPC/event/delay退休旧行，再执行原有带身份保护的upsert。
旧来源可能在同一尚未保存前缀中创建又退休，更新零行合法；外来活动来源不会因此通过upsert。
此凭据随原资产序列/Archive typed snapshot传输，只在对应保存前缀确认后裁剪，计入保留量和内存预算。
没有增加数据库表、轮询、每次放弃Flush或第二个写入口。

这覆盖“已保存旧来源 → 放弃/重接两轮 → 一次异步保存”：不会因旧行仍completed0而拒绝新来源，
也不会重新登录后重新执行旧出箱或旧图的待回调。

## 最小复现与范围

入口`server:quest:abandon:repro`，本轮仅执行`Quest abandon native operation lifecycle and PG reload reproduction`。

- 当前3235工具、3237药剂/Buff、3238采集三类，Active/Ready六个案例：原生操作5、无NPC/窗口、
  主包回收、其它包组保留、目标/追踪清理、状态0、经验货币/已交付保护、重复及普通重新接取。
- 当前3236事件任务：放弃终止旧图，立即重接新来源；Archive typed JSON保留精确退休凭据。
- 合成定义只作通用规则夹具：禁止标记、共用道具保护和可重开分支；生产没有夹具ID条件。
- 选定开发PG一个临时账号/角色验证保存重载后任务/目标/物品/追踪均不复活、可重新接取；
  真实持久化场景出箱及待回调后，两轮放弃/重接合并一次保存仍保留新来源且不恢复旧回调，
  再放弃保存重载不恢复任务/出箱。各次临时数据已按自身标记清理，未改用户角色191。

最终结果selected=1 passed=1 failed=0，`work/logs/20261016/quest-abandon-final-source-repro.log`。
早期测试夹具把非装备道具放进装备组，导致重新接取属性重建拒绝；已修为其它包组并提供合法空装备组，
未为夹具放宽生产属性校验。原失败`quest-abandon-repro.log`、`quest-abandon-repro-final.log`保留。
编译失败的局部变量重名、测试类型/null约束记录亦保留，不记为通过。

最终必要增量测试构建及完整五宿主依赖图构建0警告/错误；8个修改生产文件reuse通过。
构建/检查：`quest-abandon-final-build.log`、`quest-abandon-fleet-build.log`、`quest-abandon-reuse.log`。
未全量回归、压力/故障注入或运行客户端UI；单进程业务入口/真实PG复现不冒充跨进程实机验收。

## 发布边界

用户本轮明确回复“更新吧”后，**本批放弃功能已更新五服务**。复用已通过最小验证的完整五宿主构建，未重新编译/测试或执行迁移。
完整构建摘要`work/logs/20261016/quest-abandon-build-hashes.json`：
Core `aa4fe215a05f82471660cf0327d41798b5f94b3a86d3de6f5fd22fa157a6ad40`，
Game `4b47a8399f45bd6dfd8bcd97ec0d8caff5b99dbea3e9ab3634622855b44c9063`，
Map `7109581d056e29834735dde5867c969ad546bcf724ae854a23155ef0c215ed3f`。

发布前发现共享Core/Game项目目录有更新的在途编译，五宿主完整输出及原测试依赖仍保留上列准确版本。
先逐宿主核本批依赖哈希，再按正常down all排空、刷新build pin、复制完整构建/依赖、up all。
没有重建或回写共享目录覆盖在途修改，也没有把后续未完成的部分构建混入本批发布。
Archive最后排空，PendingOperations/UnresolvedOperations均为0，各进程forced=false。
沿用上一批Map本机60000毫秒启动预算，本次五服务正常就绪，没有重演冷启动超时。

| 服务 | PID | instance |
| --- | --- | --- |
| Archive | 34984 | 4faeea74-037c-4f56-80e7-aa35a87689c4 |
| Login | 23268 | 36ea35c8-4309-418f-bfe1-94697f74f55f |
| Game | 36472 | b72653c5-8005-49ee-b08b-f41ed5d4c001 |
| Map | 9720 | 0a0be677-8a4a-4a8b-841c-84084db5fb87 |
| Gateway | 29256 | 34162060-c09d-471c-994f-938212f3baf2 |

五服务鉴权Ready、AdmitsNewWork=true、UnresolvedOperations=0；196个完整运行文件与对应宿主构建逐一一致，
Core/Game同时与原最小测试依赖相同，运行Core/Game/Map即上列构建哈希。
6545–6548由Gateway监听，6601–6605归属准确管理PID。最终Map/Gateway stderr为空，
Game仍有此前存在的启动期GameConfigurationRead拒绝日志，不能据健康Ready宣称解决该独立问题。
未重启GM、登录器或客户端，未修改用户任务数据或额外执行玩法探针。

原始日志`work/logs/20261016/quest-abandon-fleet-before.json`、`quest-abandon-fleet-down.log`、
`quest-abandon-refresh-pins.log`、`quest-abandon-fleet-deploy.log`、`quest-abandon-fleet-up.log`、
`quest-abandon-fleet-after.json`、`quest-abandon-runtime-verification.json`、`quest-abandon-listeners.json`。
实际任务日志行消失、追踪清理、按钮反馈、Map中停止来源/移除Buff和重登连续重接仍待实机/集中验证，
没有把本次健康检查当客户端玩法通过。
复杂限时/账号任务、隐藏事件归属、共用模板精确实例归属及满包手捡刷新缺口不由本批宣称接通。
正文/协议/status修改前快照`docs/history/snapshots/20261016/quest-abandon/`。
发布前报告、正文及RMI说明快照`docs/history/snapshots/20261016/quest-abandon-publication/`。
