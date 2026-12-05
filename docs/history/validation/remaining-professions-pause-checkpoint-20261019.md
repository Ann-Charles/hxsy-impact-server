# 剩余职业暂停及续跑位点（2026-10-19）

用户要求“做完手头这一批后记录位点，下次继续”。已收口本批，不再启动新验证、产品修复或部署；目标尚未完成，按请求暂停。真实账号、角色、物品实例、源神、库存与业务进度保留，不执行夹具或清理。

## 本批实际边界

| 批次 | 结论与原记录 |
| --- | --- |
| 产品220／验证程序221 | 必要产品检查和构建、完整运行切换及验证程序修复编译完成；见[产品记录](../deployments/remaining-professions-public-node220-20261019.md)、[验证程序记录](remaining-native-harness221-20261019.md)。编译、运行切换与玩法验收分开。 |
| 222 | 保留战弓2974及原Partner5，原生出生float与唯一54010/cast1方向逐bit同点，全窗无相关移动；两击50566与目标HP−101132闭合，捕获跨完整End。手动几何正例，不算Boss胜场或全部源神技能通过，不回填189失败。 |
| 223 | 同一保留角色独立新接纳；唯一52301准备15t→普通Move/ACK→取消→松键，5000.111ms完整观察无动作、结果或目标当前HP变化；新cast2记录准确准备期移动原因。不回填C204旧`unclassified`，保持型取消未验。 |
| 224 | 拳刃2973四次真实接纳，各5个完整配置/原生正切片及HP闭合；前三短CD10t、第四完整剩余22t，第五在4.6727635／4.6814687秒发出／收到明确Cooldown拒绝，自然恢复后再接纳5切片。五次正接纳总838866与HP−838866闭合，准确Confirmed释放。原201缺少第五次实证的失败保留。 |
| 225 | D队43680第一轮有限Boss门、四成员／原宠贡献、存活、药物消费及释放通过；替身本场未触发，不借无拒绝证明该链效果。 |
| 226 | D队43680第二轮有限击杀与存活成立；真实替身出生/嘲讽与源恢复已出现，但提前退场，随后52701被`effect52748: source-spell-modifier-consumer-unavailable`拒绝。该配置稳定性仍未通过。 |
| 227 | D队43460第一轮有限门通过；真实替身承受Boss普通/技能伤害，约5秒自然出口及同源1175恢复有实际证据。不能以本场自然寿命正例覆盖226提前退场或技能拒绝。 |

222／223见[逐原字节独审](retained2974-zero-direction-movement-cancel-222-223-20261019.md)，224见[次数耗尽独审](remaining-knuckle-repeat-exhaustion-224-20261019.md)。225／226／227见[本批Boss独审](cde-boss-D-final-batch-225-227-20261019.md)及[替身效果技术停点](remaining-decoy-boss225-227-stop-checkpoint-20261019.md)。忽略证据分别为`work/tmp/remaining-knuckle-repeat-exhaustion-224-independent.json`及本批各原生目录。

## 下次先处理的两个实际公共缺口

1. **替身提前退场**：226准确39965／C0000359，源52748／实例`34a5254dac5a4f4c87b1555e2fa98f52`，场景时钟约出生1.38秒退场，距原5秒期限尚约3.62秒。须沿`SharedSceneFixedEffectEmitters.FixedEmitterSourceAlive`／`RetireInvalidFixedEmitters`核对owner、源实例、OffensiveCache引用与真实存续资格，不能让无关缓存重建误作撤源；本批没有保存old/new内部对象、Provenance/Baseline，不能声称已确认具体属性变化。记录原因、采用公共整类策略，再用真实来源复测，不加39965／52748成功例外。
2. **有限效果载体阻止普通技能**：226真实52701因活动52748的`source-spell-modifier-consumer-unavailable`被拒绝。应核公共活动效果／技能公式消费者的能力分类，完整区分不改技能公式的召唤/有限载体与真正数值修饰及其子图，保留未知诊断；不能跳过所有活动Buff或按单ID豁免。

227已补证Boss→替身真实动作与三次伤害700／3942／700及其自身HP；末端−105260清余血。其原Max39185×3%截断1175与同源通知/HP相符，只是该次有限数额证据。226真实同源恢复707成立，数额原因尚未核准，不能擅写为上限夹取，也不能与药水2220混算。触发概率与同击30%减伤普遍性尚未完整实证。

## Boss目标格与职业覆盖

当前目标为C／D／E三队4／4／3个真实角色，三类Boss各两次独立成功；旧十职业战绩不抵本目标。

- C六个目标格已有限独审；203／204死目标拒绝单列，不撤销其原有限门，也不宣称所有输入都成功。
- D43680第一轮225有限通过；第二轮226有上述缺口。D43460第一轮227及第二轮208有有限记录。D45903的209实际死亡原样保留，治疗策略修改后尚未复测该Boss。
- E六个目标格未开始。

自动账本仍有10／18个driver目标格；硬诊断筛查为9／18个目标格，均不是全部配置稳定性验收。重复205–208、225–227等场次不能抵扣D45903或E。全部目标拒绝另存，按发生时间和原因独审；原脚本曾漏筛事件提交拒绝和直接消费者拒绝，原失败与脚本前像保留。

职业特性、技能、左右专精及Road不能由18场Boss替代。下次沿[逐职业覆盖及最小补测清单](../records/remaining-professions-coverage-checkpoint-after222-224-20261019.md)继续，优先补控制、真实护盾消费、资源负例、材料扣除、队友属性与Road公共能力族的因果证据。018的34配置／630位置学习保存仅证明来源与持久流程，不证明630效果逐项触发。保留2051同形原值/说明冲突诊断，不按文案或ID硬映射NoMove；不新增V15参考。

## 可安全接续的实际状态

- 225、226、227三个独立CLI均exit0；终场全员存活，每场4次实际药物输入。十二项`team-D.json/NaturalSupport[Id]/DurablePotionInventory/ActualConfirmed`及原生/持久数量匹配均true；精确epoch回执门与owner absent／lease0分别核对。227结束时2975／2976／2977／2978的epoch为21／23／19／20，assetVersion301／319／332／288；14320余194／192／190／190。
- 222／223释放分别2974 epoch22／23、assetVersion294／297；224为2973 epoch24、assetVersion345，均准确Confirmed。继续复用原身份，不清owner或伪造回执。
- serial225的原父进程11412已按准确身份单独停止，阻止继续开场；已经运行的227原child17268正常结束。父exec退出−1只表示调度终止，不是227玩法退出码。原progress未改写假终态，另外保留`work/tmp/remaining-D225-227-closure-checkpoint.json`及精确stop intent/result。
- 228／229／230未执行，E231–236也未执行；这些规划编号不能当结果。当前原生验证进程为零。五服务保持运行，准确运行快照保留在忽略的`work/tmp/remaining-professions-pause-fleet-20261019.json`；恢复前重新核对在途操作、实际身份、构建与端点，不凭旧PID行动。
- 产品源187个及验证程序/Task源28个冻结回读无漂移，见`work/tmp/remaining-professions-pause-source-and-release-check.json`。产品Core为`48F056BBD140E2B9616ADB67880E3CBB54127CE4EDD17361BF06EC4BAAE7D1E2`，验证DLL为`BAC7A423E0A62B8BC88C1BB1028A1A38E7C2FBD51C2F6A205AB2244CED70049D`。

源与运行对照基准分别为`remaining-professions-production220-source-files.json`、`remaining-professions-production220-fixed-artifacts.json`、`remaining-professions-published-220-*`、`remaining-professions-harness221-source-files.json`和`remaining-professions-harness221-build-proof.json`。下一次必要修复后先选文件检查和必要构建，再按现行公共部署入口操作；新构建须更新wrapper及source/DLL pin，不能直接复用旧serial进度。辅助serial现已对所有实际技能拒绝保守停批，账本硬诊断补入整类消费者拒绝，全部目标拒绝另存，仍须独审。

没有执行全量回归、全库巡检、备份、结构迁移、Git提交/推送或数据清理。已通过且未被后续改动使结果失效的记录继续复用；本位点不要求重跑所有旧正例。只有用户下一次明确继续后才恢复目标工作。
