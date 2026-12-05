# 双队 Boss 本人流观察与逐成员、逐宠节奏（2026-10-18，CUT9 测试源码）

本批只修改真实协议测试入口，不修改生产、账号、静态资料或业务数据，不启动 native、服务或集中回归。两队 Boss 入口尚未实际运行，本记录不是战斗验收。

## 具体问题与修正

- 普通 Boss 对玩家的技能动作和结果由实际受击者本人流发布。原队长流不能代替其他四人的结果/HP；现在动作从五条实际流按准确 Boss/cast 去重，Boss 结果仅取 `Observer == Target`，受击 HP 仅取对应本人流。阶段观察和 AoE 动作锚点采用相同动作收集；AoE 仍要求同一动作 Hit/End 窗口、准确 source/skill、各受击者本人结果与负 HP，结果没有 castId 的时间关联边界保持。
- element7、TargetMode3/4 还包括纯属性 Buff。暂停治疗现在另查当前 `CurrentSkillEffectCatalog` 的有界效果图，仅选择当前根/Once/Periodic 可达的正 HP 消费者；事件或 End 才触发的恢复不作即时暂停治疗。仍核真实注册、冷却、受伤活队友、实际距离和生产准入，未知图不会为测试放行。普通轮转中的辅助技能没有因此被删除。
- 治疗者自己的 `PartyCast.HpFrames` 不能代替队友本人 HP。现在恢复窗口从每个真实受益者的本人 S53742/S45144 正 HP 取值，保留逐帧 `PositiveRecipientHpFrames`。准确施法者结果仍独立核对；`SourceQualifiedRecoveryWindowHp` 仍是窗口数值，可能混入已有 HOT，不能作本技能独占恢复量。
- 源神 S45144 准确来源从该宠主人实际流取，再与受益者本人正 HP 配对。若其他玩家未存在于主人的原生已知目标图，当前出口可能不发布该准确来源帧；此时保持候选友方效果，不把匿名队友恢复补成宠物治疗。十宠仍按原持久 slot0、owner、model、level、实际 actor 和每个技能单列，未观察技能和完整技能验收 false 保持。

## 最小贡献战术

阶段发现继续只使用队长逐次真实普攻，首个 native outcome 后立即对五人发 selection0 + ordinary mode2；未用宠物伤害补阶段预算。保留总负责人已加入的 `HXSY_BOSS_PHASE_MAX_PULSES=16..256`、默认128，以及真实动作/阶段 Buff 门，不把阈值本身当机制成功。

阶段证明后新增 `TwoBossTeams.Contributions.cs`：依次核每位成员本场已有的准确本人正伤与 Boss HP；缺失时发正常普攻，首个实际 S219 outcome 后立即停，最多三次分别记录的真实输入。真实 Miss 保留为 Miss，不变成伤害。随后只为该成员的原宠发真实选敌，首个准确该宠 S8941（含 Miss/utility）后立即清选中和停普攻，最多三次真实命令。实际动作、准确宠来源伤害和 Boss HP 缺一仍失败。真实原宠退休/死亡、角色死亡、Boss 先死、超时均保留；只有最后实际 cut 后全员全宠证据已经齐全时允许自然 Boss 死亡进入最终验收，不能借别场补证。

各成员之间可复用已登记的实际友方恢复；不指挥其他宠攻击、不修改伤害/HP/CD/AI/RNG，不使用战斗内 GM 回复。阶段、贡献和最后并发轮转现在共用从本场实际拉怪起的 `HXSY_BOSS_SECONDS`，不在进入下一阶段时重新赠送时间。每人/每宠 Passed 门和最终 HP0/死亡、AI、阶段、定时、范围门不变。记录增加 `ContributionPacing`；失败亦经现有 finally 保留并正常 Close/权威释放。

建议首次分别用 44969 的 A/B 队、单 Boss/单轮，显式设置足够而有界的总时限（例如300秒）。原三只较脆 Boss 如在所有最小输入前死亡，保留该场成员/宠物未观察；入口仍不将其它 Boss 的贡献合成该场 Passed。

## 必要编译和边界

- 初次 C8 引用准备发现默认 `Impact.Game.dll` 与旧 frozen002 不同，构建前拒绝；随后隔离 C8 测试编译暴露两个现存受控 probe 仍调用暂停治疗旧签名。已保留旧签名重载并复用同一图资格/本人 HP 规则，无需修改其源码。失败产物保留在 work/tmp。
- 总负责人说明默认生产输出已是固定 C9，本次最终改用 C9 默认对应引用。生产 DLL 按名称/完整 SHA 与 `work/tmp/ten-profession-native009-build-fixed.json` 对照（清单不涉及的兼容测试依赖单独留 hash），复制到独立 `work/build/boss-test-observation-cut9/`；编译 ref 使用同一原 DLL，不引入生产源码编译。
- `dotnet build tests/Impact.Server.Tests/Impact.Server.Tests.csproj -p:HxsyBuildRoot=F:/AI/hxsy/work/build/boss-test-observation-cut9/ -p:BuildProjectReferences=false`：0 warning、0 error，仅测试项目生成。记录：`work/tmp/boss-test-observation-cut9-build.log`、`work/tmp/boss-test-observation-cut9-reference-pins.json`。
- 未运行 native、未部署、未测试 Boss 胜利、每人/每宠贡献、实际治疗数值或稳定性。测试路径不适用 server 源码 reuse 检查。Program/Task、中央 findings/status、旧原件和生产源码均未改。

## 实际001/002之后的必要测试修订

此前“未运行”描述属于上述初次测试源码 checkpoint；随后总负责人实际运行001/002，原件不改，仍无 Boss 胜利。001的五宠入场及远处成员可见性前置已另有[独立原件审计](../../validation/boss-a44969-cut9-001-admission-pets-independent-audit-20261018.md)。

002已经真实集合并拉怪。保存帧中2962最新 S8825 的 wire+34 为18t，实际本人 S219 Started 为 `662722102532`，first cut 为 `662731794009`，后一个普攻在 `662732842299` 得到准确 `BA074D79000000000000`，即 S1978 拒绝 C31053。原 helper 命中后仅等100ms再发，忽略该明确拒包，最终误报没有 outcome。前两次真实正伤22675、23809及各自HP、37533实际阶段动作仍保留，不能以本次输入失败否定已发生的战斗。S1978本身只表达该请求被拒，具体期限依据来自当前已运行普通攻击消费者及原生 Started/时序，不把包内零值臆译成原因枚举。

测试侧增加 `TwoBossTeams.Ordinary.cs`，initial pull、phase pulse、Contributions成员普攻共用：从本人的完整 S8825（54字节body）读取 wire+34 `PlayerOffensiveCache.AttackClockTenths`；按前一个准确本人 S219 Started 和当时/其后较慢的原生 clock，保守等待完整 interval，再加显式100ms本地tick/传输余量。该余量和全interval策略是测试战术，不冒充官服时序，也不从命中时间推断冷却。缺实际clock直接留未建立；准确 S1978/C31053 立即带原hex结束并执行 stop，不重试拒绝、不盲等、不将 Started/Miss计伤害。记录增加 `OrdinaryReadiness`，包含clock及前Started原帧、等待起止和保守deadline。

五人现在先用实际 Move/ack 到队长当时坐标，再进行所有首次 C13189/原实例绑定，避免把数百米外刚出生的宠物留在旧AOI；保留生成者先见Boss、实际再移动、全员再见Boss的正确顺序。本修订规避当前远处布局，不宣称所有S34024/AOI重入生命周期已验收。

总负责人同意同时闭合预算及必要恢复策略：去掉原phase额外180秒截断，阶段、贡献、恢复和并发阶段始终使用从实际pull起同一300秒配置预算。串行阶段里实际活成员低于60% nativeHP时，先对全队 selection0+mode2，再调用已有实际正HP图/真实授予治疗与本人HP核对；60%是显式本地战术，所有耗时计入剩余预算，预算不足保留 incomplete，不加时、不降低阶段/每人/每宠门、不用GM回复。

上述修订仅测试侧。C9固定引用隔离 `work/build/boss-test-ordinary-cut9/`、`BuildProjectReferences=false` 最终增量编译0警告0错误，原失败与初次编译记录保留；本处理者没有运行native或服务。最终源码SHA、参数及引用来源：`work/tmp/boss-test-ordinary-cut9-checkpoint.json`；最终构建：`work/tmp/boss-test-ordinary-cut9-build-final.log`。下一次真实A003尚待总负责人执行，不由编译或本节升级为Boss/稳定性通过。
