# 十一职业公共机制 node047 开发运行更新

2026-10-19 12:33（Asia/Shanghai），production047必要增量构建33.22秒、0警告/0错误；harness048必要驱动构建22.22秒、0警告/0错误。发布冻结累计146项server源码，本次11个修改文件reuse/diff轻检通过；纠正枚举后冻结完整196项构建产物，核对哈希后才复制部署。

本记录只读审阅已保存发布原件，并实际重算五个准确运行snapshot主DLL哈希；没有构建、启停、原生输入、journal或PG访问。当前运行与源码、发布与实际业务验收分别记录。其前的[node040](remaining-professions-public-node040-20261019.md)和各批原失败继续保留。

## 枚举错误保留与完整发布

最初产物枚举误用了不存在的`Impact.ArchiveHost`输出目录；该枚举的非终止错误使结果只有142项，原清单保留为`work/tmp/remaining-professions-production047-incomplete-artifacts-original.json`。随后纠正为实际`Impact.PersistenceHost`，得到完整196项；差集54项全部来自该宿主目录。总负责人在哈希核对完整清单后才执行公共deploy，未部署漏项版本。此枚举错误不是production047编译失败，不能删除原件，也不能说初始清单本来完整。

公共管理器保存旧五服务状态后，dev-stop准确目标进程并登记crash-retired，刷新pin、复制完整构建及依赖、启动并核对。旧五服务均记录terminationRequested/processExited/drainSkipped/crashRetired=true、safelyStopped=false；未将开发态直接退出改写为正常排空，未删owner或持久回执。

| 服务 | 发布PID | 新instance | snapshot主DLL SHA-256 |
| --- | ---: | --- | --- |
| Archive | 9844 | ab077267-1b84-46f7-8bef-4dd67b0a4aa7 | 17d5f4a1019fc30310939620238ee24b27379679afb09af512656d8b56875b41 |
| Login | 7420 | c722401b-0cb8-4c29-97e1-6578bac8f719 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 22360 | 70509100-c9e7-4cd3-9fb8-7a59c27fe10a | 0d3b215fca403d8609a7a07d5d9bdf0fb75f78836362a4995e703cd462bec2f5 |
| Map | 8560 | ccdb9dd7-cb66-430e-b039-19087333165b | 8bc36b614d7a23525347c1db814e2305d31ba96af42d3e6ee1abf836ed9674f1 |
| Gateway | 26228 | ae7f21a6-82b6-4803-a2bc-52add4ab7f12 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

保存的verify/fleet记录五服务running/Ready/authenticated，全部队列Pending/UnresolvedOperations=0；47项依赖Match=true，6545–6548均由准确Gateway PID26228监听。上述是发布时证据；本次仅重算准确主DLL哈希，不冒称新健康轮询或全场景稳定。新Map日志准确路径由fleet定位为`work/logs/20261019/services/map/ccdb9dd7cb66430eb03919087333165b/stdout.log`，不能混读node040的旧instance日志。

## 本批源码与实测边界

11文件包括已资格的继承子固定绝对期限时钟、临时替换marker/短期自身资源附加根等公共修复。固定Clock保留准确父来源守卫、generation、不补跑延迟次数和依赖组末次支付→父End→子撤除顺序，无固定期限的普通Clock仍走原分支，细节见[045修复记录](../../findings/starball-past-due-child-lifetime-036-20261019.md)。清单不等于每条能力已在运行验证。

node040上的[044有限期限](../validation/remaining-starball-finite-lifetime-left-044-20261019.md)确认53319七根同源加入/自然撤除及尾窗不重加；[045周期失败](../validation/remaining-starball-periodic-failure-right-045-20261019.md)只有初始HP+2883成立，首周期和后续提交明确拒绝，不能因本次修复回填通过。[043左模式](../validation/remaining-source-cannon-mode-left-043-20261019.md)与[046右模式](../validation/remaining-source-cannon-mode-right-046-20261019.md)分别取得父真实登记后三子实际伤害，数值因果、600t完整退出和其它条件未补验。049右53318周期45秒已由总负责人启动，本文写入时未据在途文件给出终态或周期通过结论。

原件均在`work/tmp/`：`remaining-professions-production-build-047.log`、`remaining-professions-test-harness-build-048.log`、`remaining-professions-production047-{source-files,fixed-artifacts,incomplete-artifacts-original}.json`、`remaining-professions-harness048-source-files.json`、`remaining-public-mechanisms-{selected,reuse,diff}-047.*`、`remaining-professions-before-development-stop-047.json`、`remaining-professions-development-stop-047.log`、`remaining-professions-deploy-047.ps1`及`remaining-professions-published-047-{pins,copy,start,verify}.log`与`{fleet,ports,dependency-hashes}.json`。派生汇总为`work/tmp/remaining-node047-deployment-derived.json`，SHA-256 `bc3be991266e97653be2b10b578610dfe4f1a96b13eb3dba5baca8ce9b1f933e`，含逐文件哈希、纠正差集和准确snapshot复核。

后验独立批次：[049](../validation/remaining-starball-fixed-clock-periodic-right-049-20261019.md)已完成45秒窗口，53318初始+2883及24组双周期支付共+15459、准确撤源和尾窗成立，045仍为原失败。[055/056](../validation/remaining-source-cannon-mode-lifetime-055-056-20261019.md)另验两路600t资料父的有限自然清理及三键完整撤销，不能回填短窗口043/046。[050](../validation/remaining-shuriken-held-left-050-20261019.md)有限蓄力/来源结果与[052/053](../validation/remaining-shuriken-left-right-052-053-20261019.md)原公共拒绝分别留档；node047没有包含这些失败之后的新2144或shape13修复。

真实账号与业务数据保留；全部职业/专精/Road逐项效果、三队装备饰品源神、多机制Boss及稳定性目标仍未完成。
