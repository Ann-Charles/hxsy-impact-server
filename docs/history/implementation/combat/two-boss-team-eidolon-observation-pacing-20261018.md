# 两支Boss队逐源神观察与真实阶段节奏

日期：2026-10-18。本次只修改测试harness与只读报告。生产源码、Program/Task入口、默认构建、运行服务和真实账号均未由本模块操作。源神source2的原生出战/召回/替换/死亡/退选重入结果继续复用，未扩造另一轮生命周期矩阵。

## 逐成员真实源神

`TwoBossTeams`此前只确认每位角色见到一个自有pet演员，末尾以任一pet有S8941伤害作为团队条件；没有把该演员与持久slot0/Owned的等级、模型、HP逐一核对。这不足以验收本批十只源神。

新增`FiveServiceLiveProtocolTests.TwoBossTeams.Eidolons.cs`，开场只读现有`EidolonStore.Get`，经当前Catalog获取该Owned真实等级/星级的原始模型与三基础技能；不发放、不升级、不修改编队。真正S62569槽位须与持久slot0一致，真实C13189后的S36124须匹配准确owner、等级、Picture、current/max出生HP，并保留原生出生帧和当前owner epoch/version。协议本身没有partner/star字段，partner/star由准确持久请求槽位关联，不声称客户端直接发送了星级。

每个encounter单独输出五行`EidolonContributions`，两队合计十个真实绑定。每行包括每个canonical基础技能的实际S47988 cast/skill/source/target/action、命中时间、准确source S8941、S45144效果HP、同publication的所有直接来源与共享HP变化、未观察技能、未知动作、自然死亡/移除帧。直接结果只取该pet主人这一份observer，不把五份AOI复制算作五次命中；每个受益队员的HP/Buff只取本人原生流。演员移除/死亡后不把旧source挂到新生命上。

友方Buff保留准确recipient/effect/SourceKey/层数/TTL与技能图关联，但SourceKey是区分值，没有原生Actor映射。匿名S219及共享正HP只作为该pet动作窗口里的候选恢复，不伪称精确来自该pet。当前效应图递归是观察辅助，未展开的生成/触发技能明确写GraphGaps，不用静态30技能补实际成功。source-qualified恢复、action-only、候选友方窗口、未观察等状态分开；完整三技能/治疗倍率/团队范围/守护/连携/手动/图形验收始终为false。

总体通过现在还要求每位精确绑定pet有实际动作、准确source正伤与同点共享Boss负HP，不能任意一只替其他四只通过。共享HP包含其他来源或MaxHP夹限时单独标明，数值逐组能否完整对上另有字段。Boss死亡与机制通过、每位职业贡献、每pet观察以及完整职业/源神验收分别记录。即使早期失败，team原件也保留逐pet累计观察摘要；该摘要Boss=0没有单场通过含义。

## 单cut推进与阶段门

Boss现有HP约1.0～1.8m，五人五宠一起输出可能跳过7.2秒CD后才能实际观察的阶段。新增`TwoBossTeams.Pacing.cs`：初始与每个探测输入前后，全队发真实selection0与C31053/mode2；初始拉怪收到第一段准确本人普通攻击结果就停止，随后只有真实正伤与HP减量才建立仇恨证据。真Miss也立即停，不拿一个接纳回执伪造伤害。

前置机制阶段不并发输出，最多64个明确记录的单人普通输入，单次收到首段结果即清目标/停止；只用真实当前HP/MaxHP决定当前资料阶段。跨阈值后所有新伤害输入暂停；单门15～45秒，总机制预算不超过`min(HXSY_BOSS_SECONDS,180)`。现有DOT和来不及取消的切片可能继续造成伤害，它们保留原始HP与失败，不能用GM改HP、无敌、伤害比例或伪阶段修补。

第一次review发现门过宽：原实现任一独有battle/timed/stageBuff即放行，末尾timed又按整场聚合，可能由上一阶段的同ID定时帧替代当前阶段。必要修正后，每阶段从实际跨阈值的那次单cut输入开始（初始从encounter开始）要求**当前BattleSkill、全部TimedSkills以及非零StageEffect都观测到**，同时必须有阶段独有action/Buff身份。不能拿阈值本身、之前阶段或别一轮的帧通过。全部阶段门满足之后才放行已有五人并发稳定性轮转，最终每场机制、职业和pet贡献仍重新判断。

怪物当前`SelectMonsterVictims`对mode4/5且正范围都走明确的目标圆范围本地候选，旧harness只将mode5计入AoE，会漏掉44969/43680/45903的范围行为。本次仅将harness范围观察同步到mode4/5+正extent；仍要求同一S47988 cast/hit/end时间界、准确来源/技能、至少两个实际目标分别负HP。原生结果没有castId，所以时间关联及本地圆策略仍保留边界，不冒称当前官方shape几何。

## 暂停期间真实治疗

阶段等待不是要求团队无治疗站桩。新增`TwoBossTeams.Healing.cs`复用当前角色原生登记、真实受伤存活队友、实际mode3/4与现有`PartyCast`；只选element7恢复，按实际范围和最低HP比例，逐条有界执行。`Cooldowns.cs`只增加读取现有原生cooldown快照的Ready方法，原等待/资格语义不变。治疗在发送前再次核登记、当前HP与范围，不发敌向技能，不执行GM回血或减伤。每条仍保存before/after、资源、接纳/取消/结果、实际HP与匿名恢复边界，加入同一casts/observations；治疗动作绝不充作Boss阶段证据，完成后再次selection0/mode2保持pet无敌向跟打。

所有可用治疗者都不在范围、死亡或正冷却时不伪造可用治疗。实际队员死亡、DOT越级、Boss提前死亡、阶段缺帧或超时均如实失败。模式中较长周期治疗尾巴仍在原始wire，不自动全部归给某次短观察窗口。

开战前五人均通过公共原生移动到已观察的 Boss 位置，等待各自实际位置回执，保存编队前后 HP/坐标；不再只移动队长、让其它角色沿旧单测位置等待。此项仅建立实际可接触的队形，后续仍须 Boss 精确施法结果与至少两人实际 HP 才能证明范围机制，不能因接近目标直接通过。该变更尚未实际执行。

成员恢复统计按总负责人要求将旧`SourceQualifiedRecoveryHp`改名为`SourceQualifiedRecoveryWindowHp`。它是“某次cast已有本人来源恢复证据”时，该cast窗口所有正HP总量，仍可能混入旧/其他HOT；逐条输出明确这不是精确本人治疗数值。纯报告名称与边界修正不改变成员贡献门。

## 当前高HP候选，只读

原有expanded清单的`HasHpStages`把末尾无效0占位也计入不同阈值，不能直接据此叫多阶段。只读当前Catalog复核导出`work/tmp/boss-current-high-hp-shortlist-20261018.json`，运行程序集Core SHA256为`CE98376DC0C4A7EF30E15FE2D5654A3CE8E50CE5FD866EEB7D5BBB998E98133D`，当前client/index身份与原始来源均在报告中。独立runner只在work编译并读取规范资料，无PG、账号、网络、服务或生产编译。

| ID | 实际原始HP / AI | 有效阶段/定时/范围 | 当前缺口与边界 |
| --- | --- | --- | --- |
| 44969 X-486，Lv70 | 10815188 / 8187 | 100→80，37533→37534；CD3.6/4.5秒；无timed；mode4/shape7/R4与mode4/shape2/R8 | 当前完整门true、Gaps0。可额外承担更耐打的双阶段+范围候选，尚未实际出生/机制/战斗，不替原三种待测结果 |
| 61108放逐塔拉姆丹，Lv59 | 25674188 / 2268 | 仅一个有效100阶段、20% battle chance、58064 mode5/R4/CD7.2秒 | Gaps0，但不是多阶段；可另作范围/稳定性候选 |
| 41981翔龙王，Lv69 | 83978692 / 4187 | 100→95，10秒定时 | 58376/58377/58398通道门、58378 target0缺口，完整门false |
| 43565双生巨怪王，Lv69 | 73392191 / 3290 | 100→90，10秒定时 | 57164/57166通道门、57165 target0缺口，完整门false |
| 61149海克力斯，Lv40 | 76899190 / 2184 | 100→70，10秒定时 | 54135/54136通道、54137 target0，另出生45954 command3999缺口；完整门false |

原43680/43460/45903仍当前Catalog完整、Gaps0。是否太脆、是否可在无造假输入下完成全部阶段/定时/范围与十宠贡献，只能后续真实运行决定；未运行、未验收。根已对前一版逐pet/初始pacing与Six公共改动统一test-only构建012b，0警告0错误；此后的全阶段门、暂停治疗与mode4范围必要修正，等待根下一次统一test-only编译，未自行启动协议或服务。编译事实不作Boss验收。
