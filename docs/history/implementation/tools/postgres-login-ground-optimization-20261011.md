# PG 登录读取、连接准备与地面掉落投影优化

> 后续状态：本批交付时未部署；[2026-10-12运行更新](../combat/combat-equipment-snapshot-20261012.md)明确包含当时工作区的会话初始化/高频写入改动，仅验收对应战斗装备链。完整入城实机收益和多人容量仍待测，原构建清单的Deployed=false保留为当时事实。

用户授权优化[登录/城镇延迟诊断](postgres-login-scene-latency-20261011.md)发现的串行往返及每请求重复掉落查询。当前处理者直接完成公共持久化、会话与奖励链必要修复，未经其他聊天审批。本轮源码与定向验证交付，没有更新运行游戏/GM。

## 实现与公共边界

`BusinessDatabase.Open` 只租用连接，`BusinessConnection` 在首次业务使用或开始事务时一次准备schema、默认只读状态、lock_timeout及必要的事务只读状态。保留驱动池reset、schema验证、预算、RepeatableRead只读快照和所有权锁。事务回滚/未提交Dispose会失效准备标记，下次使用重新设置；防止事务内SET回滚后复用错误schema。每次租约显式准备，其他schema不沿用上一租约设置。

`CharacterSessionInitialization` 合并进度、初始货币、初装与两个附加装备容器。已有且无需修复的角色在一个只读快照返回Profile/Inventory；缺标记、容器或耐久上限需要修复时，经公共 `CommitIfChanged` 结束预览，进入一个角色写事务复核并一次提交。复用 `CharacterProgressStore` 的解析/职业校验、`StrengtheningStore` 初始货币资格/账本及 `InventoryStore` 初装、容器冲突/耐久修复原语。不另开连接、另建数据副本或绕过入包/货币入口。后续容器冲突时Profile、货币、库存和初始化标记整体回滚，并发重入不重复初装/货币。组合Store必须属于同一业务目标。

恢复、Buff、冒险之路、属性点、武器与职业资源继续保持各自协调阶段，基础初始化耗时不等于完整城镇载入时长。

业务目标持有 `GroundTreasureProjection`，按地图/实例隔离。首个会话加载一次存量，后续会话共享；移动、选中和可见性tick按内存位置、到期时间投影，不再处理前后查询 `ReadGround`。最后一个会话释放后回收，重入重新读库；相同schema目标视图共享投影，其他schema隔离。

普通怪物奖励和任务落地奖励均经 `GroundTreasureTransaction.Stage` 登记待提交变化。公共 `BusinessTransaction.Commit` 成功后更新投影，拾取/清理同样登记移除ID；回滚或提交失败不修改显示状态。初次加载、提交发布与回收重入通过按场景排序的短提交门协调，避免发布逆序复活掉落或冷加载漏掉新提交。仅涉及掉落的终态提交使用该门，其他业务提交不经过它，没有静态全局注册表。

拾取仍在数据库事务中核对角色、生命状态、归属、实例、距离、有效期及背包容量；删掉落与公共入包一起提交，内存投影不授予物品。到期显示直接过滤，物理删除保留现有索引、限频与有界批次，移到250ms会话tick的输入门外。默认间隔10秒、每批128；普通请求不维护SQL，首个视图加载后不立即额外扫描。

本投影适用于当前单个游戏进程。外部工具若将来支持修改掉落表，需要共同发布入口或跨进程通知；当前没有新增这样的写入者。全部场景同步I/O的异步解耦和多人容量测试仍为后续项。

## 验证与耗时

新增任务 `uv run --frozen task server:login-ground:check`：9个对应验证组、12个修改生产文件reuse，不运行全量。

- 纯投影：一次共享加载、1000次内存读取、到期隐藏、失败提交保留、共同移除、租约回收及冷加载/提交并发不漏掉落。
- SQLite/PG组合入口各一组：4次并发初始化不重授，容器冲突回滚5类状态；提交前不可见、回滚不可见、两视图同步、实例隔离、满包拾取回滚、两次并发拾取仅一次入包、到期清理、回收重入。
- PG持有角色写锁时，无变化登录读取在3秒预算内完成；回滚后复用连接schema及只读状态正确，共享池隔离其他schema。
- PG加密登录/选人/World-Zone库存/商城/重连，PG技能及保存装备初始化。
- 怪物掉落TCP可见性、满包拒绝、重入及原子领取；任务落地/拾取/交付/续接TCP。
- 原高频持久化SQLite/PG两组，覆盖临时属性、死亡批次、回滚/防重及有界过期维护。

9组通过：`work/logs/20261011/login-ground-module-tests.log`。初始化采样复核 `login-ground-initialization-samples.log`，最终冷加载/同schema视图边界复核 `login-ground-final-boundaries.log`。首次PG夹具直接读取regclass遇到驱动类型不支持，改为显式`::text`后通过；没有修改业务算法迁就夹具。

同一已初始化独立PG夹具，预热后各3次取中位：

| 采样 | 分散Store调用形态 | 合并只读入口 |
| --- | ---: | ---: |
| 首次复核 | 1021.613ms | 247.727ms |
| 最终边界复核 | 925.631ms | 214.582ms |

分散调用也使用已经优化的公共连接准备，因此这里主要展示入口合并收益。范围是已有角色的Profile、初始货币、初装与两容器，不能用约0.21—0.25秒替代完整Zone认证/入城耗时；新角色仍需写初始化。

当前运行库只读位置采样：原中位170.868ms、新109.814ms；SQL RTT中位分别30.175ms和25.762ms，网络不同，不能给出完全受控的加速比例。脱敏原件 `work/exports/pg-login-latency-20261011/probe.json`、`probe-optimized.json`，未改业务行或配置。

服务端/测试编译0警告、0错误（`login-ground-build-final.log`），12生产文件reuse通过（`login-ground-reuse.log`），指定文件diff格式与Task解析通过。没有新增资源字段确认，因此不扩为数据库历史审计。

## 运行状态

当前游戏仍是PG切换时快照PID7272；[上一批高频写入优化](../services/business-high-frequency-write-optimization-20261011.md)与本批均尚未上线。独立构建 `work/build/login-ground-optimization/`；源码/构建摘要 `work/exports/server/login-ground-optimization-20261011/source-manifest.json`。没有迁数据、改变连接配置、停止或切换游戏/GM，完整入城与移动体验待运行更新后实测。
