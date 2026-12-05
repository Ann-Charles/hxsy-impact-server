# 玩家施法位移与圣剑跃击接线

后续[短按松开及成功出招中断修复](holy-sword-held-release-20261012.md)保留位移链，修正满能量单击误爆发及完成蓄力误发S63186；前批落点TCP通过不等于剑击画面验收。

2026-10-12。用户反馈圣剑第三个技能跳起后原地落地。13:51运行副本PID19120的日志确认
52603实际登记了动作2125及命中计划，源代码却只有怪物施法调用`TryExecuteSpellMovement`。
玩家执行器仅在命中时处理根效果；1802属于独立`Movement`阶段，不在根效果Once／Start中执行。
此前圣剑伤害测试没有断言角色坐标和强制位移包，因而遗漏此链。

## 依据与范围

- 当前规范资料库`work/runtime/sqlite/impact_client_18_0_1_58.db`，通过现有Catalog编译。
  Impact18.0.1.58 game.bin SHA256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
  资源索引SHA256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
  当前C_Spell的52603／51166分别引用同号C_Enchant；两个根程序均拥有1802位移命令。
- 复用已记录的V15业务候选`CEC_DistanceGoto.Execute@AF0B70`及`AEF850`，样本ZoneServer
  SHA256为`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  此算法不充当Impact协议证据，详见[位移宏](profession-frequent-macro-v15-adaptation-20261011.md)
  和[地图碰撞](../scene/scene-collision-adaptation-20261011.md)。
- 当前S44113强制动作字段、mode108及速度通道沿用已确认的`SceneEntityPackets.ForcedMove`，
  没有新增消息或臆测字段，没有新增静态字段语义或库迁移。本批是消费阶段漏接修复，未新查IDA。

## 公共实现

`PlayerSkillExecutionAdapter`从当前编译程序中收集拥有Movement命令的根ID，绑定同一场景Runtime。
`ScenePlayerTargetSkillProfile.Movement`保存不可变来源；不按圣剑或技能ID增加成功例外。

公共链为：当前根程序→施法准入预检→职业资源／冷却资格→准备（若有）→出招阶段一次位移→
地图碰撞预检及原子效果提交→角色权威坐标／S44113→当前命中时间键、伤害和Buff。

- 准入时先检查Runtime、参与者和整段碰撞资料；缺地图资料在扣资源前拒绝并保留可定位诊断。
- 即时技能在第一次场景派发先位移，尚未到命中时刻则不结算伤害；蓄力技能等准备结束后位移。
- `MovementApplied`使位移只执行一次，不按多段伤害、范围内每名敌人或客户端刷新次数重复。
- 1802位移与命中／闪避结果独立；死亡或准备中断取消后不再移动。
- 现有地图截停、权威坐标、原生强制动作、移动限制和事件去重复用。越墙不作为成功回退；
  距离0的追目标移动按现有候选保留接敌间距，落点不是强制重叠到目标中心。
- 普通和自身效果适配器共用来源生成；关联领域、怪物施法、伤害公式和属性汇总未复制执行器。

## 验证

`server:player-skill-movement:check`限定四组：当前圣剑普通／爆发52603重复TCP施法，
位移阶段与墙截停／蓄力／闪避／缺地图拒绝，准备取消及租约隔离，通用技能运输与时间门。
真实技能定义、公式、宏和动作从规范Catalog读取；移动落点测试使用显式无遮挡合成碰撞夹具，
墙前测试使用单半格墙，不能把它们宣称为当前S002任意路线的实机通行验收。

四组最终通过，编译0警告／0错误，4个生产文件`server:reuse:check`通过；
Task及PowerShell部署脚本解析、限定文件diff检查通过，没有全量测试或巡检。
日志`work/logs/20261012/holy-leap-*.log`。保留失败记录：闪避测试最初未降低基础命中率，
误把Inaccuracy伤害浮动参数当作闪避参数；已改用既有FinalHitRatePercent闪避夹具，不改生产公式。

## 部署流程必要调整

现有`local_server.ps1`新增restart模式，先准备构建再停服务；可通过`UseBuildDirectory`
复用work/build内已完整构建目录，校验dll/deps/runtimeconfig后复制全部构建和依赖。
默认构建有还原缓存时不重复restore。公共Task为`server:restart`。
本次复用功能验证已产生的完整服务端构建，部署不再次构建测试或重跑上述组；无数据库结构升级。
14:20执行公共`server:restart -UseBuildDirectory`，复用已验证完整构建，14:21就绪。
新PID31252，DLL`work/runtime/server/52ae4915e6f1499bb65c281cd66a4a38/Impact.Server.dll`，
SHA256与被复制构建一致：`40384C010E386213E7A8AB6F3507C88D391F97F0BBC18CFC1D3F71322D0FC406`。
6545..6548均为该进程，health为ready，启动stderr为空；无结构升级或生产角色探测。
部署日志`work/logs/20261012/holy-leap-deploy.log`，运行日志`local-server-142056-403.out.log`。
客户端跳跃轨迹与落地画面仍待用户实机核对。
