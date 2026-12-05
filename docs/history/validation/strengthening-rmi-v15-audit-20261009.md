# 强化 RMI 台账、实现与 V15 差异核对

日期：2026-10-09。本次只读核对版本绑定台账、当前源码和既有MCP研究原件，
并校正强化模块文档；没有新IDA分析、源码变更、运行库写入、服务重启或全量检查。
当前源码的自动验证范围不等于真实Impact客户端强化验收。

## 样本与台账口径

| 样本 | 模块 / 基址 | 完整SHA-256 |
| --- | --- | --- |
| Impact 18.0.1.58 | game.bin / 0x140000000 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| V15参考端 | ZoneServer / 0x400000 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |

当前依据为[rmi-semantics](../../protocols/rmi-semantics.18.0.1.58.json)、
[工作台流程](../../protocols/rmi-workbench.18.0.1.58.json)及当前源码。
旧端注册与跨版本状态复核原件为
`work/exports/v15-server_ff7e039fe330/rmi-comparison-20261009/comparison-v11/`。
这些是先前按Impact13336、V15 Zone13338 MCP核对样本后生成的证据；本次没有重做握手或分析。
旧wire ID与template index不同；结构候选不能作为当前业务名称或编码依据。

## 当前已接入的强化主链与共用消息

下列七项当前线格式均登记confirmed，语义与实现均仍为partial：

| 当前Zone RMI / ordinal | 强化职责 | 当前实际状态 | 台账实机状态 |
| --- | --- | --- | --- |
| C64136 / 93 | 通用加工kind7请求 | 解析装备/卷轴格位、数量、目标阶；其他kind不支持 | pending |
| S64776 / 569 | 加工拒绝 | kind7解除窗口等待；没有虚构原因字段 | pending |
| S28001 / 570 | 加工结果 | 升阶表现、实际尝试/成功次数、潜力；Field44/46仍未知并写0 | pending |
| S17962 / 516 | 权威格位差量 | 同步装备、扣卷、绑定、阶数、潜力、六品质与词条 | packetObserved，不能单独证明强化验收 |
| S30580 / 720 | 扩展属性绝对余额 | key1金币，库存之后、结果之前发送 | pending |
| S4480 / 460 | 入场装备与能力 | 重登实例走同一DataItem编码；不是每次强化的实时结果包 | confirmedSubset，不能外推强化全过程 |
| S8825 / 446 | 派生属性 | 已支持装备/强化/品质/词条/Fury投影的属性刷新 | confirmedSubset，强化新增投影仍待验收 |

前五项构成工作台`equipment-strengthening`流程；后两项为恢复与属性联动共用消息。
协议证据与完整字段见[强化协议](../snapshots/20261016/protocols/equipment-strengthening.md)。

## V15台账中还有哪些强化项

| V15类（省略公共前缀） | 旧PC wire ID / template index / 工厂VA | 当前对照与证据等级 |
| --- | --- | --- |
| ZoneServerStrengthenItem | 24 / 91 / 0x683720 | C64136，business_candidate，尚未读清旧加工消费者 |
| ZoneServerStrengthenClose | 31 / 92 / 0x695680 | unmapped；不能猜当前取消请求 |
| ClientEnterStrengthen | 381 / 151 / 0x6BBE20 | 结构候选Zone567 / S50807，未完成当前业务绑定或处理 |
| ClientStrengthenCasting | 378 / 152 / 0x66EF30 | 结构候选Zone568 / S54810，未完成当前业务绑定或处理 |
| ClientStrengthenItemCancel | 379 / 153 / 0x66EF60 | 结构候选Zone569 / S64776；当前拒绝职责独立确认，跨版本对应仍未升级 |
| ClientStrengthenItemResult | 376 / 154 / 0x678F10 | 结构候选Zone570 / S28001；当前结果职责独立确认，跨版本对应仍未升级 |
| ClientModifyItemStrengthen | 377 / 155 / 0x67B260 | 结构候选Zone571 / S48008，未完成当前业务绑定或处理 |

另外旧`ClientUpdateCoinsData`，旧PC797/template304/工厂0x66FE40，
对应当前S30580仍为business_candidate。
S50807/S54810/S48008只是旧顺序纯插入假设下的单候选位置，
不能因候选唯一就称当前已恢复“开窗/施法/强化修改”协议。

## 当前实现到什么程度

已实现本地单次/批量强化、目标阶停止、30阶上限、失败增潜力、保底升阶、绑定、
普通8004、祝福8002与学徒8038子集；8007潜力兑换仍明确拒绝。
扣卷、金币、阶数/潜力/倍率/绑定及审计同一SQLite事务保存，重连读取持久化实例。
概率、潜力、费用、倍率使用运营配置表，每2秒热加载不可变快照，每批固定一个版本；
种子默认概率10%/5%/1%、潜力50/1000、费用目标阶×100、倍率1+目标阶×2%，
不代表运行配置未调整，也不代表官方数值。

属性消费已超出首轮“仅保存实例”的状态：当前class4/level1、type9主武及三件初始防具
支持指定主属性强化、5/10/15/20/25/30六档累计、2085六属性比例与2091命中比例。
六品质与已映射四槽词条按当前客户端顺序消费，真实110178及NPC514的19项对应一级type9池通过定向资格检查。
2044/2123/2911等宏仍保留为待消费能力，防具+5即可使完整战斗资格失败；
其他职业/等级、成长、套装、圣能、额外词条索引和完整装备效果家族未完成。

当前事务边界仍有明确缺口：

```text
ZoneSession.HandleStrengtheningAsync
  → StrengtheningStore.Strengthen
    → 提交扣卷/金币/实例/审计
  → S17962 → S30580 → S28001
  → RefreshWeaponAttributesAsync
    → PlayerWeaponResourceStore.Recalculate，独立事务保存属性
    → 共享场景同步 / S8825
```

`RecalculateInTransaction`已提供，当前kind7尚未使用。
属性重算失败不能撤销已经提交的消耗；已通知主负责人安排跨模块接线，
本次没有将接口回滚短检提升为生产强化路径已原子化。

## 与V15已经能比较的差异

1. **强化成功生产规则尚不能定量比较。** 旧StrengthenItem注册已定位，但概率、费用、
   潜力与完整加工状态机未读清。本地运营规则是用户授权设计，不能说与V15相同或偏低多少。
2. **指定项强化算法已有同形证据。** V15的`UpdateCloneItemAddAttr@0x4A9DA0`
   在武器0x4AAAAA..0x4AAB16、防具0x4AAB54..0x4AABC0使用模板主项、实例百分比、
   signed增量率与float32半值远离零取整；不是全属性统一乘倍率。
   当前Impact`0x1404BE550`及其0x1404BE714..0x1404BE86D分支独立确认同形消费，
   现有C#按当前映射接入，组合词条不成为强化模板基数。
3. **属性范围不同。** V15普通重建有22项、成长档、套装、加工/进化等扩展入口；
   当前实现集中于已映射六属性及有限效果，不是整套V15装备系统移植。
   V15节点分支最多9档/旧分支4档，当前Impact依据自身Parameter与C_StrengthEnchant启用六档，
   未照抄旧分类7..24或旧节点档数。
4. **刷新职责已有候选参考，当前事务接线仍需补齐。** 旧穿脱链
   `Equip@0x49BCB0 → RefreshEquipChange@0x9EBFF0 → RefreshEQAttr/Bonus/Effect → NotifyRefreshAttr@0x9E7160`
   明确消费贡献并通知属性；这不是旧强化成功生产链已全部读清的证据。
   当前已补属性消费者，但kind7的消耗和属性保存仍分两次事务。
5. **当前wire与实例字段独立适配。** packed阶数/增量率、六品质、四槽组合、品质码和
   B27耐久最大值均依据Impact证据；不采用V15消息号或旧对象偏移。

算法、来源与边界详见[V15装备重建](../research/v15/v15-equipment-attribute-reconstruction.md)、
[当前强化属性](../implementation/items/strengthening-attribute-adaptation-20261009.md)、
[品质合成](../implementation/items/strengthening-quality-attribute-adaptation-20261009.md)、
[B26词条](../implementation/combat/quality-combo-combat-adaptation-b26-20261009.md)及
[主武集成](../implementation/items/main-weapon-strengthening-integration-b23-20261009.md)。

## 本次交付与验证

校正上述模块文档的旧固定品质100、全拒非零词条、公共入口未接入、
耐久Field58=0以及属性同事务已完成等误导描述，保留原始阶段证据和验证记录。
本次仅做限定文档的空白与本地链接检查，不运行全量检查、不变更RMI JSON。
JSON后续范围同步交台账负责人；强化窗口、实际批量、保底及重登的实机验收仍pending。
