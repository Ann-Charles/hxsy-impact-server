# 公共追击：准确选择、受击轨迹与零期限根

## 范围与依据

接续[战弓木桩批次](../../validation/skill-release-bow-held-and-costs-20261020.md)，服务于“21职业全部技能逐项木桩验收”的共同专项62009。此前108项真实通过及所有历史失败保留，本批源码或纯内存结果不新增真实通过数，不运行Boss。

当前Impact `18.0.1.58`，game SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，继续使用同一只读规范SQLite及Catalog。沿用已保留的[当前客户端输入链证据](../../research/impact/pursuit-public-entry-closure-20261020.md)及local020/021原件，没有新开IDA查询或新增V15依据。现行C表不是服务端静态表，以下公共业务映射和支撑框架均保留本地候选边界。

当前62009为自身C41097，选中目标不在该请求内；当前1997/P1=-1且其余参数为0提供追击语义。普通重力35、普通段位移上限16、mode4零速度但正activation能够启动的当前消费依据，与缺乏权威世界Z的事实分别保留。没有改用mode7把相对rise伪装成绝对Z，没有命名单个职业或技能的成功例外。

## 共同机制

`SceneSelectedTarget`替换原裸actorId选择，记录准确`CombatEffectEntity`和单调选择代数。C18447只用真实成功发布的不可变兴趣集合解析；旧输入快照不能覆盖较新的AOI移除。重复同一有效选择不换代，clear、无效选择及retarget使旧capture失效。召唤物、魅惑、GM默认目标和兼容入口统一经公共验证读取，移除GM影子缓存。死亡、退役、旧lease、同号新incarnation及未发布身份均不能接管旧选择，清理不再依赖手里剑推进。

受击float真正共同提交时，安装不可变`SceneVictimFloatTrajectory`及同代事件；准备阶段不改entry。轨迹保存准确owner/source、generation、runtime/source instance、原始时钟/参数、控制期限、估计落地期限、XY和移动序列。普通采样由`CandidateAirMotionKinematics`统一保留16位移上限及独立原始速度，不将上限平台误作速度0；普通跳跃和主动运动复用该采样点，特殊mode6/8保持独立语义。原有控制期限候选来源标签保留，没有将控制解除等同于已证明的客户端落地。

1997/-1编译独立`CandidateEffectTraceFloatCommand`，2000/-1和额外参数继续准确拒绝。第一次完整资格捕获原owner lease、选中身份/代数、同一目标轨迹对象/代数及施法者锚点/移动序列；Map预约把目标加入真实只读参与者。等待或重资格化仍带原capture，不能转追后来选择。preflight、实际接纳及延时self效果点分别核对；真正效果点才取目标当时高度，形成施法者自己的零初速mode4自由落体。所选目标不增加根、伤害或奖励，准备不发通知或预先消耗资源。

相对支撑资格为明确本地政策`local-same-stationary-ground-anchor-relative/v1`：同一场景、准确同XY锚点、有效ground baseline、无中途移动/其它空中运动。它不是SMP地形或世界Z证据；邻近XY、未知支撑、起跳、强制位移或新的目标轨迹均不能绕过。FloatDown后已知残余下降另保留完整物理段用于ground-baseline拒绝，未知下降不制造高度。代次、死亡、位置/来源改变、自然结束和退役均走公共失效。

延时self效果的接收者仍是施法者，不能据此遗漏原选中目标的只读依赖。Dispatch额外等待capture中准确目标的其它Map时钟/HP预约释放，再核原选择、原轨迹及当时高度；直接重资格也准确拒绝被其它根预约的目标。等待期间不安装根、不发运动、不提前消耗；等待超过原轨迹期限则拒绝，不重选新轨迹。

同批“先位移、再浮空”曾错误保存位移前的序列，使下一次快照把本批自身位移误判为后续移动而提前退休。公共准备现在按每次实际clip后坐标变化逐次累计完整entity的序列，轨迹保存真正post-apply序列；先移出再移回仍累计两次，不能因最后XY相同恢复已知支撑。no-op不增序列，后续真实移动仍退休原代一次。生物owner-retired在nullable轨迹返回前清理准确身份的残余下降，原失败和改前/改后哈希见`work/tmp/victim-float-staged-movement-fix-handoff-20261020.json`。

当前62009的空effect_duration沿Catalog和注册根公共算法实际映射为0，而非100tenths或-1。一次性追击运动不把该瞬时根instance当持续生命所有者；根按真实0期限到期，运动仍按自己的落地期限结束。提交前继续严格核原capture，提交后的自由落体独立于之后的clear/retarget/目标renew。这是本地生命周期策略，没有延长静态根时长或强制保留Buff。

## 原生发布与边界

新受击代次journal发布原始初始化，明确不声称消除了网络送达时差。晚入观察走同源采样；S47983没有剩余16上限预算/原始elapsed字段，无法准确重基的上升或平台段暂缓快照并留定位诊断，下降离开平台后再补。既有观察者同代不反复重启物理，替换/退休区分代次，旧观察不恢复已退休轨迹。无typed轨迹的历史正FloatDuration事件只保留明确原始启动，不再用D-dt冒充当前轨迹，更不能提供追击高度。

没有由此宣布全部地形、绝对追击高度、图形按键/画面、完整碰撞、伤害倍率或掉宝通过。新运动记录保留真实commit时的cast、source/target incarnation、选择/轨迹代数、效果点高度/时钟及本地frame政策；prepare日志不冒充commit。

## 编译、窄验证与真实验收

产品构建按实际修复需要执行，原件均保留：首次Map可空view访问CS8602；提供空已发布集合后retry01成功（8.35秒，Core9003…）；补延时目标预约门后retry02成功（18.52秒，Core716B…）；修复同批位移序列后retry03成功（19.36秒、0警告/错误）。最终1201份产品来源冻结、五宿主196工件闭合，Core为`B942CB669F129D591E8B462CD576F28EE7DB39701A02836753861925397CA638`。最终证明`work/tmp/skill-release-pursuit-fix008-retry03-product-build-proof-20261020.json`，SHA`F28B3EFF1C6CCCC74A67DB691A1CA304A884395001BC6C61299B8180DE475B0F`；来源清单SHA`AB51D5791FA0B2A4EBA92F0538CF82F27C33F6F0679F203D7C773D649E5A2581`，工件清单SHA`80C2CF532D33FAEA96A70703A5A94A30975DF174DCBDCB061A2A3A86FB16A282`。这是构建事实，本批未部署。

工具首次CS1674来自把`SceneMapActionReservation`当IDisposable，已改用公共`AbortBeforeCommit`。其后因测试补齐及实际公共修复做对应必要工具增量；retry04在Windows PowerShell5.1预检因JSON数组包装误报整份清单漂移，尚未启动编译或测试，另留`work/tmp/skill-release-pursuit-fix009-retry04-preflight-failure-20261020.json`。改用当前PowerShell7.6.7逐项核对后，retry05工具构建26.27秒、0警告/错误，519份测试来源及产品工件冻结且Core一致，工具DLL为`8F15EA67B1C41251B809D552822414D19FB2B67D3AB141291020A4F8D8A4DC6C`。证明`work/tmp/skill-release-pursuit-fix009-retry05-harness-build-proof-20261020.json`，SHA`2A26588E0A4F603486632638B0E149A6E4065F962D6B2FB4F26BFB8B3C4E2E92`。

`server:pursuit:mechanisms -- selection|trajectory|trace`只调用已构建的对应纯内存组及其直接需要的当前只读Catalog，不初始化PG、不进入全量runner。实际结果分别记录，未把请求组数组当作完成记录：

| 实际执行 | 结果与验收边界 | 原件 |
| --- | --- | --- |
| 首轮三组入口 | selection正常返回并已进入trajectory；后者因测试未先结算零期限根而触发正确CAS拒绝，后续trace未运行；当时没有独立selection完成标记，其完成依据为冻结入口的顺序及已进入下一组 | `work/tmp/pursuit-public-mechanisms-test-001-20261020.log`及同名json |
| trajectory002 | 补测试先按公共Snapshot结算到期根后整组PASS；未削弱产品CAS | `work/tmp/pursuit-public-mechanisms-trajectory-002-20261020.json` |
| trace002 | 当前62009真实Catalog/适配/0期限根及独立下降段已完成；后续合成正例缺Buff绑定准确拒绝，测试改为公共participants/bindings | `work/tmp/pursuit-public-mechanisms-trace-002-20261020.json` |
| trace003 | 暴露同批位移序列真实缺陷；保留失败后修公共机制，没有放宽未知frame断言 | `work/tmp/pursuit-public-mechanisms-trace-003-20261020.json` |
| 最终trajectory004 | 实际退出0，含cap16/原速度、代次、FloatDown残余、晚入投影及新单次位移/往返/no-op三例，后续移动各仅退休一次 | `work/tmp/pursuit-public-mechanisms-trajectory-004-20261020.json` |
| 最终trace004 | 实际退出0，含当前62009的零期限根、效果点采样、原选择/准确身份、未知支撑拒绝、延时更新/到期拒绝及其它根占有目标期间等待、释放后同capture重新核准 | `work/tmp/pursuit-public-mechanisms-trace-004-20261020.json` |

最终两日志SHA分别为`D392006AF92FC19D4EF455AE267E782E9FE15ACFFC8A75F18A9BE99B4B299E43`和`A3E13BF2FD2A7F8CBA3B438A385FF4326109712C31F7B97696D90C7FBB194BFB`。selection实现未再改变，复用首轮正常返回的有效结果，不因后续构建重复跑。模块修改文件分批reuse检查通过；两次独审未发现最终选择/预约或位移序列缺口。owner-retired/null轨迹残余清理已源码核对，但尚无专门覆盖“FloatDown后轨迹空、再退休”的运行用例，不能称该组合已测。

真实前置来源另以已发布冻结快照Core763B…只读核准，未混用正在重编的工件：同514个非零职业mask定义及同一已解码闭包，主动1997和受击2000均无路径；保留伙伴2/3/4/5的12个基础技能、13效果节点均无gap/外部子来源及1997/2000。54009→49445已闭合为2051属性来源。此覆盖不包含所有1999触发技能、装备/Road原事件及其它伙伴，不能据此宣布全游戏没有合法生产者。62010有2000(4000)，但无C_Spell定义/直接root来源，且保留1822消费者缺口；35317/2072的同数值是生物模板参数，不能伪接效果来源。详见`work/tmp/pursuit-owned-float-closure-supplement-20261020-004.md`、`work/tmp/pursuit-owned-float-closure-proof-20261020-004.json`和早先`work/tmp/pursuit-real-native-minimal-plan-20261020.md`。

怪物37086仅在纯内存检验公共机制，不是角色合法技能或原生正例。现有普通self工具会选自己、ordered步骤等待完整父观察、普通抓帧缺47983，真实追击仍须补同一观察内准确条件入口和完整运动尾窗。取得合法真实前置之前不强授、不用GM制造浮空、不拿施法者跳跃补验。62009保持专项待验，所有当前真实通过仍为108项、历史记录118条，本批不新增或改写通过记录。

接续时保留这一专项缺口，优先推进太刀原持久身份的左右普通技能木桩；已通过项不因本批编译重复跑。必要运行更新前按公共入口核准准确当前构建/进程及完整依赖，不能拿本批未发布的Core作为原生验证pin；62009合法生产源/工具同窗改造、低专精档位、未知来源及RoadKind3另行逐项闭合，仍属于21职业全技能目标，不从分母移除。本批无登录、PG读写、迁移、备份、服务启停或部署，所有真实账号、角色和业务数据保留。
