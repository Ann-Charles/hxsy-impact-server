# Game → Archive IPC 与管理入口（2026-10-14）

本轮按 [分进程部署合同](../../architecture/game-archive-deployment-plan-20261014.md) 实现生产源码。用户本轮未授权测试、运行配置修改、启服、库操作或部署；编译由总负责人统一执行。本记录不代表双进程运行、PG迁移或百人容量验收。

## 传输公共入口

- `Impact.Server/Persistence/Archive/ArchiveClient.cs`：Game复用一个客户端，control/data各自TCP、单reader及单writer。`ConnectAsync`校验两端同一Archive实例；`CallAsync`只接受已声明的消息类别，等待关联完成，不把入队成功当保存成功。角色/场景短内存提交期间禁止IPC。
- `Impact.Persistence.Contracts/ArchivePayloadTransfer.cs`：逻辑请求上限32MiB，超帧后发送同一固定载荷的分块。独立transfer/correlation/session仅表示一次传输，原batch/operation ID、语义hash、producer和owner不替换。重组完整校验前不进入PG；同一transfer的头、顺序、长度及hash变化明确拒绝。
- `ArchiveTransportOutbox.cs`：每路由owner FIFO；每轮仅写一帧后把仍有数据的owner放到ready队尾。其他角色大包不会长期占用数据writer，控制使用独立outbox/连接。保留字节、请求数、owner队深、写deadline及排空deadline有界。
- `ArchiveConnection.cs`：认证后仅有界准入dispatcher，不在读循环等待SQL。完整重组预算不足返回该请求Busy，使用有限元数据丢弃其剩余块，保持无关请求的连接。非法/乱序或突破拒绝元数据预算才关闭当前传输。
- `ArchiveFoundationHost.cs`：停止接纳和读取后，等待dispatcher完成已接纳工作，再排空各连接已接纳结果；零活动连接也等待dispatcher。超时明确失败，不宣称持久完成。

## 身份、预算与恢复

- 合同版本升为2；客户端proof绑定部署授权ID、每进程独立Game实例、transport session、构建/通道/challenge。部署ID只用于ACL，同一配置启动Game/GM/ready probe各自产生新runtime producer，不能用持久配置的GUID充当所有重启的进程ID。新增Archive返回proof，绑定Archive实例、ready/capability/schema及原challenge，避免伪服务返回Committed。密钥由本机忽略配置提供，不记入日志或文档。
- Game的pending关联同时保留固定JSON与canonical载荷，按实际载荷三倍加4KiB预约；序列化并发有界。decoder/reassembler填写可信`RetainedPayloadBytes`，Archive执行器使用该大小预约自己的解码/工作预算。
- Game pending对control保留请求数及字节预算，data不能用尽全体关联/内存容量。Typed业务Resolve/Confirm也实际走control，不与Execute共用data writer；控制消息传精简原ID/hash而非重新发送整份资产载荷。
- 数据帧1MiB、控制帧64KiB为候选默认值；逻辑32MiB，outbox/pending/reassembly各有边界。最大逻辑请求须在完整预算内才接纳，不能靠分块绕过总载荷限制。
- 字符串预算8MiB支持原商城最大4,000,000字节采集包的base64 typed载荷；仍受整个32MiB逻辑请求和分块/暂存预算约束。部署ID、操作ID、proof、诊断各自仍使用原小上限，不能借此放宽身份/鉴权字段。
- `ArchiveRemoteFailureException`区分Busy/NotReady/Unsupported/Conflict；传输丢失或超时使用`ArchiveTransportUnavailableException.MayHaveExecuted`。调用者沿原ID/hash解析回执或重发，禁止改ID重新规划或故障回Game本地PG。
- 已准入后调用者取消不会删除唯一completion；关联完成严格核对transport与原stable root，缺少或更换identity/hash/operationId/operation不能作为成功。transport重新拨号不等于新Game/新角色owner。旧producer请求带独立recovery caller字段。
- control每5秒查询健康，更新准入ready状态；可观测异常由连接任务吸收并标记断开。正常停服排空失败仍留下原请求解析路径，不用socket失败重做已提交事务。

## 非玩家管理类别

下列Store的同类运行入口统一转到 `target.Archive.Invoke`，本地SQLite夹具/显式PG工具保持原原语；Archive不可用时不走本地PG：

| 类别 | Game入口 | Archive闭集执行 |
| --- | --- | --- |
| 本地账号 | 注册、认证、密码重设 | 原LocalAccountStore，哈希派生和密码检查在完整业务内；不制造新password算法 |
| GM目录 | 账号列表、角色列表、角色详情 | 原GmManagementStore只读视图；详情缺失仍可返回null，不产生角色/库存/钱包 |
| 运行配置 | snapshot、运行配置编辑、强化固定参数编辑 | 原配置资格、revision和审计；Game缓存按完整snapshot刷新 |
| 商城运营 | 配置、目录、产品保存/删除、目录导入、采集包归档、活动导入、归档/历史/限购规则 | 原商城revision、数据校验与事务；不改玩家Mall购买算法 |

统一执行函数为 `ArchiveManagementOperations.TryExecute(operation,target,arguments,account,character,out result)`，显式enum switch与必填typed参数；输入不是任意SQL、方法名、callback或可执行路径。新增`MallArchivedActivitiesImport`和`RuntimeLegacyMallImport`两个闭集操作。旧商城JSON兼容导入仅显式工具可调用，Game启动不自动执行；IPC传已解析的固定policy，Archive不访问Game传来的文件路径。

Archive host把整业务执行放入共同本地root：Store内部事务借用savepoint，内部Commit仅释放savepoint；真实root最后连同durable result/receipt一起提交。配置对象在本地操作后释放，不新增轮询后台任务。Game只刷新缓存并发布实际Committed结果；刷新失败不把已成功运营写入重新执行。

## 待集中测试

1. 双向认证错误密钥、challenge重放、假Archive、同session复用、版本/schema/Catalog/policy不兼容。
2. 半帧、EOF、同transfer异hash/头、乱序、碎片截止、完整32MiB请求、分块Busy后同连接其他角色继续；各阶段实际内存峰值及引用释放。
3. A大批与B小批公平轮转、control解析/续租不受数据满阻塞、慢socket deadline、完成关联满及重复结果。
4. Committed丢包、写出后断链、旧producer恢复、新Archive generation、同ID异hash冲突、确切confirm前缀；无Game PG回退。
5. Game取消/停服、Archive有已断开连接的PG工作、最终输出drain超时；迟到SQL必须按原receipt解析。
6. 账号哈希/认证/重设、GM缺失详情、配置并发revision、商城编辑/限购键/导入资格、管理result与共同root原子提交、管理结果丢失后原ID解析。

本模块未执行测试、网络监听、IDA、DB读写、运行配置改动或部署。轻量源码检查/共同编译结果由总负责人本轮收口记录。

## 部署源码入口

`local_archive.ps1`新增完整构建/快照复制/依赖hash、明确PID与创建时间归属、双端口及真实认证ready确认、只发送共同优雅停服signal。替换/停Archive前要求Game已经完成最终保存；不强制杀死尚在PG执行/排空的Archive，不自动DDL。Archive异常退出后的重新启动允许Game维持degraded并按原根恢复。

`local_server.ps1`共同build准备Game和Archive；Game启动前要求已准备的Archive运行且能力ready，Game优雅退出成功后Archive最后排空。GM启动同样要求Archive。Task登记archive build/start/deploy/stop/status；已准备完整构建可以直接指定复用，部署不重复回归。`ArchiveHealthCommand`只使用既有认证与能力协商，无独立PG探针。

上述脚本仅作源码/语法检查，本轮未执行脚本、修改忽略配置、复制运行产物或启停任何进程。正常停服signal和CLI命令由总负责人在各Program共同注册。
