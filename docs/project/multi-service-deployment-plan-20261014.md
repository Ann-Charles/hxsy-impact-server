# 五服务架构与部署契约

Gateway、Login、Game、Map、Archive是当前唯一服务划分。五个独立.NET 8宿主复用已有契约、算法和数据接口，不复制旧LocalServer，不采用Orleans/Akka.NET作为实施框架。架构参考为[AzerothCore固定源码研究](../history/research/azerothcore/azerothcore-architecture-study-20261014.md)，只借鉴执行上下文、地图推进、变化发布、公共能力和异步存档；Impact协议、ID、字段及数值仍以当前客户端和规范资料库为准。

本页规定职责和跨服务契约；已完成的源码迁入、集中测试、实际发布和剩余缺口只在[模块状态](status.md)汇总。历史S0—S7记录、旧单进程及Game/Archive方案从[历史目录](../history/README.md)追溯，不再以早期阶段指导当前部署。

## 1. 服务拓扑与唯一权威

```mermaid
flowchart LR
  C[Impact客户端/登录器] --> GW[Gateway]
  GW --> L[Login]
  GW --> G[Game]
  GW --> M[Map]
  G <-->|固定提案/预约/决策/共同完成| M
  L --> A[Archive]
  G --> A
  M -->|必要实例/事件存档| A
  A --> PG[(PostgreSQL开发库)]
```

| 服务 | 唯一权威与执行职责 | 边界 |
| --- | --- | --- |
| Gateway | 外部HTTP/TCP、原生帧/RC4、接收序号、连接与路由代次、限流背压、可靠输出 | 不计算业务资格、不持资产/HP真值、不直连业务PG |
| Login | 账号认证、一次性票据、认证会话及失效、认证频率限制 | 账号持久操作经Archive，不持在线角色资产或Map状态 |
| Game | 角色生命周期/顺序、库存装备、成长任务、习得与永久属性、商城玩家资格、账号资产协调、保存前缀 | 不持玩家socket、不构造或Tick实时场景、不创建业务PG连接池 |
| Map | 地图/实例、actor incarnation、位置、HP、施法/CD、临时Buff/职业资源、AI/仇恨/结算、AOI、地面物和实例阶段 | 不扣第二份背包/钱包/任务，不直接写业务PG，不重复发放Game已接纳奖励 |
| Archive | 全部业务/商城PG读写、唯一受控池、固定批次/严格事务、归属租约、ID段、回执与恢复根、持久配置/实例进度 | 不执行Tick、不重新随机游戏结果、不接受跨进程callback/连接/事务对象 |

Game生成带revision/hash的不可变装备、技能与永久属性视图，Map安装后合并最新HP/Buff/职业资源。保存ACK不能将旧整份Profile覆盖在线状态。Gateway连接代次、Login认证会话、Game owner epoch、Map scene/actor lease彼此独立，PID或地址不充当授权。

一个逻辑服可以同机运行五个进程；初始一个Game，Map按真实地图/实例权威隔离。自动多Game分片/接管、外部MQ及服务网格不在已选择方案内。共享库复用代码，不形成第二业务权威。

## 2. 工程与依赖

实际目录树见[layout](layout.md)。五个薄宿主位于`src/server/Hosts/`；Gateway/Login/Game/Map应用位于`Services/`。`Impact.Game.Runtime`提供角色命令值和公平FIFO；`Impact.World.Operations`提供无I/O共同账本；纯服务契约、传输/Hosting、客户端协议分别位于Shared独立工程。

`Shared/Impact.Gameplay.Core`唯一编译公共算法、Catalog、业务codec和存储适配，仍暂存场景算法及PG兼容原语，不能称作纯值库或PG物理纯化已完成。Archive当前PG执行位于`Hosts/Impact.PersistenceHost`。现代Map不引用Game应用，现代Game不创建场景；SceneCompatibility和Legacy只供旧组合宿主启用。旧Impact.Server.Compatibility与Impact.Game.Compatibility库已移除，`Compatibility/Impact.Server`仅保留薄Program反向复用Game，不与五服务并行取得同一角色/场景权威。

新角色/资产业务进入Game，实时场景进入Map，公共规则进入Core或更窄纯库。缺失typed来源应明确拒绝/诊断，不回旧Zone handler或本地PG。具体源码边界见[服务运行说明](../modules/services.md)。

## 3. 原生接入与内部消息

Gateway统一提供客户端可见6545账号HTTP、6546登录、6547 World和6548 Zone。Login/Game/Map只使用内部授权监听。登录器直接请求已运行账号入口，不负责服务启停。GM调用typed管理/业务入口，不复制玩法或取得任意PG写权。

Gateway是socket、RC4输入泵/输出writer与接收顺序的唯一拥有者。World/Zone通道保持原生身份，不能因wire ID相同跨通道发送。Zone入场先由Game复核准确票据/owner并共同建立Map lease，后续实时输入直达Map；混合资产业务由Map携准确来源转Game公共入口。

内部信封绑定服务类型/实例/传输session、CorrelationId、原CommandId/OperationId、owner epoch、scene epoch/actor incarnation、路由代次、版本/hash和预算期限。每对真实依赖复用有界认证长连接、单reader/writer及公平输出；控制/完成/恢复/撤销保留容量，不在读循环执行SQL或场景计算。

接纳前预约条数、字节、owner深度/年龄及固定结果预算。可靠结果不能丢弃；位置等可合并，施法、创建删除、死亡、奖励保持因果顺序。Queued/出队/实际送完分别计数。ReceiveSequence只防同一接收帧内部重投递，不把两次相同购买或跨重连点击擅自合并为同一意图。

## 4. 普通操作、严格操作与在线HP

| 操作类别 | 接纳与成功点 |
| --- | --- |
| 纯Map：移动、无资产依赖施法、实时HP/Buff/AI | Map短提交后发布，不等待Game/Archive |
| 纯Game：普通长期资产 | 一次完整角色内存接纳后响应，后台保存固定批次 |
| Game+Map：药剂/耗材施法/换装/任务工具/拾取 | 固定提案、真实预约、唯一决策、双方共同完成后发布 |
| 商城/付费/永久权益与跨归属严格操作 | Archive一次PG事务和持久恢复根，确定Committed后安装固定结果 |

普通异步允许崩溃损失近期尚未保存进度，但扣物、所得、资格、任务/限购标记和相关依赖必须整体保存或回退。在线HP只归Map内存，不定时入库，也不在普通资产操作前隐式Flush；正常离线/停服退休准确代次后保存最终HP。详细规则分别见[异步持久化](async-gameplay-persistence-policy-20261013.md)和[高价值契约](high-value-event-persistence-contract.md)，本页不复制各类业务事务规则。

## 5. Game/Map共同完成

普通共同操作是有界易失内存协调，状态为：

```text
Admitted → Preparing → Prepared → CommitDecided → AppliedBoth → Finalized
                        ↘ AbortDecided → Aborted
断链/丢回复 → Resolving（沿原身份查询，不把超时当未执行）
```

1. Game在原角色turn核资产资格和真正参与方，固定实例、随机结果、差量、版本/hash与完成预算。Map核scene/actor/目标/距离等实时条件，预约真实受影响实体，返回准确Prepared结果；不持锁或worker等待IPC。
2. Game复核原准备版本并形成唯一Commit/Abort决策。同ID异hash拒绝；决策固定后不重抽、不换ID重扣。Map及Game分别幂等安装固定变化，记录准确Applied结果。
3. 单侧Applied不可见，不进入保存快照、不成为新业务/奖励依赖。收齐双方结果后形成共同完成证明；Map按原Finalize决策发布，Game确认双方Finalized后推进可保存前缀。
4. 输出携共同因果前缀，Gateway先释放组合结果，再释放依赖它的后续事件。完成确认丢失沿原ID Resolve/Finalize，不撤销已确定结果、不重复发奖。
5. 预约deadline用于准入和触发Resolve，不自动释放可能已Commit的操作。等待只隔离实际冲突角色/实体，不冻结整图、整个角色或共享worker。

这个协议不是持久分布式2PC。严格Archive已Committed的权益不能因Map断链改判Abort/退款；按原持久根在合法场景恢复安装。普通共同操作异常恢复必须执行明确范围退休，不能声称任意双端崩溃零损失。

## 6. 自然来源、基线与存档

入场建立完整Game资产/永久属性基线，日常按变化facet更新Map；资产保存水位和Map投影版本分开。Map自然死亡、奖励、任务/场景事件携原来源ID/hash、准确incarnation与紧凑完成证明交Game；Game一次接纳后返回原根，不能将事件已排队当整图效果完成。

Map先预约来源和退休Completion容量再生产，Game保存只越过共同完成前缀，Archive确定Committed才确认持久前缀。ACK丢失或写入未知先Resolve原结果，不能重新随机或重发资产。保留真实owner、自然来源防重与最终保存回执；不按每项玩法追加Flush白名单、锁或独立退出保存。

所有服务按同一game.bin/packageindex身份读取规范静态SQLite和公共Catalog。业务/商城PG凭据与唯一池只在Archive；工具只经明确管理/迁移入口。当前选中schema均是开发库，不默认创建GUID测试schema、全库复制或每次迁移备份。

## 7. 断链、退休与恢复

Game owner、Map scene/actor与Gateway路由须准确fence旧代次；失去某个对端不能将旧作用域交给新实例继续执行。按准确参与者保留Unknown/Resolve，解析或退休可能已决定操作，再释放相应依赖及归属。Game活/Map丢失、Map活/Game丢失、双端崩溃和严格永久权益分别记录，不能用正常停服测试替代崩溃恢复。

断链不改走旧本地handler/PG；旧连接迟到响应不得发送给同账号的新角色。重连、切图、角色退出复用公共生命周期和最终保存，创建新票据/租约前确认旧角色/场景责任已退休。没有已实现的内存交接能力时明确重入，不复制失效对象假装迁移。

## 8. 开发与验证

普通开发仅必要增量编译和修改文件轻量检查，功能/并发/压力/故障恢复由用户安排集中测试；实际故障只做必要最小复现。编译、源码迁入、进程Ready、协议组与客户端画面分别登记。新部署或提交不自动触发回归，旧有效记录按覆盖范围复用，未运行标待测。执行规则见[交付约定](server-reference-policy.md)。

战斗/移动优先保证及时、准确及无关角色隔离；普通购买允许一定延迟。百人连购是极端饱和场景，购买变快不能代替战斗混合验收。阶段失败、旧构建和原日志保留在对应记录，不回填为后续通过。

## 9. 独立部署、健康与停服

统一使用Taskfile `services:*` 与 `Impact.Service.Manager`。配置在忽略的`work/runtime/services/`；凭据不进入config模板。`services:config:applications`只准备配置/build pin，不构建或启停；刷新pin先停被选服务。已有准确完整构建可复用，普通更新只做一次必要增量构建、停服、复制完整依赖、启动及身份/端口/健康确认。

启动顺序为Archive→Login→Game/Map同组内部监听与依赖确认→Gateway开放入口。区分Alive、Ready、Degraded、Draining、RecoveryRequired；PID存在和端口监听不能证明玩法正确或剩余操作已完成。

显式选择正常排空停服时，先关闭Gateway/Login新准入但保留控制/结果通路；Game/Map共同解析、退休及最终状态捕获，Game经Archive保存并确认/释放，Map排空必要实例/事件，Archive最后停止。超时或Unknown不是SafelyStopped，异常终止只能在明确授权和准确目标核对后执行，原失败/恢复状态不改写成正常停服。

已退出进程的异常登记按选定角色处理：`uv run --frozen task services:recover:crashed -- game`、`-- map`只核各自准确旧实例、PID/启动时间及独占管理/运行租约，保存原状态/hash和crash-retired证据；不要求未选中的Archive先停，它可继续处理持久回执。多角色分别登记，`-- all`仅适用于全部目标均已退出的情况。登记不终止进程、不改SafelyStopped、不删除owner或业务回执；Archive最后正常停服的门仍依据实际已停止或准确crash-retired的参与者，不因这项恢复入口放宽而直接忽略未决业务。入口及检查范围见[实现记录](../history/implementation/tools/scoped-crash-recovery-entry-20261018.md)。

按用户2026-10-18最新授权，开发态重启/部署默认直接停止准确服务进程，允许近期普通内存结果丢失，不要求Drain或Quiesce成功。公共入口先固定选中进程身份并保存直接退出意图/原状态/未决排空证据，顺序结束Gateway/Login、Map/Game、Archive，实际退出并取得运行租约后保存准确crash-retired，复用原构建/pin/启动入口。它不标SafelyStopped、不清owner或持久回执，不以伪造提交解除未知根。默认整组重启，`services:restart:graceful`或`local_services.ps1 -Graceful`选择上段正常排空；`services:stop/down`仍正常停服。新宿主可先启动，但原角色租约可能最长等原60秒窗口，单服务直接重启的对端恢复组合另记待集中测试，不能承诺在线无损或立即重登。见[开发直接重启记录](../history/implementation/tools/development-direct-restart-20261018.md)。

单服务更新只处理它真实拥有的连接、角色、实例或存档请求；破坏契约/schema/Catalog兼容的改动按依赖共同发布。Gateway首阶段不承诺socket热迁移，多Game自动接管和Map活内存无损迁移须另有实现及验收。

当前源码结构、依赖边界和操作入口分别见[目录规划](layout.md)、[服务模块](../modules/services.md)与[模块状态](status.md)。旧阶段清单及已执行部署证据只在历史索引中维护，不再追加到架构正文。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，不继续作为当前执行步骤。
