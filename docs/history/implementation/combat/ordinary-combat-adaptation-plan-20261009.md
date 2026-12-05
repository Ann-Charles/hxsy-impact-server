# 普通怪对玩家近战的最小适配方案（B13）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](four-request-chain-b23-20261009.md)及[B28战斗修复](combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。**普通间隔、低等级命中/暴击与物理伤害已能按V15算法建立候选模块；
特殊元素、武器和觉醒分支不必阻塞普通模块。** 当前动作资料已从同版本规范库闭合，
本轮实际新增独立间隔及切片计算器和回归测试；未连接共享场景、发包或启用扣血。
玩家最终防御/闪避的业务输入仍未映射，不能把现有中性面板字段或缺值当0。

## 样本与访问范围

V15参考ZIP SHA-256为
`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`；
实际MCP模块`ZoneServer`、base`0x400000`、完整SHA-256为
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
开始前执行`uv run --frozen task ida:check -- --port 13338`成功，随后新identity查询逐项断言。
补查只使用显式13338的`task ida:read`；没有直接读IDB或切换模块。

当前Impact `game.bin` 18.0.1.58、base`0x140000000`，SHA-256为
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引SHA-256为
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范库以`mode=ro`查询来源、布局和字段字典，读取前后DB字节SHA-256均为
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。

新证据目录为`work/exports/v15-server_ff7e039fe330/ordinary-combat-adaptation-20261009/`。
复用[普通攻击执行](../../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md)、
[生物属性](../../research/v15/v15-biology-attribute-reconstruction.md)、
[命中/防御参数](../../research/v15/v15-combat-rate-parameters-reconstruction.md)及完整原件，未重复导出旧大函数。
`CalculatePhysicalAttributeDamage@982760`本轮Hex-Rays在logger段失败；保存失败结果，
随后MCP完整117/117条汇编闭合普通类型组合的早返回，不靠函数名补结论。

## 必须输入与真实缺口

下表的业务命名采用[参考与适配约定](../../snapshots/20261016/project/server-reference-policy.md)允许的V15候选策略；
当前字段的类型、原始键、偏移和来源来自当前独立读器。旧偏移不写进当前Catalog或controller。

| 最小输入 | 当前状态 | 缺口具体阻断范围 |
| --- | --- | --- |
| 同一共享实例、当前位置、HP/MaxHp/等级、player lease、mob incarnation | 共享实例已有权威位置/生命/租约；生物实例身份需由生成层保持 | 旧登录或复活后的事件不能继承；实例身份未接入前不提交延期damage |
| 普通生物资格、NoAttack/NoMelee、双方radius/range、guard | B11已有独立typed输入及显式候选flags | NoMelee/特殊模板继续拒绝普通执行；不因此停止原Roam |
| 生物17 interval、18 Attack、19 Critical、20 Recover、22 Defence | 当前前缀独立确认为word/DWORD；17/18/22已在B12，19/20由B13资料扩展 | 只支持有限、合法signed计算域；不能直接把17当final deadline |
| 生物25 CriticalDamage、26 HitRate | 当前word布局确认；对应旧24/25，当前24是新增未知DWORD | 候选零值采用真实旧P10/P11规则，不把当前24拿来做暴击倍率 |
| 生物14波动范围 | 旧14→Template Attr14已闭合；当前原14的独立布局/typed适配尚需补 | 当前S002普通模板空值若按已确认native空串0读取，可明确支持无波动；非零/异常分支须带typed输入 |
| 玩家最终Defence、Dodge、valid level | Level/HP已typed；既有DerivedField36/40只证copy，业务标签未闭合 | **阻断实际命中/物理伤害数值执行**，不能按58/49量级命名或默认0；不阻断timing/calculator接口和测试 |
| 当前模型/攻击action/hit/end时间 | 同库Motion.ini及BiologyList模型链接已由root补读并接typed Catalog | 没有当前合法模型动作/命中key就拒绝该次计划；不产生fallback hit时间 |
| 攻击/恢复/命中/暴击效果贡献 | 本地已有固定HP效果；没有已接入的战斗属性增益系统 | 可明确选择`EmptyCombatEffects`候选普通分支；未知战斗增益不伪装为0，特殊profile单独拒绝 |
| P12命中基数、P834/835防御溢出、P915觉醒门 | V15实际常数可作显式候选政策 | 当前缺P12不能默认0；高等级且未知C_Level觉醒divisor只阻断该高等级分支 |
| 到期player HP事务和表现 | 现有持久化成功后共享HP提交模式可复用 | 需mob→player提交入口，在同一gate重验identity并同步SQLite；不能调用player→biology内部TryDamage代替 |

当前列19/20/25/26的独立布局与异常范围由
[当前普通战斗属性](ordinary-combat-attributes-20261009.md)记录；运行仍只读规范库、保留原client_id。
原资料行数和原生布局确认不自动升级为Impact最终战斗公式已确认。

## 旧源列、模板与getter闭合

旧`S_Biology.ini` V9/69原文SHA-256
`df297bc86f0febf1c1df14d1675d6b6b768136e0383aacd31aa7ecfaa39b610b`。
Deserialize `BD1A80`复用前1000条指令窗口（函数总2313，未称完整函数）；
`GetAllMonsterTemplate@882F60`复用完整671行。

| V15原列 | Deserialize写入 | 模板写入 | 实际消费者 | 当前原列候选 |
| --- | --- | --- | --- | --- |
| 14 i32 | Data+152，BD226C | Template+116，883296 | 988268读取Attr14波动 | 14，须独立当前布局/typed确认 |
| 17 u16 | Data+164，BD22DB | Template+104，883215/88321F | 981A50→94AE40缓存→94AAF0→A80529 | 17 |
| 18 i32 | Data+168，BD230B | Template+60，883260 | 94AC60→980CA0→94AEC0/982600 | 18 |
| 19 i32 | Data+172，BD233A | Template+64，883269 | 94AC80→9805D0 Critical | 19 |
| 20 i32 | Data+176，BD2369 | Template+68，883272 | 94AC90→980260 Recover→986F90 | 20 |
| 22 i32 | Data+180，BD23C7 | Template+76，883284 | 94AC70→97FE50 Defence | 22 |
| 23 i32 | Data+184，BD23F6 | Template+80，88328D | 94ACA0 Dodge | 23；不用于填玩家Dodge |
| 24 u16 | Data+188，BD2425 | Template+152 float，8832B3；0走P10，8832CB | 94ACC0→981870 CriticalDamage | **25** word+288 |
| 25 u16 | Data+190，BD2455 | Template+172 float，8832E1；0走P11，8832F9 | 94ACD0→9813E0 HitRate | **26** word+290 |

当前`14120F780`独立读取19 DWORD+268、20 DWORD+272、25 word+288、26 word+290。
其24 DWORD+284没有旧同序业务映射，不能因为旧24叫CriticalDamage就强行同号。
旧17≤5的模板分支会检查alignment并记初始化错误，不把源值自动替换成另一间隔。

普通CBiology的GetEquipAttr `94ACE0`恒0。已计算最终属性须保持原比例、取整、互转和上限；
本地显式无战斗效果分支可直接令Attack=clamp(raw18,0,99999999)、
Critical=clamp(raw19,0,99999)、Recover=clamp(raw20,0,99999)。
这属于已读算法的零贡献分支，不能把所有未知buff默认为零。

## 候选常量的实际来源

旧S_Parameter V1/3原文SHA-256
`1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`。
原键→AllFormulaParas[键]的加载链已由参数报告闭合，没有key−1或按row ID压缩。

| V15原键/常量 | 实际值 | 消费地址 | 当前资料情况与政策 |
| --- | --- | --- | --- |
| P10 | 130 | 模板8832CB，CriticalDamage981870 | 当前同键130；业务沿旧getter候选，不把0倍率当默认 |
| P11 | 0 | 模板8832F9，HitRate9813E0 | 当前同键0；合法真实零 |
| P12 | 100 | MinimumHitRate985BCA | 当前规范库无此键；明确V15候选常数100，不能缺失回退0 |
| P834 | 5 | DefenceReduce9856D6 | 当前同键5，仍保留候选解释 |
| P835 | 3.5 | DefenceReduce98566D | 当前同键3.5；实际step=max(P835,1) |
| P915 | 100 | RecoverRate987014、DemandParam982D0D | 当前同键100，阈值先cvttss2si截断 |
| demand bias/divisor/cap | 30 / 20 / 280 | 987098/9870A0/9870AF及982CF0 | 旧代码字面量，非臆造参数键 |
| RecoverRate cap | 50% | 987071 | 旧实际边界 |
| effect interval clamp / minimum | −50..9999 / 5tenths | 981A6E..981A83、981AC0..981AC8 | 旧实际边界 |

当前同键值相同只能说明当前资料值；候选算法是否沿用旧含义另行标记。
普通等级≤100时RecoverRate、CriticalRate、DefenceReduce/DodgeRate无需消费旧C_Level+346觉醒分母。
等级>100且未知分母保留UnsupportedHighLevelDemand，不由缺失当前列推导0；
如果caller确有来源映射而显式提供signed分母0/负值，则按旧predicate走普通20/cap280分支。

## 普通计算与一次攻击计划

以下伪代码描述**普通mob(type11)→普通player(type7)、双方等级1..100、显式无战斗效果**。
每个标注f32的步骤使用单精度；`round`为lroundf半值远离0，RNG来自服务端。
受支持分支的输入必须已typed且有限；超signed范围和乘法溢出要单列拒绝政策，不偷偷换宽度。

```text
q(L) = min(280, max(0, f32(f32(f32(float(L)*float(L))+30)/20)))
RecoverRate = clamp(f32(finalRecover/q(mob.level)), 0, 50)
effect = clamp(attackSpeedEffectPercent, -50, 9999)
multiplier = f32(f32(f32(100-RecoverRate)-effect)/100)
intervalI32 = max(5, round(f32(float(raw17)*multiplier)))
intervalSigned = signed-low16(intervalI32)

dodgePercent = clamp(f32(player.Dodge/q(player.level)), 0, 95)
hitRate = clamp(round(templateHitRate), 0, 75)
hitThreshold = round(f32(max(5, f32(f32(P12+hitRate)-dodgePercent))*100))
hit = signed-low16(hitThreshold) >= RNG.Next(10000)
```

`CBiology::Attack@93D700`实际使用`>=`，不能拿技能路径的严格`>`替换。
阈值没有简单100%上限，signed窄化与随机范围都需保留；miss结果为8、damage0。
普通NoAwaken、level≤100分支的ExtraDodgeAwaken `98A000`实际提前返回0；
觉醒state或高等级profile则走另一分支，并非无证据默认0。

命中后`CalculatePhysicalDamage(CBiology*)@988230`：

```text
levelOffset = mob.level >= player.validLevel ? 0
              : clamp(f32(float(mob.level-player.validLevel)*.5), -40, -1)
R = clamp(f32(player.Defence/q(player.level)), 0, 75)
if player.Defence/q >= 75:
    R = f32(75 + min(P834, max(0,
        f32(f32(player.Defence-f32(q*75))/f32(q*max(P835,1))))))
wave = I == 0 ? 0 : float32(FPREM(serverRandom, double(float32(I))*10000)/10000)
B = f32(f32(f32(f32(100+f32(wave+wave))-float32(I))*float32(Attack))/100)
D = round(f32(f32(f32(.000099999997f*B)*max(25, f32(f32(100-R)+f32(levelOffset+levelOffset))))*100))
if D <= 4: D = RNG.Next(4)+1
```

这里I为实际Template Attr14，I=0才跳过波动随机；不能无视非零源值。
成功物理结果≤4的1..4随机下限不应用到miss或免疫。
新完整ASM `98278B..9827D3`确认PhysicalAttributeDamage在目标player7、来源非player7时
直接返回传入damage，mob11→player7无需元素/武器相克输入。
PVP减伤`97EA40`同样对该组合直接返回；P151–154的未完整适配不阻塞这条普通分支。

暴击率来自`984DC0→985320`：普通零贡献分支
`criticalThreshold=clamp(round(f32(f32(Critical/q(mob.level))*100)),0,10000)`；
实际也使用signed低16位`>= RNG.Next(10000)`，不固定暴击。
CriticalDamage `981870→97FC40`普通倍率为模板值/P10及cap，范围100..300；
候选正常倍率130是实际旧默认，不是统一150。
暴击正结果再按实际整数乘法/float32/round处理；零贡献、低值域可先支持，极端overflow明确拒绝。
值/结果只在起手计划时resolve一次，到期不重新掷骰或从客户端取得伤害。

## 当前动作与切片的适配

当前规范库已有`Motion.ini`，source6、ini19列、129,739条，
KEY_INFO 29,665、KEY_Table 100,072、INFO 2；原文SHA-256
`48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。
root本轮当前MCP `1411F2ED0`闭合加载/缓存，KEY_INFO原2模型stem、3动作、4声明key数、5动画名；
KEY_Table原2模型stem、3动作、4float秒、5key名。
当前默认数组`14172CF00/10`实际为`1020,1020,1120,1020` / `1220,1220,1320,1220`。
因此1020现在有**当前独立依据**；仍需选定模型存在该action，另一family条件未映射时不自动切换。
具体新资料与当前证据索引由root归档；本报告不把旧1020作为生产常量依据。

`MotionTimelineDefinition`由当前只读Catalog提供完整来源。
[当前回调](melee-action-presentation-20261009.md)已证`hit/hit_r/fhit`共用普通回调、`hit_l`再调用它；
带下划线的其他key不混入普通近战。模块检查所有key有限/非负，只对选出的hit序列检查非递减和hit≤end；
不按无关表现key的原行时间排序判断攻击资格，也不要求end行排在hit后。
当前m035/1020的bow在原行最后、时间却早于end，完整原数组保留且不会使候选被拒。
缺hit/end、选中hit真正逆序、hit>end、声明数量不一致均拒绝。

纯函数`CreateSlices`使用显式本地policy `TruncateCurrentSecondsToV15Tenths`：
当前float秒先f32乘10再截断整数；旧`56A160`候选budget=`max(5,signedInterval−4)`；
只有budget<量化end时，按f32(budget/end)缩放每个hit整数并截断。
已保存旧raw只证整数key的缩放/截断，**没有证明旧KFM秒→整数的producer**，
因此前一步明确为本地跨单位选择。
当前m002/1020 hit .445667、end1.166668量化为4/11：兔候选31tenths不缩放，deadline=start+.4秒；
5tenths候选budget5则hit截断为1，deadline=start+.1秒。该精度与当前动画float秒的差异待实机调整。

保留等时的原始/量化hit，不去重：当前左右手可以同时间独立回调。
旧`CEventDelayDamageCut::Execute@646789`实际在next−previous≤0时记录错误并结束，
所以当前等时支持是本地候选扩展，不能宣称旧端同deadline原样成立。
执行器必须一次Dispatch只消费一个cut，等时也不能靠while循环一次补扣；本模块不实现执行器。
不制造缺key后的默认deadline，普通flight=0需沿已读`CMonsterKfm::GetHitDelay`资格，
远程/特殊HitDelay不沿用零值。

## 可实施范围与共享提交边界

可先接三层：typed普通输入与候选计算器；当前Motion key的不可变计划；
共享实例一次性延期事件与HP事务。每层都有明确输入，特殊技能/buff/元素扩展可另排批次。
本轮先实际实现前两层中的timing，玩家最终Defence/Dodge输入和mob→player提交入口补齐后再连扣血。

建议计划包含instance key、source incarnation、target player lease、attack sequence、
当前model/action及source、resolved hit/critical/damage、下一attackDeadline、immutable cuts和cursor。
Hunt先按当前世界检查双方alive/lease、range/guard与普通执行能力；Combat起手后按最终间隔重置deadline。
Shared gate下每次更新最多执行一段到期cut；源死亡/替换、目标离场/死亡/重登取消剩余计划。
观察者数量、AOI重入、同TimeSpan重复观察都不改变计划序列或重复commit。
大延迟只处理已定义的一次到期调度，不按逝去间隔制造多次新攻击。

player HP事务必须在同一gate内复核source identity和target lease，提交SQLite成功后更新共享HP及版本；
返回requested/resolved/actual、before/after、death once，再由每个连接按共享版本发当前协议。
current HP增量仍用已确认S53742 key0；没有HP变化的miss不制造HP版本。
当前S219动作起手和FFFF直接结果可分时使用已映射codec，但normal amount→hit cache的生产尚未闭合，
不能把存储amount当正常数字已显示。旧结果枚举与当前flags仍需独立适配，不能直接复制旧critical bit。
完整成功施法、BloodArmor、动态buff/CD、玩家被杀后的完整复活业务不由本次timing模块代做。

## 本轮代码与验证

新增`Domain/CandidateOrdinaryAttackTiming.cs`：
`CalculateInterval(ushort rawInterval,int finalRecover,byte level,float attackSpeedEffectPercent,parameters)`
保留f32、先div再mul、lroundf、effect cap、minimum5、int32结果与实际signed低16位。
负signed值仍可审计，但没有正deadline能力；未知高等级分母拒绝，不静默选择0。
`CreateSlices(interval,MotionTimelineDefinition,start,quantization)`仅返回不可变切片时间，不发包、不写HP。

新增`CandidateOrdinaryAttackTimingTests.Run`覆盖：兔31/boss18/elite10、恢复50%上限、
half-away取整、effect两端、divss-before-mulss、level100/显式高等级分母/已知非正分母fallback、signed wrap、
非法输入/未知分母、当前float时间量化与缩放、等时cuts保留、尾部bow/行首end不影响合法hit，
无hit/end/选中hit逆序/越界拒绝。
隔离runner仅链接这两个文件和当前Motion定义，exit0，日志：
`work/logs/20261009/candidate-ordinary-attack-timing-tests.log`。
两个C#文件单独`dotnet format whitespace --no-restore --include`exit0。
没有另跑全量check或server:test、没有重启服务；root负责测试注册和统一检查。

独立IEEE binary32探针`float32-probe.json`确认：
35/Recover20/L3→31tenths（3.1秒），20/Recover20/L3→18，20/Recover1528/L20→10。
order回归56022、effect−.44先div所得56268.496→56268；错误先mul所得56268.5→56269。
源数据probe首次错误识别旧表前导`|`已修，未把失败结果当成功；MCP失败反编译明确保留并由完整ASM替代。
新/复用原件、来源快照、代码/测试与验证日志SHA-256见新目录`evidence-index.json`。
实机普通攻击、动画与HP持久化闭环尚未验证。
