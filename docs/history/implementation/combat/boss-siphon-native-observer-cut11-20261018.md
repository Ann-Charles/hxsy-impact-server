# Boss 吸收的原生与提交日志验收门（2026-10-18）

本轮只新增 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.TwoBossTeams.Siphon.cs`，由总负责人接入既有真实五人队入口；没有改动生产算法、Boss数值、原生协议、Pacing、Program或服务。本记录为实现与冻结边界，尚不表示45903或其它Boss的吸收已实战通过。生产方向修复及真实提交日志的来源见[怪物实际命中与共同HP方向修复](monster-siphon-actual-hit-direction-cut11-20261018.md)。

## 资料发现与验收条件

`DiscoverRequiredSiphons(SceneMonsterSkillProfile)`使用该已资格profile自带的Programs入口遍历当前动作实际根，不另建静态定义，也不按Boss或技能ID放行。只有即时命中图中保持Boss施法者、玩家受害者且当前动作有命中切片的1021，才形成必须验收的 `Skill/Effect/SourceSlot/MinimumRate/MaximumRate/Paths`。参与者交换、自指、事件、周期或场景选择器分别保留语义；缺失图、未知参与者和尚未证明的linked/world命中上下文形成可定位Gaps，不冒充“无吸收要求”。

`ObserveBossSiphons`要求真实正提交行中的source/victim actor及incarnation、skill/cast/slice、effect/slot与本场原生Boss动作匹配；受害者本人流须同时有准确Boss来源/技能的正S8941和相邻负HP。Miss、治疗展示、致死跳过、预算0或实际恢复0不能通过。固定区间核对精确floor预算；不同端点只核对合法预算区间，不复原未知随机roll。还要求真实sourceBefore>0、sourceAfter-sourceBefore=actualHealing>0，且恢复不超过该次预算和victimAfter。

玩家看见的Boss正HP只留作匿名关联，不能单独归因吸收或将自然归巢满血当通过。协议没有的source/victim GUID和cast/slice不从wire臆造，权威归属来自共同HP完成后的typed日志；同窗合并HP不要求与显示伤害或typed实际损失等值。最终字典里的MaxHP不能代替较早提交时的上限，故不据未来最大值拒绝或认证旧提交；当时精确MaxHP夹限未独立量出这一边界留在每份Proof内。

## 固定日志窗口与等待接口

`BossMapLogCapture(string?)`由总负责人在本场操作前传入当前运行Map stdout的明确 `HXSY_BOSS_MAP_LOG` 路径。它保留初始byte offset，按追加原字节读取，检测日志身份变化、截断、超预算和严格UTF-8/typed行解析；开始时尚未完整的旧行不当作本场完整证据。`Snapshot()`与`Save(path)`都不再Refresh，因此metadata、固定区间SHA和raw文件来自同一窗口。Boss与本场角色范围内的ClockFault、解析失败及多代归属会阻止通过。日志缺失时明确CaptureAvailable=false；有必须的吸收则严格Incomplete，无要求时也不能声称已测得零ClockFault。

`WaitBossSiphons(plan,profile,roles,wire,boss,encounterAt,log,remainingEncounterMilliseconds,pauseHealing)`在阶段观测后、贡献和全员轮换之前停止伤害，沿原300秒剩余预算等待。上限由当前必须动作的完整CD、准备/结束和500ms尾窗计算，并限制在45秒；不改AI概率、RNG或HP。可复用本场较早的准确提交证据，不能强制已经不再符合当前阶段的旧技能。玩家或Boss死亡、scope ClockFault、资料Gaps、缺日志及到期均保留为Incomplete，结束仍执行原停止伤害入口。

## 冻结与待验证

首次总负责人C11 tests006必要编译已读入完整helper，唯一错误为Refresh中nullable path传入File.GetCreationTimeUtc，原件 `work/tmp/ten-profession-native011-harness006-build.log` 保留。修复采用经过模式匹配的非空local，没有以默认路径替代缺失路径；同时移除未来MaxHP判断。最终helper SHA256为 `EC6D9C0D9AE975F0DE5EC183E9AFACB6B6CE130F1A8399657CA769740A9D98B7`，修改文件diff-check通过。本处理者未编译、运行测试、操作账号或启停服务；总负责人统一必要编译和C11实战结果须后续单独登记，静态发现、格式匹配及成功构建均不替代实际吸收验收。

后续总负责人006-fixed必要测试编译0/0，已包含主入口的DiscoverGaps/RequiredMap预检、阶段后贡献前Wait、最终SiphonComplete及已知角色/源神/Boss clockfault门、每队固定rawMap区间SHA、健康监测和及时冻结HpAfter。此次为源码集成及编译事实，C11因审出C10实际owner效果钟故障而暂停发布。

另一个生产方向最小纯内存复现 `--monster-siphon-actual-hit-repro` 的原006/007失败保留：006的测试随机provider耗尽后固定回1，但固定5/5仍调用合法域 `[0,1)`；只修测试provider，不弱化产品门。007已真实见ActualDamage100、budget5和来源60→65，但致死用例把普通Return恢复误算成Siphon。只修该测试的分账与快照诊断：致死AfterHp0必须无Siphon journal，只有实际Roam/ReturnCompletions1及NPC满HP才承认自然归巢；正恢复加强source incarnation与原cut一致。

根008必要编译0/0、该单一repro实际exit0。原件 `work/tmp/monster-siphon-cut11-wire008-repro.log` SHA256 `4F95F9FCC9B78095BA048A4C924933A40F99AFF36FFAD10B188D4125EBE02D49`：正例ActualDamage100→budget5、victim900、source60→65；致死ActualDamage5/AfterHp0、Recoveries空、NPC100/ReturnCompletions1/Roam。非memory与新lease拒绝断言亦完成。这只是显式纯机制结果，没有账号或原生Boss实战，不能据此宣布45903吸收或C11发布通过。测试源码冻结SHA256 `64D1565D957740AB6FB3371ED5E9F7A1C9CAC843A6630248CF9C656C1CEA99AA`。
