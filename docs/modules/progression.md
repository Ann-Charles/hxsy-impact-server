# 等级、六轴、冒险之路与专精


## 长期角色与永久视图

Game统一管理等级/经验、六轴点数、主副职业、技能习得、冒险之路和武器专精。来源来自当前C_Level/C_WeaponSkill及对应Catalog，不用旧C_Class的15行推定21职业，也不拿单个class4初装作为所有职业基线。

成长、GM经验/等级和任务奖励进入同一完整memoryPlan：经验/点数/长期状态、必要库存/技能变化和永久属性一起规划，Archive保存固定组合前缀。Map安装新视图时保留最新实时HP、Buff与职业资源；旧保存回执不把已死亡玩家恢复成旧HP。

## 经验获取通知

角色、任务与专精获取通知从同次奖励回执读取原始基础、服务器加成、独立属性加成、应得及实际入账。所有倍率显示百分比，基础和总加成另列具体点数；总加成按阶段乘算，取整与上限扣除明确标记。专精独立通知，不复用角色倍率；S19201保持绝对余经验，初始化不冒充获得量。普通/延迟死亡、任务事务/内存计划、GM成长复用同一出口，详情见[百分比通知](../history/implementation/character/experience-notification-percent-20261018.md)。本轮生产编译、17文件reuse与7项通知codec检查通过；新增测试用例及完整Game→Map/图形显示待集中核对，前批真实入账结果不替代新通知实机验收。

## 点数、被动与技能

六轴分配/重置按原生增量与当前预算全批校验。冒险之路按真实节点/连通/成本与已消费宏重建贡献，未知宏整组诊断；专精按职业mask与分支隔离。原生技能登记键、定义ID、基础等级和显示修饰分开，撤销资格不能只改UI保留可施法状态。

冒险之路C56332加点/C5233重置走现代Map→Game公共业务入口，GameAdventureRoadBusiness复用完整PlanMemory校验节点、预算、连通和整组效果，重置金币与节点一起规划；共同完成后回传S52112完整状态，Map从统一来源重建实时快照，普通资产前缀经Archive异步保存。失败发S1978并恢复已提交状态，整批重放和空重置不误增节点资产版本。原“business handler is not migrated”故障、四节点最小复现与必要构建留在[现代加点入口修复](../history/implementation/character/adventure-road-modern-business-20261017.md)。

[六职业真实分批验收](../history/validation/six-profession-acceptance-boundaries-20261018.md)已取得剑盾、法书、小竖琴、双手杖、魔枪、圣剑共20套配置的实际学习与正常Confirmed后持久一致，规划联合覆盖343个“职业×节点位置”，包含六个免费中心。较早批次的S52112证据为原生helper解码及当批持久快照，魔枪CUT9左Road3另有完整原包，不把两种证据混为相同覆盖。此项证明上述配置的学习/保存链；343个位置的全部触发、精确数值、期限、技能等级UI及所有撤销场景没有因此整体通过。真实账号、角色、库存和进度保留，联合战斗结果另读[十职业与源神记录](../history/validation/ten-profession-eidolon-boss-20261018.md)。

冒险之路的技能等级修饰现接现代Map公共发布：从最终属性快照与当前基础登记计算S61419显示值，首次观察及快照变化刷新；共同完成中的基础登记/成长/专精替换之后恢复有效等级，撤销来源恢复基础值，零值旧键不再发送。御神兔本次保存等级13，鞭中心+3已在来源和战斗修饰中，原缺口是现代显示出口，修复后应显示16。Map生产编译、初次观察/升级/替换/撤销及拒绝重试最小复现、4文件reuse通过；尚未部署和实机验收，见[修复记录](../history/implementation/combat/adventure-road-skill-level-presentation-20261017.md)。

专精原生显示已按[本轮修复](../history/implementation/combat/weapon-expert-presentation-fix-20261017.md)接公共出口：2086独立速度百分比同步S57191/key1022，已资格技能组修饰同步S19225并在撤销时清零；实际变种用S49406移除旧登记、安装新键并通知快捷栏；替换继承基础技能的学习资格，成长历史只取正值。S41655对已有键只改值，旧“保留原键替换定义”的实现已纠正。当前鞭左专精1/30/60三档、重复/成长/撤销与原生消费模型最小复现通过，必要编译/8文件reuse通过；[本轮五服务已部署并Ready](../history/deployments/weapon-expert-presentation-20261017.md)，真实页面、快捷栏/重登及战斗待验。本轮实机反馈进一步发现[未解锁技能被升级提前登记](../history/implementation/combat/weapon-expert-learning-gate-20261017.md)：零值误当已学历史、替换未先检查基础资格，已修源码；6/7/23无登记、24首次替换及降级撤销最小复现、必要编译/10文件reuse通过，**此项尚未重新部署**。切换后独立授予技能的[0级残留](../history/implementation/combat/weapon-expert-native-removal-20261017.md)已进一步改为S26144重建已学集合并删除旧键，携带当前完整快捷栏；切换/切回、关闭、旧零值清理及等级门槛最小复现通过，必要编译/5文件reuse通过，**本修复未部署、实机待验**。猎影袭走组修正/命中附加，血舞鞭才换定义；基础说明模板不自动追加专精文字。

六轴原生C2180/C49976已补入现代Map→Game业务路由，GameStatPointBusiness复用CharacterStatPointStore.PlanMemory，全批规划预算、费用和永久属性来源；经共同完成安装后，Map以当前HP/Buff/Fury汇总快照发布面板，Archive沿普通资产前缀后台保存。拒绝时回传S1978及两侧S59686恢复预览。此前运行日志实际记录C2180未迁移，不能把旧兼容处理器存在当作五服务已支持。源码修复及单组内存最小复现通过，未部署；跨进程保存/重登、Buff并存及实机加点待集中测试，见[修复记录](../history/implementation/character/stat-point-modern-business-20261016.md)。

普通被动2215现由AdventureRoad与WeaponExpert共用现有命中宏解码，随公共来源投影技能组/子效果/时长；完整节点仍统一接纳或待定。双刀[中心授予](../history/implementation/combat/dual-blade-center-grants-20261016.md)已确认C_AdventureRoad中心五项，补齐因2215缺口导致整节点未生效的来源链；不另建永久Buff。当前有37个节点引用该宏，能力接入不表示这些节点均已通过；生产增量编译/静态检查通过，新增聚焦用例待集中测试，未更新运行服务。

显式习得的非职业公用技能保存为角色UtilityAbilities模块事实，kind13/mask0定义由当前Catalog读取，入场、成长刷新和学习资格复用同一登记入口。开发管理可发放翔天术/急降并放入空快捷栏；已习得自身空中技能现已接公共Formula、动作/效果、空中接纳、冷却及清理，见[执行链](../history/implementation/combat/player-glide-dive-execution-20261016.md)。按用户2026-12-11确认，翔空术和急降属于一级默认技能。公共技能登记根据当前自身空中效果族（滑翔／急降）与一级门槛自动注册，新角色和已有角色均在入场、成长及技能重建时取得，已有永久习得记录按技能键去重。其它任务公用技能沿用显式习得。21 职业、一级／99 级、新建／已有角色及已有记录去重的 168 项定向登记检查通过；随后用户实机确认翔空、急降落地正常，新建角色图形表现及其它地形仍待集中验证。

2026-12-11 修正重登入场技能恢复。专精／冒险之路已拥有技能合并到初始 S4480 集合，入场恢复过滤会触发新技能提示的 S41655；真正学习、成长和专精操作继续沿原学习通知入口。已编译并部署，用户对本批整体反馈基本正常；未单独记录跨职业重复登录验收。

Game生成永久属性，Map处理临时/条件贡献；同类被动、装备和Buff汇总后一次计算，不逐来源重复倍率/暴击或复制局部公式。各职业核心provider、超等级成长、主副手与技能资源条件以已接范围为准。

协议见[经验](../protocols/character-experience.18.0.1.58.md)、[属性点](../protocols/player-stat-points.18.0.1.58.md)、[冒险之路](../protocols/adventure-road.18.0.1.58.md)、[专精](../protocols/weapon-expert.18.0.1.58.md)及[技能登记](../protocols/player-skill-registration.18.0.1.58.md)。重置/职业切换、技能撤销与真实客户端页面按具体构建验收，字段确认与纯算法通过不等于完整成长玩法完成。


## 武器宝玉、任务解锁与现代专精

当前type119宝玉走专用容器和C58458/C54599装卸，S7263单独同步七个向量，主包变动仍由公共库存出口发布。基础六轴、组合和当前已映射效果进入同一永久来源重建；装卸、交换、等级/唯一门、属性撤销与存档复用原角色资产提案，不开独立PG事务。根页面能力51与内页171已进入共享全局能力表；角色是否解锁另存持久功能，不能只靠显示页签代表可用。

原生EquipmentWnd另按普通18个装备格重算六轴，S7263只替换宝玉缓存，S8825不能独自覆盖该重算结果。最新[宝玉六轴面板修复](../history/implementation/combat/weapon-gem-native-panel-20261017.md)由统一属性工厂在同一次快照编译中生成显示补偿，公共发布器发送S57191 key1343..1348并在完整数值安装后触发原生重绘；Map重建时保留来源标记，卸下发送全零。补偿不参与战斗或持久化，不重复加宝玉。必要编译、单组实际故障最小复现及7文件复用检查通过；本修复尚未更新运行，真实面板、操作与重登待实机。

奖励type119的任务统一在原奖励计划追加weapon-gems功能。当前匹配3242，物品与解锁同批提交；已完成角色入场从已加载历史补齐，只补功能，不重发奖励。现代专精选择/学习/重置已转入Map→Game公共业务入口，复用既有内存规划、技能登记/撤销/替换和属性发布。

当前57种宝玉中48种完成装入/卸下与属性重建最小验证，9种超当前等级上限按资格拒绝；实际任务结算、重复拒绝、旧历史补齐及当前叠层→附近队伍→子效果→到期撤销也已最小验证。日轮/月华/星耀2185/2186与旧元素分开接公共伤害修正；带符号效果ID、队伍范围和乘算位置保留候选边界，本轮不参考V15。必要编译通过；PG保存、运行更新及实机按[本轮记录](../history/implementation/combat/weapon-jade-integration-20261017.md)分别登记。

非零宝玉强化、期限实例、170注魂未接；累计专精的客户端排除职业集合仍待确认，当前使用规范21职业的候选集合。此范围不能扩为整个专精、注魂或宝玉养成验收。当前线格式见[宝玉协议](../protocols/weapon-gems.18.0.1.58.md)，完全重启客户端后的右键/页签、真实装卸、等级门与专精交互待实机。

## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。上文六职业道路证据不扩大六轴、宝玉、技能等级显示或专精全部撤销的独立验收；这些项目继续按各自实现/部署记录与未测范围裁定。下列原报告保留样本、地址、算法、日志、失败和批次范围；[本次改写前全文](../history/snapshots/20261018/ten-profession-module-close/modules/progression.md)保留原阶段状态。

- [character-core-relational-storage-20261012](../history/implementation/character/character-core-relational-storage-20261012.md)
- [character-level-growth-current-20261010](../history/implementation/character/character-level-growth-current-20261010.md)
- [adventure-road-central-attributes-20261011](../history/implementation/character/adventure-road-central-attributes-20261011.md)
- [weapon-expert-integration-20261013](../history/implementation/combat/weapon-expert-integration-20261013.md)
- [开发角色体型、时装及公用技能调整](../history/implementation/character/character-customization-loli-utility-20261016.md)
- [unified-attribute-producers-20261011](../history/implementation/combat/unified-attribute-producers-20261011.md)
- [archive-character-storage-boundary-20261014](../history/implementation/services/archive-character-storage-boundary-20261014.md)

[新角色空手翔空](../findings/newbie-guild-travel-20261214.md)补Map资格和最终安装的空手投影；用户已确认未装备武器可按R。默认学习并不等于已通过武器资格，普通攻击技能仍须实际武器。
