# Game单参与者结果的原Map来源水位

## 实际故障与证据边界

真实原号5537/2969第24轮以正常攻击97次击杀11074首领55720，HP116910→0，本人仍存活；随后等待任务所需Buff时连接结束，原号正常Close/Archive Confirmed。`work/logs/20261018/quest-holy-city-completion/after-journey24-status.json`记录Game未决2、Map未决1。Map原实例日志持续出现`MapGameLocalCompletionRequest.Validate`原line75拒绝，再经`MapCommonParticipantAdapter.CompleteGameLocalAsync`进入RPC未决结果。原失败保留，不能把自然击杀通过写成后续奖励/出本成功。

原合同line75是一组来源、参与者及投影条件的合并拒绝，RPC层只保留类型/栈，没有原正文或失败水位。管理接口没有导出该原body。`ServiceRpcLedger`日志中`root`来自`call.RequestId`，是传输请求ID，不等于`Source.OperationId`业务根；重试产生多个传输ID不能作为重复业务事务或角色关联证据。现有材料不足以确认本次究竟是哪项条件失败。

已排除“服务端SceneEvent输入prefix0必然被该合同拒绝”的猜测：合同不读取ReceiveSequence/inputPrefix，只要求Map独立SourceSequence为正。`CaptureBusinessFacts`对所有来源都增加BusinessSequence；Game按来源允许Recovery/SceneEvent使用无客户端正文及ReceiveSequence0。客户端原生输入的正prefix门仍在Game原准入保留。

## 公共修正与候选依据

源码可构造一个明确的混域反例：source在Map水位8捕获，稍后进入Game共同规划时缓存投影baseline已经是10，纯资产结果水位为11。原sender以Game缓存baseline调用CreateUpdate，产生expectedAssetRevision10；原合同明确要求该期待值不能大于source.BeforeAssetRevision8，因此拒绝。普通World商城推进Game LocalSequence本身不修改该投影baseline，不能仅凭用户购物就确认此交错已经发生；本次实际原水位仍未知。这项修正为当前源码归约出的公共候选，不冒称已经证明第24轮根因。

新sender仅在**没有existing共同plan、尚未admit**，且结果无Map profile/装备/技能/投影、场景或地面变化时，把Update期待水位固定为原source.Facts.BeforeAssetRevision，保留实际结果水位、原SourceSequence、完整来源hash及投影版本。提交前复用相同的source/update合同shape，防止把一个形状已不合格的新Game结果先提交后才发现。Map仍按原冻结来源、原actor及投影版本资格检查，不放宽Map的合同或真实资产版本约束。

已有plan及已经冻结的本地完成请求不走新绑定；transport retry不改原body，不重做已提交业务，不把旧Unknown改成Abort或成功。旧实例未决根的恢复范围需依据其原固定body另行确认，本补丁不包含清owner、伪造回执或角色补值。

合同原有判断拆成参与者、ordinary identity、原source、资产水位和Map投影五类可定位诊断。Map对能够核对到原Action的首次合同失败记录UTC、角色、真实业务根、原sourceKind/ReceiveSequence/SourceSequence、源/期待/结果水位及投影版本，每Action仅一次；不输出全帧、凭据或原body，不因诊断新建业务根。RPC安全日志策略保持不变。

production14后最后只读复核发现，若先校验正文并记录失败、再核真实authenticated source，错误Game authority可用原identity/reference加坏Update提前消耗原Action的一次诊断标记。已仅把Map适配器顺序改为“必要common identity存在→RequireSource原Game/Map身份→完整合同→合格来源的失败诊断”；缺失身份或来源不匹配不触碰记号。未改变资产/终态合同或旧请求，此1文件reuse及diff-check通过；该调整需要额外一次必要Map/依赖重编，原水位组件结果仍独立有效，尚未宣称调整后的构建或运行通过。

## 修改与验证

生产范围为`MapGameBusinessMessages.cs`、`GameMapBridge.cs`、`MapCommonParticipantAdapter.GameLocal.cs`、`MapRuntime.GameBusiness.cs`及`MapRuntime.CommonResults.cs`。选定5源的server:reuse:check通过，定向diff-check无错误。

新增唯一故障相关入口`--game-local-source-watermark-proposal`，使用分离的真实Coordinator/Journal完成凭据、JSON及MapProjection应用，准备复现8→10→11水位交错、Native/Recovery来源、原冻结坏body字节不变且继续拒绝，以及源/水位/投影/HP/终态负例。不连接PG、不创建持久账号夹具、不登录，不把分离组件当真实Game/Map dispatcher、旧未决根恢复或副本通关验证。

private57第一次因并行新增背包扩展的四处ushort/short模式常量转换失败，原日志保留；只将相同32767常量显式转为ushort后，private57b实际零警告零错误（22.98秒）。新增唯一`game-local-source-watermark-proposal1`实际通过两个来源及严格负例，原件`work/logs/20261018/quest-holy-city-completion/game-local-source-watermark-proposal1/`。完整生产构建14实际零警告零错误（12.23秒），不重复既有组或全量回归。截至本记录尚未部署，也未恢复旧固定根或验收实际副本交付；运行身份及操作另由[圣城前任务运行记录](../../deployments/quest-holy-city-completion-20261018.md)集中维护。

后续将实际Game认证身份资格提前到合同失败诊断之前，避免错误来源抢占原Action的诊断标记；必要生产构建15实际零警告零错误，并依用户明确授权按第九批完整更新。五服务新实例已Ready、196文件SHA一致，旧实例按真实退出/租约释放保留crash-retired（safelyStopped=false），不称旧fixed根原地恢复。新的正常协议旅程尚待实际继续，未用GM或角色补值弥补第24轮未知结果。
