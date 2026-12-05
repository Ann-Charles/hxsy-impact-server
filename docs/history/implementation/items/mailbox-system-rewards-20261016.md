# 角色系统邮箱与神域达档邮件奖励

2026-10-16。用户要求开发邮箱，并将神域晶石达档奖励由直接入包改成邮件；随后指定“永久保留，领取后可删除”，LP券自身7天期限仍在成功领取入包时启动。角色独立累计、北京时间每月1日00:00重置继续有效。

## 交付范围

源码接入现代五服务的角色系统收件箱：打开、分页列表、阅读/已读、单封/批量物品附件领取、单封/批量删除、新邮件与数量提示、同角色归属核对和重登持久恢复。每个新达档生成一封永久系统信，附件为当前Catalog规定的固定奖励。没有在运行服实际发信、写开发业务库或重启进程。

账号共享、付费/COD、玩家互寄、金币附件、退信没有已闭合权威/费率，本轮保留明确拒绝。不能把有codec或通用失败算成整类邮件成功。对规范库`source_tables/source_layouts/field_dictionary/source_payloads`结构和mail来源检索未找到当前专用mail表，文案/容量/永久保留是明确本地运营政策，不另造静态定义文件或声称官服参数。

## 当前Impact与V15证据

本轮LAN预检及MCP原件身份：

| 样本 / 端口 | base | SHA256 |
| --- | --- | --- |
| game.bin / 13336 | 0x140000000 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| ZoneServer V15 / 13338 | 0x400000 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |
| MissionServer V15 / 13339 | 0x400000 | b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b |

主机均为`192.168.1.9`，原件在`work/exports/18.0.1.58_21b311448cd9/mail-20261016/`，包含`impact-identity.json`、`v15-zone-identity.json`、`v15-mission-identity.json`的实际模块/base/完整hash。没有访问UI或直接读IDB绕过MCP，没有移动/关闭数据库。

当前Impact调用链证实：

- `1403A4DF0→14035C120→140387700`是C19738分页请求，category/offset/cache ID/cache count；C205打开token由1403A4CB0发送。
- `DeleteMailBtn→140EA2A70→1403A4820`是C18671；`ReturnMailBtn→140EA2E50→1403A5030`是C49476。早期按相邻函数猜操作会把退信误认为删除，最终按实际控件纠正后才接代码。
- 单封物品/金币C56511/C32868来自1403A4A30/1403A4920；批量物品领取C26480来自1403A4B40/140387660；批量删除C38864来自14039D2A0/140386530。account/gold/delete-after-claim为独立字段。
- S808 reader141136370每条读MailInfo和条件DataItem，尾三个u16转bool；S64428 reader141136520读正文与附件；S63471 reader141136320**不读DataItem**，只读MailInfo和刷新byte；S35286的u16错误0才清缓存。
- MailInfo reader141092930含三个前导u32、发送者string、创建/截止、标题/正文、附件模板、u64金额、四bool、三个可选本地化key/vector。`140D0E3B0`用服务端时钟按有符号截止过滤。
- S9248 reader141136570为8×u16；140430AD0把word0交未读提醒，word2/3/4交tab可见，word5/6/7交分类总量，140D119E0除10求页数。word1没有确认业务语义，本地0；MailInfo Field4等同样保留未核状态。

详细对象偏移/线上格式和限制只在[当前邮箱协议](../../../protocols/mailbox.18.0.1.58.md)维护。RMI语义追加16个样本绑定项，其中未开放的寄件/金币/退信明确rejectOnly；工作台补入原来未登记的4个请求身份并更新当前邮件子集，不回填实机状态。

V15只借业务边界：前轮`CCharacter::AccumulateDKP 9DF5E0`角色五档调用`CItemFactory::SendSystemMail`。本轮核ZoneServer `48D820`从模板Clone(0)、写数量，再调用`48D5A0`转换CloneItemDBA并发Mission系统邮件请求；不是先往角色背包强塞奖励。MissionSystemMail执行入口`5DA890`及对应消息链仅作V15定位，未直接移植数据库、编号或Impact布局。V15部分Hex-Rays返回None，保留`v15-send.json`，后用同端点asm `v15-zone-flow.json`/`v15-claim.json`读取，未把None当成功反编译。此前读清的PutIntoContainer单位4..6取得计时逻辑由公共入包入口继续复用。

## 实现与跨模块决策

`CharacterMailbox`是角色资产残余模块，包含角色内单调ID、来源键、收件角色、固定标题/正文、创建/截止、Read与一个固定InventoryItem附件原件。它与`DivinePoints`一样经已有`CharacterInitialProfile`/PG残余JSON进行完整hydrate和定向Patch，**本轮没有新建独立邮件表/账号钱包**。旧Profile缺字段自动为空，空邮箱NextId1。需要跨归属互寄时须扩展严格事务，不能沿本模块无SQL入口取得其他角色资产。

公共FreezeProfile深冻结邮件集合，未变邮箱复用原不可变对象，容量计量纳入邮件条数、文本与附件，避免无界状态藏进Profile。MapAssetProjection清空Mailbox，Map不再持普通背包/邮箱副本。准备与结果固定在原共同操作身份/hash；Archive固定批次携邮件和入包/扣物/币值/积分，接纳、共同Finalized与持久Committed仍是不同阶段。

神域`PlanCurrencyUseCore`仍沿宏2916现有资格、余额PreviewCredit、角色月期累计、PlanItemConsumption和CD，但将每档奖励交`SystemMailDelivery.Add`，不再在使用晶石时做背包容量判定。同次提案捕获一次runtime策略，生成`divine/period/threshold`来源与已奖励档位。跨多档逐封发信；邮箱满拒绝全部新增提案，不接受半扣物/半发信。当前1000封运营默认，配置硬边界4096，不从缺失的Impact参数猜官方容量。

来源去重由真正生产者收据负责：神域已奖励档位随积分/邮件共同保存，原共同根重试返回固定结果；活动邮箱来源键再核原件一致。删除后不无限保留全局邮件来源集合，也不将不同客户端点击擅自合并成同一使用意图。

`CharacterMailboxStore`是纯规划器，不创建业务连接。Read只改自己的Read；Claim核同角色、有效信和完整固定附件，经公共InventoryDeliveryPlanner入包并清附件；任何容量错误丢弃整个提案。已领取重试无新实例；删除只接受无附件，自动删除只在本次完整领取成功后执行。删除已分配的旧空ID可幂等，ID从不复用。固定附件的模板/数量/绑定/品质/词条均由发信生产者生成一次，领取不重抽；未激活LP截止0在领取时Acquire，已有非零期限不重置。

原生请求由MapGameBusinessMessages转现代GameMailboxBusiness，沿原角色turn/共同保存前缀；打开/列表/阅读/删除使用不冻结实时推进的资产观察来源，且不顺带刷新任务目标/场景事件。领取可能新增到期调度提示，沿普通共同路径并复用任务库存目标刷新。纯邮件提案保留准确场景事件生产额度和已有技能投影，不因默认值制造场景变化。

输出复用InventoryStatePublisher，MailStatePublisher只准备邮件增量和数量。首次列表清缓存后每页10封；新增达档邮件推S808增量complete0及数量，不发送打开窗口命令。入场Ready之后发计数，重登打开再完整查询；领取后Header附件0和删除确认收敛缓存。输出失败不重演已接纳发奖。

永久保留是本轮用户政策：服务端Expiry0不自动删除；当前原生截止过滤只能表示到`int.MaxValue`，故线上用2038上界。后续客户端年代/永久标志映射尚未确认，不能声称官服的永久邮件已还原。最终控件链另核category0/1/2分别为普通/付费/账号，未按缓存位置猜账号类别；领取附带bool经`MailDetailDelete`控件确认是领取后删除。原始`category-controls.json`大输出被MCP截断，随后以`category-final.json`有界上下文补足控件证据。当前币种/奖励均从原Catalog与五档定义读取，没有模板ID成功白名单。

## 验证与部署边界

GameHost、MapHost、PersistenceHost必要增量编译0警告0错误；18个选定服务端文件`server:reuse:check`通过，无新确认资料列名，不运行数据库字段审计或全量检查。原日志在`work/logs/20261016/mail-*-build-final.log`、`mail-reuse.log`。生产`RmiCatalog.Load`只读加载成功，16个邮箱身份按原registry核对一致；11份本次文档链接/代码块与21份源码/测试文件冲突标记检查无错误，未运行功能。见`mail-rmi-metadata.log`及原件目录`delivery-light-check.json`。最新编译后源码仍为开发交付，不是实机通过。

已更新DivinePointItemTests，把旧“满包拒绝达档”改为“满包发邮件，领取时保留失败附件”，新增CharacterMailboxTests并登记入口。**本轮未编译/执行测试项目**，待集中执行：

- 正常/满币仍累计、同时跨5档、重复源/同ID异hash、月初重置后旧信仍保留；邮箱容量满全笔拒绝、不发半份。
- 同角色归属、读取已读、单封/批量领取、重复领取、领取后自动删、未领取不可删、删除重复/ID不复用；多附件容量不足全部不接纳。
- 邮箱内等待不消耗LP七天，成功领取后固定期限、重登/移动/合堆不刷新，已有非零截止保存；品质/绑定/属性不重抽。
- Mailbox与库存/币值/积分共批次Archive JSON/PG往返，延迟保存/重试/共同完成丢响应、退出/切图/重登恢复；普通异步崩溃范围依现行契约，不声称零丢失。
- 原生列表10条与预取、未读提示/数量、正文/物品图标、领取按钮/自动删、满包反馈、缓存更新和中文文本；账号/付费/金币/退信/寄件明确拒绝。
- 纯阅读/删除与战斗/施用并行无场景投影变化，领取后Map期限提示/到期清理仍生效；2038显示边界保留待后续客户端表示研究。

没有升级业务PG、复制运行构建或重启服务器。邮箱模块不需新增DDL；前轮LP取得期限的`server:item-lifetimes:upgrade`仍未执行，实际更新时按授权只应用尚未执行的必要结构升级。运行更新需完整Game/Map/Archive依赖，不替换单个旧DLL。

改前正文与RMI JSON完整保留于`docs/history/snapshots/20261016-mail/`；前轮[LP/神域入包方案](item-lp-dkp-20261016.md)保持原结论，由当前邮箱模块说明替代当前发奖方式。
