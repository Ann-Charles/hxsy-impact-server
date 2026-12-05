# 无动作指定召唤攻击：公共入口修复与准确换目标对照

日期：2026-10-17。范围：本轮四职业47941协议测试发现的52509拒绝；不新增V15研究，不按技能或原始宏ID加成功分支。

## 当前失败和资料

原失败完整保留于`work/logs/20261017/scythe-dummy-115523/receipts.json`最后`incomplete-strict-cast`。该次52501..52508均已通过原严格协议断言，52509只有此前三宠伤害，不能用这些伤害证明新命令成功。最后一组帧有14字节S40994 `22A01DCD00000000000000000000`，skill52509、byte12=0，是明确拒绝，不是没有回执。Map日志`work/logs/20261017/services/map/3dd91d0f76ce432299569aaeb4de7ddd/stdout.log`约line377对应`invalid-current-skill-action`。

权威资料仍为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。game.bin SHA256=`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引SHA256=`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。当前C_Spell SHA256=`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`，C_Enchant SHA256=`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。

当前52509为kind2、主武2048、target4、范围25、shape0、CD10十分秒、空动作、root52509、根概率100/寿命原值0；直接攻击及Formula系数均0，原61仍为100。Formula记录本身非0不代表存在伤害，不能凭此套零伤害最低伤害分支。当前Enchant52509只含已编译的召唤攻击命令；选择值4解析为亡灵BirthType11。C表是当前原值证据，不是准确S端定义；命令准入和即时一次执行仍为显式本地业务候选。

原`ClientTargetedSkillCatalog`只开放无动作自身效果，target4命令在取得定义时即拒绝。仅放开空动作也不够：普通伤害适配会把原61=100按攻击属性输入拒绝，或错误进入本体最低伤害。必须按完整命令能力接公共效果提交。

## 公共实现

`CandidateSkillTargetCommands.TrySelect`按完整当前能力识别：kind2、空动作、单体target4、无直接伤害系数、无额外根、概率100/零寿命、所有根公共编译无缺口且仅含Once召唤攻击命令；条件、事件、属性、周期、其它命令或生命周期能力均不能混入。没有技能ID、宏ID、样本数量或数值成功例外。

Catalog显式标记资格；公共Timing生成一个即时阶段，保留普通CD和cast gate。`PlayerSkillExecutionAdapter.TargetCommands`复核完整当前程序及已资格的来源/登记Formula，再把这类无寿命消费者的根映射为公共direct一次应用；保留原根元数据、Formula和概率，不伪造零时Buff。场景在扣资源前验证准确owner/lease拥有存活且来源有效的匹配召唤物；目标、死亡、范围、来源和普通冷却继续走原准入。

提交通过既有场景效果共同提交和召唤`CommandedTarget`，每只匹配宠清旧cast、记录准确目标incarnation并按原AI重新出手。空宠在共同提交时也不产生成功空操作。合法命令发送准确S40994 Start和S3857冷却，不发action0，不制造52509本体伤害。拒绝仍保留S40994 byte12=0。Map日志`targeted command committed`包含skill/cast/准确目标及实际匹配pet IDs，不能单靠此日志宣布native换目标验收。

生产范围为`CandidateSkillTargetCommands.cs`、`CurrentTargetedSkillDefinition.cs`、`ClientTargetedSkillCatalog.cs`、`ClientPlayerSkillTimingCatalog.cs`、`TargetedSkillEventPackets.cs`、`PlayerSkillExecutionAdapter.cs`及新partial、`SharedScenePlayerTargetSkill.cs`的命令准入/提交区、`SharedSceneWorldEffects.cs`的召唤命令资格。未改斧镰探针子场断言。

## 已执行的最小离线复现

`ScytheSummonOrderTests`使用当前15382、85级完整属性、真实47941、当前六选三前三只亡灵与公共场景runtime/timing/adapter/提交/宠物AI。独立工程`work/tmp/scythe-command-repro/ScytheCommandRepro.csproj`、输出`work/build/scythe-command-repro/`，不连接业务PG或运行服务。

- 只有另一owner三只宠时本人命令明确`ResourceRejected`且扣费回调0；unknown目标和失效owner同样在扣费前拒绝。
- 本人三宠后即时命令实际提交`CandidateEffectPetAttackCommand`；Start/冷却存在，无action0、无假本体伤害，普通CD拒绝重复扣费。
- A/B实际相隔18米。准入自身会更新普通选中B，因此命令提交后再次把普通选择恢复A；必须三只准确本人宠各自以target4直接攻击B且提交B的实际HP损失。只看宠物自动攻击、self-AOE或旧DOT不能通过。另一owner宠不被命令切向B。
- 无技能fault或效果fault。

最新独立构建`work/logs/20261017/scythe-command-build.log`为0警告0错误；上述最小复现见`work/logs/20261017/scythe-command-repro.log`，全部通过。9个生产文件轻量复用检查`work/logs/20261017/scythe-command-reuse.log`通过。冻结时间及对应文件完整哈希在`work/logs/20261017/scythe-command-source-manifest.json`，2026-10-17T20:10:51+08:00；共享文件哈希仅表示当时整文件状态。

## 独立native用例与实际通过范围

`FiveServiceLiveProtocolTests.ScytheOrder.cs`独立partial，入口已登记于Program；现有Scythe Probe仍归其原负责人。测试专门创建可回收开发fixture，正常登记52503/52509、当前武器和六选三；先验证无宠及非法目标明确失败Start，再正常召唤。A/B按当前碰撞可达位置分隔至少17.5米，基线要求三只准确宠以当前target4普通技能逐一打A、未打B。

52509发向B后要求准确接受Start/正常冷却、无失败/取消、无action0/本体伪伤害。重新选择A后，由本人正常登记52501向仍存活A提交准确正伤害与HP，作为玩家实际攻击A的屏障；只对准确自身全Miss且已接纳/无失败守普通CD有限重试。随后A必须保持存活，每只准确owner pet以其当前profile允许的target4直接技能攻击B，并伴随B实际HP下降；不接受self-AOE、旧DOT或只看Start。最后才发不带ID的GM killtarget准确移除A、保留B，补证实际选择确为A；该收尾不参与B正例资格。原始帧、前置、成功回执写专属`scythe-order-*`证据目录，finally释放角色后清理fixture。

独立完整测试项目构建`work/logs/20261017/scythe-order-native-build.log`为0警告0错误，实际`HxsyBuildRoot=F:/AI/hxsy/work/build/scythe-order-native/`。最后Tests DLL为`F:\AI\hxsy\work\build\scythe-order-native\Impact.Server.Tests\bin\Debug\net8.0\Impact.Server.Tests.dll`，修改时间2026-10-17T20:14:14.8158460+08:00、SHA256=`a88f54e9dba07fd1946ee22d82bc36b416cc78c44a65b249735c99227c9a098b`；同目录Core DLL修改时间20:13:12.6592426+08:00、SHA256=`bc44700336d80d43036f44267576ee204a8a3b8445eec68deaeea02d36fdb816`。默认`work/build/Impact.Server.Tests/`当时仍为18:39:59旧版，不能用其代替本次已完成产物。以下为工作区根目录的准确入口，无需环境变量；运行更新与live由根负责人统一执行：

```powershell
dotnet 'F:\AI\hxsy\work\build\scythe-order-native\Impact.Server.Tests\bin\Debug\net8.0\Impact.Server.Tests.dll' --scythe-summon-order-repro
dotnet 'F:\AI\hxsy\work\build\scythe-order-native\Impact.Server.Tests\bin\Debug\net8.0\Impact.Server.Tests.dll' --live-scythe-summon-order
```

根负责人已执行上述独立native入口并通过，证据为`work/logs/20261017/scythe-order-121957/receipt.json`、同目录`frames.json`和`work/tmp/four-profession-final-scythe-order.log`。本次只读核对这些真实回执/原帧，未另跑测试或更新运行。角色2896、当前15382、map3；A=`3221226287`位于(458.575,651.895)，B=`3221226290`位于(476.575,651.895)，实际相隔18米。

原始帧中，`empty-own-pets`与`invalid-target`各有一个准确52509 S40994 byte12=0；`order-B`仅有一个准确byte12=1及S3857冷却10十分秒。全组没有52509动作、取消或本体S8941。普通冷却的重复扣费拒绝仍以此前离线反例为证，本次native确认正常冷却实际发布。

重选A后，本人2896→A的52501有四条准确正结果、每条38518，A同期实际HP继续下降且在三宠B证明结束前存活。其后，`ordinary-A-command-B`阶段每只准确本人宠都有当前profile允许的target4直接B结果：

| 准确宠source | 当前模板 | 证明用直接技能 | 目标B正结果 |
| --- | --- | --- | --- |
| 3221226300 | 38807 | 51337 | 261402 |
| 3221226301 | 38808 | 51339 | 70012 |
| 3221226302 | 38809 | 51342 | 226259 |

收尾`final-selected-A-confirmation`才由无ID的GM killtarget移除A，B保留，证明普通选择仍为A。receipt还保留3221226302→B的51341/90026；该条位于最终确认阶段，不用它代替A存活时的三宠证明。B在完整观测窗由1999999999降至1997605592、合计减少2394407；这是全部宠物直接/范围/持续伤害及收尾帧的合计，不归因为52509本体，也不当作上述三条直接结果之和。换目标资格来自准确source/技能/目标及其时间屏障，self-AOE、旧DOT和只看Start均不能单独通过。

日志确认fixture `rg23129ca3b985`的1个自有账号/1个角色已释放并清理。至此，本次基础三宠的52509原生拒绝、接纳、冷却发布和玩家攻击A/命令宠攻击B的范围已通过；原`scythe-dummy-115523`失败原件继续保留。其它选择组合、完整四职业矩阵以总负责人对应记录为准；图形客户端表现及官服算法仍未由此确认，当前命令准入/生命周期候选标签不提升为官方事实。

