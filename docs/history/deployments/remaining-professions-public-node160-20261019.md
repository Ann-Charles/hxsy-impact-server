# 余下十一职业 node160 公共修复运行更新

2026-10-19 15:05（Asia/Shanghai），总负责人完成production160一次必要增量构建、公共开发态直接停止、完整复制和五服务启动核对。构建32.08秒、0警告/0错误；5个选中server文件的复用检查（含当前规范database）PASS，定向diff通过。harness161必要构建24.10秒、0警告/0错误；本次没有执行PG迁移或全量测试。

本报告只读保存的manifest/log和实际发布snapshot，没有新增构建、测试/native、业务PG、健康查询或服务操作。发布Ready、编译和产物一致性不代替162陷阱、163召唤AI或其他职业/源神/Boss及整场景稳定性验收；后续真实批次另按原件记录，不预写通过。

## 冻结源码、公共改动和完整产物

本节点以`work/tmp/remaining-professions-production160-source-files.json`固定**174目标源、5selected、196产物**。相对[150](remaining-professions-public-node150-20261019.md)的173项并集新增`CandidateOwnedProjectileEndTiming.cs`；150后未编译的时序候选在本节点才纳入构建。于`2026-10-19T07:07:03.244765Z`只读核174项源码，全部与160冻结SHA一致；不把该时点结论延伸到未来源码。

| 选中公共功能区 | 文件数 | 本节点准确范围 |
| --- | ---: | --- |
| [152陷阱出生模板proof修正](../../findings/remaining-owned-trap-template-proof-152-20261019.md) | 2 | category6/interaction4从准确出生definition读取；保留真实owner/runtime/实例/寿命/预约门，拆分精确拒绝诊断 |
| [owned无hit动作End候选](../../findings/remaining-owned-projectile-end-candidate-20261019.md) | 3 | 完整interaction4/kind6/target4/shape8、完整start/end-only Motion和正视觉speed资格；在原End做一次本地结算，保留原资源/动作；没有伪造Motion hit key，也不宣称投射旅行/碰撞已实现 |

152在node150仍是失败：51904输入接纳、真实出生Buff后，51212周期子图反复被聚合proof门拒绝，敌方HP差0，直至父300t自然撤销；释放2971 epoch9/v178 Confirmed/ownerAbsent。160修的是静态可确定的类别来源错误：普通`CombatClassification`只为interaction5创建，实际trap为interaction4。旧聚合日志不能排除其他secondary缺口，新精确诊断与实际复测必须继续核；不能因本次部署回填152或137。

保存的196项all-artifact记录全部Match；本报告另逐文件读取实际snapshot，196个SHA同时匹配原固定build产物与发布记录。47项公共依赖实际文件也全部一致，五个主DLL实际SHA匹配fleet。没有只更新单个DLL或混用旧snapshot。

harness161冻结16项test源，测试DLL实际SHA与build proof一致；Core pin=`69c4fe5d4598f290bf1f0c4180fcaad019f43c71faa0033fbb338c1a1bc63556`，匹配Archive/Game/Map三个实际Core消费者的160 snapshot。Login/Gateway无Core引用。构建成功不表示测试执行或玩法通过。

## 准确公共停止和新运行身份

停止前保存`work/tmp/remaining-professions-before-development-stop-160.json`。公共operation=`7dba16d4-c3e2-4d19-937f-2630c0d9a55f`，intent原位为`work/runtime/services/.development-stops/7dba16d4c3e24d19937f2630c0d9a55f.json`；requestedUtc=`2026-10-19T07:05:20.9368619+00:00`，intent SHA-256=`896994329c5e25c38ebb6fed22f4a5e6db5517ab913ccc53f3a1035f7fa5072b`。

五条OriginalState PID/instance/deployment/build逐项吻合旧150 fleet；准确ProcessStartUtcTicks保留在intent及本次derived证据。停止log的原instance/deployment也逐项一致。五服务terminationRequested/processExited/drainSkipped/crashRetired均true，safelyStopped均false；不以历史OriginalDrain宣称本次正常排空，不删除owner、未决根或持久业务回执。

| 服务 | 原150 PID/instance | 新160 PID/instance | 新主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 11552 / `f37389cb-3d2c-425e-9f3a-067972d23a40` | 16208 / `1004b074-86d4-47c5-ac07-f2587efa8c66` | `33e812009a5a32cf5f7d2860d725d004e4e3098cc014ebfef7539f457beac381` |
| Login | 17648 / `129ffe65-9fe6-4d87-baf8-f8e8c27c05c7` | 23428 / `73c2c04e-2432-4ae5-8e33-a9bef18f9f8b` | `3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7` |
| Game | 6388 / `84ce04d4-ae28-4443-bef7-93da952be6c8` | 27840 / `98141556-4f03-486a-85fb-5a75188ad4e9` | `71e8707737ba879db973cf45c0bc1992172ec2e1b3abd7fc690a0780c7336435` |
| Map | 19076 / `d607d503-8024-463d-8d2d-89f1227b0b55` | 26560 / `7e9cd104-2484-4557-8978-6cc73d10f73f` | `0d27aab1754cd38a9c1676d7734ddb6ce2711578ce3def68b2c991386276976d` |
| Gateway | 24356 / `1da6025d-5666-4ca7-931e-5de3293e31b5` | 21304 / `eac8817b-7d4f-4b2f-8917-95ab1fe2fcab` | `fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe` |

发布保存的五服务running/ready/authenticated均true；Queue Pending/UnresolvedOperations/RetainedBytes均0。6545/6546/6547/6548全部Listening且属于新Gateway PID21304。新Map原日志为`work/logs/20261019/services/map/7e9cd1042484455789786cc73d10f73f/stdout.log`。只证明发布时事实，不宣称后来场景没有fault。

## 原件与验收边界

原件均保留`work/tmp/`：`remaining-professions-production-build-160.log`、`production160-{source-files,fixed-artifacts,build-proof}.json`、`remaining-public-mechanisms-{selected,reuse,diff}-160.*`、`remaining-professions-harness161-{source-files,build-proof}.json`、`remaining-professions-test-harness-build-161.log`、`remaining-professions-before-development-stop-160.json`、`development-stop-160.log`、`published-160-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes,all-artifact-hashes}.json`；省略处仍有`remaining-professions-`前缀。公共部署脚本为`work/tmp/deploy-remaining-production160.ps1`。准确原件SHA、174源码/196产物/47依赖、旧PID/instance/启动ticks及harness pin重算保存在`work/tmp/remaining-professions-node160-deployment-derived.json`。

真实账号、角色、库存、进度及业务回执保留；无PG迁移、全量测试、新夹具或删除收尾。162/163真实结果另审；152/137拒绝和此前39000动作缺口保持历史，不由部署升级为通过。三队实际PlanId配装、不同源神贡献、机制Boss及整体稳定性也未由本报告验收。仅新增本部署记录和category入口，未编辑status/combat/goal/validation README。
