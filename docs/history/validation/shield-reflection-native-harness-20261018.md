# 51404反射盾最小原生入口

新增独立 `FiveServiceLiveProtocolTests.ShieldReflection.cs`，方法 **`ShieldReflection()`**。仅写test-only文件与本文；没有修改生产、其他测试、Program或Task，没有自行build/live。参数/源码SHA见 `work/tmp/shield-reflection-native-checkpoint-20261018.json`。这是待root统一登记/编译/执行的入口，不是玩法通过；[前置只读方案](shield-reflection-native-plan-20261018.md)保留原时点记录。

出生核对现改为准确Boss最早原始S36124：复用公共PacketReader及现行变长串/可选mask布局读取原MaxHP并核canonical；不把之后已收到S53742/key6的字典Maximum拿来当出生。原生earliest birth全hex、各本人key6原序列与最终各视图snapshot分别保留，不使用样本+1特判或修改HP。此为静态竞态修正，仍未build/live。

| 参数 | 必需/默认 | 用途 |
| --- | --- | --- |
| `HXSY_SHIELD_REFLECTION_MAP_LOG` | 必需 | 准确运行Map stdout，捕获开始字节偏移、有限追加原文及SHA；不读取其它实例代替 |
| `HXSY_SHIELD_REFLECTION_EVIDENCE` | 可选，work/logs/20261018/shield-reflection-UTC时分秒 | 本轮独立原件目录 |
| `HXSY_SHIELD_REFLECTION_ASSEMBLY_X/Y` | 可选，给则两个finite值都需给 | 两人通过公共Move和本人ACK实际集合，随后出生新Boss；旧Boss保留，坐标不冒称路径无碰撞 |
| `HXSY_SHIELD_REFLECTION_WAIT_SECONDS` | 默认45，20..60 | 每段自然观察上限；同场总300秒另行限制，不提供改率/时长/HP参数 |

复用真实2962/2963，实际左60，不制造经验或技能授予；按原生登记等级读取51404模型完整时序。既有Road不reset，先自然等旧51370/51123/51410退场；sameTeam、无出战宠。只允许Boss出生前各一次既有初始setup满血，此后仅正常Harp恢复。正式源原始定义、条件/event槽、左专效果路径、实际NativeLearned、技能/Motion/KFM时序、初始HP及sourceKey/TTL均进入原件。

新生完整canonical61103保持原等级/HP/AI/20%技能概率。盾只发一次合法普通拉怪后全停攻击；Harp实际侧后8m，保留普通动作及双方位置原帧。三段：

1. **baseline**：同Boss自然新普通Started/cut、盾本人真实负HP，无51370来源反伤。
2. **active**：只真实发一次已登记51404，不刷新/重试；按完整Hit/End/gate+余量观察，准确本人51370/sourceKey/单层/有限TTL。活跃源窗口内须有新普通受击、本人HP及准确source2962→Boss、Field40=51370的S45144负HP；该包本身应用HP，和所有BossHP变化只记一次，另核Boss绝对HP差。施放观察期间已经发生的反伤保留，不能只从PartyCast返回后开始找。
3. **expired**：等准确同source S28356 Remove，保留删前已捕获事件的迟发结果；当前上一技能完整End和反伤安静窗后，要求删除后新的普通Started及实际cut，盾本人真实受伤且无新51370反HP。不用只缺包证明功能，不改变自然期限。

每个窗口记录全部本人HP、BossHP、准确反伤HP、自然普通结果、50%匿名恢复展示及真实Harp输入。来源/窗口/绝对HP快照边界模糊、同效果其他source、自然Miss、有限TTL内未观察都保留为incomplete。精确20%只有“唯一近邻普通、唯一等值本人HP损失、无其它近邻伤害、无未知/周期native自身根”的保守wire隔离门成立时才比较整数候选；其余明确不量出比例，不用净HP倒推。该时间关联不是协议castId，也不将本地候选写为官服公式。

死亡、scoped效果时钟/反伤拒绝、明确51404拒绝或取消立即停止依赖工作，保留原件；不GM修复、不强迫50%自疗。无并发恢复的精确15%MaxHP、全50%概率/10秒内部CD、其它技能、图形UI和Boss胜利均不因此专项结案。最终正常Close逐个等待同代Archive Confirmed；release核两个实际入场epoch、owner absent/lease0、左分支及既有Road持久一致，所有业务数据和自然Boss保留。

主要原件：`sources.json`、`evidence.json`、`map-append.raw.log`、`release.json`，以及实际终态`complete.json`或`failure.json`。`complete`仅在三段实际门和最终释放/持久边界均通过时写出。当前没有运行结果。
