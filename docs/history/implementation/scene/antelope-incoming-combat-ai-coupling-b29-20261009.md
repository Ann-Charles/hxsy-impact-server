# 垂耳羚羊受击资格与巡逻 AI 错误耦合（B29，2026-10-09）

> 2026-10-09 文档校正：SupportsOrdinaryPatrol仅Mode3是复现故障时的源码快照；后续[全模式巡逻](scene-patrol-all-modes-adaptation-20261009.md)已支持mode0..6候选。实际修复仍须将受伤资格与AI执行资格分开，不能靠改路线mode绕过；275演员只对应当时关闭活动配置。

## 已确认

19:19 的角色 1 日志中，目标 `0xC0000082` 的普通攻击及技能 `51501/51502` 都进入服务端，随后以 `biology-combat-inputs-unavailable` 拒绝。通过生产地图编译器重建初始 actor 分配，该 actor 对应 `S002` Biology **client_id=140**，而不是由 actor 低字节猜出的 placement：

| 链路 | 当前规范资料 |
| --- | --- |
| 地图 / 场景 | `2 / S002` |
| 出生点 | Biology client_key=`140`，source_row=`817`，XY=`218.857,350.803` |
| 生物模板 | `C_Biology.ini` client_id=`40325`，source_row=`14680`，垂耳羚羊 |
| 模型 | 原 column 2=`M025020`，picture ID=`25020` |
| 基础受击属性 | Level=`5`，HP=`203`，Defence 候选=`206`，Dodge 候选=`14` |
| 几何 | `BoundInfo.ini` key=`m025020`，source_row=`640`，原 column 8=`0.964151` |
| AI 资料 | `C_Ai.ini` client_id=`2377`，source_row=`845`，Walk=`2`、Run=`8`、Field9=`0` |
| 巡逻 | S002 Patrol client_id=`138`，source_row=`360`，原 column 114=`0` |

受击属性、模板级别、交互 Type=`5`、模型边界、AI 记录均完整。对既有 B28 编译产物调用 `SceneBiologyPlayerCombatProfile.TryCreate` 返回成功；`SceneOrdinaryAiProfileFactory.Create(definition)` 也返回非空。失格只发生于 placement 的巡逻策略：

```text
Patrol138 原 column114=0
  → LocalScenePatrol.ReadRoute: Mode=0，5 个合法路径点
  → SupportsOrdinaryPatrol: false（复现故障时仅允许Mode3；后续实现另见全模式报告）
  → SceneOrdinaryAiProfileFactory.CreateForPlacement: null
  → 旧 ZoneSession 普攻 / 定向技能要求 placement.AiProfile 非空
  → biology-combat-inputs-unavailable
```

`SceneOrdinaryAiProfileFactory.CreateForPlacement` 中“已提供但当前普通巡逻未支持的路径不得静默当成无路径普通 AI”的资格限制，与当前玩家攻击是否拥有受击属性、目标边界属于不同条件。此次拒绝是服务端将这两个条件耦合所致。不能为了放行受击而把 Mode0 直接改成 Mode3，或者编造巡逻行为。

对比同模板的其他出生点，`40325` 有 4 个 Mode3 actor（例如 `C000001E → placement31/patrol4`、`C0000035 → 63/36`、`C0000036 → 64/37`）均能建立 placement AI；唯 `C0000082 → 140/138` 为 Mode0，placement AI 为空。跳跳兔 `40323` 和捣蛋跳跳兔 `40324` 各 4 个对应 actor 也均为 Mode3，受击 profile 和 placement AI 都非空。因此问题不是垂耳羚羊模板整体缺资料，也不是玩家职业分支差异。

## 证据与边界

- 当前 Impact 客户端 `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` SHA-256：`badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1`。
- C_Biology SHA-256：`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`；C_Ai：`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。
- S002 SHA-256：`7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`；BoundInfo：`de22c2a1e9cab8e05c2b8b5673e92a2995e6d31ee0447ac6abbc7b68e2088a20`。
- 诊断使用之前已编译的生产 `Impact.Server.dll`，SHA-256=`11267e239f1d846a7a0e8a392bea2e7de850f2d097eca7c62ddcf20517bf54f6`，通过 binary reference 避免把本轮并行修改误当成故障发生时的代码。编译产物原路径和比对记录保存在 `audit-identity-and-comparison.json`。
- 原日志：`work/logs/20261009/local-server-183527-727.out.log`。只保存角色 1 的 19:19 C82 相关行，未混入后续角色 2 的行为。
- 原始审计：`work/exports/18.0.1.58_21b311448cd9/antelope-combat-b29-20261009/runtime-actor-source-audit.json`；日志摘录及二进制/资料身份比对位于同目录。
- 重建保持当前已关闭活动策略（SHA-256=`f5eebf8bdb780ddf5f9c7c27ab9ebf0ab0e4b9b046bfe28009ca5644668efec0`），产生与启动日志一致的 `275` actors。未读取运行进程内存，也未抓取该 actor 的实机出生包；actor 与 placement 映射是生产分配器的只读重建证据。实机攻击效果仍由宿主修复和后续验证确认。

本轮没有使用新的 IDA 查询，也没有推导新的当前协议字段。Defence、Dodge、Walk/Run、边界半径等业务解释沿用已记录的 V15 候选映射；这里确认的是当前资料、资格判断与拒绝路径。

## 修复后编译产物审计

宿主及战斗 agent 为受击 profile 和 runtime placement 增加独立 `BodyRadius`，Session 的普攻及定向技能改用受击 profile 的边界；普通 AI 的原巡逻资格保持独立。使用新常规编译产物 `work/build/Impact.Server/bin/Debug/net8.0/Impact.Server.dll`（SHA-256=`c3057c97c9ec41bf581a278d0d2945c7ba97d0ec22e661d2c1c8832f3fbd155d`）重跑只读资料审计：

- 初始 actor 数仍为 `275`，`C0000082 → placement140 → biology40325` 未变化。
- 编译出的真实 `LocalScenePlacement.BodyRadius=0.964151`，`AiProfile=null`，`AutomaticCombatProfile=null`；受击 profile 的 `BodyRadius` 同样为 `0.964151`。取得 placement 使用的是审计世界中注册的临时玩家 lease，没有修改运行服务或持久化库。
- `Type5 + 受击 profile 合格 + radius 合格 + placement AI 为空` 共 **11 个源出生点、4 个模板**。当前活动关闭策略下已出生 **2 个点、2 个 actor**，另外 9 个活动点仍未出生；这里的 11 不是当前运行演员数，也不表示活动已开放。

| 资格完整但 AI 为空的来源 | 点位数量 | 当前已出生 | 巡逻模式 |
| --- | --- | --- | --- |
| `40325` 垂耳羚羊，placement140 | 1 | C0000082 | 0 |
| `41071` 跳跳兔老大，placement200 | 1 | C00000B8 | 0 |
| `12911` 圣诞小偷，placement352/353/354 | 3 | 0 | 2 |
| `13021` 新春锅炉，placement361/363/365/367/369/371 | 6 | 0 | 1/2/4 |

新输出保存在同目录 `runtime-actor-source-audit-after.json`，没有覆盖修复前审计（原 SHA-256=`690863dc8d4a084d8e812e629f10f6e5f6e44128e085f8c6b5caf76b1248a972`）。此验证闭合资料、分配、profile 与 runtime placement 的边界字段；不代替真实 TCP 攻击链和客户端动画验证。
