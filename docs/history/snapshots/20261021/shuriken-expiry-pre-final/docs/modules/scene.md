# Map场景、移动、AI与事件

[普通召唤出生归属修复](../history/implementation/combat/owned-birth-actor-template-namespace-20261021.md)按当前客户端MCP证据区分master角色实例与独立生物模板引用，所有owned actor统一发布真实主人到bit5，不再将普通召唤的角色编号写入bit8。必要编译、相关协议组、定向复用及完整发布已完成；原手里剑85/双60新出生报文与Map归属相符且正常Confirmed，完整角色/库存/货币保留。本次未新增技能通过，影沼消费者与协同动作仍待修复复验，图形表现另验。

后续研究和接入遵守[V15参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)。本页保留既有实现的历史来源；仅有V15依据的数值与流程仍为待复核候选。

## 生成器出生与事件资格

场景构造按独立population资格安装实际控制器，完整生命周期Qualify另要求钩子/依赖闭合。原17/18的附加呈现映射曾参考V15生成调用，既有实现已按当前独立codec接入候选，不再当成出生条件；未知日历/列表资格仍拒绝。原30及Biology原30..32候选出生Buff走同一实例的一次完整公共效果批次，失败不重放成功前缀，呈现按每个AOI出生重建。[副本公共事件记录](../history/implementation/quests/quest-dungeon-public-events-20261017.md)保留当前布局、历史V15来源、既有候选与验证边界，未确认列不改名升级。

节点图按真实单调时钟和动作游标推进，临时预约/来源容量不足保留准确游标，永久缺口有界记录并停止该根，不重放已接受动作。指定生物仇恨允许友方NPC选中准确生物实例；合格普通攻击与技能走公共公式/护盾/HP/死亡和当前呈现。生物间物理分支仍是明确候选，拒绝未知波动/动作/属性。群体效果与视听通知按实际存活参与者展开；玩家来源用共同完成与credit，节点上下文不借用附近玩家。最新[正常战斗闭环修正](../history/implementation/quests/quest-dungeon-normal-chain-20261017.md)将原28/29从错误的交互钩子改为出生动作候选（单动作/模式1）；1001与203不再触发同号事件/对白，AOI出生后按真实模型/特殊动作发送当前S25361，交战/移动不覆盖。7022在到阈值的HP提案内移除本实例并执行原End/子效果，解决最终1%护血持续存留；取消与重复提交仍受公共提案约束。当前S622正常普攻真实死亡、原201→群体效果生产256、清理/跟随出生/落点和出口条件的组件复现通过；81/41/1的独立同类生命周期也通过，没有把未生产的81/41阶段注入S622。用户随后授权[五服务完整更新](../history/deployments/quest-dungeon-five-service-deploy-20261017.md)，完整运行文件/hash、认证Ready及端口已核；RPC玩法、实际行走/演出和恢复仍待集中测试/实机。

[首领模型倍率公共修复](../history/implementation/quests/quest-boss-scale-guard-20261018.md)让所选PicID和`$`后缀参数成对流经地图/生成器、召唤/临时生物及AOI出生，后缀/100仍为本地映射。最新[御神兔真实协议](../history/implementation/quests/quest-existing-role-protocol-20261018.md)确认奎达出生71010/1.5，并接同模型同边界完整主辅碰撞对候选，保留原动态阻挡与缺口诊断，解决缺图导致的位移技能误拒。真实首领正常技能击杀、死亡事件、随从/出口及3243交付到3244接取已完成并持久释放；冷启动中段自动恢复检查点仍待补。用户仍认为体型偏小，尚未找到额外放大来源，不能将发包确认等同画面修复。第二次更新的启动/排空失败记录保留；获明确授权后五服务已恢复认证Ready，196文件/hash及入口健康已核，实际重登3243/3244状态及Archive Confirmed释放通过。

## 实时权威与推进

[Node玩家地图效果来源](../history/implementation/scene/map-node-player-effect-source-20261018.md)已补公共源码：当前原43向量在Admission Prepare整批资格/预约，Apply安装准确cut，共同Finalize/Confirm后Release、Ready才开放；真实离图撤回且不持久保存。实际等级/一层/地图生命周期为本地候选，原43字典仍unverified，原42不作Boolean。8文件轻检及必要编译通过；真实HP0检查点的原始Abort、共同正向提交、重复Ready、退休不持久最小组通过，怪物圆/线受击初始化与预约保护独立最小组也通过。609/11074/711/128仅完整当前效果资格，1121/59938原slot3仍未实现并拒绝，611张图仅为引用覆盖；持久来源重叠等仍有明确诊断。113182未知旗标免伤/禁动作及308失败演出未由此实现，实际入场/战斗/图形客户端待验；本模块未独立部署。

Map唯一维护地图/实例、actor incarnation、位置/实时HP、施法/Buff/职业资源、AI/仇恨、AOI和地面物。现代Game不Tick第二份世界；公共场景算法在Core编译，状态只由实际Map实例持有。Gateway独占连接，Map输出经可信路由/共同前缀发布。

场景独立时钟与有界调度推进，角色请求不反复推进整图；公开快照、效果观察、事件数组和恢复发布复用公共缓存/游标。Map计算/分配压力仍有集中测试问题，不把移走PG等待等同无CPU竞争或百人流畅。

## 出生、巡逻与可见性

当前已确认的引用、坐标与版本限制见[AI/场景静态字段](../protocols/scene-ai-static-fields.md)。

位置用途编号与传送门几何引用已有当前直接消费者证据并入库具名。真正position业务使用ClientScenePositionCatalog，保留XYZ、用途编号、原行身份和歧义诊断；用途筛选不自动替代本地入场选择策略。[死亡重登的复活点解析](../history/implementation/scene/scene-revive-area-resolution-20261018.md)已补公共源码：revive_area逻辑键关联明确REVIVE几何，不再误查同号普通position；保存坏点拒绝，无保存点按源序首个完整合格点选择，属于显式本地策略，编译及实际故障最小组待同批执行。GATEWAY、NORMAL和REVIVE按原生分开的种类索引查找，不把其他种类同号记录判为歧义；同种类重复仍拒绝。字段原生证据见[本批闭环](../history/research/impact/ai-scene-outer-fields-20261016.md)。

场景格式版本、普通区域→NORMAL几何引用/类型/XY及位置标记XYZ已有当前原生消费者证据并同步规范库；普通区域引用不是事件ID。普通生物模板的等级、类型和静态标志具名并走公共读取，仍与实例等级、运行flags及未知位语义分开。[字段闭环](../history/research/impact/scene-field-consumers-registration-20261016.md)保留完整来源和待集中测试范围。

定义来自当前场景、Biology、AI、模型边界和巡逻Catalog，保留client_key、源槽与来源。生成定义、运行actor和AOI视图三者分开；视野离开/重入不复活、不重置权威HP或生成计数。mode0..6按各自候选状态机选路/等待/终点，未知布局、条件、联动物件或事件保留诊断，不套普通循环。

AI组外原5扫描概率、原9保持距离概率的历史参考消费者已核实并写入同库；源于V15的映射仍为待复核候选，当前业务仍待验证。组外BYTE统一按当前uint32解析后取低8位，精确空串为0；三组HP门槛另有typed signed输入。原9正概率现已接公共退避：Hunt无匹配阶段或战斗行为HP门满足时，严格整数秒`now>last+3`，失败概率也消耗间隔。范围来自最大攻击范围的一半，近身门再乘0.95，不能误用模型尺寸或距离平方。目标/实际步进复用当前碰撞裁剪，缺碰撞/阶段输入拒绝并诊断；退避中排除普通攻击和技能，死亡/租约失效/改目标/外力移动按公共生命周期清理。XY、基础范围与现有仇恨选敌是明确的本地适配边界，普通追击/Return的完整寻路和主动扫描仍未由此恢复。挥空继续保留待验证，详见[退避与事件字段闭环](../history/research/impact/ai-retreat-scene-events-20261016.md)。

传送门原3首个事件ID已由当前reader及事件程序查询消费者确认，同步具名入库。公共事件槽读取区分6列隐式kind0与9/13列两组显式(ID,kind)，保留源槽号；自动触发仍受既有家族资格限制，读取未知kind不授予执行能力。

已确认的Biology→AI、场景布置→Biology/巡逻引用及XY、巡逻第一点XY、115列布局的位置选择模式已同步规范库语义列和Catalog；AI三组技能引用由当前客户端查询C_Spell的链路确认。其余巡逻模式枚举、AI选敌/阶段/概率/时间和生成数量/重生仍按各自候选证据处理。原序号、版本限制、实际迁移及待测范围见[字段登记](../history/research/impact/ai-scene-core-field-registration-20261016.md)。

数量/重生/初始启用的现有实现保留当前映射与历史V15候选来源，缺少当前业务依据的部分待复核；范围/碰撞/高度不足不能随机补点。运营活动开关与真实任务/阶段事件分开，不按NPC名字屏蔽，也不因静态表存在就执行全部脚本。

阶段调度的既有候选检查2→1→0全部血量门槛，无匹配时不默认进入第一阶段；战斗概率回退复用一次随机值，定时技能共享待执行队列、各阶段独立计时。定义存在与当前施法能力分开，冷却中的队首不阻断后续技能。mode3数量大于可用点数时保留生成器，由空点限制实际出生，死亡释放点后按资料延迟补回。来源字典已保存27个核心槽位的布局/参考映射，当前业务状态仍为待验证；阶段/生成器见[研究与实现](../history/research/impact/ai-stage-spawn-runtime-20261016.md)。

三组剩余12个参数此前按历史参考消费者接入阶段喊话、阶段附加效果、战斗技能喊话与定时列表重填喊话。阶段效果通过场景公共效果队列提交，提交后共用属性/控制/Buff发布、到期与移除；已有同效果时跳过但不消耗阶段机会，提交成功后本次出生不重加。阶段副作用不要求存在可执行伤害技能。文本在Catalog冻结，缺失或替换语法不合格返回来源诊断；站桩怪物也用出生身份校验消息，不依赖巡逻状态。所有合格地图/临时普通怪共用同一入口；独立的玩家召唤物调度不能据此宣布已采用普通怪阶段状态机。当前确认/参考边界及待集中测试见[分组闭环](../history/research/impact/ai-group-runtime-20261016.md)。

挥空技能已独立绑定原组号、DWORD引用及合格公式范围内的当前技能定义，定义解析不授予执行资格。停用前的MCP核对记录表明V15分组没有当前挥空槽位，不能以旧概率失败或命中Miss分支认定触发规则。现有怪物玩家目标执行器只支持模式4/5，Catalog和运行时共用相同准入，模式0明确诊断；它不再默认为对主仇恨玩家施放。挥空实际触发及目标策略仍待证，[研究与源码边界](../history/research/impact/ai-whiff-trigger-20261016.md)不作为接入完成或实机验收。

[考古对象与奖池用途隔离](../history/implementation/scene/archaeology-combat-drop-source-20261018.md)已发布：按当前工具/效果链，考古源头由挖掘流程结束；类型5且模板bit13的整类特殊对象不授予普通战斗目标能力，保留专用工具/事件生命周期。bit13业务解释仍是显式本地候选，未升级为官服完整标志定义。怪物掉落入口排除同号type62/104物品容器池，保留来源诊断、物品鉴定池及正常怪物经验/图纸，不将外来池排除变成死亡奖励故障。生产编译、5文件复用及只读当前资料最小组通过，五服务完整文件/认证Ready核对完成；普通攻击/范围/源神及专用考古结束的实机组合待集中测试。

## 移动与表现

当前C46982报告SourceXY及目标/控制数据，S65238确认已核源坐标；SourceXY不是已证明的服务端路径模拟。地图碰撞、速度、控制/距离和动作资格按真实能力校验。跳跃、相对高度、朝向与动态动作继续用当前codec和模型资料，不把旧固定参数当全部地形规则。

受伤资格与AI/巡逻资格独立；没有可执行AI不代表不可被玩家攻击。伤害、死亡、尸体/注销、生成器释放与地面奖励分别使用公共生命周期；表现飘字不再次扣HP，AOI移除不制造死亡。

已习得翔天术/急降的[执行链](../history/implementation/combat/player-glide-dive-execution-20261016.md)已接C41097公共自身施法。高度报告在真实接纳时一次消费，绑定本次施法与当前flight，跨过动作hit延迟后仍保持原资格；急降无需新报告。Map持有滑翔/急降与清理，普通跳跃不能覆盖活动滑翔/急降，控制/死亡沿公共生命周期撤销飞行贡献。活动快照和当前时间物理投影补入公共发布，不依赖PG；只对已具备实体呈现能力的观察者生效，不宣称普通玩家完整AOI已完成。实际三维落点及客户端按键/动画仍待集中实机。

## 任务/场景图与跨图

Map生产自然场景事实及真实步骤，Game维护角色事件进度/资产业务，双方以固定来源FIFO、hash/防重、预约/决策/完成及退休credit接线。传送先退休旧场景责任，生成准确新票据及目的地，在到达确认后安装，不硬编码某个地图/任务放行。

任务传送checkpoint必须沿用真实Map捕获的时间和固定来源，排队延迟不重新采时。任务事实/效果上下文丢失时间导致的实际准备拒绝已[按公共链修复并完整更新](../history/implementation/quests/quest-transfer-capture-time-20261017.md)；实际Map准备修前失败修后通过，严格目的地/实例/落点/时间检查保持。客户端传送到达和玩法仍待验。

事件已排队、延时根已接受不表示所有分支/复杂图已完成。脚本变量、条件、联动物件、场景资格和持久进度按原类处理，未知宏不得删除条件后继续成功。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [five-service-map-business-migration-20261014](../history/implementation/services/five-service-map-business-migration-20261014.md)
- [five-service-map-scheduling-20261015](../history/implementation/services/five-service-map-scheduling-20261015.md)
- [five-service-map-scene-event-runtime-20261015](../history/implementation/services/five-service-map-scene-event-runtime-20261015.md)
- [five-service-cross-map-event-integration-20261015](../history/implementation/services/five-service-cross-map-event-integration-20261015.md)
- [scene-patrol-all-modes-adaptation-20261009](../history/implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)
- [impact-generator-adaptation-b21-20261009](../history/research/impact/impact-generator-adaptation-b21-20261009.md)
