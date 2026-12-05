# 生活技能 RMI 与静态资料初步盘点（2026-10-13）

本次只研究和盘点，没有实现钓鱼、烹饪或考古业务，没有修改运行库、部署、重启或执行回归。

## 结论与统计口径

本轮定位 **18 种直接相关消息及生活属性候选**：钓鱼9、烹饪2、考古1、共用操作/状态3、配方制造通知3。全部为当前 Impact Zone 注册项，按 `(channel, wireId)` 去重；C表示客户端请求，S表示服务端通知。这里的数量是本轮定位范围，**不是全客户端生活技能消息的穷尽总数，也不是已实现处理器数**。消息身份与调用链可复核，完整正文、字段语义、状态机和真实客户端流程仍需逐项还原。

普通野外采集复用通用施法、场景死亡和掉落链，不能因为它有独立业务功能便虚构一套专用RMI。收藏手册、收藏积分、庄园、公会农场另列扩展线索，不混入上述18项。

当前资料库有6张重点生产/扩展资料表：`data_produce`、`data_produce_rank`、`data_combine`、`data_collect_score`、`data_collection`、`data_ranch`。不是6张都专用于生活技能：等级表还含卡牌/强化等，收藏与评分表不能直接等同于野外采集表。`data_life_plan`是生涯建议帮助资料，不是配方或生活技能运行定义。

## 当前样本与证据入口

| 项目 | 身份 |
| --- | --- |
| 客户端 | Aura Kingdom Impact 18.0.1.58，`game.bin`，base `0x140000000` |
| 客户端SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| packageindex SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`；SQLite MCP只读核对，application_id `0x48585344`，user_version 5 |
| 当前注册表 | `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json`，总1140项，其中Zone992 |
| 本次MCP原件 | `work/exports/18.0.1.58_21b311448cd9/life-skills-20261013/` |

开始执行`uv run --frozen task ida:check`。uv本机cache/temp拒绝访问后，仅将进程级`UV_CACHE_DIR/TEMP/TMP`指向忽略的`work/`目录，原命令通过；没有换IDA端点。随后在13336执行`server_health`与只读`py_eval`，核对模块、完整输入哈希和基址。较长返回按MCP提供的`/output/...json`下载原件，未直接打开IDA数据库或绕过MCP。所有地址仅适用于该样本。

## RMI清单

### 钓鱼：9种，6请求/3通知

| 当前消息 | 本轮可确认职责/边界 | 当前入口VA |
| --- | --- | --- |
| C57466 | 向所选目标开始钓鱼；接近目标回调传入目标身份 | sender `0x1403A0C30`；caller `0x14052FBF0`；factory `0x1410BC800` |
| C19273 | FishingWnd按钮及界面事件发出的无载荷请求A；完整动作枚举待核 | sender `0x1403A0E70`；UI `0x14095B8C0`/`0x14095CB90`；factory `0x1410BCBD0` |
| C33064 | 同一FishingWnd按钮/事件分支发出的无载荷请求B；不按V15序号命名为当前每秒结果包 | sender `0x1403A53E0`；UI同上；factory `0x1410BC9F0` |
| C22898 | FishingWnd过程上报，传入过程计数、两项量和结束状态；当前UI有3秒发送条件，并非据旧名称假定每秒 | sender `0x1403A0D40`；UI `0x14095BE00`；factory `0x1410BC8F0` |
| C43833 | FishingWnd过程中的另一结果上报，两项16位量；终态精确语义待核 | sender `0x1403B0680`；UI `0x14095BE00`；factory `0x1410BCAE0` |
| C44003 | 停止/关闭钓鱼；界面关闭与无法打开界面均走该无载荷请求 | sender `0x1403A0F60`；UI `0x14095CB90`，bridge `0x140421670`；factory `0x1410BCCC0` |
| S45543 | 自身钓鱼状态消费；状态分支驱动FishingWnd与513/515/516/517等当前动作 | dispatcher `0x141174E00` → secondary bridge slot656 → `0x140421670` |
| S25748 | 他人钓鱼动作/表现消费 | dispatcher `0x141174EC0` → secondary slot664 → `0x140426FC0` |
| S43774 | 钓鱼记录数据；更新角色缓存并刷新FishingRecordWnd | dispatcher `0x141175DB0` → secondary slot864 → `0x14042A120`；窗口名入口 `0x1401DCE70` |

重要排除：C59265确实是无载荷开窗请求，但当前`0x140E47200`所属AchievementWnd链，不能因为请求相邻或旧顺序候选便算成钓鱼记录请求。它不计入上表。本轮尚未闭合钓鱼记录的专用请求入口；S43774的通知职责有独立当前窗口证据。

### 烹饪、考古、共用状态与制造：9种

| 分组 | 当前消息 | 本轮证据与边界 |
| --- | --- | --- |
| 烹饪（2） | C48180 | `0x14039CCC0` → constructor `0x14035B640`，getter `0x140381078`读`word_14174C548`，当前注册ordinal270。CookingWnd `0x1409F4850`/`0x1409F5560`调用，操作值和多集合。它也由制造UI `0x1407602A0`调用，是烹饪/制造共用请求；全表只计一次。 |
| 烹饪 | S52862 | dispatcher `0x141175910` → secondary slot816 → `0x14041ED40` → CookingWnd事件1130 → `0x1409F4B60`命令分支。 |
| 考古（1） | S7580 | dispatcher `0x141175540` → secondary slot720 → `0x14041D800` → ArcheologyWnd事件1086。 |
| 共用（3） | C1460 | `0x14039A410`构造操作值+集合请求，getter `0x1403808E8`读`word_14174C530`，当前ordinal250。考古/烹饪开窗失败都发操作0；接近目标回调`0x14052FB10`发操作1。完整操作语义仍待还原。 |
| 共用 | S22751 | dispatcher `0x14116D380` → primary slot640 → `0x1404115A0` → `0x1403CEF20`，把17项DWORD写入PlayerData连续缓存。生活属性名称来自V15候选锚点；当前已确认复制关系，17项精确标签/数值单位未确认。 |
| 共用 | S51556 | dispatcher `0x141175880` → secondary slot728 → `0x14042ACF0`，更新等级类映射并刷新ProduceRankList、EquipmentWnd、CardClassWnd；并非只服务三种生活技能。 |
| 制造（3） | S1154 | dispatcher `0x141170EB0` → primary slot1168 → `0x1404172F0`，更新制造类型的两项等级/经验类值并刷新相关UI；精确正文和单位待核。 |
| 制造 | S44209 | dispatcher `0x141170E50` → primary slot1176 → `0x140405D20`，加入/初始化配方类型缓存，读取对应静态定义并发布UI450；显示获得配方提示。 |
| 制造 | S34308 | dispatcher `0x141170E80` → primary slot1184 → `0x14040EAB0`，制造结果UI2。完整成功/失败类型及库存事务未研究。 |

当前secondary bridge虚表为`0x1414C5CF0`，构造器`0x14041C550`；primary表`0x1414C4BD0`。不把不同bridge对象的相同虚槽号混用。

以上是初步业务归类，不写入生产RmiCatalog“已实现”状态，不将新注解数量冒充消息总数。尚未逐项读writer/reader，因此正文不宣称完整线格式确认。钓鱼/料理算法、扣饵、奖励防重、资格、过图/受伤/断线终止与持久化均不在本次实现范围。

### 普通采集共用链（不增加专用RMI计数）

现有代码入口为`ClientGatherSkillCatalog`、`SceneGathering`、`ZoneSession.Gathering.cs`，当前资料族筛得两种内置动作。网络入口沿用C59811，准备S40994，结束S63186→S16863→S8941；中断先结束准备与动作，再由`TargetedSkillFailurePackets.Refused`发送S40994的失败分支。后接公共HP/死亡/入包/掉落/任务进度。没有另一套“生活采集成功包”。

当前输入/表现证据与此前验证边界见[采集动作](../quests/quest-gather-motion-20261011.md)、[采集与任务掉落](../quests/quest-gather-inventory-progress-20261011.md)。本次只复核源码/文档，不重跑此前验证，也不替此前报告宣布客户端画面验收。

## 静态资料表与覆盖

先查`list_tables/describe_table`，随后核对`source_tables/source_layouts/field_dictionary`及原始payload登记，再按`client_key`读取样例。库内自增id未作客户端ID。

| 原始来源 | SQL表 | 行数/原始列数 | 本轮用途与边界 |
| --- | --- | --- | --- |
| C_Produce.ini | data_produce | 694 / 28 | 钓鱼、考古、采集与烹饪共享的产物/对象定义。原2分类分布1=199、2=212、3=138、4=145；按同版本名称样例分别对应鱼、考古产物、采集物、食材/食谱候选，不宣称已确认所有算法字段。 |
| C_ProduceRank.ini | data_produce_rank | 185 / 12 | 生活及其他熟练度/资格等级。T表原key1=新手钓客，101=新手考古家，201=新手厨师，301=采集学习者；311是菜鸟卡牌手、401是设计实习生、1001是初心者、1076是总强化阶数+135。因此185不等于185个生活技能等级。 |
| C_Combine.ini | data_combine | 5470 / 30 | 通用合成/精铸/配方资料，包含白刃精铸核心等；应作为制造/配方链候选主表，不把全部5470行当烹饪食谱。 |
| C_CollectScore.ini | data_collect_score | 504 / 11 | 收藏/积分扩展候选资料；具体规则未核，不能只看Collect就命名为野外采集熟练度。 |
| C_Collection.ini | data_collection | 9160 / 7 | 收藏扩展定义；原key10157对应暗杀利刃等装备，不是9160个采集点。 |
| C_Ranch.ini | data_ranch | 81 / 52 | 庄园/牧场扩展资料。T表key1..8为悠然湖泊、荒山沼泽、烈日沙漠、黄金海岸、欢乐峡谷、极光高原、远古森林、幻想次元；运行规则尚未研究。 |
| C_LifePlan.ini | data_life_plan | 31 / 10 | 生涯建议帮助内容。T表key11讲炼金学习、17讲钓鱼、18讲精铸，其他还含配点、公会、副武器与副本，不是生活技能核心定义表。 |

`C_Produce`原始key11429“彩虹果實”、13034“小魚”、13196“嚴重毀損的瓷器”、41120“彩虹樹叢”可复核上述分类线索；分类4还包含key15262“彩虹元氣果凍食譜”等，不能将该分类统一命名为单纯食材。

六张重点表加LifePlan均已导入，但字段字典当前只标原1为`source_key`，剩余业务列全部`unverified`，分别为27/11/29/10/6/51/9列。**数据存在不等于语义已还原。**本次不确认新字段语义，保持原字段序号，未做语义命名、迁移或硬编码数据副本。

翻译来源：`text_produce_rank_cn`185条、`text_combine_cn`5023条、`text_ranch_cn`81条、`text_life_plan_cn`31条。本库没有名为C_Fishing/C_Cooking/C_Gather的已登记来源；不能因此推断缺资料，以上共享表已有相关内容。20张未命名来源仍需按实际消费链核对，不能声称其中绝无生活系统资料。

### 公共依赖

| SQL表 | 总行数 | 相关职责 |
| --- | ---: | --- |
| data_item | 26785 | 钓具、鱼饵、产物、食材、料理、工具、配方道具及穿戴资格；并非全部行都属于生活技能 |
| data_spell | 18135 | 内置采集动作和通用施法定义 |
| data_biology + scene_biology / scene_position | 27006（仅Biology定义） | 可交互对象模板与按场景摆放；采集点/钓鱼点子集需另核，不能用全表数作点位数 |
| data_drop_item | 10370 | 通用奖励/掉落定义；鱼获/食谱结果的关联尚待闭合 |
| data_store / data_goods | 515 / 427 | 生活商人、鱼饵、钓具及配方购买入口 |
| data_enchant / data_item_combo | 68061 / 6638 | 钓具、料理、工具的效果/词条；生活属性宏尚不能用普通战斗属性公式代替 |
| data_parameter | 976 | 系统参数候选，具体生活参数需按当前消费者逐项绑定 |

当前`C_Item`类型7001..7008分别有103/195/101/101/101/101/1/18条，总721条。这是钓具相关类型覆盖，不含全部鱼获/材料，也不表示721条钓鱼业务可用。既有购买和装备代码已覆盖部分钓具/鱼饵，见[商店钓具子集](../items/npc-shop-p1-fishing-purchase-20261009.md)与当前`ClientItemCatalog`的group2资格；购买/穿戴不等于钓鱼状态机已接入。

已有当前货币公共键：考古8、钓鱼12、料理13、采集16、房屋19，见[特殊货币](../items/special-currency-storage-20261010.md)。后续实现应复用现有货币、扣物、入包与提交后状态出口，不能另开事务完成鱼饵消费或奖励。

## V15线索与后续缺口

V15仅复用已归档注册名称作为搜索锚点：ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`，PC注册入口`0x6509D0`。原件`work/exports/v15-server_ff7e039fe330/rmi-comparison-20261009/v15-pc-registration-map-parsed.json`。本次没有新查13338，也没有把V15函数地址/算法/旧wire ID移植到当前。

旧样本有FishingStart/Manually/ResultProSecond/Finish/Stop、CookingRequest/Command、ArcheologyRequest/Status、MakingItemLearn/AddMakingItemWay/UpdateMakingItemTypeLvAndExp/MakingItemResult、CollectManual、FamilyFarm与HouseFarm/Ranch等名称。当前消费者已独立核对的项见上表；其余候选保留待验证，不按template index或序列唯一候选直接升级为当前业务确认。

优先后续工作：

1. 钓鱼6请求/3通知的完整codec、两种无载荷请求分支、奖励结算及钓具属性缓存。
2. C1460/C48180与考古/烹饪的操作状态机、配方/材料索引、小游戏结果的服务端校验。
3. C_Produce/C_ProduceRank/C_Combine字段消费链；确认后同批语义列、字段字典、导入/迁移和Catalog一起修改。
4. 采集熟练度、奖励来源与公共入包/货币链的实际关联；现有任务采集成功不能替代完整生活采集验收。
5. 收藏手册、评分、庄园/公会农场，以及钓鱼记录请求的当前独立入口。C59265已排除。

本次验证仅为只读规范库查询、MCP身份核对、当前工厂/getter/调用链交叉核对和文档检查；未运行构建、模块回归、实机或全量检查。
