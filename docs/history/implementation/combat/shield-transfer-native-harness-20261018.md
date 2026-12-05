# 剑盾2075双角色原生专项入口（2026-10-18）

初次实现状态：测试源码完整实现，由总负责人使用固定CUT4生产引用作测试项目增量编译及串行真实运行。其后[001](../../validation/shield-transfer-cut4-001-independent-audit-20261018.md)、[002](../../validation/shield-transfer-cut4-002-independent-audit-20261018.md)真实失败和原件分别保留，下面记录对应最小测试修正。本记录不表示2075完整双角色实战验收通过；本模块只改测试/审计及文档，没有启动账号、构建测试项目或操作服务。

## 当前来源与实际输入

当前规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，运行时继续由公共 `Resources()` 核对当前资源身份。源链为剑盾左专精 `C_WeaponExpert` 原ID3，60级源效果 `[50754,50757,50760,51446]`，投影的正授予包含51410；真实既有账号2962的 `six-shield-road1-native-001/sources-2962.json` 也已记录正授予 `[51410,52357,52358,52359]`。

51410是Kind18、TargetMode3、半径20的自身圆心团队技能。测试使用既有 `PartyCast` 公共入口发送当前centered请求C41097、target0；传给观察器的琴actor只是观测对象，不伪造成TargetMode4输入。测试读取角色现有真实专精等级，必要时通过已有原生协议选择左侧，核对Catalog投影与实际native registration，不注入隐藏根，也不提高等级。

51410的当前C_Spell基础输入为60tenths：slot2的2075(35,1)在受益者保存原caster/incarnation和原实例；slot3的1084(100,51443,60,1,0,0)以基础60tenths在caster放置51443护盾。正式来源修改后须使用实际原生TTL，不能强行固定6秒。本次CUT4-001实际琴关系TTL80，盾本人关系及51443首次发布TTL79，约8秒；此处不把延时扩展归给未经单独核对的唯一来源。两类实际TTL分别保留，实际到期以各自准确S28356为准。实际分摊值从typed日志核对公共整数向下取整及sourceBefore/sourceAfter；日志的protection字段是死亡保护ID，不是普通减伤盾51443。

## 入口与参数

新增 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.ShieldTransfer.cs`，方法 `internal static Task ShieldDamageTransfer()`；Program、Task由总负责人登记 `--live-shield-transfer`。

| 环境变量 | 缺省值/用途 |
| --- | --- |
| `HXSY_TRANSFER_BOSS_ID` | 缺省45903，当前规范完整资格、真实模板HP的低范围Boss；初版隔离要求各技能AreaShapeExtent小于8，后续几何修正另见文末 |
| `HXSY_TRANSFER_WAIT_SECONDS` | 45，允许15..90，各个真实观测及冷却阶段有界 |
| `HXSY_TRANSFER_EVIDENCE` | `work/logs/20261018/shield-transfer-HHmmss`，建议显式指定新批次路径 |
| `HXSY_TRANSFER_MAP_LOG` | 必须指定当前Map实际stdout完整路径；缺失、旋转或解析故障保留原线索且严格typed门不通过 |

使用 `six-profession-party-experts60` 既有持久journal，仅连接剑盾和小竖琴两个真实身份。所有账号、库存、职业等级、专精和业务数据保留。服务须Ready、owner空闲、角色实际存活于地图3，且两人无出战源神，以免自动宠物干扰受控两角色HP来源。

## 有界正例和生命周期

1. 使用公共GM建立同队，并只在encounter前为两个角色各执行至多一次实际heal基线，记录前后实际HP/MaxHP。初始恢复不计职业治疗；开始encounter后不发GM回血、伤害、god或HP修改。
2. 剑盾以真实移动保持在琴外8m以上、友方半径20m以内；琴按规范Boss生成入口出生原演员。剑盾始终不攻击。先实际施放51410并观察琴的51410与剑盾自身51443，再由琴一段原生普通攻击拉怪；一旦首个实际结果出现，立刻清除双方选择目标并mode2停止普攻。Miss不伪造成成功拉怪。
3. 观察Boss对琴的真实正伤和琴本人负HP，同时要求没有Boss对剑盾的直接正伤，剑盾本人也有负HP；严格比对同窗Map `damage transfer committed` 的保护者、受益者、NPC身份、非空incarnation/instance、input、floor35% share及sourceBefore/sourceAfter总和。记录实际native51443与0<sourceLoss<=share，不仅凭该日志断言普通盾具体减伤百分比或排他来源。HP账只读取每个owner自己的S53742/S45144一次，不用旁观副本重复累计，也不将S219再写HP。
4. 保持caster在线，等待琴51410、盾51410及51443三个准确来源S28356全部到达，以最后实际remove为barrier，等待source HP平静后取得后续真实NPC伤害。HP核对窗口仍从barrier起算，平静等待不丢弃任何barrier后的负HP；没有source HP损失和typed分摊才记录在线自然到期停止转伤。advertised TTL或其减200ms的保守期限不替代真实到期删除证据。
5. 等待真实原生技能CD；期间仅琴按实际native登记的友方恢复入口治疗，记录独立casts/observations，不用51410充当治疗、也不发敌方输入。重新施放关系并取得第二个双HP/typed正例，要求新旧原实例不同且caster incarnation相同。
6. 剑盾正常关闭连接并等待owner实际Confirmed释放；不用有固定10.25秒倒计时的退选入口，因为当前约8秒关系不可能经该倒计时取得期限内离场证明。真实退出前和Confirmed后先保存checkpoint，再观察琴。必须在第二次原关系实际advertised TTL减200ms的保守界前，由仍在线的琴取得NPC真实受击、且没有typed分摊，才建立“caster正常断线后停止转伤”；若仅到期后才受击，明确为未建立该隔离边界。没有直接清除owner或伪造Confirmed。

所有阶段原帧、实际输入、HP、Buff TTL、真实owner状态和错误写入新批次证据。`Before`快照可能在输入/拉怪之后，结果额外保存 `HealthSnapshotAt`；不使用端点净差替代本段逐帧HP证明。Map日志保存从实际初始byte offset起的只读追加窗口及SHA，不冒称持续增长整份日志不可变。

## 验收边界

严格PASS要求两次双角色正例、各窗口恰好一个原实例且两次实例不同、同caster/beneficiary/attacker incarnation、typed数值和source HP一致、在线到期反例、原关系未到期的caster离场反例全部成立。三个incarnation均须非空，并各自在窗口内及两次正例间一致，不能用全场出现两个实例替代单窗证明。

每个typed cut按当前记录时间独立匹配：source本人单独HP发布点必须与从encounter前真实基线及所有本人HP帧重放出的绝对Before/After相同；同时有一个唯一的该NPC对同一受益者正伤结果及其本人负HP点，结果与HP差量一致。首版250ms限制在真实CUT4-001中不能覆盖已证实的约437ms/457ms提交至本人接收延迟，修为有界1000ms，NPC结果与受益者HP仍限100ms；唯一点、绝对Before/After、逐角色身份及点不复用全部保留。S53742/S45144本身不携带原实例或castId，以上时间关联仍为受控probe的本地边界，原typed实例身份来自当前Map提交日志。只有窗口合计匹配、HP合并导致不能逐cut区分、匹配歧义或时间窗不符时标为partial，`TypedPositive=false`，不提升为逐cut成功。原失败批次及原250ms判断不回填。

没有typed日志、正例中角色自然死亡、首次普通攻击Miss、关系过短来不及取证、实际CD超时等均保留失败/未建立，不补成功。

CUT4-002之后的最小测试修正保留严格all-cuts：正例须双方仍存活，并等待同一个typed cut的实际直接NPC结果、受益者HP和来源者绝对Before/After唯一配对；单独531 DOT与较早/较晚无关NPC结果不再触发截窗。无独立结果或合并HP的同窗cut仍标partial，不改成成功。负例可以接纳自然致死：须唯一NPC正伤结果与本人HP降0逐点对应，按实际剩余HP限制过杀；结果显式记录`BeneficiarySurvived=false`和致死原帧，不称存活通过。正例不因此放宽死亡门，离场前原期限的严格界也不取消。

这个45903二人受控probe不计两支五人队Boss胜利，也不替代同次范围命中多个受益者的实际测试。未发送GM伤害或伪Buff。当前入口不假定存在未经确认的GM删除命令；记录受控Boss最后实际HP/死亡/移除状态，保留活演员也不称击杀。两位owner均经正常Close和释放核对后才写complete；释放失败留下失败证据，不直接清owner。

## 后续候选与测试几何（不回填旧批）

CUT4-001/002的原坐标显示盾与琴相距12m，初版范围门小于8；这些事实保留。44969的当前完整图37533/37534仅2051/2055、无周期HP、事件或子根，也无timed/stage/birth根，可用来避免45903每秒DOT影响严格all-cuts。相对地43460虽然完整资格、最大范围6，timed56176仍有period10及3024(-3,-3)，并非无DOT候选。

总负责人在后续test-only版本把真实移动距离改为16m、隔离余量4m：入口要求AreaShapeExtent<12、当前友方圆半径>16，并要求真实arrival后的双方距离>12m。44969最大范围8满足新静态门；这只是准备资格，不是原生实际命中或转伤通过。不得直接打source的wire门、三方身份/逐cut/真实HP及Confirmed退出门均保留。新几何只属于后续运行，不替旧12m布局改坐标或验收结论。
