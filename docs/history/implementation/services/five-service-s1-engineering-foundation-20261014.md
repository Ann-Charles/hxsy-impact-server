# 五服务 S1：公共契约与工程依赖首批

日期：2026-10-14。用户授权按[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)开始工程改造，以[AzerothCore固定源码研究](../../research/azerothcore/azerothcore-architecture-study-20261014.md)为职责/执行上下文参考。本批落实S1的公共纯库与生产依赖边界；不移植WoW协议/数据，也不新增外部框架。

## 结果与真实边界

| 工程 | 本批唯一归属 | 依赖 |
| --- | --- | --- |
| `Impact.Service.Contracts` | 服务/部署/实例、角色/场景/连接代次、公共信封/预算/健康及共同完成值与校验 | 无项目/外部包/应用框架引用 |
| `Impact.Persistence.Contracts` | 原Archive v2纯值协议、固定请求/hash/回执与显式身份适配 | Service.Contracts |
| `Impact.Service.Transport` | 原Archive认证、帧、分块、按owner有界Outbox | Persistence.Contracts → Service.Contracts |
| `Impact.Client.Protocol` | 原RC4、连接流水、Packet/RMI元数据及已核纯codec闭集 | 无项目/外部包/应用框架引用 |
| `Impact.Server.Compatibility` | 原角色/场景/存储及未解耦业务投影的过渡类库，无可执行入口 | 上述公共库、现有PG/静态SQLite/ASP.NET依赖 |
| 旧`Impact.Server` | 现有组合宿主的Program入口 | Compatibility，业务代码不重复编译 |
| Archive、GM、资料工具、PG结构工具 | 各自可执行入口 | 共享类库，不再引用游戏exe |

旧业务源码按现有功能路径保留，只由Compatibility通过单一Compile清单编译；纯协议/传输源真实移入自己的工程。没有复制第二套资产、场景、随机或持久化执行者。12份PG嵌入SQL继续使用原`Impact.Server.Persistence.Postgres.Schema.*`逻辑名，避免程序集变化破坏读取。原namespace及必要internal友元访问保留。

本批没有创建或启用Gateway/Login/Game/Map的独立业务宿主。Compatibility仍包含角色、场景、业务PG与投影的实际耦合，是明确过渡区；它不能作为未来Gateway/Map直连PG的许可，也不表示角色/场景职责已经完成拆分。公共信封和共同完成值仅声明/校验边界，新的鉴权路由、执行器、实际两域原子安装、因果发布和退休恢复仍需后续实现。

## 复用与顺序、原子性、防重

- [纯协议提取](five-service-client-protocol-extraction-20261014.md)真实移动25份源码，移动前后内容SHA-256相同，54条RMI源路径随之更新；没有修改当前线格式、RMI含义或业务支持状态。
- [传输提取](five-service-transport-extraction-20261014.md)保留原认证、控制/数据通道、帧与分块、容量预算、owner FIFO和完成前缀。nonce32字节常量归纯协议，分块DTO归Contracts，避免反向依赖；必要序列化原语开放供新程序集调用，算法不变。
- [公共值契约](five-service-contract-foundation-20261014.md)复用已有Archive固定hash/批次/Committed根，不重建第二套存档协议。共同完成声明必须有完整实际参与集合；单侧Applied、Received/Queued及构造DTO不能充当执行或持久成功。
- 角色原顺序/版本/归属、防重根、场景短提交、普通异步批次、在线HP内存和正常最终保存保持。迁移期继续使用单一旧执行权威，不并行启动新旧角色/场景，不因RPC失败回本地PG。
- 编译发现两处此前未收口的接线：初始金币long配置需显式checked转换到既有int请求/上限；Archive会话初始化调用了不存在的库存工厂。已用现有共享库存工厂、保留资格/事务路径修复，不新建成功例外或改变随机算法。
- 契约只读复核补齐Prepared/Commit消息必须使用预留Control通道；共同操作构造/反序列化与Advance保持一致，已Finalized/Aborted不能重新标Resolving。这些值校验不授予真实执行权限，新增边界留待集中测试。

## 构建与检查入口

`Hxsy.ServiceFoundation.slnf`只含本次10个生产根/依赖工程，排除测试、登录器和无关工具。`server:foundation:build`直接调用SDK构建该图，依赖只编译一次；旧Server和Archive是兄弟宿主，不再用“Archive引用Game exe”隐式准备构建。普通Archive构建仍只遍历其必要依赖。

`server:services:dependencies`检查11个生产工程的单向引用、纯库无业务包/应用框架、无exe引用/循环、旧宿主唯一Program编译及SQL逻辑名。原修改文件reuse入口支持新的server类库路径；RMI静态源扫描同时识别原业务协议目录和新纯库。已有任务文件的迁移路径与Markdown源码链接同步，历史地址/判断不改。

Archive管理的ready probe改为调用Archive自身`--health <workspace>`，复用现有认证健康命令，不再执行被引用的游戏DLL。此模式在任何PG启动/配置加载前分派，没有新增数据库探针。本批只做PowerShell语法检查，没有运行该probe或启停脚本。

初次Task构建被本机“未签名PowerShell脚本”策略阻止，还未进入SDK；构建任务改为直接SDK入口，没有改执行策略。随后一次必要生产编译发现上述两处接线错误；修复后增量生产编译成功，**0警告、0错误**。构建/恢复日志位于`work/tmp/five-service-s1/`，项目锁文件按新的直接依赖图更新，现有外部包版本保持。

修改文件检查结果：49份选定生产源码的reuse检查通过；94份选定源码/项目/锁文件/脚本/记录的UTF-8、冲突/尾空格、JSON/XML/Python语法、Markdown链接和Git格式检查通过。3份修改Python脚本Ruff及3份管理/构建PowerShell语法检查通过；生产依赖检查无exe引用或循环，25份协议源码内容哈希及唯一原路径检查通过。Archive构建的deps没有游戏exe，输出目录也没有残留的游戏DLL/exe。

测试工程只同步了类库引用与锁文件的项目节点：复用直接引用图相同的已构建资料工具元数据，核对原外部包版本/hash完全不变；没有restore、编译或运行测试工程。接口、故障、并发和客户端行为仍待集中测试，不将这次检查记成测试通过。

## 待集中测试

1. 新程序集中的原RC4/握手、半包取消、可靠FIFO/预算与实际发送前缀，以及已移动codec字节一致性；RMI身份/证据登记与残留业务编码完整性。
2. 纯值JSON构造/default struct、不可变集合、错服务/epoch/incarnation/路由、预算与角色来源序号；原ID异hash、缺少/重复参与方、Prepared/Applied/Finalize证据重放与严格non-Committed拒绝。
3. 新编译归属下的PG资源名/显式结构工具、Archive冷初始化、初始金币上限/重复初始化、同事务库存与成长、最终HP及回执；不因跨程序集丢掉内部入口或防重。
4. 原Archive运输/身份/控制预算、分块、slow peer、Unknown/Resolve/Confirm、丢ACK与迟到提交、重启后原稳定根解析、公平排队、正常最终保存与Archive最后退出。
5. 后续真正建立五宿主时验证角色/场景唯一权威、Game/Map共同处理、Gateway路由代次/因果输出、各断链点范围退休、实例重建及多人压力/实机。S1值声明、静态检查和编译不能代替这些执行与容量验收。

本批没有编译测试项目、运行功能/全量回归、访问数据库/IDA、结构升级、修改运行配置、部署、启动/停止服务、提交或推送。
