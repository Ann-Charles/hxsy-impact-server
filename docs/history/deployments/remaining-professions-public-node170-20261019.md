# 余下十一职业 node170 公共修复运行更新

2026-10-19 15:27（Asia/Shanghai），总负责人完成production170必要增量构建、公共开发态直接停止、完整复制与五服务发布核对。production170耗时33.20秒、0警告/0错误；harness171耗时24.82秒、0警告/0错误。冻结范围为183目标源、17selected、196完整产物，17个选中文件复用检查（含当前规范database）PASS、定向diff通过。没有PG迁移或全量测试。

本报告只读保存的公开manifest/log和实际发布snapshot，没有新增构建、测试/native、PG、HTTP或服务操作。发布Ready、编译及哈希一致性不代替172、173/174、三队Boss或整场景稳定性。后续实际批次按独立原件记录。

## 冻结源码与实际文件

本节点相对[160](remaining-professions-public-node160-20261019.md)的174项目标并集增加9项，均为本目标的公共功能区，并非全仓库完整源码清单。17selected包括14项准确退休owned来源的有限负向周期/来源快照/原HP与发布链，以及3项NPC召唤队列先排出已到期项再补充的公共修改；完整路径与SHA固定于`work/tmp/remaining-professions-production170-source-files.json`及`remaining-public-mechanisms-selected-170.json`。

退休来源接线保留原trap incarnation、原owner lease、准确recipient实例与原native source key，源属性使用真实捕获时刻，不伪造live actor；原Once/Start只执行一次，周期走原公共HP/盾/分流与C_Enchant出口。它是当前原图支持的本地候选，部署不是完整效果验收。[162原零伤害](../validation/remaining-frost-trap-retirement-162-20261019.md)不回填；[172实际首tick报告](../validation/remaining-frost-trap-residual-172-20261019.md)另列后续周期缺口。

于`2026-10-19T07:29:48.070944Z`只读重算，183目标源全部匹配170冻结SHA；实际snapshot的196个文件同时匹配原固定构建和published all-artifact记录，47项实际依赖全部匹配，五主DLL也匹配fleet。该结论只覆盖上述时点；172发现后新增的clock generation修复是后续源码，不能混入170或宣称没有后续漂移。

harness171固定17项test源；实际test DLL匹配proof，SHA-256=`75d456ad26d025cbf5e91f08651a665ab49eeab376f573f6a7f965d0dfc00874`。Core pin=`0d4ca335b0b279ab5c9dbe740b7ba6a720009aaf3855f86ac70f6415cf0acee4`，匹配Archive/Game/Map三个实际Core消费者。Login/Gateway没有该引用。构建成功不表示测试执行。

## 准确停止与发布身份

停止前保留`work/tmp/remaining-professions-before-development-stop-170.json`。公共operation=`dba0d569-a3da-4676-9466-f5966eb1f5a0`；原intent为`work/runtime/services/.development-stops/dba0d569a3da46769466f5966eb1f5a0.json`，requestedUtc=`2026-10-19T07:27:11.1249643+00:00`，SHA-256=`8f95e884ae6124c8b1309419f52fbbe63f06d06dda597ca21c9279eb676c0a55`。

五条OriginalState的PID/instance/deployment/build逐项匹配旧160 fleet；真实启动ticks保留于intent及本报告derived。公共stop结果的原instance/deployment也一致，五服务terminationRequested/processExited/drainSkipped/crashRetired均true，safelyStopped均false。不以历史OriginalDrain宣称本次正常排空，不清owner、未决根或持久业务回执。

| 服务 | 原160 PID/instance | 新170 PID/instance | 新主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 16208 / `1004b074-86d4-47c5-ac07-f2587efa8c66` | 5960 / `2057e1bb-101a-44b0-a9c0-10304d439608` | `286bdc7eda4a4a4742eaec124662c98db495034c05a4107d00fe9d624f1a1854` |
| Login | 23428 / `73c2c04e-2432-4ae5-8e33-a9bef18f9f8b` | 1560 / `265df6a8-a776-46b4-a5d2-4898ccda3b5d` | `3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7` |
| Game | 27840 / `98141556-4f03-486a-85fb-5a75188ad4e9` | 28064 / `3575862a-a3b4-4fb5-b6e0-5bf869117c10` | `a700dbe68a452d7c4a42d3c413633df550b8bd4f28933cde6cb437687df3d834` |
| Map | 26560 / `7e9cd104-2484-4557-8978-6cc73d10f73f` | 5792 / `ebb6a503-4ff7-473d-884c-0839e78154d8` | `d834dc0922b74221666cc4c322439fe2879cc1f1cf81bd03a18534938c7b1cac` |
| Gateway | 21304 / `eac8817b-7d4f-4b2f-8917-95ab1fe2fcab` | 26096 / `5cb25f69-ab7b-4d80-a121-605bdedb192c` | `fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe` |

发布保存的五服务running/ready/authenticated均true；Queue Pending/UnresolvedOperations/RetainedBytes均0。四个6545–6548端口全部Listening且归新Gateway PID26096。新Map原日志为`work/logs/20261019/services/map/ebb6a5034ff7473d884c0839e78154d8/stdout.log`。本报告没有由空stderr或健康状态推断整个场景无运行故障。

## 原件与边界

原件保留`work/tmp/remaining-professions-`下的`production170-{source-files,fixed-artifacts,build-proof}.json`、`production-build-170.log`、`harness171-{source-files,build-proof}.json`、`test-harness-build-171.log`、`before-development-stop-170.json`、`development-stop-170.log`和`published-170-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes,all-artifact-hashes}.json`。公共部署脚本为`work/tmp/deploy-remaining-production170.ps1`；复用/diff原件为`remaining-public-mechanisms-{selected,reuse,diff}-170.*`。

准确原件SHA、183源码重算、196实际snapshot文件、47依赖、原PID/instance/启动ticks和harness pin保存在`work/tmp/remaining-professions-node170-deployment-derived.json`，审计Issues为空。真实账号、角色、库存、装备、进度及业务回执保留；没有新夹具或删除收尾。三队装备、源神实际贡献、机制Boss与完整职业验收均独立于本次运行更新。
