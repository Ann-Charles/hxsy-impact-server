# 双五人队 Boss 原生战术入口 2026-10-18

A003的五人同点承伤暴露了测试战术问题。本次仅修改 `TwoBossTeams.cs`、`.Pacing.cs`、`.Contributions.cs` 并新增 `.Formation.cs`，不改生产、BossAI、HP、等级、伤害或概率，不运行真实账号。源码 SHA、固定C9引用与必要构建记录见 `work/tmp/boss-tactics-wire-checkpoint.json`。此前A001/A003和静态readiness原件保留。

可选 `HXSY_BOSS_ASSEMBLY_X/Y` 必须同时提供有限浮点数；未配置则仍使用 leader 当前原生位置。集合在首次C13189源神出战前由五个真实角色分别正常 Move/ack 完成，来源与前后状态写入 sources/Formations。总负责人计划使用此前真实保留的 `(583.107,307.633)` 场地，避免在旧Boss仍存活的场地混战；测试不清除旧Boss或直接改角色位置。

新控制器从完整当前profile读取范围，从 leader 最新原生目标坐标读取Boss位置。主目标在Boss附近保留非零aim向量；选另一名高MaxHP且优先非恢复者作为第二承伤者。其余角色在按最大extent、当前公共玩家体积和本地余量计算的四个对角安全点等待；所求位置先经过当前地图碰撞资格，再走既有真实移动和本人ACK。Boss在移动期间继续移动时，进行有界重新部署，失败就保留原件，不把请求坐标当到达或安全证明。

第二承伤者仅在当前阶段仍缺某个必验area技能的真实双受害者证据时进入近身范围。撤出依据复用现行 `ObserveBossAreaCasts`：同一实际Boss/cast/skill窗口内两名成员各自S8941正结果和各自负HP。几何接近、Ack或静态source图都不充当AoE通过。证据只限本次encounter；同一timed技能已经取得area证据后不额外发明第二次AoE验收门，后续阶段的新timed/action仍由原阶段门要求。

阶段切换继续按真实HP，并完整保留unique/timed/stage证据门；发现动作前不继续伤害，普通cut仍遵守本人S8825/Started的实际时钟。来源恢复仍由既有恢复入口选择合法技能和真实受伤目标。控制器只记录各个有正恢复效果图技能当前资料范围内的实际角色，不把“处于范围内”宣称为恢复成功或假定B队具有小竖琴。

成员与源神贡献继续逐个真实出手、逐个核准确来源结果与BossHP。每次贡献前其owner通过正常移动进入近身范围，结束后回安全点，原源神随owner真实运动；没有替换或传送源神。Boss死亡、成员死亡、动作拒绝、自然Miss、效果图问题、预算耗尽分别保留。所有移动、治疗、时钟等待、贡献与击杀继续共用原最长300秒，最终全套验收门不变。

建议先分别执行43680 A/B，再43460 A/B，每次一个Boss、一队、round1、独立证据目录。线形双受击应在51406阻挡前实际取得；43460首个5%阶段带仅51,858HP，需要一次小pull后停止伤害并观察最初battle/timed，再正常越95%观察新阶段动作。完整数值和周期/几何边界见 `boss-current-candidate-execution-readiness-20261018.md`。

隔离tests-only编译最后记录 `work/tmp/boss-tactics-wire-build003.log` 为0警告0错误、5.56秒，固定C9 DLL引用、`BuildProjectReferences=false`。输出 `work/build/boss-tactics-wireGrantedFormationsWire/bin/Debug/net8.0/`，没有写默认生产输出。只有编译证明；站位可达、实际双受害者、恢复、两队全成员/全源神贡献和自然Boss死亡仍待根任务逐批真实验证。
