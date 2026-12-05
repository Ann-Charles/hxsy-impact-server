# 五服务S1：纯客户端协议类库提取

日期：2026-10-14。依据[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)S1的依赖目标与[AzerothCore固定源码研究](../../research/azerothcore/azerothcore-architecture-study-20261014.md)。本模块提取现有实现，不研究新的Impact协议或复制第二套业务算法；五服务宿主、运行切换和容量验收不因此完成。

## 实际依赖与唯一编译归属

新增[Impact.Client.Protocol](../../../../src/server/Shared/Impact.Client.Protocol/Impact.Client.Protocol.csproj)类库（链接随后续Shared目录搬移更新）；继承工作区.NET 8/nullable/implicit usings约定，没有PackageReference、ProjectReference或数据库资源。类型继续使用`Impact.Server.Protocol` namespace，避免迁移改变旧handler、线格式或调用签名。编译后的唯一类型归属是`Impact.Client.Protocol`程序集；原文件实际移出`Impact.Server/Protocol`，不是链接同份源码给多个程序集或复制实现。

- 原生RSA握手、两字节小端长度帧、独立收发RC4就在`GameConnection`，与两个连接队列组成BCL闭集；读取后解密、唯一writer发送/推进RC4、接收序号及输出完成前缀一起移动。
- `PacketReader/PacketWriter`只依赖BCL二进制与UTF-8；字段宽度、尾字节校验、Fork与返回字节保持原实现。
- `RmiCatalog`仅加载版本绑定JSON、验证当前样本与`(channel,wireId,direction)`元数据；不扫描业务程序集，没有`typeof(RmiCatalog).Assembly`或反射发现业务包的前提。
- 只移动已核闭集的独立wire请求/编码器；业务资格、角色资产、场景计划、资料查询和持久化算法留在兼容应用库。本轮没有把整个Protocol目录加入纯库。
- 仓库中没有既有`RawPacket`类型。保留原byte[]/ReadOnlyMemory字节载荷，不为目录拆分另建重复包模型或在纯库增加游戏状态权威。

原Server编译边界、Compatibility、项目引用、solution和工具扫描由本轮统一集成维护。本模块不修改原Server.csproj、Task或scripts。

## 真实移动清单

移动前后每个文件SHA-256完全相同，包含他人在途的有效源码修改。相对原`src/server/Impact.Server/Protocol/`目录，25个文件进入以下唯一位置：

| 新目录 | 文件及职责 |
| --- | --- |
| `Impact.Client.Protocol/Transport/` | `GameConnection.cs`：握手、原生长度帧、RC4收发与连接生命周期 |
| `Transport/` | `Rc4.cs`：原KSA/PRGA实现，不扩大现有样本注释的证据范围 |
| `Transport/` | `ConnectionInputQueue.cs`：唯一接收泵、有界FIFO与交付序号 |
| `Transport/` | `ConnectionOutputQueue.cs`：可靠分组、单writer、接纳/实际完成前缀与有界排空 |
| `Binary/` | `Packet.cs`：PacketReader/PacketWriter |
| `Metadata/` | `RmiCatalog.cs`：当前RMI注解、证据与状态模型 |
| `Codecs/` | `MovementRequests.cs`、`MovementPackets.cs`：原移动正文与位置ACK |
| `Codecs/` | `JumpRequests.cs`、`CombatRequests.cs`、`PlayerActionRequests.cs`：原行动/施法/攻击请求正文 |
| `Codecs/` | `TargetSelectionRequests.cs`、`SummonFormRequests.cs`：选中目标和形态请求正文 |
| `Codecs/` | `SessionExitRequests.cs`、`SessionExitPackets.cs`：退出/切换正文和通知编码 |
| `Codecs/` | `InventoryRequests.cs`、`ItemUseRequests.cs`：库存地址、移动/拆堆/丢弃/整理与使用正文 |
| `Codecs/` | `ItemMallRequests.cs`、`EidolonRequests.cs`、`TreasureIndexRequests.cs`：已存在的请求结构，未赋予新业务含义 |
| `Codecs/` | `BuffPackets.cs`、`ActorStatePackets.cs`：已提交状态的原生Buff/HP/控制/速度编码 |
| `Codecs/` | `CurrencyPackets.cs`、`HotbarPackets.cs`、`PlayerChatPackets.cs`：原币种/快捷栏/纯文本编解码 |

`Codecs`合计19个文件，不是19种功能验收；其中12个独立请求文件、7个原编码器。所有local policy、已知字段和未知原序号保持原样。例如聊天仍拒绝未开放的附件/位置链接，道具batch仍由调用者按当前Catalog资格判断，退出返回值不决定角色生命周期。

新增`Properties/AssemblyInfo.cs`只保留`InternalsVisibleTo("Impact.Server.Tests")`：既有连接流水夹具直接使用internal队列，不能因提取改为public API。源码检索未发现Hosting/Persistence调用这些internal队列；未为旧业务扩大公开面或加入业务依赖。

## 留在兼容应用库的边界

以下仍在原Protocol目录，由迁移期Compatibility唯一编译；它们不能让未来Gateway纯库依赖Domain/Persistence：

| 依赖或保留原因 | 文件范围 |
| --- | --- |
| 角色Profile、角色/会话与存储投影 | `CharacterPackets`、`ZoneCharacterPackets`、`CharacterExperiencePackets`（同时依赖Persistence）；`CharacterAppearancePackets`、`InitialStatsPackets`、`PlayerPanelAttributePackets` |
| 库存/商城资料定义、效果或装备结果 | `InventoryPackets`、`ItemUsePackets`、`ItemMallPackets`、`ItemMallCatalogImport`、`MallActivityImport`、`StrengtheningPackets` |
| 场景点/技能计划/效果实例/伤害模型 | `JumpPackets`、`SkillCastPackets`、`TargetedSkillEventPackets`、`MonsterSkillEventPackets`、`OrdinaryMeleePackets`、`WorldEffectPackets`、`EffectDamagePackets` |
| Buff绑定、地面投影和通知业务 | `CombatEffectBuffNotifications`、`CurrentOrdinaryEffectBuffBindings`、`GroundFieldPackets`、`GroundTreasurePackets`、`PlayerNotificationPackets` |
| 成长/任务/职业的Domain模型 | `FashionAbilityPackets`、`NpcInteractionPackets`、`PlayerSkillRegistrationPackets`、`PlayerStatPointPackets`、`QuestPackets`、`WeaponClassPackets`、`WeaponClassRequests`、`WeaponExpertPackets` |
| 无直接Domain using但有间接依赖 | `TargetedSkillFailurePackets`引用仍依赖Domain的`SkillCastPackets.StartMessage`，本轮整体保留，不复制常量或把场景技能计划带入纯库 |
| 尚未按各业务族拆开，本轮不扩大迁移 | `ActorAttributePackets`、`ActorPresentationPackets`、`AdventureRoadPackets`、`AuxiliaryInventoryPackets`、`BiologyDeathPackets`、`ChannelTextPackets`、`CharacterResourcePackets`、`EudemonStagePackets`、`GlobalPropertyPackets`、`GmChatPackets`、`GmPresentationPackets`、`HealingPackets`、`ItemCastPackets`、`MeleeAttributeResultPackets`、`PlayerDeathPackets`、`PlayerRevivePackets`、`RequestFailurePackets`、`SceneEntityPackets`、`SceneScriptPackets`、`SkillCooldownPackets`、`SkillResultPackets`、`ZoneInitializationPackets`、`ZonePackets` |

最后一行包含可继续抽取的纯编码器，但不等同于本轮已迁入；不会将“没有using Domain”作为完整依赖证明。后续按固定协议值与业务投影分层拆解，保持现有资格与原编码，不把整个handler或可写游戏模型搬进Gateway。

## 元数据与检查工具

[RMI注解JSON](../../../protocols/rmi-semantics.18.0.1.58.json)内54条`evidence.sourceFiles`路径定向改到已移动文件；注册身份、原生地址、字段、算法、实现范围和实机状态没有变化。静态解析核对所有SourceFiles仍存在，残留业务RMI继续由同一JSON覆盖；不是按纯库程序集筛选注册表。

旧检查脚本中已定位`scripts/dev/audit_rmi_migration.py:199`仍从原Protocol单目录扫描；本模块将移动清单交给统一集成适配该扫描，不自行改共享scripts。其它历史源码路径/已归档研究保留其时点；当前源码定位优先本页清单和RMI注解。

唯一移动清单与前后hash记录在忽略产物`work/tmp/five-service-client-protocol-20261014/moved-files.json`。它仅保存路径/hash，不是额外源码实现或全库备份。

## 验证及待集中测试

本模块完成：25文件移动前后SHA-256一致、旧源文件不存在、纯库零包/项目引用与禁用依赖检索、RMI SourceFiles存在性、选定源码/文档轻量检查。生产统一编译由本轮集成执行，结果以集成记录为准。

本模块没有编译测试项目、执行测试、连接PG/SQLite、运行IDA、启停服务或部署；不把文件内容不变当运行或容量验收。未增加协议字段语义或当前客户端证据。

待集中测试：

1. 原RC4/握手/长度帧、PacketReader/Writer及已移动codec夹具；输出字节与拆分前一致，保留当前未知字段与local policy。
2. 原连接流水组：半包取消不得重启解密流、一个reader/writer、可靠分组FIFO、预算溢出只隔离该连接、Flush实际前缀和退出排空。
3. RMI元数据版绑、相同wireId跨channel/direction隔离、完整注解及证据路径；残留业务编码不因程序集变更消失。
4. 统一构建后的Compatibility、Archive及资料工具调用原namespace，纯协议库不能通过项目引用或资源引入PG/SQLite/游戏runtime。
5. 真实Gateway接入与五服务路由代次、连接基线及可靠输出以后按相应实施范围联测；本次没有创建或启动Gateway宿主。
