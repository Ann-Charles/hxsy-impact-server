# 有序技能切片等待真实效果预约

日期：2026-10-17。当前Impact五服务47941四职业集中协议测试的公共修复。未新增旧版资料或职业/技能ID成功例外。

## 原故障和诊断边界

原生批次`work/logs/20261017/four-profession-party-152957/`在34项轮转通过后，四人首发请求相距最多0.4341毫秒。双刀角色2955的51801获得S40994接纳和cast113动作，却在约338.24毫秒收到S63186/reason0，本技没有伤害。其它三人执行成功，斧首发真实Miss后按当前冷却另次命中；不能将其改写成四人首发都正伤。整轮38份顶层收据失败并已释放准确fixture。

原Map实例`1fb52de2-17bb-4ad9-bdc3-906832c296a1`的stdout第4390行明确记录`skill=51801, cast=113, source=0x00000B8B, target=0xC000034D, reason=skill-effect-proposal-stale`。2955此次C46982的S65238到达先于发招，之后约2秒无新的本人移动确认；近旁44113属于无关biology，不能当成本人的迟到移动。此窗口未见本人Buff新增/移除，但原capture未含S63709，不能由此宣称所有控制字段都已抓全。跨连接收包时间不能严格替代world内执行次序。

准确时间线和限界保留于`work/tmp/four-profession-final-party-concurrent-cancel-timeline-20261017-152957.json`、`work/tmp/four-profession-party-152957-position-timeline.json`；原失败console为`work/tmp/four-profession-final-20261017-152956-party-right.log`。

当前51801走`PlayerSkillExecutionAdapter.TryAttach -> OrderedEffects -> TryDispatchOrderedPlayerSkill`，相同错误字符串也存在于普通Effects分支，不能只凭字符串将故障定位到普通分支。Ordered的BeginExecution/ReadFrame/Seal均显式核全局revision；Seal检查后到CanCommit之间处于同一scene gate且没有回调或await。故已Accepted而此处CanCommit=false对应真实参与者的storage reservation，而非属性ReadSnapshot重入修改revision。原生日志没有记录具体阻塞根，不杜撰其ID或所属角色。

## 公共执行修复

- 对同一有序技能的source及直接victim先查`Runtime.IsOwnerReserved`。已知预约保持原pending/cast/cut，不启动随机、扣HP或发布Buff，也不发取消；独立目标的场景工作继续。
- 子图可发现直接victim之外的参与者。仅当已接受proposal的`IsReservationBlocked`为真时，当前切片保持待调度；其它真实stale、未知图、来源/目标/控制/过期错误继续原有拒绝或清理。
- 同一待完成切片按准确`ActorId + Incarnation`主受体分别保留其整段子图的有界随机流`(bound,value)`，重新资格化时使用最新HP与效果图，并重放该主受体已捕获的决策，避免每tick重抽伤害/根概率。主受体重排不交换决策，新受体/新incarnation取新决策；内部child仍沿所属主受体子图原顺序，不冒称每个child另有独立语义键。逐次bound变化显式拒绝，整个cut最多4096个决策；真正提交、空cut完成、新slice、新keeping cycle或chain hop均清除旧记录。scope只在这次runtime调用内有效，异常退出也复位，另一个actor或下一cut不继承该记录。
- 不为暂时阻塞重新接纳客户端请求、不重复费用/冷却/资源回调，不把旧准备HP覆盖到其它攻击已提交的新HP。普通Effects适配器未由本修复擅自改写为有序模式。

## 最小复现和验证边界

新增`--ordered-skill-reservation-repro`使用规范当前资源、当前双刀完整来源/真实51801生产adapter及真实效果`ReserveStorage`。直接hold验证零随机/无HP或Buff/无取消/资源一次和独立目标推进；间接子图hold验证首次决策捕获、多tick不重抽，释放前另次HP变化后以新HP继续原cast；另有真实revision变动拒绝、逐bound/scope清理及总量上限负例。人工revision故障仅在测试中注入，不进入生产。

初版四组已实际通过，证据`work/tmp/four-profession-final-reservation-repro.log`；其中真实revision-stale输出是预期负例，非新运行故障。独立review继而发现空cut及keeping/chain推进未清旧记录、仅按draw序号不能防同bound受体变化。第二版补齐上述清理/受体身份门，并追加真实52555保持场景：间接友方hold捕获决策后最后敌人死亡，实际空cut推进清记录，新敌人进入沿原cast取新决策并正伤；以及同bound受体重排/新incarnation计数负例。

第二版首次运行的Direct/Indirect组先通过，新增keeping夹具在“必须捕获真实阻塞cut”断言失败，原件`work/tmp/four-profession-final-reservation-identity-repro.log`保留。该夹具曾把整cast不能有早期cut当作间接hold前置，但真实timeline允许较早非EffectKey切片正常提交。现改为找到准确保留replay的EffectKey切片，固定其slice/cycle、已有收据前缀、HP与draws，再严格核等待期间不推进、不重抽、不发布新HP/Buff；捕获不到真实切片仍失败，并输出资格诊断。

修正夹具后，第二版`--ordered-skill-reservation-repro`实际exit0，五组Direct、Indirect、真实keeping空cut、真实revision-stale负例、受体重排/新incarnation/决策上限全部通过，证据`work/tmp/four-profession-final-reservation-identity-qualified-repro.log`。23:54:09的`effect-execution-stale`取消为刻意注入的负例，验证真实失效仍被拒绝。测试项目必要增量构建0警告/0错误，证据`work/tmp/four-profession-final-reservation-scythe-test-build-fixed.log`；同批其它聚焦入口不因本入口通过而视为通过。

第二版6个修改生产文件的`server:reuse:check --files`已通过，证据`work/tmp/four-profession-ordered-reservation-identity-reuse.log`；初版5文件检查原件保留。后续与宠物关系来源修复一并完成生产增量构建，实际0警告/0错误，证据`work/tmp/four-profession-persistent-relay-production-build.log`。原五服务全部正常排空停止，五份终态`forced=false`；configure、完整构建及依赖复制、start实际exit0。新实例认证健康、47项依赖哈希和端口核对通过，原件为`work/tmp/four-profession-persistent-relay-{normal-down,configure,copy,start}.log`及`four-profession-persistent-relay-deployed-{fleet,dependency-hashes,ports}.json`、`-verify.log`。

不同持久账号的2958–2961四职业准备阶段已通过，setup-only无战斗输入且角色数据保留，原件目录`work/logs/20261018/four-profession-persistent-preparation/`。用户最新要求后续使用真实持久数据，不再新增或运行夹具场景，已有源码、focused通过/失败和原生失败原件均保留。更新后的完整四人原生并发仍待验收；最终战斗结果、准确失败/重试边界与退场健康在本段后按新原件追加。
