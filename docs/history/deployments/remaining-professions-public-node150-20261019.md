# 余下十一职业 node150 公共修复运行更新

2026-10-19 14:52（Asia/Shanghai），总负责人完成production150一次必要增量构建、公共开发态直接停止、完整复制和五服务启动核对。production150用时32.86秒、0警告/0错误；9个选中server文件的复用检查（含当前规范database）PASS，定向diff仅CRLF归一化提示。harness151必要构建23.89秒、0警告/0错误。没有执行PG迁移或全量测试。

本报告只读已保存manifest/log及实际发布snapshot文件，没有新增构建、测试/native、业务PG、健康查询或服务操作。Ready证明发布时连接与服务资格，不代替陷阱、星天球寿命、火炮召唤、实际配装、源神/Boss或整场景稳定性验收。152及153后续真实批次不属于本部署报告。

## 本节点源码及产物身份

production150固定为**173项目标源、9selected、196产物**。源码唯一身份为`work/tmp/remaining-professions-production150-source-files.json`，该清单SHA-256为`6c71284ebc4cd2299bde80da571327f3489965f28d56c9e5bc2d971ba16a7303`；不能用稍后工作树替换它。相对[130的170源](remaining-professions-public-node130-20261019.md)，并集新增3个路径，不据此统计本批新建文件数。

| 本次选中公共功能区 | 文件数 | 部署边界 |
| --- | ---: | --- |
| [实际陷阱反向子根退休](../../findings/remaining-owned-trap-retirement-137-20261019.md) | 5 | 真实7001出生根实例/direct调用来源、同trap incarnation和lifetime-owner proof；原RetireOwnedSummon出口；旧137失败不回填 |
| [完整自体清理中继图](../../findings/remaining-inherited-cleanup-relay-starball-135-136-20261019.md) | 1 | 只扩充-3准确依赖的完整移除图资格，原clock/End及实例依赖出口不改；135/136失败不回填 |
| [普通单召唤与完整重复选择族](../../findings/remaining-owned-single-selection-134-20261019.md) | 3 | 可用7016不自动成为单召唤强制前置；完整重复同组族仍需真实distinct选择；原134失败不回填 |

本报告于`2026-10-19T06:54:11.526485Z`只读核当前工作树时，173清单中171项仍一致；`SceneMonsterSkillProfile.cs`和`ClientMonsterSkillCatalog.cs`已有后续未编译改动。它们是inventory后续无hit时序候选的源码范围，不能混成150已编译/已部署能力；150以固定清单及产物为准。没有为消除漂移覆盖或回退有效源码。

196项固定build产物均已完整复制到新snapshot。保存的`published-150-all-artifact-hashes.json`为196/196 Match；本报告另逐文件读取实际snapshot并重算196个SHA，均与该发布记录和原固定产物同时一致。47项公共依赖也逐文件核对一致。没有只替换单个DLL或把未编译源码混入snapshot。

harness151冻结16项test源；测试DLL实际SHA与其build proof一致。Core pin为`6822e9c5ad034b3e50ddf220ed5e9fcf0a72fed5bd45c66c4ea5e6389861c421`，与实际引用Core的Archive/Game/Map三份150 snapshot一致。Login/Gateway未引用Core，未虚称五份Core。harness构建不是测试套件或玩法通过。

## 准确公共停止及新运行身份

停止前原件为`work/tmp/remaining-professions-before-development-stop-150.json`。本次公共operation为`6ec64300-abdc-4169-8bdd-b547cd54b35b`；intent原位为`work/runtime/services/.development-stops/6ec64300abdc41698bddb547cd54b35b.json`，requestedUtc=`2026-10-19T06:52:23.3911681+00:00`，intent SHA-256=`2277a770cc9a31524c158be076c98f3f2adeeffcad2eaa0d3105da9dd9179642`。

五条intent的OriginalState PID/instance/deployment/build均与停止前fleet一致；ProcessStartUtcTicks原值保存在intent及本次derived证据中。停止log的原instance/deployment逐条吻合；五项terminationRequested/processExited/drainSkipped/crashRetired均true，safelyStopped均false。历史OriginalDrain只留观察，不能当作本轮正常排空完成。不删除或伪造角色owner、未决根、Committed/Confirmed回执。

| 服务 | 原130 PID/instance | 新150 PID/instance | 新主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 18864 / `4e07091e-4ac4-4901-b7d8-aa5aa353106b` | 11552 / `f37389cb-3d2c-425e-9f3a-067972d23a40` | `511e232c515313be4c0c5b4d7214f68c244fc902eaf0e67076efa20109bac496` |
| Login | 14064 / `b4c884ee-9206-46ed-b23d-30953d9080bd` | 17648 / `129ffe65-9fe6-4d87-baf8-f8e8c27c05c7` | `3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7` |
| Game | 24108 / `2326064c-589b-4fc3-8e18-bff233d17e47` | 6388 / `84ce04d4-ae28-4443-bef7-93da952be6c8` | `cf8a647e597bc839f7276319260b244d3bc3f0ed61b885d3eb139e6ec86f879a` |
| Map | 26556 / `6869ede3-4825-4e81-8eeb-863262c28c3b` | 19076 / `d607d503-8024-463d-8d2d-89f1227b0b55` | `f6008713fb0ca060c616abcbfe6f7d2babf2ea2e1660ee9d406f0004bed718af` |
| Gateway | 21540 / `15097fc1-e3ee-4229-b5f4-7a0e139d4f1b` | 24356 / `1da6025d-5666-4ca7-931e-5de3293e31b5` | `fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe` |

发布保存的五服务running/ready/authenticated均true，Queue Pending/UnresolvedOperations/RetainedBytes均0；6545/6546/6547/6548全部Listening且属于准确新Gateway PID24356。新Map日志为`work/logs/20261019/services/map/d607d5038024463d8d2d89f1227b0b55/stdout.log`。这是发布时保存的事实，不推断后续每个时间点或整场景没有fault。

## 原件与验收边界

原件均留`work/tmp/`：`remaining-professions-production-build-150.log`、`production150-{source-files,fixed-artifacts,build-proof}.json`、`remaining-public-mechanisms-{selected,reuse,diff}-150.*`、`remaining-professions-harness151-{source-files,build-proof}.json`、`remaining-professions-test-harness-build-151.log`、`remaining-professions-before-development-stop-150.json`、`development-stop-150.log`、`published-150-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes,all-artifact-hashes}.json`。省略处仍有`remaining-professions-`前缀；公共部署脚本为`work/tmp/deploy-remaining-production150.ps1`。逐项原件SHA、实际196/47重算、准确旧身份/启动ticks和后续源码漂移保存在`work/tmp/remaining-professions-node150-deployment-derived.json`。

本次保留真实账号、角色、库存、进度和业务回执；没有PG迁移、全量测试、新夹具或删除收尾。仅归档部署与category入口，未编辑status/combat/goal/validation README。trap152、Cannon52882的153及其他后续native仍须按实际输入、来源、HP/状态、退场和Confirmed逐批审计；原137、135/136、134失败与39000缺hit动作边界继续保留，不因本次部署升级为通过。三队真实PlanId配装、源神独立贡献、机制Boss及整体稳定性也未由本报告验收。
