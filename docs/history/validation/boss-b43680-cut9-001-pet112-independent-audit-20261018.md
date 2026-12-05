# B队43680 CUT9-001：源神112三条指令与同一cast六段Miss独审

原件`work/logs/20261018/boss-b43680-cut9-001/`已失败终态并正常释放。三个真实selection调用都收到宠物结果，但**实际只产生一次54028／cast48，六个切片均为amount0、flags8的Miss**；三个调用窗口分别截到1／2／3条旧cast结果。不能称三次独立施放／独立命中抽样失败，也不是辅助技能或正伤HP被错观察者漏计，更不能据此判职业／生产故障。其余四只宠物没有继续执行，不能补造其贡献或Boss胜利。

## 原件和身份

独立只读重解3149帧及8份原件：本批4 JSON、console及post-fleet／dependencies／ports。审计前后原件长度和SHA均未变。独立JSON保存完整原帧、逐order归因和8份SHA：`work/exports/20261018/boss-b43680-cut9-001-pet112-independent-audit.json`，SHA256 `b96bf47c3a8cbc0b3ac87b8d0fe5281ff53210d28a8ae3f09681eaecad852d99`；只读脚本`work/tmp/boss-b43680-cut9-001-pet112-independent-audit.py`。没有再次运行角色、构建、服务或业务库查询。

保留主人圣剑2967、槽0源神112，实际actor`C0000367`／3221226343，owner2967、level80、Picture721011／m721，出生HP=MaxHP119116。出生包和原绑定分别保存，star1及Partner112来自持久／当前Catalog计划，原生包不携带star或独立Partner字段。实际Boss为43680／`C000036C`／3221226348。

## Plan中三技能的实际类别

以下完整值来自本批`EidolonBinding.Plan.Skills`，不是另查旧版本或按ID放行。

| 技能 | 当前名称 | TargetMode／Utility | 当前图说明 | Hit ms／End ms／Cooldown ms |
| --- | --- | --- | --- | --- |
| 54028 | 奔雷之舞 | 4／false | PositiveHealthGraph=false，FriendlySelectionGraph=false，root54028，GraphGaps空 | 321.5999／1031.798／1299.798／1442.731／1594.598／1768.797；2233.33；6000 |
| 54029 | 舞雷亂擊 | 4／false | PositiveHealthGraph=false，FriendlySelectionGraph=true，reachable53910／53911／54029，GraphGaps空 | 884；2000；8000 |
| 54030 | 風華亂舞 | 4／false | PositiveHealthGraph=false，FriendlySelectionGraph=false，root54030，GraphGaps空 | 同54028六个hit；2233.33；15000 |

三者Plan均不是`Utility=true`。54029包含友方选取子图，不等于它就是纯辅助／治疗；本批54029和54030均无实际动作或结果，不能宣称已执行或拿其静态类别填本次失败。此次实际54028是有敌对目标的六段动作，Miss仍是合法实际结果，不能强改命中。

## 三个调用窗口与原生结果

全部原S8941都指向Boss`C000036C`、source宠`C0000367`、skill54028、amount0、flags8；首段hex为`ED220CD36C0300C0670300C00000000008000000000000000001`，其余段末字节为0，不能因为尾字节不同改当另一技能／新cast。

本人流唯一实际S47988在At `682765537545`，cast48／54028／source宠／targetBoss，hex `74BB300000000CD3670300C00000000000000000000000006C0300C0D9C60C4483E8034400000000DB07000000`。另外四人也见同一个cast48，最早于At `682761951906`；同一次广播的五观察者视图不能算五次动作。

| 记录selection | SentAt→EndedAt | 观察时长ms | 本人准确source结果 | 相对本人cast48动作 |
| --- | --- | --- | --- | --- |
| 1 | 682760915130→682770578818 | 966.3688 | 1个54028/Miss0 | 500.2585ms |
| 2 | 682770613006→682775595003 | 498.1997 | 2个54028/Miss0 | 1003.0228／1003.0923ms |
| 3 | 682775600012→682780688027 | 508.8015 | 3个54028/Miss0 | 1505.3594／1505.3797／1505.3871ms |

第二、第三selection在本人首次动作后约507.5461／1006.2467ms就发出，远早于该动作2233.33ms End及6000ms Cooldown。整个三窗口只跨约1977.2897ms，没有第二个S47988 castID。因此“最多3个真实指令”成立，但“最多3个独立casts”并未建立。S8941自身无castID，归入同cast48依据是全捕获只有这一动作、准确source/skill/target及当前完整hit/end时间窗口，仍保留原生关联边界，不捏造结果包字段。

主人流共6个结果；其余四观察者各捕获4个，所有视图都为同source/skill/target的0／flags8，无一正伤结果。这里并无“另一观察者有真实正伤，但主人没有”的反例；不能把22份跨观察者展示算22个真实切片。完整原件也没有该source的S45144伤害／HP结果。

## HP与失败门

三个窗口Boss原快照均为1184328，全部观察者中这段没有Boss的S53742 HP变化。无宠物正伤、无Boss实际HP损失，`PetEstablished=false`符合原严格门；不是因缺动作、辅助结果或observer不匹配而误拒正伤。

主人2967的同窗HP另有两次+225与三个负值-537／-2145／-698，+225均伴source0匿名S219；其中Boss普通展示也出现，不能把玩家自身HP变化当宠物对Boss伤害或宠物治疗。原捕获摘要54028为`action-and-results-no-positive-damage-proof`、1动作6结果，54029／54030为`not-observed-in-encounter`，与独立重解相符。没有原宠移除／死亡证据触发本次失败。

原Pacing已记录100%与90%阶段机制及双受害者本人HP，阶段发现后Boss仍1184328／1342088；这些机制证据没有使宠物正伤门失效。首个主人已有本encounter个人贡献，之后停在其宠物三条selection，未轮到其余四宠、未进入完整并发终结阶段，`Encounters=[]`。不能根据已观察阶段、初次个人伤害或五宠出生拼成最终Boss验收。

## 下一步与实际释放

下一尝试的最小测试修复应保留所有角色／宠物归属、实际动作、source／target、正伤与Boss HP门：在下一独立selection前等待前一实际S47988对应当前Plan完整hit／End及Cooldown边界和有界本地余量，再要求新的实际Started／castID及其对应时间窗结果。旧in-flight结果保留，若后来真实正伤仍可作为同encounter实际贡献；不能把它改称新指令的新cast。每宠最多3个实际独立casts、同一300s预算；三完整cast全Miss仍原样未建立，不强RNG、提高命中率或改用utility抵伤害。这是测试独立尝试边界，不能冒充源神战斗机制生产修复。

五人正常释放、数据保留：2967 epoch8/v188、2964 epoch7/v164、2966 epoch17/v233、2960 epoch10/v91、2959 epoch9/v67，全部OwnerPresent=false／lease0；原release仍保留此次主要失败，不伪成complete。post同五CUT9实例认证Ready、47依赖全部Match、runtime／health／当时build主hash一致、Gateway43264四端口监听、Unresolved0，ArchivePending1保留。健康不替代Boss胜利、其余四宠贡献、全15招或反复战斗稳定性。

本审计先记录实际失败，后续harness修复、编译和重放另记；旧三selection原件不回填成三个完整cast。

## 独立cast等待器的源码冻结

完成上述原件审计后，按root明确授权仅修改`FiveServiceLiveProtocolTests.TwoBossTeams.Contributions.cs`：下一selection之前，从原绑定宠物的本人S47988取最后一个真实cast，按本批Plan中该准确技能的完整expanded hits／End／Cooldown取最大边界，再加显式本地500ms余量；期间不发新selection，所有等待消耗同一300秒预算。新指令必须在本人流看到此前未见的实际S47988 castID，再接纳准确source／skill及该新动作hit/end时间窗内的S8941，下一同skill动作截断关联窗；S8941没有castID字段，该时间关联政策明确记录。

新增记录保留实际动作／当前End与Cooldown、等待下界及与新cast关联的原结果帧。每宠最多3个实际独立cast；若之前in-flight后段产生真实正伤＋Boss HP，仍复用其原cast的本encounter贡献，不另计新cast。第三次首段Miss后也等待其完整动作／冷却边界，再裁定是否全程仍无贡献，不能因为三次首段观察结束就丢弃最后cast的后续切片。未知timing、无新cast、没有匹配结果、实际死亡或预算耗尽都保留失败；不改命中率／随机、utility分类或最终原宠动作／正伤／真实Boss HP门。

冻结SHA256 `2182497df09bd134bcb9669e011c03728212671b64556724ac800498a67fc3fb`。仅该测试文件及本报告有本次改动，空白检查通过；未build／live／部署，不修改其他代理文件、生产算法或旧原件。新等待器的编译和真实独立cast重放仍待root统一执行，不由本源码冻结宣布通过。
