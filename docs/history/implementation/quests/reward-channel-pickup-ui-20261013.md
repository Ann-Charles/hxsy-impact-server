# 奖励分类频道与物品获得 UI 补接

2026-10-13。用户反馈获得奖励后对应频道和页面取得提示缺失。本轮修复公共物品通知及任务投影交叉问题，保留现有经验/货币出口、内存接纳/后台保存、防重及成长/实时 HP 职责。未部署，客户端画面待更新后确认。

## 已确认的问题与修改

1. `InventoryStatePublisher.Prepare` 原本只发送库存差量和物品分类文字。普通怪物自动入包、任务交付、GM 发物品等公共入口没有物品取得 UI；仅地面拾取、任务死亡专属掉落额外调用 `PublishPickupAsync`。
2. `CurrentLiveQuestSnapshot` 为只读任务展示读取内存资产后，额外执行 `snapshot = currentInventory`。死亡奖励的内存预览接纳后、正式状态发送前，任务 tick 可提前推进此库存基线。奖励发布再比较前后库存时，便可能把尚未发送的物品视为已同步，漏掉槽位与分类文字。源码调用顺序已确认；本轮未做客户端故障实测。
3. 现将 S31688 物品取得 UI 统一接到公共库存差量通知：先发所有库存更新，再按模板发正净获得数量的分类14文字和一个 UI。使用实际增加的背包实例、当前实例/模板品质、真实背包 GroupId/Slot；当前 Zone 接收演员 ID 与角色 ID 一致。物品 ID 为 u32，未截断高 ID。
4. 移除地面拾取和任务专属掉落的额外通知以及旧公共 `PublishPickupAsync`，避免公共出口与专属出口重复。移动、拆堆、穿脱、扣物及相同绝对库存重放不产生正净增量，不补取得 UI。满包落地未入包时不假报获得，实际拾取后再通知。
5. 任务实时目标继续用最新不可变内存库存计算，移除对会话库存基线的赋值；目标展示不能代替库存/取得通知的正式发布。

物品文字的数量为事务/内存接纳前后所有容器的正净增量。同模板跨堆只发一个 UI，定位第一个实际增加的背包槽。S31688 没有已确认的独立获得数量字段，数量继续由分类文字和背包状态表达。没有背包接收槽的正增量保留频道文字，不伪造定位。

经验沿 `PlayerProgressPublisher.PublishRewardAsync` 使用实际入账 `BaseReward - DiscardedExperience`，任务使用 `CreditedExperience`，分类12；普通金钱增量沿 `CurrencyStatePublisher`，分类13。本轮复核这些分类及原生消费链，未另造经验/金币弹窗协议，也未改写客户端聊天过滤设置。窗口必须启用对应的“获得经验／金钱／物品”过滤项才显示文字。

## 当前 Impact 证据

本轮先执行 `uv run --frozen task ida:check`，确认实际端点 `http://127.0.0.1:13336/mcp`，模块 `game.bin`，输入 `F:\AI\hxsy\work\database\gamebin\game.bin`，base `0x140000000`。MCP 返回完整 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，对应 Impact `18.0.1.58`。没有用 V15 作为线格式证据；资源索引沿当前 Catalog 身份 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，没有静态资料字段修改。

- S23855 reader `0x141082720` → handler `0x141168840` → bridge `0x140414A20` → ChannelWnd event1 → dispatcher `0x1405ACDA0` → `0x1405AFBF0`。bridge 将对象+64 分类原值交给 event1；普通分类按窗口 mask 过滤。复用原 literal 布局与12/13/14分类，不改成一般频道或系统频道来绕过用户过滤。
- S31688 reader `0x141136600` 为三 u32、三 u16；bridge `0x140427950` 向 TreasureInfoUI 发 event195。`0x140671620` 查物品定义、按接收演员判断自身/队伍、读取品质和真实背包定位，并将记录交给 `0x140671C70` 渲染。`0x1404B2470` 核实 GroupId/Slot 的实例查找。
- 原始任务、健康信息和有界 MCP 输出：`work/exports/impact58_21b311448cd9/reward-feedback-20261013/`，`health.json`、`channel-entry.json`、`treasure-ui-verified.json`、`channel-filter-verified.json`。`reward-ui-strings.json` 仅为 UI 名称定位，不把字符串命中当作新协议证据。此前[具名通知](../combat/notification-routing-20261011.md)和[地面战利品协议](../../snapshots/20261016/protocols/ground-treasure.18.0.1.58.md)继续有效。

## 范围、检查与待集中测试

生产修改仅五文件：`Protocol/PlayerNotificationPackets.cs`、`Hosting/InventoryStatePublisher.cs`、`Hosting/ZoneSession.DeathRewards.cs`、`Hosting/ZoneSession.MonsterRewards.cs`、`Hosting/ZoneSession.QuestProjection.cs`。没有新增数据库连接、DDL、奖励权威或同步保存；通知只使用已有回执/快照，发送失败不重做奖励。

按开发期约定，仅执行生产增量编译 `dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore`，0警告/0错误；五个修改生产文件的 `server:reuse:check -- --files ...` 通过，限定 `git diff --check` 无空白错误。日志位于 `work/logs/20261013/reward-feedback/`。uv 默认缓存和临时目录权限问题通过本次子进程使用忽略的 `work/cache/uv`、`work/tmp/uv` 解决，`task doctor` 通过；未绕过 MCP 或修改全局环境。

测试项目未编译，未运行回归/联测、压力、数据库验证或重启。已补充待集中测试断言：

- `PlayerNotificationTests`：自动入包状态→分类文字→取得UI；同模板多堆一次；高ID完整；实例品质、非零背包GroupId/Slot；纯移动/拆堆无提示，相同快照无重播。
- `QuestMemoryProjectionTests` / 原任务 TCP 夹具：PG保存阻塞时目标实时更新，但任务只读展示不推进待发布库存基线。夹具 Peer 默认的状态顺序检查跳过取得 UI，通知专项保留 `includeEconomicNotifications=true` 来检查真实消息，未移除正面断言。
- 集中阶段需覆盖普通掉落、任务交付/专属掉落、GM发物品、购买、箱包奖励和商城领取，确认对应频道与 UI 均一次，其他业务ACK的原生展示不造成重复；满包落地、拾取拒绝/成功、提交未知重试、保存完成与重登不重复提示。
- 客户端实机确认分类勾选、物品图标/名称/品质、声音、位置和多物品队列；本轮已确认原生物品取得 UI 通道，未声称新增独立经验/金币浮字 UI 或已验收画面。
