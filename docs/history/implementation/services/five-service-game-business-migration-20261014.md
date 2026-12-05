# 五服务S4：Game角色业务迁入与工程拆分

日期：2026-10-14。依据用户“开始迁GMAE”（上下文按Game处理）执行[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)的Game源码迁入。仅必要生产编译和修改文件轻量检查，未测试、部署、生成运行配置或访问数据库/IDA。场景仍在Game内明确分区，Map业务及跨域共同协议尚未迁入，不能据此宣称五服务运行完成。

## 实际工程与目录

| 工程/目录 | 实际职责 | 编译依赖边界 |
| --- | --- | --- |
| `Services/Impact.Game` | 角色生命周期、角色来源接线、公共发布、Game composition及真实Gateway输入/输出；独立GameHost应用factory | 引用Core、Game.Runtime和公共库，不引用Compatibility或另一个exe |
| `Services/Impact.Game.Runtime` | 原角色FIFO、有界公平调度、实际线程turn、依赖域、接纳/完成值及新角色来源封套 | 只引用Service.Contracts，无DB/宿主/package/framework依赖 |
| `Shared/Impact.Gameplay.Core` | 已有Domain算法、Catalog、业务codec和Store适配，供Game/Archive/工具复用 | 不依赖Game/Login应用或Hosting；保留原namespace及12个SQL资源LogicalName |
| `Services/Impact.Game/Characters` | World角色生命周期、创建/列表、角色业务服务及公共状态出口 | 复用Core算法，不复制另一份角色权威 |
| `Services/Impact.Game/SceneCompatibility` | 完整ZoneSession partial、场景创建/Tick适配、技能/GM实时接线 | 目前同Game程序集；S5建立真实共同协议后整体迁入Map，不能拆partial跨程序集 |
| `Services/Impact.Game/Composition`、`Transport` | 真实Game应用、唯一组合启动、准确Gateway route明文连接 | Game不开外部客户端端口、不持RC4；复用S2闭集RPC与准确接纳/退休前缀 |
| `Services/Impact.Game/Legacy` | 旧组合入口所需的HTTP/认证/运行配置/停服适配 | 仅旧薄宿主模式启用；现代Game不实例化本地认证权威 |
| `Compatibility/Impact.Server` | 只保留旧Program/工程，反向引用同一Game组合 | 与新Game共用唯一运行租约，互斥运行 |

原`Impact.Server.Compatibility`和`Impact.Game.Compatibility`库已从活动工程移除，源码没有留一份同名空壳。Core移562文件（550 C#、12 SQL），Game/Runtime移90文件，移动立即核对hash一致；新算法只保留一份实际源码。旧工程/锁定依赖/友元文件留在忽略的`work/tmp/game-migration/retired-library/`作为本次搬移证据，没有运行数据备份。现行结构树见[layout](../../snapshots/20261016/project/layout.md)。

Core目前仍含既有场景Domain和PG/SQLite兼容原语，因此是共享算法/存储适配库，**不能称为纯值库或PG原语已彻底独占Archive**。现代Game继续通过已有GameArchiveOnly策略与IsArchive目标拒绝本地业务SQL，PG读写仍走原typed Archive。源码剩余PG适配的物理纯化、场景算法归属及显式工具边界继续按S5/S6收口，不以目录重命名冒充全部存储拆分。

Archive生产工程只依赖Core与公共库，已消除对Game/Compatibility/Login应用的引用；其他工具按实际算法依赖更新，资料审计工具因当前仍使用场景构造而显式引用Game，记录为后续纯化点。旧测试工程引用已同步，但本轮未编译或执行。

## 角色生命周期唯一入口

新增`GameCharacterLifecycle`接管准确World认证、创建/列表消息、选人、Zone授权、回选人和World关闭；旧LocalServer只做输入泵、消息路由及场景projection创建。创建/列表复用CharacterSession和公共Store，商城World请求继续走已有公共资产/Archive入口，不按RMI另建数据库连接或业务成功例外。

World状态绑定真实Connection.Generation及递增SelectionVersion。Zone票据一次消费，绑定原World代际、选择版本及角色归属；Zone租约绑定实际Zone连接代际。旧票据/旧finalizer不能释放新选择的租约。选择返回先预约准确World，再在门外完成原Zone退出保存/输出，最后重验准确代际并发列表；不把正常排空改为跨角色共享屏障。

修正原finally盲释放：角色最终保存或原已接纳玩法排空失败时，准确角色/场景退休标记Unresolved并保留租约，不能先释放给新入场。正常完成后才释放准确租约和投影。现代Game的本地LocalAuthenticationService改为旧宿主模式惰性构造；Game模式访问会明确拒绝，认证仍归真实Login。删人原本缺少已实现的当前RMI及业务链，本批没有臆造协议，作为功能缺口保留。详见[生命周期记录](five-service-game-character-lifecycle-migration-20261014.md)。

整合审查补齐构造失败边界：场景注册后的全部初始化共用准确lease退休，独立清理scene、奖励绑定、HP状态和原资产attachment。若注册未给出准确lease或任一退休失败，抛明确初始化退休Unknown，LocalServer保留角色预约，不能因zone变量尚为null而误释放。未知初始化只保留该角色待恢复，其他角色继续按预算准入；自动恢复链尚需集中故障验证，本批不宣称失败构造已经完整自动恢复。

## 角色来源值与资产接纳

新`CharacterRoleOperation`冻结账号/角色、可选预期owner epoch、真实连接代次/序号或自然来源、请求载荷/hash、依赖域、持久策略和保留预算。载荷复制后捕获，所有生产RunCommand调用收口到唯一`SubmitRoleOperationAsync`，原方法仅留现有测试适配。角色冷归属先准备，实际调度绑定准确epoch；旧epoch和跨角色嵌套被拒绝，子操作不能扩大父操作的保留依赖域。

Zone消息、GM/发物/表现、商城购买/领取、死亡/任务奖励、冷工具和场景义务复用原角色调度。商城/GM发物明确DurableBeforeSuccess，普通购买/道具/成长保持原内存接纳和异步固定保存；在线HP仍仅内存，正常退出/停服保存。死亡来源复用首次封套；不重新生成自然防重根或重复抽取。调度给协程增加预算时也保留原RequestHash，不因重建envelope丢弃来源身份。

封套hash只是本次Game入口的诊断/资格元数据，不能替代商城订单、GMRequest、死亡来源或Archive固定批次hash/Committed水位；Executed不是业务提交成功。算法执行仍是本地适配，不把delegate、连接或事务传给Map/Archive。当前SceneDeferredAssetCommit及冷工具仍有同进程局部算法适配，尚未成为完整跨Game/Map固定提案。详见[角色入口记录](five-service-game-role-ingress-20261014.md)。

## 接线与实际检查

GameHost现factory为`GameApplicationFactory`，程序集为Impact.Game；共享Client.Protocol友元同步。S2内部RPC枚举Compatibility*保留原操作值/名称/hash语义，避免把应用物理迁入变成另一套传输；它不表示Game仍加载旧Compatibility程序集。原Game-v2 Archive DTO/hash、当前客户端codec和外部端口布局未改。

Game启动不再把6545–6548任意listener当成旧组合端。唯一运行租约与本机旧组合进程记录负责冲突判定，旧PID被复用时按原记录时间识别，不因正常Gateway存在拒绝Game启动；这不是Game/Gateway重启恢复的运行验收。S2退休回执淘汰后，按准确Gateway实例保留有界来源高水位，过旧Open明确不接纳，不能换运输requestId重建遗忘角色route。每来源窗口之外尚未首次Open的迟到连接也须重新建立新identity；来源元数据和回执均有界，不无限累计tombstone。

solution/filter、Taskfile、工具/Archive/测试工程引用、两现行RMI元数据和源码浏览路径已更新。复用检查器同步识别Game的Characters/SceneCompatibility/Composition/Legacy业务目录，避免目录变化绕过公共Buff/库存/货币/属性出口约束。

必要生产filter初次编译暴露生命周期提取遗漏Domain/Service.Contracts引用，已补；最终20个生产构建根增量编译12.47秒，0警告、0错误。21个生产工程依赖边界检查通过；71个选中文件的UTF-8/空白/冲突/JSON/XML/Python/文档链接与拟修改diff检查通过，29个实际变更服务源码复用检查通过，3个改动Python检查器Ruff通过。562个Core及90个Game/Runtime即时搬移hash一致，169条现行RMI `.cs`导航均存在。未确认新资料字段，因而未做数据库字段检查。

没有编译测试项目、运行回归/并发压力/故障注入或启停服务；编译不等于功能、故障恢复或百人容量验收。证据目录：`work/tmp/five-service-game-s4/`、`work/tmp/game-migration/`。

## 待集中测试与下一边界

- 真实客户端创建/列表/选人/Zone/回选人，重叠旧票、旧World关闭、旧Zonefinalizer、准确选择版本与角色租约；删除角色保留缺口。
- 最终保存失败不释放角色权威，退出/停服/断链原任务保留，旧组合宿主和新Game不能同时启动；旧客户端包与实际物理输出前缀一致。
- 注册/属性/职业资源/奖励绑定/资产Attach各阶段失败的准确初始化退休，清理失败时阻止同角色重入；Gateway在线情况下Game启动、旧进程记录过期/复用PID、退休高水位窗口与迟到Open的准入边界。
- 同角色连续输入、普通购买、商城/GM/奖励混合来源的顺序与原子性；A存储等待不拖住无关B，准确owner epoch及预算拒绝。
- 封套捕获后输入变化、原hash经过协程预算重建仍保留、自然来源重试、未知Archive结果恢复、防重复扣发与固定抽取。
- 在线HP无隐式保存、普通结果后台Committed水位及正常最终保存；严格商城/充值/GM操作的原成功点不因descriptor改变而提前。
- 程序集搬移后的SQL资源加载、RMI反射与源码导航、完整发布依赖；仅编译不验收运行容量。

下一步S5先实现真实Game/Map固定提案、预约/决策/共同完成与故障退休，再迁场景Tick/AI/战斗/AOI/掉落。Map不能提前启动第二套场景权威；旧同进程保护在替代机制完成前保持有效。后续管理HTTP与Core存储原语继续按真实职责收口，避免在SceneCompatibility上追加长期旁路。
