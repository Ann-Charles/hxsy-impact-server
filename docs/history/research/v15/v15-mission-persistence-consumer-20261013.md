# V15 Mission持久化消费者：缓存、周期保存、PG连接与故障策略

日期：2026-10-13。用户要求继续读清V15存档后端。本轮闭合普通购买Zone生产者、Mission命令消费、角色缓存/保存事件、PG执行以及主要失败分支。只读MCP研究及文档，无业务代码、配置、数据库、编译、测试或部署改动。

## 结论

1. **V15此样本确实使用PostgreSQL。** Mission角色DBO持有长连接，最终执行使用同步`PQexec`；已读角色存档消费者在Mission事件循环内逐个运行，没有这条链的并行保存工作池。
2. **流畅性的主要参考是职责分离和内存合并。** 普通购买在Zone修改库存/货币、交接命令、发完成通知，不等Mission SQL。Mission持有角色缓存，重复角色命令共用一个待保存事件，期间累积当前脏状态，到期才生成保存SQL。后端慢仍可能拖慢Mission后续事件/查询，但不会自动让每次普通购买等待SQL。
3. **保存按类别处理。** 普通新物品在Mission有即时INSERT分支；角色宽行、耐久/改造等状态可标脏后延后保存。不是所有变化都即时入库，也不是全部留到离线。
4. **V15错误保障不能原样照搬。** 正常就绪后Mission连接断开可直接结束Zone；SQL错误由可配置的Assert策略处理，关闭崩溃时有继续执行并清脏的分支。已读普通购买没有共同的库存/金币提交回执，不把这种策略当我们资产原子性及防重的实现。

本轮也纠正此前进度中“SQL累积缓冲”的归纳：`CExecutionerDBO.SQLCommand`成员和`FlushExecuteCommand`存在，但**角色主路径`ExecutionerDBOCmd → ExecuteCommand`直接执行SQL**。确认的合并发生在角色缓存/脏标记/保存事件层；不能把全局SQL构造用ostringstream或兼容Flush字符串解释成持久化MQ、网络SQL合批或可靠重试队列。

## 样本、端点与原件

| 模块 | MCP | 输入SHA-256 | 基址 |
| --- | --- | --- | --- |
| V15 ZoneServer | 13338 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `0x400000` |
| V15 MissionServer | 13339 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` | `0x400000` |

两端先执行各自`ida:check -- --port`，实际握手及每批模块/完整哈希断言通过。参考包SHA-256为`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。以下地址均为对应模块VA，RVA=VA−base，不作当前Impact地址/字段/ID证据。

原件目录：`work/exports/v15-persistence-consumer-20261013/`，Mission与Zone分别保存在`mission/`、`zone/`。长响应按同MCP端点返回的`/output/<id>.json`取得完整原件，保留初始截断响应、元数据及完整文本；不直接读本地IDA数据库。Mission的关键完整记录为`save-event-complete.txt`、`command-cache-init-complete.txt`、`loop-cache-connections-complete.txt`、`cache-transaction-time-complete.txt`、`transaction-dirty-complete.txt`、`sql-literals-r3-complete.txt`和`failure-final-complete.txt`。

SQL字面量首轮输出遇到控制台GBK编码错误，后续单项JSON形状错误已修正；最终r3用准确零字节终止和ASCII筛选重新取得SQL引用。失败/中间原件保留，不用于最终字面量结论。所有用于结论的工具响应和完整下载结果检查无stderr/工具错误，详情见目录`validation.json`。

## 普通购买：客户端完成与SQL提交分开

Zone侧已完整读清的普通`BuyItems@0x4D7820`：

```text
内存PutIn/合堆等库存变化
  → typed MissionServerPutItemInContainer等存档交接
  → 库存客户端通知
  → GainCoins内存扣款及货币存档交接
  → ClientBuyUp完成通知
```

- `PutIntoContainer@0x4B5320`的普通路径：内存PutIn call`0x4B561E`，`CItemDBO::PutItemInInventory@0x8A2EF0` call`0x4B5670`交接typed存档，库存通知call`0x4B56D0`。
- `BuyItems` call`0x4D83A7`扣货币，最终call`0x4D8484`发送RTTI核对为`CNC_CZ_ClientBuyUp`的命令。已读全函数没有SQL提交等待或FlushAll。
- `GainCoins@0xA000F0`普通金币type1分支走`GainGold`，局部交接`SavePlayerCharacter("gold")`；其他普通币的map分支才经`UpdateCoins@0x88E620`交接文本命令。不能混写成所有购买均发送UpdateCoins。
- Zone `Command`及`Query`均把文本/id交给Mission输出，Query立即返回也不等于查询结果已到。无Mission指针直接返回的局部分支，必须与下述全连接故障策略一起理解。

原件及所有分支边界详见`zone/zone-boundary.md`，当前协议/数据须另按Impact映射。

## Mission：缓存与角色保存事件

| 函数 | VA | 已确认的行为 |
| --- | --- | --- |
| `CNC_DBA_AgentDBACommand::Execute` | `0x5BB320` | 有角色ID时取角色数据、按来源会话登记WorldID；没有该角色保存事件才创建并入时间事件队列，然后执行命令。存在事件时不重复创建，也未见每条命令重置原到期时间。 |
| `GetExecutionerData` | `0x468EA0` | 查`AllExecutionerDatas`；首次缺失或需要补齐加载范围才经DBO加载。完整缓存已就绪的常用分支直接复用对象；额外账号/关联范围缺失仍可能查询，不称全部永不读库。 |
| `TC_UpdatePlayerCharacterData` | `0x6AF0E0` | 子命令表修改角色缓存，随后置角色Dirty；不是每个字段都立刻执行SELECT/UPDATE。 |
| `CEventDBASave`构造 | `0x694C60` | 按角色ID登记`AllEventDBASaves`，ReadyTime秒数加`DBASavePeriod`。 |
| `CEventDBASave::Execute` | `0x694EE0` | 先失效并移除本事件，再按当前Dirty状态生成角色/子项SQL，经过公共DBO入口执行；角色、潜能等门控与部分无Dirty门控子项分开，不能称所有表都是差量保存。 |
| `TC_UpdateItemCurMaxDurability` | `0x6A92F0` | 修改缓存物品当前/最大耐久并标Dirty，保存事件后来消费。 |
| `TC_UpdateItemModified` | `0x6AB090` | 改缓存物品并标Dirty。当前对象累积最终状态，不是每次修改各排一个独立SQL任务。 |

保存事件的具体子项包含库存/装备/仓库容器、效果、任务追踪、快捷栏、工作等。`UpdateItemContainer@0x693B40`检查物品Dirty并生成对应UPDATE；完整消费者仍有任务追踪以及效果清除/逐条重写等无条件开销，不能将V15描述成已经完美优化。

`GetUpdateSQLCmd@0x42A7F0`实际生成`UPDATE player_characters SET ... WHERE id=...`，包含gold、hp、位置、等级及其他基础字段。**Zone字段列表交接与Mission最终SQL范围是不同层次**：局部命令可合并进缓存，随后产生较宽的基础行UPDATE。我们现有typed表/真正差量Patch无需退回宽行方案。

## 周期及Flush含义

- `ParseSetupIni@0x461190`对`DBAgentSavePeriod`执行`ToInt × 60`；保存事件ReadyTime继承当前秒/微秒，再加该秒数，`Dispatch@0x879010`以`tv_sec/tv_usec`判断到期。
- 本二进制的静态`DBASavePeriod@0xF01022`初值为**1500秒，即25分钟**。这是样本默认值；ini可覆盖，没有读取其曾承载百人的实际部署配置，不能说其线上一定25分钟保存。
- `TC_FlushAll@0x6A19A0 → DBAFlush@0x45C270`找到指定角色的待保存事件并立即Execute，再调用相应World的`FlushExecuteCommand`。因此FlushAll可提前消费等待中的角色事件，不只是字面意义“刷磁盘”。
- `DBAFlushAll@0x490690`依次执行所有有效角色事件、再遍历World DBO Flush，属于全体保存入口。
- `FlushExecuteCommand@0x5EE340`仅对非空成员SQLCommand执行PQexec，成功才清空；这个局部行为不证明普通主链自动拼接、可靠批次保留或重试。

与我们的250ms后台保存和2秒未保存准入限制相比，V15提供了明确的长窗口内存合并参考。当前策略仍需按用户接受的近期损失范围、内存预算和实测吞吐决定，**不直接复制25分钟默认值**。

## PG连接和执行线程

- Mission `main@0x402590`实际call`0x40306B → CSJFramework::Run(CTime)@0x8783A0`，后者在同一循环调用`Dispatch@0x879010`与网络EPoll。事件的Execute虚调用在该调用线程内执行。SQL等待会占用这条Mission循环，Zone游戏循环属于另一个进程/连接边界。
- `MissionServerIDReport@0x5CCA80`按WorldID查`ExecutionerDBOs`，首次该World不存在才构造`CExecutionerDBO`并登记。构造`0x5EE1B0 → CreateDBConnection@0x45AA10 → CPGDatabase@0x72A600 → PQconnectdb`，该角色DBO持一个PG连接。
- `GetExecutionerDBO@0x45B660`与`ExecutionerDBOCmd@0x45B730`按角色WorldID选择现有DBO，缺该key时有首项回退；空map分支`0x456C30`是Assert日志，不是备用保存池。
- `ExecuteCommand@0x5EE2E0`、`PrepareSQLCmd@0x5EE280`和`ExecCommandOk@0x72A840`闭合到同步PQexec。这个主路径没有按角色租还连接、前台/后台预算或并行写工作者。
- 其他业务DBO可持自己的连接，工具/合库路径还会创建额外连接。因此不能把“每World角色DBO一个连接”写成整个套件总共一个连接，也不能据静态代码推算历史运行连接数。

这条链说明：有限连接、串行SQL消费者与流畅游戏并不矛盾，条件是在线玩法和持久化交接真正分开、缓存与保存粒度适合负载。它不证明任意硬件/网络下一个连接就能完成我们的吞吐目标。

## 新增物品及事务边界

Mission `CNC_ZMis_MissionServerPutItemInContainer::Execute@0x5D7270`普通库存分支：

```text
读取缓存角色/容器并检查冲突
  → GetItemInsertSQLCmd@0x42DEB0
  → ExecuteCommand call 0x5D778A（库存INSERT）
  → FlushExecuteCommand call 0x5D77AD
  → InsertItem call 0x5D77DA（Mission缓存更新）
```

实际SQL字面量由同MCP指令数据引用核对，普通builder构造`INSERT INTO inventory ... VALUES ...`；不包含金币扣除UPDATE或BEGIN/COMMIT。金币更新走后续独立角色命令/脏保存事件。已读普通购买生产者和这些消费者没有覆盖两者的共同事务或成功回执，不能宣称其购买原子保障与我们的统一资产批次等价。

家族仓库、收藏等其他分支顺序与普通库存不同，不套用上述流程。V15也不是完全不用事务：`RemoveExecutionerData@0x484E00`中精灵转银行的一段明确调用`BEGIN TRANSACTION`（`0x485039`）/`END TRANSACTION`（`0x485077`）。这个事务不能推广成普通购买也同样被包裹。

## SQL和连接失败：能借鉴与不能复制

1. `ExecCommandOk@0x72A840`在PQexec无结果/状态7时保存错误信息并返回false；`ExecuteCommand`返回void，失败调用`SQLAssertLog@0x450FE0`。
2. `SQLAssertLog`、`AssertLog@0x450EE0`由`ServerCrash`控制：开启会走assert终止；关闭只记日志然后返回。后者情况下保存事件仍有清Dirty、普通新物品消费者继续更新缓存的可见分支。没有这条主保存链的冻结job、提交未知回执查询或幂等重试保护，不能称SQL失败只降低保存速度且数据一定保留。
3. `PQreset`/`PQresetStart`引用落在链接libpq的COPY内部；已读角色执行包装和主保存链没有数据库重连/回放调用。这个范围不能推广为所有未遍历业务均无恢复。
4. Zone `CZoneMissionConnection::NetworkError@0x504780`清Mission连接；就绪准入标记`Go=1`时直接`exit(0)`，尚未就绪才排重连。`ReportID@0x86CCF0`初始化资料/节点后call点`0x86CDCD`置Go；`ReceiveTicket@0x77C300`在Go=0拒绝票据，因此该标记已与正常接纳边界闭合。
5. `CEventMissionServerReconnect::Execute@0x64AC40`失败时清指针、当前时间加10秒续排；已读全函数没有角色保存命令重放。这里不是持久化MQ或消费者确认协议。

## 对当前百人单服的具体借鉴

**可直接参考已读流程：**角色数据常驻内存；同角色短序列内操作合并当前状态；普通请求只交接保存、不Flush等待；保存按类别和关键节点触发；数据库IO不回到场景/角色实时执行锁。PG可以继续保留，不需要为模仿V15复制进程套件、单例或字符串SQL。

**当前C#应继续保留：**金币/物品/材料/限购标记在共同原子批次中保存，owner/epoch/version、固定随机结果、原batch回执、未知提交核对、旧回执不能覆盖新内存、按角色公平重试和容量上限。参考V15的正常路径不等于复制其忽略错误/终止进程策略。

与[当前压测](../../validation/concentrated-mmo-regression-20261013.md)对应的改造次序：普通对话/目录/开店等拆`FlushEntry`；其余普通资产入口统一内存提案；拉开并配置合并窗口，按脏状态/字节预算而非未保存2秒限制普通操作；批次消费减少重复查询和逐条网络往返；保存队列等待与DB执行超时分开，再依据分段数据调整并发预算。**不仅增加4个后台名额，也不以延长timeout代替职责解耦。**

当前实现对照及独立证据复核分别为目录`current-server-comparison.md`、`mission-evidence-review.md`。本轮已读主消费链，尚未全遍历商城/交易/邮件等独立路径，也没有V15运行压测或历史配置，因此不宣布完整套件的可靠性、容量和全部事务策略已经还原。
