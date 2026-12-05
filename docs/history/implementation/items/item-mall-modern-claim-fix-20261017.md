# 五服务商城领取现代入口与严格库存安装修复

## 故障来源

用户反馈商城暂存领取连续提示 `item mall receive attempt error 99`。
此前[10-16定位](item-mall-claim-modern-entry-gap-20261016.md)只记录了缺口，没有修代码或更新运行服务。
本次直接补实现，未将原定位报告改写为已通过。

旧路径在GameCharacterLifecycle的C43615处理里仅查本地activeZones/ZoneSession。
现代Game不开本地场景，真实actor归独立Map，导致总是提前回S46355/status99。

## 实现范围

- GameApplication在开放Gateway业务前安装现代领取委托；旧薄宿主可继续使用原本地会话分支。
  现代请求进入GameMapBridge，不创建ZoneSession，不回退本地PG。
- 桥接从已成功接纳且尚未退休的Map路由找到同账号、选中角色的准确owner/actor。
  GameCharacterLifecycle重验World对象、连接/选择代次、Zone连接ID/代次及二者原归属；
  仅有相同角色ID不能获得领取权限。
- 从现有GM发物流程提取共同StrictInventory入口，两种严格库存操作共用既有owner顺序与
  CharacterRoleOperation、DurableBeforeSuccess、ExecuteStrictStorageAsync，未新增商城专属锁或Flush白名单。
- 领取调用既有ItemMallStore.Claim→Archive MallClaimPrepared，沿原固定模板/数量/原型、
  账号归属/版本、订单标记与库存同事务及保留根/Unknown解析机制处理。
- Archive确定结果后重新ReadAsync安装Game已提交库存基线并沿公共逻辑确认根；
  然后InventoryStatePublisher生成差量，经MapBusinessPublication发至原Zone，再返回World领取结果。
- 领取失败没有库存快照时不发布库存差量。已提交后原输出队列不可用只记录重同步需求，
  不重做领取、不把已提交订单回退。GM发物原有Replayed与queued/relogin_required结果保持。

未增加数据库结构、迁移、客户端字段、服务RPC类型或按商品ID的例外。
没有直接修改当前玩家的订单、余额、额度或背包。

## 验证与交付边界

已完成：

1. GameHost必要增量编译成功，0警告/0错误。
2. 最小故障复现组 `Modern mall World claim dispatch and exact selection lease reproduction`：
   selected=1/passed=1/failed=0。真实生产HandleAsync在getOnline返回null时进入现代委托，
   原World/Zone准确匹配后回原delivery的S46355成功；错误Zone ID/代次、冒用World对象、
   相同角色但新选择代次被拒绝。该组使用内存协议夹具，不创建独立测试schema或SQLite业务库。
3. 六个服务端修改文件server:reuse:check通过，修改文件diff格式检查通过。
4. Hxsy.ServiceFoundation生产依赖图完整增量构建成功，0警告/0错误；没有借完整构建运行全量测试。

最小复现只覆盖现代入口与准确连接归属，不等价于真实Archive事务/冷基线安装/Map输出的完整跨进程验收。
重复领取、库存满、原型缺口、共享资产并发、退出/切图同时领取、Committed后丢ACK及GM共用入口
保留为集中测试/实机项目；这批未执行模块回归、压力或故障注入。

运行服务尚未更新，沿用此前用户“暂不更新”约束。当前运行服仍会走旧入口；
已准备完整构建，须用户明确允许五服务更新并重启后才能实机确认。

交付前再次核对：五服务均Ready；Game现PID14632，运行Impact.Game.dll
SHA256 `C9FA8E69E2E1A8248DC810F43D22CBF150DA91A3A61880DA7BC78A965AAEE95B`，
不含本次ModernMallClaim/StrictInventoryAsync/OwnsZoneRoute；其23:58:53至23:59:00日志仍回领取99。
准备好的GameHost完整构建内Impact.Game.dll SHA256为
`03EC7C238B3DCA9DF886FD5DCB065FAA6B7DB8970F38E25DCF1728065A94AB96`。
本聊天没有停启或发布五服务；现用进程变化与源码修复交付分别记录，不以其他批次Ready冒充本修复已生效。
