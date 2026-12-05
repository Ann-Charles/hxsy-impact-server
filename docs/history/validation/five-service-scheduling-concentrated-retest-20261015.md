# 公共调度与 Map 调用链百人复验

本批按用户明确授权，发布[公共调度优化](../implementation/services/five-service-scheduling-map-latency-20261015.md)的最新完整构建，使用原生HTTP/RSA/五字节RC4、五个真实服务进程、当前开发PG及规范静态SQLite重跑百人集中矩阵。旧基线为[上一批完整结果](five-service-concentrated-tests-20261015.md)的`live-100-hop-final`，本批完整证据保存在`work/tmp/five-service-scheduling-retest-20261015/`。

本批包含首轮实测、依据实测追加的公共修复及修复后复验。测试与生产编译分开记录，早期失败保留；不得把源码、夹具修正或局部通过写成整组成功。

## 对照口径

- 100角色同图；基线每人4轮、A实际资产行锁期间其余99人每人4轮、A断线重入后每人2轮、五服务正常停服重启后每人2轮。每轮依次等待本角色移动确认和精确递增经验回包，每类共1196个样本。
- A持12288条未来地图来源；行锁期间要求A最终退休确实尚未完成，B完成后才解除锁。之后核对完整来源集合、真实owner释放及HP17最终保存，100角色重新认证入场，A完成Map2→3→2及菜单返回，最终逐角色PG经验与已确认结果一致。
- 移动沿原夹具使用相同源/目标XY，验证确认链；不能当作持续移动、密集AOI、真实战斗或商店压力验收。正常停服重启不代替进程崩溃/掉电恢复。
- 客户端p95为`ceil(n*.95)-1`，p50沿旧夹具的lower median。Game阶段日志仅记录总耗时≥500ms的共同操作；阶段表是慢GameBusiness条件样本，包含少量god/HP等共同业务，不能冒称全部经验请求或将各阶段p95相加。
- 原夹具最终逐角色串行Close/WaitReleased/经验检查不计入上述延迟样本。修复后的最终轮将这段收尾改为最多8并发，所有真实释放及精确经验断言保留；整组墙钟时间不作严格性能对比。突发、A锁窗及五服务停服/重启负载保持相同。

## 首轮最新构建结果

`live-100-latest.json`完整1组通过、0失败，耗时581527.7ms。fixture `rg48bf237f6772`的100账号/100角色正常清理。基线四轮24795.5ms；A仍持行锁时99人四轮25693.1ms，约为本轮基线的1.036倍。五服务正常停服42555.2ms、启动11280.4ms，精确来源/owner/HP17/跨图及经验断言均通过。

| 阶段 | 移动p95：旧→首轮（ms） | 经验p95：旧→首轮（ms） |
| --- | --- | --- |
| 基线 | 1546.8→114.5 | 7448.9→7135.6 |
| A行锁期间，99人 | 1724.8→124.5 | 8484.4→11559.5 |
| 断线重入后 | 1339.8→160.4 | 6184.6→7616.3 |
| 五服务重启后 | 1952.6→103.6 | 11277.4→6674.5 |

移动确认p95下降约88%～95%，但经验仍有秒级长尾，部分窗口退步，不能以整组通过宣布性能完成。1202条慢GameBusiness中owner-wait p95为0，接纳阶段p95约4035.8ms；重启后200条慢业务即使接纳p95约0.2ms，总耗时p95仍约6481.2ms，Map五个阶段仍各有约1～1.8秒等待。首轮定向测试已于UTC06:39:41结束，原生基线UTC06:41:33才开始，未重叠。

## 根据实测追加的公共修复

公共Coordinator/Participant只保留plan、hash及有界回执图，却把外部完整before/after资产候选预算作为自己的全局字节计费，重复占用32MiB额度。另全局512项或`最大角色数×2`只够百人约5条未保存共同操作，与每角色32条留存窗口不匹配，普通内存操作因此可能集体等Archive保存前缀。

现在原caller reservation值仍冻结并严格用于同根重放检查，纯账本另按自己保留的身份、字符串、参与者及最大回执图作保守元数据计费；固定32MiB预算不扩大。真正持有before/after的角色`CommonHistory`继续原每角色32MiB、32项限制；Map实际持有完整request的字节预算同样保留。生产入口使用统一`ForOwners`，项数按已声明角色容量×每角色窗口推导；每角色限额、Data/Completion/negative通道和实际字节限额均继续执行。首次容量重试日志区分全局项数、单角色项数和元数据字节原因，不输出body。

新增100 owner×6条已共同完成但未保存的公共窗口测试：600条、每条声明8MiB外部reservation，纯账本保守计账26,236,032字节，低于原33,554,432字节上限。此为计账与回执测试，没有分配600份8MiB资产，不能用它代替实际资产原子性或CLR堆占用测量。

Map另收窄职业owner→runtime读取、同owner多Buff的生命周期捕获及真实预约参与者的Buff/属性前后图像，见[快照捕获记录](../implementation/services/five-service-map-snapshot-capture-20261015.md)。没有采用不完整Version缓存，普通玩家也不能直接推断成一百个独立效果runtime。

## 定向验证及夹具问题

初次13组为12过1失败：新增Gather预约断言把实际死亡提交与资源定义的延迟通知ready混用。修正夹具后Gather通过，包括原72个生成器变体及source/target预约暂缓、无关C移动、解除后只完成一次。

预算修复后7组为6过1失败：CommonCapacity（含600窗口）、MapRuntime满载、事件纯状态/内存共同完成、Buff生命周期及Gather通过。额外属性不可变帧组失败于既有夹具：`Create(4)`保存原始观测HP362/max351，注册时实际已夹到351，夹具却用原profile构造HP361/max351回执，正确被生产严格校验拒绝。仅修`VerifyScenePublication`局部有效HP，不更改原始观测或放宽生产资格；单组复验结果随后补入。

## 第二轮失败及续租修复

`final-run/live-100-final.json`未通过，192105.7ms后在A退休回选角阶段超时；只取得基线和A行锁两个窗口，不能作为完整恢复成功。两窗口移动p95为118.1/124.1ms，经验p95为6544.0/6709.8ms；804条慢共同业务的容量重试均为0，接纳p95仅0.1ms。预算修复消除了本轮接纳等待，但各Map远程阶段仍有约1～2秒等待。

Game最终保存资格检查发现owner有效期失效，Archive续租出现超时。公共续租原有两个工作者同步等待网络，一个角色的慢续租会占据其中一个；Archive typed Renew又使用等待行锁的读取。现在Remote按已加载owner保留一个真实异步flight，两个派发者启动后继续其他owner；最终Detach/Dispose关闭新续租并等待本角色已有flight，真实Release不能越过仍执行的续租。Archive仅Renew改为非阻塞锁定读取，区分仍有效且被锁的Busy与缺失/更换/已过期的OwnerLost。token、epoch、Game归属与原60秒租期不放宽；真正持锁超过有效期仍不能伪续租复活。

原fixture `rgfa4a6921cd24`的100角色和未知退休证据保留。正常down实际返回RecoveryRequired后，核对进程实例身份并保存原状态，异常结束该次合成测试的Gateway/Game/Map；Login/Archive随后通过公共stop正常停止。没有改PG owner、伪造SafelyStopped/Committed或强行清理失败数据，详细证据在`final-run/abnormal-recovery/`。

续租修复生产与测试项目编译均0警告、0错误；3组定向验证通过：受控两个挂起Remote续租不占派发者、精确owner单flight与Detach/Dispose真实join；旧同步交接/未知提交恢复；修正后的不可变属性帧。11个修改生产文件的复用检查通过。

## 续租修复后百人复验

第三轮使用`IMPACT_PERF_DIAGNOSTICS=1`的可关闭[分段观测](../implementation/services/five-service-rpc-performance-observation-20261015.md)，该轮尚未改变RPC协议或原调度语义；证据位于`renewal-run/`。完整1组通过、0失败，426401.2ms，fixture `rge14177f5168f`的100角色正常清理。A仍锁住时99人24331.2ms，对照基线25963.4ms；A恢复、12288来源、正常停服保存HP17、重启、跨图及最终精确经验全部通过，未再失去续租权威。正常down44693.3ms、up10211.3ms。最终收尾8并发，整组墙钟不作严格性能对比。

| 阶段 | 移动p95（ms） | 经验p95（ms） |
| --- | --- | --- |
| 基线 | 188.6 | 6558.9 |
| A行锁，99人 | 122.7 | 7391.4 |
| 断线重入后 | 130.2 | 6248.9 |
| 五服务重启后 | 123.3 | 6333.4 |

1204条慢GameBusiness的capacityWaits均为0，owner-wait p95为0，admit p95为0.1ms，说明本轮未再被公共预算迫使等待保存。经验仍有秒级等待，不算性能完成。

## RPC实测瓶颈与公共修复

第三轮基线UTC07:09:21.198～07:09:47.159的聚合日志中，Map reader处理共同请求累计约20.3秒、所有reader busy累计约22.6秒；这是按窗口内发射的桶统计，边界桶可能跨相邻窗口，不能作精确CPU剖析。单条Prepare/Decision/Release约63.7/68.6/57.9KB，reader busy均值约18.1/16.0/13.8ms，Finalize/Confirm约2.0/3.1ms。百人同轮反复经过同一个接收链，累积量与约6秒经验延迟一致。

同窗Map handler Prepare均值21.6ms，其余约0.9～7.0ms，线程池排队均值小于0.3ms；Tick总均值7.9ms、最大19.3ms，每轮约9次UpdateActors累计均值7.5ms。Map响应outbox与写入没有秒级等待，当前证据不支持先扩大数据库并发或改Tick语义。

据此继续修公共RPC：正向Commit已具备Prepared资格，停止重复发送只用于未准备Abort恢复的OriginalPreparation，Abort仍保留原固定来源；内部RPC升级显式v2，HMAC绑定完整路由/会话/序号/关联及完整PayloadHash，收包仍先独立核对整个body的SHA256再验HMAC，避免在HMAC上下文再次重建完整body。双方Hello/Challenge严格拒绝v1，不自动降级，须五服务同批更新。接收预处理的有界并行与严格按帧顺序发布结果在后续复验记录。

有界[纯预处理](../implementation/services/five-service-rpc-ordered-preprocessing-20261015.md)在已有帧/字节预算内并行Parse、完整Verify、CallHash；唯一consumer继续按物理帧序号进行关联核对、ledger接纳和Confirm。前帧失败不允许后帧先发布，关闭须真实join。预处理并行后的readerBusy为可能重叠的每帧wall量，不能再求和当作单reader串行占用。

## 第四轮与继续紧凑化

`rpc-run/live-100-rpc.json`完整1组通过、0失败，fixture `rg83136855a4cb`的100角色正常清理。基线四轮10643.2ms，A仍锁住时99人10771.1ms；来源、顺序/经验防重、退休、正常停服重启及跨图完整检查通过。五服务随后经公共down正常停止。

| 阶段 | 移动p95（ms） | 经验p95（ms） |
| --- | --- | --- |
| 基线 | 174.1 | 2883.8 |
| A行锁，99人 | 175.8 | 3047.4 |
| 断线重入后 | 163.9 | 3042.6 |
| 五服务重启后 | 70.7 | 3130.1 |

原生端经验p95较第三轮下降约51%～59%。但Prepare和Release仍占主要耗时：按基线时间桶边界夹取的400条慢GameBusiness，remote-prepare/release均值约668/569ms，local-prepare约101ms，admit约0.36ms。该夹取有日志桶边界推定，完整样本表及说明见`rpc-run/baseline-common-bracket-statistics.json`。正向Decision帧已约68.6→5.7KB，Prepare/Release仍含完整候选与重复证明，继续从公共契约消除重复值。

该轮构建未包含随后仅针对“取消回调抛异常时仍实际join”的Dispose finally保护；正常性能与恢复路径结果归属于该轮真实DLL，不能写成最终源码全覆盖。该保护、紧凑Release及精确来源引用统一纳入最终构建，另执行定向故障检查与最新百人复验。

## 最终紧凑契约与必要验证

[紧凑Release](../implementation/services/five-service-map-compact-release-20261015.md)只携带一份完整Completion，以及每个实际参与者的完整Identity/Participant/FinalizeId/CompletionHash引用。Game工厂从真正共同完成快照核对全部prepared/applied/finalized、原决定及真实确认，再生成引用；Map核全参与者集合、完整证明hash及自身journal中真正的Completion/Finalized集合。Game本地仍使用完整快照，不把缺证明的partial snapshot冒充完成。原根发布flight、防重和失败重试保留，缓存淘汰后的本地Released entry也先核原hash。

GameBusiness Prepare统一改为精确来源引用，不再回传Map自己保留的全文。Map仍从真实actions[root].Business全文重新算规范SHA256/字节数，核定原root、完整Binding、SourceSequence、BeforeAssetRevision和plan.FixedProposal，再调用同一原算法；未知来源拒绝，不根据Game宣称值重造来源。旧全文分支已移除，同批v2服务完整更新。该整类优化不能夸大为本轮GM大帧主因：本次gm来源约2KB，实际Prepare平均只从63656.7降到63065.5字节（约0.93%）。

最终生产及测试项目均增量编译通过，0警告、0错误；9个修改生产文件的复用检查通过。最终2组定向检查均通过，包括：真实C角色来源引用/身份/序号/hash负例、同根Prepare及唯一Abort恢复；紧凑Release缺/重/错确认、内部自洽替换proof、未本地确认、重放不重发布及codec至少减半；RPC v2篡改/旧版拒绝、帧顺序、容量、断链防重；取消回调抛错仍join两条实际纯任务。Peer清理也确保reader报错后仍join outbox，保留双方原异常。证据为`build-compact-*.log`、`compact-reuse-check.log`、`compact-focused.json/.log`。

## 最终构建百人结果

最新完整构建运行于`compact-run/`，启动前及正常停服重启后196个文件与构建逐一hash一致、实际进程身份一致。本轮未重叠任何编译或定向测试。`live-100-compact.json`完整1组通过、0失败，UTC07:35:02.132～07:41:21.845，379713.3ms；100账号/角色`rg71f07efb5b22`正常清理。最终收尾8并发，整组时间不与旧串行收尾作性能比较。

基线100人四轮9036.3ms，A仍持实际资产行锁时99人四轮8813.2ms；B完成后才解锁A，A随后真实退休/释放及再入场成功。12288来源集合、HP17、跨Map2→3→2、菜单返回、正常停服重启及逐角色最终PG精确经验全部通过。正常五服务down42906.7ms、up10990.2ms；不把这个正常停服结果当作崩溃/掉电恢复。旧第二轮失败现场仍保留，没有冒充清理或恢复成功。

| 阶段 | 移动p95：旧→最终（ms） | 经验p95：旧→最终（ms） | 经验p95下降 |
| --- | --- | --- | --- |
| 基线 | 1546.8→182.7 | 7448.9→2434.9 | 67.3% |
| A行锁，99人 | 1724.8→206.5 | 8484.4→2682.3 | 68.4% |
| 断线重入后 | 1339.8→144.6 | 6184.6→2605.0 | 57.9% |
| 五服务重启后 | 1952.6→155.0 | 11277.4→2552.2 | 77.4% |

最终1196条慢GameBusiness均有完整阶段日志，capacityWaits全部为0，owner-wait p95为0。下表是总耗时≥500ms的条件样本p95，旧样本1201条含少量god/HP等操作，最终样本1196条；不能冒称逐请求完全配对或全部客户端请求分布，各阶段p95不能相加。

| Game共同阶段 | 旧p95（ms） | 最终p95（ms） |
| --- | --- | --- |
| owner-wait | 1340.3 | 0.0 |
| plan | 84.7 | 271.5 |
| admit | 2632.6 | 0.8 |
| local-prepare | 52.1 | 430.2 |
| remote-prepare | 2358.8 | 721.7 |
| apply | 2281.5 | 673.7 |
| finalize | 1653.6 | 564.2 |
| confirm | 1461.8 | 428.2 |
| release | 2197.5 | 599.1 |
| total | 8925.7 | 2559.8 |

紧凑Release实际平均57923.4→14672.6字节，下降74.7%；Map该阶段预处理wall均值24.87→8.26ms、orderedWait9.52→2.76ms。最终经验p95比第四轮再降约12.0%～18.5%。来源引用对本轮Prepare只减少约0.93%字节，不能把它列作主要收益或声称NPC事实造成了本轮大帧。

**结论：本轮未观察到A的行锁等待传播到无关B，顺序/防重与正常退休恢复通过；百人实时性能仍未达标。** 经验p95仍2.43～2.68秒，remote-prepare/apply/release及本地规划/准备仍有长尾；部分本地阶段p95上升，未完成内部分项CPU/锁剖析，不能隐藏该变化或继续归因数据库。闭合Prepare仍约63KB，应继续量化完整候选的规范化/投影和公共调度成本，不能按GM/物品加快速例外。并行readerBusy不得求和当CPU占用。

尚未覆盖持续位移的密集AOI、多人战斗/购买/喝药混合长测、实际客户端展示及崩溃/掉电组合；完全缺失Map来源不构成NotStarted/Aborted证明，保持Unknown/拒绝，不吞异常生成成功。最终定向故障与最新百人矩阵均已执行，不再以部署触发重复回归。

客户端原样本、阶段与比较见`compact-run-statistics.json`、`compact-run-comparison.json`、`compact-versus-renewal-comparison.json`，基线分段观测见`compact-run/baseline-perf.json`与`baseline-common-bracket-statistics.json`。确认结束后已关闭临时性能日志，复用同一构建正常启动；196文件hash/进程身份再次一致，6545～6548及6601～6605全部监听。五宿主经认证的管理健康均Ready、接纳开启、UnresolvedOperations为0，Gateway HTTP health为ready。该仅观测开关变化未重跑压力，证据为`runtime-build-final-normal.json`、`health-final-*.json`及正常up/down日志。
