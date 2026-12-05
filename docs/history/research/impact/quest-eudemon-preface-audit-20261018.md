# 3243至3280源神前置链与传送落地核对

2026-10-18。用户报告3244传送后先在空中再下落，且缺少应跟随角色的蓝色小球，要求核对任务表。本批为静态资料、当前消费者与真实持久角色核对，未改角色、源码、规范库或运行服务；不将研究结果算作修复或实机通过。没有使用V15补齐规则。

## 来源及当前角色

规范SQLite dataset与当前代码一致：game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。先核source_tables/source_layouts/field_dictionary，再按client_key读取。C_Mission SHA256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；S002 SHA256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。C表仅作当前资料，不冒充S端业务定义。

通过已有只读角色快照读取御神兔2807：17级，3243/3244/3245/3246均Completed，PacketField176=0。没有缺失3243完成记录；按现有服务端映射，阶段0已保存。此映射仍不等于RewardEudemonLevel完整官服生命周期已确认。

原始表审计`work/exports/quest-eudemon-preface-20261018/table-audit.json`，只读脚本`work/tmp/quest-eudemon-preface-audit-20261018.py`；角色状态`work/logs/20261018/quest-eudemon-preface/character-state.json`。它们是证据输出，不作运行定义或并行静态数据源。

## 任务原文链

| 任务 | 原前置 | 当前原始命令与作用边界 |
| --- | --- | --- |
| 3243 遗迹巨人 | 3242 done | RewardEudemonLevel 0 0；奖励还生产S002/event27、38 |
| 3244 阴影与诅咒 | 3243 done | 接取MC Event_TriggerEvent 33 1 0，同图原传送；没有额外源神任务前置 |
| 3245 少年与黑豹 | 3244 done | NPCTalk |
| 3246 灵体的真相 | 3245 done | 两项MonsterTreasureGot目标 |
| 3247 净化仪式 | 3246 done | RewardEudemonLevel 3 0；RewardAddElf 7；MC get_spell 62046 |
| 3280 源神启动 | 3247 done | 接取给130012源神经验结晶碎块；TeachingComplete 6 28197 |
| 3248 斯坎地的预言 | 3280 done | 必须先经过源神启动教学，不能从3247直接跳过 |

因此不能给3244臆加前置或伪造完成来修小球。源神相关前奏已经位于3243奖励中，后续还有3247及3280完整公共能力需要补。RewardAddElf的参数7在C_Partner中也有同号定义，但尚未核完整奖励选择规则，不因同号就确认其必须固定发某个伙伴。

## 小球：已有表演来源，缺长期阶段接续

当前C_Enchant113290名称“召唤光球”，原宏槽2072引用biology62004，原始16=3；62004中文“表演用源神蛋”，模型M600010。S622原剧情通过公共效果生产该跟随物，既有组件测试也验证其出生。S002/event27在3243奖励中明确执行Event_DeleteBuff 13 113290 0，不能为了显示小球把原表演Buff永久保留。

相同M600010还出现在biology13767“启源灵体(表演)”及特殊模板63500的默认模型。它们提供当前资源关联线索，不代表阶段0正式球的服务器类型/完整协议已裁定。

现源码QuestStarterEffects对RewardEudemonLevel仅接受0 0，持久与内存处理都只写PacketField176=0。PlayerProgressPublisher在变化时发布key1045；Map的正式源神场景安装目前来自有技能、有已拥有伙伴和准确编队的原生召唤请求，没有阶段0到未觉醒灵体跟随物的自动创建、换图/重登恢复及进入觉醒阶段后的替换/移除链。故已确认缺少该阶段的场景生产入口，尚不能声称已确认蓝球的完整原生形式。

远程Impact MCP `192.168.1.9:13336`本批预检并核模块/base/完整输入hash后查询。key1045消费者140415A50→1403D8610写PlayerData+2188；1404D2640没有阶段0创建跟随演员分支，阶段1只读已有四槽，1403C7E90是已有槽查找并不补造伙伴。仅写阶段数值不足以证明球已生成。原始job1–6保留在同批exports目录。

## 其余确定的代码阻断

- RewardEudemonLevel只映射0 0，3/4参数族明确拒绝；3247阶段3目前不具备公共执行能力。当前8条任务引用该宏，3条0 0、5条3/4，不把数量当通关率。
- RewardAddElf没有任务规则/效果注册；当前3条任务引用，包含3247。
- MC当前只接受Event_TriggerEvent，get_spell没有映射；当前11条任务奖励使用，3247的62046为“源神牵制”。需复用公共持久已学技能及注册发布，不能只塞临时快捷栏。
- TeachingComplete没有任务目标/生产者注册；当前3条任务使用，包含3280。仅发130012不等于教学完成，不能自动勾满目标。

NativeQuestStore.Check检查整份定义，现代GameQuestBusiness处理时明确拒绝非空诊断；这些属于后继实际业务阻断，不是可忽略的注释。现有背包、源神拥有/编队和技能公共能力可以复用，但不代表上述任务宏已经接入。

## 传送高度边界

S002 normal_area记录14关联原area33→event_area51；原记录为`51,557.156,231.398,6.5301,2,2,NORMAL,0,任務3244`。现ClientSceneTransportCatalog只取XY，SceneTransportDestination/ScenePlayerTransport只有二维ScenePoint；第三空间坐标原值6.5301未进入落点结构。其SQL列仍为field_004，未因本次候选高度用途直接改名为confirmed。

S64633当前线格式只有float XY和u32位置标识，第三项不是Z，不能把6.5301塞入该字段。当前消费者140425430→控制器+48→自身1403D18B0→1403EEC40包含地形/水面、原有高度、重力状态及坐标应用分支；S44113 mode101另有临时清actorData+64 bit0x20的地面重定位路径。**二维落点没有完整高度语义是已确认结构缺口，但是否直接造成用户所见飘空、应使用哪条原生落地通知尚未闭合。** 不能以固定高度、定时补包或重新开启移动轮询代替定位。

## 待接通与验证范围

按公共能力依次处理未觉醒阶段跟随生命周期、阶段奖励/源神发放/技能学习、TeachingComplete真实生产者，以及同图传送落地/空中状态清理。保留旧角色奖励和任务历史，不自动重放3243或跳过3247/3280。验证需要覆盖阶段转换、换图/重登、原演出球退出和正式跟随球接续，以及地面/空中状态下传送；本批没有执行这些玩法验证或新的部署。
