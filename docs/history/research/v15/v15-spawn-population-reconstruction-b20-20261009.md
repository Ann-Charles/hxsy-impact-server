# V15 生成数量、补刷排期与可实现生命周期边界（B20）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](v15-mission-scene-events-b21-20261009.md)、[数量/补刷](v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

日期：2026-10-09。**普通 MaxAmount 补满、死亡后等待和启停仍没有可实现的 V15
消费者；本轮新增的准确初始化入口不包含这些职责。** 本批不重复 Zone→Mission 转发，
不重查已知空 Execute，也不根据当前 Reborn 原值直接启动补刷 timer。
可独立实现的是带明确出生请求的 slot/actor 身份与结果生命周期；决定数量、时间及
启停的策略必须作为显式输入，不能伪装成已恢复的 V15 调度。

## 实际身份与新增范围

先读 README、layout、server-reference-policy 和前批生成/死亡报告。新的
`uv run --frozen task ida:check -- --port 13338` 通过，随后真实MCP断言：

- 端点 `http://127.0.0.1:13338/mcp`，实际模块 `ZoneServer`、base `0x400000`。
- 输入完整 SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 参考ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 新 raw：`work/exports/v15-server_ff7e039fe330/spawn-population-b20-20261009/`。
  共9份实际MCP响应：1份完整31行消费者、7份身份/限定符号/xref支持查询、1份失败反编译。
  失败不用于语义；符号查询不证明全模块不存在其他消费者。索引见 `evidence-index.json`。
- 没有查13336、打开/切换/保存IDB、访问Mission、修改源码/DB、构建、运行或重启测试服务。
  地址是该旧样本VA；RVA=VA−`0x400000`，不作为当前地址/布局。

本轮三个精确检查结果：

| 检查 | 已确认 / 不能推出的结论 |
| --- | --- |
| GetAllRebornMonsterInfo实际唯一调用点 `6080E4`，所在 `InitMonster@608030` 完整31行 | 只设置三类ID区间并加载model bounds、template、drop、RebornInfo、DynamicBlock、RanchDrop；没有创建actor、遍历补满或计算deadline |
| RebornInfo typed map.find helper `A5AEB0` 的5个实际callers | BornMonster `A4E1D4`、BattleTrigger `A739A1`、AI.Init `A73B5E`、AI.ctor `A7496D`、AI.ProcessMessage `A77DF6`；前批已有对应出生/巡逻/触发用途。只覆盖该helper的引用，不能覆盖所有内联map查询 |
| RebornInfo vector insert `8F0A40` 的唯一业务caller `8EFF13` | 所属 `Mission_TC_CloneMonsterRemote@8EFB30`；反编译在8EFD09失败，保留原件。没有普通补满调用依据，停止此支，不把Clone名称或失败body当MaxAmount消费者 |

`*RebornMonsterInfo*` 的有限符号结果主要是定义读取器及STL helper；
限定 `*RebornMonster*Execute*` / `*Reborn*Update*` 查询没有新增普通排期入口。
初始宽一些的名称查询有next_offset=70，明确不用于穷尽性证明；后续采用实际typed xref
和精确Execute查询，未因分页未读完宣布“Zone所有路径绝无补刷”。

## 前批已有完整链，缺口精确到哪一步

本轮不将重读旧转发计作新恢复。复用已经闭合的职责：

| 职责 | 已确认旧入口 / 实际边界 |
| --- | --- |
| 定义装载 | `880FA0`；普通V8原4→info signed16+6 MaxAmount，原5→int32+8 RebornSeconds，原14→byte+48。日志命名确认，不含活体限制或排期消费者 |
| 一次普通出生 | 入站 `8233C0`→`BornMonster A4DB20`；一次调用一个actor/null。pointIndex由外部命令提供，不由巡逻槽或抽样attempt产生 |
| 成功/失败身份 | 独立运行actorId、原handle、pointIndex；成功登记与actual birth anchor，失败返回null并在允许report时报告reason1/原pointIndex |
| 普通死亡清理 | `KilledBy940280`→type36；构造now+0.5秒，首期报告reason0/pointIndex；非Boss注销，Boss首期实际执行再+30秒 |
| 注销 | `Eradicate949490` / `UnRegMonster A558B0` 清actor索引与占格；没有读取MaxAmount/RebornSeconds，也没有创建替代actor |
| 统计回包 | `ReportMonster824C70` + `GetAllMonsterA4CCA0`，B19完整350指令/58行；统计node仍登记的handle，不按HP过滤 |
| 外部确认的定义变更 | `SetRebornResult825D40` 的0新增、1修改、2清匹配actor并删除定义；不是当前场景宏5/6、7/8的枚举 |
| 寿命 | 原13正值→AI实际秒deadline，到期KilledBy；与原5刷新等待、死亡尸体保留分离 |

对应完整报告：[定义](v15-spawn-definition-reconstruction.md)、
[死亡队列](v15-death-spawn-runtime-reconstruction-20261009.md)、
[出生锚点](v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)、
[B19登记数量报告](../../implementation/quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md)。

**不可实现的最小缺口**不是死亡事件或定时队列，而是收到死亡/失败结果的生成策略：

```text
Mission ordinary generator:
  initial enabled/eligibility → how many requests and which pointIndex?
  successful birth          → which slot, pending and live transition?
  reason0 ordinary death    → when decrement, when start RebornSeconds?
  reason1 birth failure     → retry/decrement/hold and next deadline?
  MaxAmount change          → alive vs registered vs slots count, cancellation?
  disable/remove            → pending cancel vs kill existing actors?
  RebornSeconds==0          → immediate / one-shot / disabled / other?
```

下一实际接口是 Mission 内 `MonsterServerMonsterDieReport` 的非空消费者及
Set/Modify/Remove/UnRegReborn 路由、首次 `ZoneServerRebornMonster` 的生产者。
已知Zone serializer `7D6120`只给server/node/handle/reason/killer/pointIndex；没有Mission
端点就没有该模块VA，本报告不猜地址。当前宏5/6、7/8及180的**实际排期消费单位**仍未闭合。
RebornSeconds的旧日志支持秒候选名称，但没有读到它设置哪条deadline，不等于已确认
“死亡时起算N秒”。Boss corpse尚登记而死亡报告已发，尤其不能把registered数当live数。

## 当前规范库的数量事实

通过只读URI先查dataset/source/layout/dictionary，再取原S002 source193 biology key/row
的原4/5/13/14。按source_row交叉归档的B18生产审计，不重新运行服务端。
查询前后canonical SHA-256均为
`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
当前game完整SHA-256为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
S002原文SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。

| 当前已编译类型 | placement数 | 原col4候选容量和 | 多数量placement |
| --- | ---: | ---: | ---: |
| type2物件 | 38 | 138 | 23 |
| type3 NPC | 300 | 310 | 4 |
| type5普通怪 | 53 | 126 | 36 |
| 合计 | 391 | 574 | 63 |

普通怪的额外容量差是73，整体差183还包括物件和NPC；不能把574称为本地怪物数量。
53处type5的原col5分布：`0×31 / 6×15 / 10×3 / 180×2 / 20×1 / 3×1`。
31处零值不能静默选择“立即补”或“永不补”。14条正寿命全部原14=0，仍没有初始放行资格。
这些数值与身份来自当前canonical；MaxAmount/Reborn业务意义和单位只保留V15候选。
完整诊断在 `current-population-source-boundary.json`，不作为运行时并行资料源。

## 可直接准备的独立生命周期合同

下述是**本地候选接口设计**，不是新恢复的V15数量/排期算法，也未写生产代码。
可先实现纯状态模块，接受明确的出生决策与authority结果；默认不生成自动补刷决策。

```text
SpawnDefinitionIdentity:
  world instance + scene/source/client_key + definition revision
SpawnRequestIdentity:
  definition revision + explicit request token + local slot identity
SpawnActorIdentity:
  actorId + incarnation + source/request identity + actual birth anchor

RequestBirth(explicitPositionAndTemplate, identity):
  require current placement SpawnEligible and known allowed type/policy
  reject stale definition revision / duplicate request token
  record PendingBirth

CompleteBirth(request, success(newActorIdentity) | failure(reason)):
  require matching pending request/revision
  on success: record independent alive actor/incarnation
  on failure: record outcome, clear pending; do not invent retry deadline

OnFirstDeath(actorIdentity, deathSequence):
  record dead-but-registered; emit outcome exactly once
  allow existing death cleanup to retire actor
  do not create replacement or reset HP on old actor

OnUnregister(actorIdentity):
  remove that registered incarnation; preserve outcome/tombstone as needed
  make local slot vacant; do not arm timer without explicit schedule decision

ApplyScheduleDecision(slot, knownDueAt, revision, policySource):
  only after an external/explicit local policy has supplied the decision
  consume once; stale revision/cancel/world end prevents birth
```

建议快照分别暴露 `AliveCount / RegisteredCount / PendingBirthCount / VacantSlotCount`；
不能用一个Count隐藏尸体保留、出生失败和pending，尤其不能擅自用
`Registered+Pending<=MaxAmount` 冒充旧限制，因Boss报告与注销不同步。
Capacity对哪种计数生效须随策略传入；未知道其依据时只做诊断。
本地slot index不序列化成旧pointIndex，不重复PlacementId作为actor唯一键。

新生必须新actorId/incarnation、controller、HP/threat/attack/lifecycle状态，birth anchor为
实际选定点。AOI离开重入不改变这些状态，死亡/注销不可恢复原actor满HP。
未知活动资格、正寿命初始0、特殊spawn条件始终拒绝出生请求；启用/停用决定须带来源，
清现有actor与停用生成器是两种动作。当前411/432不按ID写例外或循环切换。

若root以后选择**本地替代排期**，必须另立明确policy并覆盖：首次数量、计数基准、
死亡或注销起算、零间隔、失败重试、暂停/移除和pending取消、世界结束、slot复用、
出生命令幂等及合法位置。它可以作为本地玩法策略，但不能以本报告名义称V15复刻。
本轮不接此替代模式，也不新建无人调用的自动生成控制器。

交付结论：普通死亡清理已足够且已有生产候选；生成数量与补刷不是同一模块。新精确
初始化/typed引用没有补出排期，停止IDA扩展。继续工作应优先当前可映射的纯业务模块，
等用户提供Mission端点后直接接上述非空消费者，不重跑已知Zone转发。
