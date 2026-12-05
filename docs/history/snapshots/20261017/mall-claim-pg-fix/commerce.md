# NPC商店、商城与共享货币


## 两类购买的不同成功点

普通NPC购买属于Game普通资产：核服务器菜单/原生商品索引、目录资格、数量、价格/币种与容量，固定实例和结果后一次内存接纳，后台Archive保存钱物同批前缀。商店显示索引与原始槽不同，不能用静态表数组下标猜客户端过滤后的索引。

商城钱包/限购/付费订单及领取是严格业务。Game固定玩家资格与已支持实例原型，Archive同一PG事务重验余额、额度、订单/claim和库存持久条件；确定Committed再安装/发布，需要Map变化时共同解析。购买与领取分别保留原订单/领取根，不拆扣款与产出，也不在未知结果重扣或重随机。

现代领取源码已从World C43615接入GameMapBridge，按原World对象、选择代次和准确Zone路由
复核Game owner/Map actor，复用GM发物共用的严格库存入口。Archive确定领取结果后重新装载Game库存基线，
经公共库存差量和Map输出发送原Zone，再回World领取结果；不创建本地ZoneSession或回退本地PG。
入口/归属最小复现与生产构建已完成；10-17现场核对运行Game已包含该入口且与最新构建一致。
但实机领取在Archive库存写入出现PG异常并保留未决根，角色退休另有版本冲突；正常排空受阻后，
用户明确授权异常恢复，五服务已更新启动并通过健康/端口/196文件一致性核对，登录准入恢复。
旧根与失败记录保留，PG写入异常尚未修复，不能称领取恢复。见[更新受阻记录](../history/deployments/mall-update-drain-blocked-20261017.md)及[异常恢复发布](../history/deployments/mall-abnormal-recovery-20261017.md)。
实现与待验见[现代领取修复](../history/implementation/items/item-mall-modern-claim-fix-20261017.md)，
旧实机失败保留在[入口故障定位](../history/implementation/items/item-mall-claim-modern-entry-gap-20261016.md)。

## 定义与运营目录

静态物品、装备品质/宏、原始ID来自当前SQLite/Catalog。商城上架目录、分类/价格及运营额度由PG商城schema和GM公共配置入口维护；钱包/订单归业务持久化。两schema是职责边界，不是独立环境，不从旧JSON种子或统一单价重新覆盖已选开发数据。

普通商店按当前类型/品质/flags/额外参数资格创建整类实例，复用库存和装备生成，不保留某商品ID白名单。鱼饵/钓具可买或可穿不代表生活技能完成。未映射币种不能套用商城钱包；其他支付币种、活动/共享额度及复杂创建参数各自诊断。

## 反馈与待验

S33356增量暂存列表按当前缓存head/tail语义，领取后先正确库存出口再World结果，不能只重发全订单掩盖游标错误。目录/额度刷新S362→S19611及按钮/收藏页按当前原生消费者处理。格式见[商城交易](../protocols/item-mall-transactions.md)、[NPC交互](../protocols/npc-interaction.18.0.1.58.md)。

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
