# 职业完善工作账与木桩优先验收

2026-10-20用户调整执行策略：先逐个职业在木桩验收角色技能，建立表格，哪项通过就标记哪项；本阶段不用打Boss。当前唯一逐技能进度和验收门见[职业技能释放验收](../modules/combat-skill-release-acceptance.md)，使用已保留的真实账号、角色和业务数据，按公共机制修复。释放与效果、左右分支与条件来源分别记录，不能由整批完成推定全职业通过。

本页下方保留2026-10-19的来源核对、已运行事实和旧三队计划，作为历史工作账；其中Boss计划不再是自动执行队列。用户原要求当批后记录位点、下次继续，当前见[木桩本批停止位点](../history/validation/skill-release-dummy-checkpoint-20261020.md)，旧停点见[原批检查点](../history/validation/remaining-professions-pause-checkpoint-20261019.md)。本次策略改写前全文保存在[历史快照](../history/snapshots/20261020/skill-release-strategy/remaining-professions-three-teams-before-dummy-only.md)，不改写旧失败或胜场。

## 当前范围

2026-10-19从指定规范库`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`只读核对当前game/index及来源，Catalog共21职业。扣除已覆盖的双手斧、御神鞭、镰刀、双刀、剑盾、法书、小竖琴、魔枪、圣剑、双手杖，余11职业。连接器当前指向旧索引0431…，故本目标查询不使用它的C_Spell/Enchant结果；本地当前库为f6ca…，不能因部分表SHA相同混同修订。

| 职业 | 当前mask | 当前武器类型原值 | kind2/18初始资料数 | Road非空位置数 | 当前状态 |
| --- | ---: | ---: | ---: | ---: | --- |
| 双枪 | 16 | 11 | 29 | 57 | 132b有限pull/HP、137 FIFO成立；182准确退休后六tick/source457/HP−37746及尾窗通过，旧137/162/172失败保留；全部trap/魅惑未验 |
| 火炮 | 32 | 12 | 23 | 57 | 153单次组装、自疗/新炮塔及有限退场；174两轮向量/End正伤与主人装备分账，134/163旧失败保留，所有AI/寿命未验 |
| 拳刃 | 256 | 15 | 20 | 57 | 待分批完整核对 |
| 战弓 | 512 | 16 | 32 | 60 | 102/103两路52301唯一额外伤及103有限环绕/HP成立；078/079失败保留，定身/恢复/公式未验 |
| 太刀 | 1024 | 17 | 26 | 57 | 083合法keeping；104一目标一波、121三实际父目标/三波与HP闭合，Miss/退场/几何算法另待验 |
| 手里剑 | 8192 | 20 | 17 | 57 | 050实际keyup；074–077原结果保留，139b父/放射子/周期/本人影武者HP分账；单受体、当前AI文本冲突和全部效果未验 |
| 撼魂弦 | 32768 | 22 | 23 | 60 | 107实际222消费但Miss、333状态及受控End成立；不借状态证明治疗/数值，旧controller拒绝保留 |
| 幻龙偶 | 65536 | 23 | 26 | 54 | 072同翼；105混色50/50平衡释放，106解印/阻断期准确结束后重新产翼；强化内攻击/其它比例未验 |
| 升龙棍 | 262144 | 25 | 26 | 57 | 133右三目标主Miss后二跳；140/141正负满档→平衡→准确marker隐藏正伤成立，014 Miss保留，全部档位/数值未验 |
| 星天球 | 524288 | 26 | 25 | 57 | 154/155准确有限清理与尾窗，156真实15t准备/1750ms keyup后Action；135/136旧取消保留，GUI选牌和附加数值未验 |
| 源核炮 | 1048576 | 27 | 23 | 57 | 043/046模式伤害与055/056撤键；111本人+2621、52340增益，精确扣料及2115数值因果未验 |

以上合计270条kind2/18初始定义、22条左右route、630个非空Road位置（含11中心），仅为资料分母。正式技能范围还包括各职业合法来源授予/替换/临时选择，不把该数量冒充已施放或已实现。C_WeaponSkill原列2当前字典仍unverified；使用既有Catalog与TextIndex的职业映射不升级该列语义。

## 后续完整效果验收门（保留；不等同本阶段释放通过）

1. 每职业先核普通资源与状态的实际来源、增长/消费/上限/到期、合法输入及不足资源/冷却/死亡等负例；原生包体/消费者以当前Impact MCP为依据，服务端容量/公式不足则明确候选，不追V15。
2. 基础技能、合法授予/替换和临时选择逐项列实际动作、准确source/target、直接或周期HP、护盾/控制/召唤与队伍效果；接受、动作、状态、实打、拒绝、未验分别记录。缺失选择、未覆盖图形或额外条件不从相邻成功补验。
3. 左右专精由真实原生选择激活，分别核登记/撤销、替换、被动/资源/技能效果；准备经验60不等于分支功能通过。
4. Road逐节点来源核对与实际合法路径学习/保存/撤销，属性、事件和替换类型分开验证。630位置不表示能同时分配；候选公式/概率和每个完整条件不能由静态资格升级。
5. 专用真实账号journal为`remaining-professions-experts60`，动态读取当前class mask，创建后持续复用不同账号，保留库存/进度。Owner、准确epoch、Archive Committed/Confirmed、正常断线与来源退休门继续保留；没有夹具创建/删除收尾。
6. 装备、饰品和源神的件数/触发/撤销与实际贡献保留独立验收范围；旧两队22胜场及成长修前数字只作其原批历史。当前只执行逐职业木桩技能验收，三队Boss计划留存但不启动。

## 旧三队与机制战斗计划（当前不执行）

剩余11职业按4/4/3构成三队，不复制旧职业凑五人。具体平衡编组以已验证的治疗、护盾、控制和输出能力确定，成员/装备/源神的实际固定快照在首轮前保存。复用原`TwoBossTeams`的Boss来源预检、实际Map日志、原生出生、开战、自然HP/阶段/援军/控制/吸血/仇恨与死亡/归属/奖励、源神与玩家独立贡献、正常释放及故障门；把硬五人数改为该队明确期望人数，保留旧A/B包装入口。

多类Boss至少包含现有实际机制不同的三个候选，先重新核当前Catalog与实际机制，不用47941木桩代替。每队对每类至少两轮实际战斗作为稳定性复测，逐场核自然胜利、成员/源神贡献、机制、HP账和运行未决/时钟/旧场干扰；失败与后续新批成功分开，不能删怪、神佑或战中GM加血制造胜利。最终选择与轮数不得在结项时缩为已过样本。

## 当前进展与执行入口

- 初始读取曾发现五服务均已退出，旧管理登记仍Active，原件`work/tmp/remaining-professions-initial-fleet.json`保留；该初始状态不代表后续运行。后续182与C队187/188的有限验收各有独立原件；旧根与业务数据未删除。
- 真实准备入口`server:remaining-professions:prepare`/`--prepare-remaining-profession-roster`已执行成功，复用原PersistentCombatRoster和公共发物/穿戴/成长/Owner门。十一账号5539..5549、角色2971..2981均已创建并保留，准备后均无在线owner；凭据仅在忽略journal，不进入本页。主武器和左右经验60准备不表示原生选择或战斗通过。证据`work/logs/20261019/remaining-profession-preparation-001/{prepared,source-preflight}.json`；执行exit0。
- `server:remaining-professions:wire`/`--live-remaining-professions`复用原native batch，新增HXSY_REMAINING_*参数，不复制独立战斗执行器；selector27/28的临时魔枪筛选改为完整weapon-family资格，不误排除新职业。
- 当前远程IDA MCP `192.168.1.9:13336`预检与game.bin/base/完整SHA通过，批次为`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/`；同端点当前S8034消费者确认升龙棍mask0x40000的有符号标量分支。已核双枪S49261=u16数量/u32弹列表/f32计时、撼魂弦S51698=u16数量/u16音符、幻龙偶S39648=u16数量/u8双翼颜色/u8粉/u8蓝。客户端分别显示4槽/3槽/合计100能量；容量、FIFO、等权装填、每翼增量等服务端候选分别登记，不据wire布局确认官服算法。
- 相关增量构建001因魅惑scene lease键型不符失败，修后002通过（0警告0错误）；后续汇总003因7015基线静态调用失败，原失败日志保留在`work/tmp/remaining-professions-{preparation-build-001,preparation-build-002,public-build-003}.log`，修复后仍须新批构建，不能回填003通过。
- 只读来源入口`server:remaining-professions:sources`/`--remaining-professions-sources`复用同一预检，不重复账号准备或写业务库。初轮SPEC失败8条、Road失败14条对应9独立根；大量普通直编译2210等诊断须与正确被动来源消费者分开，不能把Compile未抛异常当所有Gaps为零，也不把静态资格当实际效果。
- 三队薄入口复用共同执行器，C=双枪/火炮/拳刃/战弓，D=太刀/手里剑/撼魂弦/幻龙偶，E=升龙棍/星天球/源核炮，原A/B入口保留。[164–166](../history/validation/remaining-cde-loadouts-actual-164-165-166-20261019.md)已在原11身份完成99装备实例、不同套装/饰品及11个Owned/slot0实配；[183](../history/validation/remaining-cde-boss-supplies-183-20261019.md)实际各发200药、合2200并准确Confirmed。[187](../history/validation/cde-boss-C-43680-repeat1-187-20261019.md)/[188](../history/validation/cde-boss-C-43680-repeat2-188-20261019.md)完成C队43680两场；后续200/202、203/204补成C队三类各两场6胜，[D205–208](../history/validation/cde-boss-D-limited-205-208-20261019.md)四场为另四driver有限胜，但205/206右专精提交拒绝未清；旧四场driver有限结果保留；225–227收口后的目标格10/18 driver与9/18硬诊断分列，三队18场及整体目标未完成。

2026-10-19用户询问运行是否最新时，管理器再次实查五服务均未运行，保存快照仍为10月18日版本，证据`work/tmp/server-latest-inspection-20261019.json`；不能据旧Ready记录宣称正在运行或本轮已部署。新增实现完成后按公共入口完成构建/异常登记/完整发布/启动及依赖核对。

后续汇总节点：production004因mode5局部变量同switch命名冲突失败，修后production005通过；harness006因loadout class键类型不一致失败，修后harness007通过。production008已含魔弹scope新实例取Before修复并通过（均0警告/0错误）；其后仍有新增公共修复，008不作为最终发布节点。原失败与新成功日志各自保留在`work/tmp/remaining-professions-{production-build-004,production-build-005,test-harness-build-006,test-harness-build-007,production-build-008}.log`。

`work/logs/20261019/remaining-profession-source-recheck-002/`已完成只读重查，无账号/业务变更：22条左右路线通过21条；630个Road位置通过626个，4个失败位置对应50401附加属性分类与50686事件重复永久生命周期两个根。通用common108/110的2103命中上限与2062物理0消费者也明确不合格，每职业各2条，不能只统计route后宣布专精全部通过。火炮路线新暴露raw0x4有限减伤事件门；新增修复继续按完整能力约束处理，不移除未知字段诊断。

部署前保留实查`work/tmp/remaining-professions-before-development-stop.json`，公共`dev-stop all`已为五个原已退出实例保留意图和原状态并登记crash-retired；各项`terminationRequested=false/processExited=true/safelyStopped=false`。本轮没有按名字终止任何进程，也未修改角色owner或持久回执；日志`work/tmp/remaining-professions-development-stop-001.log`。该初轮未在此步发布；后续node070b已完整发布并核发布时Ready/端口/依赖，原001事实保留。

最终[production009运行更新](../history/deployments/remaining-professions-public-node009-20261019.md)已完成：0警告/0错误，完整196文件与47项目依赖核对，五服务认证Ready、四端口匹配且未决0。真实拳刃2973原生入场/map3 Ready与正常Confirmed释放通过（epoch1/AssetVersion9/OwnerPresent=false），harness007的Casts=0，仅验入场，不补技能或新属性验收。证据`work/logs/20261019/remaining-profession-admission-001/`。

修后[来源重查003与真实首批校准](../history/validation/remaining-professions-native-calibration-20261019.md)已记录：22路线、264项通用专精一级分配、630位置取得永久来源投影资格；尚不覆盖专用lazy资源Catalog，直接根仍有158项Gaps记录，不等于所有运行图通过。拳刃左/右与火炮左的实际施放、恢复窗口、未命中和拒绝原因分别保存，均正常Confirmed释放并保留数据；拳刃连续窗口及火炮蓄力门修复后须另起实测。

技能/特性/分支/Road逐项战斗效果、全部装备事件与源神技能、三队Boss及稳定性仍未完成；164–166实际准备与C队187/188的有限贡献分别保留，不扩大为其它队伍或全技能。本目标未完成，本批按用户要求停止并记录下次位点，不按源码、资料或代表样本宣布完成。

[node011公共更新](../history/deployments/remaining-professions-public-node011-20261019.md)已完成：103修改server文件轻量检查、必要增量构建、准确五进程dev-stop/crash-retired、完整196文件复制和认证启动，47依赖/四端口一致且Pending/Unresolved均0。包括连续窗口、完整蓄力、派生自体、2164资格及范围/时序接线；真实复测另起新批，不回填node009失败。

当前公共入口已发布[node220](../history/deployments/remaining-professions-public-node220-20261019.md)，按完整当前模型/等级/body/有限寿命/非攻击出生图资格修复右专精51000→52748替身，另补原生移动中断的准确typed原因；原190零方向接触、180时钟代次、170退休来源/NPC队列及150/160接线继续各批追溯。发布不代替新场效果验收，普通非零方向战斗不代替精确Origin==Aim，旧失败/未知取消不回填；源码/编译/发布与真实效果分开。

[node011实际分批记录](../history/validation/remaining-professions-native-node011-20261019.md)已记拳刃四admission/到期CD、火炮52109伤害及升龙棍+5/+10/0/+5，均正常Confirmed保留；窗口请求与前一击的跨窗结果、Miss与HP归属明确分列。[道路018汇总与独立审计](../history/validation/remaining-professions-road-native-union-018-20261019.md)已确认011拳刃3配置57位置、013双枪/火炮6配置114位置及017其余八职业25配置459位置，合计十一真实身份34套合法配置、630个职业/位置组合全部完成原生学习与保存（含11自动中心，34次Learn、23次Reset各13000）；选择、真实输入前金币、准确owner epoch与实际Confirmed逐配置相符。017首登基线及战弓精确重放成立，013金币误判失败与015未入场锁冲突原记录继续保留并排除。审计未fresh查询PG；精确重放仅证明选择与零扣费，不能声称整会话资产version不变。全部Road效果逐项触发仍未完成，现行开放/预算公式的既有V15候选来源标签不因这批85级学习保存升级。

水晶016的误标full及base炮塔立即退休失败继续保留。[水晶019有限实测](../history/validation/remaining-cannon-held-clock-019-20261019.md)在node014/harness018上，以本人实际S40994计时得到准备至keyup1450.0171ms（当前门1200ms），准确owner水晶38488出生、施法者真实HP+1711及同值恢复展示，约10秒未见退场，角色正常Confirmed。该恢复来自施法者51217图，空AI水晶不因此获得自动队友治疗资格；完整300t寿命、替换/死亡/离线与普通攻击召唤不由019补验。

node023/harness024的[025/026有限复测](../history/validation/remaining-cannon-owned-lifetime-025-026-20261019.md)已完成原件审计：025短按base炮塔17次AI cast产生119条51159结果，合计1461313与敌方HP−1461313闭合；026满蓄本人恢复+1711，空闲水晶没有虚构攻击/队友恢复AI。有限父源跨过外层短状态继续存活、到期撤源及载体自然退场均有实际记录，正常Confirmed epoch8/9且保留数据；不回填016/019。出生至退场29.6608988/30.6441868秒不能宣称出生后精确30秒；同slot替换、owner死亡、自然离线时仍存活载体的退休及其它召唤仍未验。025另有他源112837→45926的背景faulted，不能宣布全场景稳定无故障。

[源核炮021/022有限复核](../history/validation/remaining-source-cannon-finite-recheck-20261019.md)同属node014原批：冷/火父技及准确linked子伤与同目标负HP闭合，真实冰系前置消费、120683有限加入/退出和火系自体派生受体成立；跨窗旧冰枪伤害与当次火系伤害分别记录。原021/022当时2162子图缺消费者、2163完整模式拒绝；该旧批2164仅有完整根与有限状态生灭，实际属性选择码/数值因果未隔离。52340材料施法、临时模式技能、完整期限、右分支及机制Boss仍有边界，不由node023发布或主伤害通过代替。

[星天球030/031有限审计](../history/validation/remaining-starball-native-left-right-030-031-20261019.md)已分解32主请求中的本体/派生/周期HP、真实专精授予替换、53308仅MaxHP及53309实际准备/keyup clear；左右各六次解放被11133完整图拒绝，未假补End与资源返还。node034的036仅53319实际接纳Action1，根−3子状态提交仍失败，无Buff/恢复；自然资源1→3不算解放成功。三批准确Confirmed保留，不把filter的1/1输入覆盖升级为49源行或全职业效果通过。

[手里剑032/033有限审计](../history/validation/remaining-shuriken-native-left-right-032-033-20261019.md)已拆本体、分身、52750跨窗地场与旧周期；52701明确Miss，左右52709/52789拒绝阶段分列。旧52704有伤害但无keyup，37551原驱动漏捕获，分身出生首帧结果缺额左114462/右58044继续保留。前两分身有限退场有原件，第二分身完整寿命及替换/死亡/离线未验；后续准确身份首帧发布修复是新源码节点，不回填旧原件。

[node034源核炮037/038](../history/validation/remaining-starball-source-cannon-native-036-038-20261019.md)区分依赖计划与实际输入：037父52347被120751/2115完整图拒绝，三个子步骤没有发送；038六主技实际本体/准确52426或52427合计1216953与敌方HP闭合，无S45144，纯状态linked对应的120835→120721及120755/120694分别观察。2164状态120683实际生灭，2162状态120693仅加入；独立S36517未捕获、无控制变量对照，元素选择码/数值因果及完整模式期限继续待验。三批39原件只读哈希不变、未fresh查询PG；所有业务身份继续保留。

node040后续独立结果：[042](../history/validation/remaining-starball-buff-left-042-20261019.md)只确认七根加入；[044](../history/validation/remaining-starball-finite-lifetime-left-044-20261019.md)确认53319准确source480的七根自然撤除和尾窗无重加，资源12→0→逐步12，未证明End一次回补。[045](../history/validation/remaining-starball-periodic-failure-right-045-20261019.md)右53318仅初始+2883、首周期和后续提交拒绝保留；047固定父绝对期限Clock在[049另批](../history/validation/remaining-starball-fixed-clock-periodic-right-049-20261019.md)核初始2883+24组双支付12576=15459、末组及准确源447撤除、尾窗无重加；不能回填045。11128条件、11133/11134与3036/3037未因此验收。

源核炮[043左](../history/validation/remaining-source-cannon-mode-left-043-20261019.md)和[046右](../history/validation/remaining-source-cannon-mode-right-046-20261019.md)均由真实模式父取得原生正登记，再发送三个合法临时技能；伤害按本体/触发/周期分别与敌HP闭合237811/1053233，右侧含父窗口已有周期99556。[055/056](../history/validation/remaining-source-cannon-mode-lifetime-055-056-20261019.md)另核两路父源自然撤除、三临时键完整删除及原快捷栏保留，右周期尾窗43条/3314580与HP闭合、撤源后约20秒无lateHP。2115非零donor、1%恢复因果、模式替换及全部条件未隔离。真实账号均正常Confirmed保留；164–166装备/Owned已实际准备，出战贡献、多机制Boss和整体稳定性目标未完成，本批停止后按位点接续。

手里剑[050](../history/validation/remaining-shuriken-held-left-050-20261019.md)实际准备keyup及本体/clone HP闭合；[052/053](../history/validation/remaining-shuriken-left-right-052-053-20261019.md)原2144重复拒绝与shape13关联拒绝保留。[公共shape13](linked-player-radial-shape13-20261019.md)和2144正常不替换no-op已进入070b；[074–077](../history/validation/remaining-shuriken-radial-and-proc-074-077-20261019.md)另核074请求时0点合法拒绝，075自然回2点/扣2与右child有效Miss、076左合法+3链/扣1及child41362正伤，双5端点与准确父子/clone/周期HP分别闭合。077首次52800/487加入70t后仍持续命中，无对应attack故障；未见第二次20%重复抽样trace，不升为重复/低级/冲突分支完整通过。

[2978显式恢复](../history/validation/remaining-puppet-expired-owner-recovery-070-20261019.md)只证明准确旧服务退休/自然租约到期后取得新epoch6并正常Confirmed；旧5、route13/prefix26与062未知root不回填。后续[072](../history/validation/remaining-puppet-same-wing-072-20261019.md)三次52929请求实际普通→增强52941，空→1→11→空/粉40、准确主/周期HP与carrier/提前命中清理/有限End分别成立；无命中自然3秒、其它翼色/100上限/比例释放和数值A/B未验。

073纯Catalog计划已合格，PlanId `cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85`，原件`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cde-loadout-plan-073.json`；70合法套装、16合法源神、11固定职业分派、3798拒因及原064失败保留。073本身只证公共Catalog资格；后续[164–166](../history/validation/remaining-cde-loadouts-actual-164-165-166-20261019.md)才核准99个实际装备实例、Owned/slot0及完整同计划一致，不回填073为当时已实配。后续C队187/188才取得该队该Boss两场本次原宠实际贡献与有限胜利；全目标至少18场及整体稳定性仍未完成。

[战弓/太刀078–083](../history/validation/remaining-bow-tachi-native-078-083-20261019.md)保存六批准确Confirmed与105原件hash：战弓左/右8/9、7/9及真实蓄力、三次keeping动作/18条本体；太刀左/右8/10、9/10，52421实收1t准备、52424实际Miss。082第五步SkillPending旁的−27625属于前52407及旧DOT，后两步未发；083改合法观察/形态准备后六步全admit，52409四动作/16条本体120200加旧52404周期12684=敌HP−132884，Map release与wire StopReason0分别保留。两个self窗回执目标为本人，旧DOT敌HP−11712/−8535不误写成0或归新技能。52308/52408无正回复只验状态；52301/52310/52879原拒绝保留，后续node100新批结果独立列下，不回填旧原件或冒称全职业。

[node100修后102–104](../history/validation/remaining-bow-tachi-public-fixes-102-104-20261019.md)三批准确Confirmed保留：52301左右各三段本体70295/58532与唯一51135额外70501/64125闭合140796/122657；52310父72927+52860五正一Miss5559+54570五条36385=114871，有限三lap、父准确撤除及尾窗无晚发成立，定身与field实际退休时刻未验；52879三键39108+单波独立52880=31885，合HP70993。这里只验单目标当前来源；最大目标3、全Miss/死亡/退场、GUI及公式不由这些正例代替。31原件与固定Map前缀哈希另存；该批不含三队配装或Boss，后续164–166及187/188分别独立验收。

## 后续有限结果与新失败

[幻龙偶105/106](../history/validation/remaining-puppet-resource-105-106-20261019.md)实际混色增长到50/50，52939消费满量/平衡marker并造成准确主伤；106解印及约30秒强化/约30秒阻断按同source自然撤除，65秒尾窗后52929重新产翼。未在阻断中攻击，不能补验强化时增伤、阻断中不增长或120333长期限。[撼魂弦107](../history/validation/remaining-string-resource-107-20261019.md)实际222→空但解放Miss，333→空是状态及受控End子阶段，不能当治疗或全增益数值通过；真实controller选择与直接输入覆盖统计保持分开。

[源核炮111](../history/validation/remaining-source-cannon-self-111-20261019.md)52339本人恢复2621、52340实际增益120698成立，既有真实110164×200素材来源已核；本次扣1的库存原帧/前后数量未闭合，不能因Accepted宣布已验或无耗材。[太刀121](../history/validation/remaining-tachi-stagger-three-targets-121-20261019.md)另在100/120上实际布三目标，9本体121683、三独立波的5条子伤164959合HP286642；达本次三波上限，仍不验第四目标反例、全Miss、退出或官服几何。

[132/132b双枪](../history/validation/remaining-pistol-blackhole-native-132-132b-20261019.md)保留左侧未登记零输入；右侧三敌本体/两类周期合HP296438，两个非中心敌方有原生S44113 action102/speed100，有限52883/54580同源撤销。caster与命中中心同点，独立锚点中心未验。[137](../history/validation/remaining-pistol-traps-fifo-left-137-20261019.md)再核51258、51260两次真实FIFO头消费、原后缀与尾追加及scope生灭；黑炎18次51202周期HP113238闭合，但寒霜28次51212退休来源拒绝仍失败，51952附加marker未见，不叫全trap通过。

[升龙棍108/109/133](../history/validation/remaining-dragon-staff-108-109-133-20261019.md)保留旧右两拒绝；130后右133十输入准入，51552在0龙力的122080加入/撤销，51565主Miss后实际A→B→C两跳、两后目标正伤及派生分别闭合。±各档、最多链长与数值因果仍未验。[火炮110/134](../history/validation/remaining-cannon-grant-source-110-134-20261019.md)旧51398门拒绝保留，新134实际51205=1授予后52881四段38486及旧炮塔/Enchant分账；52882接纳后明确取消，不能写九项效果全通过。

后继公共修复已有新批实际证据：[153火炮单次组装](../history/validation/remaining-cannon-assembly-153-20261019.md)、[154/155嵌套清理及156保持输入](../history/validation/remaining-starball-cleanup-held-154-155-156-20261019.md)、[182退休后有限周期](../history/validation/remaining-frost-trap-residual-182-20261019.md)分别补原取消或零伤害缺口。旧失败保持历史，新结果不扩成全部条件通过；[node130背景前缀](../history/validation/remaining-map-node130-background-prefix-through133-20261019.md)与182各固定前缀仅覆盖其原范围，未重现45926不证明链被触发或全场景稳定。

## 最新有限闭环与三队实际准备

[手里剑139b](../history/validation/remaining-shuriken-radial-139b-20261019.md)是52720真实授予后的52789父68481、52790子30515、52706周期22512及本人影武者52866为125264，共HP246772；仅一实际受体，AI当前引用与技能说明冲突保留。[升龙棍140/141](../history/validation/remaining-dragon-staff-hidden-014-140-141-20261019.md)用真实正登记父与本人122027/122031来源，分别0→±5→±10→0→±5并隐藏正伤43832/42159；014旧Miss、隐藏输入候选、15秒长根到期和全部数值未验分开。

[153火炮](../history/validation/remaining-cannon-assembly-153-20261019.md)52882为合法effect-only：本人+1786和新机枪塔119条1529724独立闭合，原有限父撤除、停伤及真实退场成立。原图没有第二水晶，不补造治疗AI。[154/155星天球](../history/validation/remaining-starball-cleanup-held-154-155-156-20261019.md)左五根/右九根准确同源有限清理、右短relay及尾窗不重加成立，资源逐步回12不是一次返还；156只有真实15t准备、1750ms keyup后Action，不验GUI选牌、11128/11133/11134附加数值或全部条件事件。

[163火炮](../history/validation/remaining-cannon-projectile-end-right-163-20261019.md)52867/52869当时只有静态资格、实际零发射；[173/174](../history/validation/remaining-cannon-timed-vector-173-174-20261019.md)分别保留未选敌的空AI与合法52101→52110后两轮向量完整消费才refill。174的owned四技能2735571与主人装备42620周期265026独立合敌HP−3000597，不按窗口总伤冒称NPC本体或37次独立装备proc；概率、旅行/碰撞与无限召唤物撤源尾窗未验。

寒霜[162](../history/validation/remaining-frost-trap-retirement-162-20261019.md)退休但敌伤0、[172](../history/validation/remaining-frost-trap-residual-172-20261019.md)仅首tick6291均保留。[182](../history/validation/remaining-frost-trap-residual-182-20261019.md)原trap/sourceKey457、六条51208各6291与HP−37746闭合，首条在Map退休后但observer Remove前、后五条在Remove后，末tick先于状态移除约2.4ms、后34.27秒无额外结果。未fresh PG，准确Confirmed保留；刷新/换源、owner离线死亡、分流及整场景稳定性未由此补验。

[164–166实际准备](../history/validation/remaining-cde-loadouts-actual-164-165-166-20261019.md)三批exit0，十一原身份和完整073计划逐项一致，99正且独立装备实例、11个Level80/Star1 Owned及slot0均已实配。C4/D4/E3的套装/饰品/源神搭配有差异；保留其它库存和进度，未用准备捏造新epoch/Confirmed。073仍是原纯资料资格；实际装备准备不证明喂养升星或事件效果，后续战斗另核实际来源。

[183补给](../history/validation/remaining-cde-boss-supplies-183-20261019.md)真实11人各发14320×200、共2200，11张新单的原生背包与准确Confirmed后数量闭合，原132物品实例及容器对象不变。原来源名误判在入场/业务前失败，fix001后新批成功；本批未使用药品，不能替代恢复/冷却战斗验收。

C队[187](../history/validation/cde-boss-C-43680-repeat1-187-20261019.md)/[188](../history/validation/cde-boss-C-43680-repeat2-188-20261019.md)在正常姿态、自动操作开关与选敌后，取得两个独立repeat的43680自然胜利、100%/90%机制和多人受击、四成员及各场四个本次原宠精确来源贡献、全员观察存活、真实库存续用与准确释放。两场各自新原宠actor、第二场新Boss和新owner代次不混用；并发HP与友方候选窗不冒称独占伤害/精确治疗，FullEidolonSkillAcceptance和FullProfessionAcceptance仍false。[185](../history/validation/cde-boss-C-43680-repeat1-185-20261019.md)混合恢复炮塔越阶段与[186](../history/validation/cde-boss-C-43680-repeat1-186-20261019.md)漏自动开关均仍是原失败，后续驱动修复不回填。

C队[189](../history/validation/cde-boss-C-43460-repeat1-189-20261019.md)零方向cast无原窗结果、[192](../history/validation/cde-boss-C-43460-formation-failure-192-20261019.md)首队形搜索失败、[195/196](../history/validation/cde-boss-C-43460-initial-phase-failure-196-20261019.md)同cast双正伤门未过均保留。后续细角度、四人承伤和近身保持仅是测试战术，不扩大碰撞/时序/伤害/生命门，不证明随机独立或近点安全。

C队[200](../history/validation/cde-boss-C-43460-repeat1-200-20261019.md)/[202](../history/validation/cde-boss-C-43460-repeat2-202-20261019.md)取得43460两场独立胜利：两阶段/新定时动作、56176本场同cast多人真实正伤和本人负HP、四成员及本次原宠贡献/存活/准确释放；phase1定时动作不强称每次双正伤。C队[203](../history/validation/cde-boss-C-45903-repeat1-203-20261019.md)/[204](../history/validation/cde-boss-C-45903-repeat2-204-20261019.md)再取得45903两场三阶段及59114/59115多人受击，严格typed59119/86584分别6165×5%=308、7212×5%=360（向下取整）预算与实际恢复一致，native受体负HP/Boss正HP在同cut另证，后者仍匿名。不同Boss/原宠/owner代次及固定Map窗口分开。

203/204各有火炮末次药实际消费但回复观察终止，不能称每药正回复；204原52301/cast42仍为未知取消，不回填新cause。[222/223](../history/validation/retained2974-zero-direction-movement-cancel-222-223-20261019.md)另以新54010/cast1精确同点双hit/HP和新52301/cast2准备期原生Move取消核准有限分支，保持型cause未实测。201仅4输入/未第5的原失败保留；[224有限次数门](../history/validation/remaining-knuckle-repeat-exhaustion-224-20261019.md)已另核四admission、第四完整CD、原6秒窗内第五Cooldown拒绝及自然恢复，不造native Remaining字段、不把它计Boss。

三队至少三机制各两轮的18场要求中，C六场与D已有有限格按原件保留。[225–227正式收口](../history/validation/cde-boss-D-final-batch-225-227-20261019.md)三CLI各自exit0、真实四原宠贡献/全员存活、各四药续扣/准确Confirmed成立，225与227本场有限通过；226原52701因effect52748 source-spell-modifier-consumer-unavailable拒绝，虽击杀也不通过硬诊断。按目标格10/18 driver、9/18硬诊断，重复43680不抵D45903/E或升级整体稳定。205/206旧右专精51000拒绝非饰品授予，206未知取消继续保留；225未实际替身，226新消费者缺口尚待公共修复。

[D209](../history/validation/cde-boss-D-45903-death-209-20261019.md)在70%线后2978真实死亡，准确59115致死与原药物恢复账、四角色Confirmed、全Map右专精拒绝及Boss自然Roam满血均保存；209不计胜、原210未执行。失败不以新策略或后续复活回填。

[受控治疗完整图](remaining-controlled-friendly-recovery-209-20261019.md)只有2977撼魂弦已学52914当前能力准入；[225–227实测](../history/validation/cde-boss-D-final-batch-225-227-20261019.md)已有准确队友请求/原生动作/产音及受体本人正HP，225/226首2978窗分别+9453/+10967与同额S219及120497相关。S219 source0/HP匿名，混药和HP净额另列，不把正窗总量都归52914，原driver SourceQualifiedRecovery=false保留；227共14次含13队友/1self。药优先、实际资源/真CD/HP/阶段/总预算/原宠贡献门未放宽，D45903新策略尚未运行。


## 本批结束后的继续位点

按用户要求，已启动227正常完成后停止，228–230未发，E零场；不能把调度父进程被精确停止的退出值写成227业务失败。最终四角色227准确epoch21/23/19/20、v301/319/332/288，owner absent/lease0且原team的ActualConfirmed/Matched十二项均true；药14320余194/192/190/190。全原件/失败/角色/库存/进度保留。

[总检查点](../history/validation/remaining-professions-pause-checkpoint-20261019.md)记录source冻结、原批终态与下次公共缺口；[逐职业未完清单](../history/records/remaining-professions-coverage-checkpoint-after222-224-20261019.md)保留630学习不等于逐效果、2051、2115与其它功能边界。下次先读停点核实际状态，从52748公共消费者缺口及未完D/E继续；本次不再新运行或修源码。
