# 法书52011存续期间后继输入 CUT8 独立原件审计

2026-10-18，只读审计 `work/logs/20261018/book-siphon-continuation-cut8-001/`。执行者为root；审计者未运行新账号／联测、修改生产／测试／status或操作服务。仅在root确认批次终态后固定原件SHA，运行中早期统计未被当作最终结果。

## 背景与实际范围

原[左60真实36轮记录](book-left60-generation36-independent-audit-20261018.md)曾在52011目标根还有效时，拒绝新52001／52002：`effect52011: source-spell-modifier-consumer-unavailable`，到期后才恢复。原失败不回写；公共修复按宏族及准确源槽位认可已编译Siphon命令的公式中性资格，不为52011技能ID加成功例外，也不在资格检查时重放Once。本次检验的是“该真实目标根仍存续时，新的两种合法生产技能能否实际执行并损失目标HP”。

真实法书2965／账号5533／ClassMask64，左分支0，原epoch13/v186已释放，本次正常取得epoch14。未改Road，Repetitions18，每输入观察2000ms。最终 **54个回执全部接纳，0拒绝／Failure／Cancellation／观察中断**：52001×18、52002×18，另18个真实队尾输入（52010×6、52011×1、52018×6、52012×4、52014×1）。这不是均匀概率验收，也不是六族全覆盖结论。

18份 `book-tail-2965-*.json`均有实际S37227队列快照且 `ExactTailConsumed=true`，独立复算Before尾元素=本次隐藏技能、After=Before去尾。关键52011对应`book-tail-2965-5.json`：能量25、队列`[52011]`／sequence7／原hex `6B911900000001002BCB0000`，正常释放后能量25、队列空／sequence8／原hex `6B91190000000000`。没有把隐藏技能加到持久注册或伪造队列。

当前资料game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Spell V.16／87列／SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。

## 52011真实来源、添加与移除

关键52011请求UTC **`20:41:22.6149058Z`**，source2965，准确目标 **3221226321／0xC0000351**，真实Action／cast82。该输入自身有两段S8941结果84389／84390、对应目标HP合计-168779；本人另有+12658HP观察。这些均属于52011自身窗口，**不计为后继52001／52002证据**，也不从该一次HP倒推隔离Siphon公式。

原生S17501在 **`20:41:24.0634058Z`** 将目标52011根加上，sourceKey **489**、stack1、TTL **100tenths**。原hex：

`5D44510300C02BCB000064000000310100000000005800FFFFE90100000000000000`

相同actor／effect／sourceKey489的实际S28356在 **`20:41:34.1162552Z`** 移除，原hex：

`C46E510300C02BCB00008E00000000E901000000000000`

此窗口只有这一次52011添加及对应移除，没有以别的sourceKey或旧root续期替换证明。Buff包的sourceKey不是caster actorId；归属由当前真实52011请求及source2965的S8941、同目标同一施法窗口和该新增根共同绑定，不捏造包中没有的caster／incarnation字段。

## 严格的新后继输入与HP

采用保守观测截止：`min(实际移除UTC, 添加UTC + TTL100×100ms − 1000ms)`，即 **`20:41:33.0634058Z`**。扣去一秒是本次本地保守观测余量，不声称官服TTL／传输时钟。以下三次均要求：新 `RequestSentUtc`严格晚于实际root add，且本技能正S8941与相应HP均落在各自2000ms观察窗、上述截止前及真实Remove前；来源必须2965、目标必须3221226321，flags257，未混入旧DOT或其它技能结果。

| 新输入 | 新RequestSentUtc | 本技能实际S8941 UTC／值 | 实际HP UTC／值 |
| --- | --- | --- | --- |
| 52001 第一次后继 | `20:41:24.6212136Z` | `20:41:25.5713545Z`／182558 | `20:41:25.5702934Z`／**-182558** |
| 52002 后继 | `20:41:28.6293632Z` | `20:41:30.0974490Z`及`.0974531Z`／121999+121999 | `20:41:30.0963471Z`／**-243998** |
| 52001 第二次后继 | `20:41:30.6326349Z` | `20:41:31.6039202Z`／290728 | `20:41:31.6028240Z`／**-290728** |

三个回执均Accepted=true／Rejected=false、Failure0／Cancellation0／未中断。第一后继请求距root实际add约0.558秒，最后一项结果仍早于保守截止约1.459秒、早于真实Remove约2.512秒。不能拿root添加前的生产输入、52011本体84389／84390，或目标其它DOT的HP代替这三项。

52002的两个121999在同一推进帧送达，原生HP合并为243998，故不能要求每段都有一帧121999HP而漏掉该真实配对，也不能把两个不同S8941当作重复展示而只算一次。其准确原HP hex为 `EED1510300C00000E246FCFF`；两段均有source2965／skill52002／同目标，准确相加与该HP一致。两次52001分别有单值相等的实际HP帧，时间相差约1ms。

这证明当前发布版在**准确52011根仍有效时**，两种生产技能能接纳、完成本技能结果并真实损失目标HP；原整族拒绝在此受控范围得到复测。目标仍有其它状态及叠层，本批不据伤害大小推导隔离的防御-15%、每层增伤、Siphon比例、官方算法，亦不宣布所有source modifier／左右技能／Boss已验收。

## 终态与正确版本核对

角色正常退出后实际 **epoch14／AssetVersion196／OwnerPresent=false／Lease0／Confirmed**，账号与业务数据保留。原件complete记54个输入覆盖完整，仅表示本次诊断批完成。

首次默认版本检查拿可变当前build与C8运行版比较未通过。原 `...-post-fleet.json`及**0字节**`...-post-verify.log`保持，没有伪造日志中的错误文字；执行者的失败记录另保留。原fleet本身可独立看到：Archive／Game／Map当前build主DLL已因准备C9改变，但五个真实runtime SHA均仍匹配其health BuildHash，实例保持C8、Ready／未决0。这是未发布build漂移，不能判成运行依赖不一致。

随后root按**固定C8发布manifest**严格核对，保留独立 `work/tmp/book-siphon-continuation-cut8-001-post-fixed-{fleet,dependency-hashes,ports}.json`和`...-post-fixed-verify.log`。verify实际Passed=true、Dependencies47，manifest为`work/tmp/ten-profession-native008-build-fixed.json`／SHA **`B35BCE0C60A897FAD25D92C32B90615823ACF0D7EF78862BFE6117EE42BB0048`**；47项依赖全部Match、6545–6548四端口正常、五服务Ready／Unresolved0，未用后续C9构建冒充C8。

C8 Map仍31352／`bfec34d2-2ff3-4040-866c-1ef2fd836cce`，Game4556／`bd4093ee-ab65-42a4-b305-0a4a24dd66a3`，Gateway33380／`46d75154-d60a-44c6-bc60-43c24dba0a61`。批次正常释放及固定版核对完成后，root才进入C9正常更新；本审计未操作服务。

## 原件SHA-256

| 证据 | SHA-256 |
| --- | --- |
| frames.json | `42A6BE28C0F6BDF61C28F7B82D0F0DF0695951E1BEC19E9919FB9DE07526EC05` |
| receipts.json（54回执） | `CE0134A2EE9B77651BEFFAF2F2660039EDB3EC02DFF04FD947A3C70B05ADD824` |
| matrix.json | `4DAD80D3007D29CCB93408BB951650C06C7BD84976A3C2776B72DAE4479FC89A` |
| book-tail-2965-5.json（真实52011） | `E8E8914DF4B212D1A866F2FBFB163FA3036C31B5DCAF3867CFC56AF5AFCD5A66` |
| release-2965.json | `80769F5BCE8916EAB31A105DE6E88C9B2A7781599A1739342044ACAACC4B6E29` |
| admission-2965.json | `779AE91FEFF45EA3C461B064F73C59AA3DC37C37D9ABC238C49D73AD8691B3B2` |
| complete.json | `D4E715061A08EFA8D04BA5DD4F7F2B3CEF1D84D2E9B35042234750779B76F592` |
| setup.json | `B30AB8BFDD720076CE477745AF34FCC9128FBB42A9B330475CE48D84FF9BFAC3` |
| sources-2965.json | `5638DB69944EBEF3329B63FA720D12169FD3331A34DC1EA883F4082A6A5742B6` |
| 原post-fleet.json（work/tmp前述完整前缀） | `A7D25B5D4B9B4F088A31E510425528E3F69EEBAB395CEBE0E2D49F39A3418EB6` |
| 原post-verify.log（空文件保留） | `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855` |
| post-fixed-fleet.json | `4E832F3F9855A8676CC01367C71A07E3FADD5AC339B1C1F179BBCA75A462F55E` |
| post-fixed-dependency-hashes.json | `0F9881534D51F725D3FF34307748A76EA125CC2EFB9EB62EA33DEE2B20AA5E36` |
| post-fixed-ports.json | `36E81BA63B30B55A44F800947171865CAF3572C752A478216605D9A2422D6285` |
| post-fixed-verify.log | `B88EBEB8125702C3F05CD3FCEE37714923EB8613680FA19613703778A4314BFE` |

全部18份队尾文件及其余原件的逐文件SHA保留在辅助只读重算 `work/tmp/audit-book-siphon-continuation-cut8.py`／`work/tmp/book-siphon-continuation-cut8-readonly-audit.txt`，后者SHA `AA10D88FA9C3159FC896155E4FAE34BD8285C6F9AFE9591E0F88D4ABD1D070A3`。它仅为原包审计派生结果，不是新的游戏静态定义来源；原JSON、旧失败及持久数据均未改写。
