# 五服务原生连续购买集中测试夹具（2026-10-15）

本记录只说明新增夹具的范围与验收条件；未在模块作者会话执行测试、数据库操作、编译、部署或重启，实际执行结果由总负责人集中记录。

后续执行及夹具首次赠金错误的修正见[本轮集中复验](../../validation/five-service-baseline-delta-concentrated-retest-20261015.md)。余额以真实 S57005 初始化为基线，和实际一次性授予回执精确核对；生产及夹具共用原有 `NpcShopPurchasePricing.Quote`。`HXSY_FIVE_SERVICE_LIVE_SHOP_ONLY=1` 复用同一入口只补测连购、A 行锁、跨图和最终退休，不重复原四窗口 / 满源停服；即使 SHUTDOWN=1 也不会在该模式停服。

## 入口与负载口径

- 使用原测试组 `Five-service live PG native full-queue retirement cross-map disconnect and role isolation`，不新增独立账号批次。
- `HXSY_FIVE_SERVICE_LIVE_PLAYERS=100`、`HXSY_FIVE_SERVICE_LIVE_SHUTDOWN=1`，证据目录由 `HXSY_FIVE_SERVICE_LIVE_EVIDENCE_DIRECTORY` 指定；`IMPACT_PERF_DIAGNOSTICS=1` 由宿主与测试进程继承。
- 可设置 `HXSY_FIVE_SERVICE_LIVE_SHOP_ONLY=1` 复验购买范围：同一 Run 只创建本批百人，跳过经验/移动四窗口、12288 待执行来源和五服务停服重启；仍执行真实入场、同批角色退休后商人重入、两轮购买、A 持锁期间所有角色完成、跨图、断线、最终释放及精确 PG 保存检查。即使 SHUTDOWN=1，该模式也不重启服务。已通过的四窗口证据继续使用原批次，不重新测量或混称新模式完成全矩阵。
- 原经验/移动四窗口、A 行锁隔离、满源断线与五服务停服重启保持原负载次序及初始坐标。四窗口之后复用同一百人，正常断线退休并验证真实 owner 已释放，再把开发角色位置设置到当前规范资料中合格商人的实际坐标，重新入场。
- 商人、原生菜单 token、商店、原 native goods index、物品与金币单价均从当前 Catalog 选择，要求实际地图基础出生有效、非任务 NPC、单出生、合格普通可叠加商品，不创建替代 NPC 或成功白名单。真实 AOI 的 S36124 提供当次商人 actor ID。
- 先运行无锁购买窗口，再持有 A 的 `character_asset_state` 行锁运行同样窗口。每人先连续发完四个 C56923 请求，数量为 `1,2,1,3`，然后按真实回包顺序核验；延迟从各自发送开始计时，包含连续购买的队列等待。

## 精确验收

每笔购买必须按 `S17962 物品变化 → S30580 金币余额 → S49136 完成` 返回，恰好一组。每个前缀的叠加数量与金币必须严格对应输入数量，不能只数完成包。两轮结束每人应有 8 个完成、14 件商品、初始金币减去 `14×当前单价`。

A 的第二组购买应在其持锁期间收到全部实际结果，同时数据库中的金币与商品仍保持持锁前值；解除行锁后走正常异步保存。最终在真实角色 owner 释放后读取 PG，核对精确金币、单一正实例 ID、商品数量，并用公共原生编码器将最终物品全字段编码，与最后一次已确认 S17962 字节完全一致。普通商店不存在商城订单表，本夹具的 ordinal 是实际来源/回包序号，不伪称充值订单。

当前 C56923 只有商品 index、number、mode，没有客户端 requestId；两次独立发送相同明文是两次合法购买，须各扣一次。不能把相同明文去重当作成功。相同已接纳来源的防重由公共原根账本测试组验证，不能用重复独立 native 输入冒充来源重放。

## 第二轮故障：夹具未计规范初始化金币

`rg19f88c7929fd` 的四窗口与重入/重启通过，但首次购买窗口的金币期望不匹配。只读 PG 核验显示 26 人余额 `1,009,999,986`、商品 7，74 人余额 `1,009,999,992`、商品 4，owner 全部已释放。扣款均为当前 store1/native0/template10534 的每件 2 金币；夹具只计其设置的十亿，漏掉 `StrengtheningStore.EnsureInitialGold` 的首次入场一次性规范授予，属于夹具基线错误。

修正后读取真实 S57005 初始化 key1 余额，每次重入核对同一已确认余额前缀；商店准备时在实际 owner 释放后读取该角色唯一初始化授予回执，严格核对 `夹具设置额+实际一次性授予额`，不硬编码授予值，也不放松逐笔余额断言。公共 `NpcShopPurchasePricing.Quote` 提取并复用原 Store.Resolve 的纯数量/价格算法，生产分支与夹具使用同一报价。逐笔观察另外保留 actual/expected、stage、数量、报价、角色和原包十六进制；错误不再只有笼统断言。

## 证据

- 原 `live-100-<prefix>-samples.json` 追加 `shop-burst-baseline` 和 `shop-burst-A-save-row-locked`，操作名 `asset-shop-burst`。
- `live-shop-<prefix>-receipts.json` 按角色与 ordinal 保存数量、累计商品数、精确余额、实际槽位、固定物品帧 hash 和发送到完成耗时。
- 失败批次继续保留原账号/角色及真实租约，不清理未知或持有中的 owner。
