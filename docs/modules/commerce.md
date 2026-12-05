# NPC商店、商城与共享货币


## 两类购买的不同成功点

普通NPC购买属于Game普通资产：核服务器菜单/原生商品索引、目录资格、数量、价格/币种与容量，固定实例和结果后一次内存接纳，后台Archive保存钱物同批前缀。商店显示索引与原始槽不同，不能用静态表数组下标猜客户端过滤后的索引。

商城钱包/限购/付费订单及领取是严格业务。Game固定玩家资格与已支持实例原型，Archive同一PG事务重验余额、额度、订单/claim和库存持久条件；确定Committed再安装/发布，需要Map变化时共同解析。购买与领取分别保留原订单/领取根，不拆扣款与产出，也不在未知结果重扣或重随机。

现代领取源码已从World C43615接入GameMapBridge，按原World对象、选择代次和准确Zone路由
复核Game owner/Map actor，复用GM发物共用的严格库存入口。新的源码由Archive提交结果携带原基线、实际新版本/保存前缀和库存前后hash，
Game在原严格预约内验证并直接安装库存/SavedInventory和持久化水位，然后经公共库存差量和Map输出发送原Zone，再回World结果。
正常新回执不再完整重载角色；旧回执缺少安装证据时保留原恢复路径，不创建本地ZoneSession或回退本地PG。
该直接安装已通过真实PG两笔领取/重放、中间普通修改保存及旧回执拒绝的最小验证；完整构建与8文件复用检查通过，
已按用户授权异常恢复并发布五服务，健康/端口和196文件一致性通过，正常新回执运行路径不再逐笔重载；
端到端新耗时仍待实机确认。见[直接安装提交结果](../history/implementation/items/item-mall-direct-inventory-commit-20261017.md)及[发布核对](../history/deployments/mall-direct-inventory-commit-20261017.md)。
Archive在owner/版本/租期资格通过后，现于同一物理事务安装库存触发器所需的归属凭据。
已知SQL拒绝只有实际回滚成功才返回Rejected；Game严格预约仅在全部资产根明确回滚时保留原有效基线，
避免失败领取后因“未加载”产生退场假版本冲突。新源码中全部根明确拒绝或已实际安装才保留有效缓存，
未安装提交、未知和未解决的混合结果仍使旧缓存失效，真实归属/版本保护不放宽。
真实PG领取、同根防重/错误归属拒绝、部分写入回滚及拒绝后退场准备最小验证通过；本批已正常更新五服务，健康/端口/196文件一致性核对通过。
客户端领取显示、完整退场最终保存与未知结果恢复仍待实机/集中确认。见[PG与退场修复](../history/implementation/items/item-mall-archive-fence-rollback-retirement-fix-20261017.md)。
原失败和恢复记录保留在[更新受阻](../history/deployments/mall-update-drain-blocked-20261017.md)及[此前异常恢复](../history/deployments/mall-abnormal-recovery-20261017.md)。
实现与待验见[现代领取修复](../history/implementation/items/item-mall-modern-claim-fix-20261017.md)，
旧实机失败保留在[入口故障定位](../history/implementation/items/item-mall-claim-modern-entry-gap-20261016.md)。

## 定义与运营目录

静态物品、装备品质、宏和原始 ID 来自当前 Data 目录。物品表的品质列兼容“白色”和数值 0，浏览器保留原文，实例创建使用统一品质码。商城上架目录、分类、价格及运营额度由 PostgreSQL 商城 schema 和 GM 公共配置入口维护，钱包和订单归业务持久化。

普通商店按当前类型/品质/flags/额外参数资格创建整类实例，复用库存和装备生成，不保留某商品ID白名单。鱼饵/钓具可买或可穿不代表生活技能完成。未映射币种不能套用商城钱包；其他支付币种、活动/共享额度及复杂创建参数各自诊断。

## 反馈与待验

S33356增量暂存列表按当前缓存head/tail语义，领取后先正确库存出口再World结果，不能只重发全订单掩盖游标错误。目录/额度刷新S362→S19611及按钮/收藏页按当前原生消费者处理。格式见[商城交易](../protocols/item-mall-transactions.md)、[NPC交互](../protocols/npc-interaction.18.0.1.58.md)。

最新实机四次领取均成功，但每件Game处理2.23–2.57秒，四件串行约9.5秒。
同开发库最小计时：领取事务约0.66秒、领取后完整角色重载约0.79秒，PG最小查询往返27–30毫秒。
每次严格领取后整角色重载及回执往返是已定位的开销；尚未单独量到生产排队/Map发包各段，不能将测试分段视为该实机请求的精确拆分。
见[优化前延迟定位](../history/validation/item-mall-claim-latency-20261017.md)。减少逐笔完整重载的优化已发布，优化后的端到端耗时待实机核对。

旧659/17、1870/50、2018/70等统计只属于原批次，当前支持由Catalog及最新记录核对，不把全部商品模板数当可买率。普通购买允许一定延迟；百人连购是极端隔离证据，不能替代战斗流畅或最新严格商城/丢ACK/周期额度的跨进程验收。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [character-assets-memory-shop-20261012](../history/implementation/services/character-assets-memory-shop-20261012.md)
- [npc-shop-priorities-p0-20261009](../history/implementation/items/npc-shop-priorities-p0-20261009.md)
- [npc-shop-p1-fishing-purchase-20261009](../history/implementation/items/npc-shop-p1-fishing-purchase-20261009.md)
- [item-mall-management-20261011](../history/implementation/items/item-mall-management-20261011.md)
- [item-mall-quota-refresh-20261013](../history/implementation/items/item-mall-quota-refresh-20261013.md)
- [archive-pg-execution-20261014](../history/implementation/services/archive-pg-execution-20261014.md)
- [five-service-native-shop-burst-matrix-20261015](../history/implementation/services/five-service-native-shop-burst-matrix-20261015.md)
