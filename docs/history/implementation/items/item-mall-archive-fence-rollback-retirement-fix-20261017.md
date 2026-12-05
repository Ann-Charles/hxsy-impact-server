# 商城领取PG授权与拒绝后退场基线修复

日期2026-10-17。原故障与正常排空失败见[现场记录](../../deployments/mall-update-drain-blocked-20261017.md)，
此前仅恢复进程的边界见[异常恢复](../../deployments/mall-abnormal-recovery-20261017.md)。
本批处理数据库写入和后续退场的共同链，没有修改客户端、静态字段或按物品ID添加例外。

## 故障链与修复

1. 运行Game已具备现代C43615入口；原领取确实进入Archive MallClaimPrepared→ClaimCore→InventoryStore.Insert，
   在SQL执行阶段报P0001。ArchiveBusinessExecutor在同一事务锁定角色、核对账号、Game生产实例、owner epoch/token、
   版本/已保存前缀与租期，但此前只检查，没有调用现有Authorize安装impact.asset_owners事务凭据。
   库存触发器因此看不到已验证的owner token。修复在RequireFence成功且reader关闭后调用公共
   PostgresCharacterAssetPersistence.Authorize，沿原物理事务生效。错误owner/版本仍在授权前被拒绝。
2. 已知SQL拒绝此前逃出业务执行器，被外层按未知结果保留。本批只捕获PostgresFailureKind.Rejected，
   在实际Rollback成功后回ArchiveBusinessStatus.Rejected。网络失联、CommitUnknown及回滚失败不进入该分支，
   继续保留原根。没有将未知结果改判成功或安全失败。
3. 原严格操作作用域在任何退出时使e.Loaded=false；PG失败后业务没有进入成功重载，
   后续退场PlanCommonMutation→RequireCommonOwner因未加载而报“owner/epoch/token不匹配”。
   该日志不能单凭错误名解释成数据库版本已经变化。
4. 公共严格预约记录本次全部资产根。Gateway只在核对原OperationId/hash且收到明确Rejected后标记该根已回滚。
   预约结束仅在所有资产根均明确拒绝时保留原先已排空的有效基线；成功提交、未知、没有结果记录，
   或混合根中任意一个未拒绝时仍按原路径使缓存失效。不会把未知结果、真实归属替换或过期租约放行到退场。

作用于整类typed严格资产操作与既有owner预约；没有新增锁、Flush白名单、本地PG故障回退或新事务连接。
没有删除旧加密业务根、历史回执、订单、余额或真实角色背包。没有库表升级。

## 最小故障验证

生产依赖图完整增量构建0警告/0错误；四个修改服务端文件server:reuse:check通过。
只为本次实际故障构建并运行以下两组，没有运行全量回归/压力/故障场景集：

- `Mall claim Archive PG owner capability and rollback reproduction`：使用所选开发PG及规范静态Catalog，
  创建本组账号/角色/订单，实际ArchiveFixedAssetExecutor.Load取得归属，调用实际ArchiveBusinessExecutor。
  错误token与过期资产版本在SQL授权前拒绝；有效归属领取提交，新增数量恰好1；同根重放返回相同规范结果且不重复发货。
  另在本测试进程的handler内、仅本组角色事务中执行一次库存增量后SELECT 1/0，
  证明确认Rejected且库存和资产版本均未留下部分写入。没有给运行服注入故障或修改全局触发器。
  最终实际版本Release成功，本组账号/角色清理完成；最后一轮selected=1/passed=1/failed=0。
- `Strict rejection preserves exact retirement baseline and unknown guards`：实际公共严格预约下的明确拒绝不丢失原owner/加载基线，
  随后实际PlanCommonMutation和Completion容量资格通过，不再触发原退场资格版本冲突。
  committed、unknown、先有未决根后有拒绝的mixed三类仍使旧缓存失效。该组passed=1。

测试夹具首次编译误用了InventoryStore读取API；修正为Get(account,character)。首次PG运行的领取已经提交，
但夹具直接比较jsonb原文而错误拒绝重放结果；改用现有Canonicalize比较后通过。
这些夹具失败没有被记成产品故障或通过，创建的测试账号/角色均按本组范围清理。

验证不覆盖真实客户端的背包显示/连续领取/退出、完整Game/Map退休最终保存、丢ACK及真实Unknown恢复。
单组退场准备通过不等价于全部异常停服组合通过；上述边界留待集中或实机确认。

## 发布

沿用用户最近对商城五服务更新的明确授权，复用完整构建正常停服、刷新pin、复制完整依赖并启动。
本次没有异常终止；10:56:55五服务authenticated/Ready/AdmitsNewWork，未决计数均0。
196个运行文件逐个与构建SHA256相同，Gateway14844拥有6545–6548监听。

| 服务 | PID | 新实例 |
| --- | --- | --- |
| Archive | 33636 | 0c685827-8f85-4a4e-826c-370e16a35c72 |
| Login | 29716 | d259dc79-027b-4ba3-b126-67212a70032b |
| Game | 17556 | 50a0e32b-a8b4-4fdc-8820-9948bd26ddf5 |
| Map | 6456 | 44ca8dee-0817-4429-bdba-35338f18c5a3 |
| Gateway | 14844 | e9426520-a9b7-4545-bdf9-dfad0ee302a6 |

运行Core SHA256 `FE65C664ADE01A959CE1CE842010C219182EFB57C96F10E29851A2578148F5FA`，
ArchiveHost SHA256 `068280758F676A7E6425213126BC46B789C990EEAAEDC7C04B30209FBCA25D55`。
核对证据work/logs/20261017/mall-claim-pg-fix-deployment.json；管理脚本最终退出0/STEP=health。
GM网页服务未重启。正常停服前现场为健康、无本批玩家领取流量，不能将这次排空当作“失败领取后完整停服”实机验收。
