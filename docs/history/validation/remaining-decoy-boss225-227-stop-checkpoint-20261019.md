# 替身Boss225—227实际效果与停止位点

用户要求做完手头本批后记录位点，下次继续。root停止了225—230串行父流程，保留已启动227正常收尾；本记录仅覆盖225／226／227，三场原件均有complete／external／正常release，未开始的228+没有证据。本次独立收口未再修改产品或测试源，未构建、发协议、查询PG或操作服务。

准确运行源为已发布220 Core SHA256=`48f056bbd140e2b9616adb67880e3cbb54127ce4edd17361bf06ec4baae7d1e2`，h221；静态资格先由[发布220 Catalog核对](remaining-decoy-fixed-emitter220-catalog-20261019.md)记录。原[D205／206／209失败及七文件修复](../../findings/remaining-decoy-fixed-emitter-D205-D209-20261019.md)保持历史。本轮实际效果不是仅凭无reject或Boss死亡裁定。

综合原件、逐帧解码、完整Map行、每场原件SHA与释放见`work/tmp/remaining-decoy-boss225-227-independent-final.json`，SHA256=`d5a4144e6bc1413c17935d103c29d9ef8f98163712acb71d769be354764e7dcd`。审阅采用真实2976自身观察流，避免四观察者重复计数。当前1124全零仍为本地注意力转移候选，P1=1仍拒绝，未升级为官服语义。

| 场次 | 真正观察结果 | 验收边界 |
| --- | --- | --- |
| D225／43680 | 全3063帧、2976自身802帧；真实受伤，但无51000／52748／39965链 | 概率未触发，替身未验；无reject不能当通过 |
| D226／43680 | 真实52748、39965出生、52794／59965 birth、Boss52742、祖先根自清；owner实际恢复707 | 提前退场且52701被活跃载体挡住；无Boss→替身伤害，不能称完整通过 |
| D227／43460 | 同链真实出生与taunt；Boss明确向替身动作并提交5342伤害；5秒自然截止清余血；owner实际恢复1175 | 有完整限定效果链；仍不替代226缺口、同触发击30%精确减伤或全职业验收 |

## 226：新可达链和实际缺口

18:12:49.1305778，Map记录替身`0xC0000359`，incarnation=`16abc40e0c4f483eab33082128689aa7`，template39965、level60；真实owner2976／incarnation=`302b86d89e2c4e1b9b172d89c4c62ced`，source52748／instance=`34a5254dac5a4f4c87b1555e2fa98f52`，截止elapsed295.599。S36124真实出生HP／MaxHP均110602、picture400010；普通wire level1不等于模板等级，60级由同场Map与当前模板绑定证明。

birth52794／59965使用nativeSource502。约0.57秒后，Boss`0xC0000358`获得52742的1秒实际实例／同source502；52794同时按原mode6→52741自清。该source由同观察流的替身自身52794／59965绑定，不从nearby actor猜测。

18:12:50.4955097，原Map记录该准确替身`retired at291.982`，比原截止295.599早3.617秒；自出生elapsed290.599起仅1.383秒。原生HP一次−110602归零，没有Boss对该actor的动作或已提交结果。完整birth图无1092，5秒自灭尚未到；owner同lease仍活着，随后还能输入并成为Boss击杀者，未在此时离场。

据当前`SharedSceneFixedEffectEmitters`／`SharedSceneScriptActions`／`SharedSceneWorldEffects`调用链，这指向现有`SourceCache`引用身份失配的公共失效出口，而非自然到期或Boss打死。实际old／new cache对象及Provenance／AttributeBaseline未序列化；S8825中全部攻击数值字段在该窗口前后相同，也不能据此区分内部baseline改变与同值对象重建。**不把具体未记录的cache变化伪写成已确认**。

另有真实输入拒绝：

```text
targeted skill refused: skill=52701, target=0xC0000358, field24=0,
reason=effect52748: source-spell-modifier-consumer-unavailable
```

这不是控制／NoMove门，而是`CurrentSkillEffectCatalog`尚未把新可达1070有限召唤载体的已编译命令分类为公式中性来源。原场exit0或Boss死亡不能抹去这次实际技能拒绝。

出生后约5.0189秒，owner自身S53742 +707、source0 S219恢复707、S23855明确“【羽黑替身术】恢复了707点生命值”，同cut与52748 End相接；同场药水的2220通知保留独立身份，没有混算。707已经是真实恢复，**不能直接称为上限夹取**：最近S8825 Max42882的3%截断为1286，707的当帧MaxHP／缺口／修正来源尚未完全核准。该场不能凭说明补齐数额或提前退场时的恢复语义。

## 227：Boss切靶、实际受伤与自然期限

18:14:02.0818009，Map记录`0xC000035F`／incarnation=`5645973e5b344d148dfaf093211a572b`，owner2976／`e9990daa3a62433d9b8e572b452496b3`，source52748／instance=`d38b3eff2c784cc89a3927758bd16293`，截止elapsed368.555。HP110602，准确birth与52742使用source512。Boss为`0xC000035E`，并有以下真实指向替身的帧：

- 出生后0.502452秒，Boss S219普通动作明确target替身；1.003517秒对应HP−700及FFFF已提交结果。
- 3.011904秒，Boss技能56175对同替身S8941正伤3942，准确HP−3942；另有真实47988技能动作。
- 3.513885秒，另一普通切片HP−700及FFFF结果。
- 约5.020487秒，余血105260归零；5342已提交Boss伤害与105260期限清理合计110602。附近新Started动作的amount910没有后续已提交切片，**不计为额外伤害**。

该场无提前`fixed effect emitter retired`行；5秒原生HP终态与原截止／自然临时生物寿命出口一致。不能把最后105260清理当作Boss伤害，也未假称实际执行了59980的延后周期伤害。

出生后5.018983秒，S23855明确“【羽黑替身术】恢复了1175点生命值”，并有同cut主人正HP／source0 S219恢复1175。当前Max39185×3%截断1175，与原1004(3,3)相符。这是限定当前本地算法及真实帧的恢复证明，不是1124官服语义确认。

## 下次最小公共修复位点

1. `SharedSceneFixedEffectEmitters.cs`：先区分完全封闭、无攻击依赖的utility发射体与原法书Orbit稳定攻击快照契约。补可只读审查的公共退休原因，记录准确owner／deadline及cache引用、值、Provenance／baseline／revision差异；再按整类能力决定是否需要稳定攻击快照。保留lease、死亡／退休、预约和期限门，不按52748／39965放行，不把所有发射体改成忽略cache。
2. `CurrentSkillEffectCatalog.HasFormulaNeutralSceneCommand`：以已成功编译、原source slot精确匹配的Summon家族typed命令分类公式中性，并复用既有canonical fallback证明已消费的Once。分类只证明无技能等级／时长修正，不能重放召唤、忽略兄弟谓词、授予技能或绕过NoMagic／正常接纳。
3. 实际修复后先对2976做最小真实链：触发51000→准确替身、活跃52748期间原合法52701、完整5秒寿命／Boss→BIO伤害／自然恢复，核707数额来源及真正同次触发击减伤30%。原225未触发、226提前退场／技能拒绝均独立保留。随后再安排未运行228+，不自动续开。

根已保存串行停止意图／结果及227原child终态。三场四成员释放原件均为owner absent／lease0／Retained，角色、物品实例与业务进度继续保留。辅助guard由root另存preimage后增加对真实targeted-skill拒绝的筛查；不是本轮产品修复或新战斗。下一次从以上位点继续，本轮到此停止。
