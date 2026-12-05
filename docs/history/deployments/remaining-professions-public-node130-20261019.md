# 余下十一职业 node130 公共修复运行更新

2026-10-19 14:19（Asia/Shanghai），总负责人完成production130一次必要增量构建、公共开发态直接停止、完整复制和五服务启动核对。构建31.44秒、0警告/0错误；19个选中server文件的复用检查（含当前规范database）PASS，定向diff只有CRLF归一化提示。没有因发布执行全量测试或PG迁移。

本报告仅只读已保存manifest/log、170项冻结源码和发布snapshot文件，未再次构建、测试/native、查询业务PG、健康轮询或启停服务。发布Ready不是职业、实际配装、源神/Boss或整场景稳定性验收。node100/harness120的[121三目标太刀](../validation/remaining-tachi-stagger-three-targets-121-20261019.md)发生在停止前，与本次130新修分开。

## 源码和完整产物

实际`remaining-professions-production130-source-files.json`和`production130-build-proof.json`均为**170源、19selected、196产物**，替代早期协作消息中未最终核对的168计数。相对100的163冻结项并集增加7个路径；其中AreaPolicy和SharedScenePlayerOrbitSkills是既有文件新纳本目标freeze，不能说本轮新建7个文件。170项只读重算全部一致，不以冻结数当玩法覆盖率。

19项选中范围涵盖当前命中目标typed空间锚点、普通区域根和位移/环绕消费者，完整自体附加属性受体及来源中性资格，以及无投射shape9动作链的typed调度。共享文件的不同功能区已聚合冻结，未覆盖其他有效改动。无投射链仍为[明确本地候选](../../findings/remaining-dragon-staff-chain-action-boundary-109-20261019.md)，保留原视觉speed为空，未填常量速度；双枪原53第三段1的[锚点原边界](../../findings/remaining-native-target-count-and-anchor-boundaries-20261019.md)及原109/110拒绝不回填。

完整196个build产物先固定，再公共deploy复制完整依赖。保存的196项snapshot比较全部Match；本报告另只读重算196个实际snapshot文件及五个主DLL，也全部匹配。47项公共依赖校验全Match。没有只替换一个DLL或因依赖相同混用旧instance。

harness120此前必要构建22.64秒/0警告错误、16项test源冻结，供121实打使用；本次另有harness131必要构建日志23.26秒/0警告错误。两者均不是全量测试通过，也不把131构建当作130后新native验收。

## 准确公共停止与新身份

停止前保存`work/tmp/remaining-professions-before-development-stop-130.json`。旧100实例PID/identity与公共intent的OriginalState逐项一致；intent保存准确ProcessStartUtcTicks。太刀121原公开release为2975 epoch12/v195、Confirmed=true/ownerAbsent；没有fresh PG核查或凭fleet空队列补造角色回执。

公共operation为`35cbd5f7-98a4-48d6-b7fb-42a7af6644f6`，intent为`work/runtime/services/.development-stops/35cbd5f798a448d6b7fb42a7af6644f6.json`，requestedUtc=`2026-10-19T06:19:31.8948602+00:00`。五条真实停止结果均terminationRequested/processExited/drainSkipped/crashRetired=true，safelyStopped=false。保留历史drain观察，不将旧Complete当本轮正常排空，不清业务owner/未决根/回执。

| 服务 | 原PID/instance | 新PID/instance | 新主DLL SHA-256 |
| --- | --- | --- | --- |
| Archive | 25596 / `ced70cfc-2d29-43a7-8dd0-743c31b2925e` | 18864 / `4e07091e-4ac4-4901-b7d8-aa5aa353106b` | `df2233ef7a69ad9b4945d90f899538b86f47726ee307fd45c8a5c1865d5e556b` |
| Login | 17580 / `e3921a05-3a45-4b57-9608-4fb2c5aaeb1d` | 14064 / `b4c884ee-9206-46ed-b23d-30953d9080bd` | `3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7` |
| Game | 21824 / `d8eff09f-0ecd-42d0-8bb2-f55d7993bfde` | 24108 / `2326064c-589b-4fc3-8e18-bff233d17e47` | `cea38505becab357f4faff6a014675d1f0d2152fd12a911051848ba6c61c1a99` |
| Map | 9740 / `24a84172-ba43-4ac3-a8a0-97f74aed7e4d` | 26556 / `6869ede3-4825-4e81-8eeb-863262c28c3b` | `4c4c1ae75f17e79950b73c075dce9244610644f9641b808ebba632bbd81023e4` |
| Gateway | 10408 / `13f73145-19a4-4c68-a39d-c5ef20b3bd30` | 21540 / `15097fc1-e3ee-4229-b5f4-7a0e139d4f1b` | `fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe` |

发布保存的fleet/verify五服务running/ready/authenticated均true，Queue Pending/UnresolvedOperations/RetainedBytes全0；6545/6546/6547/6548均由准确新Gateway PID21540监听。新Map日志为`work/logs/20261019/services/map/6869ede348254e818eeb863262c28c3b/stdout.log`。这是发布时保存的事实，不推断以后每刻状态。

## 原件和未验

原件均留`work/tmp/`：`remaining-professions-production-build-130.log`、`production130-{source-files,fixed-artifacts,build-proof}.json`、`remaining-public-mechanisms-{selected,reuse,diff}-130.*`、`remaining-professions-before-development-stop-130.json`、`development-stop-130.log`、`published-130-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes,all-artifact-hashes}.json`（省略处仍有`remaining-professions-`前缀）。只读派生核对和准确原件SHA保存在`work/tmp/remaining-professions-node130-deployment-derived.json`。

本次不回填109的51552/51565、110的52881/52882或005/007的51910原失败。它们的130后真实新批、职业资源/左右/Road效果、三队实际PlanId配装、原绑定源神独立贡献、至少18场机制Boss和背景NPC稳定性继续分别验收。真实账号/角色/库存/拥有与进度保留；无PG迁移、无全量测试、无新夹具或删除收尾。仅新增本部署历史与category入口，未编辑status/combat/goal/validation README。
