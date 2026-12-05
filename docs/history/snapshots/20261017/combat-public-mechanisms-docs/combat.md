# 技能、战斗与Buff公共执行

后续研究和接入遵守[V15参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)。本页保留既有实现的历史来源；仅有V15依据的数值与流程仍为待复核候选。

## 职责与公共流程

Game拥有已学技能、装备/永久属性、资产/材料资格；Map拥有在线施法/CD、目标/距离、HP、临时Buff/职业资源和实时结算。普通无资产技能只在Map短提交；耗材、换装或任务道具联动走Game/Map固定提案与共同完成。Archive只保存固定结果，不计算随机伤害。

施法按当前类型、flags、宏图、职业资源和能力形成完整预检/执行计划，保留准备、出招、命中、周期、到期、移除等真实阶段。未知宏、条件/参数、目标/动作或资源不足须定位诊断，不能跳过某个效果伪成功或加技能ID白名单。

死亡撤销Buff与其End子图必须显式使用同一当前场景时间，再按该时间准备原生通知，不能沿用效果运行时旧观察时间。[47941测试及恢复记录](../history/validation/whip-native-47941-20261017.md)复现了51354撤销后52912过期发布导致场景线程停止，时钟修复已在用户授权异常恢复后完整部署，五服务恢复健康；该恢复不代表先前其它职业的未测项已通过。

## 数值与贡献

Game由等级/点数、装备/强化/品质/套装、被动等来源生成永久视图；Map按当前Buff/控制/护盾与目标状态构造不可变攻防帧。公共伤害请求统一处理命中/暴击、元素/技能组、增减伤、护盾及HP实际变化，不在多个消费者重复随机、扣盾或扣血。临时/条件贡献按来源版本撤销，旧保存ACK不能覆盖当前状态。

当前字段布局与公式输入来自Impact；既有实现中源于V15的常数、精度、上下限、时间单位及特殊条件保留候选标记，不再据此扩展算法。C_Spell字段确认数、宏入口数和职业定义数不等于全部技能可用率；未确认字段继续按字典和原文诊断。

## 动作、时序与原生发布

动作使用当前模型KFM登记与Motion真实切片，不把sequence index当动作ID。显式动作可独立资格化，动态默认家族、无hit/end与回退各有边界。C31053普攻与C59811目标技能不同，客户端输入不含可信伤害。S219、S8941、S45144与S53742各有消费语义，不拿飘字代替权威HP。

准备/保持/蓄力、松开/中断、范围/弹跳和多段均复用能力与阶段状态。太刀我流停顿仍有样本研究边界；手里剑、圣剑、御神鞭、星天球等既有修复不推定所有组合已验收。命运选定断线修复统一空施法间隔、selector34准备和资格拒绝，已发布构建的真实连续施法仍待复测。

有时限保持的selector0/key0由同一规范行的bit36与单个正时限共同资格化，作为持续时间传给Timing，职业资源增量为0；不能因变量非空误判为未知职业资源。[施放门](../history/implementation/combat/whip-keeping-admission-fix-20261017.md)、[首命中与收尾](../history/implementation/combat/whip-keeping-lifecycle-fix-20261017.md)和[血能生产链](../history/implementation/combat/whip-caster-resource-fix-20261017.md)先后修复了资格/有序执行上下文及1084→3032纯资源自身子链阶段，后续真实Map已观察到血能正常增加和上限；这些记录不能替代完整玩法验收。用户最新实机指出快鞭乱舞重复读条、空范围取消和单目标问题，[范围持续修正](../history/implementation/combat/whip-keeping-area-correction-20261017.md)已替换此前单目标耗尽即结束的候选：有界target4/shape16且程度为空的整类能力按当前定义距离/组12映射圆形范围，命中键重选所有合格目标、同轮缓存各目标伤害，追击锚点只负责一次施法者位移。原生bit36循环只起手一次，续轮和重复保持输入不再重发读条；空范围/选中目标消失继续原绝对期限，新进入者可参与后续键。松开/控制/死亡/不同技能/退场与到期仍走公共收尾，费用、冷却与血能不重复接纳。最新实机发现起手后立即取消，[首段资源锚点修复](../history/implementation/combat/whip-keeping-first-impact-anchor-fix-20261017.md)纠正资源回执后混用原选中敌人与施法者范围锚点的公共身份校验。原八个最小场景补入真实Map同类首命中资源回调后，修改前复现同因取消、修改后全部通过；必要增量编译/单文件reuse及五服务完整依赖/认证健康核对通过。原输入敌人身份和资源一次接纳保留。最新[正常结束提示修复](../history/implementation/combat/whip-keeping-quiet-end-20261017.md)区分bit36正常Completed与真实Cancelled：前者复用当前S63186/reason10活动保持清理且不产生取消文本，后者保留reason0。范围八例与生命周期五例故障最小复现、必要编译/五文件reuse及完整五服务发布核对通过；本聊天用户已确认当前快鞭乱舞能持续释放且动作无卡顿，限本次测试角色；[与我流的对照](../history/implementation/combat/whip-tachi-continuity-comparison-20261017.md)核对了bit36保持入口与只起手一次、我流逐轮完整起手的差异。最新[47941真实协议验证](../history/validation/whip-native-47941-20261017.md)确认三木桩持续群伤、121005叠层、每次施法血能一次增量、reason10自然收尾及重复施放；客户端自然结束/松开后的红字和特效仍须画面验收，其它体型及组合待集中测试。

[破风横扫父伤害与顺序修正](../history/implementation/combat/whip-wave-parent-damage-order-20261017.md)取代旧纯发生器候选。按kind18及关联无动作直线投射物资格，将当前动作前段辅助键映射为一次发波阶段，父正式EffectKey保留完整本体伤害预算；同一计划先完成一次首命中资源接纳、同时发各独立子cast/S47988，再在后段横扫键走公共有序效果、护盾/HP/奖励链。子波仍按自己的长度/宽/速度推进，父完整原生动作只起手一次；没有技能ID成功分支。当前四体型2194原0.26秒前键/约1.18秒正式hit，经既有十分秒候选调度为0.2秒/1.1秒。基础/变体、单波/多波与四体型16个故障最小场景通过；乱舞投影后拒绝下一技能也经公共规范宏匹配修复，相关八个最小场景通过，未重放位移或放开未知宏；最终必要生产编译、五文件reuse及完整五服务依赖/健康核对通过。最新47941真实协议中，左专精正常授予后乱舞→横扫两轮均未误挡，每轮三波/九子伤/三本体及121010增加，波发射早于本体HP命中；客户端动作起点、变体父空时长与子同根持续时间、移动/碰撞/PvP及其它关联组合仍待验证；[旧发波实现](../history/implementation/combat/whip-wave-launch-correction-20261017.md)和原失败保留追溯。

法书基础幽能链已接源码：selector2读当前行增量，达到50生成，阈值有当前TextIndex5812说明；溢出归零、三项满队淘汰最早项源自历史V15参考，仍为待复核候选。selector3由准确队尾临时授予隐藏技能，继承已登记解放控制等级进入公共Formula，成功OnCast只消费一项。资源属于Map现有incarnation效果Owner，队列revision防止过期请求消费新队尾，状态经独立S37227公共观察出口发布。1021吸魂复用实际命中回执和公共HP提案，只恢复施法者HP。基础候选要求恰好五个互异技能；当前极意五行同组同根，生成条件/权重未确认，按资料组记录明确缺口，不按记录数赋权。主手与已有极意状态仅确认属于增益条件。公共技能映射对非零原66拒绝漏掉附加根的部分执行，原66..68受体/阶段仍缺证据。临时等级、溢出及抽样为候选，功能/主副武/中断/跨图重登与实机待集中测试，未部署。当前协议见[法书幽能与队列](../protocols/book-void.18.0.1.58.md)，最新证据与受影响范围见[极意条件与权重续查](../history/implementation/combat/book-void-mastery-generation-20261016.md)。

## 公用空中技能

已习得kind13/mask0、targetMode1、无伤害且根命令为单一滑翔或急降的能力，复用普通技能Formula/模型时间线、场景预约与提交、效果图和冷却出口；没有技能ID成功分支。翔天术/急降现已由原C41097自身施法入口接入，动作来自当前KFM/Motion；1809冲刺经过公共碰撞，1997/1996、2051移动贡献、1081疲惫子效果与2204冷却修饰沿现有公共效果生命周期执行。

滑翔先验证现存普通空中运动和新鲜高度报告，在真正接纳后把报告与当前租约、准确flight及本次施法绑定。当前651的hit约466ms，公共候选按tenths调度，不能在效果点重新要求250ms内报告。急降复用已有Jumping/Gliding，不要求新报告；重复滑翔、普通跳跃覆盖滑翔/急降、受控/失效来源均拒绝。自然估计落地、控制/死亡与退场清理共用来源移除，公用空中动作不触发武器攻击事件。

S47983按发送时刻投影当前高度/参数，活动快照补给已可呈现的实体，序号游标与状态标识避免每次观察重启物理。普通玩家完整外观/AOI仍是独立能力，未由空中快照补成完整多人实体呈现。当前水平碰撞与起跳支撑面估计继续作为边界，未恢复真实三维坡面/屋顶/水域落点；当前低等级时序准入不擅自扩成100级及以上冷却公式。源码、当前样本核对及待集中测试见[执行链闭环](../history/implementation/combat/player-glide-dive-execution-20261016.md)，未部署或实机验收。

## Buff、死亡与取消

Buff实例绑定来源、目标incarnation、周期/到期与贡献版本，移除/离场撤销准确来源。效果执行范围、观察缓存、恢复/过期发布和清场退休共用出口，不能留孤立计时器或因施法者离场无条件抹掉所有目标效果。AC生命周期对照中尚未实施的策略不写作本项目已实现。

[死亡Buff清理时间基准](../history/implementation/combat/death-buff-cleanup-scene-clock-20261017.md)已修正：死亡移除提案显式使用当前场景`elapsed`，使End子效果创建与通知准备同帧，避免沿用Runtime旧时间触发过期新增异常并停止场景线程。施法者/死亡目标、0/0.1/1秒子效果六个专项机制场景通过，有限时长守卫和准确拥有者退休保留；独立必要编译及生产文件reuse通过。已有授权恢复记录包含该修正，本轮只读核对五服务Ready，没有重复启停/部署；完整技能、现场准确子实例和原生实机范围仍独立待验。

死亡、技能终态、控制/移动打断与恢复分别在Map处理，相关资产提交由Game共同确认。当前只把实际支持子集的原生表现标清，附近复活不能代表所有复活方式完成。异常双方故障与真实UI按具体构建验收。

## 性能与验证

双手斧[本轮公共修复](../history/implementation/combat/axe-scythe-protocol-repair-20261017.md)按原值区分无动作自身效果与直接攻击，保留旋风斩原element及周期子根，补伤害型1999、51520附加51585、51541受治疗通道和shape9子爆发。原值/时序及真实场景专项通过，含两旋风实际周期伤害、近远/新生目标、51585和正常帧到期停伤；准确self-cut保护避免自身NoMagic误中断当前原子根，其余控制与后续施法门保留。当前运行版本51506仍被原生协议拒绝，源码修复尚未更新运行。[此前八项两轮及专精探测](../history/validation/axe-live-dummy-protocol-20261017.md)的伤害/HP、原失败及统计更正保留历史；其中S002公共死亡Buff异常已另批修复，最新五服务Ready不再沿用旧RecoveryRequired描述。52876连续次数及严重迟到后的周期预算延长仍有候选边界，原生图形客户端与完整Boss玩法待验。

[四职业组队47941集中验证](../history/validation/four-profession-party-protocol-20261017.md)已准备原生四人同场轮转、并行请求、死亡/复活、非法目标、离队新增益排除和退选重进矩阵。GM队伍设置复用Game/Map共同完成及既有公共成员判定，仅在进程内有效，不表示玩家邀请或持久化队伍协议。御神鞭、双刀、斧镰基础机制、公共伤害修正与死亡清理已有本轮定向结果，完整四人运行验收待集中测试；源码发布可按常规更新默认授权处理，实际运行版本和验收范围仍分别记录。当前运行版已取得御神鞭52551–52559各基础技能的出招及对应伤害/增益正例；鞭策有效根、未授予技能拒绝无消费，以及原生冒险之路正常授予53000/撤销52553后的1魂恢复853均经修正后的严格断言通过。2–5魂、全部专精和原生图形表现仍待验。

双刀的[公共链核对](../history/implementation/combat/dual-blade-public-chain-20261016.md)和[额外技能/层数续查](../history/implementation/combat/dual-blade-linked-back-stack-20261016.md)已接完整原始状态类型、施法者条件、周期组修正/闪躲上限、瞬影杀额外技能背后位移与产气共同提案、散华雪Reset旧ID层数条件和公共背击候选。当前参数与说明冲突分开记录。

[本次公共链续接](../history/implementation/combat/dual-blade-public-boundary-completion-20261016.md)按统一C/S边界采用bit45强制背击映射，既有倍率/取整源于历史V15参考，待当前依据复核，不再强追客户端裁定消费者。已确认的[原生背击表现](../history/research/impact/dual-blade-back-client-boundaries-20261016.md)保留：公共结果出口现在消费已结算BackAttack并发送0x400，保留普通橙色/暴击黄色优先、首段/后续Field57及已有伤害分片。迅影印记11109耗材复用Game/Map共同完成；队伍增益互斥、来源撤销与副武重置复用[公共职业效果生命周期](../history/implementation/combat/scythe-team-buff-lifecycle-20261016.md)，不再列作源码缺口。

[主武中心授予续查](../history/implementation/combat/dual-blade-center-grants-20261016.md)已从C_AdventureRoad原始key5/原7确认中心五项50368、50737、62343、51852、51854；修复普通被动2215投影缺失导致整节点挂起，AdventureRoad/WeaponExpert共用原解码与来源账本。头目攻防、印记替换51853、两技能组附加120517及51854→51855攻击叠层现已接公共链，不再列作缺生产/授予来源。当前附加参数7/7的既有概率/倍率解释源于历史V15参考，待复核，与说明5%保留差异；51853取闪躲3%/移动3%，51855按当前指定组5%/层、穿透100、五层/5秒/1.3秒冷却。来源撤销停止后续事件，已生成临时效果沿原寿命；没有按ID硬挂。该批Game/Map增量编译及三文件复用检查通过；数值、来源撤销、复杂时序与实机仍待集中测试，最新运行探测范围如下。

[47941木桩原生协议探测](../history/validation/dual-blade-native-skill-probe-20261017.md)已在现有五服务执行：51801斩切和51802十字斩有伤害回执，51804/51808/51809接纳并发布效果（印记观察到51853）；未授予专精分支的普通60级角色施放51810/51811，被`skill-learning-NotRegistered`拒绝。51803/51805/51806/51807首轮发包早于出生可见，复测因S002死亡Buff清理异常停止，只完成51802，四项仍无有效执行结论。51802另有`child51185: slot3: unqualified-passive-macro-selector`附加子链诊断。该次Map线程异常与入场EOF原证据保留；后续公共死亡时间修正及现有运行恢复见上文，不将修复机制六例通过补写成四项技能已复测。专精授予后正例、剩余技能及原生UI待验。

镰刀技能已核对当前资料与源码，详见[镰刀公共链与缺口](../history/implementation/combat/scythe-skill-integration-20261016.md)。主武根替换/75%继承、DOT、冰冻、次数盾与shape14地带已有公共入口；本批补关系模式7/8、友方召唤物治疗、1002公式即时HP、7005受击次数、1072指定类型亡灵攻击、有时限保持识别及当前bit27固定CD。后续[六选三与死亡保护补充](../history/implementation/combat/scythe-selection-death-protection-20261016.md)已接C40595资料驱动选择/永久快照、三个不同模板轮换与同组复召、三项候选出生效果/type204、主人3109条件、2052普攻间隔及2074统一HP消费/恢复/子效果；死魂复生与冥界庇护复用同一机制。狂魔之力原36耗材已确认复用现有CastItem共同完成/统一扣物链，[队伍增益互斥/副武重置清理](../history/implementation/combat/scythe-team-buff-lifecycle-20261016.md)已补按技能能力/准确施法来源撤销、旧受益者预约及真实Map清理提案与Game扣券共同完成，21条职业队伍资料共用；来源随离场撤销为本地候选策略，出生字段映射与模板等级仍保留候选边界。此前三批为源码接入记录；本次[47941木桩原生协议探测](../history/validation/scythe-native-dummy-probe-20261017.md)在现有五服务观察到魔魂弹、亡灵契约、极冰地狱的请求接纳和伤害；黑火袭出招但命中待拉开距离复测。魔魂弹附加52561选择器、38808亡灵51339的3201消费者仍有缺口；S002死亡Buff发布异常、角色2839退场owner未释放及网关降级挡住后续52505–52509，未测项不作技能失败或通过。仅清理已释放测试账号，保留真实owner；本轮未更新或重启服务，其余功能和实机待验。

百人混合战斗已执行限定主窗与精确资产/退休断言，但混合负载仍扩大无关角色延迟，公共计算/分配压力未解决。无关购买/保存不得阻挡实时战斗；真实耗材或版本依赖继续保序。后续验证以用户安排的战斗/移动混合场景为准，不以购买p95或编译宣告流畅。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [unified-attribute-producers-20261011](../history/implementation/combat/unified-attribute-producers-20261011.md)
- [法书幽能与虚空队列公共链](../history/implementation/combat/book-void-public-chain-20261016.md)
- [虚空的极意生成条件、权重与公共资格边界](../history/implementation/combat/book-void-mastery-generation-20261016.md)
- [unified-damage-modifier-completion-20261011](../history/implementation/combat/unified-damage-modifier-completion-20261011.md)
- [combat-priority-fixes-20261013](../history/implementation/combat/combat-priority-fixes-20261013.md)
- [five-service-skill-reserved-qualification-20261015](../history/implementation/services/five-service-skill-reserved-qualification-20261015.md)
- [five-service-mixed-combat-concentrated-test-20261015](../history/validation/five-service-mixed-combat-concentrated-test-20261015.md)
- [starball-cast-disconnect-20261016](../history/implementation/combat/starball-cast-disconnect-20261016.md)
- [whip-skill-integration-20261014](../history/implementation/combat/whip-skill-integration-20261014.md)
- [azerothcore-buff-lifecycle-comparison-20261014](../history/research/azerothcore/azerothcore-buff-lifecycle-comparison-20261014.md)
