# 翔天术与急降效果层接入

日期：2026-10-13。按用户“先把技能的效果实现了吧”接入通用1997主动空中运动、1996急降、飞行来源清理及当前S47983出口。当前资料与两端MCP算法证据见[前批研究](player-glide-dive-research-20261013.md)。仅效果层与现有跳跃的共享运动事实接线，任务get_spell、kind13技能接纳及完整按键施法流程仍未实现；不能宣布R／双按S已可实机使用。未部署，新增场景待集中测试。

## 实现与公共复用

- ClientEffectCommandFactory 的Movement族增加1996/1997。1997按当前P1读毫秒，非正采用已读V15候选1秒；追踪参数-1与未知额外参数仍给出明确缺口。候选原9 bit0x40000选择滑翔，其余1997走主动抛物线运动；没有62048/62049成功白名单。1996目前只接当前零参数族，非零辅助反应参数保留诊断。
- CandidateEffectActiveFloatCommand 与原2000的 CandidateEffectFloatCommand 分离。主动飞行保留Runtime、来源instance和受术者精确身份；1996在同一 detached effect graph 内移除候选飞行关联flag0x20000的实例，再登记下降命令。普通属性、技能冷却、控制、Buff通知通过原Cleanup与公共提交出口回滚，无独立属性清零。
- 翔天根的1809冲刺继续走原施法Movement/碰撞截停；2051加速、1081子效果及62050的2204冷却修饰保持公共消费者。新增逻辑不会将滑翔当作受击浮空，不写NativeFloatUntil、不强制锁住玩家普通移动，也不因自身起飞取消当前施法。
- CandidateActiveAirMotion 按当前mode4重力、mode8的0.8倍时间/终端下降速度-5，以及负激活mode6计算有界候选轨迹。参数输入有限且上限600，超范围明确拒绝；不是任意地形的权威Z或完整V15服务端公式复刻。原始跳跃力度、一次二段配额及原始回包顺序不变。
- 现有C36684成功保留后，将有限高度和场景时间记录到共享角色；原62005/62006成功后仅登记TrackOnly运动事实，用于后续效果资格，不增发普通跳跃落地消息。滑翔要求已知活动空中状态、新鲜报告、高度容差及可移动控制；急降复用已有运动，允许没有新的C36684。
- WorldEffects在预检阶段计算完整提案，提交后才更换活动运动和登记事件。下降复用当前负激活；自然候选到地面、源实例被移除、死亡或切回普通跳跃会清理飞行关联贡献；清理失败保留原状态重试，不把未清理当成功。换图/断线租约退休复用既有场景/Runtime清理，没有恢复已失效飞行实例。
- 场景事件新增明确AirMotion/ActiveAirMotion载荷，WorldEffectPackets复用 JumpPackets.AirMotion 输出当前S47983，不把三个浮点当XYZ，不替换为旧消息号。已可见观察者按既有日志游标消费，同一退休状态不重复记录。发送失败不重做Once；旧租约不能提供高度或修改运动。

生产修改共10文件：Domain/CandidateCombatEffectProgram.cs、CandidateCombatEffectRuntime.cs、SharedSceneInstance.cs、SharedSceneWorldEffects.cs；新增Domain/CandidateActiveAirMotion.cs、SharedSceneActiveAirMotion.cs；Persistence/ClientData/ClientEffectCommandFactory.cs、ClientEffectCommandHandlers.cs；Protocol/WorldEffectPackets.cs；Hosting/ZoneSession.cs。

没有增加PG连接/实时位置写库、数据库结构升级、静态资料副本、资料导入或字段改名。原9仍是未确认字段；V15 flag对应保留候选身份，不能将该实现反过来当Impact字段语义确认。客户端与包索引哈希保持前批样本，新增宏业务采用前批已读清V15调用链与当前Impact输入/物理映射，本批没有新增IDA查询。

## 明确边界

1. 按键使用入口尚未闭合：kind13仍不收入普通职业SkillCatalog，任务get_spell/学习状态及动作651/652/653完整时间线仍待接线。本批可由公共效果提案生产者执行合格命令，不能把效果可执行等同技能已经学会并可按键释放。
2. 当前落地按返回起跳支撑面的轨迹估计；屋顶/坡面/跨平台/水域/坠崖真实碰撞高度、客户端落地同步及精确垂直时间仍待确认。没有按技能写Z=0或补造落地ACK。
3. 普通2000受击浮空路径保留原控制与输出；未宣称追踪浮空、1996非零辅助反应等整族参数完成。受到真实控制仍按原控制门拒绝滑翔。
4. 事件对当前已可见实体复用既有广播；新进AOI的完整飞行快照与其他玩家实体呈现属于既有视野缺口，未在这批扩大为完整多人飞行验收。
5. 飞行来源flags仍为V15候选；疲惫资料期限及提前落地清理通过原来源生命周期处理，实际画面、重复施放与当前flags语义需集中/实机核验。

## 必要检查与集中待测

最终 `dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore` 增量编译0警告、0错误，日志 work/tmp/glide-effects-build-final-20261013.log。修改10个生产文件的server:reuse:check通过；选定文件git diff --check无空白错误。最初增量编译暴露3项nullable问题，已在原功能区域修复后完成最终编译。

测试未编译、未执行：EffectCommandFactoryTests增加当前62048完整宏/62050冷却、62049下降、62005普通主动跳与58078受击浮空区分；新ActiveAirEffectTests已登记Program，覆盖共享普通跳跃事实→滑翔、非零高度/mode8、可移动、无新高度报告急降、同图清理只去飞行关联效果、负激活、退休不重播及旧租约拒绝。

集中阶段继续核验真实宏链冲刺与碰撞、速度/疲惫/冷却实际贡献与撤销、掉线/换图/死亡/来源移除、不同1997来源、忙重试/提交失败不重复位移、技能完整动画、晚进视野及特殊地形。没有编译测试工程、运行模块回归/联测/压力/故障注入、访问开发PG数据、数据库升级、备份或重启服务。
