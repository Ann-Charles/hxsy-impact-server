# 状态流水归档（截至 2026-10-09）

2026-10-09 文档整理前的入口内容归档。正文保留各阶段原有表述，
其中的“当前”、PID、哈希、数量、暂停状态及检查结果均属于原记录上下文。
查阅现有支持范围请从[当前状态](../../snapshots/20261016/project/status.md)进入；目录规则以[目录规划](../../snapshots/20261016/project/layout.md)为准。
本归档用于追溯，不继续追加新状态。

- 2026-10-09按用户要求接入巡逻mode0..6，统一check通过。S002巡逻/普通AI由42处增至53处，
  四处mode4均在五分钟审计中完成并解除一次移动无敌；普通NPC/物件保持静态。
  事件与联动物件执行仍待独立映射，运行服未重启、实机待验，见[全模式巡逻接入](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)。

- 2026-10-09商城连续购买的暂存延迟已定位为head/tail方向相反：购买实际0.894–2.935毫秒完成，
  后续订单被增量查询过滤，重开后集中显示。本地代码已按原生新到旧缓存修正，
  测试与运行更新状态见[商城暂存延迟](../../implementation/items/item-mall-pending-delay-20261009.md)。

- 2026-10-09用户更新目标为全量V15服务端业务／RMI归类、比对百分比与逐项当前结构适配。
  已生成[全量台账](../../research/impact/rmi-migration-progress-20261009-v2.md)：当前1140项和ZoneServer五表1212项逐条保留身份。
  PC业务对应确认12/863=1.39%，另46候选；当前107/1140=9.39%有注解，98个codec声明和62个实机子集独立列。
  源码显式C2S分支53/479=11.06%，包含拒绝，未注解1033项保持unknown，不称完成移植。
  MissionServer已登记294项，其中287项与Zone同类同编号，Central新增7项运行编号未知；
  两样本已链接登记去重1219项，仍不是整个V15服务端总量，旧内部接口不能直接作为Impact线包。
  B21数量／源槽／phase0补刷已接入，当前391定义／393演员，38物件与300NPC仍静态、68处暂缓。
  最终79组及统一check退出0，canonical未SKIP；独立审查发现的fade延期泄漏已修。
  最新运行PID28944，6545–6548监听、stderr为空，最新检查／部署以
  [B21接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)的最终验证清单为准。
  用户要求本轮收尾后暂停梳理思路；生成事件、普通攻击、NPC购买及其他业务仍未完成，
  后续恢复时以本轮报告和停止点继续，不在本轮展开新移植。

- 2026-10-09 B20新增独立纯玩家→普通生物裁定，strict>命中／暴击、min实际等级、0.25等级差和玩家float32物理顺序。
  普通请求仍拒绝，主武器／目标Dodge／时间与耐久／动作适配尚未完成；不把面板缓存自动当最终输入。
  生成容量细分为物件38/138、NPC300/310、普通怪53/126；普通补刷／零间隔仍缺Mission执行消费。
  当前col14的NPC地图列表非零门控与14条限时type3 NPC资格已复核，不套type5死亡流程。
  用户已进入B19 PID40332，真实10836→store151请求链路归档，ShopWnd实际handler另行确认；UI显示仍待反馈。
  comparison-v11仅补S65429条件展示价字段，1212/1140、12/46/768/37、107注解保持；旧v10原件未覆盖。
  最终统一check退出0、76个注册组PASS且canonical未SKIP，新增54029浮点顺序回归实际执行。
  本批未重启／部署进用户测试会话；具体实现、最终统一检查及证据清单见
  [B20接入](../../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md)。目标保持active。

- 2026-10-09 B19/I15闭合当前普通C31053正文5字节并接入strict parser/所有Mode拒绝，C59811仍是独立技能请求。
  新进攻快照保留两武器伤害/暴击/速度及float百分比原值，攻防分别修订；进攻变化不取消既有怪物cut。
  comparison-v10新增旧PC70→当前C31053业务对应，1212/1140、12/46/768/37、107注解。
  V15玩家strict>、独立0.8冷却/武器动作/耐久已还原，当前Dodge/主武选择等缺口继续hold。
  Zone新登记数量回包不检查HP；NPC10218六段脚本和825非Mission原键确认，条件选项整体暂缓。
  统一check退出0、75组PASS/canonical未SKIP；scene JSON与B18逐字节相同，391/68/338静态/42AI/32自动候选。
  新PID40332核ready、6545–6548、stderr空、0连接且无game/GM；运行/构建SHA
  `065294f89999a00a72555b34ded5a5d95afd813ed13b670ed1fc8278992a5271`，旧PID39016已按任务入口停。
  本批完整验证和运行副本以[B19接入](../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md)及
  `work/exports/18.0.1.58_21b311448cd9/player-ordinary-attack-b19-20261009/batch-final-validation.json`为准。
  原生成/移动策略保持；实机、生成启停/补刷、玩家伤害和复杂交互仍未完成，目标active。

- 2026-10-09 B18/I14接入普通AI自动攻击候选。当前canonical八份KFM完整解析190个action，
  七m模型有1020/1120；同源Motion时序/普通AI/低等级空效果资格最终32处，另10处NoAttack普通AI排除。
  LocalServer独立100ms timer共享调度，每演员每次至多一cut；owner/cache验证SQLite提交后写journal，
  每view只向自身target+已知biology发累计HP→S219，首次出现/新view/截断历史不重播。
  busy/locked保留原roll/cut；资料拒绝/坏profile隔离租约；type2/3即使误传普通AI也不能得到combatprofile。
  生产五分钟与B17逐行保持391生成/68延后/338静态/42AI，type2/3移动0，canonical完整SHA保持41ba…c0e6。
  新统一check第二次退出0、74组PASS且canonical未SKIP；PID39016已核ready、6545–6548、stderr空、0连接且无game/GM。
  运行/构建DLL同为`6477870ccb9f6b119ae773e98bdbf22be6ef8840ebfb986f70bc3d61286108e6`。
  comparison-v9仅更新S219实施/证据，1212/1140、11/46/769/37、106注解不变。
  新Biology10218条件对白825关联158/159，旧Zone只转发Mission CheckTrigger，不能当启停条件成功。
  当前玩家原生攻击C59811仍拒绝，任务/活动生命周期、数量补刷、复杂交互与实机验收继续active。
  见[B18接入](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)；最终清单在
  `work/exports/18.0.1.58_21b311448cd9/automatic-combat-b18-20261009/batch-final-validation.json`。

- 2026-10-09 B17/I13将8份当前KFM完整原字节、包来源和实际NIF/Motion映射补入唯一规范库，覆盖53个当前生成怪物。
  核心schema5保持，新增模型扩展1三个AUTOINCREMENT表及字段字典；214项core row/bytes/id/sequence逐项不变，
  已有1,166来源/1,157,155记录保留，重复导入Added0且canonical完整hash不变。
  新规范库SHA`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`；旧9908只作历史回滚归档。
  Catalog读取实际NIF basename，未归档模型仍候选，静态确认不赋予live family/播放资格；全量重建保留模型ID/sequence。
  新统一check退出0、71组PASS且canonical未SKIP；新5分钟场景逐行比对仍391/68/338静态/42AI，53静态模型关联确认。
  最新独立PID38408核ready、6545–6548、stderr空、0连接且无game/GM；运行/构建DLL同为
  `7c5e019c46046ec8f5b30edcb5440f94474876df5f095db8b30643fd45defdd8`。
  S45144 Field40确认为当前Enchant lookup；V15普通AI起手/DelayCut/HP/每cut FFFF结果无需合成效果ID。
  当前raw1/3/8表现与V15mask只能作候选对应，death bit4、flight offset、动态family和每观察者发布仍分别待验证。
  最新comparison-v8保持1212/1140、11/46/769/37、106注解，旧v7完整保留。
  见[B17规范模型接入](../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md)；最终事实在
  `work/exports/18.0.1.58_21b311448cd9/model-kfm-canonical-b17-20261009/batch-final-validation.json`。
  持续目标active：继续普通AI资格/发布、任务/活动生成生命周期及复杂交互，实机未验收，不开自动普通攻击。

- 2026-10-09 B16/I12接入玩家Defence/Dodge immutable cache：实际Zone注册和恢复profile receipt进入共享gate，
  仅class4/level1已登记本地baseline有资格；signed-negative/未知来源拒绝cache，已知0保留，原JSON和线格式兼容。
  HP-only/同值更新保持plan；cache或等级更新提高revision并取消未结算攻击，旧lease不继承。
  V15普通低等级空效果六项最终属性计算器已实现，保留float32乘除/取整；SceneAudit显式空效果假设，不给live攻击资格。
  当前S45144生产/属性虚槽/FIFO与deadline消费已闭合，新增codec；key0更新客户端HP，后续不能重复S53742同增量。
  当前8个选中KFM的NIF→Motion静态关联已确认，覆盖53处普通怪；映射入库/动态family/实例可播放资格仍待接。
  RMI注册1212/1140及11/46/769/37对应状态不变；comparison-v7注解106，v6完整保留，无新增旧端业务锚点。
  root与peer复核修正受控damage store level0提交前拒绝；最终统一check退出0、70组回归通过，canonical未SKIP。
  新场景audit退出0，保持391/68/338静态/42AI、53模型/47基础timeline/44切片与53清理资格。
  最新独立PID21996核ready、6545–6548、stderr空、0连接且无game；运行/构建DLL同为
  `d7de5bd6a4de4decec4699dc16764d097590ca5548dfcd334ba36226f292537f`，规范DB仍`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
  见[B16缓存/结果接入](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md)，最终事实登记于
  `work/exports/18.0.1.58_21b311448cd9/ordinary-attack-cache-b16-20261009/batch-final-validation.json`。
  活动阶段、数量补刷、完整自动攻击与NPC复杂交互/实机目标保持active；此批没有客户端画面验收。

- 2026-10-09 B15/I11新增普通生物死亡终态和延后注销候选：首次HP0绑定incarnation/死亡sequence，冻结移动、取消攻击计划。
  普通type5最早500ms注销；Boss类别4/11候选从首次实际清理执行起再保留30秒，迟到首执行不跳过保留阶段。
  不可变terminal供已显示连接补HP0→Stop→Remove；新连接不重生注销实体。进程内ready通知不等于Mission送达或奖励提交。
  当前S002保持391演员/68暂缓、338静态/42候选AI，53处有死亡清理资格、其中2处Boss候选；14条正寿命全部inactive，未放行。
  63处多数量/574候选容量及53模型/47基础timeline/44切片保持，数量补刷、活动阶段与普通攻击自动执行尚未接通。
  当前SceneData新读者只提取Transport目的地供坐标查询/地图列表；BornArea和placement事件触发、宏5/6与7/8及180单位仍未闭合。
  V15Zone补闭合实际出生锚点与默认落地回调；普通pointIndex来自外部入站，不能当Patrol.SourceSlot或本地数量分配器。
  当前玩家防御/闪躲缓存字段语义已闭合：实际面板标签/控件消费PData DWORD+36/+40；typed目标快照与最终属性业务仍待接入。
  没有移植客户端属性/点数预览作为服务端算法，也未改属性源码或开启自动伤害，见[当前玩家属性缓存](../../implementation/character/player-combat-attributes-b15-20261009.md)。
  见[B15死亡清理接入](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md)、
  [当前SceneData读取](../../implementation/quests/scene-event-consumers-b15-20261009.md)与[V15出生生命周期](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)。
  统一check退出0、67组已注册服务端回归通过；日志`work/logs/20261009/scene-death-cleanup-b15-check-first.log`。
  更新前已核历史PID11896准确DLL、0个Established连接且无game；新PID20804已核ready、6545–6548监听、stderr空及0连接。
  运行/构建DLL SHA-256同为`aee08a9793881c03e111b31746454128684e4cdc5537c5ea6faae599b97f18bd`，
  规范DB保持`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`，comparison-v6及105项注解未改。
  最终事实以`work/exports/18.0.1.58_21b311448cd9/scene-death-cleanup-b15-20261009/batch-final-validation.json`为准；B14清单保留历史。
  未将离线/TCP回归当作实机验收；木箱土堆、出生点、完整AI/战斗及NPC交互目标继续。

- 2026-10-09 B14新增当前Biology原14→DWORD+248的`WaveRaw/WaveWasEmpty`，与已有17/18/19/20/22/25/26共同保留八项typed候选输入。
  S00253处普通type5布置涉及22个定义，原14均为精确空串且当前整数读取为0；保留空值标记和原始来源，不把未知效果视为0。
  独立普通怪→玩家命中/暴击/物理伤害计算器已实现V15低等级、无战斗效果候选分支，定向测试与格式检查通过。
  非零Wave、未知目标属性/资格及复杂分支明确拒绝；当前玩家最终Defence/Dodge仍未闭合，没有从中性面板值猜映射。
  当前研究已明确排除TipForCompareWnd和高级加成/穿透作为该最终属性输入，见[玩家属性边界](../../implementation/character/player-combat-attributes-b14-20261009.md)。
  SharedSceneOrdinaryAttack新增实例持有的攻击计划，绑定源incarnation与目标lease，有序切片按deadline逐次提交，重复/过期/跨实例计划拒绝。
  CharacterCombatStore以共享HP为权威在SQLite事务内提交，成功后复用实际HP增量与一次死亡事件；失效目标或源死亡取消pending。
  ZoneSceneRuntime现集中发布own-player HP，ZoneSession药水路径不再第二次发送同一增量；未开启自动普攻或周期扣血。
  当前event宏parser、原参数保存顺序和born_area精确加载入口已闭合；参数枚举、运行执行/作用域和出生选择仍缺，不能据此切换411/432。
  S002391演员/68暂缓、338静态/42候选AI与63处多数量/574候选容量保持；数量补刷及任务活动生命周期尚未接通。
  RMI comparison-v6仍11业务确认/46业务候选/769条件结构候选/37未映射、105项注解。
  最终统一check重检退出0，66组已注册服务端回归全部PASS，含canonical与药水TCP；日志
  `work/logs/20261009/scene-ordinary-attack-b14-check-recheck.log`。
  本批`scene-audit-v1.json`退出0；53处/22定义都有八项输入且WaveRaw=0、WasEmpty=true，53模型/47基础timeline/44切片保持。
  更新前已核历史PID41876的准确DLL、0个Established连接且无game；已刷新独立PID11896，ready、6545–6548监听及stderr空已核。
  运行与构建DLL SHA-256同为`4c46aaba1a1cfbe101cfbf729509bf11e63454af661123aa65b3d1aeb9cd41d5`；
  规范DB SHA-256仍`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`，comparison-v6及105项注解未改。
  见[B14共享攻击接入](../../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md)、
  [独立近战候选](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md)与[当前事件消费边界](../../implementation/quests/scene-event-consumers-b14-20261009.md)。
  本批最终源码/检查/运行事实以`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-commit-b14-20261009/batch-final-validation.json`为准。
  木箱土堆、出生点、动作/交互实机仍待验收，持续目标尚未完成。

- 2026-10-09 B13/I09新增当前Biology原19/20/25/26，与17/18/22共同提供七项typed候选输入及各WasEmpty、原键/行/来源哈希。
  当前原24 DWORD保持未知；非空坏值按严格u16/u32隔离combat profile，出生、HP、等级和AI输入独立保留。
  当前Motion.ini/BiologyList.ini只读接口已接入，S00253处type5布置/22定义均找到选定模型；
  1020/1120各47处有基础timeline、44处可生成候选切片，3处只有start/end无hit，另6处缺timeline。
  BiologyList KFM文件基名关联Motion明确为candidate，不证明实际动画动作资格；另一默认家族不自动回退。
  独立候选攻速/切片计算已实现，53处当前等级均≤100仅支持定向候选范围，未知高等级分母保持缺口。
  B13归档时当前玩家Defence/Dodge和普通结果缓存/共享事件事务仍未闭合，没有按DerivedField36/40的58/49命名或开启自动扣血。
  S002391演员/68暂缓、338静态、42候选AI与63处多数量/574候选容量保持；没有新增批量出生或死亡补刷。
  本地落点(466.198,437.207)旁158/159不建actor；原BORN候选参照(515.188,298.706)旁
  411/412、432/433只创建初始启用阶段，后续任务/活动互换未执行，两处出生参照不可混同。
  RMI comparison-v6保持11/46/769/37与105项注解。B13最终稳定源码统一check退出0，64组server:test全部执行通过；
  日志`work/logs/20261009/ordinary-attack-inputs-b13-check-stable.log`，新scene-audit-v2退出0并保持上述实体/AI计数及53模型/47基础1020/44切片。
  B13更新前PID39508已先核对准确DLL、0个Established连接且无game；该批历史副本PID41876的ready、6545–6548监听及stderr空已核对。
  该批运行DLL SHA-256为`9a6712181395669d66b36e6b2c1ae0059a7d1eec1344591c5d3ac65ee281c00b`，
  规范DB SHA-256仍`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`；完整证据以
  `work/exports/18.0.1.58_21b311448cd9/model-combat-resources-b13-20261009/batch-final-validation.json`为准。
  木箱土堆、出生点、动画和NPC交互实机仍待验，持续目标未完成。
  见[B13接入](../../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md)、
  [当前战斗属性](../../implementation/combat/ordinary-combat-attributes-20261009.md)、[模型动作资料](../../implementation/scene/model-motion-catalog-20261009.md)、
  [候选计时方案](../../implementation/combat/ordinary-combat-adaptation-plan-20261009.md)与[生成资格复核](../../implementation/scene/generator-eligibility-b13-20261009.md)。

- 2026-10-09 B12完成返程后的共享HP恢复候选：仅活体biology、完成计数增加且未设skip标志恢复当前MaxHp。
  途中/死亡/未知策略不回血；双TCP各一次增量，AOI与重登保留，canonical兔子受伤130/140、返程完成140/140。
  当前原17/18/22 typed间隔/攻防输入已接规范库，53条type5布置/22定义全部可读；业务名称与单位明确V15候选。
  当前技能原40已闭合实际构造器/虚表和两actor距离；职业目录514条定义新增目标输入，诊断0，原41仍未命名。
  S002保持391实体、68暂缓、338静态/42候选AI；新增审计揭示63处多数量布置、候选MaximumAmount合计574。
  未复制额外演员或按刷新秒数复活；真正数量/位置分配和死亡补刷仍缺Mission非空消费者。
  普攻旧deadline/动作切片/HP提交与当前S219起手→textkey链分别归档；完整命中/普通结果缓存生产仍缺证据。
  62组server:test和统一check通过，规范库SHA未变，RMI comparison-v6的11/46/769/37与105注解未改。
  B12归档时独立运行副本PID39508核对ready、6545–6548监听和DLL一致，stderr空；没有游戏客户端画面验证。
  见[本批接入](../../implementation/scene/scene-ordinary-combat-business-adaptation-20261009.md)、
  [返程HP](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md)与[当前距离](../../implementation/combat/ordinary-skill-target-distance-20261009.md)。
  完整攻击/技能、导航、生成数量/补刷、复杂NPC脚本与商店购买事务继续待接；简单对话/开窗回归保持通过。

- 2026-10-09 B11普通被动Hunt/Return已接入42处候选怪，当前资料类型、完整ulong flags、范围与模型半径独立映射。
  仅正数实际伤害创建本地hate，共享玩家位置/Guid租约决定目标；返程保留HP、源槽和抵达后的时间余量。
  type2可攻击物件仍静止，type3NPC及特殊/事件/异常路线不获得追击AI；S002保持391演员/68暂缓/338静态。
  当前S44113 mode101用于到点、休息、攻击等待及移动中死亡止动；HP先发、Stop在Remove前，迟入视野补齐最终XY。
  61组server:test和统一check通过，真实S002 Hunt/Stop/AOI/重登回归实际执行。
  comparison-v6、1140项标记表及独立校验通过，仍11确认/46业务候选/769结构候选/37未映射、105项注解，旧v5保留。
  最新独立运行副本PID19932已核对ready与6545–6548监听，DLL与构建一致；当前规范库完整SHA保持一致。
  见[普通AI接入](../../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md)、
  [当前AI资料](../../research/impact/impact-ai-runtime-fields-20261009.md)与[原生止动](../../snapshots/20261016/protocols/scene-motion-cancel.18.0.1.58.md)。
  Guard默认45/75及玩家尺寸1.5明确来自V15候选；当前Parameter59/60缺失。
  普通攻击/技能、导航、返程生命/效果恢复、死亡补刷及任务活动消费者仍待接入。
  NPC简单对话与商店开窗回归保持通过；本批没有游戏客户端进程，动画、地形与交互实机待验。

- 2026-10-09 B10普通巡逻已替换演示循环：S002仍391实例/68暂缓，
  38物件和300普通NPC五分钟600次采样均静止；42处普通怪按独立目标、速度与到点休息推进。
  当前AI原键与C_Ai候选walk/run已接规范库，41处walk2、1处walk4，巡逻资料速度回退0。
  重复槽/单槽保留、启动与休息候选明确；晚入视野从共享当前位置恢复目标。
  原生变速S57191 key2使用float(速度×100)，出生直接float；目标切换发送完整移动而非每tick小步。
  RMI对照更新为11确认/46业务候选，其余769结构候选/37未映射；注册总数与方向不变。
  57组server:test与统一check通过，真实S002模板/AOI/重登测试实际执行；
  最新运行副本PID39648已核对ready与6545–6548监听，规范资料库SHA保持一致。
  见[巡逻接入](../../implementation/scene/scene-patrol-business-adaptation-20261009.md)和
  [变速协议](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)。
  完整战斗AI、地形导航、任务/活动生成器仍未实现；当前参数70缺失，休息2秒为明确V15候选。
  Zone事件入口实际跨MissionServer，未闭合消费者前保持条件布置暂缓；原生实机表现尚待复测。

- 2026-10-09 恢复V15对照改造，基础出生与自主移动资格已分开。
  当前S002由459条关联布置编译391演员，68条未启用/条件或无效布置暂缓；
  38物件和300普通NPC五分钟坐标保持，41处普通怪允许候选巡逻。
  暂缓条目没有建立共享演员，普通商人保留；按名字/ID过滤未使用。
  当前字段布局已映射，col14候选启用语义、完整任务/活动调度与战斗AI仍有缺口，
  见[运行修正](../../implementation/scene/scene-runtime-business-corrections-20261009.md)及
  [出生策略证据](../../implementation/scene/scene-spawn-eligibility-policy-20261009.md)。
  原生NPC对话与商店开窗已接入，只消费当前资料库可解释的简单菜单；
  交互校验已出生视野、有效场景租约、目标存活、距离与一次性选择。
  `uv run --frozen task check`通过，追加取消/租约失效回归后56组server:test和项目文件检查仍退出0。
  最新运行副本已启动并核对6545–6548监听；当前资料库文件SHA-256前后一致。实机尚未复测。
  见[原生NPC交互](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)；条件/效果菜单和普通商店购买仍待实现。

- 2026-10-08 V15业务分批还原B03补到MaxHP/Attack/Defence最终合成与取整、
  完整奖励/仅经验队友两组名单及最终XP门槛，场景生成点MaxAmount/RebornSeconds与独立实体寿命，
  以及部分技能资源增加、阶段能量/材料消耗和打断清理。
  基础成长填值、其他奖励/职业资源、独立补刷排期及当前字段/消息映射仍待恢复。
  显式13338 MCP核验同ZoneServer完整样本哈希，92份服务端源码未变，统一检查通过；
  本批仅研究归档，未新增运行功能或实机验收，见[分批还原进度](server-reconstruction-progress.md)。

- 2026-10-08 V15业务分批还原B02补通普通仇恨/首次归属/切换滞回、Zone出生位置/登记/死亡上报/注销，
  AttrBase/AttrBasePlus及宏3002 HP命令、master冷却/施法门控/保存恢复与部分中断。
  普通刷新时钟仍在外部消费者，DBAgent离线调整、其余效果宏及当前字段映射未恢复；
  不把本地视野重入当刷新，不把已研究算法当本地已实现功能。
  显式13338 MCP核验样本，当前92份源码仍一致，统一检查通过；仅追加研究/差异文档，
  未修改运行服务或数据库。分项与后续消费者见[分批还原进度](server-reconstruction-progress.md)。

- 2026-10-08 V15业务分批还原B01已归档普通装备属性/指定项强化/套装，
  buff来源/等级/层数/互斥/计时/回滚，普通怪死亡/延迟奖励/XP/掉落及施法/技能冷却算法。
  原始查询通过显式13338并核对完整模块SHA，失败反编译用分页汇编补证；当前字段映射及本地接入另列状态。
  源码92份复核无变化，统一检查与文档检查通过，本批只做研究；持续目标继续。
  下一批优先奖励归属/仇恨写入者、刷新生成器及实际效果宏，见[分批还原进度](server-reconstruction-progress.md)。

- 2026-10-08 当前实现与V15已做逐模块源码审计：普通战斗主链、动态属性、怪物FSM和副本运行层差距大；
  普通装备格位目前只确认三个新手模板，穿脱/强化未连接服务器属性重算，buff仅覆盖持续回血日程。
  背包事务、当前协议、药水HP提交、商城订单/领取和SQLite持久化可保留。
  商城规则/强化加工概率费用、旧端登录规则和完整任务/副本宏尚未系统对照，不给还原百分比。
  源码起止92文件哈希一致，统一检查通过；见[实现差异审计](../../research/v15/v15-implementation-gap-audit-20261008.md)。

- 2026-10-08 用户明确V15参考边界：已读清的实现逻辑、算法、状态机和调度可直接供C#重建参考；
  数据结构、字段、资源ID及协议必须按当前Impact客户端与规范资料库适配。
  按模块记录源码逻辑还原、当前字段映射和接入状态，完成映射后可先接入候选逻辑，实机差异再调整。
  约定见[服务端参考与适配](../../snapshots/20261016/project/server-reference-policy.md)，本条记录研究及实现原则。

- 2026-10-08 V15参考包的野外、副本和战斗配置对照完成：当前S002有333条事件与旧包完全相同，
  S101三王、S1001随机波次及结算挡墙可对应；怪物→AI→技能→效果关联有结构证据，
  公式表180×22字段已经存在当前库。用户指定13338后已通过独立MCP核验ZoneServer输入哈希，
  首轮实际代码确认技能拥有/职业/武器/状态/冷却、服务器施法调度、二维射程及范围目标筛选，
  服务端随机命中/暴击和伤害公式、实体HP扣除/死亡回调，以及普通怪技能选择、追击和越界返回路径。
  特殊技能、完整公式/资源消耗和Boss结算仍需逐项验证；V15证据不直接作为Impact算法或协议。
  MCP辅助工具支持显式端口，默认Impact13336保留；未修改游戏服务端/数据库或运行外部程序。
  见[代码职责](../../research/v15/v15-combat-server-authority.md)与[研究汇总](../../research/v15/v15-runtime-research-summary.md)。

- 2026-10-08 装备强化已实现本地规则：单次/批量、潜力保底、绑定、材料与金币同事务提交，
  阶数/潜力/倍率持久化并重登同步。SQLite业务schema8配置表每2秒校验并热加载不可变快照，
  默认概率10%/5%/1%、失败不降阶、20次潜力保底；`strengthening:config`提供独立调参入口。
  MCP核对C64136、S64776、S28001、S30580与实例掩码；当前规范资料库的新手防具及普通/高阶/进阶/专用卷已对照。
  测试含迁移、热加载、拒绝、扣款、并发、回滚、原生TCP回复顺序与重登；未重启运行服务或修改实际业务库，初次启用需重启。
  实机强化、潜力爆发兑换、完整战斗属性叠加待验；规则和边界见[装备强化实现](../../snapshots/20261016/project/equipment-strengthening.md)。

- 2026-10-08 职业技能：已从当前资料库核对21个武器职业，整理普通/类型18共514条定义及主/副武等级。
  MCP确认技能窗口的未习得来自登记值表；本地双手斧一级入场现按官服完整登记6项，
  狂斩/横扫斩之外保留跳跃、二段跳、追击、召唤/收起源神。统一检查与部署记录见
  [初始技能下发](../../implementation/character/player-initial-skills.md)，[全职业清单](../../research/impact/profession-skill-catalog.md)。
  37组C#回归及统一检查通过，11:11本地服务已更新；业务表内容部署前后核对一致。
  重登后技能面板仍待实机确认；高等级自动习得、其他职业初始登记值及普通战斗效果尚未实现。

记录日期：2026-10-08。以下内容来自环境检查、官服网络诊断和用户授权的客户端数据定位。

- 用户授权下载其他版本公开服务端作为基础业务参考。本轮原发布帖能核实的公开基线仍为
  V15/V15.001.01.16，另有“18职业、觉醒135、强化+30”内容改包线索，不能等同更高引擎版本。
  已取得342MiB参考包并通过MEGA MAC及全部ZIP CRC，归档到
  `work/samples/aurakingdom-v15-server_ff7e039fe330/`；包含AI/技能公式/buff/掉落/任务、
  866份场景.ini和三个PostgreSQL备份，六类服务为Linux ELF，未发现完整工程源码。
  未运行外部程序或导入SQL，具体小版本仍仅有发布者说明，包内独立确认待验证；
  当前Impact协议和资料证据继续以18.0.1.58为准，见[公开服务端参考调查](../../implementation/combat/public-server-reference-20261008.md)。

- 用户指出官服礼包和其他页面更多；核对同版本旧官服抓包确认三币种5,835条上架目录，
  另有S46230的780组福袋内部资料。本地目前仅按静态模板归类，尚未还原这些附加内容。
  具体额外页面待用户提供名称，事实与范围见[官服商城内容差异](../../implementation/items/item-mall-official-content-gap.md)。

- 登录器新增可选“记住密码”：成功注册/认证后使用Windows DPAPI CurrentUser保存密码密文，
  绑定区分大小写的账号；下次打开自动填入隐藏密码，取消勾选或修改账号立即清除密文。
  旧配置、损坏密文和配置大小限制有明确恢复行为；自动启动仍经服务端密码验证，票据不持久化。
  `uv run --frozen task check`通过，含17组登录器加密/WinForms事件与44组服务端回归，
  日志`work/tmp/remember-password-check.log`；登录器构建0警告0错误，PID37136已重新打开。
  密码输入由用户操作完成后保存，未设置默认密码；本轮服务健康接口仍ready。
  实际账号注册/密码登录游戏与用户重开后的自动填入仍待操作确认，见[本地账号](../../snapshots/20261016/project/local-accounts.md)。

- 13:10本地账号注册与密码登录已部署，schema5→6新增凭据表，原账号ID/角色/物品/商城/任务等
  逐表数量与行内容哈希部署前后一致；没有设置默认密码，首次密码由用户在登录器注册时输入。
  备份为`work/runtime/sqlite/backups/local-accounts-20261008-131037.db`，只读核对
  `work/exports/18.0.1.58_21b311448cd9/local-accounts-20261008/runtime-before.json`与`runtime-after.json`。
  账号区分大小写、1–32位ASCII字母数字，密码8–128个非控制字符；使用PBKDF2-SHA256随机盐哈希。
  旧账号同名注册补密码并复用归属，重复注册不能覆盖，登录不再自动开户。
  HTTP账号服务仅127.0.0.1:6545，密码通过后签发10分钟单次票据，由原生SDK回调传入C8第二字符串；
  固定token/C1免密/重复C8/伪造或过期票据拒绝，不归档含凭据载荷。
  43组C#及统一检查全部通过，含HTTP→C8→World选人、旧角色保留、负例及并发消费；
  日志`work/tmp/local-accounts-check.log`，全工程/登录器构建0警告0错误。
  运行服务PID35452，6545/6546/6547/6548均监听，health=ready、stderr为空；
  DLL SHA-256为`8192663f9470fc05304a824a8b48e00a939a336daab4169278f4ccd0678a1545`，
  日志`work/logs/20261008/local-server-131040-368.out.log`。
  13:10新版WinForms登录器已打开，当时密码和票据不写配置；随后新增可选加密记住密码，见上条。
  真实注册/密码登录游戏尚待用户操作确认。
  Login C1/C8注解与完整1140项/96注解表`rmi-marked-accounts-20261008.csv`已更新。
  使用与实现边界见[本地账号](../../snapshots/20261016/project/local-accounts.md)。

- 11:34–11:35用户入城闪退，转储与13336 MCP确认模型路径在RVA0x3CAC7B读取空group7。
  新增时装group1使模型合成分支生效，S4480遗漏了原生展示依赖kind1/group7；官服同版本也有空32槽group7。
  已在编码层补齐缺失group7，显式已有记录保留且不重复，不新增业务容器或重置物品/角色。
  统一检查通过，含41组C#及穿脱/重登TCP回归，日志`work/tmp/town-crash-fix-check.log`。
  11:56服务已更新，PID38288，三端口监听且stderr为空；11:57独立游戏PID40180已重开。
  服务DLL SHA-256为`7b9cae5c561824bc780b224a3c74b052319a9647dabc1eadfb1caa18bf0c7ce1`，
  日志`work/logs/20261008/local-server-115612-781.out.log`。
  业务库已备份且部署前后逐表数量/内容哈希一致；修正版真实入城及模型显示仍待验收。
  RMI注解和新完整表`rmi-marked-town-crash-fix-20261008.csv`已更新；见
  [入城崩溃定位与修正](../../research/impact/client-town-crash-20261008.md)。

- 11:33按用户要求启动当前构建的本地服务、简易登录器及独立游戏副本。
  服务PID38588，127.0.0.1的6546/6547/6548均已监听；启动stderr为空。
  runtime服务DLL的SHA-256为`9c84cad65b0cbf796924beb31076841c4f985e5d2cbae71639e89c30ee854fd9`，
  日志`work/logs/20261008/local-server-113338-118.out.log`。
  登录器PID40328，游戏PID27152，路径为`work/runtime/client-local-48ee607dab63/game.bin`；
  本次确认进程启动，不据此验收药水、时装或角色界面的实际表现。

- 用户将药水buff图标、倒计时、绿色回血数字及使用持久化的实机验收留到晚点；
  [待测步骤](../../snapshots/20261016/protocols/item-use.md#待实机验收药水buff-与回血数字)已记录，当前均未验收。
  后续进入时装穿脱接入阶段，继续保留NPC/怪物行为实测的延期安排。

- 时装穿脱已接入当前资料库：type31–36与已确认part共同解析kind1/group1，
  头/脸/身/背/武器分别为slot1/13/2/4/5；按体型位掩码、等级上下限、职业和确定的武器参数检查。
  既有角色幂等补group1容器，不重发初始物品；穿戴、占槽替换、拖脱和自动找空背包格卸下均在事务内提交。
  右键卸下的group/slot双65535转换成实际地址再回复；背包满或条件不符失败且不改实例。
  S45251成功确认已由MCP证实会刷新自身模型，随后S17962同步真实格位，重登S4480保存独立时装组。
  `uv run --frozen task check`全部通过，包含40组C#回归，日志为`work/tmp/costume-check.log`。
  4项既有RMI注解已补实现范围，完整标记表仍为1140项/96注解，最新产物为
  `work/exports/18.0.1.58_21b311448cd9/rmi-marked-costumes-20261008.csv`。
  本轮未主动重启服务或游戏；模型、隐藏外观及重登显示留待实机测试。
  副职业武器适配、group2、染色、限时、穿戴自动绑定和其他玩家外观广播尚未接入；
  未确认的原列16/17非零条件与多值武器参数拒绝穿戴。
  见[时装证据、实现与待测步骤](../../implementation/items/costume-equipment.md)。

- 后续按用户要求补上药水buff与绿色恢复数字：13336 MCP确认 S17501 添加/刷新、S28356 移除，
  剩余时间按100毫秒单位编码，效果ID/来源键与业务实例ID分开。已接入提交后添加、原效果刷新、
  最后恢复后移除及重登剩余时间同步，不重置原始10秒期限。
  S53742只更新实际HP；独立S219以flags0x200/直接动画FFFF呈现绿色数字，发送上限截断后的真实恢复量。
  当前固定HP家族按资料复用，无逐药水ID分支；Field58/60等未闭业务字段保留偏移名和明确本地基线。
  新增协议、事务状态、重连/过期/刷新与TCP消息顺序回归；
  `uv run --frozen task check`全部通过，含35组C#回归及辅助工具、pre-commit，
  日志为`work/tmp/buff-healing-rmi-check.log`。
  RMI语义注解与完整标记表按当前样本绑定，分别标记线格式、业务语义、代码支持与实机状态；
  完整表1140项中有96项注解、1044项未标记；96项中线格式89项确认、7项部分确认，
  业务语义5项确认、88项部分确认、3项未知。原始注册/工厂映射保留不改。
  本轮不重开游戏，图标、倒计时和绿色数字实机效果仍待确认；其他buff家族、驱散与官服完整叠加规则未实现。
  见[buff协议](../../snapshots/20261016/protocols/buffs.md)、[恢复表现](../../implementation/combat/healing-presentation.md)及
  [RMI注解表](../../../protocols/rmi-semantics.18.0.1.58.json)。

- 用户报告GP/LP铺提示关闭；MCP确认它们检查S34943的独立索引2/3，本地此前均为0。
  现将AK/GP/LP三个入口启用，GP/LP商品目录及币种交易尚未配置；实机切换待确认。
  统一检查通过（含31组C#检查），10:30本地服务已更新，业务库已备份且前后数据数量一致。
  证据与范围见[GP/LP开启状态](../../implementation/items/item-mall-gp-lp-open.md)。

- 按用户选择完善背包，继续暂缓 NPC/怪物行为实机调试。现有移动、拆叠、合并、丢弃与实例持久化保留，
  新增资料驱动的物品使用：当前23种固定 HP 持续回复模板由使用字段、目标/施法条件、完整效果列表及冷却解析，
  不为每种物品编写分支。10534按效果35001登记10次每秒50HP，共享组1冷却6秒；使用时不立即加500HP。
  普通 C21783 接入，C5016仅解析/同步并全部拒绝，未知效果不扣物。
  业务 schema 5 原子保存扣物、共享冷却与恢复进度，HP tick同事务推进；重登补算、同效果刷新和满血拒绝为本地策略。
  31组 C# 回归、辅助工具与 pre-commit 的 `uv run --frozen task check` 全部通过，
  日志 `work/tmp/item-use-check.log`；包含 TCP 拒绝/冷却/定时HP、并发与失败回滚、时间边界及schema4→5存量迁移。
  本轮未主动重开本地游戏；真实右键使用仍待验收。
  用户随后询问施加buff：当时只有服务端恢复状态，没有向客户端下发buff附加/刷新/移除消息，
  buff图标、持续时间展示与冷却UI均未接入；不能称完整buff系统已实现。后续应按效果ID统一接入生命周期。
  见[使用数据](../../implementation/items/item-use-data.md)与[使用协议](../../snapshots/20261016/protocols/item-use.md)。

- 商城分类后续修正：MCP及当前中文表确认101为限时优惠、148为新品上架，早期推荐/全部命名错误。
  已按七个常规主分类及原生子页签归类，page不再全部固定1；完整模板覆盖与交易流程保留。
  统一检查通过（含27组C#检查），10:16服务加载目录版本35732、14,513条商品；
  七个常规分类覆盖14,507种模板，新品展示6项。重启前业务库已备份，既有账号/角色/库存/钱包/订单保留；
  客户端重新登录后的分类显示待确认。
  证据及本地归类边界见[商城分类](../../implementation/items/item-mall-categories.md)。

- 商城后续接入当前规范资料库：`C_ItemMall`及中文表提供14,507种有效模板，2条类型字段异常保留原文并跳过；
  当时完整目录与6项展示分批发送，分类命名与分配随后按上条修正；价格为可配置本地测试策略。
  库存查询可识别商城模板，定义不再写死。
  统一检查通过，09:45本地服务已加载14,513条展示记录，版本4938，既有业务数据保留；实机完整目录显示待确认。
  验证与边界见[商城资料库接入](../../implementation/items/item-mall-database.md)。

- 2026-10-08 本地测试商城已实现目录v2、一次性账户测试点数、购买扣款、待领取增量查询及领取入包；
  钱包/订单由schema 2→3迁移新增（当前业务库另含任务的schema 4）。统一检查通过，含24组C#测试；
  09:24本地服务已加载商城，09:26真实客户端购买与领取请求均成功，订单和库存已落库。
  商品、余额和领取的界面显示仍待确认，未实现充值/赠送/活动商城，见
  [商城交易与领取](../../snapshots/20261016/protocols/item-mall-transactions.md)。

- 目标：Aura Kingdom Impact / 幻想神域：源神启动。
- 现有服务端工程：C# / .NET 8；数据库：Microsoft.Data.Sqlite / SQLite；客户端资料库与业务库分开。
- 官方安装目录：`F:\GAME\hxsy\AuraKingdom_Impact`。
- IDA 当前输入：`F:\AI\hxsy\work\database\gamebin\game.bin`。
- 当前文件版本：`18.0.1.58`；PE AMD64，64 位（2026-10-07 重启后 MCP 输入哈希复核）。
- 当前 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- IDA 数据库报告路径：`F:\AI\hxsy\work\database\gamebin\game.bin.i64`；当前磁盘仍有分离的会话文件。
- IDA MCP：`http://127.0.0.1:13336/mcp`，端口固定为 `13336`；必须使用 MCP。此前的连通结果不能替代每次开始分析前的检查。
- 端口未开放或 MCP 握手失败时必须通知用户，并停止依赖 IDA 的操作，直到连接恢复。
- 工作区已存在本地登录/角色服务端原型；客户端静态资料入库与登录协议实现分别记录，不混用验证结果。
- 2026-10-07 官服网络诊断发现安装目录已更新至 `18.0.1.58`，当时 IDA 输入仍为 `.57`；重启后 MCP 确认已打开 `.58`，工作目录仍保留原位，未由本地登录器移动或覆盖数据库。
- 官服标题画面连接中断已按例行维护结案：用户提供公告，10 月 7 日 14:00–17:30（GMT+8）全服维护，覆盖本次测试时段。临时代理诊断脚本与 Task 入口已移除，历史材料见 [网络诊断](../../research/impact/official-login-network-20261007.md)。
- 2026-10-07 已按用户请求定位 NPC、物品数据：主表为 `C_Biology.ini`、`C_Item.ini`，由 `packageindex` 映射到 `nfs/` 容器；已解压并导出名称索引。
- 新建部分样本快照 `work/samples/18.0.1.58_21b311448cd9/`，含可执行文件、资源清单与四个选定容器，完整哈希清单见快照 `manifest.json`。
- 早期协议分析使用 `.57`，SHA-256 `a787a9306bf5d1db497ec4376390a10da2e803517515eb43b4e914e0a9ad13da`；历史导出保留。重启后的 `.58` MCP 证据写入 `work/exports/18.0.1.58_21b311448cd9/`，不能沿用 `.57` 地址。
- 辅助工具入口：`uv run --frozen task client:data -- --sample <快照目录> --output <空导出目录>`；详情见 [客户端数据位置](../../research/impact/client-data-tables.md)。
- 2026-10-08 全量资料入库完成：规范文件 `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5；180 份游戏资料、11 份表现配置、975 个场景，206 张资料表、1,157,155 条记录，全部 42,625,678 个源字段与原始字节独立复核通过。所有用户表改为自增 id，原始客户端键另存 client_key/client_id，服务端查询保持原始 ID；989 条地图场景关联完整。服务端 08:19 已切换新库，业务文件哈希及记录不变；三个旧资料库已核实来源一致并删除。见 [全量资料入库](../../research/impact/client-reference-full-import.md)。以下早期 schema/路径/未入库描述为历史阶段记录。
- 已建立独立客户端资料库 `work/runtime/sqlite/client-data.18.0.1.58_21b311448cd9.db`，四张表共 106,008 条原始记录，C# 导入和独立 Python 复核均逐条验证 ID 与全部字段一致。
- 客户端原始 ID 直接保留，中文文本按类别与 ID 关联；与业务库分开，资料查询接口仅用只读连接并核对样本哈希。入口为 `client:db:import` / `client:db:verify`，见 [资料库分离决策](../../snapshots/20261016/project/client-reference-database.md)。

- 2026-10-07 后续按用户请求定位任务、地图、源神：`C_Mission.ini` 3,391 条、`C_Node.ini` 989 条、`C_Partner.ini` 178 条，连同相关成长/对话/组合/远征等配置共 40 张表导入新的 schema 2 资料库，140,616 条 ID 与全部字段经 C# 和独立 Python 逐条复核。
- schema 2 资料库：`work/runtime/sqlite/client-world-data.18.0.1.58_21b311448cd9.db`，旧库未覆盖。中文表首组确认为布局元数据，新库单独保存；初版四表统计中的 106,008 包含两个元数据组，真实数据为 106,006 条。
- 用户反馈 JSON 合表不便查询后，已重建 schema 3 资料产物 `work/runtime/sqlite/client-world-data.18.0.1.58_21b311448cd9.relational-v3.db`：40 张独立实体表、993 个展开源字段、140,616 条记录完整比对通过；已确认物品数值提供 INTEGER 筛选列并建索引。未知含义保留原列号；字段字典与 SQL 示例见 [字段化结构](../../snapshots/20261016/project/client-data-query-schema.md)。运行中的服务端和业务库本轮未切换。
- 2026-10-08 按用户要求将普通技能 C_Spell（18,135 条、87 源列）与效果 C_Enchant（68,061 条、63 源列）纳入新 schema 4 资料库 `work/runtime/sqlite/client-world-data.18.0.1.58_21b311448cd9.relational-v4.db`。当前 42 张实体表、1,143 个源字段位置、226,812 条记录全部字段逐项复核通过；新样本由两个同客户端/索引哈希的已登记快照组装，未改旧快照、旧库或运行服务。入口新增 `client:data -- --preset world-skills`，见 [技能入库](../../research/impact/client-skill-database.md)。
- 随后按用户要求改为每版本一份资料库，固定路径 `work/runtime/sqlite/client-data.18.0.1.58_21b311448cd9.db` 已完整导入复核，服务端启动入口已更新；导入工具同版本补表通过临时构建、完整验证和原子替换发布，拒绝丢表或改变既有来源。旧 29 表库和 relational-v3 库已删除；运行中服务端使用的旧世界库及 IDEA 占用的 relational-v4 库暂留，待重启确认和断开连接后删除。检查通过（17 组 C#），日志 `work/tmp/client-single-db-check.log`；业务库仍独立。
- 2026-10-08 按用户要求盘点当前 .58 提取/入库缺口，核实 180 份主要资料资源（包含 49 份中文资料）：42 份已入库，5 份已提取未入库，其余 133 份未正式导出入库，其中 20 份尚未恢复表名。另有 11 份表现/模型配置。发现 T_Spell_cn 17,948 条、T_Enchant_cn 67,286 组尚未入库；后者 ID 146983 两个原始组相同，现有唯一 uint32 主键规则需要单独处理。已验证场景原文导出扩大为 S001/S002/S003/S101/S201，共 5 个；975 个关联场景均未入库。完整清单和来源边界见 [资料覆盖盘点](../../research/impact/client-table-coverage.md)，本轮盘点未改变资料库内容。
- 早期场景定位样本为 `work/samples/18.0.1.58_21b311448cd9_tables-20261007/`，历史阶段仅导出 S001/S002/S003；当前全量快照为 `18.0.1.58_21b311448cd9_all-data-20261008`，989 地图节点关联的全部 975 个场景已入库，字段语义分析仍按证据状态区分。

- 2026-10-08 全量入库后只读核对：90,189 条生物布置中 90,063 条关联当前定义；MCP 确认原列 6/7 为 X/Y、缺巡逻键时回退本行 X/Y。区分白石神殿各模式模板，建立事件对象关联候选；C_Level 一级数值及跳跃效果 880/820/1250/1500 提供新线索，完整属性公式和跳跃单位未闭合，本轮未改运行参数。见 [入库后的语义核对](../../research/impact/client-reference-full-import.md#全量入库后的语义核对)。

- 2026-10-08 按用户授权接入 S002 本地生物/NPC 运行策略：只读加载459条有效布置、455条巡逻，27项来源问题为11条缺生物定义和16条缺巡逻。S36124生成/S34024淡出/S44113普通移动的线格式与当前MCP分派及官服边界已闭合；兴趣范围100/140、上限128、type3多点循环速度3、tick500ms、重进等待2秒均为可调整本地策略。实例使用独立signed负数域，模型另由M/N规则解析，颜色白色、倍率1；微步累积到客户端移动阈值后才发。统一检查通过，含23组C#测试，日志 `work/tmp/scene-entities-check.log`；完整解决方案构建通过，09:24新服读取资料成功且6546/6547/6548监听正常。真实模型显示、地形巡逻和淡出重进等待用户验证；事件条件、战斗和刷新调度仍待实现。见 [场景生物实体](../../snapshots/20261016/protocols/scene-entities.md)。

- 09:26 的真实连接完成入场并生成首批28个对象，用户确认模型可见、分散在出生点周围。只读复核首批28个XY全部不同，bbox为X372.033..540.139/Y344.263..503.904，均在初始100单位兴趣范围内；客户端MCP确认36124直接定位至传入XY，走动日志也记录兴趣范围随角色更新。巡逻、头顶名称和快速淡出重进尚未单独获得用户确认。另核实出生包+56为朝向，+48为垂直偏移，API与协议文档已更正，默认包字节不变。

后续字段语义、NPC 分类和全部地图出生点解析仍待进行。物品定义查询已接入背包模板、堆叠上限和初始装备校验；
任务进度、源神实例等业务写入流程仍待实现。

- 2026-10-08 用户报告本地怪物没有敌对关系、不能攻击。13336 MCP及当前官服数据确认：
  C_Biology原列11→S36124可选+100，224/224精确匹配；+116 bit0→actor949→virtual392，
  普通地图及技能入口将其用于攻击目标判定。本地原先均缺省0。
  已接入资料原类型及type3 NPC/类型5怪物/类型2机关的已观察关系状态，其他类型保留原值并关闭攻击位；
  不改自身阵营、固定byte52或ActorFlags，也不将静态原列12复制成运行flags。
  C18447另作为严格u32目标选择/清除报告处理，不冒称施法请求或发送未经确认的ACK。
  目标识别与伤害、仇恨AI分别处理；类型策略、字段证据及实机边界见
  [生物目标关系](../../implementation/scene/scene-target-relations.md)。统一检查通过，含26组C#测试，
  记录为 `work/tmp/scene-target-check.log`；包括HP之后交互字段的bitmap/精确位序、
  原始列与表现分类相异时的门控、未知类型、u32目标报告及合成TCP先入场再下发生物关系状态。
  09:52完整解决方案构建无警告/错误，本地服及独立客户端已重开；真实目标表现等待用户验证。
  新服日志 `work/logs/20261008/local-server-095219-488.out.log`，未接入通用技能伤害、死亡和主动仇恨AI。
  随后用户确认怪物出现敌对光标，反馈“普通npc也可以”但行为逻辑混乱；NPC具体交互尚未逐项确认。
  按用户要求暂缓这类实机行为调试，待其方便测试时再恢复；当前不据此验收全部NPC/怪物关系和行为。

## 本地登录与角色服务

- 已实现 loopback 6546/6547 的 C# 登录/角色原型、6548 Zone 连接骨架、RSA/RC4 与 SQLite 角色持久化；合成 TCP 流程验证通过。
- 已通过 IDA MCP 确认 SDK 登录、跳转、名字检查/创建、外观与分段角色列表的线格式，详见 [协议记录](../../snapshots/20261016/protocols/login-characters.md)。
- 已新增 WinForms 简易登录器与本地 SDK 回调桥接库，构建入口 `launcher:build`，窗口入口 `launcher:run`。
- 重启后通过 `.NET Process.Start(game.bin)` / `UseShellExecute=false` 实际启动 `.58` 本地副本并完成 RSA/RC4；显式加载器返回 1038 的根因仍未知，它不是本地登录器当前入口。
- `.58` MCP 确认 UI 在 `Native_Login` 返回后清登录标志，桥接已改为同 UI 线程延后回调；命令行 `-a/-p` 会同时启用另一自动登录建连，已改为仅传 `EasyFun`，本地身份由 SDK 回调提供。
- 已补充加密握手后的服务器主动消息 3（u32，默认位模式 `0x40E33333`），它触发客户端发送 SDK 登录消息 8。2026-10-07 17:28:53 的真实运行日志已确认消息 3 → 8，用户截图确认 Local Impact 列表。
- 初版服务器列表状态为 0，客户端显示“停机”；按 `.58` MCP 将状态设为 1、进入字段设为非零，用户随后确认进入角色创建界面。
- 17:36:38 真实客户端发送创建消息 `27094`，业务库已保存角色（slot 0、职业位图 4、外观 32 字节）。当时自动选角 `5749` 后未处理，用户确认创建后卡住。
- 已完成官服参考采集：第一轮新建角色后入城，但过滤器漏掉角色/场景主机；第二轮重登刚建角色，完整捕获三段新 TCP 建连与双向数据，用户确认进入城镇。详见 [官服入场抓包](../../research/impact/official-initialization-capture-20261007.md)。
- 已离线恢复第二轮三段连接的密钥，解出 672 条消息；SDK/服务器列表格式与两次 22 字节跳转资料交叉校验通过。Zone 首条客户端消息实测为 56142。多数初始化字段语义仍待分析，见 [解密证据](../../research/impact/official-capture-decryption-20261007.md)。
- 随后已实现本地选角 `5749 → 56472 → 6548`，ticket 绑定账户/角色/目标端点且单次使用；Zone 接收 `56142` 后发送该端点的 `12767`，触发客户端空请求 `43672`。同号 World/Zone 消息类不同，不能混用处理器。
- 18:40:17 用户确认本地重登选人正常，点进入后停在加载；服务日志和游戏 main.log 均确认进入 127.0.0.1:6548、Zone ticket 验证成功并收到 43672。角色列表职业数组已按 `.58` MCP 修正为 `[classMask, 0]`，当时尚未实现完整场景初始化。见 [World / Zone](../../snapshots/20261016/protocols/world-zone.md)。
- 18:49:41 第二次旧实现复测仍停在加载；三分钟后 Zone 超时。后续已按 `.58` MCP 和解密流接入 28745、十二轮有序资料响应及 15433 后的 55735；角色身份/姓名/职业/外观使用本地 SQLite，地图 2/S002 来自已整理的静态资料。19:27 的真实入城结果另见下方记录与 [场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)。
- 官服安装目录连接配置已恢复，本地启动使用独立运行副本；使用与证据见 [本地登录器](../../snapshots/20261016/project/local-launcher.md)。

- 19:27:38 实机完成 12/12 初始化，19:27:42 收到 15433 并发送 55735；用户明确确认进入场景，最小入场已通过实机验证。
- 后续按用户要求接入角色进度及背包：同职业一级等级/HP/已观测标量，30 格普通背包与三件已观测护甲；
  schema 2 迁移保留角色，初始物品只发一次。物品模板和堆叠上限来自只读客户端资料库，见
  [一级属性](../../implementation/character/initial-character-profile.md)及 [背包协议](../../snapshots/20261016/protocols/inventory.md)。
- 初始化 57005 已发送 26 个已观测零值扩展属性；4480 发送本地持久化装备，初始三件护甲来自同职业观测。
  空容器注册已对齐：57168 的 group 0/4/5 各 21 格、54013 的 group 0 为 100 格、7429 的 group 0 为 40 格，
  8383 除普通背包外还发送独立 group 0 / 21 格附加空容器。不复制官服赠礼或私人物品实例。
- 20:03:31 打开人物面板卡退；转储与 `.58` MCP 确认 capability 133 缺失导致 wrapper 为空。
  本地 60647 stage 2 已发送 `133 -> [1]`。修复后用户明确确认人物面板与背包能打开，见
  [卡退定位](../../research/impact/client-panel-crash-20261007.md)。
- `work/logs/20261007/local-server-201846-360.out.log` 已记录至少两次真实客户端 C54095 的事务提交。
  这证明请求到达服务端并提交，不代替画面中的槽变化和重登后的持久化验证。每个角色的 Zone 连接现有独占保护。
- 已实现 S8825：十二轮初始化完成、收到 C15433 后，在 S55735 前仅发送一次。基础速率按客户端复制函数缩放，
  三项 float 100 是用户指定的本地百分比策略；用户随后确认三项显示 100%，但移动和鼠标镜头仍无响应。
  显示验证不等于运动已恢复，也不称全部属性已对齐。
  消息对象 +72/+76 等未明确业务名的字段仍为暂定值，见 [派生属性基线](../../implementation/character/derived-stats-baseline.md)。
- 已实现 C46982 → S65238，确认认证角色的请求源 XY；未实现地图碰撞、其他玩家广播或坐标持久化。
  上述失败运行中未收到 C46982，不能据 ACK 实现声称真实移动已通过，见 [移动协议](../../snapshots/20261016/protocols/movement.md)。
- 20:53 统一 `uv run --frozen task check` 通过：11 组 C# 测试及 pre-commit、Python、RC4 搜索、解密、转储检查。
  后续属性显示反馈已收到，控制问题按下方证据定位。
- 20:56:47 日志已有 S8825 / S55735，以及客户端 Game ZoneIn Finish / MigrationDone Finish；
  UI 仍能发请求，但人物不能移动、鼠标不能转镜头。`.58` MCP 确认 GameControl `0x140317860`
  在 `0x14031796C` 检查自身移动组件 ActorFlags 的 `0x10000`，有此位即提前返回，
  同时跳过鼠标镜头与键盘方向处理。该位来自 4038 的加载状态，MigrationDone 不负责清除此位。
- 官服同一连接初始 S63709 的自身 flags 为 `0x01010000`，C15433 后的 S63709 为 `0x01000000`，
  独立尾 byte 均为 4。本地对齐初始 flags 后遗漏这个更新，保留了阻断输入的状态；
  这是静态路径与官服顺序共同确认的原因。现已接入 C15433 → S63709（仅清 `0x10000`）→ S8825 → S55735，
  保留其他 flags，重复完成不重复发送。后续用户明确确认移动与镜头均恢复，见
  [输入门控](../../implementation/combat/control-input-gate.md)与 [场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)。
- 21:08 统一 `uv run --frozen task check` 再次通过，当轮 12 组 C# 测试。新增独立线格式检查及 TCP 回归：
  持久化初始 flags `0x21010000`，加载完成包仅清 `0x10000` 得到 `0x21000000`，
  保留其他位且先于 8825 / 55735，重复 C15433 不重发。合成通过不代替实机控制恢复验证。
- 21:09 重开后的实机确认移动与镜头可用；随后进入城镇附近时移动再次停止，但镜头仍能转。
  `work/logs/20261007/local-server-210941-432.out.log` 记录 158 次 C46982 和 158 次 S65238，
  21:11:17 的 C51826 kind 4 与停止移动相邻。`.58` MCP 确认 `0x1404EB482` 先置组件 +1448
  的 `0x10000` 动作待响应位，`0x1404E8C60` 因此禁止移动；它不是 ActorFlags +120 的加载位。
- 已接入 C51826 严格 15B 载荷解析。kind 7 按已有偏好报告路径只记录；场景准备完成后的其他未实现动作
  返回 S1978 `[u32 requestId 51826, u32 context 0]`，客户端原生路径清动作待响应位并回到 idle。
  context 不称为已知错误码，未实现动作不改变角色进度。kind 4 已确认由快捷动作 2 及 Vendor Start/StallUI
  路径使用，不能据此前点过商城归为充值商城。用户已确认新拒绝响应下操作后能继续移动，见
  [玩家动作](../../snapshots/20261016/protocols/player-actions.md)。
- 21:25 统一 `uv run --frozen task check` 全部通过，共 13 组 C# 测试；记录为
  `work/tmp/player-action-check.log`。新增 TCP 回归覆盖 kind 7 入场报告
  不打乱 ready、kind 4/5/6 分别收到 S1978 后仍可确认移动与操作背包、角色进度不变。
  拒绝响应不等于动作或商城功能已实现；用户已实测确认操作后可以继续移动。
- 最新实测：动作拒绝后可继续移动；人物面板的名字、等级及 HP 已有真实资料，
  左上角 HUD 仍显示错误值。补充初始跳跃登记及响应后，用户确认起跳动作不对，且没有二段跳；
  HUD 显示与完整跳跃业务均未通过，不能以合成包或原生动画路径作为完成证据。
- 22:08 版本曾按 `.58` 消费链实现 S53742 自身/key0/delta0，在 S8825 后尝试刷新窗口，不重复创建玩家或累加 HP。
  当时 S4480 仅登记通用跳跃技能 62005/RawValue1；统一检查通过，但上述实机结果仍失败。
- 该版 C41097 的62005/Field16零地面起跳分支返回S47983 `[float0,.8,1, mode2]`；
  参数依据客户端普通抛物线公式选择，是本地测试策略，未取得官服成功起跳样本；
  用户实测动作不对且没有二段跳，真实高度、正确动画、落地及后续起跳门控仍待对齐。
  未登记技能或未知Field16变体返回原生拒绝，不授予其他技能、不修改数据库，见
  [起跳协议](../../snapshots/20261016/protocols/jumping.md)及 [HUD 刷新](../../implementation/combat/self-hud-refresh.md)。
- 22:08 统一 `uv run --frozen task check` 全部通过，共 14 组 C# 测试；
  `work/tmp/hud-jump-check.log` 记录 HUD 零增量/顺序、技能登记、地面起跳与未知技能拒绝回归。
  22:09 曾启动新版服务端与独立游戏副本用于验证，随后已收到 HUD/跳跃失败反馈；
  该检查结果不等于实际 UI 通过。本地服务端及客户端已在新轮官服采集前停止。

## 官服操作参考采集

- 2026-10-07 22:26:11 开始新的 1800 秒 Full 采集，目录为
  `work/captures/20261007/official-initialization-222611-609/`，游戏进程连接观察已同时启动。
  当前优先参考范围是官服商城、任务接取/完成、时装穿戴、战斗及怪物刷新，并补充 HUD/跳跃对照。
  这是采集启动记录，不代表全部操作已经完成或已分析出对应消息。
- `capture:official` 新增 `-Scope Full` / `-Purpose`。默认 Targeted 仍为游戏主机/端口 TCP 过滤及
  128 MiB 自动停止限制；Full 使用 `(tcp or udp) and not net 127.0.0.0/8`，没有该文件大小限制。
  本轮 purpose 为 `Official-gameplay-HUD-jumps-shop-quests-costumes-combat-respawn`。
- `capture:watch` 支持 1800 秒及 1 秒采样参数，保持 TCP 原字段并添加每个 PID/路径的首次
  `clientSha256/hashStatus`。UDP 另写本地端点日志，不推断远端；路径不可读则明确记录 null 并继续观察。
  两类文件均不覆盖已有记录。完整抓包哈希使用 .NET 文件流计算，不依赖 `Get-FileHash` cmdlet。
- `capture:mark` 把操作开始/结束、结果、UTC 与相对采集时间写入该轮 `events.jsonl`，
  通过 operationId 关联阶段。PCAP、连接、操作标记和结束后的时间/耗时/退出状态/文件哈希清单
  全部保存于忽略的 `work/`；本轮原始流量尚未进行新的解密或字段对齐。

- 本轮已于 22:48:33 正常按 Ctrl+C 提前收包，主文件 720,767,660 字节、1,120,749 帧，
  SHA-256 `7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`。
  七个接口均报告 dropped=0；这不等于 TCP 或应用消息必然完整。主文件与补采均已计算哈希，
  本机 7897 的补采保存在该轮 `proxy-loopback/`，开始晚于登录入场，不称包含全部 SDK 登录过程。
- 用户确认商城切换/查看、任务领取/完成、普通装备穿戴、出城战斗/技能及官服二段跳成功。
  时装和其他地图因进度未开放未操作，拾取与怪物刷新未单独确认。多数操作只有合并后的反馈时间，
  最后单跳/二段跳另有短窗口标记，不能把报告时刻当作每项操作的精确发生时刻。
- TCP 元数据发现 3,527 条全机流，Game PID 对应裸游戏协议为三个连接；登录、World、Zone 均有完整
  SYN 握手，观察器发现的游戏端口均已覆盖。逐流重组、解密和字段意义仍由单独验证决定。
  官方安装文件启动后哈希与初始 `.58` 样本一致，但受保护进程的模块路径不可见，进程哈希记录为 null；
  不把源安装文件哈希称为已核实的运行模块哈希。
- 操作结束标记现必须关联本轮唯一未结束的开始记录及 action；观察器分别恢复 CIM/TCP/UDP 的
  瞬时查询失败，并将无错误正文的元数据保存为 `observation-errors*.jsonl`。
  PowerShell 5/7 AST 与模拟查询失败后的恢复、文件关闭/不覆盖验证通过，标记隔离验证 8 项通过。
  22:52 的统一 `uv run --frozen task check` 再次全部通过，记录为
  `work/tmp/official-gameplay-final-check.log`；14 组 C# 与既有工具检查继续通过。
- 三条游戏连接均已严格重组与解密：Login 2C/3S、World 53C/190S、Zone 474C/7781S，合计 8,503 条。
  重组去除 204 字节重传；无字节缺口、冲突或不完整消息。各流有独立唯一密钥，票据跳转与全部消息边界验证通过。
  完整私有明文与密钥留在该轮 `decryption/`；解密成功不等于商城、任务和战斗每个字段都已有业务解释。
  另有 22 组自身起跳请求/响应，62005 15 次、62006 7 次，官服 mode 均为 4；收包时本地为 mode2/仅62005。
  最终 start 标记晚于实际跳跃包，保留原始标记并按帧时间记录，见
  [官服跳跃参考](../../research/impact/official-jump-reference-20261007.md)。随后首批对齐记录见下方。

## 官服参考的首批本地对齐

- 23:43 已完成 `uv run --frozen task check`，17 组 C# 测试及 pre-commit、辅助工具检查全部通过；
  记录为 `work/tmp/official-alignment-check.log`。合成测试与实机反馈分别记录。
- 地面起跳改为 S47983 `[0,.88,.88,mode4]`，S4480 同时登记 62005/1、62006/1。
  C36684 严格解析相对高度，不单独回复，不视作权威轨迹。62006 空中动态力度未实现，仍返回原生拒绝。
  本地地面姿势、落地后继续移动待本轮用户确认。
- 新参考与 MCP 确认 S63789 替换全局能力 map 后向 MiniInfoCharacter 发1004；角色列表60647使用另一桥接。
  S8383 激活玩家/UI 后自动经 World 发送 C22971；本地已选角 World 会话据此每次选角发送一次最小 S63789，
  保留133=1避免装备 wrapper 卡退。关联依据为客户端发送路径和两轮官服时序，未证明官服服务端一一映射。
  独立 C14285 只校验空 body，未编造回复。ready 阶段零53742尝试已移除；该轮HUD复测仍失败，后续见面板资源补齐。
- 自动装备目标65535仅在已知装备定义下事务内解析，成功 ACK 返回真实格；失败保留原地址并恢复有效源槽。
  交换保持实例/数量/绑定/耐久，容量、职业、等级与归属继续校验。引擎和 TCP 成功/失败回归通过，实机待确认。
- 已鉴权 World C7200 严格消费首u16与两条字符串后回复空 S33356；不保存或回显字符串，不改库存。
  这仅覆盖商城待领取空集合，未实现商品目录、余额、购买、领取发货、任务和战斗。
- 新参考189组移动确认均精确等于请求源XY位模式，支持保留现有源坐标 ACK；未实现权威运动模拟/碰撞。
- 23:43 已启动新版服务端和独立本地运行副本，当时等待 HUD、地面跳跃和自动装备的实机结果；
  未修改官服安装目录或正在打开的 IDA 数据库。对齐详情见
  [首批对齐项](../../research/impact/official-gameplay-alignment-20261007.md)、
  [HUD](../../implementation/combat/self-hud-refresh.md)、[商城待领取列表](../../snapshots/20261016/protocols/item-mall.md)。

## HUD 面板资源补齐（2026-10-08）

- 用户再次确认左上角仍未正确显示。23:50–23:51 本地日志确认真实 C22971 → S63789 已发出；
  本轮通过 IDA MCP 排除编号碰撞、最小能力表宽度、同步 UI 建立时序和 handler 连接门控问题。
- HUD 刷新在姓名/等级/HP之前查 PlayerData+3210 的 C_Panel 资源；查不到在140631210直接返回。
  来源为 S4038对象+844 → initstate+820 → PlayerData+3210。本地该字段原固定0，C_Panel无ID0。
- 两份官服 S4038 均完整解析到末尾，+844=1；当前 C_Panel 的 ID1为角色初始默认 panel0000。
  已新增 profile.HudPanelId 默认1、实际编码+844引用该值、拒绝0；旧JSON缺项自动兼容，等级/HP/物品不重置。
  相邻+842=8的语义未确认，本轮没有顺带修改。
- 00:05 的 `uv run --frozen task check` 全部通过，仍为17组C#；新增默认项/替代项的精确位置、
  零值拒绝、旧JSON保留进度及真实TCP场景初始化回归。记录为 `work/tmp/hud-panel-id-check.log`。
- 00:06 已重启本地服及独立游戏副本；00:09 用户已明确确认左上角姓名、职业、等级、血量正常，HUD实机通过。
  这个结果不代表二段跳、完整战斗属性或装备视觉验收完成。失败日志保存在
  `work/captures/20261007/local-hud-refresh2-235704-930/`，详细证据见
  [HUD面板资源](../../implementation/combat/self-hud-panel-resource.md)。

## 二段跳与商城开窗（2026-10-08）

- 已新增每个 Zone 会话独立的 `LocalJumpState`，C36684 报告在250ms内单次消费；
  每次首跳允许一次62006，支持上升/下落，不能以重复空中请求或伪造零高度重置次数。
  S47983保持认证角色/mode4，预计落地后复位；不添加未经证实的落地网络ACK。
- 力度采用平地本地策略 `vAir=15.4+max(vCurrent,0)`，不称已恢复官服完整算法。
  起跳动画、二段跳和落地后继续移动待本轮实机；[协议与边界](../../snapshots/20261016/protocols/jumping.md)。
- 17组服务端测试与统一检查通过，记录 `work/tmp/double-jump-check.log`。
  新增解析轨迹、下落起跳、落地正根、单次消费、新鲜度与TCP响应/拒绝/继续移动回归。
- 本轮 MCP 曾指向非项目的CW.EXE；核对哈希后暂停新增分析，未切换或关闭该数据库。
  用户切回后重新检查13336并确认game.bin/.58哈希，随后继续商城分析。
  商城主窗口检查初始化u16 vector的第2项，待领取空列表不能满足这个开窗条件。
- 已确认并接入Zone C15433后的S34943：u32 count11 + 11个u16，仅index1=1。
  两轮官服均在S8825/S55735前下发；该表与S63789能力表及限时商城cap178独立。
  World C1844返回S48600两个零DWORD，C54370返回S362版本1的空商品目录且完成byte1，
  C7200保留空待领取集合。余额字段与目录Field36未冒称业务名，购买/发货未实现；
  开窗与关闭后操作的实机待验证。证据见[开窗状态](../../implementation/items/item-mall-open-state.md)、
  [商城协议](../../snapshots/20261016/protocols/item-mall.md)。
- 二段跳与商城补丁已通过 `uv run --frozen task check`（17组C#及统一工具检查），
  记录 `work/tmp/jump-mall-check.log`；构建无警告/错误。新TCP回归包含商城状态先于8825/55735、
  重复目录版本查询均完成、不混入HUD能力替换，以及现有移动/物品/票据隔离。
- 本轮实机用户确认二段跳可用，但缺空翻动画；本地日志可见多次62006成功和落地后的新62005，
  第三跳被拒绝。商城仍不能打开；仅在ready时自动查询目录，未见主窗口的余额请求组。
  失败运行保存在 `work/captures/20261008/local-jump-mall-feedback-064741-385/`。
- 后续MCP定位右下FunctionWnd `/bg/button_7` 的入口先检查全局能力key2；
  本地原先只有133，点击尚未到达S34943的窗口内部检查。现已在早60647与晚63789补2=[1]并保留133；
  职业mask4不触发特殊职业60级限制，未启用cap55。17组 `task server:test` 通过，
  记录 `work/tmp/mall-capability2-tests.log`；新版本统一检查与商城复测待进行。
- 空翻动画正在沿官服S16863/S8941技能消息追踪；mode4及现有有界二段跳力度暂未修改。
- 商城cap2修正的统一检查已通过，记录 `work/tmp/mall-capability2-check.log`（17组）；
  06:54 已正常关闭本地游戏/登录器并重开独立副本，新本地服日志为
  `work/logs/20261008/local-server-065455-365.out.log`。用户已确认空目录商城可以打开，
  06:57:26后该日志也持续记录移动；零余额的界面显示未单独确认，购买/发货尚未实现。
- 空翻消息链已按同版本22组官服跳跃接入40994→16863→8941→47983，动画选择值为首跳602/二段跳603。
  S16863第三float逐位匹配C36684相对高度，施法编号使用会话递增值，角色身份仍取已认证角色。
  当前零效果8941被反应动画guard排除，不覆盖603；47983只更新另一基础动画通道。
  未复制官服长期flags或改mode4；完整证据与本地策略见[起跳协议](../../snapshots/20261016/protocols/jumping.md)。
- 07:01 `uv run --frozen task check`通过（17组及统一工具检查），记录 `work/tmp/jump-flip-check.log`；
  07:05构建无警告/错误后正常关闭并重开本地服及独立游戏副本。
  日志 `work/logs/20261008/local-server-070521-255.out.log`；随后用户确认有空翻、商城可打开、可移动，
  同时反馈二段跳高度略低。动画/开窗/移动实机通过，力度仍为本地策略，本轮未改力度数值。
- 二段高度调整位置为 `src/server/Impact.Server/Domain/LocalJumpState.cs` 的 `boostedVelocity`：
  当前追加 `GroundVelocity`，随后同时推导回复参数与落地时间。只调整空中冲量时在此设倍率；
  一段参数0.88、客户端重力35与报告高度边界保持各自用途，不单独改网络包浮点数造成预测分歧。
- 下次官服采集按消息编号/RMI方法名组织分析日志，隐藏已确认聊天、广播、心跳等噪声；
  原始抓包仍完整保留，未知消息继续显示，初始化与动作关联消息不按频率盲删。
  这是本轮约定的后续分析方式，尚未启动新采集或新增RMI打印工具。
- 地图与生物对照已完成S001/S002/S101/S201示例：本轮新建同`.58`独立部分快照并解压白石神殿两种模式。
  MCP确认场景biology第二列→C_Biology定义ID、第三列→mob_patrol_mode记录；名称与新导出逐条验证一致。
  S002为470条布置/459条匹配，S101为37/37，S201为85/85；区分场景记录、生物定义与实时实例。
  分类枚举未完整闭合，活动/阶段规则与未匹配项保留待验证。来源、样例与完整原始报告见
  [地图生物关联](../../research/impact/client-world-data.md)。
