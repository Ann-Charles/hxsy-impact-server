# 破风横扫释放顺序与多道冲击波修正（2026-10-17）

用户实机纠正：先释放直线冲击波，范围内多单位时同时向多个单位出波。此前[关联直线攻击接入](whip-sweep-linked-directional-fix-20261017.md)把子技能挂在父伤害之后，并用S42606完整动作表现每道波，属于错误阶段/呈现候选；本篇取代该执行方式，旧失败与原报告保持原件。

## 定位与当前资料

先读取真实五服务和Map输出。本轮起始Map实例`e48d7ba4-249c-4599-80c0-f97e5fbcbc6b`刚加载S002，未记录新的本技能施放；不从空日志宣告技能正常。源码显示父先结算直接伤害/原根，ScheduleLinkedPlayerSkills再按命中受体创建子攻击；子伤害已提交后才发送完整动作。旧实际运行快照的最小复现准确失败于`The generator dealt direct damage before launching its shockwaves.`，见`work/logs/20261017/whip-wave-before.log`。

期间工作区另项资料更新将统一ClientResourceIdentity切换到索引`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。本轮没有复制旧库、篡改匹配门或终止导入器；待其语义/碰撞导入释放锁后，最小复现改用统一身份和准确库。新C_Spell/C_Enchant/C_Biology SHA-256分别为：

- `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`
- `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`
- `75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06`

核对source_tables/source_layouts/field_dictionary与当前行，证据在`work/exports/whip-wave-20261017/current-data.json`。新旧索引的本技能控制一致：父52560/52992为kind18、target4/shape0、动作2194、范围程度8，关联原53为`52563$3$0`/`52999$3$0`；子52563/52999为shape1、原动作-1、长度20/22、宽8、投射资源`s318831`、速度30、根121010及120tenths。父/子各自伤害系数与原始字段保留，不把C表当作准确S表或证明官方数值算法。

## 当前原生呈现证据

规定`ida:check`及实际身份核对通过，`192.168.1.9:13336/mcp`为game.bin、base`0x140000000`、完整SHA-256`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。原查询、函数及身份在本批导出目录；没有更换IDA会话或修改客户端。

S47988的`1404371B0`从准确source actor取呈现组件，把cast/skill/target/终点/动作交给`140473880`。后者action=-1的shape1分支直接向演员发送资源事件17，携带投射资源、终点和速度等原值，随后离开该分支；不需要为每道波再排完整演员技能。S42606则走完整动作/资源时间线入口，不能用它承载并行的无动作投射子技能。

`decompile`虽然请求更大行数仍在803/1685行截断；随后通过同一MCP的只读py_eval读取731行后的完整伪代码尾部，保留截断原件和补读记录。投射分支位于合并代码867..989行，明确检查action=-1、shape1并发布事件17。使用既有45字节S47988布局，当前source actor、各自终点和动作FFFFFFFF；没有新增RMI或猜扩展字段。新内部TriggeredProjectile仅供服务端选择这一已知codec。

## 公共阶段与飞行

按kind18父发生器、shape1伤害子、无独立动作、已知投射资源和有限正速度资格化整类数据，缺失值返回`linked-directional-projectile-generator-unqualified`。GetTriggered将原无动作归一为0；其内部0与线上显式FFFFFFFF分开，不将归一值0直接用于原生播放。没有技能ID白名单。

父在原Motion精确效果键一次性选取公共范围受体并出波，上限沿原关联控制3；此前hit-like键只推进，不先扣父伤害。保留既有施放/首命中费用阶段、资格与共同提交，首命中资产回执经公共ResourcesCommitted发布；同一施放不重复扣费、冷却或血能。

所有波在同一场景时点固定原点/各方向并发布，各分配独立子cast身份，防止呈现/结果串线。使用父现存范围资格决定发射方向，使用子自己的长度、宽和速度推进各条路径。场景Tick按已推进距离扫过路径；每波记录已命中的准确incarnation，离开后不重复命中，同一目标可分别受到不同波的攻击。近/远目标随路径推进分时命中，不在发射前或父直接伤害中扣血。

命中仍复用原LinkedField独立子伤害、即时攻防/元素、护盾、根/Buff、血能爆发命中、共同HP/死亡奖励/威胁及公共结果出口。地带/效果型关联保持原阶段。源租约、死亡/退休、场景预约/延后和容量门保持；日志新增`local linked projectiles launched`与`local linked projectile impacts`，对应父cast/并行波数和各子cast/推进距离/受体数。

父发生器不直接结算伤害、原53上限/目标选择、当前几何与扫掠时序均是依用户明确玩法和当前原值采用的公共服务端候选，不声称官服算法。移动目标、边界体积、静态遮挡、源装备切换、退场/并发与PvP仍待集中测试；真实多道波同时出现须用户复测。

## 验证、构建及运行更新

`LinkedDirectionalLaunchTests`替换旧即时命中场景，通过原`LinkedDirectionalSkillTests`集中入口登记。本轮仅独立编译这一测试文件，使用规范Catalog、生产适配器/场景/效果与合成属性/两切片，不编译整个测试项目、不写PG、不跑全量回归。

`whip-wave-after-final2.log`四个场景覆盖基础/变体×单方向/多方向：释放前无直接伤害，先有1/3道波、同一时点且各有独立cast；三波上限；只有S47988/-1，无重复输入/冷却/完整角色动作；近先远后；后方/侧外/超范围排除，变体独有长度覆盖；每波同一incarnation一次，子独立伤害/持续易伤6%、费用/血能一次以及完成不重播。四场景分别5/11/6/12次子命中，是合成布局多波相交的结果，不是官方伤害/波数验收。

过程失败保留：最初缺using的编译失败；工作区在途ConfigureSceneScripts接口尚未写完的失败；资料更新中旧库不匹配新统一身份及准确新库被导入器锁定；无动作归一值误用FFFFFFFF的资格拒绝。没有把这些失败当成功证明。完整Foundation构建还被正在运行的ClientData导入工具DLL占用；改为一次五宿主及Service.Manager的完整依赖增量构建，未触碰导入器。最终`whip-wave-five-service-build-final2.log`为0警告/0错误；六文件reuse及选择文件diff检查通过。

运行更新前核对另项发布的Core为`0e5672...`，本次已完成修复的Core为`e308e3...`，确认尚未包含最后修复才继续；没有重复部署已生效版本。沿用本聊天技能复测更新授权，五服务共同优雅停止，均`forced=false`，刷新已停止host pins、复制完整构建及依赖、顺序启动。既有运行配置已由资料更新选择准确f6索引；本次没有再次迁移资料库或业务PG、建备份或强杀进程。

14:37认证与完整依赖核对：Archive/Login/Game/Map/Gateway PID30828/27800/29632/3376/33308，全部Ready并接纳业务；6545–6548正常监听；54/15/58/52/17个运行文件均与完整构建一致。共用Core SHA-256`e308e349143970c557cd30b4b2e3ca362f0f35ffea6f015c15524d76b5696e85`。

流水见`work/logs/20261017/whip-wave-{prestop,stop,configure,deploy,start,fleet-after,deployment}`对应log/json；新旧故障最小复现和构建原失败同目录保留。在用正文/协议改写前副本位于`docs/history/snapshots/20261017/whip-wave-launch/`。当前确认源码、最小复现、发布与健康；不宣称多方向视觉和所有职业组合已实机通过。
