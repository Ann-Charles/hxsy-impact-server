# Map场景、移动、AI与事件


## 生成器出生与事件资格

场景构造使用明确的population资格：合法数量/位置/激活/巡逻/重生/死亡清理独立成立时安装实际控制器。未知出生资格仍拒绝；未支持事件钩子保留原始引用与故障，不让整条未来脚本抹去可独立工作的对象。完整生命周期Qualify仍要求所有钩子和依赖闭合，未提高工具/效果覆盖统计。真实钩子触发保留准确actor/incarnation，故障有界去重；生成器存在不表示回调已执行。当前任务传送只前检规范落点相交区域，实际跨区仍走原资格，参见[任务传送记录](../history/implementation/quests/quest-mission-transfer-admission-20261017.md)。本批必要编译/最小复现通过，用户暂不更新，运行和完整副本玩法尚未验收。

## 实时权威与推进

Map唯一维护地图/实例、actor incarnation、位置/实时HP、施法/Buff/职业资源、AI/仇恨、AOI和地面物。现代Game不Tick第二份世界；公共场景算法在Core编译，状态只由实际Map实例持有。Gateway独占连接，Map输出经可信路由/共同前缀发布。

场景独立时钟与有界调度推进，角色请求不反复推进整图；公开快照、效果观察、事件数组和恢复发布复用公共缓存/游标。Map计算/分配压力仍有集中测试问题，不把移走PG等待等同无CPU竞争或百人流畅。

## 出生、巡逻与可见性

当前已确认的引用、坐标与版本限制见[AI/场景静态字段](../protocols/scene-ai-static-fields.md)。

位置用途编号与传送门几何引用已有当前直接消费者证据并入库具名。入场/复活共用ClientScenePositionCatalog，保留XYZ、用途编号、原行身份和歧义诊断；用途筛选不自动替代本地入场/复活选择策略。GATEWAY和NORMAL几何按原生分开的种类索引查找，数值原键等价，不把其他种类同号记录判为歧义；同种类重复仍拒绝。详见[本批闭环](../history/research/impact/ai-scene-outer-fields-20261016.md)。

场景格式版本、普通区域→NORMAL几何引用/类型/XY及位置标记XYZ已有当前原生消费者证据并同步规范库；普通区域引用不是事件ID。普通生物模板的等级、类型和静态标志具名并走公共读取，仍与实例等级、运行flags及未知位语义分开。[字段闭环](../history/research/impact/scene-field-consumers-registration-20261016.md)保留完整来源和待集中测试范围。

定义来自当前场景、Biology、AI、模型边界和巡逻Catalog，保留client_key、源槽与来源。生成定义、运行actor和AOI视图三者分开；视野离开/重入不复活、不重置权威HP或生成计数。mode0..6按各自候选状态机选路/等待/终点，未知布局、条件、联动物件或事件保留诊断，不套普通循环。

AI组外原5扫描概率、原9保持距离概率的参考消费者已核实并写入同库，当前业务仍待验证。组外BYTE统一按当前uint32解析后取低8位，精确空串为0；三组HP门槛另有typed signed输入。原9正概率现已接公共退避：Hunt无匹配阶段或战斗行为HP门满足时，严格整数秒`now>last+3`，失败概率也消耗间隔。范围来自最大攻击范围的一半，近身门再乘0.95，不能误用模型尺寸或距离平方。目标/实际步进复用当前碰撞裁剪，缺碰撞/阶段输入拒绝并诊断；退避中排除普通攻击和技能，死亡/租约失效/改目标/外力移动按公共生命周期清理。XY、基础范围与现有仇恨选敌是明确的本地适配边界，普通追击/Return的完整寻路和主动扫描仍未由此恢复。挥空继续保留待验证，详见[退避与事件字段闭环](../history/research/impact/ai-retreat-scene-events-20261016.md)。

传送门原3首个事件ID已由当前reader及事件程序查询消费者确认，同步具名入库。公共事件槽读取区分6列隐式kind0与9/13列两组显式(ID,kind)，保留源槽号；自动触发仍受既有家族资格限制，读取未知kind不授予执行能力。

已确认的Biology→AI、场景布置→Biology/巡逻引用及XY、巡逻第一点XY、115列布局的位置选择模式已同步规范库语义列和Catalog；AI三组技能引用由当前客户端查询C_Spell的链路确认。其余巡逻模式枚举、AI选敌/阶段/概率/时间和生成数量/重生仍按各自候选证据处理。原序号、版本限制、实际迁移及待测范围见[字段登记](../history/research/impact/ai-scene-core-field-registration-20261016.md)。

数量/重生/初始启用按当前映射与注明来源的V15候选执行；范围/碰撞/高度不足不能随机补点。运营活动开关与真实任务/阶段事件分开，不按NPC名字屏蔽，也不因静态表存在就执行全部脚本。

阶段调度按已读清的参考规则检查2→1→0全部血量门槛，无匹配时不默认进入第一阶段；战斗概率回退复用一次随机值，定时技能共享待执行队列、各阶段独立计时。定义存在与当前施法能力分开，冷却中的队首不阻断后续技能。mode3数量大于可用点数时保留生成器，由空点限制实际出生，死亡释放点后按资料延迟补回。来源字典已保存27个核心槽位的布局/参考映射，当前业务状态仍为待验证；阶段/生成器见[研究与实现](../history/research/impact/ai-stage-spawn-runtime-20261016.md)。

三组剩余12个参数已按参考消费者接入阶段喊话、阶段附加效果、战斗技能喊话与定时列表重填喊话。阶段效果通过场景公共效果队列提交，提交后共用属性/控制/Buff发布、到期与移除；已有同效果时跳过但不消耗阶段机会，提交成功后本次出生不重加。阶段副作用不要求存在可执行伤害技能。文本在Catalog冻结，缺失或替换语法不合格返回来源诊断；站桩怪物也用出生身份校验消息，不依赖巡逻状态。所有合格地图/临时普通怪共用同一入口；独立的玩家召唤物调度不能据此宣布已采用普通怪阶段状态机。当前确认/参考边界及待集中测试见[分组闭环](../history/research/impact/ai-group-runtime-20261016.md)。

挥空技能已独立绑定原组号、DWORD引用及合格公式范围内的当前技能定义，定义解析不授予执行资格。最新MCP核对确认V15分组没有当前挥空槽位，不能以旧概率失败或命中Miss分支认定触发规则。现有怪物玩家目标执行器只支持模式4/5，Catalog和运行时共用相同准入，模式0明确诊断；它不再默认为对主仇恨玩家施放。挥空实际触发及目标策略仍待证，[研究与源码边界](../history/research/impact/ai-whiff-trigger-20261016.md)不作为接入完成或实机验收。

## 移动与表现

当前C46982报告SourceXY及目标/控制数据，S65238确认已核源坐标；SourceXY不是已证明的服务端路径模拟。地图碰撞、速度、控制/距离和动作资格按真实能力校验。跳跃、相对高度、朝向与动态动作继续用当前codec和模型资料，不把旧固定参数当全部地形规则。

受伤资格与AI/巡逻资格独立；没有可执行AI不代表不可被玩家攻击。伤害、死亡、尸体/注销、生成器释放与地面奖励分别使用公共生命周期；表现飘字不再次扣HP，AOI移除不制造死亡。

已习得翔天术/急降的[执行链](../history/implementation/combat/player-glide-dive-execution-20261016.md)已接C41097公共自身施法。高度报告在真实接纳时一次消费，绑定本次施法与当前flight，跨过动作hit延迟后仍保持原资格；急降无需新报告。Map持有滑翔/急降与清理，普通跳跃不能覆盖活动滑翔/急降，控制/死亡沿公共生命周期撤销飞行贡献。活动快照和当前时间物理投影补入公共发布，不依赖PG；只对已具备实体呈现能力的观察者生效，不宣称普通玩家完整AOI已完成。实际三维落点及客户端按键/动画仍待集中实机。

## 任务/场景图与跨图

Map生产自然场景事实及真实步骤，Game维护角色事件进度/资产业务，双方以固定来源FIFO、hash/防重、预约/决策/完成及退休credit接线。传送先退休旧场景责任，生成准确新票据及目的地，在到达确认后安装，不硬编码某个地图/任务放行。

事件已排队、延时根已接受不表示所有分支/复杂图已完成。脚本变量、条件、联动物件、场景资格和持久进度按原类处理，未知宏不得删除条件后继续成功。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [five-service-map-business-migration-20261014](../history/implementation/services/five-service-map-business-migration-20261014.md)
- [five-service-map-scheduling-20261015](../history/implementation/services/five-service-map-scheduling-20261015.md)
- [five-service-map-scene-event-runtime-20261015](../history/implementation/services/five-service-map-scene-event-runtime-20261015.md)
- [five-service-cross-map-event-integration-20261015](../history/implementation/services/five-service-cross-map-event-integration-20261015.md)
- [scene-patrol-all-modes-adaptation-20261009](../history/implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)
- [impact-generator-adaptation-b21-20261009](../history/research/impact/impact-generator-adaptation-b21-20261009.md)
