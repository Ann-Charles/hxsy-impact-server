# 无投射连锁动作公共资格与109原失败（2026-10-19）

本批按当前Impact原值、完整动作资料及说明修公共类别，不按51565放行。本源码收口时仅改实现/文档，未自行build/native/PG/部署/启停；随后总负责人已将六文件纳入[production130](../history/deployments/remaining-professions-public-node130-20261019.md)必要构建和完整发布。109仍为准备前拒绝，无动作、结果或HP；130后实际新批另验，不能回填。

## 实际失败与当前资料

准确原件为`work/logs/20261019/remaining-dragon-staff-all-right-109/input-2979-51565-8.json`；Map100实例`24a84172ba434ac3a8a097f74aed7e4d/stdout.log`第491行明确`skill-chain-travel-speed-unqualified`。角色2979、51565正登记88，实际C59811为`A3E96DC9500300C00000`，原S40994拒绝帧为`22A06DC900000000000000000000`。Action/Result/HP均0。该会话已真实Confirmed释放epoch7/v168、ownerAbsent；此为会话保存边界，不是该技能成功。

当前只读规范库为`impact_client_18_0_1_58_idx_f6ca849d0efe.db`。Game完整SHA为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，Index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，C_Spell SHA为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。先核source_tables/layout/dictionary，再按client_key查询；完整原值审计矩阵保存在`work/tmp/remaining-dragon-staff-chain-109-current.json`，不作为第二套运行数据源。

51565为kind18、target4、shape9、action2297、flags32、class262144、selector30；原15投射资源和原17视觉速度均为空。原41为6、42为5、47为5、48为1、49为-5，原53为空，原63为122099，职业原81为-5。说明写明对敌人连锁打击并在自身周围形成冰雪元素强化队伍；不能从空视觉速度推断无效技能或资源不足。

现字典已确认原17→float+176是执行视觉速度，当前视觉分支零值可用40；这不构成服务端伤害计时的官服公式，也不应给无投射动作硬填40。原42/47的总目标数/查找半径仍为本地业务候选，原48/49不改名、不扩大用途。此次96条shape9按原15/17分层：16条无projectile且无speed（15条NPC kind6及51565这1条player kind18）；5条有projectile但无speed；其余75条有projectile及正speed。准确全量分层以原矩阵为准，不按模板/样本ID决定能力。

四当前体型b/g/l/s均有真实KFM action2297→shoot198；Motion SHA为`48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。每体型KEY_INFO声明7、KEY_Table恰好7：start0、e1 0.000001、s1 0.004、_hit1 0.44、_hit2 0.748、hit1.272、end2秒。公共Timing仍决定实际投影后的hit offsets、完整effect keys与reaction；本修不绕过动作缺失门。

## 公共映射与候选时序

新增ClientPlayerSkillChainCatalog统一Map和原兼容入口的shape9资格。要求当前完整87字段/C_Spell身份、player kind2/18、target4、正实际action、已qualified完整Motion动画和hit/effect/presentation数量、1..128总目标数及正original47候选半径。未授予player kind6能力，也没有新增NPC入口。

正原17仍生成VisualSpeed typed策略，保持既有distance/speed候选调度和原正speed调用者。无原15且原17空/0才可生成ActionBoundary；该类别还拒绝preparation、keeping、charge、移动/空中动作或原53链接冲突，不把未支持的travel/release图刷成普通链。缺speed但有projectile、非法负/非有限speed、未知图继续准确诊断；未套用视觉默认40。

ActionBoundary策略保留空/0原值，旅行时间为0；上一目标完整动作切片实际结束后才找下一个当前合格敌人。下一跳重锚自己的StartedAt，首个hit与后续hit按原已qualified Motion offsets执行；不是在当帧凭空补一份伤害，也不把原cast的过期后续键当新跳完整时序。此为明确本地无投射链策略，不宣称官服逐跳周期。它不移动caster/target，位移仍由原公共Movement图另行资格处理。

Domain逐跳再次核typed策略绑定同一Skill/action/C_SpellSHA和原15/17，保留有限时长/溢出门、上一目标incarnation、实际最近合格敌方选择、visited唯一实例、ChainLinks上限，以及原S47988链展示、独立原HP/命中公共提交。没有预载目标组、制造命中或放宽控制/源图/资源原子性。找不到合格下一目标按原合法停止。

## 根图和验收边界

当前122099为1084(100,122032,1)，122032为7004(100,mode3,friend1,radius15,122033,70)，122033有2031(25,20)、2043(15)、1082(100,122102,120,1)，122102为2096(8)、最大5层。该图继续复用已有完整program/recipient/原实例/属性与根提交，不因修chain跳过任何门。说明中的队伍Buff、双击、暴伤上限与-5龙力分别验；本节点只解除错误的统一正视觉速度前置，不声称这些效果已通过。

下一实际最小验证使用原保留角色2979和真实合法分支：单目标先核51565正常动作、完整3切片、准确HP和龙力；随后实际分散多目标核最近查找/唯一incarnation/最多5对象、每跳完整键、原S47988/结果/HP闭合，另核队伍Buff准确源及自然移除。Miss、无下一对象、控制或资源拒绝都按实际记录，不能由输入接纳宣称全部效果成功。新的stagger tests需独立正确harness构建，不能被本product源码替代。

本批只涉及新增Domain CandidatePlayerSkillChainTravel、ClientData ClientPlayerSkillChainCatalog，AreaPolicy新typed字段、SharedScenePlayerTargetSkill.TryAdvancePlayerSkillChain小区，以及MapRuntime.TargetSkills/ZoneSession的链策略解析小区。未改51552/122080或他人资源tail/anchor工作区。修改文件清单及SHA另见`work/tmp/remaining-dragon-staff-chain-109-public-files.json`和stable记录；本轮仅定向轻量检查，实际行为待验证。
