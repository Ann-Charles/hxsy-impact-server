# 当前Impact电影完成回报与任务事件登记

适用Impact18.0.1.58，game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。本批只研究当前Impact，未新增V15参考。远程 `192.168.1.9:13336` 预检、模块/base/完整输入SHA确认和全部后续请求使用同一端点；没有超时、端点切换或未决请求。原请求与原结果完整留在 `work/exports/impact-client-trigger-20261018/`，错误探索不回填为已确认。

## 当前原值、原生消费者和线格式

规范库S609/event601原值先执行 `Event_PlayCutScene Newcutscene_609_01 13 0`，再 `Event_AddClientTriggerEvent 13 0 613`，之后改变601状态；event704第二片对应 `Newcutscene_609_02` 和661。注册不等于立刻执行613/661。当前同类原值还存在sourceMode73，未映射为秒数或普通延时。

当前宏名解析器 `1411F99F0` 返回枚举34，`1411FBF20` 将三个数值放动作对象+4/+40/+44。这里只确认布局；13本人受众和mode0对应电影完成的服务端业务映射，依据同类原值紧邻电影的关系、当前原生单槽通知与现有公共self选择器，显式作为本地候选，不声称找到官服服务端实现。

| 身份 | 当前确认链 | ID后的正文 |
| --- | --- | --- |
| Zone851/S37838 | factory `1410CEAA0` → shared reader `14108F750`；dispatch `141175D80` → interface+1904 → `140410610` → `1403BEBC0` | 单个u16，消息对象+32 |
| Zone307/C30079 | registration `14114FBE1` → word `14174C598`；sender `1403AFF70`，共享writer `140385354`；factory `1410CB770` | 单个u16，消息对象+8 |

S37838消费者写本人player+1668的u16槽并将+1670置1，后一次登记覆盖前一次；token0不会回报。`140325810` 主更新先推进电影，再调用 `1403C2F60`：armed且 `14129F4E0(manager,1)` 已非playing时，将原u16通过C30079回报，然后清槽与armed。因此自然结束、原生Stop或skip均可走该条件；开始播放、登记本身或登录不等于完成。opaque token没有固定为规范事件编号的必要。

S8155当前运行时构造器 `140404360` 使用表 `1414C4BD0`，+1664实际消费者为 `140411320`。普通含`New`的电影走 `1412A00F0` mode1，常规flags36；自然时钟推进 `1412A1A30` 达到channel+44后调用 `1412A2FB0` Stop。早先探索的其它接口表不作为本消息消费者依据。`AcceptTriggerEvent`命令、movie Trigger/QTE的SuccessFunc/FailureFunc也没有被混作C2S完成回报。

## 当前资源与协议模拟时点

首次研究时，规范库C_CutScene的client_id2/3引用两片，规范package_resource_index尚未收入它们的payload。按当前原始安装game.bin和packageindex完整SHA均与规范dataset一致后，复用既有NFS读取器从 `cutscene` 目录提取 `.txt`；未修改原始安装或覆盖已登记样本。本轮后续规范追加见末节，保留该初始缺口的时间边界。

| 资源 | 原始头 | payload SHA-256 |
| --- | --- | --- |
| Newcutscene_609_01.txt | TimeLength48、StartTime0、RepeatStartTime0、Visible52、EventID0 | `2f388a65fda292e0da7ba138ba345f1041e5db31021972512f0179f494defb4b` |
| Newcutscene_609_02.txt | TimeLength46、StartTime0、RepeatStartTime0、Visible52、EventID0 | `3fda7958e929c97b28ab06832c2ef886437dc75f77bddd438e1c35328f1a300f` |

`14129F580` 加载stem+.txt，`1412A0A80` 解析首TimeLength写channel+44。资源提取参数、容器偏移与压缩/原始长度在 `movie-extraction.log`，原文件保留同目录。协议驱动应以收到的真实S8155和同版本原文件时长模拟实际经过的播放时间，收到真实S37838后回同opaque token。48/46不是服务端定时执行callback的条件，也不证明图形客户端电影已可见；当前资料Catalog接线见末节，禁止在驱动写文件名到秒数的成功特例或将本批原始导出作为并行运行定义。

## 公共实现及共同完成

`SceneClientTriggerRegistration(Selector,SourceMode,EventId)`由Catalog按类接入，只接受当前13/0/非零callback；资格预先包含callback全图，但不放普通延时队列。世界node hook和patrol arrival缺玩家上下文时明确拒绝。变量、FX、演员与609战斗的验证由对应实施记录负责。

Map按原角色FIFO和真实reservation预留单槽。movie所属RunId/原操作、登记步骤、MapRouteBinding（owner、场景、lease/incarnation、routeGeneration）与回调一起冻结，S8155在前一个已共同完成的电影步骤发布，S37838随登记步骤共同完成后发布并armed。并发登记拒绝覆盖；未完成/未知共同操作不另造token或root。token在同Zone连接跨Map迁移时不重复，零值和耗尽返回诊断；连接序列保留有界容量，不查询PG、不轮询。

C30079只携带u16，不能提供角色、地图、事件或成功事实。Map只从精确活动槽捕获生产源，Game再验证原登记步骤、规范callback闭包及本人已提交pending outbox。该来源的SourceId固定为登记共同操作ID；原生回报共同完成后才消费槽并接受该callback，Abort保留，未知决定保留原预约，未知/已消费/旧场景回报不生产任务根。发包失败不会重做已共同完成的登记或任务事务。

## 持久恢复与显式迁移

新增 `character_asset_state.pending_client_trigger` 单列text，带JSON object约束和中文comment。同角色资产批写入/读取/消费；注册和清除使用原事务与版本，无独立写连接。持久值含原登记ID、图来源/游标、callback、原token及电影名，不把旧actor/route当恢复后的权威。

同Map正常重新入场由Game从持久来源重新授权新binding，只恢复未完成电影S8155和原token的S37838，不重跑已执行的战斗/击杀/整图，也不把登录当完成。即使已保存的原图终结记录被正常裁剪，pending来源仍保留。Map旧槽退休；真正进入其它Map时Game撤回foreign-map outbox。通用GM任务重测清理该待回报来源。重复原route Open恢复具有独立幂等记忆，消费过的seed不能被重新armed。

显式工具：`Impact.PostgresSetup upgrade-quest-client-trigger F:/AI/hxsy`。只处理本列及约束/comment，要求原owner正常释放/确切恢复并停服；没有重跑全库升级、清owner或伪造Confirmed。本代理未执行业务DDL、部署或登录。总负责人已在第五批执行该唯一迁移1项及完整production-build10切换；PID、原故障恢复、196文件一致性和真实owner恢复仅引用[集中部署记录](../../deployments/quest-holy-city-completion-20261018.md#第五批电影回报609后段和战斗时点更新)，不在此重复运行流水。

## 已执行检查及边界

- `client-trigger-tests-build1.log` 正常依赖增量0警告0错误。首次 `client-trigger-replay1.log` 因测试误用默认JsonSerializer无法构造既有IReadOnlySet失败，原文保留；改用实际跨服务ArchiveJson，不修改生产codec规避此错误。
- `client-trigger-tests-build2.log` 0/0，`client-trigger-replay2.log` PASS：真实生产slot、双codec/现代消息入口、Game规范来源校验、跨服务JSON、持久列codec、同电影恢复、原token/回调保留、共同重放/Abort、不同route/incarnation、未知/重复回报和退休。全部是分离组件，无PG、账号/角色创建、owner接管、实际电影或完整609通关声明。
- `gateway-boundary2.log` PASS，当前6/6出口定义与真实enter/leave边界；此前失败原文保留，不重跑已通过609state6或其它旧组。
- `client-trigger-reuse.log` 初次因把tools路径传入仅支持server文件的检查器而拒绝；`client-trigger-reuse2.log` 对实际18个server修改文件PASS。没有运行全量测试或历史审计。
- `client-trigger-tests-build3.log` 最后必要增量0/0，50.99秒；只运行 `client-trigger-replay3.log`，PASS新增消费后重复Open不能重置slot，以及实际 `RmiCatalog.Load`读取完整合法JSON并核C30079/307、S37838/851身份。没有重复gateway/609旧通过组。原两条RMI注释以现有严格schema登记，未加入未知顶级属性或虚构枚举。
- 分离组件完成时，PG列实际应用、五服务切换、真实C30079、断线实测及完整609旅程均待运行证据；后来DDL与切换已由上述部署记录确认。组件不宣称PG列实际读写往返、真实C30079、完整609旅程或图形客户端电影可见，后续以真实旅程记录另行验收。

完整源码清单：`work/logs/20261018/quest-holy-city-completion/client-trigger-source-files.txt`；测试新增 `FiveServiceLiveProtocolTests.ClientTriggers.cs` 和单独 `--scene-client-trigger-proposal`。没有将早期组件PASS当作后来新增边界已经验证。

## 演出原件与时长规范追加

新增`ClientCutsceneTimingCatalog.Get(observedStem)`，只从同一规范SQLite读取原payload、校验SHA及原样本身份，再解析具名`TimeLength/StartTime/RepeatStartTime`。对应物理列为`time_length_seconds/start_time_raw/repeat_start_time_raw`；独立`cutscene_resource_field_dictionary`保留当前地址证据，原字节保存在`cutscene_resources.payload`，每个`scene_event`原宏/表哈希保存在`cutscene_resource_sources`。`NaturalDuration`只对StartTime与RepeatStartTime均为0的来源合格；其它值和缺失stem明确诊断，不回退秒数。Visible/EventID不在本轮升级语义或运行映射。

导出工具`export_cutscene_timings.py`按所选规范scene_event扫描`Event_PlayCutScene/Event_PlayEventCutScene`，经既有NFS读取器核当前安装game/index、原包索引条目、容器完整SHA、资源键/偏移/压缩及原长。`cutscene-append`在写事务前重复验证实际安装和原payload，拒绝与已有档案/包事实冲突；短事务仅追加新档案、原来源和包索引事实，原表不重建。未来完整资料重建通过`ClientCutsceneResourceStore.Copy`保留原档案并重新核对脚本引用。导出JSON只作一次性导入输入，不是驱动运行来源。

实际扫描S002/S609/S11074/S613共14个不同stem、14条原宏引用；后两图未增加电影stem。`cutscene-import-manifest2.json`归档全部来源，旧manifest1保留。14份原件实际追加成功，重复相同导入Added0；Catalog读回全部14份及其payloadSHA，均为零StartTime/RepeatStartTime，609两份为48/46秒。未知`Unknown_cutscene_not_registered`拒绝为`cutscene-resource-not-archived`。这不是播放、ACK或609通关验收。

规范库文件由2,040,496,128字节/SHA`c9985525b9a5929a5f6cf68b3a16ce4bce468e7b376eacdb3f4ce63633a601bb`，合法追加为2,040,680,448字节/SHA`23e63696f98ed91dd36e9fe626426a997ca2e47f1b2797fc0a635b0362e3e779`。`dataset`原game/index、source_summary摘要`fb317435f953c3b3fea77c9becccb1d2d44cc865da1f669de7beb3e09ca51796`、imported_utc、user_version5、1167原来源、1425362原字段字典均未变；包索引事实10519→10533。只新增14演出档案/14引用/3字段语义，不改已登记样本或业务PG。before/after的完整文件hash、mtime与元数据在`cutscene-db-before.json`及`cutscene-db-after.json`。现役五服务不消费Timing新增表，未因此重新部署。

必要ClientData工具构建采用正常项目依赖、私有`work/build/newbie-journey`目录及2核上限，`cutscene-tools-build1.log`零警告零错误、25.10秒；随后将编译窗口交旅程build45，不并发构建。仅运行上述导入、14项只读回验、未知stem拒绝和幂等追加；`cutscene-reuse1/2.log`因本机uv缓存/临时目录访问失败保留，改进程级工作区cache/TEMP/TMP后`cutscene-reuse3.log`对3个新增/修改server文件及`--database`具名检查PASS。没有重跑旧client-trigger/gateway/609组或全量测试。

常用入口`client:cutscenes:export/append/read`已登记Taskfile；实际原始日志均在`work/logs/20261018/quest-holy-city-completion/`，原资源/manifest在`work/exports/impact-client-trigger-20261018/`。协议驱动以真实S8155的stem查询上述Catalog，等自然时长并取得真实S37838后回同token；真实回传和后续教学推进由旅程单独验收。

后续第五批已实际应用专用pending_client_trigger DDL，并以完整build10复制196个运行文件，五服务authenticated/Ready，见[运行记录](../../deployments/quest-holy-city-completion-20261018.md#第五批电影回报609后段和战斗时点更新)。这补充的是DDL与发布事实；尚未用真实电影C30079或完整609结果替代本节分离组件边界。
