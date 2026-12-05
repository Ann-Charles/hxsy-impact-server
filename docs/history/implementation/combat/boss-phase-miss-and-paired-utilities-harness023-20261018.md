# Boss阶段Miss窗口与双人职业效果入口 2026-10-18

## 当前范围

仅测试入口改动，生产保持[C16](../../deployments/ten-profession-native016-20261018.md)不变。真实账号、角色、装备、源神及业务进度保留；不创建或删除夹具、不清owner、不伪造持久确认。源码、构建、实际执行和效果验收分别记录。

## 实际问题与固定窗口

`boss-b45903-43460-cut16-001`首场45903已记录自然胜利，原整批仍exit1。第二场43460首阶段确有56176两次真实动作，侧排魔枪分别受到15708/11352实伤，前排镰刀两次均为0/flags8的真实Miss。原约15秒固定观察窗口未取得同cast两名实际受伤者，不能写成没有Boss动作、职业故障或双受伤验收通过。

`TwoBossTeams.Pacing.cs`现在复用Formation的当前`RequiredAreas()`，对每个当前要求的范围技能取`max(Cooldown+Preparation+End, phase.TimingSeconds)`，以最长的四个名义周期加5秒作为有限观察预算，并与原有来源窗口取大、限制为15至90秒。记录计算后的固定初始窗口；实际AI选择及Miss仍由原系统产生，不保证四次实际施放。

原始暂停deadline只生成一次，后续准备、Miss、随机选择不会重置；原窗内已开始动作继续沿用已有End+500ms观察尾段。最初整场300秒预算、HP阈值后的新阶段准备/动作、同cast两名本人正伤与负HP、五角色五原源神、吸血、原生死亡、干扰和双Map日志门均保留。未取得的机制仍失败或不完整，不将Miss、静态阈值或其他观察者结果当正例。

## 新增双人入口

`--live-paired-profession-utilities`读取`HXSY_PAIRED_UTILITIES_MODE=stats|book|harp`，默认stats。仅复用真实持久六职业身份，按组正常断线及Confirmed核对后才进入下一组：

- stats：2964双手杖、2967圣剑分别与2962剑盾同队。受益者本人全包流保留S8825准确56字节，记录Critical与CriticalDamage变化、双方准确根、正常来源退出后的根删除及属性回落；不宣称1800秒自然到期或精确官服公式。
- book：2965法书与2963小竖琴，实际队尾、唯一原生释放控制器rank及当前完整动作计时；默认24次自然生成预算，未抽到领域保留不完整。领域前23m、加入18m、退出23m及同父根重入均走真实Move/ACK和当前碰撞资料；本人52020子源删除与父根仍活分开核对。治疗只在完整输入之间合法串行执行，不修改队列或登记隐藏技能。
- harp：2963与2962。51711在准确请求与首次真实命中之间核对红音符同源消费和绿音符增长，后续50851另外记录；51709仅验证准确盾根存续中的真实受击、等值本人HP、自然删除和删除后新受击。没有吸收前伤害/吸收量的原生证据，不宣称15%吸收公式或99999计数器已隔离。

实际入场、碰撞与Move/ACK、旧Boss离开当前视野、准确Boss来源、运输接收任务和有限300秒预算由入口共同检查。材料只在实际缺额时经现有GM严格提交入口授予一份，记录原请求/Committed回执、精确库存更新及实际扣物计划；不重发结果未知的请求。只有消费计划中准确实例的Remaining=0才允许该实例消失；正常Confirmed后比较完整容器和全部实例属性，只允许真实耐久下降并单独记录差值。

`Program.cs`只登记该入口。既有Book队尾helper追加默认不变的可选位置准备参数；新临时队尾动作解析复用Role既有PartyAction，不复制未知布局。未改生产技能或Boss成功规则。

## 构建与执行边界

生产未重新构建或部署。测试首次必要增量构建原件`work/tmp/ten-profession-native016-harness023-build.log`保留：17.23秒、0警告、3错误，分别为两个Contains字面量元素类型和嵌套Role动作解析可见性。窄修后`…harness023-build-retry1.log`为8.52秒、0警告、0错误；未执行全量check或全量回归。

完整测试输出冻结于`work/build/ten-profession-cut16-wire023/`，精确源码及DLL见`work/tmp/ten-profession-cut16-wire023-checkpoint.json`：Tests SHA256 `5EF22E60853AAD4D6DB08EE38DA0737E28BE76162C2967FC110BC7F075912DE5`；Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`、Game `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`、Map `2C1A324C50FA0B994739A4CB9BC652AE9F3568FCD3EEEDCFF81A80D44637C6ED`保持C16身份。

登记时B002实际执行在途，尚无该批结果；双人三个mode尚未执行，编译成功不升级为效果验收。后续结果以各批独立原件及验证记录为准，原B001、B006和其他历史失败均不回填。

## 后续024与025：休整及真实Miss

[B002独审](../../validation/boss-cut16-002-b-two-wins-recovery-audit-20261018.md)确认两场首轮自然胜利，但第二轮尚未出生，原90秒休整使前排仅恢复至68677/81634（84.1279%）。准确账为6853+6×1568+48×1092；四次51604均有完整12tick、真实22.8秒CD和自然Remove，无负HP及新战斗。原整批exit1，不归为职业治疗未执行。

024仅把休整窗口改为`HXSY_BOSS_REST_SECONDS`的30至300秒有限配置、默认180秒，正常/失败休整均finally保留初末HP、时间和Complete标志。90%及存活门不变，休整在下一场开始前；不增加任一场的战斗预算。构建7.74秒/0警告/0错误，Tests SHA `DE22B11124F88664606126351166FEE4CEB7239864FEA7158F296C5AAEDF82F0`。B003首次拉怪的Source2960→C000035D为真实0/flags8/FFFF Miss，HP损失0，尚未进入休整验证便失败；五人正常释放，零新增胜利，原件保留。

025对首次拉怪沿用原普通攻击时钟和单个engageAt，最多发送三次独立输入。只有本次本人来源/同Boss的准确最终0/flags8/FFFF Miss且无正伤才允许下一次；每次先停止剩余切并释放输入保护，下一次重新走真实时钟与安全近身门。显式拒绝、10秒未知结果、死亡或原战斗预算到期立即失败，不重发。所有已完成Miss/正例进入Engagements；拒绝或超时仍由原Frames/failure保存，不宣称有完成的Engagement。继续战斗仍须本人正伤与Boss实际负HP共同成立。

## 后续025：有效增益根的完整来源投影

双人stats001的51608实际接纳、双人51656/source504已经出现，旧观察器只认基础51608而失败。现在从真实保留profile、当前选择分支与库存，复用Strengthening.Rebuild/AttributeBuildPlan/Factory完整投影，沿Map的Expert swap→compiled group effect-replacement→range modifier顺序选择有效定义，并记录原根、有效根和逐源宏。实际原生登记核对已知等级/职业条件；Book隐藏尾牌只按真实队列及唯一登记控制器取得临时本地资格，不写入partyLearned。未知动态2210替换拒绝推断，不任意认新增Buff。

当前规范资料中两条对应2210分别为51655 slot4：51608→51656，51189 slot3：52608→52655。Harp51709和Book52018无此替换，四输入无2304 swap；它们仍复用同一完整定义资格，并按实际盾/友方领域能力核对。当前读取的装备耐久下降须与完整canonical SlotUpdate相等，不能以损坏前装备源冒当前生效状态。

025构建7.19秒/0警告/0错误，Tests SHA `F71E5F9EF04F7E02F88DA06A68DFC612BDEB0144566903093D3E40621803CACD`，生产三DLL不变。stats002杖一组完整Passed，圣剑实际案例已取得属性及源退出回落，但富证据中的运行时Program函数引用不能JSON序列化，使其完整原帧/释放报告未保存，原整批失败与这一证据缺口保留；不从后来批次重构旧原件。报告出口修复、圣剑单对重放及Book/Harp尚待执行；B004在途，不预写两轮通过。

## 026：吸血真实Miss有限等待与独立证据出口

B004结束后新增43460一场自然胜利；45903已取得阶段动作，但首次59119为本人0/flags8实际Miss，原Siphon等待仅9200ms，未取得准确提交和本人正伤/负HP，整批exit1。五人均正常释放；后置五服务认证Ready、47依赖和四端口核对通过。原始失败保留，不将这次Miss认作生产吸血故障。

026抽取共用`BossNominalActionCycleWindow`：范围与吸血观察均使用当前动作Cooldown、Preparation、max(End,lastHit)及相关阶段Timing的较长周期，四个名义周期加5秒；吸血单次初始窗口限制15至90秒并受原整场剩余时间限制。期限只生成一次，实际Miss、准备和随机选择均不能重置。仍须同次真实cast/slice/effect/参与者incarnation的typed提交、正伤、本人负HP及实际恢复账，不用动作、静态描述或匿名正HP替代。

双人出口先正常Close/WaitReleased，再分别保存完整frames、receipts和治疗证据，各项失败不跳过其他项；PG释放及库存核对在富metadata之前独立执行。富证据只写Program.Definition；异常另存完整evidence-errors，不能因缺文件伪造Confirmed或整体通过。新增stats专用2964/2967/both选择器，默认both，非stats或非法值在读取账号前拒绝。重放仅选择尚无完整报告的圣剑2967，已完整通过的杖002复用。

026必要测试项目增量构建21.10秒/0警告/0错误，冻结`work/build/ten-profession-cut16-wire026/`，Tests SHA `D303D3C976BDD146C1AF049AE51D930A7CC2D74CB747F6E853EFA6D05E1F5F3F`；源码身份见`work/tmp/ten-profession-cut16-wire026-checkpoint.json`。Core/Game/Map保持C16，未重建或部署生产、未跑全量回归。新批实际效果另以原件记录，旧stats001/002由[独审](../../validation/paired-stat-utilities-cut16-001-002-audit-20261018.md)分别界定。

## 027：合法左盾来源与治疗角色的轮转时钟

[圣剑stats003](../../validation/paired-stat-utilities-cut16-003-holy-audit-20261018.md)已完整闭合实际有效根52655、本人S8825变化/回落、材料与正常Confirmed；[Book001/Harp001](../../validation/paired-book-harp-utilities-cut16-001-audit-20261018.md)分别确认领域真实进出/同父重入，以及51711命中前准确红消费/绿增长。Harp原整批失败保留：51709来自当前左专精key15→50838/slot1/2301，右配置没有该原生grant，根选择器在发送前正确拒绝。Kind18不能单独裁定不可主动施放，须查完整授予来源。

新增`harp-shield`模式合法选择左0/60，等待真实grant再按完整当前来源资格发送51709；共用原有限盾根/真实受击/自然到期/到期后受击门，不修改partyLearned。选中左配置正常保存，最终分支和原生选择独立核对；不在仍战斗的收尾阶段强发恢复右配置请求。右音符旧批不回填为整体通过；其实际普通怪经验/掉物保留，原库存比较失败及本人HP差额4708边界不伪造闭账。常用入口登记`server:paired-profession:utilities:wire`，要求显式mode/evidence/Map日志及匹配构建。

[B005](../../validation/boss-cut16-005-prebirth-isolation-20261018.md)因旧活45903在新43460出生前被隔离门拦下；顺序改为先复用它。[B006](../../validation/boss-cut16-006-b-death-source-audit-20261018.md)确有一场自然胜利及五人五宠贡献，但镰刀被同场59115在Boss死亡前约2.3秒击杀，下一场存活门失败。最后51604真实CD仅约在死亡前314ms到候选时点，杖已发51601；不能宣称补一发必救。实际治疗/死亡/匿名周期及全HP账由原审计分列，未确立生产故障。

027在五人五原宠贡献全部成立后，按真实正HP图、原生登记及target3/4选择一个治疗owner，优先当前自身范围型3，再用实际范围排序。它只走既有完整恢复观察及真实global/action/group CD，其他四人继续攻击；不把下个治疗时钟花在普通攻击轮转。原HP、费用、RNG、Boss、每场预算和所有机制门不改。同一`RotationStillCurrent`在每个worker、攻击/治疗beforeSend及监视检查全员存活、原预算、准确Boss存活/死亡/移除；意外首错取消新输入并完整join。已发治疗仍按其原有限观察窗收束，不称立即中断。`AllMembersAliveAfterEncounterInputs`独立加入整体Passed，`TeamBattlePassed`仍可记录自然胜利；这是实际检查点，不证明所有DOT自然到期后的生存。

027测试项目必要增量构建21.21秒/0警告/0错误，Tests SHA `D3EA3B4188A10A152DC85462C82A1DCEF378BE0B7C03DC3BC2A11CB7F6D5E1F3`，冻结路径及逐源SHA见`work/tmp/ten-profession-cut16-wire027-checkpoint.json`。Core/Game/Map保持C16，未部署生产或跑全量检查。源码只读QA通过不替代新的左盾和B重复稳定性原件。
