# 普通怪对玩家的独立近战伤害候选（B14）

日期：2026-10-09。状态：**V15低等级、无战斗效果分支已实现为独立C#计算器，定向测试通过。**
本计算器输入必须显式提供最终属性及普通实体/目标能力；独立模块没有连接共享场景、自动攻击、HP事务或协议。
当前玩家Defence/Dodge业务映射仍未知，因此caller不能把既有中性面板字段或缺值拿来执行扣血。

## 样本、访问和资料边界

V15参考ZIP SHA-256为
`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
实际MCP `ZoneServer`、base`0x400000`、SHA-256为
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
本轮先读README、layout和[参考适配规则](../../snapshots/20261016/project/server-reference-policy.md)，
执行显式`uv run --frozen task ida:check -- --port 13338`，再通过MCP identity断言模块/base/full hash。
只补真实未闭合的暴击乘法宽度与随机边界，未重复导出已读大函数、未读或切换IDB。
新原件在`work/exports/v15-server_ff7e039fe330/ordinary-melee-damage-b14-20261009/`。

当前Impact 18.0.1.58 `game.bin` SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前生物输入优先复用规范SQLite中的八个typed候选字段，见
[当前战斗属性](ordinary-combat-attributes-20261009.md)及
[B13提案](ordinary-combat-adaptation-plan-20261009.md)。
原14/17/18/19/20/22/25/26的当前布局独立已确认；业务算法和命名仍是V15候选。
本批另一个当前MCP任务保存的`ordinary-attack-commit-b14-20261009/current-biology-wave-storage.json`
实际指令`14120FDFC`调用整数解析、`14120FE01`写DWORD+248，闭合原14装载；
`CandidateBiologyCombatDefinition.WaveRaw/WaveWasEmpty`保留原值和空值来源。
当前S002的53个普通type5布置涉及22个生物定义，原14均为空；按已确认的整数读取空串0，
可由caller显式选用Wave0候选分支，不能把未取得字段或未映射的效果贡献也解释为0。
本模块不读取RawFields、旧偏移、源表或新的运行JSON定义，不代替Catalog完成字段映射。

## API与支持范围

新增`Domain/CandidateOrdinaryMeleeDamage.cs`：

```csharp
CandidateOrdinaryMeleeDamage.Resolve(
    CandidateOrdinaryMeleeAttacker attacker,
    CandidateOrdinaryMeleeTarget target,
    CandidateOrdinaryMeleeEligibility eligibility,
    CandidateOrdinaryMeleeParameters parameters,
    ICandidateOrdinaryMeleeRandom random);
```

| 输入 | 明确含义/校验 |
| --- | --- |
| Attacker.Level | 当前typed正等级，本版1..100；不能由模板自增row ID得出 |
| FinalAttack / FinalCritical | 已计算最终属性，分别0..99,999,999 / 0..99,999；不在这里再叠buff或raw列 |
| FinalCriticalDamagePercent | 最终getter值0..300；物理暴击阶段再按100..300夹值 |
| FinalHitRatePercent | 最终getter值0..75，显式0合法 |
| Wave | 明确typed模板波动范围，本版只支持已知0；非零/负值拒绝，不能以未知回退0 |
| Target.Level / ValidLevel | 分别用于比率分母和物理等级差；均显式正1..100，不能混为一个值 |
| FinalDefence / FinalDodge | 显式已映射玩家最终signed int属性，非负；不能从DerivedField36/40猜标签 |
| Eligibility | 必须显式OrdinaryMobToPlayerEmptyCombatEffects及NormalNonAwakenedNonImmune；Unknown或复杂profile拒绝 |
| Parameters | 明确候选P12=100/P834=5/P835=3.5/P915=100，保留真实旧来源；不是当前协议字段 |
| Random | 服务端bounded draw接口，0≤value<bound；非法provider返回拒绝，不接收客户端roll/damage |

输入记录没有默认最终属性或默认资格。
当前原25/26的0还要由caller按已读模板P10/P11规则解释：原25=0→旧候选130，原26=0→旧候选0。
**最终CriticalDamage=0不是原25空串**；本模块会按实际物理阶段最低100处理，不替caller偷偷补130。
非空无战斗效果分支需有caller明确支持；未知免疫/觉醒/武器/pet/技能/战斗增益均不能视为普通零贡献。
alive/lease/instance、range/guard和NoAttack/NoMelee仍属共享AI/执行器资格，本纯函数不代做世界校验。

输出是business `Miss/Hit/Critical`、ResolvedDamage、PhysicalDamage、比率/阈值和实际使用的roll诊断。
枚举不是V15结果mask或当前wire flags；本模块没有编码消息、改生命或制造死亡事件。

## 实际调用链与公式

复用完整`CBiology::Attack@93D700`（193条ASM）、
`CalculateHitRate@985B70`、`CalculateDodgeRate@985860`、
`CalculateDefenceReduce@9854E0`、`CalculatePhysicalDamage(CBiology*)@988230`、
`CriticalRate@984DC0→CalculatePhysicalCriticalRate@985320`及普通CriticalDamage链。
下列每个浮点局部按float32逐步求值，round为`__lroundf`半值远离0。
限定mob11→player7，技能参数null，无战斗效果贡献，双方等级≤100。

```text
q(L) = min(280, max(0, f32(f32(f32(float(L)*float(L))+30)/20)))
dodge = clamp(f32(target.FinalDodge / q(target.Level)), 0, 95)
hit = round(f32(max(5, f32(f32(P12+FinalHitRate)-dodge))*100))
critical = clamp(round(f32(clamp(f32(FinalCritical/q(attacker.Level)),0,100)*100)),0,10000)
```

Hit/Critical两个整数阈值均保持`unchecked((short)threshold)`，再与0..9999的roll作有符号`>=`比较。
来源`93D804/93DA4C`使用short比较及jge/jl，不换成技能路径的严格`>`。
Hit没有100%统一上限；默认P12=100、FinalHit75、Dodge0得到17,500，保留该真实算法。
critical阈值0与roll0相等仍成立，这是旧inclusive比较，不伪造成固定零概率。

实际随机消费顺序：一次hit roll；miss立即返回0、不消费其他roll；
命中后算物理伤害，只有物理结果≤4再取一次bound4；然后一次critical roll。
旧高等级`ExtraDodgeByAwakenLv`分支不在本版支持范围，拒绝未知awaken而不模拟它。

防御与等级修正：

```text
q = q(target.Level)
R = clamp(f32(FinalDefence/q),0,75)
if FinalDefence/q >= 75:
    extra = min(P834, max(0, f32(f32(FinalDefence-f32(q*75))/f32(q*max(P835,1)))))
    R = f32(75+extra)
offset = attacker.Level >= target.ValidLevel ? 0
         : clamp(f32(float(attacker.Level-target.ValidLevel)*.5),-40,-1)
B = f32(f32(100*float(FinalAttack))/100)     // Wave0分支仍保留实际乘/除次序
D = round(f32(f32(f32(.000099999997f*B)*max(25,f32(f32(100-R)+f32(offset+offset))))*100))
if D <= 4: D = boundedRandom(4)+1
```

P834/P835 overflow消费地址`98566D/9856D6`；默认溢出最多加5个百分点，R最多80。
物理阶段另有独立25%floor，所以R=75/76/80均可在普通零效果分支得到同一25%最低伤害率。
目标实际Level决定分母，ValidLevel只决定物理等级差；mob→player不走player→mob的最小等级对分支。
level差仅当负值时乘.5并夹−40..−1；落后1级得到−1而非−.5。

新B13完整ASM `98278B..9827D3`确认PhysicalAttributeDamage对目标player7、来源非player7直接返回输入。
PVP函数`97EA40`同样在mob11→player7组合返回；因此本普通分支不依赖元素相克或玩家武器输入。
不把成功物理的随机下限套到miss/免疫，也不因攻击基础值0人为返回固定damage1。

## 暴击乘法宽度的新闭合

本轮`physical-critical-damage-asm.json`完整82/82条确认`CalculatePhysicalCriticalDamage@97FC40`：

```text
97FD2C  movsxd rdx,r13d        // signed32物理damage → signed64
97FD2F  imul   rdx,factor     // signed64 numerator
97FD33  cvtsi2ss xmm0,rdx      // numerator → float32
97FD38  divss  xmm0,100
97FD40  call   __lroundf
```

零贡献普通factor=`clamp(FinalCriticalDamagePercent,100,300)`。
实现为long product→float32→除100→half-away round，不先做int32乘法，不使用double连续运算代替。
10,000,000物理damage×300的乘积3,000,000,000超过signed32，但最终30,000,000合法；
已用回归确保不会错误wrap。
最大合法FinalAttack99,999,999经过float32物理算式可得到100,000,000，
再得到300,000,000暴击；不额外把最终damage夹回原Attack上限。
超signed输出的参数/结果明确拒绝，不能以CLR未定义转换结果冒充原生结果。

## 随机边界与非零Wave缺口

新小消费者`CRandom::GetShortRand`两个clone：
命中`93C860`完整13行，物理最低值`97E9F0`完整13行；均为`__random()%Bound`。
实际物理callsite `98835F`传Bound4，`988364`调用clone，`988369`sign-extend ax，`98836D`加1。
`__random@E6B6F0`完整24行调用`__random_r@E6BAB0`；后者完整53行的正常输出
是unsigned sum右移1或LCG值mask0x7FFFFFFF，故非负31bit。
命中bound10000与最低值bound4因此分别是0..9999和0..3；critical消费同一__random并取%10000。
服务端接口保留范围、顺序和边界，**没有声明复刻GLIBC种子、setstate或同一随机序列**。

Wave非零实际入口`988386..988401`使用__random、x87 FPREM，除10000并转float后叠加两次波动。
已保存B13完整反编译说明这个分支；本轮补读随机范围并由当前独立任务闭合原14装载后，
仍没有对该窗口的x87精度、double/float落点完成精确适配。
下一精确消费是`988392`调用`__random@E6B6F0`后的`9883BE..988401`FPREM/转精度窗口，
本版因此明确Wave!=0拒绝，不用另一个随机边界替代也不伪造Wave0。
这一限制不阻塞已知Wave0的独立算法模块。

## 回归与归档

新增`CandidateOrdinaryMeleeDamageTests.Run`，root负责统一runner注册。
独立runner仅链接本次两个C#文件，build/run退出0，日志
`work/logs/20261009/candidate-ordinary-melee-damage-b14-tests.log`；
两个文件单独`dotnet format whitespace --no-restore --include`退出0。

回归覆盖命中500/501、crit1026/1027及0/0inclusive边界；
miss只消费一个roll、≤4物理最低值的1..4与顺序、physical5不取floor、先floor再crit；
defence75门/溢出cap5/step至少1、独立25%floor、Level/ValidLevel分离、offset两端；
signed hit40,000→−25,536、long暴击乘积、float32上界及half-away6.5→7；
unknown资格/目标、非零Wave、0/高等级、最终属性域、NaN/Inf与非法RNG边界拒绝。
测试提供的玩家Defence/Dodge和eligibility是显式合成输入，不是当前运行资料fallback。

本轮MCP9份响应均wrapper exit0；旧大函数复用，新原件完整性、source/test/doc/log哈希见
`ordinary-melee-damage-b14-20261009/evidence-index.json`。
首次物理callsite探针从非instruction-head开始造成重复/错位显示，已保留并标为不采用；
后续`idautils.Heads`8条真实指令窗口独立纠正，不以探针错误显示作地址证据。
未执行全量check/server:test或runtime操作，未修改其他生产文件。
实机普通攻击数值和动作切片仍需当前映射和共享事件接入验证。

## 共享攻击提交的独立只读复核

按root本批任务只读审查`SharedSceneOrdinaryAttack.cs`、`CharacterCombatStore.cs`及
`SharedSceneInstance.cs`，并阅读`SharedSceneOrdinaryAttackTests.cs`，未发现受控提交路径的阻断问题。
本子任务没有编辑这些文件，也未重复运行其回归；此处为源码审查结论，测试通过由root统一记录。

计划是共享实例持有的引用能力，绑定源Entry.Incarnation和目标lease；NextSlice只接受一个顺序切片。
相同deadline可保留多个独立切片，重复index、跨实例计划和取消后重放均不能提交。
源死亡、目标死亡/离开攻击阶段或lease替换会清pending，观察与提交共用gate。
受控Store以共享HP为权威，校验owner/MaxHp，SQLite transaction只更新CurrentHp并保留其他JSON字段。
SQLite commit之前的失败不消耗切片或修改共享HP；成功后CommitHealth生成实际增量和一次死亡事件。

callback合同必须保留精确边界：它须在SQLite commit前验证并构建返回结果，commit后不得throw或返回不匹配值。
任意第三方callback若先commit再throw/null/错误HP，外层无法撤销已经提交的数据库事务；
最新方法注释已明确该形态不受支持，不能将正常ABORT可重试扩大为“所有callback failure均可回滚”。
在正常单调时钟及已校验profile下，CommitHealth/UpdateActors没有发现有效输入可触发的commit后异常路径。
本轮只读文件的当时哈希见`shared-attack-review-sources.json`；不把该独立审查当作实机攻击验收。
