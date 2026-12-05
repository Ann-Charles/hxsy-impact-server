# NPC 药水与时装购买修复 B29

日期：2026-10-09。状态：已接入，隔离加密 TCP 购买、满包回滚及重登入包检查通过；真实客户端复测待验。

## 已确认的故障与资料

实机日志 `work/logs/20261009/local-server-183527-727.out.log` 第2695–2717行记录 NPC10209/store1 的 C56923 请求，索引0、1、6、7均以 `UnsupportedGoods` 拒绝，未扣款。用户确认失败入口为 NPC 商店。

当前规范资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 中，store1 原生索引0..7依次为10534、10535、55036、55038、55130、55133、55142、55145。原槽、原始 client_id 和客户端过滤保持。

| 商品族 | 当前模板字段（原列，1起算） | 创建适配 |
| --- | --- | --- |
| 两种 HP 药水 | type57，flags1，stack999，价格类型1；单价2/5；效果35001/35002；原56=1 | NUMBER为数量，普通无绑定实例，Field58=1；效果保留在模板，不在购买时执行 |
| 六件身体时装 | type34/part4，flags512，品质2，stack0，耐久30，价格类型1，单价41；原62=2 | 单件实例，品质2，当前/最大耐久30/30，无随机武器品质或组合词条 |

现有规则只接纳无效果的type57/58材料、配方，以及品质4普通武器，故药水和时装都缺少对应创建分支。新规则按模板字段判定，不按商品ID或store1写特例；具有相同资格的其他商店复用同一流程。时装体型、等级和职业要求仍由穿戴流程校验，不提前限制购买。

## 样本与 MCP 证据

开始研究前分别执行 `uv run --frozen task ida:check` 和 `uv run --frozen task ida:check -- --port 13338`，握手通过，并通过实际端点查询模块、base及输入SHA-256。

| 来源 | 模块 / base / SHA-256 |
| --- | --- |
| 当前 Impact 18.0.1.58，端口13336 | game.bin / 0x140000000 / `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| V15业务参考，端口13338 | ZoneServer / 0x400000 / `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |

当前C_Store来源111/V.3/123列，SHA `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38`；C_Item来源71/V.10/69列，SHA `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`。store1 source_row0；两药水source_row533/534；六时装source_row9945/9947/10039/10042/10051/10054。先查字段字典、来源和入库记录，没有重提取或改动规范库。

当前 `C_Item parser@0x1411E6360` 再读确认品质、stack、期限输入及耐久等原列映射；`0x1404B5330/0x1404B9170` 的普通品质消费范围为type1..27等独立家族，不包含当前type34。当前 DataItem 的品质、六项比例和四词条布局复用[库存协议](../../snapshots/20261016/protocols/inventory.md)，耐久最大值复用[B27修正](../../research/impact/client-entry-durability-crash-b27-20261009.md)。

V15调用链：`BuyItems@0x4D7820 → SAddItemExtend默认构造 → SetItemPlusParam@0x48CF40 → RandPlusParameter@0x485AA0 → PutIntoContainer@0x4AF6D0`。本轮完整BuyItems在0x4D8826起的非堆叠分支保留模板品质；仅实际combo标志进入GetItemQualityCombo。0x485AA0反编译失败，同一MCP完整汇编确认普通家族以外返回0。默认扩展无额外绑定；堆叠路径不需要先执行模板效果。普通NUMBER数量、单件售价和事务政策沿用[B23购买链](npc-shop-purchase-adaptation-b23-20261009.md)。

上述为V15业务参考和当前字段映射后的候选创建逻辑；V15类型数字不充当Impact类型证据。时装实例采用显式品质2、六项零比例和四项空词条，真实客户端显示、穿戴效果仍待复测。原56/62保持模板来源字段，不给它们猜测期限或绑定名称。限时、其他品质、额外参数、其他币种或未映射条件仍独立暂缓。

本轮所有原始MCP结果、查询job及只读查询辅助产物位于 `work/exports/18.0.1.58_21b311448cd9/npc-consumable-costume-b29-20261009/`，identity-impact.json/identity-v15.json分别记录实际端点身份。V15结果明确使用v15前缀，不作为当前协议证据。

## 实现和验证

`ClientNpcShopCatalog`补堆叠药水和固定品质身体时装资格，`NpcShopGoodsDefinition.CostumeQualityCode`携带独立创建政策。`NpcShopPurchaseStore`在既有SQLite事务内创建实例、扣金币，提交后仍发S17962格位、S30580金币、S49136完成刷新。库存和金币始终共同提交或回滚。

`NpcEquipmentShopSessionTests`复用真实NPC10209对话和店窗，在隔离业务库验证八项商品：两种药水NUMBER9分别入9件；六时装NUMBER9各入1件；药水再次购买合并为12件；每次权威格位/金币/完成按序发布；时装品质2和耐久30/30持久保存；重登入场S4480包含完全相同实例；满包药水和时装均不扣金币、不改背包、不发成功。原武器购买检查和规范库哈希不变检查继续保留。

首轮格式检查失败已修正。统一检查第二轮发现既有强化迁移测试把schema降到7时未移除schema11快捷栏表，造成重复CREATE；共享工作区已修正该隔离测试旧库构造，生产迁移未改动。第二轮日志为 `work/logs/20261009/npc-consumable-costume-b29-check-r2.log`。

当前任务管理的本地服务为PID36276，运行副本 `work/runtime/server/9048a619a8ee46e2ad16032328d26cad/Impact.Server.dll`，SHA-256 `53e6c766e4c0f2aba295c4ef1601e7bc2955adddfbd2fa24e5ad39238601847d`。通过独立反射检查器显式加载该运行DLL，再调用相同加密TCP购买测试（仅隔离库），八项商品、原装备商店、满包和重登全部通过；日志 `work/logs/20261009/npc-consumable-costume-b29-running-check-r2.log`。因此已核对实际运行副本包含购买修复，没有追加服务重启或修改运行账号。

第三轮统一检查与另一个检查进程同时构建共用测试DLL，发生输出文件锁，未进入测试；进程结束后启动第四轮，日志 `work/logs/20261009/npc-consumable-costume-b29-check-r4.log`。独立运行DLL检查首次因临时检查器缺native SQLite加载路径失败；补检查器解析后退出0，生产代码无额外变更。

最终 `uv run --frozen task check` 第五轮退出0，服务端全部注册检查、构建/格式、Python检查与客户端转储自检通过，日志 `work/logs/20261009/npc-consumable-costume-b29-check-r5.log`。第四轮格式hook运行期间文档被编辑，hook因此报告文件变化；第五轮验证过程中没有继续修改跟踪文件。当前PID36276的6545–6548监听及stderr空已核对。

实机步骤：重新登录本地服，在NPC10209药水店分别购买药水和身体时装，核对金币与入包；重登检查数量和时装实例，再试符合体型的时装穿戴。未将隔离TCP检查登记为实机通过。
