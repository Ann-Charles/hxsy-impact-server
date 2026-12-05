# C5016 箱包家族：当前经营内容来源与 V15 抽组选取候选

本轮完成的是 **S46230 当前官方经营内容的规范库扩展候选、原包验证、typed catalog 和普通/98组抽选候选**。尚未将 type62/type104 箱包扣物、奖励入包、绑定/属性、冷却及原生通知接成成功链；它们不能随固定货币8006子链标为已接入。仅在独立假 SQLite 验证候选，未改运行规范库、未启停用户 IDA/游戏/服务。

2026-10-10后续：[普通装备箱开启](weapon-box-opening-20261010.md)已将本原包通过SQLite追加事务发布到同一规范库，并接入合格type62运营随机/type104自选普通装备箱。原离线整库Publish仍要求停消费者；新增Append保留核心与历史快照，只追加不可变扩展、完整校验后一次提交，读连接可保持。混合礼包、特殊组、属性与绑定/鉴定未验证边界仍分别保留，不将780箱或619个抽选候选都报为支持。

## 样本及来源

| 来源 | 身份 |
| --- | --- |
| Impact 模块 | `work/database/gamebin/game.bin`，基址 `0x140000000` |
| Impact SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前规范库 packageindex SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| V15 模块 | `work/database/v15-zoneserver_363784bd6787/ZoneServer`，基址 `0x400000` |
| V15 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 当前官方捕获 | `work/captures/20261007/official-initialization-222611-609/game.pcapng` |
| 捕获 SHA-256 | `7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217` |

MCP 使用实际 `http://127.0.0.1:13336/mcp` 和 `http://127.0.0.1:13338/mcp`，执行各自 `ida:check`，读取时检查上述模块及输入哈希。新导出均在 `work/exports/18.0.1.58_21b311448cd9/item-batch-chain-20261009/`。

捕获 manifest 与 source-check 绑定当前 game SHA。**当次捕获未独立记录 packageindex 哈希**；扩展按当前规范库身份绑定当前 package SHA，并在 provenance 明写这一限制，不能称为抓包时已核实 package。后续补采应同时保存两者身份。

| 捕获关联文件 | SHA-256 |
| --- | --- |
| `manifest.json` | `5ce915ac9fb311498ee674d84e10520241cdd993153ad7f1178a3078a4bf786a` |
| `decryption/stream-2467-manifest.json` | `1b41b623f7197c1c2fd9fbb833212de7a653db44d4eafbf1db22166b6a8a0edb` |
| `decryption/stream-2467-packets.jsonl` | `7ac3535f233101349c8b99b7fb65f93775bfa80dab1cdd6fba4164b91a79e471` |
| `decryption/stream-2467-s2c.bin` | `1274a7c0a3e1cfe543c69e2fe0482065246a9274974397c054b8dd90b419b149` |
| `decryption/stream-2467-s2c-plaintext.bin` | `a8281413135785b3d30f2559097a946b80b4a73a0febefb546d3feb7565f819a` |
| 重组后的完整 S46230 原包 | `c226aa61ea0a6ec8b7f09af364a5be88f4f8c267641523d580ea5b44da4bf747` |

当前 TCP stream2467 的190条s2c中93条S54475。严格重组后一条完整 S46230 使用37个分片，长217822字节，版本5，780个不同箱包原始ID，8463条经营内容。另一个完整大包 S362 不作为箱包经营来源。

## 当前原包布局与消费者

S54475 为 `u16 message,u16 fragmentGroup,u16 stage,u32 payloadLength,bytes`，stage0开始、1继续、2结束。S46230 为：

```text
u16 message=46230, u16 version, u16 bagCount
重复 bagCount:
  u32 bagItemId, u16 outerFieldRaw, u16 entryCount
  重复 entryCount（每项25字节）:
    u32 rewardItemId, u16 quantity, u16 sortKeyRaw,
    u32 field8Raw, u8 field12Raw,
    u32 drawGroup, u32 itemPropertyRaw, u32 weight
u8 complete=1
```

规范库候选保留完整原包、所有字段、原始出现序号和 capture/fragment 来源。不按旧版 C_DropItem 列强制解释，也不把自动递增 SQL id 当原始物品ID。

| 当前 VA / RVA | 已确认行为 | 导出 |
| --- | --- | --- |
| `0x14051C960` / `0x51C960` | S46230 store；版本改变清 map；按外层物品ID写入，25字节条目展开为28字节；quantity超过当前模板stack时丢该行 | `impact-batch-fortune-map-store.json`，346行完整 |
| `0x14051C910` / `0x51C910` | 按物品ID取外层资料；保留外层raw u16与内容vector | `impact-batch-fortune-lookup-c910.json`，29行完整 |
| `0x140930F10` / `0x930F10` | 当前类型62/85/104预览入口依赖该map存在 | `impact-batch-fortune-ui-930f10.json`，19行完整 |
| `0x1409311F0` / `0x9311F0` | 当前62/104概率预览受物品bit0与能力168控制；85另有选择预览 | `impact-batch-fortune-ui-9311f0.json`，124行完整 |
| `0x140930720` / `0x930720` | 以memory+16分组、累计memory+24权重；有特殊显示过滤及尚未映射的静态fallback | `impact-batch-fortune-ui-930720.json`，487行完整 |
| `0x140931E60` / `0x931E60` | 将item/quantity/property/weight/group传给概率行；group98改传group=-1 | `impact-batch-fortune-ui-probability.json`，419行完整 |
| `0x14092B010` / `0x92B010` | 普通组以组总权重为分母；group=-1以100000000为分母；property参与克隆 tooltip item | `impact-batch-fortune-ui-probability-row.json`，**只读到500/621行**，上述分支在已读范围 |
| `0x14051C450` / `0x51C450` | 排序：drawGroup、signed u16 sortKey、itemID、signed u16 quantity | `impact-batch-fortune-sort-comparator-source.json`，105行完整 |

字段结论区分确认与缺口：itemID、quantity、drawGroup、weight 已闭合当前消费者；sortKey只确认排序用途；field12只确认某预览选项过滤零；itemProperty只确认传至 `0x1404B9170`，完整属性消费者尚待读；field8和外层u16尚未知。

捕获中 sortKey 为1..186且所有条目非零；它不能被假定为“必须为零的装备品质”。field8全0，property30条非零，field12有14条0，其余8449条1。外层u16有709个0及71个非零（19/20/60等），不能仅凭数值叫作保底计数。

drawGroup包括1..15、98、99、101。普通组每箱组权重和100000000..100000022；98每箱和10000..100000000；101每箱和200000000..18600000000，绝不能按一个普通100%抽选组随意归一化。仅数据条件筛选，619个箱ID符合外层0、普通1..98且field8/property0；**这只是抽选候选数据数，不是已支持模板数或C5016分母**，尚需当前类型、资格、奖励实例和通知消费者确认。

## V15 已读业务参考与 group98

`CItemFactory::OpenFortuneBag@0x4D20E0`（RVA `0xD20E0`）先检查 FortuneUpdating，并按外部bagItemID读 `CZoneServer+0x2F8` 当前经营map。它不以 C_DropItem 作为该来源。世界更新入口为 `CNE_ZW_ZoneServerUpdateFortuneBag::Execute@0x7C9780`（RVA `0x3C9780`），该函数反编译失败，尚未完整恢复内容更新过程。

资格 `UseItemControl::CheckExecute@0xA91100` 在 `0xA91837` 以check=true调用OpenFortuneBag；实际 `UseItemToLifeControl::UseItem@0xA93C60` 在 `0xA944D1/0xA9461D` 以check=false执行。OpenFortuneBag首先读取需要的空格数与实际空格数；check=true在生成前返回。后续可见clone、自定义装备、PutIntoContainer、durability、achievement及公告等不同副作用，不能只做随机奖励后统一加一个默认物品。

原始导出 `v15-batch-fortune-asm-entry/roll1/roll2.json`、`v15-batch-fortune-group98-and-discrete-scale.json`、`v15-batch-fortune-independent-group-roll.json`、`v15-batch-fortune-business-calls.json`、`v15-batch-fortune-check-caller-asm.json`、`v15-batch-fortune-execute-caller-asm.json` 通过MCP读实际汇编。OpenFortuneBag整函数反编译失败，**不表示所有分支已恢复**。

已确认默认comeFrom!=1的抽组：

```text
对每个组独立抽一次：
  普通组:
    range = totalWeight * 10000
    dice = (random() % range) / 10000
    选择累计weight第一个 > dice 的entry
  group98:
    dice = (random() % 1000000) / 10000
    dice >= totalWeight -> 此组不出物
    否则同样选择累计weight第一个 > dice 的entry
```

依据 `0x4D2292` 判断98，`0x4D22FC..0x4D230F`累计map上界查找；98的random为 `0x4D30F3`，比较total `0x4D314B`，失败跳过并记录 “Set98 No Select Item”。数据常量 `0xF043A8` double=10000、`0xF043A0` double=1000000，补查见 `v15-fortune-fixedrange-double.json`。首次 `v15-fortune-fixedrange.json` 将F043A0作为i64读只是原始位，不作为分母证据。

**98不是必出组**。当前消费者固定100000000分母与这一算法一致；候选用当前整数weight保留概率单位，普通组按实际sum抽、98按固定1e8抽，未复刻旧float精度或旧random序列。

group99在 `0x4D2248` 单列分支，comeFrom==1在 `0x4D3309` 有另一套权重及特殊分支；可选 `OpenOptionalFortuneBag@0x4D5570`、`OpenOptionalLuckyBag@0x4D5D90` 与普通 `OpenLuckyBag@0x4D1200` 分开。它们以及当前group101均未混进本候选。

`impact-batch-fortune-vtable-neighbors.json`曾误读PE.pdata而非vtable，`v15-batch-fortune-random-constants.json`中的F006E8也不是相关常量；两者不作语义证据。

## C# 规范库候选及必要检查

- `ClientFortuneBagCaptureLoader.Load` 验证实际pcap/cipher哈希、两个manifest身份、s2c index顺序/长度/nativeID，并将全部s2c拼接与已保存plaintext文件逐字节核对；严格重组54475，只取唯一完整46230，保存37条fragment的packet/frame/group/stage/hash。
- `ClientFortuneBagPayloadReader` 校验本布局、条目正ID/数量、外层唯一原ID、complete=1与精确EOF；不替未知字段编造含义。
- `ClientFortuneBagResourceImporter.Publish` 在schema5内创建独立extension1：`fortune_content_metadata/fields/snapshots/bags/entries`。原包及完整来源不可变、自动递增sourceIDs，明列confirmed/partial/unknown字典；候选复制、单事务写入、原包/normalized逐行复核、integrity/foreign_keys、原文件fingerprint与最后原子替换。仅供停止消费者后的发布。
- `ClientFortuneBagCatalog.GetBagByClientId` 从规范库按原始物品ID读取；不引入JSON运行奖励库。`GetCurrentSnapshot` 选择最后发布完整snapshot，所有历史source保留。存储中的provenance JSON仅为捕获来源元数据，不是经营内容并行来源。
- `ClientResourceImporter.Publish` 的完整资料重建保留这些扩展表的sourceIDs及sequence，Verify同时检查扩展原包与归一化行，防止未来重建静默丢经营内容。
- `ClientFortuneBagDrawPlan` 为抽选组件候选，独立group、累计边界、98未覆盖尾区不出物；非零外层、99/101、非零field8/property均要求另一完整消费者。组件本身不扣物、不入包、不修改绑定/属性、不发通知。

`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore` 通过。`dotnet run --project work/tmp/fortune-content-smoke/FortuneContentSmoke.csproj` 通过来源、原包EOF、幂等发布、错误身份无改动、normalized篡改拒绝、资料重建ID/sequence保留、普通抽组边界与98不出物尾区短检查。

隔离测试库：`work/runtime/sqlite/fortune-content-smoke-2e982bf1acd4434e8bf1745ac55e5944.db` 与 `fortune-content-copy-smoke-a5e47f6dbcc04fdc804cd5e17151c6c4.db`。第一个末尾故意篡改单条weight，用于验证不能信任脱离原包的normalized数据；不可作为运行候选。没有改 `impact_client_18_0_1_58.db` 或账号库。

下一完整链仍需：由主代理协调离线导入当前经营内容并生产初始化S46230；当前type62/type104资格及源实例约束；奖励模板存在/stack、空位与叠堆容量；当前绑定/属性flags；抽组与批量原子扣物/入包；冷却与原生库存/奖励/公告消费；普通62与104是否另有保底/次数消费者。缺失箱ID须报经营内容缺口，不能无声拿V15奖表或C_DropItem补。
