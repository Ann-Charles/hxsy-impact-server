# 角色资产与Archive持久化


## 真值与接纳

Game唯一拥有角色库存、货币、成长、任务和永久属性。普通变化先完成角色内存提案和防重，冻结共同完成前缀后后台保存。Map唯一拥有在线HP/临时Buff/职业资源及位置，不以PG旧快照刷新在线状态。

Archive统一业务/商城PG连接池、冷加载、归属/ID预留、固定批次及严格事务。Game/Map/GM经typed边界访问；不传SQL、callback或Npgsql连接，不因Archive失联回本地PG。Core暂存兼容Store不代表在线调用可绕过Archive。

## 保存与恢复

固定结果携owner epoch、批次/操作ID、revision/hash及原自然来源。Received/Queued只是接纳，Committed才推进持久前缀；同ID已提交回执先于新版本判断，异hash拒绝。超时先Resolve原根，不能重抽、改ID重扣或把发送失败当回滚。

typed严格资产事务在核对真实owner/基线后复用公共Authorize安装同事务触发器凭据；仅已知SQL拒绝且实际回滚成功才确认Rejected。
Game typed业务的明确拒绝使用公共保存点回滚全部业务修改，保留原操作串行锁并持久化Rejected回执；丢回复后Resolve/Execute仍返回原拒绝。角色初始化前清理准确Rejected根，对无持久结果的旧角色根先在同串行点作废，防止清理后迟到重放；已提交与未知结果保留。该批源码和最小PG组已通过，已随本次商城完整构建发布，角色重入实机待验，见[失败业务根清理](../history/implementation/services/session-failed-business-cleanup-20261017.md)与[本次发布](../history/deployments/mall-direct-inventory-commit-20261017.md)。
Game严格预约记录全部资产根，全部明确拒绝或已真正安装提交结果才保留有效基线；未安装提交/未知根仍要求重载或恢复，
不因后一个拒绝覆盖先前结果。该公共路径避免拒绝后退场把缓存未加载误报为版本冲突，见[商城故障修复](../history/implementation/items/item-mall-archive-fence-rollback-retirement-fix-20261017.md)。
库存型严格操作的新可选回执将原基线、实际新版本/保存前缀和库存前后hash与原结果同事务持久化；
Game校验后直接安装库存和SavedInventory，同步Remote持久化水位，再确认原业务根。普通角色序号不伪增，
后续普通保存从新版本继续，迟到旧保存回调不得回退水位。历史回执保持冷恢复；本批源码与最小PG验证已通过并已发布，
见[直接安装提交结果](../history/implementation/items/item-mall-direct-inventory-commit-20261017.md)。

角色长期字段关系化保存；剩余派生/扩展状态保留准确来源，不将整份历史ProfileJSON当新业务权威。永久属性视图与Map实时状态合并，回执只推进版本/水位。正常退出/切图/停服解析未定共同操作，退休准确incarnation后保存最终HP与相关恢复投影，确认后释放归属。

普通损失可回退未保存近期前缀，但钱物、任务/限购标记及所得必须一起回退；商城/付费/共享资产按严格事务持久根恢复。完整契约见[普通异步](../project/async-gameplay-persistence-policy-20261013.md)、[高价值事件](../project/high-value-event-persistence-contract.md)。

## 数据与验证边界

业务/商城使用选中PG开发schema，静态资料使用只读SQLite；旧impact.db/mall.db仅历史或兼容夹具。开发数据操作已授权，不默认独立测试schema、全库复制或每次备份。结构只升级本次确需且尚未应用部分，不随游戏启动重复迁库。

已有真实断线重入、正常最终保存/停服重启、百人精确资产及行锁隔离的分批证据。跨端崩溃、严格订单丢ACK、池满/慢接收及所有兼容入口纯化仍须按覆盖范围记录，正常停服通过不证明掉电零损失。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [postgres-runtime-cutover-20261011](../history/deployments/postgres-runtime-cutover-20261011.md)
- [archive-pg-execution-20261014](../history/implementation/services/archive-pg-execution-20261014.md)
- [archive-character-storage-boundary-20261014](../history/implementation/services/archive-character-storage-boundary-20261014.md)
- [five-service-baseline-delta-concentrated-retest-20261015](../history/validation/five-service-baseline-delta-concentrated-retest-20261015.md)
- [five-service-pg-open-fairness-20261015](../history/implementation/services/five-service-pg-open-fairness-20261015.md)
