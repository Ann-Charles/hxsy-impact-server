# 五服务采集自然来源准入修复（2026-10-16）

## 故障与根因

本批接续追踪物品通知发布。上一批运行更新只补库存依赖通知，不能解决采集完成被拒绝。
旧运行 Map 日志 `work/logs/20261016/services/map/2016e500836b4386ab19cae82ce005d3/stdout.log`
记录 S002 的40334、actor3221225530死亡被拒绝：`No qualified current reward source is registered.`

源码有两个连续公共缺口：

1. Map场景构建只为interaction type5注册普通怪物奖励。采集物沿公共死亡链完成，却没有自然来源资格，
   `TryReserveRewardDeaths`返回失败。`AdvanceGather`因此保留原准备计划，读条到期也不完成、入包或释放动作。
2. Game的`NaturalCoreAsync`即使收到`TaskOnly`事件仍无条件读取普通怪物奖励定义。
   只放开Map准入会继续在Game报错，不能算接通采集链。

这与背包已经有物品、追踪行没有收到物品依赖通知是不同缺口；上一批通知修复继续保留。

## 分类依据与公共接入

继续复用当前资料库及已登记映射，不增加物品、任务、生物ID成功例外。
`LocalSceneInteraction.IsGatherable`统一原已有的interaction type2加TemplateFlags bit18分类，
同时供场景placement、Map自然来源和动态GM生成分类使用。C表保留的原值/布局不升级为当前S端定义或官服算法。

本批没有新增IDA反编译或修改原生协议。已读清的V15业务参考及当前动作证据沿用
[采集动作记录](quest-gather-motion-20261011.md)：V15 ZoneServer SHA256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
`ISpell.OnHitLife@0xAA2350`、`AA2BF7..AA2C02`检查采集/bit18，`AA38F6`走公共死亡。
当前Impact game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
packageindex SHA256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
边距、S40994准备动作及S16863终止仍沿已核当前消费者，未借V15包结构推断当前表现。

公共链改为：

```text
当前分类/placement -> 原采集准备、时钟及复核
 -> Map有界死亡准入（采集类别不抽普通怪物奖励）
 -> 同一HP死亡/生成器/事件来源，精确完成者owner，TaskOnly=true
 -> Game跳过普通奖励Catalog，只执行任务死亡、任务掉落与内存目标刷新
 -> 原共同完成、资产/任务保存前缀
 -> 公共库存S17962/S52719与任务PMS发布
```

采集自然来源无普通掉落、经验结算，保留精确killer lease及其Enchant事实，不套用普通怪物首击归属。
保留来源单号、owner sequence、有界保留、ACK和原共同完成规则；不会绕过死亡准入，也不伪造HP或完成包。
普通怪物仍要求完整普通奖励定义；同一因果批先全部资格检查再抽奖的约束不变。
新增类别登记只在场景构建/明确动态生成时完成，不在每次采集读静态库或PG，不增加轮询。

## 最小验证

新增`MapGatheringNaturalTests`，入口`server:quest:gather:repro`。本次实际只跑两个直接相关组：

- 真实`MapRuntime.PrepareActor`安装的自然来源/死亡准入，当前S002全部36个合格placement乘两种技能62033/62034，
  **72个案例通过**。测试世界手动推进Map scheduled frame，验证到期前无死亡、到期只完成一次、
  精确owner/lease、TaskOnly无普通掉落、有界来源确认移除及生成器重生。
- 其中5个40334 placement乘两种技能的**10个案例**，使用当前3238作为通用消费者夹具，
  保留羚羊血2瓶，真实采集死亡输入`PlanOwnedDeathsMemory`，验证蘑菇30299自动入包、Ready、
  正确PMS、独立S52719槽位数量1通知，以及重放不再给物/改任务，角色经验保持原值。
- 既有`Map canonical reward qualification and entry isolation`通过：当前map3有50个合格普通来源和1个缺口，
  不完整普通奖励仍在HP变化前拒绝，独立合格来源可正常死亡。未把普通怪物资料缺失改成零奖励成功。

第一个新组夹具起初把一个生成器当成一个actor而失败，随后重生断言把零秒重生已生成的新actor纳入基线而失败；
已按真实多actor和独立cleanup frame修正夹具，没有为测试改变生产生成器算法。
原失败输出保留在`quest-gather-natural-repro.log`、`quest-gather-natural-repro-family.log`、
`quest-gather-natural-repro-family-final.log`、`quest-gather-natural-repro-generator.log`。
通过输出是`work/logs/20261016/quest-gather-natural-repro-family-pass.log`；普通来源组通过见`quest-gather-natural-repro.log`。

测试源码必要增量编译、完整五宿主增量依赖图构建均0警告/0错误；7个生产修改文件reuse通过。
记录为`quest-gather-natural-build.log`、`quest-gather-natural-fleet-build.log`、`quest-gather-natural-reuse.log`。
没有全量回归、压力测试、数据库迁移或修改用户角色191。此处是实际Map入口与内存任务消费者的最小复现，
不是跨进程五服务采集联测，更不是实际客户端UI/弯腰动作验收。

## 构建、发布与剩余边界

最新完整构建已准备，尚未授权/执行本批运行更新；当前运行版仍是上一批追踪通知版本。
本批构建SHA256：Core `ac7ad4983d572b53144e96b2ede6850440f17823fafef152d6d76f142a4b897e`，
Game `1fdf417a3d0c11701aff1053c8b655eb576869ab4eae20b1c92782a5149e2fc0`，
Map `6e255038f16ac6adaf5d0d7d1e61cc6b9fa171f1b881214abf06a598fbc37361`。
摘要为`work/logs/20261016/quest-gather-natural-build-hashes.json`。

按AGENTS及服务端部署约定，运行更新需用户明确授权，不能把上一批已执行完成的“现在更新”重复用于本批。
更新后真实采集开始/进度条/弯腰/结束解除、连续点位、跨进程共同完成及重登保存待验。
背包满转地面后的手动拾取分支服务器任务刷新仍是已记录的另一个缺口，本批未覆盖该分支；
不能把自动入包案例扩称所有任务物品路径完成。

正文/status更新前快照：`docs/history/snapshots/20261016/quest-gather-natural-admission/`。
