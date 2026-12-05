# 文档整理与数据库问题记录（2026-10-12）

> 历史整理记录：本文保留10月12日的盘点、修改范围与当时判断，不能作为现行执行规则或当前统计。后续整理见[三层清理记录](../../implementation/tools/documentation-three-layer-cleanup-20261014.md)，现行维护方式见[文档规则](../../snapshots/20261016/project/documentation-maintenance.md)，当前架构以[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准。

用户授权记录高价值事件、梳理旧日期文档、清理过期内容并记录数据库操作问题。整理期间用户补充“掉落事务占用技能释放”；已核对阻塞调用链并列为首要调度问题。此次交付是文档维护及有界源码只读核对，没有实施全内存架构、修改业务数据或重启服务。

## 清理范围及保留原则

首次目录盘点包含413篇Markdown，其中279篇文件名带日期；另有5个非Markdown文件。扫描全部文档路径、标题、日期、完全重复内容及本地文件链接；正文重点复核数据库、运行身份、当前执行约束和相关历史报告，修改21份既有入口/模块文档，新增本记录及两份规则/问题文档。同期任务模块新交付另计；这些数量是盘点时快照，不是持续更新的全项目验收统计。

没有发现完全相同的重复Markdown。初次简易链接扫描的唯一疑似断链是代码中的`model.vtable[+24](model, formattedPath)`，核对后为函数调用，不是Markdown链接。历史日期本身不构成删除理由：样本哈希、函数地址、字段证据、算法伪代码、失败日志、当批PID/schema和验证结果均保留。清理的是过期的当前状态、错误的运行数据库指引、旧自动全量/协调前置及重复的待办表述；本轮没有删除独立历史证据文件。

以下每组均对照当前入口及对应后续交付记录。未逐篇重新验证全部协议/逆向结论，目录检查通过不等于算法证据重新验收；不重复执行IDA、官服采样或全量代码历史审计。

## 既有文档处置

| 文档 | 本轮处置 |
| --- | --- |
| [根README](../../snapshots/20261016/workspace-README.md)、[文档导航](../../snapshots/20261016/docs-README.md)、[完整目录](../../snapshots/20261016/catalog.md)、[状态页](../../snapshots/20261016/project/status.md) | 增加高价值与数据库问题入口；去掉PG优化仍未上线的当前断言，区分原批次未部署与00:28后续运行更新；日期条目明确为历史快照。同期任务通知交付保留，不覆盖其有效新增入口。 |
| [目录规划](../../snapshots/20261016/project/layout.md) | 业务/商城指向统一PG选择及独立schema；旧impact.db/mall.db明确为切换前快照，SQLite目录主要承载静态资料及兼容夹具。 |
| [公共复用契约](../../snapshots/20261016/project/server-reuse-contract.md) | 链接高价值原子提交/恢复规则；修正独立mall.db现行指引及首批15列被误当当前字段总数的表述，保留原编号/证据约束。 |
| [静态资料库](../../snapshots/20261016/project/client-reference-database.md)、[账号](../../snapshots/20261016/project/local-accounts.md)、[登录器](../../snapshots/20261016/project/local-launcher.md) | 区分静态SQLite与已迁PG的可变账号/角色；schema6及早期SQLite保存只作为历史证据。 |
| [GM](../../snapshots/20261016/project/gm-console.md) | 历史PID、SQLite配置、部署记录增加时点说明；账号查询使用当前公共业务目标，清理schema16仍是当前版本的描述。 |
| [强化](../../snapshots/20261016/project/equipment-strengthening.md) | 当前原子事务/配置读取指向公共PG目标；直接SQL示例使用PG事务并要求选对schema；旧属性缺口明确为10月9日快照；删除负责人自动全量和联测协调前置。强化分阶段派生重算与无跨重连令牌的真实缺口保留。 |
| [源神](../../snapshots/20261016/project/eidolon-module.md) | 业务持久化改为公共目标，区分首版SQLite与后续PG；删除联测审批及自动全量指引，成功客户端链未完成的边界保留。 |
| [任务引擎](../../snapshots/20261016/project/quest-engine.md) | 旧SQLite事务限于原批次；链接当前PG原子边界和通知调度交付，未部署与剩余重复读取单列。 |
| [共享场景首阶段](shared-scene-combat-foundation.md) | 增加历史阶段提示，早期未接AI/奖励及SQLite描述不冒充当前范围；场景持久化长锁指向新问题记录。 |
| [10月9日逐篇校正](documentation-review-20261009.md) | 保留原241/243篇数量及逐篇处置，指向本次复核，避免旧计数作为当前总数。 |
| [SQLite高频访问审计](../../validation/sqlite-high-frequency-write-audit-20261011.md) | PG首轮复核表改为历史状态；Fury、死亡批次和位置等旧缺口由后续报告接续，不删除原触发链及20:59证据。 |
| [高频写入续批](../../implementation/services/business-high-frequency-write-optimization-20261011.md)、[PG延迟诊断](../../implementation/tools/postgres-login-scene-latency-20261011.md)、[登录/掉落优化](../../implementation/tools/postgres-login-ground-optimization-20261011.md) | 增加后续部署/替代提示，保留原构建Deployed=false及优化前计时；区分Fury只读Project阶段与后续内存快照阶段。 |
| [战斗装备快照](../../implementation/combat/combat-equipment-snapshot-20261012.md) | 修正“地面可见性扫描仍有I/O”的泛化：日常可见扫描已在内存，首租约加载、真实生成/拾取和维护仍访问数据库。部署与8组验证范围保持。 |
| [任务PG审计](../../validation/quest-postgres-access-audit-20261012.md) | PID7272限定为审计时点；前三项P0引用同期通知调度交付，源码/所选验证与未部署分开，原静态清单失败及其余热点保留。 |

## 新增记录与数据库证据

- [高价值事件持久化约束](../../snapshots/20261016/project/high-value-event-persistence-contract.md)：消费、入库、每次强化尝试、任务/商城领取、永久成长、库存变更及初始化；同事务、提交确认、未知结果恢复、稳定操作身份、随机结果恢复和内存生命周期边界。
- [数据库操作问题](../../implementation/tools/database-operation-issues-20261012.md)：已处理热点、必须保留的资产写入及剩余问题；特别记录请求前置死亡结算、会话门/场景长锁与技能阻塞的准确链路。

只读核对本机运行指针、进程30368及部署DLL SHA-256，与10月12日战斗装备快照报告一致。没有读取或输出连接密码，没有修改迁移快照的Deployed字段；后续运行收益不从源码定向测试推断。

## 验证及产物

目录清单、逐文件处置前副本、改动文件列表、当前源码哈希、运行身份及最终链接/diff结果保存在忽略目录`work/exports/documentation-review-20261012/`。文件链接检查排除代码块/行内代码和外部URL，仅核对本地文件存在；不作为段落锚点、外站可访问性或内容正确性的证明。限定本批24个文档执行`git diff --check`，未改生产源码，不运行生产复用检查、业务测试或全量检查。

最终目录快照为417篇Markdown（包含同期任务模块交付），文档与根README共3065个本地文件链接无断链，未发现完全重复内容；本批24个文档无尾随空白，限定diff检查通过。运行DLL哈希与指针/部署记录匹配。上述计数不包括代码块中的函数调用，也不将其他模块的历史未验项改为通过。
