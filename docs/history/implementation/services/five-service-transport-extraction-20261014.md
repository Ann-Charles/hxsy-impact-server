# 五服务S1：纯值契约与共享传输拆分

日期：2026-10-14。按[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)开始S1工程提取。本批把既有Archive传输实现移入 `Impact.Service.Transport`，保留持久纯值、语义hash和有界JSON校验在 `Impact.Persistence.Contracts`；没有复制第二套实现、修改线格式或启用新服务。生产编译由总负责人统一执行，本模块不单独编译；功能与并发待集中测试，未部署或操作数据库。

## 依赖与唯一源码归属

```text
Impact.Service.Transport
    → Impact.Persistence.Contracts
        → Impact.Service.Contracts
```

传输库只依赖纯Contracts和.NET 8 BCL，不引用 `Impact.Server`、兼容业务类库、任何宿主、Npgsql或SQLite。持久Contracts不反向引用Transport。公共服务身份值及Archive值适配由对应S1模块处理，本批不把新身份字段写入旧信封或认证上下文。

| 原路径：src/server/Impact.Persistence.Contracts/ | 新的唯一归属 | 处理依据 |
| --- | --- | --- |
| `ArchiveFrameCodec.cs` | `Impact.Service.Transport/ArchiveFrameCodec.cs` | Stream异步完整帧读写与长度限制属于传输；直接移动，源码字节不变 |
| `ArchiveTransportOutbox.cs` | `Impact.Service.Transport/ArchiveTransportOutbox.cs` | 单writer、owner FIFO、轮转及Drain/Abort属于传输；直接移动，源码字节不变 |
| `ArchiveAuthentication.cs` | `Impact.Service.Transport/ArchiveAuthentication.cs` | 挑战随机数、HMAC和固定时间比较属于传输；原公开nonce常量改为同值纯协议常量别名 |
| `ArchivePayloadTransfer.cs` 内 `ArchiveFrozenMessage`、`ArchivePayloadReassembler` | `Impact.Service.Transport/ArchivePayloadTransfer.cs` | 冻结传输载荷、按帧切块、会话重组及保留预算属于传输；方法实现原文保留 |
| 同文件 `ArchivePayloadChunk` | `Impact.Persistence.Contracts/ArchivePayloadChunk.cs` | 字段、消息kind与长度/hash校验属于纯线值；从混合文件拆留，不改变DTO或校验 |
| `ArchiveProtocol.cs`、`ArchiveBusinessProtocol.cs`、`ArchivePersistenceOperations.cs` | 继续归 `Impact.Persistence.Contracts` | 协议值、业务闭集、owner/epoch/version/receipt属于契约 |
| `FrozenArchiveRequest.cs`、`ArchiveJson.cs`、`ArchiveValidation.cs` | 继续归 `Impact.Persistence.Contracts` | 固定语义hash、规范化及值校验不能依赖传输状态 |

迁移后原四个混合/实现文件路径已移除，各类型只有一处定义；SDK默认Compile只收本工程目录，没有旧路径链接编译或第二份源代码。所有类型继续使用 `Impact.Persistence.Contracts` 命名空间，现有调用代码无需改using。

## 拆分时收口的依赖

`ArchiveValidation.ValidateChallenge`原来引用 `ArchiveAuthentication.NonceBytes`，移动后会造成纯Contracts反向依赖传输。现在 `ArchiveProtocol.AuthenticationNonceBytes`持有原32字节线值，校验直接读取它；Transport保留公开 `ArchiveAuthentication.NonceBytes`并以该常量为别名。序列化对象没有新增字段。

`ArchiveFrameCodec`使用的 `ArchiveJson.Serialize`、`RequireLimits`原为程序集内方法。将这两处纯有界值入口公开供Transport复用，方法实现、JSON选项、字节上限、数字/深度规则及规范化保持原样；没有新增序列化实现或友元反向依赖。Codec仍先校验完整值并在写头前完成有界编码。

消费者为既有 `Impact.Server/Persistence/Archive/ArchiveClient.cs`和 `Impact.PersistenceHost/ArchiveConnection.cs`。S1由总负责人把旧Server业务源码唯一编入 `Impact.Server.Compatibility`；Compatibility和PersistenceHost需直接引用Transport，Contracts仍由公共值库作者接入Service.Contracts。旧Server exe只作为兼容组合宿主，不作为其他宿主的类库依赖。

## 保持的协议与完成边界

- 协议版本、载荷schema与canonicalization版本、消息kind、固定操作ID、producer/owner/epoch、水位与原语义hash未变。
- 4字节大端长度头、JSON字段名、Hello与双向HMAC上下文未变；分块仍使用原transfer ID、原消息kind、完整长度及SHA-256重组验证。
- 原控制/数据分通道、每owner FIFO、分块轮转、条数/字节/owner深度和写期限预算、Drain/Abort继续由同一实现承担。
- 原Received/Queued/Processing不代表持久成功，Committed才确认保存前缀；本批没有改执行器、事务、完成回执或失败恢复入口。
- namespace与线值兼容不等于旧DLL二进制兼容：搬迁类型的程序集归属已变，后续部署必须使用重新编译的消费者和完整依赖，不能拼装旧调用DLL与新Contracts。当前运行副本未改动。

本批只是把现有Archive传输提取为可复用单向依赖；五服务身份/路由协商、跨域共同完成、各独立宿主真实业务、容量与故障验收仍按后续阶段实施，不能由类库存在宣布完成。

## 修改文件检查与待集中测试

源码移动前后检查记录位于 `work/tmp/five-service-transport-extraction-20261014/`：FrameCodec和Outbox原字节hash一致；载荷实现与chunk DTO校验原文保留；旧路径移除、类型唯一、纯Contracts无Transport引用。生产编译结果由总负责人统一记录，本页不提前宣布通过。

8个本批生产C#文件的 `server:reuse:check`静态检查通过，未启用资料库字段检查；项目XML依赖、修改文件空白/冲突标记及唯一类型定义检查通过。认证文件回代原nonce常量后与迁移前字节hash一致，认证方法实现没有其他变化。

待集中验证：

1. 重新编译的真实Game/Archive链路握手、双向HMAC、版本拒绝及原固定请求hash一致。
2. 半头/半包、EOF、取消及重连，不产生第二reader或错误关联；chunk乱序/重复/改hash/超额/到期按原契约拒绝。
3. control/data隔离、同owner FIFO、不同owner公平轮转、32MiB载荷、条数/字节/owner预算与慢socket失败边界。
4. Received与实际写完、Committed与Confirm准确前缀；断链/提交未知/同操作重试不重执业务结果，不回本地PG。
5. Drain与停服时接受前缀、失败唤醒及新DLL依赖完整性；原连接流水和存档消费者既有用例在集中阶段检查。
