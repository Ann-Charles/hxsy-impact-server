# 入场失败的公共返回与安全收尾（2026-10-17）

## 范围与原故障

用户要求明确入场失败立即返回并安全清理，使用通用逻辑，不再依赖重启。原问题及一次发布分别见[面板元数据误判](scene-entry-panel-flat-metadata-20261017.md)、[原发布记录](../../deployments/scene-entry-panel-flat-20261017.md)；该次异常恢复停服不作为本轮成功停服/入场验收。本轮未修改游戏静态字段、战斗公式或原生消息格式。

本轮源码增加了按实际阶段作出的明确拒绝、原结果恢复和准确资源收尾；不是把所有Exception或超时当未执行。没有按御神兔、地图、职业或技能ID加例外。

## 阶段与实际路径

| 阶段 | 明确失败的条件 | 收尾与返回 |
| --- | --- | --- |
| 首包/准入/授权 | 畸形首包、入口关闭/容量、无效票据、选择代次变化或已有Zone lease | 不建新存档/Map角色，返回准确Game/连接代次/原请求的负回执；不触碰已有角色lease |
| 资源准备尚未开始 | 静态校正明确拒绝，且尚未开始冷加载 | 只释放本次授权的选人lease，原World返回选角 |
| 完整Attach后的Game准备 | 资格/属性/库存值等明确校正失败；尚未执行Map预约 | 先恢复原严格结果，再退休准确健康检查点、保存已接纳内存前缀并释放原Archive owner；有实际Released回执后才记录终态负结果与返回选角 |
| Map预约 | Map真实预约执行器在admission gate内核实该角色没有保留的预约/actor/占用 | 返回携真实Map、owner、原根和seed hash的拒绝凭据，同时fence该owner epoch，防迟到预约创建旧角色；Game验证后走同一准备失败收尾 |
| 共同入场Prepare失败 | 实际Game/Map已经共同Abort，且原Archive owner实际释放 | 沿用共同Abort证明；清理owner业务/前缀观察缓存，RPC直接返回原终态拒绝，不再把已完成取消包装成RPC未知 |
| 已提交/Finalize或来源不明 | 无可靠失败/释放证明、跨端断链、版本/身份冲突或部分冷加载状态不明 | 保留原根与实际资源；不能用异常类型、超时或不可达冒充Abort/未占用 |

Game的`MapEntryPreparation`只记录本次是否开始资产准备、完整Attach后取得的准确owner和已解析地图，不是另一份资产权威。部分冷加载若尚无可验证owner，不发“没有存档归属”的假证明。

## 公共实现与不变量

### Game资格与释放

- `EntryQualificationFailures`只将准备阶段的数据/库存/参数/格式/溢出及合同InvalidValue作为明确校正拒绝；合同身份/状态冲突、版本冲突、IO和不可用不靠异常类型升级为安全拒绝。
- `map-entry-qualification`和离线复活的角色命令登记expected failure，明确拒绝使用ExecutedFailure而不隔离整个角色FIFO。已经接纳的内存变化不重做、不任意回滚，最终按原前缀保存。
- `AbortMapSeedAsync`复核原账号/角色、token和epoch。复用`ClearFailedSessionOperations`在原PG串行点确认严格根：未提交先写永久拒绝，已提交只由实际冷快照安装后确认；没有重新执行领取。`RequireResolvedRoleOperations`在仍有未决严格根时阻止释放。
- 同token/Game的冷重载使用Archive原epoch；重载后仍复核准确owner。退休/保存健康检查点后走现有`DetachAsync`，最终以原生Archive Released回执作跨进程释放凭据。
- 临时IO/容量/恢复等待在原owner和固定回执下退避重试（250ms至5s），不把一次清理失败缓存成只能重启恢复的入场故障。等待期间原entry标记cleanup pending并计入未决；身份/版本冲突仍保留，不换owner强行清理。
- 未请求Map的准备失败，或Map确切预约拒绝，复用有界`GameZoneEntryRejections`保存终态观察。附带原Archive释放证据，Map拒绝另带实际Map证明；原根重放/Resolve读同一结果。没有伪造共同参与者或actor身份。

### Map预约拒绝

`MapRuntime.ReserveActorForEntry → PrepareActor`保留原正向路径。遇到可判定的值/静态资源失败，持admission gate检查：原operation没有preparation、该角色没有admittedOwners记录、没有该operation/owner的actor。发现部分资源或已有预约时仍抛出、保留恢复，绝不声称没有actor。

确实无资源时，使用既有retired owner epoch机制fence旧代次并返回`MapActorReservationRejection`。最终分配actor的门内增加一次epoch复核，关闭“资格检查后、分配前刚被拒绝fence”的并发窗口。原owner迟到请求不能创建角色，新实际epoch可正常再尝试；拒绝重复预约不能污染已有预约。

`MapActorReserve`内部返回改为`MapActorReservationResult`（准确Admission或准确Rejection二选一），Game、Map、Gateway及其依赖必须一起发布；不回退到旧返回结构。Gateway校验拒绝来自其实际Map，不能拿另一Map的负结果释放角色。

### 客户端返回与未知结果

Game在仍持有原World选择预约时，准确释放本次Zone lease并清选择，复用已确认的S23181零+42选角分支，以及S13856额度/S60647列表与其stage2完成帧。未解析地图时该选角分支的map字段为空0，不捏造地图定义。旧版本、旧Zone generation或已退休预约不能清掉新选择。

此处发送位于业务释放终态之后。列表读取、codec或发送失败只终止对应World展示连接，不把已经完成的释放改成未知，更不重做钱物操作。

Gateway复用`RpcRequestTimeoutMilliseconds`作为Zone入场等待上限，默认30秒。明确调用失败立即Abort该Zone；超过等待时间也Abort该Zone的真实网络流，但继续await/解析同一Game请求，保留原根与归属。此等待保护没有取消业务Task、清除未知责任或重新授权新actor；晚到正结果只安装供准确Close使用的admission，不在已关闭的客户端上打开Map输出。

## 验证与剩余边界

必要五服务生产增量编译，以及故障最小验证工程编译通过（0警告/错误）。本次只运行以下三组直接相关的实际故障复现，不跑全量/压力/其它玩法组：

1. `Entry failure terminal cleanup, native selection return and repeated owner reuse reproduction`：实际LocalServer公共清理、两个同角色重入代次、此前已接纳变化只保存一次、实际Archive释放证据、健康检查点移除、错误owner不释放、World锁和Zone lease不泄漏、原生选角/列表顺序、旧连接不能清新选择、展示发送失败仍安全结束；清理IO失败一次能在原任务内自动恢复。另检验真实Gateway等待器：关闭加载连接但原Task仍未完成/未取消/只执行一次，迟到结果仍被观察；完成后的取消不会误断健康连接。真实Archive journal中的严格未决根能阻止清理，且不阻塞另一角色。
2. `Map entry reservation refusal, late actor fence and new owner retry reproduction`：实际MapRuntime无actor负结果、固定重放、修正seed迟到仍不能创建旧actor、新epoch正常创建、重复拒绝不能fence已有预约、负结果JSON及释放/Map身份校验。
3. `Game early Zone refusal exact receipts and active lease preservation`：原授权/重放及已有lease保留。

18个修改生产文件的`server:reuse:check`通过，所选源码/测试/文档的`git diff --check`、五份正文/报告的编码/冲突/相对链接检查通过；无静态字段确认，未执行`--database`或迁库。验证日志在`work/tmp/entry-failure-cleanup-{production-build,repro-build,repro,reuse}-20261017.log`。一次旧MSBuild节点沿用系统TEMP导致权限失败，改用本进程work TEMP并禁用共享构建节点后完成；没有停止别的构建服务或修改全局环境。此前编译期缺少命名空间、nullable struct、测试枚举/只读属性以及重试模式书写错误均已修正，不能将中间失败记成通过。

本轮没有更新/重启运行服务，也没有创建或修改开发PG账号/角色；测试只使用内存权威、当前只读静态库，以及隔离在work/runtime下的随机加密journal（原测试根已清理）。真实客户端失败回选角、断线提示、跨进程丢ACK/长故障、共同Abort后所有输出组合及部分冷加载恢复仍待集中测试。永久身份/版本冲突不会因本机制被自动放行；既有旧owner quarantine不做无凭据重置。

最终只读运行采样为`work/tmp/entry-failure-cleanup-runtime-boundary-20261017.json`；当前运行Core与本批最终构建哈希不同，因此不宣称新机制完整构建已经发布，亦不将运行健康当作本批实机验收。

原当前正文保存在`docs/history/snapshots/20261017/entry-failure-public-cleanup-before/docs/`。本批源代码完成、最小验证、发布和真实画面验收分别记录。
