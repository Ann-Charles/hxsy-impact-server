# 双刀主武中心节点授予与2215公共投影补齐

本批继续核对主武新增条款及51852的生产/授予来源，按当前C表映射和既有V15候选实现推进。**已找到有效授予：C_AdventureRoad的双刀中心节点；修复普通被动2215未投影导致整个中心节点挂起的公共缺口。** 没有调用IDA或追客户端bit裁定消费者，没有修改静态库/业务PG、更新或重启运行服务；新增用例未编译、未执行，留集中测试。

## 修正上一批的缺口判断

[上一批](dual-blade-public-boundary-completion-20261016.md)只检查了Ability/Class/WeaponExpert/WeaponSkill/Spell/Enchant六类资料，漏查AdventureRoad。51852在那六类里缺授予引用，不等于当前资料整体没有来源。本批直接替换当前模块/状态的旧缺口，原报告及其限定范围、原始结果保持原样。

当前规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`只读查询，先核source_tables/source_layouts/field_dictionary/source_payloads，按原始client_key取定义；先用全data来源payload的精确数字边界检索发现候选，再回到规范语义列及现有Catalog核定关系。ItemMall、PartnerTalk、Title等同号记录不是效果授予，未因数字相同建立引用。

原始摘要位于`work/exports/dual-blade-source-grants-20261016/`：`all-data-references.json`、`road-source.json`、`center-effect-graph.json`和`road-2215-family.json`。全来源检索仅作研究证据，运行时不扫描payload、不另建静态定义文件。

## 当前来源与授予链

- Impact18.0.1.58 game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本批沿用已登记样本，没有声称新MCP身份核验。
- C_AdventureRoad.ini / 11列 / source15：SHA-256 `24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af`，本批payload复算匹配；资源hash `e34c3e71c09e6f79`。
- C_Enchant.ini / 63列：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；C_Spell.ini / 87列：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`，本批匹配来源payload复算。
- C_AdventureRoad原7已是confirmed的`column_4_definition_ids_raw`；本批没有新增字段语义或修改SQL/字典/导入器。现有Catalog按主职业mask选九行、按row*9+column取节点，非按效果名称或ID相邻推导。

双刀主职业mask1对应C_AdventureRoad原始key1..9。key5原7是中心位置40，原值：

```text
50368;50737;62343;51852;51854
```

这些是同一个冒险之路节点的**C_Enchant定义列表**，不是五项独立已学C_Spell或五份Buff。既有开放等级、中心选择和预算/连通资格仍由AdventureRoadDefinition及Game成长入口维护；副武为双刀不会因此取得双刀主职业的中心。

```text
Game等级/主职业/已选AdventureRoadNodes
  → ClientAdventureRoadCatalog：mask1，position40，原始定义vector
  → ClientAdventureRoadEffectCatalog：完整节点投影
  → adventure-road/1/40公共来源
  → ClientStrengtheningAttributeCatalog / PlayerAttributeBuildPlan
  → Game属性事实与Map不可变属性安装
  → 普通技能替换/命中/事件/临时Buff/HP共同出口
```

## 新增条款的真实生产定义与数值

| 当前定义 | 来源与公共消费者 | 采用与冲突边界 |
| --- | --- | --- |
| 50368主武基础 | 2043 P1=7、2086 P2=70、2114(1,3)、2210替换十字斩/瞬影杀根 | 当前参数7%暴伤、70/10闪躲和技能+3级；旧T_Enchant的15%不覆盖参数 |
| 50737近战荣光 | 2033(7,7,2)及2034(-5,-5,2) → 已有boss分类条件通道 | 头目物理/技能增伤及承伤/周期承伤修正复用现有公共属性选择，不另建双刀判断 |
| 62343疾速狂攻 | 2057零参数 → 既有速度/连击标记通道 | 保留已有候选行为，本批不重定义2057或宣布完整连击实机效果 |
| 51852主武强化 | 2210(51808,51853)；2215(51802,120517,0 / 51806,120517,0) | 印记根替换与两技能组命中附加元数据同属当前授予来源；不是孤立效果 |
| 51853强化印记 | 2082闪躲基础、2086 P2=30、2051 P1=3 | 当前闪躲率3%、移动3%；旧51852说明的闪躲5%不覆盖参数；原耗材/互斥/副武重置继续公共链 |
| 120517命中附加 | 1031(7,7,0,0,0,0) → 现有MultiStroke/伤害/护盾/HP提案 | 当前原参数为7/7；按V15三组概率/倍率候选解释为首段7%概率、7%倍率。当前说明5%/7%、旧上层5%/15%均保留冲突，不能冒称当前官服概率已确认 |
| 51854攻击生产者 | event槽1，trigger1、probability100、cooldown原55=13；7001(1,1,0,51855,50,0) | 既有被动marker进入统一已提交攻击事件；1.3秒冷却与50个十分之一秒来自当前参数，不硬编码说明定时器 |
| 51855攻击叠层 | 两个2202槽指定十个技能组，P6=5；2180 P1=100；原41上限5 | 当前指定组每层5%及穿透100点、最多5层、子效果5秒；旧效果文字3%/穿透1%不覆盖宏。不是无条件给全部技能加成 |

当前资料关系、来源和原值已确认；宏执行阶段、概率公式/取整、属性合成等继续沿既有V15/本地候选边界。固定V15 ZoneServer样本SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`；1031 Decode `0x8B863E`、Init `0xB1AD90`、Execute `0xB1B7E0`等证据见[连击公共链](profession-multistroke-public-chain-20261013.md)。2215、事件与属性源继续复用现有已读算法，不新查客户端裁定，也不把旧S数据当准确当前S定义。

## 修复的公共缺口

原AdventureRoadEffectCatalog可以投影属性、2210替换及事件marker，却把普通2215交给纯属性投影器。该投影器正确返回未映射；按整节点原子政策，**中心五项全部留PendingCenterEffects**。因此之前仅查50368四宏既漏了其它授予项，也漏了中心没有进入活来源的事实。

本批在ClientEffectCommandFactory抽出`ProjectPassiveSpellHits`，复用原2215解码：校验当前技能组、当前子定义、时长和完整两组三元组，生成来源拥有的`skill.hit-effect.<group>.<effect>`元数据。AdventureRoad和WeaponExpert都调用它；不复制参数解释，不新增技能/效果ID白名单或C表外常数。

每个2215槽先完整解码再发布贡献，后一组非法不保留前半组。节点内任何剩余宏/事件缺口仍使整个中心待定，付费节点仍在扣点前拒绝。没有为双刀降低完整性要求。

节点完整后：

- 51852的2210由既有Skills.EffectReplacements替换印记根；2215由Skills.HitEffects进入有序命中及1999跟进的公共执行。原攻击上下文、随机、连击护盾与HP共同提案不复制。
- 51854的现有事件marker进入CandidateCombatEffectRuntime.PrepareAttackMacros，沿原事件冷却、事件视图、时钟及子效果生命周期产生51855。没有同时再加一份EquipmentEvents，避免同一被动重复触发。短事件视图按原公共period=1/duration=1时钟在到期派发子效果，本批未改该候选阶段；实际帧延迟待集中验证。
- 50737等条件值随原来源进入快照，按目标boss分类消费；不在技能/怪物ID上做例外。
- 重建相同来源保持幂等；中心/职业来源撤销同时删除等级、替换、命中元数据与事件marker，停止后续触发。已生成临时51855保留原公共寿命至到期，不擅自扩成撤销所有临时效果的官服规则。

定向静态范围：当前AdventureRoad有37个节点引用普通2215，其中8个为中心。本次开放的是同类宏投影能力，不宣称37个节点全部完整、已测试或全部职业可玩；其它宏和生命周期缺口照常诊断。

## 源码、检查与待集中测试

生产修改仅三处：新共用`ClientEffectCommandFactory.Passive.cs`、AdventureRoadEffectCatalog接入、WeaponExpertEffectCatalog复用原有2215逻辑。没有网络包体、跨服务资产合同、PG结构或静态库变更。

- GameHost与MapHost分别一次必要`--no-restore`增量编译，均0警告0错误；原始日志`build-game.log`、`build-map.log`，没有复制运行产物。
- 三个生产修改文件`server:reuse:check --files`通过，`reuse-check.log`；无新字段语义，不运行--database或迁移。
- 本次文档/源码差异、编码、链接、冲突、空白及三个完整快照的SHA检查见`document-check.json`。
- DualBladePublicChainTests补：完整中心五项授予与无待定源、主武/技能组条件与两条2215、同源重建幂等、当前印记/1031参数差异、第二三元组缺子定义时无半提交、事件提案未提交不生效/陈旧拒绝、冷却内不重抽、五层上限、来源撤销停止触发和临时属性到期。
- **未编译测试项目、未运行上述用例或回归/联测/并发/恢复/实机测试。** 生产编译/静态通过不等于功能通过，全部留集中阶段。

集中阶段进一步覆盖：入场/升级自动中心授予与未开放角色、主/副职业和切换、印记51808→51853耗材/范围/互斥/重置、有序命中与关联技能1031共用主伤害且不重复随机/扣盾、7/7与说明概率冲突的受控取证、攻击冷却1.3秒和短事件时钟时序、五层刷新/到期、临时增益实际组范围及原生表现。完整源码映射已补，不宣称官服数值算法或全职业验收。

在用模块/状态移除“新增主武定义缺失、51852无授予”的旧结论。修改前完整版本保存在`docs/history/snapshots/20261016-dual-blade-source-grants/`，对应原路径和SHA清单在本批`docs-before-manifest.json`。原先六类定向检索及两次IDA失败记录保持原样。
