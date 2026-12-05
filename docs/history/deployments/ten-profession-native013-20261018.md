# 条件一次HP投影第十三发布（2026-10-18）

C12反射专项002的51404真实接纳，并有准确source2962/effect51370反伤335与BossHP-335闭合；随后普通26秒carrier与0.1秒事件投影的同native身份碰撞使observer退出，完整三段及原carrier自然Remove未验收。原结果、两人Confirmed和Boss归巢另分账，见[C12原帧独审](../validation/shield-reflection-cut12-002-independent-audit-20261018.md)。本次修复展示能力并正常发布，不把原专项改成通过，也不抹去实际335。

## 公共修复和必要检查

唯一新增生产改动为[条件纯一次HP事件展示资格](../implementation/combat/conditional-once-hp-event-presentation-cut13-20261018.md)：完整无持有状态的有限Once-HP包装可有已编译纯条件，补严格typed MaxHP即时恢复形状；普通carrier、运行实例/条件/概率/CD、共同HP、源key/MultipleSources和原碰撞护栏均保持。未知、周期、属性、控制及其它副作用包装不能借该类能力省略native view。C12 source/factory资格、实际Siphon方向和公共HP诊断不变。

`CombatBuffPresentationPolicy.cs` SHA256 `46450BD65232692F3EAEA5B6650102DB0D49307943798DE1321EDA691A6271B1`；该1个生产文件reuse通过。总负责人一次必要生产增量构建0警告/0错误、6.71秒，完整47输出及当前10源码文件清单在 `work/tmp/ten-profession-native013-{build-fixed,source-cut}.json`；Core SHA256 `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`。

必要tests011构建0/0、6.12秒，冻结目录 `work/build/ten-profession-cut13-wire011`；Tests SHA256 `155C4CF5F3B9EE50D7811DC94E4DEA84585A92E55F8BA17156941766F2222FCB`，Core同生产，清单 `work/tmp/ten-profession-cut13-wire011-checkpoint.json`。仅新增定向 `--combat-buff-immediate-health-presentation-repro` 实际exit0，原件 `work/tmp/combat-buff-immediate-cut13-wire011-repro.log` SHA256 `2F553E79776253448E41887E328768375638239E26DAC17F11D3D342120C6875`。日志先输出刻意负例的collision，再输出PASS；这是纯Catalog/实例值/codec验证，不能当作live再次碰撞或实战通过。

回归核原两view仍被护栏在revision前拒绝；经完整能力过滤后只发一次carrier Add，包装期限不撤/不续carrier，carrier自己的到期Remove保留；未知、威胁、控制、周期、属性、错误形状/寿命/pin负例保持。没有Scene/runtime owner/账号或数据库夹具。C12两项必要repro相关源码与机制未变，直接复用[原C12通过记录](ten-profession-native012-20261018.md)，没有为本次发布重复运行。

## 正常发布与固定身份

总负责人执行 `work/tmp/ten-profession-native013-deploy.ps1` 正常退出0，按固定产物核对→正常排空停止→停止后RefreshBuildPins→完整构建与依赖复制→启动→端口/认证健康核对。C12五原进程全部stopped=true/forced=false，原根各UnresolvedOperations0，Archive最后正常停止；配置保留原keys和PG目标。角色/源神、库存、Road和业务数据保留，没有DDL、PG备份、owner强清或伪回执，没有全量测试。

| 服务 | PID | 实例 | 主DLL SHA256 |
| --- | --- | --- | --- |
| Archive | 35368 | afa29c92-562c-4b5d-8218-28a8840e9674 | 4f3910c328b75d909e345d2d1b159220d54a2f8f8633f7e4a847d3bc2f5d33d5 |
| Login | 30248 | ec851a2a-be13-47b1-9ae4-76b04d0e343e | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 44384 | e7a9fa39-7346-4265-945b-8b74f56906f7 | de5023e9a75ad65c753d0b163ef58d1eff5e11c678f5353734d44e4e7d4d3c62 |
| Map | 41812 | f961ed23-137b-4b70-8231-628030d42dfe | 642c757587b1c9171e699133c046fe7f5499dfe2230ae405a0b2f940bf6e2710 |
| Gateway | 34956 | 15deb295-192e-4986-a95d-25fe4689c031 | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

原件 `work/tmp/ten-profession-native013-deployed-{fleet,dependency-hashes,ports}.json`与verify确认五实例running/Ready/authenticated、47项依赖全部Match、6545–6548均由新Gateway34956监听、全部UnresolvedOperations0。Archive Pending1，其余0，不写成全部Pending0。新Map原件路径为 `work/logs/20261017/services/map/f961ed23137b4b708231628030d42dfe/{stdout,stderr}.log`。固定部署快照仅证明发布时状态，不能替代后续战斗窗口的双日志故障检查。

## 实际验收边界

C13源码、必要构建、纯展示单repro及正常发布通过。真实Reflection cut13-001由总负责人独占执行，本文不提前登记其结果；准确carrier/本人伤害与反射BossHP、自然Remove及到期后停止、无observer/clock故障和完整释放均须按新原件另验。C10 B2来源故障同序列复测、实际Boss Siphon及零故障重复稳定性仍待；C11未发布、旧C12失败与各次原件保留，不宣布整目标、全部职业或十宠三十招通过。
