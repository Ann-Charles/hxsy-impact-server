# 目录页中的阶段说明（2026-10-14整理前）

> 历史片段：保留从目录规则移出的源码/配置迁移及旧验证表述。正文中的“当前”“本轮”和历史schema均限于原时点；现行规则见[目录规划](../snapshots/20261016/project/layout.md)、[文档维护](../snapshots/20261016/project/documentation-maintenance.md)和[五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)。

来源：整理前`docs/project/layout.md`的架构前言、PG/商城配置演进及末尾交付规则；正文仅调整相对链接。

---

2026-10-14最新部署目标见[五服务拆分方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)：Gateway/Login/Game/Map/Archive独立宿主，本轮只定方案，工程与代码迁移另行安排。架构参考为[AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)；此前方案已移入[历史目录](../README.md)，不再作为当前部署目标。[首批源码](../implementation/services/mmo-foundation-first-batch-20261014.md)已创建Runtime、共享Contracts和PersistenceHost，后续[Archive PG执行](../implementation/services/archive-pg-execution-20261014.md)与[IPC接入](../implementation/services/mmo-archive-ipc-client-20261014.md)已有源码；不能以历史“仅握手”当当前代码状态，也不能当实际部署验收。现有角色/场景/连接尚未按五服务迁移，必要旧保护有效。配置/构建/日志/运行副本放work对应子目录；业务PG凭据目标只在Archive。
2026-10-12开发期约定：这就是共用开发库，没有另一个正式环境；实际数据库验证直接使用该选择，不另外创建测试数据库或临时schema。业务/商城schema仅划分业务职责，连接文件即使带`test`字样也不代表环境隔离。
PG迁移/核对/反向导出清单放`work/exports/postgres-migration-20261011/`；规范静态资料库保持原SQLite位置。
旧`impact.db`/`mall.db`及一致备份保留为切换前快照，当前运行写入由PG承载，不能把旧库当作继续更新的业务权威。
本地运营配置如 `item-mall.local.json`、`scene-activities.local.json` 保存明确本地策略，
游戏模板和属性仍来自规范资料库，不成为游戏静态资料的并行来源。

历史业务schema21曾在首次启动按未改动种子条件一次导入商城旧JSON；后续运营策略以业务库为准，新的Archive接入源码不再把Game启动导入当默认流程。配置与结构升级只经明确入口，不因文档整理重复导入。
2026-10-11用户另行指定商城运营目录独立；上架清单、分类与价格及官服目录/活动采集初存`mall.db`，后续已迁入本机选择文件指定的PG商城schema，由GM商城管理维护。旧文件只作切换前快照。资源库保留物品定义，业务库保留钱包与订单及首次赠额；
旧统一单价/新品数不再生成正式目录，见[独立商城管理](../implementation/items/item-mall-management-20261011.md)。
活动排期保留既有JSON入口，见[统一热重载范围](../implementation/tools/server-runtime-configuration-20261011.md)。

接口语义变更和交叉冲突由当前处理者自行解决并记录，保留已有有效改动；业务库迁移及服务重启先核对实际状态，避免并发和重复执行，见[模块分工](../snapshots/20261016/project/module-ownership.md)。
功能交付只检查对应模块及直接受影响链路，全量检查仅在用户明确要求时执行，总负责人同样遵守。
模块文档记录问题、代码范围、解决方案、定向结果、运行更新、交叉依赖与实机缺口，不发送例行交接或登记请求。
提交文件上限为 512 KiB；原始产物与大文件留在 `work/`。文档维护方式见[文档导航](../snapshots/20261016/docs-README.md)。
