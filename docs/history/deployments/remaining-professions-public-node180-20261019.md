# 余下十一职业 node180 准确周期代次运行更新

2026-10-19 15:36（Asia/Shanghai），总负责人完成production180必要增量构建32.14秒、0警告/0错误，以及harness181必要构建23.83秒、0警告/0错误。184目标源、5selected、196完整产物固定于本次manifest；5文件复用检查（含当前规范database）PASS、定向diff通过。随后准确公共开发态直接停止、完整复制和启动五服务。没有PG迁移或全量测试。

本报告仅只读保存的公开manifest/log与实际snapshot，没有另行构建、测试/native、PG、HTTP或服务操作。182实际功能单独验收，不能由本报告的编译、Ready或产物一致性预写通过。

## 准确增量与产物

相对[170](remaining-professions-public-node170-20261019.md)，目标并集新增`CandidateCombatEffectClock.cs`而成为184项。5selected仅是[172首tick失败所需的时钟代次修复](../../findings/remaining-retired-periodic-generation-172-20261019.md)：Clock只读Generation、proposal detached准确clock视图和三条adopt/Abort、Runtime发射及published identity读取、原退休proof双代次核对。原全局迟到/预算/final调度算法未改，没有简单删除ExpiresAt门而放开刷新。

普通迟到会合法移动Deadline/ExpiresAt，准确Clock.Set代次在同一次周期内保持、刷新必换。新门保留finite、GUID、caster、AppliedAt、level、stack及全部来源/owner/native key资格；原expiry留为provenance，既有已提交journal历史发布门未改变。172仍仅一次6291结果，不能回填为完整周期通过。

于`2026-10-19T07:37:20.353359Z`独立读取实际文件，184目标源全部匹配本次冻结SHA；196个实际snapshot同时匹配原固定build产物和发布记录，47项实际依赖及五主DLL全部一致。完整清单、重算SHA和原件SHA位于`work/tmp/remaining-professions-node180-deployment-derived.json`，Issues为空。

harness181固定17项test源；实际test DLL SHA=`9e49ab815e9309ded472e21b3434da464e59e2090b0a3dff76e867fd26a5d04c`，匹配proof。Core pin=`2a185704a8618b05717267251ba51cadfaddbfe539ae73252a79aecf2549622f`，匹配Archive/Game/Map三个实际Core消费者；Login/Gateway无Core引用。没有因本次发布重跑全量测试。

## 准确停止与新身份

停止前保存`work/tmp/remaining-professions-before-development-stop-180.json`。公共operation=`0892bae3-e39e-47f6-aaa5-eac08c0d4806`，intent=`work/runtime/services/.development-stops/0892bae3e39e47f6aaa5eac08c0d4806.json`，requestedUtc=`2026-10-19T07:36:07.1383114+00:00`，SHA-256=`2c120745ec642f9c09c573d83c7ad329cf9ca0c832d61345430f8508721c36b9`。

五条OriginalState PID/instance/deployment/build逐项匹配旧170，真实ProcessStartUtcTicks留于intent/derived。stop结果也吻合原instance/deployment；五服务terminationRequested/processExited/drainSkipped/crashRetired均true，safelyStopped均false。不将历史OriginalDrain当本次正常停服，也不清owner、未决根或持久回执。

| 服务 | 原170 PID/instance | 新180 PID/instance | 新主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 5960 / `2057e1bb-101a-44b0-a9c0-10304d439608` | 27164 / `31aa514a-81af-426e-83c1-8c6c81175fb9` | `ceb045008644653ec52b38e1b1617fcb33a8c5afdb8813e0e633affe746c9240` |
| Login | 1560 / `265df6a8-a776-46b4-a5d2-4898ccda3b5d` | 22156 / `76d5b44e-4bdc-475c-8260-c26d90f82b0a` | `3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7` |
| Game | 28064 / `3575862a-a3b4-4fb5-b6e0-5bf869117c10` | 9180 / `a3eeac51-5ce4-45a3-afa3-e7cdd7c946a2` | `83f53820ed4df04491c48eece62157eea10198f03fb694c2e93efe13239b6d3e` |
| Map | 5792 / `ebb6a503-4ff7-473d-884c-0839e78154d8` | 14772 / `c928100d-144a-4b9d-a18d-ce0798e7c6d3` | `15a646fdff98ec407f6d6b6901ffcf7f9374334e9ebd4c74a30689796103d548` |
| Gateway | 26096 / `5cb25f69-ab7b-4d80-a121-605bdedb192c` | 24228 / `84ccfa90-ccc5-4204-a845-36e5ab563684` | `fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe` |

保存的五服务running/ready/authenticated均true，Queue Pending/UnresolvedOperations/RetainedBytes均0；6545–6548全部Listening且属于新Gateway PID24228。Map原日志为`work/logs/20261019/services/map/c928100d144a4b9da18dce0798e7c6d3/stdout.log`。本报告不把健康或空stderr当全场景稳定性证明。

## 原件与未验边界

原件为`work/tmp/remaining-professions-`下`production180-{source-files,fixed-artifacts,build-proof}.json`、`production-build-180.log`、`harness181-{source-files,build-proof}.json`、`test-harness-build-181.log`、`before-development-stop-180.json`、`development-stop-180.log`及`published-180-{pins,copy,start,verify}.log`和`{fleet,ports,dependency-hashes,all-artifact-hashes}.json`。复用/diff为`remaining-public-mechanisms-{selected,reuse,diff}-180.*`，公共部署脚本`work/tmp/deploy-remaining-production180.ps1`。

真实账号、角色、装备、库存、进度及业务回执保留，没有新夹具或删除收尾。182完整周期、刷新/换源/owner退出、保护者分流、整场景稳定性、三队机制Boss及源神贡献必须按实际批次验收；本次运行更新不替代它们。未编辑四共享当前入口。
