# 运营快照重复全量下载与显式发布

本批修复开发五服务在角色已经退出后仍持续从PG下载商城目录的问题。业务PG仍由Archive唯一访问；未修改商城数据、角色进度、owner或业务DDL。用户要求完成当前批后暂停，范围不扩到新手旅程或其它数据库审计。

## 原因与原运行证据

`ConfigurationSnapshot`原先每2秒调用`Reload`。Game的`ItemMallManagementStore.ReadPublished`向Archive发空参数`MallCatalogRead`，先下载完整`ManagedMallSnapshot`，之后才比较revision。Archive对应管理执行每次新建商城Store，构造器以previous=null读取迁移状态、商城revision、全部`mall_products.product_json`及限购关联、目录树；因此版本没有变化也会重新读PG和传完整目录。Archive自己已有的商城快照并未用于该RPC。现代Game实际经`GameApplication`调用`LegacyGameComposition`组装，不能因类名含Legacy否认它是当前运行路径。

相邻运营配置有同类较小重复：Game每2秒请求`RuntimeConfigurationRead`，Archive以previous=null读取配置revision、runtime JSON、强化revision/设置/等级规则；Map另每2秒向Game取快照。Archive自身商城/运营轮询在revision不变时只读revision，仍属无变化发现查询。GM单例商城未启用轮询；其交互请求和真实写入另行保留。

原运行EStats证据`work/logs/20261018/quest-holy-city-completion/tcp-estats5.json`以Windows TCP DataBytesIn/Out实际累计12秒，并非连接数推算：PG→Archive约1,147,382B/s，Archive→Game约1,466,415B/s；另两条PG连接各约1,212B/s。角色已Closed/Confirmed、驱动已退，没有编译或外部HTTP下载。源码2秒全量链与该方向/体量一致；未把进程名dotnet或连接存在单独当作流量证据。正常Archive日志仅记启动/失败，不含成功SQL逐请求计数，所以“每2秒”来自当前源码，非日志实测排名。

## 公共实现

`ConfigurationSnapshot`改为构造时加载一次，之后只消费提交发布或明确`Reload`。所有共享使用者默认不启用周期发现，显式请求旧startPolling=true会诊断拒绝。Game/Archive商城、Game/Archive运营配置和Map运营缓存均不创建2秒计时器。原角色保存、队列deadline、租约及内存健康维护不属于本批运营发现路径，未因本次问题删除。

单publisher以pending请求合并并发Reload。旧读取在途时的新请求不会被直接丢弃，原publisher安装后继续读取最新一次；释放claim边缘到达的请求也被接续处理，避免移除轮询后永久停在旧值。读取失败保留旧完整快照并向明确调用者返回失败，后续显式重载可恢复，不以新计时器兜底。共用组件还覆盖独立强化与场景活动配置，已同步默认无轮询；活动UTC窗口继续由场景判断，已发布的配置不再因4秒无人编辑自动过期，缺失/畸形显式reload仍关闭活动。现代Map确实持有该活动Catalog并供所有场景policy读取；同一Map `ConfigurationReload`现明确调用该实例的`Reload`，运营JSON不依赖后台发现，原活动placement/source membership更改仍要求重启。商城activities JSON与该场景文件不是同一来源。

Archive唯一host已有缓存供`RuntimeConfigurationRead/MallCatalogRead`返回，仍验证闭合空参数，不逐请求新建全表Store。正常写入的原PG事务/回执先Committed，再刷新Archive host缓存；已提交原根的Execute/Resolve重放可重试发布，Confirm不会重新加载。刷新异常仅记录已提交、发布未确认，不能把它当业务回滚或重做运营修改。

`ServiceSnapshotPublisher`复用现有operator身份和管理端口，闭合域为运营与商城，无SQL或任意回调参数。运营按Archive→Game→Map观察/重载，商城按Archive→Game；比较同一revision与内容hash。Archive观察未匹配原提交时停止继续发布；Game/Map失败分别显示未确认。明确源重载可重新读取Archive的PG快照，之后更新消费者；它只重发发布请求，不重做原业务事务。读取源、持久提交、缓存发布确认是三个不同阶段。

## 正常writer与明确恢复入口

| 入口 | 提交后发布 |
| --- | --- |
| GM运营配置保存 | Archive缓存更新后，公共publisher观察Archive、重载Game和Map，并返回各自revision/hash/applied |
| GM运营配置reload | 明确重载Archive源，再重载Game和Map；已有配置读取接口只观察，不暗藏周期 |
| GM商城商品save/delete、整目录import、目录tree、activities、activities/import | 共用`RespondCommitted`，保留提交revision，返回`committed=true`及发布状态；后续网络失败不重做修改 |
| `Impact.Gm --mall-import` | 原导入/抓包归档完成后明确发布商城；输出已提交与发布结果 |
| `Impact.Server <workspace> strengthening-config ...` | 除show外，原强化修改完成后明确发布运营配置；不启动游戏权威 |
| `POST /api/gm/mall/reload` | 明确重载Archive商城、Game目录和GM本地缓存；没有商品写入 |

直接离线工具/SQL修改不伪装为在线已发布；运行期间的人工维护完成后使用对应明确reload入口。原版本CAS、审计、严格回执、失败旧快照及保存确认机制保留。商城购买/发货不是运营目录变更，不触发目录广播。`MallPacketArchive`仅归档抓包，不因归档反复下载目录。

## 必要检查与验证边界

修改源清单`operating-snapshot-source-files.txt`位于上述日志目录。`operating-snapshot-reuse1.log`对15个修改server文件PASS，未做全量巡检/测试。共同私有build46首次因新增hash方法里Archive方法名遮蔽命名空间CS0119失败，原日志保留；改完整限定名，后续共同构建47的其它测试装配失败亦保留，最终build48零警告零错误、26.50秒，本组复用其DLL，没有单独再编译测试项目。48后仅补Map显式reload活动实例一处生产调用，`operating-snapshot-activity-reuse.log`单文件PASS，交最后必要生产构建覆盖，不重跑不受影响的快照组件组。

新独立入口`--operating-snapshot-proposal`实际PASS，原件`operating-snapshot-proposal1.log`：1000次普通缓存读不做源I/O、在途旧读+新通知合并到最新、失败保留旧值/明确重载恢复、显式周期请求拒绝、运营3方/商城2方发布顺序、原版本/hash匹配和提交后消费者失败未确认。使用实际公共组件的分离状态和替代管理连接，不创建账号、角色、schema或夹具，也不声称真实PG写入或实机发布通过。历史SceneActivity断言随无周期语义调整，未运行其夹具组。

当前源实现、共同必要编译及本组最小复现已完成；GM工具/Compatibility本次修改入口的必要编译、完整运行更新和修后同口径12秒TCP对比由总负责人收口。真实运营写入与跨服务断线发布恢复未在本批运行时制造，列为待集中验证。没有因本次改动重复Timing14、client-trigger/gateway/609旧通过组或继续新手旅程。最终切换与实际流量对比由[集中部署记录](../../deployments/quest-holy-city-completion-20261018.md)登记。

后续实际收口：完整production-build11零警告零错误，已覆盖GM/Compatibility和Map最后reload调用；第六批正常排空更新后196文件一致、五服务authenticated/Ready且未决0，GM正常恢复。修后同口径12秒TCP样本的现存PG连接收发均0，Game总接收约240.55B/s、Archive约80.24B/s，持续MB级下载消失；原件tcp-estats6.json。真实运营修改/丢回执边界仍按前段待集中验证，未据空闲样本扩大结论。按用户要求本批完成后暂停，未继续任务。
