# 冒险百科：资料来源、空列表筛选与兑换入口

2026-10-12后续：[神域/金色点数消费](adventure-encyclopedia-exchange-20261012.md)已接C33329事务，新增原列18/19语义名，累计19列；待集中测试、未部署。下文原17列与兑换未接说明保留为2026-10-11历史记录。

日期：2026-10-11。范围为用户截图的“冒险百科”，当前 Impact 18.0.1.58。首轮完成研究与字段更新；后续经用户明确授权，11:55完成显示门控修复与运行更新，见文末。兑换交易继续留待后续。

## 样本与方法

- 模块 `game.bin`，基址 `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 先执行 `uv run --frozen task ida:check`，查询仅走 MCP13336，核对实际模块与输入哈希。文中地址均为该样本VA，RVA为VA减基址，不跨版本通用。
- 先查规范SQLite的 `source_tables/source_layouts/field_dictionary/source_payloads`，再核对原生装载、字段解析与UI消费；未重新提取已入库资源。
- [私有MCP导出](../../../../work/exports/18.0.1.58_21b311448cd9/adventure-encyclopedia-20261011)保留原始结果。大型绑定函数使用分段/筛选导出，早期截断输出不作为完整函数证据。

## 已确认：显示内容来自客户端本地资料

截图的分类、关键词、等级、质量、所在位置、寻路、神域点数和五个奖励位置，对应当前 `TreasureIndexWnd`：绑定函数 `0x140960EF0` 的布局路径吻合。当前二进制也含V2窗口，其列表函数 `0x1409725B0` 使用相同资料与能力门控；截图运行哪个变体尚未通过运行时对象核验，不影响共同结论。

| 来源 | 规范SQL表 | 记录 / 列 | SHA-256 |
| --- | --- | --- | --- |
| `C_TreasureIndex.ini`，V.3 | `data_treasure_index` | 6093 / 22 | `3a2688bf6beff52a9e61c9dd1fe805979e28cc920cde8912c9612d78084592b2` |
| `T_TreasureIndex_cn.ini` | `text_treasure_index_cn` | 6859 / 3 | `81529b457aad60244409a602366b268cb6f529f5ba7f5c1ba229501563350212` |

```text
MainGameData装载0x1411D81E0 / 调用点0x1411D89CC
  → 装载器0x141226F60：.\data\db\C_TreasureIndex.ini
  → 通用装载0x141225760 / 行解析0x1412261A0
  → ResourceManager百科定义目录（virtual+280）

窗口打开事件1001，0x140966980
  → 质量选项0x140966510 → 分类树0x14096AB50
  → 当前子分类列表0x140969A50 → 条目说明0x1409679A0
```

打开、分类、搜索和说明链读取本地定义，没有发送获取整张百科目录的请求。物品名称、图标与质量按原始物品模板ID查询物品定义；地点与获取说明从百科定义取，再按原始百科 `client_id` 匹配中文翻译。原生解析器在原文非空时才采用对应翻译，不能因翻译表多出行就生成额外条目。

客户端按其原生资源体系读取INI；服务端使用同版本定义已归档到SQLite的规范资料。两者是同一版本资料的不同读取入口，客户端无需从服务端下载这6093条说明。此界面不是 `C_Collection.ini` 的收集列表，也不能拿商城经营目录代替。

## 已确认：缺少能力key1会清空剑盾列表

列表 `0x140969A50`、全分类搜索 `0x14096A2D0` 和V2列表 `0x1409725B0` 执行：

```text
源列13 → u16 row+104
若 row+104 > GlobalCapabilities.Get(1)，跳过
源列21 → u32 row+112
若 row+112非零 且 GlobalCapabilities.Get(66)<=0，跳过
```

读取链 `0x14034CBB0 → 0x14107A030 → 0x141079DD0` 将不存在的key插入默认值0。
研究时源码 `GlobalPropertyPackets.InitialCapabilities()` 与 `CharacterPackets.Complete()` 仅提供 `2=1、133=1、156=1`，缺少1和66；文末记录后续补齐。

- 6093条中5974条源列13为正，缺少key1时被该条件过滤。
- 剑盾子分类1共74条，阈值全部为正，范围1–135；缺少key1时整个分类为空。
- 百科ID1/物品10158的地点为“副本─白石神殿殿堂”，路线 `4#890#650`，阈值30；`30>0`，因此不会加入列表。
- 995条源列21为正，还受key66约束。该字段是货币18成本，不能直接解释成布尔开关。

这些规则与现有初始化源码可解释截图。尚未读取截图对应进程的实时能力map或已加载服务端DLL，不将源码推导声称为该进程实测。

## 已确认：两份同版本官服都有缺失参数

仅对白名单key `1/2/66/133/156` 解析既有自有会话解密文件；不导出账号、票据或其他载荷。两条S63789均完整读到EOF，mapCount=214：

| 抓包 / World stream | 消息序号 | key1 | key66 | 其余保留键 |
| --- | --- | --- | --- | --- |
| 20261007 `official-initialization-174922-552` / 3 | packet_index24 | `[120]` | `[1]` | 2/133/156均`[1]` |
| 20261007 `official-initialization-222611-609` / 2467 | packet_index24 | `[120]` | `[1]` | 2/133/156均`[1]` |

逐消息文件SHA分别为 `14076a242246ac12b017c7b1acce28da35336d5418c818d68f1e287244094568` 和 `7ac3535f233101349c8b99b7fb65f93775bfa80dab1cdd6fba4164b91a79e471`。
PCAP身份及解密校验见[官服解密记录](../../research/impact/official-capture-decryption-20261007.md)、[商城定向抓包](../items/item-mall-capture-20261011.md)。本轮安全结果在私有 `official-capability-allowlist.json`。

120是这两份当前会话的能力线值，未证明它是所有版本最高人物等级。剑盾74条中72条通过key1=120这项检查，另2条仍因阈值隐藏；还需通过上下文、物品有效性、等级、质量、名称等筛选，不能宣称72条都会显示。

S63789 handler `0x1411A28C0 → 0x14040CDA0` 与S60647 stage2替换同一全局map，是完整替换。后续修复应使早期和晚期初始化共用能力策略，保留2/133/156，不能只补早期包后被晚期包抹掉，也不能启用全部键或发送999解除门控。

## 已确认：寻路与兑换为独立链

寻路 `0x140964AB0` 按百科ID查询定义（virtual+1568），复核key1，解析源列11的 `map#x#y`，查地图后交给 `0x1403C63E0`；坐标来自本地定义。

兑换开窗 `0x1409647C0` 复核key1，根据成本和材料选择 `DKPExchangeWnd.layout` 或 `DKPExchangeNoMatWnd.layout`。输入为百科ID，窗口刷新 `0x140E531C0` 读取实际余额、材料拥有数和目标物品定义。

```text
兑换按钮0x140E52990 → 确认回调0x140E50D20
  → 0x14039FCC0(百科条目ID,兑换次数) → Zone发送0x14107EB40
  → 注册0x14114B8A0 / 写入点0x14114EED0：0x8231 = C33329
  → header0x140393470：u16 message ID
  → payload0x1403851A0：u32百科条目ID + u32兑换次数
```

注册变量 `word_14174C4E0`、工厂 `0x141099890`、发送对象与写入器属于同一链。布局为MCP静态证据，本轮未通过实机兑换抓包确认成功/失败响应及状态更新顺序。

窗口费用优先读取货币18，否则货币11，否则货币102。原生行解析中源列21非零会清除row+108的普通神域点数成本；SQLite仍保留原始两列，后续算法须复现规则，不改原文。
底部五个奖励位置 `0x14096B7A0` 读取玩家点数（玩家数据+96）和五个奖励定义阈值（virtual+704）；完整发奖请求与对应奖励表字段待查。

## 已同步17列语义名

行解析 `0x1412261A0` 与上述消费者共同确认下表；规范库两份来源的17个物理列已原子改名，导入、证据字典和通用Catalog原序号重建同步。

| 来源列 | 原生位置 | 当前SQL列 |
| --- | --- | --- |
| C3 | +6/u16 | `subcategory_id_raw` |
| C4 / C5 | +8/+10/u16 | `search_min_level_raw` / `search_max_level_raw` |
| C6 | +12/u32 | `preview_level_raw` |
| C8 | +20/u32 | `item_template_id_raw` |
| C9 / T2 | +24/string | `location_text_raw` |
| C11 | +60/+64/+68 | `location_map_coordinates_raw` |
| C12 / T3 | +72/string | `acquisition_description_raw` |
| C13 | +104/u16 | `capability_1_threshold_raw`，未猜成人物使用等级 |
| C14 / C21 / C22 | +108/+112/+132/u32 | `currency_11_cost_raw` / `currency_18_cost_raw` / `currency_102_cost_raw` |
| C15 / C17 | +116/u32、+120/u16 | `exchange_material_item_id_raw` / `exchange_material_quantity_raw` |
| C20 | +128/u32 | `availability_context_mask_raw`，完整上下文枚举未确认 |

C2/C7/C10/C16/C18/C19保留匿名序号与unknown。C16原生跳过；C19已见窗口消费，但完整产出数量/模式含义暂不命名。原始TEXT、序号、client_id/client_key、源行和归档BLOB保留。

新增 `ClientTreasureIndexFieldEvidence`；公共 `ClientSemanticFieldNames.RefreshSources` 按指定来源复用身份、归档哈希、事务和DDL约束，避免迁移其他模块。现有Task支持指定来源：

```powershell
uv run --frozen task client:fields:rename -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9 C_TreasureIndex.ini,T_TreasureIndex_cn.ini
```

迁移前核对两表无现有运行时专属业务消费者，库无WAL/SHM/journal；SQLite一致备份后同文件单事务DDL，锁等待1秒，未重启、替换文件或重新导入。备份在 `work/runtime/sqlite/backups/adventure-encyclopedia-20261011-before-fields.db`。
实际迁移17列，重复执行0列；两表按字典原序号重建的行、键及原文字段摘要完全相同，见私有 `semantic-migration-audit.json`。

## 验证与后续边界

- C#编译及两组定向验证通过：百科6093/6859行保持、74条剑盾能力门控、17列改名、幂等与来源拒绝；公共语义迁移原子DDL回滚和资源数组保持。
- 公共语义测试夹具补入本轮百科和已有冒险路线来源，保留在途模块实现。首次编译遇到其partial方法尚未写入，独立研究后再次编译已通过，未增加空实现。
- 修改的3个服务端文件复用检查及数据库已确认匿名列检查通过；所选7个C#文件格式检查通过，diff空白检查通过。定向日志在 `work/tmp/adventure-encyclopedia-20261011/`；未跑全量测试或全量check。
- 成功测试夹具自动清理；本轮2个已修正失败的夹具核对绝对路径及文件后清理，诊断日志与迁移前备份保留。
- 首轮资料研究完成时功能参数与运行服未补1/66；后续显示修复已更新运行，百科实际画面、兑换成功和底部奖励仍分别验收。

后续按公共初始化能力、百科兑换交易、里程碑奖励分块。兑换从规范表按原始百科ID读取同类成本和资格，复用公共扣物、货币、入包事务及提交后状态出口；不得按单件物品设显示白名单或复制示例价格。响应、产出数量和奖励字段不足时返回定位诊断，不发虚假成功或先行扣款。

## 显示修复与运行更新（2026-10-11 11:55）

用户本轮明确要求先修百科显示、统一初始化能力并更新运行服，兑换后续处理。

- `GlobalPropertyPackets` 集中维护当前版本初始化策略：`1=120、2=1、66=1、133=1、156=1`。1/66来自上文两份当前官服抓包，是显式版本兼容策略，未把单个百科/物品ID或价格写入业务条件。
- 公共 `WriteInitialCapabilities` 复用同一map及`u32 count / u16 key / u16 count / u32 values`编码，S60647 stage2和S63789只添加各自消息前缀；移除CharacterPackets内的重复能力列表和硬编码map计数。
- 保留现有商城、Dress和源神助手能力；未启用全部214键或解除资源阈值筛选。定义阈值高于120、上下文与搜索条件仍按客户端原生算法处理。
- 兑换请求/事务及底部奖励未新增。用户需重新登录接收完整初始化后测试显示，自动验证不等于实机画面验收。

仅4组定向验证：公共能力协议独立字节夹具、角色列表设备预览、两阶段选人及重入、真实TCP入场及World晚期能力包；全部通过。首次重入测试遇到既有公共场景在MigrationDone之后发布的S57191自身移速，夹具补充严格角色ID/属性key/字段/EOF校验并接收该包，未修改业务移动或场景行为。能力夹具按5键更新；早期和晚期包独立解码与真实TCP均核对。5个所选C#文件格式、2个修改服务端文件reuse、diff空白检查通过；未执行全量check或全量服务端测试。

运行更新：旧PID37792已停止，当前工作区服务端重新编译为0警告/0错误，按既有`server:start`建立独立运行快照：

- PID **40032**；启动时间约11:55:48。
- DLL `work/runtime/server/7e3ddf082d754cf88de5fd8eacc46e4d/Impact.Server.dll`。
- SHA-256 `7daed617dc23bdf4c20bdeadcdadcf9e7dae5d321c3e19660b4083c9c594e533`。
- 对实际运行DLL调用两份公共编码器并独立解码，确认5键值和EOF，两个map完全一致；文件哈希与保存运行身份一致。
- `6545/health`为ready；6545/6546/6547/6548全部由PID40032监听，stderr为空。实际最新运行身份仍以`work/runtime/local-server.json`为准。
- 本轮未新增数据库迁移；业务库schema19、34表。一致备份 `work/runtime/sqlite/backups/adventure-encyclopedia-display-20261011.impact.db`，quick_check=ok。最初备份命令因PowerShell引号未执行，已改成独立辅助脚本完成SQLite一致备份；实际备份在新进程启动后完成，不能称为启动前恢复点，未替换数据库文件。

定向测试、编译、备份、格式及运行核验在 `work/tmp/adventure-encyclopedia-display-20261011/`；`runtime-verified.json`保存运行身份及能力解码。日志为 `work/logs/20261011/local-server-115548-377.out.log` 与对应err文件。当前验收边界：源码与运行包验证完成，等待用户客户端重新登录后的列表复测。
