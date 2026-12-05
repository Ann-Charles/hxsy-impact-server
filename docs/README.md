# 文档导航

当前实施架构为Gateway、Login、Game、Map、Archive五个独立服务。阅读顺序是现行规则、模块正文、具体协议；最新源码/验证/部署/实机边界统一查[模块状态](project/status.md)。过期方案与原始失败不参与当前操作指引，完整保留在[历史目录](history/README.md)。

研发依据与[V15停用规则](project/server-reference-policy.md#v15参考停用-2026-10-17)统一在服务端约定维护；V15原文和既有来源只作历史追溯，AzerothCore继续只参考架构边界。

```text
docs/
├── README.md                    本导航
├── catalog.md                   全目录与按类检索
├── project/                     现行规则与模块状态
├── modules/                     在用业务正文，每业务一份
├── protocols/                   当前Impact协议与RMI台账
├── history/                     原证据、失败、阶段/部署与旧正文
│   ├── architecture/            已废止架构方案
│   ├── research/                Impact / V15 / AzerothCore分开
│   ├── implementation/          按服务及业务分组的交付原文
│   ├── validation/              原验证与失败
│   ├── deployments/             已执行运行更新
│   ├── records/                 项目流水与整理清单
│   └── snapshots/20261016/      本次正文改写前完整版本
└── findings/                    新报告落稿入口，定稿后归档
```

## 现行规则

| 内容 | 入口 |
| --- | --- |
| 从 Git 独立编译、重建资料和首次启动 | [源码交接与首次启动](project/source-handoff.md) |
| 五服务权威、通信、共同完成、恢复和停服 | [架构与部署契约](project/multi-service-deployment-plan-20261014.md) |
| 实际源码与文件归位 | [目录规划](project/layout.md) |
| 70 GB容量预算、旧构建与快照清理 | [容量约定](project/workspace-storage-policy.md) |
| 开发、集中测试、发布和证据政策 | [服务端工作约定](project/server-reference-policy.md) |
| 公共能力、整类数据与事务复用 | [统一复用契约](project/server-reuse-contract.md) |
| 普通进度与严格资产 | [异步持久化](project/async-gameplay-persistence-policy-20261013.md) · [高价值契约](project/high-value-event-persistence-contract.md) |
| 静态资料、语义列和未知字段 | [规范库](project/client-reference-database.md) · [查询结构](project/client-data-query-schema.md) |
| IDA端点及等待诊断 | [端点](project/ida-mcp-endpoints.md) · [分层超时](project/ida-mcp-timeouts.md) |
| 业务职责与文档维护 | [模块分工](project/module-ownership.md) · [维护规则](project/documentation-maintenance.md) |

## 模块与协议

[模块总览](modules/README.md)提供服务运行、存档、账号、登录器、场景、战斗、装备、强化、库存、成长、任务、商业、聊天、[邮箱](modules/mailbox.md)、GM、源神和未闭合玩法的单一正文。协议按线格式独立维护；完整逐篇入口见[目录](catalog.md#当前协议)。

[RMI说明](protocols/rmi-catalog.md)与JSON台账分开记录身份、codec、注解和玩法状态，不以映射覆盖率宣称可玩率。[状态页](project/status.md)列各模块最近有效记录，不在导航重复阶段统计、PID或部署日志。

## 原件与追溯

按[历史分类](history/README.md)检索样本、算法、失败、测试和部署原文；[本次逐篇处置清单](history/records/documentation-restructure-20261016.md)给出原路径、归档/合并位置及改写范围。原始二进制、IDA数据库、导出、抓包与日志仍留忽略目录work原位。

- [武器宝玉协议](protocols/weapon-gems.18.0.1.58.md)：原生装卸、独立向量状态与任务解锁边界。

- [豪礼大放送](modules/newbie-benefits.md)：入口、活动进度、领奖事务和当前协议证据。

- [新手源神/坐骑奖励及入口公共接线](history/implementation/quests/quest-preface-capabilities-20261018.md)；[发布与任务回退](history/deployments/quest-preface-capabilities-20261018.md)。
