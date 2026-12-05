# 货币奖励消耗品盘点与固定奖励整类接入

状态：固定宏8006奖励的普通/商城资料来源、单次施用时间与CD已接源码；当前246种货币宏候选中57种资格通过（20种可批量）。生产编译/10文件reuse通过，下面计数来自只读Catalog盘点；PG、会话及实机测试待集中测试，未部署。不是全部货币物品已可用。

## 支持范围

分母为当前C_Item/C_ItemMall原client_id去重、Mall覆盖优先、使用bit0且效果任一宏包含8006/2916/8028/8036的246种模板。完整资料与拒绝原因在`work/exports/18.0.1.58_21b311448cd9/item-currencies-20261013/qualification.json`；这是审计产物，不是运行静态数据的第二来源。

| 币种 / 当前key | 源码合格模板数 | 代表模板及行为 |
| --- | ---: | --- |
| 荣耀战币2 | 1 | 固定奖励，保留施用资格 |
| 荣耀奖章4 | 7 | 固定奖励，保留施用资格 |
| 守护徽章7 | 2 | 原固定奖励，保留数量使用 |
| 决斗硬币14 | 3 | 原固定奖励，保留数量使用 |
| 幻想币9 | 14 | 40335幻想币1枚使用券；另有单件/1秒CD兑换券 |
| 神域点数11 | 10 | 40440神域点数20000点(限定)：加20000余额，上限200000，施用1秒，不累计积分 |
| 金色神域点数18 | 2 | 41103金色神域点数10000点(限定)：加10000余额，上限200000，施用1秒，不累计积分 |
| 房屋货币19 | 3 | 40623房屋券：加200，stack1、CD1秒 |
| 彩虹币21 | 2 | 40673/40700：每件加1，上限9999，可批量 |
| 神域币22 | 1 | 40847：每件加1，上限9999，可批量 |
| 彩虹玉25 | 1 | 42098：每件加1，上限9999，可批量 |
| 幻彩币26 | 2 | 43365/43369：每件加1，上限9999，可批量 |
| 幻彩玉27 | 1 | 43366：每件加1，上限9999，可批量 |
| 启源碎片101 | 8 | 40451加500、40573加999，均保留单件/1秒施用形状 |
| 合计 | **57** | **20种可批量、22种有施用时间、15种有CD**，后三项是同一57种的能力分组 |

原运行DLL的覆盖记录只有5种固定货币物品；本次源码增加来源与完整资格后为57种。运行副本没有更新，不能将57写成当前连接实机可用数，也不把这次币种分母外推为全体14685种可使用道具的新覆盖率。

## 仍拒绝的189种

| 原因 | 模板数 | 说明 |
| --- | ---: | --- |
| 2916神域/金色神域积分累计消费者缺失 | 146 | 13561、40313普通神域晶石；17560、40577金色晶石。加余额之外还涉及AccumulateDKP，不能降级为普通兑换券 |
| 实例期限缺失 | 30 | 包含当前24种LP券及6种荣耀货币券。LP券的模板原26/27=6/7，即7天换算；计时基准与实例期限消费者未完整映射，不能忽略期限扣券 |
| 道具效果期限输入未映射 | 8 | 原24/25非零，不能把该形状按即时无期限奖励放行 |
| 特殊类型参数 | 2 | 保留参数路由缺口，不猜成普通数量 |
| 单件奖励超过当前上限 | 2 | 整项拒绝，不自行截断或吞超额奖励 |
| 8028独立服务器账号钱包 | 1 | 65011“测是礼券(限定)”参数0/100；名称与实际参数不一致，且账号币类型尚未对应现有钱包字段 |

LP是当前coin key3；它与`item_mall_wallets.primary_balance/secondary_balance`的实际映射没有确认。普通/商城是**模板及效果来源**，不决定奖励归属。不能因为道具在商城表就给主钱包加款，也不以LP名称猜8028的参数0对应key3。8036仍是未消费宏；本次只读候选盘点中没有可使用bit0的对应模板进入这246种。

## 当前资料和参考证据

规范库先由只读SQLite MCP确认data_item/data_item_mall/data_enchant/data_item_mall_enchant、field_dictionary、source_tables/source_layouts/source_payloads，核对字段字典、原序号、布局和归档BLOB长度，再按client_key查询。币种、量、上限继续复用ClientResourceCatalog/CurrentCurrencies/C_Parameter；没有额外物品ID白名单或CSV/JSON运行源。

Impact18.0.1.58模块game.bin，base0x140000000，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本次13336 ida:check成功，并由MCP确认输入身份。C_Item/C_ItemMall/C_Enchant/C_ItemMallEnchant来源hash分别为`908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`、`1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`、`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`、`6fa01074acda2ecbfdf741b365c498b87b36eebd3d10fe4de4e437ce3b59c280`。

当前宏布局来自既有reader14121AFC0（四组kind+六参数）、coin key/cap来自140534220/140533FF0及当前文本，S30580经reader1411376A0/dispatch141173B00/consumer14042BA30使用u16 key+u64绝对余额。现有C5016 UI选择1404C0C40仍要求stack>1、cast0、CD0；普通施用复用当前ItemCastPackets及已确认自身道具流程。期限单位1/4分钟、2/5小时、3/6天的换算已确认，但配对单位的起点和实例过期规则仍未确认。本批不新增或猜名资料列；原24/25仍保留未知编号。

独立V15 ZoneServer端点13338检查及模块输入身份成功：SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base0x400000。本次使用MCP汇编读取已登记流程：

- `CEC_GainCoin::Execute 0xB02E30`在`0xB02ECB..0xB02EF2`仅对key11/18设置bBlockDKPAccum，再调用`CCharacter::GainCoins 0xA000F0`。
- `CEC_DKPGainValueOnce::Execute 0xAE8210`：第一参数正值在`0xAE82DF..0xAE8313`加key11并bBlockDKPAccum=0；第一参数无正值才在`0xAE8378..0xAE83DA`按第二参数加key18。不是两个参数无条件同时加。
- `GainCoins 0xA000F0`中`0xA00196..0xA002DC`为角色coin map/上限/持久化；key5进入Family业务，key201进入共用公会命令；`0xA008B3..0xA008BE`和`0xA0090C..0xA00917`对11/18调用`AccumulateDKP 0x9DF5E0`。

这些旧流程只作为业务候选；当前宏ID、参数布局、模板引用、文本和上限仍取Impact。首批误查解码器内2916/8028地址不是Execute，已按当前符号地址纠正；无关输出不能当作新宏消费者闭合。V15反编译部分返回None的函数通过同一MCP读取汇编，没有直接读IDB绕过。当前2916累计积分状态及8028钱包映射不完整，继续拒绝。

## 代码与事务

`ClientItemUseCatalog.LoadBatchItem`改为调用已有`ResolveUseEffect(itemSource,id)`，Mall优先自身效果表、普通来源只读普通表，缺项回退按已存在公共源规则；完整效果列表/宏参数先预检。静态期限、额外资格、事件槽、效果期限输入或混合未消费宏整条拒绝；复用公共固定币种定义和资源上限。

`ItemBatchUseDefinition`增加CastTenths/CooldownKey/CooldownMilliseconds及AllowsBatch；stack1、cast/CD非零仅可普通C21783，C5016仍受原选择器约束。新`SupportsFixedItemAward`只开放已映射角色coin map；原任务奖励资格保持独立，未顺带放开全币种任务奖励，公会/共用/XP账本仍分离。

`ItemUseStore.UseBatch`继续归属锁、全额预检、公共InventoryConsumptionStore扣物、CharacterCurrencyStore.Credit及同事务CD保存，再提交；不单独开币种连接。金额数量乘算溢出、多币种后项超额、实例/资格失败全部不扣物。用现场PlayerRuntimeHealth投影读出的Profile，避免货币奖励用旧持久化HP覆盖实时生命。

普通施用复用现有pendingSelfItem调度、位置/受伤/死亡/NoItem中断；货币分支使用独立已资格定义，不编造Buff或空效果图。开始时只做归属/精确实例/全列表/余额/CD预检，不扣物；完成重新检查同一instance后才提交。清掉pending后再做持久化/发送，网络失败不重放已提交奖励。公共ItemUseStore.Cooldowns被自身Buff和货币两方复用，group0继续按现有高位item key策略，非零group共用CD。

提交后复用公共InventoryStatePublisher/CurrencyStatePublisher更新槽位和真实变化的绝对余额；纯货币不发回血或Buff。没有新增未知成功ACK；施用Start/End继续用已有包。客户端CD倒计时画面仍待实机，不把持久CD已接入宣称为原生UI验收。

## 检查与待集中测试

生产增量编译最后一次0警告/0错误，日志`work/logs/20261013/item-currencies-build.log`；DLL SHA-256 `AFE6ED99F03BA2D7BD947D9E8A42DBB91AF604D3155386A3517CF7DF5CC23249`。10个选定生产文件server:reuse:check通过，日志`item-currencies-reuse.log`；没有新字段确认或SQL升级，不运行--database检查。

只读Catalog盘点通过统一资料源读取246候选并逐项资格检查，日志`qualification-final.log`，输出上述57/189拆分。最终补效果期限输入拒绝后重新刷新本次盘点，未做其他历史覆盖率审计。这个过程不是业务测试或发物，不修改PG开发库、不启动服务器或迁移/备份。

`CurrencyItemCatalogTests`已登记源码/字段契约：商城coin效果来源、key9/21/22/25/26/27、普通与金色点数、cast1秒与batch拒绝、stack1及CD1秒、LP期限/2916/8028拒绝、任务奖励与公会/XP资格不扩大。**测试项目未编译，测试入口未执行，待集中测试。**

集中阶段需在共用PG开发库验证：开始预检无消费、完成准确扣一次、受伤/移动/死亡/NoItem中断无消费、源实例换位/替换拒绝、共享及自身CD/重登、满血奖励与现场HP不回退、多币种和后项超额原子回滚、全额到限/溢出/批量数量、角色归属隔离、原HP/自身Buff施用不回归，以及客户端金币/特殊币UI、施用条和取消画面。LP模板期限、DKP累计积分和独立账号钱包需另外闭合生成/状态/归属协议后才能开放。

相关：[原固定货币链](item-batch-currency-chain-20261009.md)、[特殊货币账本](special-currency-storage-20261010.md)、[当前运行覆盖快照](item-use-coverage-20261013.md)、[礼包奖励](item-gift-bundles-20261013.md)。
