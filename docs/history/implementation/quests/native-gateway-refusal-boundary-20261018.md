# 原生区域确认的业务拒绝与连接故障边界

## 实际故障

用户反馈登录后立即断开。本批Map日志中character15/route6/input66和character2970/route7/input72均在正常初始化若干未迁移RMI后，因C22457的`Gateway activation mode or selected node is not qualified`从`SceneGatewayActivationPackets.Read`、`WarmNativeGatewayActivation`、`Routing.ProcessAsync`抛出，最终终止连接。此前未迁移RMI只是记录，不是这条异常栈的直接断线原因。五服务Ready及未决0不能证明本次原生输入处理成功；原失败日志和用户时序保留，由[本轮运行记录](../../deployments/quest-holy-city-completion-20261018.md)集中引用。

## 公共处理

正文仍为当前C22457的u16 root、u16 selectedNode、u32 activationKind。读取器继续严格核对完整字段和无尾字节，但保留未知/零原值，由公共Catalog决定业务资格。手动确认继续要求kind0及规范选择节点，真实几何、原始root/node及Game本人分支条件没有放宽。自动回报的selectedNode0另按下述原区域来源处理；未知模式没有被解释为传送、成功或新功能解锁。

本批当前Impact远程MCP已核对完整SHA与base：`LoadGateway1411FD2E0`只把signed32正eventId插入事件槽，原3/5为eventId高DWORD、原4/6为kind低DWORD；`1404FA390`把该低DWORD复制到自动区域对象+16，root来自原8；`14053F650`发送root、selectedNode0、该原kind。enter/leave分别由`14053FBE0`/`14053FBF0`传0/1，记录见`work/exports/gateway-auto-kind-20261018/current-kind-conclusion.md`及同批原件。只据此接kind0/1，kind2等仍精确拒绝，不猜行为。

Catalog第二事件槽改用既有typed槽读取结果，非正事件哨兵在自动和交互家族保持一致；不再在后续门中错误地只为手动家族接受-1。正的第二事件、未知flags/kind、非唯一GATEWAY几何仍保留诊断。Map自动node0只观察同owner/scene租约的原始边界资格或原生产源已共同确认的receipt，重复回报不创建GUID、共同事务、native选择或第二任务根，不修改占用集合；区域真正执行仍由原几何producer及共同完成账本负责。已确认receipt只由原自动producer成功确认后登记，切场景随角色事件状态退休。

Map只在原生传送的Warm与Capture资格段，把可定位的资格失败包装为私有`NativeGatewayActivationRefused`。Warm拒绝时尚无Map预约或ActionEntry；Capture拒绝经原有负路径释放实际预约，尚无ActionEntry或远程共同提交。Forward只捕获这一私有类型，记录UTC、character、map、原inputPrefix、warm/capture阶段、root/node/kind和真实来源XY，不打印全帧或认证资料，也不发送成功包或假传送。loading FIFO排队的原请求沿原prefix正常拒绝，不终止后续ready。

截断、尾字节、丢失原owner/route、已有ActionEntry、共同提交/安装或未知完成故障维持原异常边界；没有在Routing层吞全部InvalidDataException，也没有把已提交事务当成失败重做。后续业务若要接通另一activationKind，仍须独立当前依据和公共资格消费者。

## 必要验证与范围

生产4文件轻静态通过：`SceneGatewayActivationPackets.cs`、`MapRuntime.GameBusiness.cs`、`MapRuntime.GameSceneEvents.cs`、`ClientSceneGatewayCatalog.cs`；定向diff-check无实质错误。`SceneGatewayActivationTests`同步区分结构读取与未知模式资格拒绝，并核S002 gateway1的自动-1槽来源。

新增`--native-gateway-refusal-proposal`，使用实际内存Map/common初始化与loading FIFO，验证未知mode排队后正常拒绝仍ready、四种无效root/node不提交或发成功、当前规范gateway11合法请求仍到Game、gateway1的自动node0及重复回报不生成native业务根、自动未知kind不执行、截断/尾字节仍抛，以及同一Map角色正常退休。Game消费者在该组件明确返回pre-admission拒绝，不伪造成功传送。自动正例仅证当前几何观察和不重复native提交，未声称已确认receipt重放或客户端步行验收。该组不读写PG、不创建持久账号夹具、不登录或重启，也不把原生客户端画面、未知模式或副本通关算入验收。

首任务只读核对另有明确边界：3227只有`AcceptSetRevive 2 11`，3261奖励113197→S002/event26只有`Event_SpellOn`，二者均无任务传送动作。默认出生落在gateway4/root103几何内，该图只有地名ScreenMessage而无TPA；上线后真实回报已确认这一来源，准确字段见下文。旧版断线请求没有留存正文，不反推其准确root，也不因此扩展首任务自动接取或教学族。

本次已完成唯一必要private55正常依赖增量构建，0警告0错误、48.96秒，原日志为`work/logs/20261018/newbie-journey-build55.log`。总负责人于本地21:36仅运行新增入口一次，`work/logs/20261018/quest-holy-city-completion/native-gateway-refusal-proposal1.log`实际PASS；同目录`native-gateway-refusal.json`记录：loading FIFO中的完整但未合格请求正常拒绝且继续ready，6次预准入资格拒绝、1次规范手动来源到Game、自动node0及重复回报不创建新native业务根、2次结构错误保持严格异常、正常退休。该唯一手动提交在组件中由Game明确pre-admission拒绝，因此不能称为真实传送、GUI验收或副本通关；本组也未覆盖已共同确认receipt重放。未重新运行旧组、登录用户角色或修改PG。

同一原日志保留S002生成器530..547的`unqualified-passive-macro-selector/effect-event-header-owner-unavailable`以及14857缺失/歧义来源诊断。这些未接事件不在本组通过范围内，未把诊断改成成功、未为了本次登录修复扩大实现。

production13必要完整构建已零警告零错误，第八批已部署，五服务Ready、196个运行文件与构建一致。旧五服务原排空均Drained且未决0；旧Map在随后Quiesce因清理AggregateException进入RecoveryRequired，未称为正常退出。总负责人按本任务允许必要重启的既有授权，只处理精确已排空的故障Map并保留SafelyStopped=false及原失败，其余正常停服。实际切换、PID及健康由[运行记录](../../deployments/quest-holy-city-completion-20261018.md)集中维护，本记录不重复运行流水。

更新后用户实际反馈“可以正常进图并保持连接”。新Map原日志`work/logs/20261018/services/map/53f12d5b291a4f9e91609375f6c9c147/stdout.log:28`实际记录UTC `2026-10-18T13:51:09.6022657Z`：character2970、map2、inputPrefix60、gateway4、rootEvent103、selectedNode0、activationKind0、位置(466.198,437.207)，`sourceState=already-committed`，原sourceId `2ef35d11-207a-4778-ba8c-5642516384bf`、sourceSequence1。这已证实原生自动回报精确观察到原已确认来源；root103是出生地名提示而非任务传送。用户保持连接，World同一21:51窗口仍正常购物。

该实机事实不是“重复confirmed回放测试”，也未验收地名提示的GUI视觉、传送图或其它任务通关。组件重复回报范围仍独立于这次单个已确认来源观察。生产源码继续冻结，没有为确认而再次登录、补值或运行测试。
