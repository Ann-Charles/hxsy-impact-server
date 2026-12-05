# V15实时玩法与存档交接：百人单服可借鉴边界

后续用户要求继续读清后，已通过独立13339闭合[Mission保存消费者](v15-mission-persistence-consumer-20261013.md)：角色缓存/同角色保存事件合并、样本默认1500秒及配置覆盖、按World持PG长连接、Mission事件循环同步PQexec、新物品即时INSERT与失败分支。Zone普通购买/断线也已展开。下文“尚未确认”表示本篇首批边界，新结论以上述后续报告为准；不能将SQL构造字符串或Flush成员解释成主保存链的可靠SQL批队列。

日期：2026-10-13。用户提供背景：该V15真端曾实际承载约百人，要求研究可借鉴机制。本轮只读研究，没有改业务代码、PG配置、编译、测试或部署。用户提供的运行经历作为参考背景；本轮静态证据不声称测得V15容量、数据库延迟或工作者数量。

## 样本与本轮复核

- 独立MCP：`http://127.0.0.1:13338/mcp`。按约定执行 `uv run --frozen task ida:check -- --port 13338`，握手通过；随后每批查询断言模块与完整输入哈希。
- 实际模块：V15 `ZoneServer`，ELF64 x64，base `0x400000`。
- 输入SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 参考包SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 以下均为此样本VA，RVA=VA−base。当前Impact协议、ID、字段及数据仍按当前资料库和客户端核对，不移植这些旧布局。

原件：`work/exports/v15-persistence-review-20261013/`，包含identity-symbols、save-dispatch、gold-partial、gold-assembly各批job/JSON/调用日志，以及解出的文本。四批成功响应均无工具错误和stderr。部分函数反编译返回NONE，金币与完整保存用同MCP完整汇编核对，不据空反编译宣布无业务。第一次check遇到uv临时目录拒绝访问，改为项目work/tmp后按原命令重试通过，未改端点或绕过MCP。

## 已确认：游戏状态与存档交接分离

| 机制 | 样本证据 | 确认范围 |
| --- | --- | --- |
| 有序事件循环 | `RunRealtime@0xD1E3B0`，call `0xD1E521 → Dispatch@0xD1F760` | 当前入口循环处理时间、即时/到期事件、失效会话及EPoll；Dispatch逐个执行事件。不是整个服务套件只有一个线程的证据。 |
| 存档通过Mission连接交接 | `CDBAgent::Command@0x87EBC0`，尾交接 `0x87ECD3`；`PutOutputPackets@0xD20970` | 检查Mission连接，构造带id和命令文本的command事件，通过ComposeOutput进入连接输出链表。已读Zone入口不等待SQL提交回执。 |
| 退出触发保存 | `SaveDBBeforeEraseCharacter@0x608A60`，尾调 `0x608AB2 → SavePlayerCharacter@0x88DB10` | 更新本地时长、处理效果存档后调用完整保存；完整保存随后仍交给DBAgent。旧字段比较修正语义未读清，不移植。 |
| 普通金币先改内存并通知 | `GainGold@0x9DEFD0` | `0x9DF022..0x9DF045`验证余额边界并写角色内存；`0x9DF08D`发送余额通知，随后分支交接局部保存。正额/负额、上限、消息等分支保留，不扩大为所有资产业务。 |
| 金币按字段保存 | call `0x9DF125`传`gold gold_limit`，call `0x9DF166`传`gold`，到局部保存 `0x88F4C0` | 命令序列仅包含选定字段，末端 `0x88F69A`调用公共DBAgent。不能据此证明Mission真正执行的是一条SQL或具备脏状态合并。 |
| Flush也是交接命令 | `FlushAll@0x88DC10 → CDBAgent::Command("Flush All")` | Zone端这个调用不等待SQL提交。Flush All在Mission的最终语义、缓存/磁盘/事务边界未读清。 |

保存调用链：

```text
游戏事件修改角色内存
  → 按业务发布当前状态
  → SavePlayerCharacter(完整状态或字段列表)
  → CDBAgent::Command(id, text)
  → Mission连接ComposeOutput
  → 输出链表
  → Mission端消费（最终SQL机制待研究）
```

“按业务发布”有金币入口的明确顺序证据；不是所有购买、交易、强化、商城成功回包顺序均已读清。

普通HP在内存扣减/治疗、退出/移除完整保存、复活局部`hp flags`保存，复用既有[HP证据](../../implementation/services/player-health-checkpoint-20261011.md)。更完整的事件循环/输出交接汇编与边界见[前次数据库锁研究](v15-event-loop-database-locking-20261012.md)。两份旧记录中的本项目实现状态是当时状态，当前以[集中测试](../../validation/concentrated-mmo-regression-20261013.md)和[普通玩法异步约定](../../snapshots/20261016/project/async-gameplay-persistence-policy-20261013.md)为准。

## 对当前C#服务端的借鉴（本地推论）

1. **普通请求完成角色内存提案后即可结束，不等待先前保存。** 我们已有角色有序内存入口，但对话/开店等仍经`EnterAssetOperationAsync → FlushEntry`。V15已读交接入口没有等待SQL提交；应把当前普通查询及普通变更与这类屏障脱钩。
2. **保存归保存、实时资格归内存。** 保存完成仅推进持久化水位，不能用旧库存/Profile覆盖后续内存；短时数据库积压不自动暂停普通操作。这个水位/版本方案属于本项目实现约束，不声称V15也用了我们的乐观版本号。
3. **局部职责交接，减少不相关存档和重载。** 可借鉴按字段更新的边界，当前继续用typed表/差量批次；金币扣除与物品入包、消耗与奖励、限购计数与所得仍共同原子保存，不能拆成可能只丢一半的独立任务。
4. **保留已有角色/场景调度，长I/O移出执行入口。** V15串行事件入口成立的条件包括事件自身足够短；我们无需退回一个全服执行锁，也无需照搬单例、原始命令字符串或旧进程部署方式。可用现有进程内保存队列实现相同职责交接。
5. **针对当前压力再决定保存预算。** 四后台连接满载、入队起5秒deadline、2秒未保存拒绝及失败向普通操作传播，是我们的实测问题。队列/SQL分段计时、差量合并、角色公平重试、弹性借用空闲预算是本地改进建议，没有证据证明V15后端恰好如此实现。

商城、充值订单等低频高价值路径继续等待原子事务和可确认回执；普通购买及战斗长期结果按用户接受近期丢失的政策异步，但仍保持组合原子性、归属和防重。V15 `Command`无Mission连接直接返回的分支不能照搬成这些业务的成功结果。

## 尚不能回答的数值和机制

Mission/DBAgent最终SQL消费者、PG连接/线程数量、队列容量、合并策略、缓存周期、提交确认/重试/防重及断线恢复尚未读清。当前13338实际模块是ZoneServer，不能用其发送端函数推测接收端。已有Mission样本研究主要为任务/场景事件，不代表SQL消费链已确认。

因此本轮不能称“V15靠N个连接承载百人”“拥有持久化MQ”“完全无锁”“所有业务先回成功再写库”或“Flush All就是磁盘同步”。可直接借鉴的已读清机制是：有序内存事件、普通金币先发布后交接、局部字段保存及Zone/存档职责边界。
