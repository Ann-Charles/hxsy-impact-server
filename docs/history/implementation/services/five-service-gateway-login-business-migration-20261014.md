# 五服务首批业务迁入：Gateway、Login与唯一Game过渡内核

阶段说明：本页保留S2/当次搬移证据；后续Game已移出旧Compatibility库，当前工程和结构以[Game S4记录](five-service-game-business-migration-20261014.md)及[layout](../../snapshots/20261016/project/layout.md)为准。

日期：2026-10-14。依据用户“开始迁入业务，源码的目录和结构树也优化一下”授权，接续[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)的S2/S3，并提供必要的World/Zone过渡接线。本批为源码实现与必要生产编译/修改文件检查，未部署、未启动宿主、未生成运行配置、未访问业务库或IDA。本记录不代替实机、多人或故障验收。

## 实际迁入范围

| 职责 | 实际实现 | 边界 |
| --- | --- | --- |
| Gateway | `Services/Impact.Gateway`持外部6545 HTTP及6546/6547/6548原生TCP；复用原RMI codec、握手/RC4、每连接输入泵和可靠单writer | HTTP本批只有注册、登录、健康；旧GM与运行配置管理写端点未迁入 |
| Login | `Services/Impact.Login`经Archive进行账号注册/认证，持一次性launcher票据、原生Login连接绑定和World票据 | 不加载PG凭据、不开外部socket，不复制账号SQL或密码算法；World消费绑定准确Gateway部署/实例/连接代际 |
| Archive账号 | `Hosts/Impact.PersistenceHost`增真实Login角色授权的账号RPC，复用原共池、执行工作者、PG事务与回执 | 原Game-v2 DTO/hash字节保持不变；现代账号调用保留真实ServiceKind/Login身份，不伪装为Game |
| Game过渡 | `Services/Impact.Game.Compatibility`将准确Gateway route的明文输入送入唯一旧World/Zone业务内核，并通过反向RPC发布明文输出 | Game不再打开外部listener；场景算法仍在过渡Game内核，Map仍未迁入业务 |
| 目录/宿主 | 物理分为Shared、Hosts、Services、Compatibility；薄宿主选择实际应用factory | namespace/程序集/SQL逻辑名保留；算法只有一份编译归属，不向各进程复制旧Server |

当前结构树见[layout](../../snapshots/20261016/project/layout.md)，搬移前后hash、工程引用和活动源码链接记录见[目录整理](five-service-source-layout-20261014.md)。Gateway和Login不依赖Compatibility或PG库；明确的Game过渡库允许复用Compatibility。旧组合宿主只编译Program。生产依赖检查禁止exe引用、循环或未经登记的跨边界依赖。

## 统一入口与顺序

Gateway拥有原生连接Generation和唯一RC4状态。Login C8消费launcher票据，C2发World票据；Game World C17100通过真实Game→Login服务调用消费World票据，旧Zone票据留在同一Game内核。旧LocalAuthenticationService复用抽出的票据算法，属于未切换运行路径，不能同时成为新部署的认证权威。

World/Zone使用IGameConnection公共入口；唯一LegacyGameComposition复用已实现的角色资产权威、调度、场景提交和异步Archive保存。RemoteGameConnection只持明文有界队列，不持socket或RC4。准确route需匹配已认证Gateway及当前代际；每route输入严格递增，重复最后序号需相同hash。接纳输入不等待业务handler或资产保存。Close只使用实际Accepted前缀，EndInput后消费已接纳FIFO，再等待原完整session、角色/场景退休与最终保存。未决角色退出不能冒称Finalized，也不会撤销其他角色的准入。

Input观察超时保持原request/hash，不把超时认定为未执行。只读ResolveInput先等待同一认证来源已持有的原RPC工厂，再依据有界原request→序号接纳记录和真实route前缀判断；记录不存在或被裁剪时保持Unknown，不能以另一消息的较高前缀代替原请求证明。正常排空保留准确退休Close回执；原链路物理断开则退休绑定旧peer的route，不把原session移接到新Gateway/Game身份。

业务可靠输出先入唯一Game连接writer，再经已认证的Gateway反向入口进入原native writer，Gateway物理写完才返回Written；Flush验证原SendSequence前缀。Queued不等于Written，传输失败不重复执行业务。可丢弃消息的eligibility仍在Game本地writer判断，冻结明文后进入RPC；它与旧单进程“紧贴RC4前最后判断”的时间边界不同，跨服务的场景route栅栏需随S5继续收口，不能宣称已保持旧准确最后时刻资格。callback不进入线上契约。

## 事务、未知结果与角色隔离

真实业务RPC复用Shared认证/帧/有界公平Outbox，使用准确角色、部署、运行实例、build、双nonce/HMAC、session及严格帧序号。操作名闭集，不传SQL、callback、事务或运行对象。单调用观察超时不Abort共享peer；容量满返回明确执行前拒绝，完成查询与输出保留预算。错误结果也Confirm运输回执，避免失败槽位长期占满；运输Confirm不替代业务Committed。

Login账号调用在原Archive执行器中复用PG事务、密码处理和固定根回执；注册及认证若出现Unknown，保留原producer/build/root/hash/account scope，仅Resolve原操作。未决账号A不会阻止无关账号B。Login恢复日志只存必要身份/固定hash元数据，不落密码或原始credential JSON；认证密码只在有界接纳值中短期存在。恢复可显式重新连接同部署Archive的新实例，仅限具备持久根的Archive能力；其他服务运行身份保持钉住，票据/连接不能静默跨实例继承。详细链见[账号桥](five-service-login-archive-account-bridge-20261014.md)。

Game通过已有Game-v2 Archive客户端使用真实宿主实例与build，配置的部署身份必须一致，不回本地PG。线上HP、普通玩法内存结果及异步固定批次策略不改变。旧组合宿主和新Game使用同一进程生命周期权威文件租约；这是避免重复运行内核的启动保护，不是角色之间的业务锁。过渡期还拒绝旧组合端口已经被占用时启动新Game。

## 配置与正常停服

公共host配置增加显式`applicationConfigurationFile`，限忽略的本角色运行目录内单独`.local.json`文件。模板为`config/services/{gateway,login,game}-application.example.json`及`archive-accounts.example.json`；`*.example.json`本身不会作为运行配置。Archive原native配置继续保存PG目标。Management操作员材料与服务材料按实际字节区分，双方ACL使用真实role/deployment，必要build授权显式填写，不自动接受任意服务或捏造Game身份。

配对材料必须相同：Gateway↔Game、Gateway/Game↔Login、Login↔Archive分别匹配其真实端点的材料；不同文件名不能代替材料核对。当前Login业务端点对两种允许角色使用同一业务key，Gateway和Game的Login客户端应填同一端点材料。独立链路与操作员材料分开；模板不包含凭据或自动生成授权。Manager初始化公共配置不代表这些应用文件、NativeArchive配置及业务ACL已经完成，实际启动前需显式准备。当前仍只支持loopback内部链路。

正常顺序由公共Manager关闭Gateway/Login新准入，Game完成已接纳输入与原session，保留Gateway物理输出路径直到完成，再退休Login/Gateway；Archive最后排空/停服。Game早期关闭标志会在晚创建RPC时重施，不能因Start继续而重新开放新Open。Stop前必须完成原Drain，最终Seal封闭全准入后加入工厂及物理回复前缀，再退休socket/key。对未决事务、角色保存或物理输出不假报正常完成，不强杀掩盖Unknown。

整合最后补齐两种准确准入结果：运输或Game连接预算明确拒绝Open时，返回`Admitted=false`且不创建原session，Gateway直接退休未建立的route，不伪造待Close owner。原Close运输错误已经被消费或观察过期时，新的运输查询仍只携同一准确route/Accepted前缀，等待同一个session或读取退休回执；不创建第二次业务退出/保存，不让旧运输错误永久遮住后来已完成的退休结果。

## 本次检查与待集中测试

必要生产filter（19个根）构建通过，0警告、0错误；Gateway操作员/业务key材料约束的修正后，定向增量编译GatewayHost通过。Login部分启动恢复与旧WorldList共用codec收口时，必要编译发现LocalServer清理using遗漏CryptographicException命名空间，已恢复。准确Open拒绝/Close观察最后收口后，最终生产filter增量`--no-restore`构建4.93秒，0警告、0错误，完整消费者产物同步到最终源码。20个生产工程依赖检查通过，无exe引用、循环或未登记跨边界引用；23个工程的39条ProjectReference、19个filter路径、196个活动RMI源码路径及12个SQL资源检查无缺口。

修改文件轻量检查通过，90个服务端源码的`server:reuse:check`通过，未涉及字段确认因而未执行`--database`。选中文件的UTF-8、JSON/XML/Python语法、文档链接、冲突/空白及大小检查通过；检查清单和日志留在`work/tmp/five-service-business/`。不编译测试工程，不执行模块回归、全量测试、并发压力、故障注入或部署。目录搬移的hash检查及原有通过记录不能充当本轮业务运行验证。

待集中测试：

- 当前客户端注册/登录→native C8/C2→World C17100→选人/Zone，非法及重复票据、过期、断线重连和原Login关闭时World票据有效性。
- 原生RC4单reader/writer、慢接收/背压、连续输入、重复序号不同hash、准确Accepted与Written前缀；Input ACK遗失时Resolve、容量拒绝及Close重试。
- 账号重复注册/认证、Archive迟提交/丢ACK/重启、新producer恢复原固定根；A超时/未决时B仍可登录或进行游戏操作，密码不出现在日志/恢复文件。
- Gateway/Game物理断链的准确原route退休，不复用旧代际；原角色退出保存未决、退休回执裁剪、早期启动失败与Start/Drain重叠。
- Game旧内核唯一权威、角色顺序/原子资产/防重不回退、在线HP无保存、正常退出最终保存；Zone先于World的排空与Archive最后停服。
- 发布完整依赖、当前运行配置及端口冲突、RMI反射/SQL资源加载；管理HTTP未迁功能保持明确缺口。

下一阶段按S4迁角色生命周期/资产，再按S5迁Map场景权威和跨域共同决定。Map不能提前启用新的场景写者，旧保护直到其替代契约与集中验证明确后才退出。
