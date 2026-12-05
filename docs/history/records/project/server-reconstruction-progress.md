# 服务端业务逻辑分批还原进度

> 2026-10-09 文档校正：本页是分批历史流水，90/98/107等数字、规范库41ba…及PID均限定各批归档快照。“最新”“当前”“下一步”按所在批次理解。校正收口时1140注册与115注解是独立轴，后续计数以版本绑定JSON为准，见[RMI目录](../../snapshots/20261016/protocols/rmi-catalog.md)；后续支持范围统一见[当前状态](../../snapshots/20261016/project/status.md)。暂停后已有B23/B26/B28/B29和全模式巡逻成果，不将历史未实现列表当现行需求。

本文保留历史批次 / 停止点的原有状态、统计和验证上下文。当前执行与模块支持范围见[当前状态](../../snapshots/20261016/project/status.md)，不以本页早期“暂停”或“未接入”表述覆盖后续成果。

持续目标：通过已授权的V15参考服务端，分批还原可复用的业务逻辑，
记录实际调用链、算法伪代码、状态变化和当前Impact适配关系。
执行依据见[服务端参考与适配约定](../../snapshots/20261016/project/server-reference-policy.md)。

本页按批次保存进度和后续消费者；一个主路径还原不代表整个系统已完成。
算法参考V15，数据结构、协议、字段与运行资料使用当前Impact证据及规范数据库。

2026-10-09用户更新持续目标：全量服务端业务／RMI比对、归类、记录进度百分比并适配剩余业务。
当前已登记V15 ZoneServer五表1212项与Impact1140项；PC863中12项业务对应已确认（1.39%），
另外46项业务候选；确认加候选58/863为6.72%，该数不是移植完成率。
107/1140为9.39%有当前语义注解，线格式、处理与实机状态另算，后端349项另列服务职责。
继续补MissionServer实际注册范围，全部当前数据结构和线包以Impact为准。

2026-10-09暂停梳理期间最新约定：当前移植优先V15已支持的功能，按当前RMI逐项形成可试用链路，
接入后记录业务模块和支持范围；确认属于Impact新增的功能仅低优先级登记，留待后续补全。
未找到对应先标待判定，旧功能所需的新字段／资料适配仍是主线。持续目标保持暂停，
恢复后按[移植期执行约定](../../snapshots/20261016/project/server-reference-policy.md)推进；本说明不改历史批次成果和完成状态。

2026-10-09当前服务端接入基线：按“存在本地成功处理子集，或实际通知／回包发布路径”计，
为90/1140=7.89%，其中请求39、通知51；Login5／World21／Zone64。
计算为93项partial剔除C31053、C59811、C51826、C18447四项仅解析／拒绝占位，
再补World C38752实际角色列表处理1项；后者原注解陈旧，统计修正不改冻结catalog。
通知包含实际失败回包S1978／S64776，不由此计入被拒绝请求；S45144只有codec而无运行发布，排除。
这是“本地子集已接入”比例，不是90项全业务完成或实机全部验收。
90项身份与原scope快照保存在
`work/exports/18.0.1.58_21b311448cd9/rmi-connected-scope-20261009-v1/connected-subsets.json`。

B21已把Mission生成器的bulk、数量预约、源槽、计时与phase0死亡交接接入共享场景，
当前完整固定点资格仅436，391定义产生393演员，静态338和暂缓68保持。
事件条件／秒排期已有消费者证据，仍未自动执行未知脚本；本批不是全量生成或RMI完成。
详见[共享生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。

## 已归档基础

| 范围 | 已确认部分 | 仍缺部分 | 入口 |
| --- | --- | --- | --- |
| 战斗主链 | 请求/合法性、施法事件、二维射程、圆形候选、命中/暴击随机、候选伤害及HP/死亡回调 | 各公式helper、特殊形状、资源消耗、属性合成和完整结算 | [战斗代码](../../research/v15/v15-combat-server-authority.md) |
| 怪物AI | Roam/Hunt/Combat/Return、阶段技能选择、延迟普攻和回归清理 | 仇恨、全部目标规则、巡逻/寻路、生成器与刷新 | [AI代码](../../research/v15/v15-monster-combat-ai-code.md) |
| 物品/装备 | 使用分支进入技能工厂、AddEnchant入口、穿脱后的属性刷新调用；B01补算法/生命周期 | 完整属性getter、加工/进化规则、效果宏、当前字段映射与背包完整规则 | [物品审计](../../research/v15/v15-implementation-audit-items.md) |
| 资料/场景 | 野外对象与AI/技能引用、S101/S1001事件链及当前字段差异 | 宏消费者、条件/计时单位、实例事件与结算 | [资料汇总](../../research/v15/v15-runtime-research-summary.md) |

本地实现差距已经按当前源码核对，见
[实现差异审计](../../research/v15/v15-implementation-gap-audit-20261008.md)。
其结论作为本批选取消费者的依据，不将本地缺功能当作旧端算法已经恢复。

## B01：装备、效果、结算及施法计时

状态：2026-10-08，普通主路径已归档；持续目标继续，完整系统与本地接入未完成。

| 分项 | 具体消费者与预期产物 | 状态 |
| --- | --- | --- |
| 装备属性 | 22项基础/附加贡献、指定项强化、武器单独消费及累积套装阈值；[算法报告](../../research/v15/v15-equipment-attribute-reconstruction.md) | V15普通路径已还原；当前字段映射/本地接入待做 |
| 通用buff | 来源/等级/层数/冲突匹配、重执行、四组命令调度、周期/到期及回滚；[运行时报告](../../research/v15/v15-enchant-runtime-reconstruction.md) | V15普通生命周期已还原；效果宏/当前映射待做 |
| 普通怪死亡/掉落 | 死亡/0.5s延迟结算、奖励ID回退、XP公式、累计权重抽选及拾取失败落地；[结算报告](../../research/v15/v15-death-loot-reconstruction.md) | V15普通链已还原；完整归属筛选/通知/重生及当前字段待做 |
| 施法与冷却 | 双阶段取整、速度/效果/技能组修正、100ms冷却写入及到期比较；[计时报告](../../research/v15/v15-cast-cooldown-reconstruction.md) | V15普通公式/按技能ID状态已还原；共享组完整入口/当前映射待做 |

本批MCP预检与原始结果目录：
`work/exports/v15-server_ff7e039fe330/reconstruction/batch-01/`。
端点13338握手通过；新survey核对ZoneServer完整输入SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
survey初始响应带截断标记，已保存同MCP端点提供的完整`survey-full.json`；模块与完整哈希一致。
函数数量属于当前IDA分析统计，后续会话变化不用于判断样本版本。

本批的关键联动结论：

- 单件模板/成长与附加词条逐项构建；普通强化只追加指定主项。武器攻击另行消费，
  套装按件数累积阈值增减，不是全角色属性统一乘实例倍率。
- buff有来源、等级、层数、冲突和时间状态；到期/替换需撤销Start贡献并处理End，
  图标通知不等于效果提交。具体效果宏和当前字段仍需恢复。
- 怪物先停战/切死亡，再延迟结算与清理；已有奖励ID优先、零才回填killer。
  实际奖励候选完整资格未恢复，不能概括为最后一击独占。
- V15掉落源列2/3在读取器被跳过，计数来自后续列7；当前同名表列3不能认作抽选次数。
  当前高位道具ID也不能沿用旧ushort宽度。
- 技能冷却是服务器到期状态，V15入口单位100ms，等于到期时结束；
  速度上限与后续技能组修正分开，不能笼统限制全部技能最低50%冷却。

统一检查`uv run --frozen task check`通过，日志`work/tmp/v15-reconstruction-b01-check.log`；
新增文档另做pre-commit。92份服务端源码复核与上一轮一致，未改业务实现、数据库或运行服务。
这些检查只验证现有工程和记录格式，本批V15算法没有作为新增功能做实机验收。

## B02：仇恨、实体出生、效果命令与冷却状态

状态：2026-10-08，以下ZoneServer普通消费者已归档；完整系统、当前字段映射与本地接入继续分开登记。

| 分项 | 本批已确认 | 未读或适配边界 | 报告 |
| --- | --- | --- | --- |
| 仇恨/归属 | 普通伤害首次owner写入、64位hate累计与截负、当前目标/强制目标分离、距离相关切换滞回 | 全部关系资格、治疗仇恨、组队奖励候选及当前字段 | [仇恨与归属](../../research/v15/v15-hate-ownership-reconstruction.md) |
| 出生/移除 | 外部命令到BornMonster，固定点/矩形/圆形抽样、阻挡重试、运行索引/AI、死亡跨服务报告及注销 | 外部生成点存活数、补充/刷新时钟、启停与场景宏 | [出生和刷新边界](../../research/v15/v15-monster-spawn-reconstruction.md) |
| 效果命令 | AttrBase/AttrBasePlus实际写入与回滚，宏3002到HP命令转换、恢复量计算与GetCure实际HP提交 | 其余宏、完整属性getter、特殊回滚和当前字段映射 | [效果命令](../../research/v15/v15-effect-command-reconstruction.md) |
| 施法/冷却状态 | master选择、独立施法门控、副武倍率、长冷却提交、备份/恢复与部分中断分支 | DBAgent离线调整、资源扣除/退款、完整中断及Impact同步 | [状态与保存恢复](../../research/v15/v15-cast-state-persistence-reconstruction.md) |

本批原始MCP结果目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-02/`。
各分项执行13338握手，并核对同ZoneServer完整SHA-256；没有切换、修改或关闭任何IDA数据库。
反编译失败用同MCP限定分页汇编补证，保留失败结果；各报告索引检查输出与截断状态。

本批细化了几个实现差异：

- 怪物奖励归属与当前攻击目标不同；普通目标切换不是每tick无条件取最大hate。
  `CAI::Think`用距离平方阈值2，在近/远分支分别除以1.1/1.3后与当前原hate严格比较。
  这些旧常数作为V15候选策略，当前资料/关系规则仍需映射。
- 普通出生的handle、模板和运行actor ID是三种身份。注销中的索引count不能当生成点存活数；
  本地2秒视野重入保护不能当死亡刷新，DelayBorn基础0.5秒仅已证实为召唤支路。
- 效果图标、持续日程和属性贡献分别处理。AttrBasePlus读到Execute/Rollback不对称，
  不能推导全部命令都能用统一逆运算安全撤销；当前固定回血处理器可保留。
- 技能group、master、实体技能时间表和角色施法间隔门控是不同层。
  Zone恢复入口以now加剩余tick；离线如何调整由未读生产者/DBAgent决定，尚不宣称完整离线策略。

92份当前服务端源码与差异审计结束清单一致，见`batch-02/current-source-audit-recheck.json`。
统一检查`uv run --frozen task check`通过，日志`work/tmp/v15-reconstruction-b02-check.log`；
整批文档另做pre-commit。未改业务实现、数据库或运行服务，本批研究不计作新增实机功能。

## B03：最终属性、奖励资格、生成点定义与施法资源

状态：2026-10-08，以下普通消费者归档；当前字段映射、本地接入与实机验证仍分别登记。

| 分项 | 本批已确认 | 剩余消费者或适配边界 | 报告 |
| --- | --- | --- | --- |
| 最终动态属性 | MaxHP/Attack/Defence实际合成、定点及float32分阶段取整、额外乘加与属性互转；基础对象确认为CLevelData | 成长填值/职业等级选择、其他派生getter、当前字段和刷新 | [动态属性](../../research/v15/v15-dynamic-attribute-reconstruction.md) |
| 死亡奖励资格 | 完整奖励/仅经验两组pointer set、同节点参与者与全Zone归属查询、队伍扩展；最终XP状态/等级门槛、ExpFinal和任务报告边界 | 全部升级/熟练经验、其他奖励消费者、任务条件及持久幂等 | [奖励资格](../../research/v15/v15-reward-qualification-reconstruction.md) |
| 生成点定义/寿命 | 场景V8列4/5写入MaxAmount/RebornSeconds，列13寿命写AI期限；整秒严格到期，经permission调用KilledBy | 外部最大存活数/补刷排期、场景宏、未知字段/列表和当前映射 | [定义与寿命](../../research/v15/v15-spawn-definition-reconstruction.md) |
| 施法资源/打断 | 正常CastTest后职业资源增加、虚无值与三项队列、怒气定时变化；OnCastDown手里剑能量、首次OnFly扣材料、具体资源命令及部分打断清理 | 其余职业资源/恢复事件、完整阶段补偿、当前变量/材料/消息映射 | [资源与打断](../../research/v15/v15-cast-resource-interruption-reconstruction.md) |

本批原始目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-03/`。
各分项执行显式13338 MCP预检，核对同ZoneServer完整输入SHA-256；没有切换或修改IDA数据库。
保留反编译/py_eval失败响应，以同MCP限定汇编或重试补证；入口有分页或部分覆盖时在报告中明确。

本批把若干实现风险变成了可核对的契约：

- HP/攻击/防御不是同一条总倍率公式，固定初始面板数值不能替代动态属性输入；
  基础对象身份已确认，成长数据选择仍留缺口。
- 奖励集合只负责调用资格。死亡成员可计入队伍加成人数，但最终GainExp拒绝死亡状态；
  XP拒绝后仍调用物品等，full的任务交接位于物质奖励gate之外。
- 实体寿命与生成点刷新是两层状态；寿命到期进入正常死亡链，定义中的刷新秒数尚无排期消费者。
- 资源增加、材料扣除、能量消耗、冷却与打断处于不同阶段。Get helper不能按名称视作读取，
  已读OnBreak/资源RollBack也不能推导统一退款；虚无队列正常最大三项。

92份服务端源码与差异审计结束清单一致，见`batch-03/current-source-audit-recheck.json`。
统一检查`uv run --frozen task check`通过，日志`work/tmp/v15-reconstruction-b03-check.log`；
整批文档另做pre-commit，未改业务实现、数据库或运行服务。
格式/构建回归不计作本批算法已经接入或实机验收。

## B04：基础成长、目标关系、职业恢复与奖励提交

状态：2026-10-08，普通消费者分项归档；当前字段映射、本地接入和实机验收仍未完成。

| 分项 | 本批已确认 | 剩余消费者或适配边界 | 报告 |
| --- | --- | --- | --- |
| 基础成长 | 初始化/升级按等级低byte选CLevelData整行、六项基础int32复制、升级刷新/补满与普通一次最多升一级；当前六列150级全值相等 | 当前列语义仍候选、PP/阈值/ExpFinal、旧表其余字段及异常原子性 | [成长与选行](../../research/v15/v15-base-growth-reconstruction.md) |
| 目标关系 | 完整CanCastTarget分派、OpFlag bit31额外PVP门控、15×15矩阵、普通角色/生物Enemy/Friend、Team/PetFriend | 当前alignment/运行字段、完整PVP与特殊工厂、FightingCandidateInfo增删 | [目标与关系](../../research/v15/v15-target-relation-reconstruction.md) |
| 职业恢复/虚无消费 | 恢复按100ms tick且沿原deadline续期、每次+1到5停；效果资格/提交分离，虚无请求匹配队尾且普通成功OnCast消费 | 事件管理/迟到调度、失败施法标志收束、保存/迁移/换武器外围条件及当前映射 | [职业资源](../../research/v15/v15-profession-resource-reconstruction.md) |
| 其他奖励提交 | 金币/coin/生产经验/英雄积分四个Give入口的独立门槛、计算和真实提交位置 | coin/友好经验/生产经验完整下游、跨服务积分落库及当前字段/通知 | [奖励提交](../../research/v15/v15-reward-submit-reconstruction.md) |

本批原始目录：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-04/`。
各分项显式预检13338、核对同ZoneServer完整SHA-256；握手一度超时后停止新增查询，
重新预检成功再按短批顺序读，没有切换数据库或访问方式。
保留反编译失败与错误虚表候选探测，补证/弃用分别登记；函数分页和局部覆盖不扩大为全部系统已恢复。

本批进一步确认几个接入边界：

- 六项等级基础值直接复制，装备/效果/武器等另行合成；同一组初始面板数值不能替代重算。
  当前六列数值匹配是候选对照，Critical/Recover同值也不能仅凭数值区分语义。
- 普通GainExp一次最多升一级，过量余经验夹到下一阈值以下；多级SetLevel另走逐次调用。
  旧端缺定义时有已写状态未回滚甚至继续空指针复制的路径，C#应在提交前校验。
- 光标资格、阵营、状态、队伍/owner和地图模式不同层，Enemy与Friend不能总按互补实现。
  CanCastTarget接收u64标志，本分支测试bit31；自ID family -93直接返回并绕过该额外门控。
- 职业恢复保留原deadline时间轴；虚无资格设置标志与成功消费分开，不能收请求即删队列。
- 完整奖励集合只是调用资格，四个其他Give消费者继续分别计算和提交；
  英雄积分在Zone向MissionServer交接，不能将发出命令当作本地已持久化。

本批98份MCP结果完整性清单见`batch-04/batch-review-manifest.json`，无缺输出、工具isError或服务输出截断；
8份失败反编译原样保留，以同端点汇编补证或记录部分覆盖。分页范围另见`mcp-page-coverage.json`。
目标关系经独立离线复核，见分项目录`target-relations/offline-review.json`。

92份服务端源码与差异审计结束清单一致，见`batch-04/current-source-audit-recheck.json`。
统一检查`uv run --frozen task check`通过，日志`work/tmp/v15-reconstruction-b04-check.log`；
本批最终文档另做pre-commit。本批未改业务实现、数据库或运行服务，研究还原不计作新增实机功能。

## 下一批消费者

优先补通用实体/战斗运行时所需逻辑，再继续扩展：

1. PP/经验阈值/ExpFinal、其余派生getter与已读贡献到最终伤害/恢复的消费链；
   CLevelData普通六项填值/等级选择已经登记B04，最终HP/Attack/Defence登记B03，当前字段/刷新另适配。
2. 独立刷新服务的MaxAmount/RebornSeconds实际消费者、场景宏及剩余生成字段；外部模块需另核验对应MCP会话，
   不把ZoneServer的空Execute当实际生成器算法。
3. coin/友好及生产经验的最终消费者、任务/活动/跨服务积分，以及特殊地图/PVP完整关系与治疗仇恨；
   奖励两组名单与最终XP门槛见B03，四个其他Give入口及普通关系见B04。
4. 恢复事件管理/迟到调度、虚无失败施法标志与保存恢复、其他职业资源及特殊spell阶段补偿；
   恢复普通周期/队尾资格消费见B04，所选材料/能量消耗与打断见B03，master/Zone恢复见B02。

当前字段适配另登记缺口：装备属性/成长/套装、Enchant flags/period/priority/stack、
DropItem count/权重/类型宽度、施法/冷却/技能组。先读规范资料库，再经13336核对当前消费者，
不把V15对象偏移、列号或标志自动写成当前字段字典。

## B05：HP提交、经验/PP、奖励下游与事件调度

状态：2026-10-08，普通消费者已补读，完整性与统一检查记录见本批清单。
本批是参考逻辑归档；归档后按用户选择先完成I01共享场景与战斗基础，再继续B06。

| 分项 | 本批确认范围 | 当前适配边界 | 报告 |
| --- | --- | --- | --- |
| HP提交 | 两类GetCure完整汇编、角色GetHurt尾调用共用生命消费者、普通扣血/死亡bool、护盾和保护分支边界 | 当前怪物HP、通用结果flags、特殊效果生产者；修正damage不等于实际扣HP | [HP与治疗](../../research/v15/v15-hp-damage-healing-reconstruction.md) |
| 经验与PP | ExpFinal消费、经验阈值/PP装载及分档、点数重算和分配消费者 | 当前字段仍按同版本验证，异常/特殊升级不作通用规则 | [经验与PP](../../research/v15/v15-experience-points-reconstruction.md) |
| 奖励下游 | Coin截量与Gold整笔拒绝不同、友好经验/生产rank普通提交、DBAgent请求边界 | 当前币种/关系/生产定义；发送保存请求不等于数据库确认 | [奖励消费者](../../research/v15/v15-reward-consumer-reconstruction.md) |
| 更新事件 | Add/Remove/Get容器、角色/生物槽位、框架实时队列及普通分派 | 当前事件职责独立建模，不复制指针/虚表/旧时间结构 | [事件调度](../../research/v15/v15-update-event-scheduling-reconstruction.md) |

原始目录`work/exports/v15-server_ff7e039fe330/reconstruction/batch-05/`。
显式13338检查及模块/完整SHA-256绑定；反编译失败保留并由同MCP分页汇编补证。
未执行的发现计划单独登记，不计作已经查询。特殊门槛/表值和部分覆盖在分项报告列出。
92份当前服务端源码在研究归档前与审计结束清单一致，见`current-source-audit-recheck.json`。
研究阶段没有修改业务库、资料库、服务端或客户端。

用户已授权本批结束后先改造服务端，并选择“共享场景与战斗基础”。
第一阶段拆分共享实体与连接视图：统一运行ID、场景时钟、位置与HP提交，
每个连接保留视野/发包记录；连接退出不能重置其他玩家看到的怪物。
保留当前Impact编码和资料接口，持久化成功后更新内存；治疗/伤害提交返回实际HP变化和一次死亡转换。
技能公式、怪物成长及全部伤害消息未映射部分分别保留缺口，不用V15字段直接替代当前定义。
实际改造状态另记于项目文档，研究归档本身不计作功能已接入。

## I01：共享场景与战斗基础第一阶段

用户选择的B05后实现已接入：一个服务端实例共用场景运行ID、唯一epoch、位置与HP；
各连接独立视野、最后发送位置与HP。租约限制旧连接修改新会话，退出不清空怪物。
药水恢复在同一场景锁内提交SQLite事务后更新内存；内部伤害入口核对敌对/范围/存活，
输出实际血量变化与一次死亡转换。当前S53742非玩家路由经13336 MCP补证，
视图只发送实际HP差，死亡再使用既有S34024移除。

普通C59811已严格解析并返回当前原生失败以清等待位；未假装成功施法。
NPC等级/HP仍为原本地占位值，技能公式、冷却、完整结果、AI与奖励/刷新仍待接通。
自动验证与源码分工见[共享场景第一阶段](shared-scene-combat-foundation.md)，
当前消息依据见[原生拒绝与非玩家HP](../../implementation/combat/combat-rejection-and-nonplayer-hp.md)。
最终统一检查独立于B05研究归档检查，实机验收仍待用户方便时进行。

## B06：当前战斗字段与参考公式参数

状态：2026-10-08，四个研究分项归档；已确认模板HP同时实施I02，其余实现状态分别登记。

| 分项 | 本批确认范围 | 当前缺口/接入状态 | 报告 |
| --- | --- | --- | --- |
| 当前生物资料 | 原列21→DWORD模板HP，官服有效216/216、type5 66/66对应，空值例外和值域 | I02接入首次共享HP；等级、攻击/防御、动态缩放未知 | [生物资料](../../implementation/scene/biology-combat-data.md) |
| 当前技能资料 | 目标模式规范化、基础CD十分之一秒、共享键、动态CD helper | 最终UI单位疑点、射程距离/攻击系数/普通公式表消费未闭合；普通技能仍拒绝 | [技能资料](../../implementation/combat/skill-combat-data.md) |
| 参考命中/防御 | 参数key直接装载vector槽、等级行选择、float32需求量、两层防御/闪避及signed16命中比较 | 当前key12缺失，不以0代替；当前等级行/效果语义仍需映射 | [命中参数](../../research/v15/v15-combat-rate-parameters-reconstruction.md) |
| 参考属性伤害 | 元素增伤/防御扣量、PVP普通怪早退/保留比例、随机下限1–5及取整 | 当前元素/效果/结果字段待映射，不当作已经实现成功伤害 | [属性伤害](../../research/v15/v15-attribute-damage-reconstruction.md) |

参考raw为`work/exports/v15-server_ff7e039fe330/reconstruction/batch-06/`；
当前raw为`work/exports/18.0.1.58_21b311448cd9/combat-data-20261008/`。
13336/13338分别预检并核对当前game.bin/参考ZoneServer完整SHA，查询窗口按端点串行，
没有握手失败、工具错误或服务输出截断。部分反编译窗口及空尾页明确登记，不能当大函数全部覆盖。
独立离线复核修正了Defence特殊7→11时实际用min等级查行，保留Crit/Dodge的原攻击方等级选择。

## I02：生物模板初始HP

实际改动5份既有服务端源码、3个已注册测试；不新增按怪物ID编写的逻辑或并行静态资料文件。
来源只读、原键/布局/样本校验保持；模板正uint32首次灌入共享HP，空/0/异常值记录原文并明确回退1。
S002459实体/26回退真实验证，受伤10后新观察者/视野重入仍130/140，出生线包与共享快照一致。
仅共享实例构造时使用模板，连接重登不复活已死怪；服务端重启仍创建新实例，死亡刷新尚未实现。

43份本批MCP响应无错误/服务截断，初始技能计划拆为实际执行的identity/fields两批，
未执行的合并计划不重复计数。源码及MCP完整性登记本批`batch-review-manifest.json`
与`batch-final-validation.json`；统一`uv run --frozen task check`退出0，54组服务端验证及辅助检查通过，
真实canonical分支执行记录在`work/tmp/v15-reconstruction-b06-check.log`。
I01的97份源码验证快照作为改动基线保留，不能再声称B06业务源码全程未变。
当前资料库、业务库和运行服务未修改，RMI线格式/注解未新增成功战斗；实机验收仍待用户方便时进行。
后续优先闭合普通技能的当前射程/攻击输入与成功结果，再接服务端命中、伤害、CD及死亡消费者。

## B07：普通技能闭环与生物属性来源

状态：2026-10-08至2026-10-09，四个研究分项已归档；原始查询与归档后代码实施分开登记。

| 分项 | 本批确认 | 当前边界／实施 | 报告 |
| --- | --- | --- | --- |
| 当前技能输入 | 原列40的非零门控、动态动作参数传递及vslot104调度锚点 | 未取得距离比较或原列56–62伤害消费者，普通技能仍拒绝 | [技能输入](../../implementation/combat/ordinary-skill-inputs.md) |
| 当前结果协议 | S8941线序目标／来源纠正，signed结果、表现flags与显式尾字段 | I03接入复用codec；跳跃字节不变，普通成功施法／HP事务待接 | [结果协议](../../snapshots/20261016/protocols/ordinary-skill-results.md) |
| 当前生物等级 | 原列9 byte→模板+D4→普通ActorData+12及level getter闭合 | I04接入共享初值；S36124+152保持原wire1，特殊两模板隔离；攻防未知 | [生物等级](../../implementation/scene/biology-attributes-and-level.md) |
| 参考生物公式 | 模板指针到基础HP／攻击／防御、equip恒0、1000倍率和互转、magic／melee共用攻击入口 | 模板加载／预缩放与当前攻防字段待映射；不套玩家成长表 | [参考生物公式](../../research/v15/v15-biology-attribute-reconstruction.md) |

原始当前目录`work/exports/18.0.1.58_21b311448cd9/combat-closure-20261008/`，
参考目录`work/exports/v15-server_ff7e039fe330/reconstruction/batch-07/biology-attributes/`。
实际34次查询：32成功、2份py_eval作用域NameError完整保留，随后同MCP显式循环补证成功。
13336／13338握手、样本完整哈希正常，端点窗口分别串行，无工具isError或服务全局截断。
初始的脚本失败不计作消费者缺失或MCP不可用；局部选取的代码页不当作大函数完整覆盖。

RMI已按当前证据细化8941各字段并登记36124的Field152部分语义，
完整表`work/exports/18.0.1.58_21b311448cd9/rmi-marked-combat-b07-20261008.csv`为
1140行／100项注解；原注册身份、方向与factory映射重新核验。
研究报告的“只读／未改代码”描述针对各研究窗口；归档后的I03／I04代码不据此假称未改。
统一验证、源码基线比较、查询完整性与最后文档哈希另记本批`batch-final-validation.json`。

## B08：出生位置、巡逻与空间审计

状态：2026-10-09，本批三个研究分项已归档。按用户要求，本批结束后打开本地游戏，
随后暂停持续研究，不自动开始下一批。

| 分项 | 已确认 | 当前边界 | 报告 |
| --- | --- | --- | --- |
| 当前巡逻资料 | 16个七列槽、绝对XY、原始键关联；mode3随机查位及非零gate筛选 | 已读链用于玩家地图导航，不证明NPC循环巡逻；等待/事件字段未映射 | [巡逻资料](../../research/impact/impact-patrol-policy.md) |
| 位置与视野 | S002459实体覆盖全图，出生锚点100内仅28个；98份B07源码基线一致；官服224出生/5723移动逐项复核 | 70条本地循环不等于官服AI；重叠布置、条件出生与事件未接入 | [空间审计](../../validation/scene-placement-spatial-audit.md) |
| 参考出生与AI | 实际出生锚点独立于生成中心/目标；普通游走夹在锚点附近；普通Patrol按cursor推进 | 首次绑定/启动、初始启用、数量与死亡补充仍缺消费者；不移用旧字段 | [出生巡逻参考](../../research/v15/v15-spawn-patrol-policy-reconstruction.md) |

当前raw为`work/exports/18.0.1.58_21b311448cd9/scene-placement-20261009/`，
参考raw为`work/exports/v15-server_ff7e039fe330/reconstruction/batch-08/spawn-patrol/`。
本批实际22项新MCP响应：当前13336的8项成功；参考13338的14项中10项正常完成，
保留1项作用域脚本失败及3项DWARF反编译失败。同MCP修正脚本、分页汇编补证，
Patrol完整265条、构造器267行；Update只读定向窗口，Loader没有完整恢复。
端点握手及完整样本身份正常，没有MCP isError或服务全局output_truncated；
有意分页不作完整大函数覆盖。空间审计只读现有SQLite/严格抓包，没有追加MCP。

原始坐标未被改成玩家出生点；视野、官服运行移动和条件布置应分开排查，
不能凭混合战斗抓包中的移动认定闲置巡逻，也不能直接猜原列14为停用开关。
本批更正两份源码中的巡逻注释，明确演示插值与玩家查位用途，业务算法/数据库/线格式未改。
最终`uv run --frozen task check`退出0，55组已注册服务端验证及辅助检查通过，
S002真实模板等级/HP及TCP视野重入/重登分支实际执行。
日志`work/tmp/v15-reconstruction-b08-check.log`；最新本地服务已启动并核对6545–6548监听。
本地登录器已打开；未保存密码，自动启动停在登录窗口，等待用户输入后进入角色验收。
源码/证据哈希及实际启动状态另见本批`batch-final-validation.json`。

## B09 / I05：RMI对照与生成、NPC交互改造

状态：2026-10-09，用户恢复持续目标并授权优先修正地图生成/AI，再接对话和商店开窗。
当前资料布局映射与本地候选资格已接入：S002391处基础演员、68处暂缓、41处候选怪物巡逻；
338静态物件/NPC不再因为路线引用或攻击目标标志而移动。
V15 `CAI::Init@0xA73A80` 已补到实际类型筛选、生成点路线绑定与Roam初始写入，
但不把旧虚类型或偏移复制成Impact字段。
原始证据、C#接入与实机边界见[运行修正](../../implementation/scene/scene-runtime-business-corrections-20261009.md)。

RMI全量注册对照：V15 ZoneServer样本含1212项网络RMI，其中面向PC的863项；
当前Impact客户端Login9、World139、Zone992，共1140项。
只按业务链独立闭合确认对应：10项确认、46项业务候选；
另有770项仅顺序区间候选、37项尚不能对应，不用于生产协议映射。
两版总量包含不同服务职责，不将1212与1140直接作功能缺失数。
完整计数、方向、样本与逐项索引见[RMI对照](../../research/v15/v15-impact-rmi-comparison-20261009.md)。

NPC原生简单对话与商店开窗已接入当前资料库，包含一次性菜单、出生视野、租约、
目标存活与距离检查；普通商人仍生成。条件/效果菜单暂缓，购买事务尚未实现，
未知购买请求明确拒绝且库存保持；见[交互协议](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)。
本批另确认旧ClientMobChangeAI与当前S38043都是观察者相关的攻击目标关系更新，
不能当作FSM消息；[生产与消费证据](../../snapshots/20261016/protocols/scene-attack-relation-update.18.0.1.58.md)分开登记。

统一`uv run --frozen task check`退出0；追加NPC取消和场景租约失效回归后，
56组`server:test`及项目文件检查再次退出0。检查日志在`work/logs/20261009/scene-business-*.log`。
完整S002五分钟审计在`work/exports/18.0.1.58_21b311448cd9/scene-business-20261009/scene-audit-verified.json`。
最新本地运行副本PID28092监听6545–6548，当前规范资料库启动前后哈希一致；
实机木箱/土堆、出生点与普通商人交互仍待复测，完整事件调度和战斗AI持续推进。
本批最终源码、证据、检查与运行状态清单为
`work/exports/18.0.1.58_21b311448cd9/scene-business-20261009/batch-final-validation.json`；
RMI完整候选表采用`comparison-v4`，保留前版导出不覆盖。

## B10 / I06：逐实体普通巡逻与原生变速

状态：2026-10-09。V15普通Roam完整控制、时间单位、步行/跑步来源与重复槽休息已还原，
当前Impact路线布局、AI原始引用、速度单位、出生/绝对变速消费链独立映射后接入C#候选。
`ScenePatrolController`由共享实例逐actor持有，取代统一速率的距离演示；
保留出生锚点、源槽顺序、重复/单槽、目标、速度和等待期限，晚入视野恢复同一共享状态。
原生目标仅在切换时下发，走跑变速先S57191 key2 float(速度×100)，出生仍float(速度)。

S002仍391基础演员、68暂缓；338物件/普通NPC在五分钟600次采样中始终静止，
42处普通怪观察到移动与休息；另11处普通怪无支持路线保持静态。
规范AI候选walk为2×41/4×1、巡逻速度资料回退0，重复/单槽不再被demo去重或MapGate错误筛掉。
57组server:test通过，包含单日无人观察与每10秒观察的一致性、原生速度/目标顺序和真实S002重入/重登。
统一`uv run --frozen task check`退出0；最后生产审计与实际运行副本由本批最终验证清单记录。
最新独立副本PID39648的健康接口ready、6545–6548监听和DLL匹配已核对；规范库SHA前后保持一致。

本批新增当前S57191与V15 ClientUpdateAttr业务对应，comparison-v5为11确认/46业务候选，
769顺序结构候选/37未映射，总863旧PC条目覆盖；当前1140与旧样本1212注册数保持。
普通战斗FSM、地形路径与外部首次Wakeup尚未闭合；当前Parameter70缺失，2秒休息是明确V15本地候选。
事件生成请求实际送MissionServer，col14启停、数量补刷和场景事件参数不据Zone入口推断完成。
报告见[巡逻运行接入](../../implementation/scene/scene-patrol-business-adaptation-20261009.md)、
[V15巡逻完整还原](../../research/v15/v15-patrol-runtime-reconstruction-20261009.md)与
[外部事件生成职责](../../research/v15/v15-scene-spawn-event-reconstruction-20261009.md)。
NPC简单对话和商店开窗沿用B09；本批实机速度、停止、动画和交互待复测。

## B11 / I07：普通Hunt、Return、模型尺寸与原生Stop

状态：2026-10-09。V15完整普通Hunt/Return、Guard、默认参数和选敌滞回分项已归档，
当前C_Ai前十列、Biology类别/完整ulong flags/范围、模型半径读取链独立映射。
`ClientModelBoundsCatalog`复用原规范库，m/n与r分开，原列8半径保留来源；资料库未改。
S44113 mode101经当前biology桥接取消模型移动和移动队列，补齐到点、等待、迟入视野与死亡Stop。

42处普通怪获得候选Profile；仅正数实际提交伤害形成明确本地hate，沿用V15距离权重与当前目标原始hate滞回。
Hunt读取共享玩家位置和Guid租约，尺寸加范围，到攻击边界停止并等待后续攻击执行。
目标死亡/离场/替换登录或警戒越界进入Return；返程保留HP与巡逻游标，粗delta只消费抵达后的Roam时间。
type2物件即使可损血也不取得AI，type3NPC、异常/特殊/事件路线不能通过受击绕过静态资格。
S002仍391基础演员/68暂缓，338静态、42巡逻且休息、11未支持路线；53个当前Runtime全部有效、ScanChance全0。

61组已注册服务端回归及`uv run --frozen task check`退出0；真实S002模板、Hunt完整目标、止动、AOI/重登分支实际执行。
首轮新Stop断言漏掉坐标量化，失败日志保留；修正为1/16单位后统一检查通过。
RMI comparison-v6重新生成和独立校验1140项注解与863项旧PC候选，保持11/46/769/37、105项注解，v5完整保留。
原生Stop新增当前消费证据，未凭旧算法新增消息ID或声称实机已通过。

实现与验证见[普通AI业务接入](../../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md)、
[控制器模块](../../implementation/scene/scene-ordinary-ai-controller-adaptation-20261009.md)、
[当前AI字段](../../research/impact/impact-ai-runtime-fields-20261009.md)、
[模型资料](../../implementation/scene/model-bounds-catalog-20261009.md)和[止动协议](../../snapshots/20261016/protocols/scene-motion-cancel.18.0.1.58.md)。
完整证据、源码、规范库与最新独立运行副本校验放本批
`work/exports/18.0.1.58_21b311448cd9/ai-motion-business-20261009/batch-final-validation.json`。

当前缺参数59/60，Guard0的45/75为明确V15候选；PlayerAiRadius1.5同样保留参考身份。
普通攻击/技能执行、导航、主动扫描、返程回血/buff/CD、死亡补刷与任务活动MissionServer消费者尚未接入。
NPC简单对话与开窗沿用B09并通过回归，复杂脚本和购买继续保留原生拒绝。
客户端停步/动画、地形、木箱土堆、出生点及交互显示实机待验，不以TCP回归替代。

## B12 / I08：返程HP、战斗输入与当前目标距离

状态：2026-10-09。SharedSceneInstance在Return完成计数严格增加、biology仍存活且候选skip恢复未设时，
通过已有CommitHealth恢复当前共享MaxHp；途中、死亡、未知策略不触发恢复。
不接动态MaxHp/BloodArmor/buff/CD，完整证据和验证见[返程适配](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md)。

当前Biology原17 word、18/22 DWORD已独立核装载并接typed输入，保留空值和原key/row/来源哈希；
业务间隔/攻防采用V15候选，完整间隔需要RecoverRate/效果，不因此开启定时扣血。
技能原40从实际构造器/虚表闭合到1403C1950的XY和尺寸比较，职业目录保留模式33归一、基础最大距离40和未命名41；
514条职业定义目标资料诊断0，21职业的初始登记规则保持，见[当前距离](../../implementation/combat/ordinary-skill-target-distance-20261009.md)。

V15普通Attack起手、动作切片到期、AttackResult与死亡提交分别闭合；
当前S219非FFFF起手进入模型/textkey回调，起手不消费Amount或提交HP。
结果正常缓存生产、当前命中/最终属性、模型资料与服务端伤害时序仍缺证据；
见[旧执行](../../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md)和[当前动作](../../implementation/combat/melee-action-presentation-20261009.md)。

S002仍391实体/68暂缓/338静态/42候选AI；生成审计新增63处多数量与候选容量合计574，
明确一placement一actor限制。14条正寿命布置全部未启用，保持暂缓；
死亡type36、0.5秒清理和Boss后30秒属于V15注销流程，不等于MaxAmount/Reborn调度。
Mission报告非空消费者与生成器liveCount/point分配仍待恢复，见[死亡生成](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md)。

62组注册服务端回归和`uv run --frozen task check`退出0；双TCP一次返程HP增量、AOI/重登和真实S002130→140实际执行。
规范SQLite SHA保持不变，comparison-v6及105项注解未改；B12归档时独立运行PID39508，ready与6545–6548监听、DLL哈希一致。
本批最终证据/源码/检查与运行验证保存
`work/exports/18.0.1.58_21b311448cd9/ordinary-ai-combat-business-20261009/batch-final-validation.json`。
实现总览见[普通战斗适配](../../implementation/scene/scene-ordinary-combat-business-adaptation-20261009.md)。
本批没有游戏客户端画面；原需求的木箱/土堆、出生点、返程动画、NPC对话和商店UI仍保留实机验收。

## B13 / I09：七项战斗输入、模型timeline与独立候选计时

状态：2026-10-09。当前Biology原19/20 DWORD及25/26 word已独立复核，
与已有17/18/22共同提供七项typed候选输入、各空值标记、client_id/client_key和完整source溯源。
Critical/Recover/CriticalDamage/Hit名称采用已读V15消费者候选；当前原24新增DWORD仍未知。
坏值仅使该combat profile缺失，基础出生、HP、等级与AI资格保持独立，见
[当前属性输入](../../implementation/combat/ordinary-combat-attributes-20261009.md)。

当前Motion.ini和BiologyList.ini原本已在规范库，新增只读分节Catalog和按选定picture关联的模型/timeline接口，
没有建立并行运行JSON来源。当前KFM路径到text-key cache的读取链已归档；
从BiologyList KFM文件基名关联Motion是明确的资料关联candidate，实际动作资格及family选择仍待映射。
S00253处type5源布置/22定义/14 picture/8 model key均找到模型；1020/1120各47处有基础timeline，
44处具备hit/end候选切片。m316的352/353/354缺hit，n419的361/363/365/367/369/371缺timeline；
1220/1320对这53处均缺，不把另一家族回退到1020，见[模型动作资料](../../implementation/scene/model-motion-catalog-20261009.md)。

独立`CandidateOrdinaryAttackTiming`已按V15 float32计算顺序、lroundf和signed低16位重建候选攻速，
当前模型float秒到旧整数tenths采用显式候选截断策略，输出不可变切片。
53处当前等级均≤100的定向审计可使用已读普通恢复率候选，未知高等级分母不硬填。
原序/等时hit保留，缺hit/end、非法选中时序独立拒绝；end后bow不再导致过严拒绝。
B13归档时候选计时没有接入共享攻击时钟、普通结果缓存或自动扣血；共享提交由下述B14补入。
当前玩家Defence/Dodge仍缺真实业务输入，DerivedField36/40保持中性，
见[最小适配方案](../../implementation/combat/ordinary-combat-adaptation-plan-20261009.md)与[B13接入](../../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md)。

生成资格保持391演员/68暂缓、338静态/42候选AI；63处多数量布置和574候选容量不转换成额外演员。
本地落点(466.198,437.207)旁158/159已生成前抑制；原BORN候选参照(515.188,298.706)旁
411/412、432/433原资料初始各一个启用、一个未启用，后续互换宏尚未执行。
两参照、启停枚举、宏作用域、Mission生成器数量/point分配及死亡补刷分别保留缺口，
不能把活动关联转为一律初始禁生，见[生成资格复核](../../implementation/scene/generator-eligibility-b13-20261009.md)。

RMI comparison-v6仍11业务确认/46业务候选/769条件结构候选/37未映射、105项注解，注册总数保持。
最终稳定源码的`uv run --frozen task check`退出0，64组server:test全部执行通过；日志
`work/logs/20261009/ordinary-attack-inputs-b13-check-stable.log`。
此前check-final只覆盖高等级known-nonpositive边界修正前源码，最终记录以stable重检为准。
新`scene-audit-v2.json`退出0，53模型/47基础1020/44切片及391/68/338静态/42AI保持。
B13更新前PID39508已核准确DLL、0个Established连接且无game；该批历史副本PID41876已核ready、6545–6548监听和stderr空。
该批运行DLL SHA-256为`9a6712181395669d66b36e6b2c1ae0059a7d1eec1344591c5d3ac65ee281c00b`，
referenceDB仍`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
完整证据以`work/exports/18.0.1.58_21b311448cd9/model-combat-resources-b13-20261009/batch-final-validation.json`为准。
简单NPC对话/开窗沿用B09，复杂条件脚本与商店购买继续待实现，没有把服务端回归当作实机通过。
原需求的出生生命周期、完整AI/战斗和真实客户端木箱土堆/动画/交互尚未全部验收，持续目标保持active。

## B14：独立近战候选、共享切片事务与自身HP发布

状态：2026-10-09。稳定源码最终统一check重检退出0，66组已注册服务端回归全部通过，包含canonical与药水TCP。
本批独立运行副本已更新为PID11896，B13 PID41876保留为上一批历史事实。
本批汇总见[B14共享攻击接入](../../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md)。

当前Biology原14装载已由`14120FDFC`整数读取和`14120FE01`DWORD+248写入独立闭合，
`WaveRaw/WaveWasEmpty`与原17/18/19/20/22/25/26共同提供八项typed候选输入及来源。
S00253处普通type5布置涉及22定义，原14均为精确空串、当前读取为0；不把缺失资料或未知效果回退为零。
独立`CandidateOrdinaryMeleeDamage`仅支持明确普通怪→玩家、低等级、EmptyCombatEffects和正常目标资格，
按实际float32、lroundf、signed阈值、随机范围/顺序及signed64暴击乘法还原命中、暴击和物理伤害候选。
非零Wave精度链、未知玩家最终Defence/Dodge/ValidLevel与复杂效果分支拒绝，不接固定命中或周期扣血。
定向计算器测试和格式检查通过，当前玩家最终Defence/Dodge仍未闭合；
已明确排除TipForCompareWnd和高级加成/穿透输入，见
[独立近战计算器](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md)与[玩家属性边界](../../implementation/character/player-combat-attributes-b14-20261009.md)。

`SharedSceneOrdinaryAttack`扩展同一实例gate内的计划能力：绑定源Entry.Incarnation、目标lease及实际命中切片deadline，
每次调用只提交一个有序cut，等时独立cut保留，重复/过期/跨实例计划拒绝。
目标死亡/离开攻击阶段/替换lease或源死亡取消pending，失效计划不能恢复；接口不循环补扣多个到期cut。
`CharacterCombatStore`在SQLite事务内验证owner/MaxHp并保存共享权威HP，保留其他JSON字段；
成功后复用`CommitHealth`生成实际增量与一次死亡事件。callback必须在commit前验证和构建匹配结果，
commit后throw或返回不匹配值不属于可回滚合同；正常SQLite提交前失败可保留切片重试。
这些接口没有接自动攻击调度，也不代替当前最终玩家属性、普通结果缓存和动画实机验收。
`ZoneSceneRuntime`集中发布own-player HP；`ZoneSession`药水成功提交后不再第二次发送同一HP增量。

当前事件研究闭合`1411FFE90`场景分节派发、`1411FBF20`event AST parser、宏分类和原参数保存顺序，
以及实际字符串头`141596600`→`1411FB0A0`born_area加载入口。
原biology列10/11和born_area前三列的整数布局已确认；RebornMonster/If_Monster等参数枚举、
运行比较/注册注销/延迟单位/作用域及born_area到实际出生选择仍未闭合。
因此411/412、432/433继续初始生成策略，不因parser存在而执行互换或永久禁生，
见[当前事件消费边界](../../implementation/quests/scene-event-consumers-b14-20261009.md)。

391基础演员/68暂缓、338静态/42候选AI与63处多数量/574候选容量保持；
comparison-v6保持11/46/769/37、105项注解与原注册总数，没有新增猜测RMI。
最终重检日志为`work/logs/20261009/scene-ordinary-attack-b14-check-recheck.log`。
本批`scene-audit-v1.json`退出0，53处/22定义均有八项输入且WaveRaw=0、WasEmpty=true，
53模型/47基础timeline/44切片及上述实体/AI计数全部保持。
刷新前已核旧PID41876的准确DLL、0个Established连接且无game；独立PID11896的ready、6545–6548监听和stderr空已核对。
运行DLL与构建SHA-256同为`4c46aaba1a1cfbe101cfbf729509bf11e63454af661123aa65b3d1aeb9cd41d5`；
规范DB仍为`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`，RMIv6与105项注解未改。
最终源码/检查/运行事实统一保存
`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-commit-b14-20261009/batch-final-validation.json`，
本批没有将TCP/离线检查计作实机攻击或交互验收。完整普攻/技能、事件启停、数量补刷与真实客户端交互尚未全部完成，持续目标保持active。

## B15：出生锚点、事件读取与死亡终态注销

状态：2026-10-09。统一check退出0、67组已注册服务端回归通过；独立运行副本已更新为PID20804。
B14的66组、PID11896和最终清单保留为上批历史，不能替代本批运行事实。

| 本批分项 | 已确认/已接入 | 保留边界 | 报告 |
| --- | --- | --- | --- |
| 当前SceneData | 实际GameData场景getter与两个EventMap读者闭合；只提取Transport的坐标/列表资料 | BornArea运行选择、placement事件触发、Reborn参数5/6及7/8、TriggerEvent180单位/作用域未闭合 | [当前消费者](../../implementation/quests/scene-event-consumers-b15-20261009.md) |
| V15Zone位置与身份 | 实际通过检查的XY保存为birth anchor；默认落地回调和死亡两段流程；入站pointIndex与actorId分离 | current碰撞/范围typed适配、Mission分配/补刷/启停缺口；不按最大数量直接乘出生 | [出生生命周期](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md) |
| 本地死亡终态 | 首次死亡绑定incarnation/sequence；普通500ms注销、Boss首次实际执行后30s；慢连接HP→Stop→Remove | 当前type5限定与V15时间/Boss候选；无Mission送达、奖励或补刷；journal只保留有限实例进程内 | [死亡清理接入](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md) |
| 当前玩家属性缓存 | 实际EquipmentWnd的防御/闪躲标签与控件闭合PData DWORD+36/+40，缓存分支按signed32显示并负夹0 | typed目标快照与最终属性业务仍待接入；本地点数/属性预览不当作服务端算法，本批无属性源码改动 | [玩家属性缓存](../../implementation/character/player-combat-attributes-b15-20261009.md) |

`SharedSceneBiologyLifecycle`在同一实例gate内维护清理阶段、不可变最终actor和ready记录。
死亡停止AI/巡逻、取消攻击计划；清理在共享clock更新时执行，Boss首次执行迟到100秒时继续保留到130秒。
ready通知按death sequence查询；未支持死亡不进入ready集合，当前所有有profile实体采用同一首次延迟，
保留按死亡顺序就绪的cursor不变量。player死亡不进入monster清理，不删除玩家lease。
`RetiredBiology`只用于已发状态补同步，不参与初始/AOI出生，有限实例不回收actorId。

新回归包括12个并发致死提交只一次死亡、499/500ms边界、断线不推迟截止、Boss实际执行时钟、
跨实例incarnation、未知资格/玩家隔离，以及晚连接终态HP0→Stop→Remove和新连接不复活。
本批没有接自动普通攻击、生成器数量、补刷、NPC阶段切换或14条inactive的正寿命布置。
391基础/68暂缓、338静态/42候选AI、63处多数量/574候选容量与53模型/47基础timeline/44切片保持；
新生产审计登记53处死亡清理资格、2处Boss候选。RMI comparison-v6与105项注解保持。

日志`work/logs/20261009/scene-death-cleanup-b15-check-first.log`；原始资料/审计/运行记录位于
`work/exports/18.0.1.58_21b311448cd9/scene-death-cleanup-b15-20261009/`。
更新前首/最终preflight核对历史PID11896的准确DLL、0个Established连接且无game。
新PID20804已核ready、6545–6548监听、stderr空、0连接；运行/构建DLL SHA-256同为
`aee08a9793881c03e111b31746454128684e4cdc5537c5ea6faae599b97f18bd`。
规范DB SHA-256保持`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
最终事实以本批`batch-final-validation.json`为准；没有客户端画面，不声明实机战斗、物件位置或NPC交互完成。
持续目标包括任务/活动/数量生命周期、完整AI/战斗与实机NPC对话/商店验收。

## B16：玩家目标缓存、最终属性候选与当前命中缓存

状态：2026-10-09。最终统一check退出0、70组注册回归通过；最新独立运行副本PID21996。
本批[接入总报告](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md)记录完整调用链和未接消费者。

| 分项 | 已确认 / 本地接入 | 仍缺部分 |
| --- | --- | --- |
| 玩家目标缓存 | B15当前+36/+40标签证据接入实际Zone registration/恢复receipt；class4 level1有来源baseline、不可变cache/revision；属性更新取消旧slice | 最终装备/效果计算、其它职业等级、ValidLevel/正常免疫觉醒资格及动态属性协议发布 |
| V15最终biology getter | 六项Final、P10/P11默认、float32乘除lround/caps已实现纯候选；审计显式空效果采用 | 当前算法实机差异、实时效果/实例资格和完整自动攻击；不把未知效果当0 |
| 当前S45144 | body20+4N、目标属性先更新、来源FIFO及hit/deadline消费；codec和独立回归 | 普通S219 amount、Field40/flags生产、动作关联及一次HP同步与呈现组合 |
| 当前模型关联 | 实际KFM读取NIF→模型加载链；8个当前原件NIF basename对应Motion，覆盖53处普通怪 | 补充规范库/资料接口、manager0x10置位、动态family与实例可播放资格 |

同值cache/HP-only提交不会取消pending，变更等级/cache在共享gate中提高revision并立即失效；新lease不继承cache。
SQLite恢复先构造receipt再commit，damage store补level0提交前拒绝，并有真实SQLite回归。
本批审计53处/22定义均有六项空效果候选Final，保持391/68/338静态/42AI、53模型/47基础timeline/44切片。
RMI comparison-v7保持11/46/769/37，全量1212/1140，106项注解；旧v6原件与B15清单保留。
最终检查日志`work/logs/20261009/ordinary-attack-b16-check-recheck.log`；运行ready、6545–6548监听、stderr空、0连接已核，
运行/构建DLL同为`d7de5bd6a4de4decec4699dc16764d097590ca5548dfcd334ba36226f292537f`，规范DB哈希保持。
最终事实由`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-cache-b16-20261009/batch-final-validation.json`登记。
没有开启自动普攻、活动阶段互换、数量补刷或宣称实机NPC/动画验收完成，持续目标active。

## B19／I15：当前玩家普通入口和进攻缓存

当前C31053已独立闭合实际玩家点击/命令/vptr/注册/writer，正文u32目标+byte Mode，
严格解析后统一拒绝；Mode1仍unknown，Mode2可非零目标，S1978不证明普通专用清锁。
当前人物面板两武器伤害、暴击、速度、爆伤/命中/治疗缓存字段完整映射，
共享profile成功提交更新独立进攻修订，不改变现有防御资格或重复发布HP。
V15玩家专用strict>、0.8请求冷却、物理重载、武器动作第一项及耐久已恢复；
当前目标Dodge、主武选择/EQWave/player timeline和耐久仍需映射，不默认0开启伤害。
Zone登记数量回包和文本转发已补读；NPC10218原col50六段且825不是Mission原键，
条件动作整支暂缓，不用任务引擎合成伪任务或先扣物略过事件。
RMI comparison-v10为1212/1140、12业务对应/46候选/768结构/37未映射、107注解。
统一check退出0，75组PASS且canonical未SKIP；新scene JSON与B18逐字节相同，391/68/338/42/32保持。
旧PID39016核0连接后刷新独立PID40332，ready/6545–6548/stderr空，运行/构建DLL同SHA065294…a5271。
本批证据、源码、统一检查、地图审计和独立运行副本以
[B19接入](../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md)及
`work/exports/18.0.1.58_21b311448cd9/player-ordinary-attack-b19-20261009/batch-final-validation.json`为准。
实机、玩家伤害、生成启停/补刷与复杂交互仍未完成，目标active。

## B20：玩家普通裁定、限时NPC资格与ShopWnd

状态：2026-10-09，纯玩家→普通生物裁定已实现，当前原生玩家伤害仍未启用。
min实际等级、strict signed16 `>`、0.25等级差、玩家无25%下限及独立float32运算顺序
均由B19完整V15 ASM支撑；纯输入不从未资格的主武器／目标Dodge／float爆伤中猜值。
独立复核给出固定输入结果54029的回归，错误合并乘除会得到54030。

当前391基础布置／574容量细分为物件38/138、NPC300/310、怪物53/126；
普通补满、死亡起算、31条零间隔及任务启停仍需Mission非空消费者。
当前col14非零只闭合到NPC地图列表资格；14条正寿命全为inactive type3，
未来启用还需独立限时NPC能力，不套现type5死亡清理。收尾时用户已提供MissionServer端点13339，
MCP实际模块／base／fullSHA核对通过，B21开始追踪缺失条件与数量消费者。

真正ShopWnd安装／handler及商品frame已闭合，S65429价格原word为特定价类的signed16附加百分比，
当前值0保留基础展示价；Service类别和购买结算仍保留其候选／未实现边界。
用户已进入现有B19 PID40332，10836→store151的实际对话／选择请求与服务回复归档；
界面显示仍需反馈，本批源码构建独立进行且未重启测试服务。
实施、最终验证与RMI导出见[B20接入](../../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md)。
最终统一check退出0、76个注册组通过，canonical未SKIP；comparison-v11仅更新S65429条件价格语义，
1212/1140、12/46/768/37、107注解保持，当前运行副本仍B19。
任务活动生命周期、完整AI／玩家伤害与原生界面验收仍未完成，目标保持active。

## 后续业务范围

B18归档时接入当前完整KFM正action、共享100ms自动普通攻击候选、owner/cache绑定SQLite提交、
有限journal与每view自身target/已知biology发布。32处候选、64正action引用；10处NoAttack AI排除。
391生成/68延后/338静态/42普通AI及五分钟出生/HP/等级/巡逻逐行保持，type2/3移动0。
新当前默认selector条件已区分DWORD120/QWORD112/byte304；显式正action候选不等待所有动态family writer。
新任务事件入口是Biology10218条件对白825→158/159资料链，旧Zone仅转发Mission CheckTrigger，仍缺启停执行。
该批comparison-v9保持1212/1140、11/46/769/37、106注解，无新增跨版本业务anchor。
玩家原生C59811仍拒绝、活动/数量补刷与复杂交互和实机未完成；目标active。
见[B18自动候选接入](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)，
最终事实在`work/exports/18.0.1.58_21b311448cd9/automatic-combat-b18-20261009/batch-final-validation.json`。

B17历史批次完成当前KFM规范入库与普通通知责任收敛，详见
[B17规范模型接入](../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md)。

| 范围 | 本地已实现/已确认 | 剩余边界 |
| --- | --- | --- |
| 当前模型资料 | 8份完整KFM及实际NIF/Motion key入同一canonical DB；53生成怪物静态映射确认 | 动态family0x10与实际动画注册/实例播放资格 |
| 规范库发布 | 核心schema5+模型扩展1；原始payload、字典、包来源；不可变既有资源、原子补库与重建保留ID/sequence | 不声称全6073模型或全部KFM版本支持 |
| 资料独立核对 | 214项core row/bytes/id/sequence改前改后完全一致；1,166来源和1,157,155记录保留 | 模型映射不赋予普通攻击资格 |
| 普通AI通知 | V15起手→DelayCut→HP→每cut FFFF；当前起手正常结束no-op、直接结果表现子集 | 候选flags生产、旧flight偏移、权威调度及每连接HP发布 |
| 当前效果结果 | Field40真实Enchant holder/主键；不把8条51245效果tick改称普通攻击 | 不伪造效果ID，不重复S45144/S53742 HP增量 |
| 验证/运行 | check0、71组PASS/canonical未SKIP；scene逐行391/68/338静态/42AI；最新PID38408 ready/0连接 | game/launcher实机、任务/活动状态与完整交互 |

最新canonical SHA-256`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，
运行/构建DLL`7c5e019c46046ec8f5b30edcb5440f94474876df5f095db8b30643fd45defdd8`；
B16数据库/运行记录为历史。最新RMI comparison-v8保持1212/1140、11/46/769/37、106注解。
最终逐文件事实在`work/exports/18.0.1.58_21b311448cd9/model-kfm-canonical-b17-20261009/batch-final-validation.json`。

按本批实际发现继续拆分批次，优先补消费者，不预设未知参数含义：

1. 属性/战斗：基础成长、派生getter、剩余命中/防御/元素/PVP helpers、资源消耗、技能学习与升级。
2. 世界/AI：仇恨累计与切换、刷新时钟、生成器启停、完整巡逻/守卫/返回与场景事件调度。
3. 任务/副本：原生条件和效果宏、目标计数、奖励提交、实例作用域、S101三王及S1001随机波次/门禁。
4. 物品/交易：通用穿戴映射、背包/仓库规则、强化/加工公式、掉落入包、商城购买/领取和复杂交易规则。
5. 源神：获取/编队/召唤、守护与装备效果、成长/洗炼及场景演员。
6. 其他服务职责：按可用样本和当前需求继续核对登录/角色、跨服务消息与持久化交接。

每批归档后分别登记“V15逻辑已确认、Impact字段已映射、本地已实现、实机已验证”。
未读分支列出具体下一入口，保持持续目标；B05后按用户授权改造共享场景与战斗基础。
用户已授权代为创建本地 Git 提交并推送到指定远程仓库；部署与发布仍按用户明确授权执行。运行服务按实际阶段需要处理。

B07／I03／I04最终`uv run --frozen task check`退出0，55组已注册C#服务端验证及辅助检查通过；
S002真实等级／HP与RSA／RC4出生、视野重入、重登分支实际执行，未SKIP。
日志`work/tmp/v15-reconstruction-b07-check.log`，最终源码及证据哈希见本批验证清单。
新增普通结果codec未进行实机伤害验证，普通技能仍保持原生拒绝。
