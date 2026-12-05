# 余下十一职业公共机制 node100 必要运行更新

2026-10-19 13:47（Asia/Shanghai），总负责人完成production100必要增量构建、开发态公共直接停服、完整复制和五服务启动核对。production100实际31.54秒、0警告/0错误；harness101以no-project-refs复用已固定生产依赖构建，实际23.46秒、0警告/0错误。没有因部署运行全量测试，未执行PG迁移。

本文只读核保存的构建、公共停止和发布原件，重算五个准确snapshot主DLL及163项目标源码哈希；未重新构建、运行测试/native、操作PG、健康轮询或启停服务。正在进行的102功能验证不在本报告内，发布Ready不替代技能、源神、队伍/Boss或整场景稳定性验收。

## 源码冻结与原失败

最初Git-wide source inventory遇到目标冻结集之外的既有tracked删除，**尚未调用build**，也没有删除/改源或部署。原说明保留`work/tmp/remaining-production100-source-inventory-initial-failure.txt`；随后改用070b已冻结160项与本批11项修复并集，不能将既有删除扩入本目标或恢复无关源码。

最终163项目标server源freeze完整包含070b160项，新增`CandidateDamageOnceCapabilities.cs`、`CandidateLinkedImpactProjectile.cs`、`SharedScenePlayerImpactProjectiles.cs`三项。其余原集合在11项选中范围外与070b哈希一致；本次只读重算163项亦无漂移。冻结计数是源码分母，不是玩法覆盖率。精确列表分别保留`remaining-professions-production100-source-files.json`与`remaining-public-mechanisms-selected-100.json`（均在`work/tmp/`）。

11个修改生产文件的`server:reuse:check --database work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`实际PASS，semantic fields checked=True；定向diff检查PASS，CRLF归一化提示保留原日志，不写成编译警告。production100完整196产物冻结在`work/tmp/remaining-professions-production100-fixed-artifacts.json`。harness101的14项驱动/入口源另冻结在`work/tmp/remaining-professions-harness101-source-files.json`，不是服务端新增14项。

本批公共改动包括当前DamageOnce资格/提案边界、普通父命中后的独立方向弹道、有限父窗口orbit、held及关联源资格等选中功能区。各候选与原失败仍见[太刀080弹道](../../findings/tachi-linked-impact-projectile-080-20261019.md)、[战弓079环绕](../../findings/remaining-bow-orbit-finite-parent-079-20261019.md)。驱动101另包含[selector28控制器分类](../../findings/remaining-selector28-controller-native-input-084-20261019.md)。部署本身不为上述新增行为作功能验收，也不回填070b和此前原生批的失败。

## 准确旧身份与公共直接停止

停止前保存`work/tmp/remaining-professions-before-development-stop-100.json`；总负责人已结束截至087的原生批并核正常Confirmed。本文另核最后084/085及086/087公开release原件均Confirmed=true，但没有fresh PG查询或把fleet空队列当成角色回执证明。账号、角色、装备、拥有和进度保留。

准确070b旧PID、instance及进程启动ticks与公共intent原状态逐项相符；无按名称结束进程或触碰客户端/IDA：

| 原服务 | 原PID | 原instance |
| --- | ---: | --- |
| Gateway | 8884 | `8606f6b8-3103-4737-88cb-65667f3f88fd` |
| Login | 17732 | `530deabb-e8f3-47d2-abad-6f3cde2ae3ee` |
| Game | 19492 | `1e77737e-89ba-4c8f-9688-75d89354be14` |
| Map | 13072 | `b788e061-1c3e-442d-8963-05dd23123bee` |
| Archive | 24820 | `b8a2d8f2-86ab-4a0b-a779-b20dc2f441c2` |

公共dev-stop all真实operation为`71fc9a4a-f8dd-406f-8b7d-1aca28bbd903`，intent为`work/runtime/services/.development-stops/71fc9a4af8dd406f8b7d1aca28bbd903.json`，requestedUtc=`2026-10-19T05:47:30.5955844+00:00`。五条实际结果均terminationRequested/processExited/drainSkipped/crashRetired=true，safelyStopped=false；这是开发态直接退出，没有冒充正常排空。原intent保留旧Drain观察，其中历史instance不一定等于本次原实例，不能拿旧Complete作为当前SafelyStopped证明。没有清业务owner、未决根或回执，也不将旧crash-lost恢复为Committed/Confirmed。

## 完整发布与保存的健康事实

`work/tmp/remaining-professions-deploy-100.ps1`先核完整固定产物清单，刷新build pins，再公共deploy all复制完整构建及依赖，up all，最后运行既有认证fleet/依赖/端口核对。不是单DLL覆盖；没有调用数据库迁移或额外构建。

| 新服务 | 发布PID | 新instance | snapshot主DLL SHA-256 |
| --- | ---: | --- | --- |
| Archive | 25596 | `ced70cfc-2d29-43a7-8dd0-743c31b2925e` | `732712448b8db53f5baffbfdd01d66732ea0ae86801334dc2be3f1fa7ffcf28d` |
| Login | 17580 | `e3921a05-3a45-4b57-9608-4fb2c5aaeb1d` | `3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7` |
| Game | 21824 | `d8eff09f-0ecd-42d0-8bb2-f55d7993bfde` | `71469d75d177385af54b05ea1bbaaced8e6146e8467a0f7009a467db03076cbd` |
| Map | 9740 | `24a84172-ba43-4ac3-a8a0-97f74aed7e4d` | `ce0b5651474f94c4ed1e8b004edb3e5e767a8bc700f22603b4ed86e1fc36e055` |
| Gateway | 10408 | `13f73145-19a4-4c68-a39d-c5ef20b3bd30` | `fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe` |

保存的fleet/verify中五服务running/ready/authenticated=true；所有Queue.Pending、UnresolvedOperations、RetainedBytes均0。47项依赖检查全部Match=true；6545、6546、6547、6548四端口均由准确新Gateway PID10408监听。本文只读重算上表五个snapshot主DLL哈希均与fleet一致；Login/Gateway主DLL即便与旧值相同，也属于已重新完整复制并启动的新instance，不能凭DLL相同混用070b进程身份。

新Map日志为`work/logs/20261019/services/map/24a84172ba434ac3a8a097f74aed7e4d/stdout.log`。上述是发布时保存的健康事实，本文没有重新轮询当前服务，更没有读取或判定正在运行的102功能结果。Ready/0未决/端口与依赖完整不证明全部effect-clock、召唤/End/周期、角色左右技能/Road、实际配装或C/D/E Boss通过。

## 原件和验收边界

原件在`work/tmp/`保留：`remaining-professions-production-build-100.log`、`remaining-professions-test-harness-build-101.log`、`remaining-public-mechanisms-{selected,reuse,diff}-100.*`、`remaining-professions-before-development-stop-100.json`、`remaining-professions-development-stop-100.log`、`remaining-professions-deploy-100.ps1`、`remaining-professions-published-100-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes}.json`。精确路径、SHA及只读交叉核对见`work/tmp/remaining-professions-node100-deployment-derived.json`。

此次仅归档必要构建与完整公共部署，不新建业务身份、不迁移PG、不运行全量测试；163源冻结、编译、发布及102之后的实际功能验收分别记录。旧070b、原087及此前批次证据不因node100源码更新改写。category README改写前全文存于`docs/history/snapshots/20261019/remaining-professions-node100/docs/history/deployments/README.md`；本次未编辑status、combat、goal或validation README。
