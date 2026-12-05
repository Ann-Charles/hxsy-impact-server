# 十一职业公共机制 node070b 必要运行更新

2026-10-19 13:19–13:20（Asia/Shanghai），总负责人在保留062/063故障原件后完成070b开发运行更新。production070b必要增量构建17.58秒、0警告/0错误；冻结160项server源码和完整196项构建产物，复制完整五宿主及依赖。源码资格、构建、运行发布、真实恢复和玩法验收分别记录。

本文只读核对保存的发布文件及公开恢复原件，实际重算五个准确snapshot主DLL哈希，均匹配fleet；没有新增构建、健康轮询、原生输入、PG或服务操作。发布前[node047](remaining-professions-public-node047-20261019.md)、原062失败和071系列驱动失败保留，不据新源码回填旧批次。

## 准确停止与完整发布

公共dev-stop先保存真实intent `work/runtime/services/.development-stops/df01366b51ec4713923696b36e2094a3.json`及五服务原状态/未决证据，再准确终止原进程并取得运行租约。五条结果均为terminationRequested/processExited/drainSkipped/crashRetired=true、safelyStopped=false；没有以正常排空、Committed或Confirmed替换直接退出事实，没有清除业务owner或回执。

在停止后、部署/up前完成真实保留角色2978的只读恢复prepare；首次071b prepare枚举失败和071c修复成功详见[恢复验证](../validation/remaining-puppet-expired-owner-recovery-070-20261019.md)。之后刷新pins，公共deploy复制完整196项构建产物，依序up并核对。

| 服务 | 发布PID | 新instance | snapshot主DLL SHA-256 |
| --- | ---: | --- | --- |
| Archive | 24820 | b8a2d8f2-86ab-4a0b-a779-b20dc2f441c2 | 4fb9d4c10d5882eda64353a2028426e58917d1f627ccb3a34e3221dac76608d2 |
| Login | 17732 | 530deabb-e8f3-47d2-abad-6f3cde2ae3ee | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 19492 | 1e77737e-89ba-4c8f-9688-75d89354be14 | a2cbb5c5d6623fc90f6ee9b79df487e998e4b7d57fff0d0e8fffe0ae0319b235 |
| Map | 13072 | b788e061-1c3e-442d-8963-05dd23123bee | 34f39fffc19d7f936597dc5947b651319ae47bb147734d7ef9f7d88b78cf0b0f |
| Gateway | 8884 | 8606f6b8-3103-4737-88cb-65667f3f88fd | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

保存的fleet/verify均记录五服务running/ready/authenticated=true，全部Queue Pending/UnresolvedOperations/RetainedBytes=0；47项依赖Match=true；6545–6548四端口均由准确Gateway PID8884监听。本次重算准确snapshot主DLL与保存hash一致。这是发布时的健康事实，不是后续实时轮询或整场景战斗稳定性结论。

## 源码和实际边界

原26文件reuse检查带规范f6ca数据库通过，070b另对最终有限owner能力文件做1文件轻检通过；160项累计冻结源码不是玩法覆盖分母。此节点包含NPC-generated1999的有界kind6公共能力、准确C_Spell怪物结果出口、有限自身modifier/临时根、关联圆形能力和Map完整领域预检及同operation RNG复用等后续源码。unknown flags/复杂图和玩家kind6限制仍保留；安装未知不能Abort、已提交成本不能重做，旧062未决没有被源码自动改写。

Map预检的最初RNG草案错误已在部署前修正，根review和原草案保留在[062 finding](../../findings/remaining-puppet-062-retained-finalize-recovery-20261019.md)。当前Map先通过原距离/冷却/资源入口检查，才完整Prepare，并按准确operation/runtime/caster重放同一决策；真实Abort/Confirm才清理。部署和恢复没有提供该随机策略的全面行为复测，相关拒绝、不重抽、正常成本/资源与主结果仍按后续批次验收。

harness071首次因不存在的跨函数局部Ready引用编译失败，071b修后构建通过但首次prepare因枚举表示不同失败；071c复用公共枚举转换约定后构建24.16秒、0警告/0错误，真实prepare和新epoch恢复成功。上述修复只在驱动partial，不重编已冻结的生产070b来掩盖它们。恢复实际为2978 epoch5→6，新6最终OwnerAbsent/Confirmed、v145；旧5和route13/prefix26仍为crash-lost/unknown，不能写成Puppet技能成功或旧根完整提交。

准确新Map日志为`work/logs/20261019/services/map/b788e0611c3e442d896305dd23123bee/stdout.log`；后续复测应按实际新instance和时间窗拆证据。发布时五Ready、无未决不自动覆盖背景NPC周期、召唤/周期/End效果、全部职业左右专精/Road、三队真实搭配或Boss稳定性。

原件均保留`work/tmp/remaining-professions-production-build-070b.log`、`production070b-{source-files,fixed-artifacts}.json`（文件前缀均为`remaining-professions-`）、`remaining-public-mechanisms-{selected,reuse,diff}-070*`、`remaining-professions-development-stop-070*`、`remaining-professions-published-070-{pins,copy,start,verify}.log`和`{fleet,ports,dependency-hashes}.json`；完整路径和SHA见`work/tmp/remaining-puppet-recovery-node070-derived.json`（`fdcb21c731a999ce75f92a50819198e0367089e8d70472d3ce5d8ad6f007c77d`）。真实账号与业务数据保留。
