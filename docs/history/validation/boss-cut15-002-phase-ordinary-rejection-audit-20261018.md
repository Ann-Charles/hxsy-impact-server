# CUT15-002阶段普通输入拒绝紧凑独审

`work/logs/20261018/boss-ab43460-45903-cut15-002/`首A/43460在阶段发现的C31053被明确拒绝，未进入成员贡献；没有胜利或B队登录。与[001](boss-cut15-001-ordinary-rejection-audit-20261018.md)的“圈内靠近变安全点空操作”不同，**002存在原生躲圈移动插入Pacing的普通时钟等待**。本次尚未经过wire016新增的成员专用SendOrdinaryContribution协调门，不是该门已执行后又失效。

独审JSON `work/tmp/boss-cut15-002-phase-ordinary-rejection-audit-20261018.json` SHA256 **C139498F8713A6D27D0DAC806C147E1880D83EB4E4CEDD6CBCDB01BEB6E6247D**。7份目录原件及原console共8份长度/SHA审计前后不变，逐份清单在JSON；没有修改001原件、源码、中央或运行环境，没有构建/live/PG/启停。此轮冻结`work/build/ten-profession-cut15-wire016`，Tests `738A853E67C1FF361A20544E574DE4543A727EB2320486EB785CB9F71A72801A`，Core仍C15 `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`；Map23020/29779e2c-493b-4923-bf9d-dd559bda6190。

## 先成功的输入与实际拒绝

目标为本场复用的真实Boss C000034F/3221226319、模板43460，不能把其入场可见S36124当本轮新造Boss。leader剑盾2962初始pull SentAt756133838390，实际本人源S219切片At756143577924，正伤24420/Flags1及Boss本人视图HP−24420配对。后续第一个phase1推进pulse SentAt756231967931，同源切片At756244066772正伤25641，目标HP1012736→987095；这两次普通输入是真成功。

再下一Pacing调用在本人流At **756251078697**收到S1978 **`BA074D79000000000000`**（原请求31053）。failure/release准确栈为`ObserveBossPhasesSerially`的Pacing调用，ContributionPacing=[]，没有自动重试。失败抛出早于该调用的engagement append，终态原件**未保存此次精确SendAt**；不能拿ReadyAt冒充发送时间、也不据此捏造send到拒绝的延迟。

## 警戒圈在ready等待期间把leader移出原近点

| 实际证据 | At | 含义 |
| --- | ---: | --- |
| 本次WaitOrdReady开始 | 756244179914 | 前次Started756232011258、原攻击间隔18t，保守notBefore756251011258 |
| 新56176 S50740 | 756249077608 | aim(585.625,307.625)，radius6，prep2000ms/End2333.328ms，已有上一cast17双本人受击资格 |
| 原生躲圈S65238 | 756249271620 | leader从(585.625,307.625)移到(594.863770,311.451843)，hex `D6FE920B000048B71444D6B99B43` |
| 躲圈整体结束 | 756249272356 | AllNativeArrivalsObserved=true，无取消 |
| WaitOrdReady返回 | 756251061758 | 实际等待688.1844ms，新ACK已在179.0138ms前发生 |
| 明确S1978拒绝 | 756251078697 | 新ACK后180.7077ms，警戒deadline756297410888尚余4633.2191ms |

leader最新Boss位置来自本人S44113 At755872544901，source XY(583.125,307.625)、mode101；其后到拒绝没有该Boss新S44113。原near位置距Boss2.5米，新躲圈位置距这份最新Boss原生位置 **12.3467988米**。S44113按原source XY读取，不拿可选target目标点当实际位置；这也是较早的最新观察值，不冒充准入瞬间同帧权威内存。

本次普通时钟ready门正确等到了保守deadline之后，但等待期间产生了真实位置变化，而Pacing随后直接send；因此时钟ready本身不足以保持range。当前root已将guard推广为SendOrdinaryInput并安排Pacing接入；后续源码/构建/实测另记，旧失败不回填。

本轮首推进后987095仍高于95%门985298.2；其后至拒绝的leader本人流没有新Boss HP增量帧。不能宣称002在等待内已跨95%。公共修复仍需处理其他实际DOT在等待内跨phase的可能情况，但不能把该候选场景写成本次事实。

## Map与原代释放

Map stdout固定 **[339779,452094)**，112315字节/SHA **93FA8978D1B7CA486DFEDA7CFC96C148D34D46F6ED36B43ABA4889C3E4F15C6A**；stderr **[0,0)**、0字节。保存raw逐字节匹配实际原路径固定区间，ScopedMapFaults=[]，没有具名ordinary/preflight拒因行。Map将多种预检失败折成同S1978，故“移动后的range协调缺口”有明确原生证据，但不能声称取得本次OutOfRange枚举或生产职业故障。

5人均沿各自本批新一代正常释放，OwnerPresent=false/Lease0：2962 epoch35/v310、2965 epoch23/v230、2963 epoch35/v256、2961 epoch21/v97、2958 epoch24/v131，均比001对应epoch恰加1，真实身份未换。原release Retained=true且Failure保留；紧凑文件不嵌完整Archive回执hex，独审不新查PG或制造回执。目录没有team-B、Encounters=[]、ContributionPacing=[]；父任务确认B未登录，本轮不能宣告任一Boss胜利或两队稳定。当前没有本批post文件，不能借001的post当002新核验。
