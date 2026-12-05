# C16 B001：45903首胜与43460面积Miss独立原帧审计

日期：2026-10-18。唯一对象是 `work/logs/20261018/boss-b45903-43460-cut16-001/` 及其console/run/已保存post。9058帧逐值解码，15份原件前后SHA不变。原批**exit1，一场自然胜利**：45903五人五原宠、三阶段、同cast双本人受伤、实际吸血及自然死亡成立；下一场43460因旧固定观察窗内未取得双受害者HP中止，五人均存活并正常Confirmed释放。不是整批或重复稳定性通过，不混任何后续retry结果。

## 固定版本与原始范围

沿[第十六次正常发布](../deployments/ten-profession-native016-20261018.md)，Map PID16564、instance `fe789d09-b870-4d9d-bfae-5f17f51bf7a1`。frozen022 Test `0297B6E00764C178B82A0DD1E22CA80880F3FE535D69B7AF6AB06EE52F41F951`；Map `2C1A324C50FA0B994739A4CB9BC652AE9F3568FCD3EEEDCFF81A80D44637C6ED`；Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`、Game `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`。实读四个冻结文件均匹配run。

原Pacing SHA `79AE75133630E890C2DFCC95EDE321E65D610E394CF65FB190BB8472CD5A81B2`，原Formation `15C4BE25E56A80E77D5CE7F24CBC3858604A52E21718437427A6D8F053CE6FB8`；后续nominal四周期观察窗修改不冒充本批版本。真实角色、不同装备与原slot0源神保留，不使用新夹具/账号或清数据。

## 首场45903：五流HP账和自然死亡

fresh Boss **C0000346/3221226310**，canonical等级60/AI4696/HP1769626；wireLevel1单列。真实C31053 pull At **793123075031**，镰刀最终普通27559与BossHP−27559先建立正常伤害/仇恨，不能由spawn或仅见目标宣布AI通过。

每个观察者从原Boss初始HP1769626重建，Max无变化：

| 观察者 | S53742正HP | S53742负HP | S45144实际HP | 终值 |
| --- | ---: | ---: | ---: | ---: |
| 2967 | +347 | -1769973 | 0 | 0 |
| 2964 | +347 | -1730627 | -39346 | 0 |
| 2966 | +347 | -1769973 | 0 | 0 |
| 2960 | +347 | -1769973 | 0 | 0 |
| 2959 | +347 | -1761097 | -8876 | 0 |

五流均闭合 **1769626+347−1769973=0**；Staff和Dual部分HP经各自S45144发布，不能漏计，也不能再加对应展示造成重复。五份Boss `S63709 flags1` At为Dual793618454205、Holy793621658909、Lance793621671241、Scythe793621869891、Staff793622217522，Hex同为 `DDF8460300C00100000000`。leader死亡观察距实际pull **49.8794860秒**。

Map `biology kill capture`对应相同Boss incarnation **13b2bb1cf3a14fa38deaaf35193cab46**、DeathSequence1及killer2959/inc **c6bd6ac35f83441b9b51c0b3e6d14732**；不据此猜唯一末刀effect或完整伤害公式。此处是实际HP0与死亡，非GM clear、退场或归巢。

### 三阶段与面积双本人HP

100%阶段有59114；90% crossing由leader本流Boss负HP1604272→1576713及快照形成 `PhaseProofNotBefore=793285650921`，后继59115实际action晚于此界。70% crossing为1259784→1232225，`PhaseProofNotBefore=793536542810`；59119 cast13实际action **793571645335**晚于此界。阈值本身不替代阶段技能。当前无StageEffectId或TimedSkills，`TimedMechanicsStatus=not-applicable-no-sourced-timed-skills`，不造定时机制通过。

| Boss cast/skill | 镰刀2960本人结果/HP | 魔枪2966本人结果/HP |
| --- | --- | --- |
| **3 / 59114** | 6396；HP−6396 | 13585；直接HP−13585，附近另−531独立保留 |
| **7 / 59115** | 6771；HP−6771 | 9603；合并HP−10488，多−885不全部归该招 |

两个cast均使用front2960实际S47988作锚，两个受害者分别提供自身准确Boss/source/skill的S8941和本人负HP。**side2966没有这两个cast的独立S47988**；不能将原结果扩写为所有受害者都有动作包。S8941没有castId，仍保留当前有限hit/publication关联。cast3侧排结果比另一观察者的锚早约46.8ms，不能用跨观察者 `HP>=Started` 的旧门丢掉它；也不把两次单体跨cast合并成范围。

### 五成员及原五宠实效

每人都取得本场准确source/target的普通最终正结果及本人所见Boss负HP：

| 角色 | 首个FFFF普通结果At | 数值 | 正普通最终结果条数 | 正技能结果条数 |
| --- | ---: | ---: | ---: | ---: |
| 2967 | 793586201545 | 46536 | 1 | 3 |
| 2964 | 793587030758 | 25397 | 1 | 1 |
| 2966 | 793591340470 | 23864 | 1 | 4 |
| 2960 | 793129818928 | 27559 | 19 | 4 |
| 2959 | 793593309375 | 30176 | 1 | 4 |

第一场24次普通请求中，前排20次有19正伤/1真实Miss，另四人各一条正伤。本批S1978为0。第一场7技能输入均接纳、0拒绝/0取消；52601通用receipt同ID action0不否定Holy本人真实51164子结果。共同HP可合并多来源或裁切overkill，不将展示总额当每人实际HP独占归因。

五个原slot0/80级源神各自匹配原已拥有身份、准确出生owner/picture/HP/Max、实际action和正source结果，取首个正例：

| owner | partner / 实际actor | picture / 初始HP | actual cast / skill | 本宠准确source结果 | owner同窗Boss负HP首点 |
| --- | --- | --- | --- | ---: | ---: |
| 2960 | 4 / C0000341 | 730011 / 131654 | 14 / 54007 | 21578 | -124074 |
| 2967 | 112 / C0000342 | 721011 / 119116 | 16 / 54028 | 23059 | -102496 |
| 2964 | 103 / C0000343 | 651011 / 119116 | 17 / 54055 | 30290 | -67090 |
| 2966 | 109 / C0000344 | 711011 / 131654 | 18 / 54064 | 32509 | -54087 |
| 2959 | 3 / C0000345 | 670011 / 106577 | 19 / 54004 | 34264 | -34264 |

原生出生owner尾字段、level80及picture均独立解码匹配；partner/star来自原持久拥有/编队记录，原生包不编码它们或runtime GUID。同窗Boss负HP常含其他成员、宠或旧周期，不能把该负值全归本宠。

首胜固定快照中，54008/54056有action而未观察到正结果，各宠第三招未在该胜利快照建立。全批稍后的54057自向action出现在Boss已死亡之后，54006在下一场准备期出现，不拿它们回补首胜完整技能语义。原 `FullEidolonSkillAcceptance=false / FullProfessionAcceptance=false` 保留，守护/连携/图形未升级。

### Siphon逐值与合并HP

typed source为Boss C0000346/inc **13b2bb1cf3a14fa38deaaf35193cab46**，victim2960/inc **e6b75854c0bd4c768cd67783d9bb7e55**；skill59119/cast13/slice0/effect86584/slot1，actualDamage **6951**、当前rate5/5，预算 `floor(6951×5%)=347`，sourceBefore1232225→sourceAfter1232572、actualHealing347。Map绝对字节 **[23769,24101)**。

受益者本人结果At **793581693561**是6951/flags1，但其HP At **793581679848**为 **−7836，31601→23765**。typed VictimAfter24650与native终值相差−885；该余量保留为合并/匿名HP，不改成6951，也不追加为Siphon伤害。Boss正HP At **793581692885**为+347，仅一次；其他四观察者各自+347一次且全账0。它是真实吸收提交，与Roam/full-HP恢复分账，不是overheal0或仅看到阶段技能。

## 新普通入口pending后继的真实正例

固定Map原行198、绝对字节 **[25536,25715)**：

```text
Map ordinary admission pending: character=2959; target=0xC0000346; operation=c20df832bd9b4108a5dd2123527a34db; phase=reservation; reason=participant-completion-pending; count=1.
```

此行自身无UTC，前后带时行为08:30:40.2947593及08:30:40.7169576。后继同本人、同目标且只有一次实际mode0输入：

| 事件 | At | 原Hex/值 |
| --- | ---: | --- |
| 双刀C31053 | **793582221181** | `4D79460300C000` |
| Started | **793583832905** | `DB008F0B0000460300C0E0750000010060040000`，30176 |
| 本人所见Boss负HP | **793593298566** | `EED1460300C00000C3DBFEFF`，−74813 |
| FFFF最终cut | **793593309375** | `DB008F0B0000460300C0E07500000100FFFF0000`，30176 |

请求→Started161.1724ms、→cut1108.8194ms是整条输入耗时，不全算预约等待。−74813含并行来源，不能全归双刀30176。原生包没有operation GUID，故此为原请求上下文、准确owner/target与后继实伤的有界关联。**本次已实际观察新公共pending入口继续到真实普通结果和HP；不反推没有server enum的C15 B006就是同一原因。**

## 第二场43460：有动作，双本人受伤门未达

Boss **C0000350/3221226320**，初始HP/Max1037156。唯一前排pull19054后为1018102，仍在95%阈值以上。56174与56176实际行动，缺口是同cast至少两个真实受害者，不是缺AI、技能或职业输入。

| 56176 cast | front action At | sideLance本人结果/负HP | frontScythe本人结果 |
| --- | ---: | --- | --- |
| **29** | **794509433906** | 15708/flags257；HP−15708 At794514188068，结果At794514200121 | At794514442832，0/flags8真Miss，同切无负HP |
| **32** | **794645005140** | 11352/flags1；HP−11352 At794649826177，结果At794649836970 | At794650012191，0/flags8真Miss，同切无负HP |

唯一pause入口 **794509577224**；cast29 action在入口前14.3318ms，cast32在入口后13.5427916s，第二侧排正结果在入口后14.0259746s。原wire022基窗约15s；原件未导出独立deadline或timeoutAt，不能用末尾接收帧伪造精确退出点，或将计算基窗直接当成实际退出At。旧既有完整起手观察边界也不据此反演精确故障时刻。

错误文字泛称unique action/Buff未产生，但原帧已有动作；实际未满足的是合取条件中的双本人HP。旧失败原样保留，后续nominal四周期/max90s策略不能回填，不放松2ownHP或延长每场原300秒。该Boss后续 `Roam / returns=1`恢复19054至1037156，未死亡，不计第二胜。

## 本人HP、合法休整与释放

初始原S4038加本人key0全流重建；本人目标S45144没有HP条，不重复计S219展示。第一场五死亡包齐时的本人HP逐个匹配原即时HpAfter，无旧懒枚举漂移：

| 角色 | 首场战前 | 首场实际HP/原HpAfter | 第二Boss出生时 | 终末本人HP/Max | 原代释放epoch/version |
| --- | ---: | ---: | ---: | --- | --- |
| 2967 | 46768 | 46768 | 46768 | 46768/46768 | 17/v219 |
| 2964 | 53273 | 53273 | 53273 | 53273/53273 | 15/v193 |
| 2966 | 52942 | 13936 | 52942 | 21518/52942 | 26/v266 |
| 2960 | 81634 | 21110 | 74198 | 76136/81634 | 18/v128 |
| 2959 | 39144 | 39144 | 39144 | 39144/39144 | 17/v95 |

两场之间4次真实51604，请求At **793635334172、793864690388、794093945950、794323155570**，均接纳/action1/0取消；没有新GM补血或换宠。第二Boss出生时前排74198/81634=90.891%，其余四人已满，满足原90%休整门。末尾魔枪仍有匿名−1588，不仅凭HP唯一指认56176 DOT。

全部本人终末HP为正、没有玩家Dead1；各人最后采样时间不同，不冒充同一绝对时刻或新PG保存值。原代正常Close→WaitReleased后全员 `OwnerPresent=false / LeaseUntilUtcMs=0`、`LocalFailures=[]`；Confirmed来自原helper的Archive确认门，不是本审计PG查询、清owner或伪回执。release继续保留机制窗口失败，不改写成cleanup错误。

## 固定日志scope与不变原件

stdout固定 **[2310,160939)**、158629 bytes，SHA `8BCF8B33A45469E71E02A1313771C164BBD9A5CD45C6DC8B5AE19B02688DBA89`；stderr0，SHA `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855`。保存片段与服务日志该固定字节完全一致，不读后续追加。`SceneInterference=[] / ScopedMapFaults=[]`。

**不宣称全Map零ClockFault**：固定片段原行48–50有scope外ambient **C000030A/B/C**的effect112837 clock-admission fault，原行/准确GUID完整保留JSON；它们没有被抹掉，也未冒认为五owner/原五宠/两Boss的scope故障。已保存post为同C16五实例Ready、47依赖匹配、6545–6548监听、Unresolved0；Archive Pending1保留，仅复用固定记录，不重新运行verifier。

本批只新增一场B45903自然胜利和pending后继实伤正例。43460、B队双轮稳定性、全职业/全宠三招、C15拒绝因果均未因此通过。下面15份原件审计前后SHA一致；本次只写指定MD/JSON，未改源码/中央/status，未build/live/操作服务或PG。

| 原件 | Bytes | SHA-256 |
| --- | ---: | --- |
| `failure-team-B.json` | 1596 | `E27EB85E0DC4EB5EBA4A16973FFEB5F9245F3E5D9DFBF7E88AD5BB2485630F07` |
| `map-append-team-B.raw.log` | 158629 | `8BCF8B33A45469E71E02A1313771C164BBD9A5CD45C6DC8B5AE19B02688DBA89` |
| `map-append-team-B.raw.log.stderr` | 0 | `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855` |
| `release-team-B.json` | 2631 | `7EC75A5F7A01FFE2F2345384478B083078EE698ED18E09C9FB91E51645ED8DD3` |
| `rotation-B-1-45903.json` | 159478 | `1FF42C6D3C87F0840A68FACAFF4750E9520C0AF134F966263D4F7DE69CD6AC1C` |
| `run.json` | 3614 | `A3332BB08F51D99A1F2BA487308E1A8A9DD535A987B614C8251E57A84A959CA6` |
| `sources.json` | 8891 | `89B6CB20700D70562E551D3194B3E258E93C73A7790E202E1150A6840DCE393C` |
| `team-B.json` | 2802371 | `9F9A070BBC55FE8E74541286631E635506E62802F6C93B3964BD23D348BAC407` |
| `boss-b45903-43460-cut16-001-console.log` | 25035 | `024F013AE0196FEA2C902D4C09E6EC2AA7FF631005B06F81796CF8BB8377F745` |
| `boss-b45903-43460-cut16-001-post-dependency-hashes.json` | 8523 | `295B99B48D3E84E63F2955B3DCDB100B097D8ACC23ACC8F6D92F52D4A87086F0` |
| `boss-b45903-43460-cut16-001-post-fleet.json` | 12798 | `986C19C86D2E986A4C41CAE0DDF93D26AEFA9DB242708C4DECCD25C786384783` |
| `boss-b45903-43460-cut16-001-post-ports.json` | 293 | `EC766E3C3A7D1A137B3676879FC804884F9C2589DCD2DD1C977469C714E23FDC` |
| `boss-b45903-43460-cut16-001-post-verify.log` | 611 | `EB297B8E22B2AC15880DD6980D25C6B408A21E3AA445E356F2CC54CD8FFFBD67` |
| `boss-b45903-43460-cut16-001-run.ps1` | 2216 | `367CC2444CC6180EC2510B5ECB1B30446708AD64773EF91D0C6D63DBB299621B` |
| `ten-profession-cut16-wire022-checkpoint.json` | 2671 | `8538DE0122C23926A45C7C3D357B9DDADAE702C49BDF36F6240D357AE85AAFED` |

逐帧索引、五份完整Boss账、全部本人HP、原birth/阶段/面积/Siphon与Map精确字节见 [独立JSON](../../../work/tmp/boss-cut16-001-b-first-win-phase-miss-audit-20261018.json)。
