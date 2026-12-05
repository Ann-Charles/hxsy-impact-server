# C16 双人属性辅助001/002独立审计（2026-10-18）

本报告只审计已终态 paired-utilities-stats-cut16-001 与002。批次原件、console、frozen023/025及固定Map字节只读；仅新增本报告与[同stem审计JSON](../../../work/tmp/paired-stat-utilities-cut16-001-002-audit-20261018.json)。未运行账号、测试、构建、服务、PG操作，也未读取B004或后续重放。

## 结论

| Case | 原判定 | 独立可证事实 | 未升级的边界 |
| --- | --- | --- | --- |
| 001 杖2964→盾2962，51608 | Passed=false，Cases=[] | 原生接纳/动作；双方有效根51656/source504；盾本人CD150→156→150、杖本人156→162；材料97→96及Confirmed | 原观察门只认baseRoot51608而漏有效根；保留原失败，不回填原Passed。 |
| 002 杖2964→盾2962，51608 | Passed=true | 同源51656/source512、双方本人属性、正常来源退场/盾属性回落、精确材料96→95及持久释放完整 | 代表性增益与来源生命周期成立，不是完整官方伤害公式或1800秒自然到期。 |
| 002 圣剑2967→盾2962，52608 | Cases[0].Passed=true，但顶层Passed=false | complete中保存的盾本人S8825可独解Crit907/CD150→1191/155→907/150；52655/source514真实Remove，固定Map双方Add吻合 | Save发生Func序列化异常，完整evidence/frames/receipts/release缺失；不能宣布原帧与持久报告完整通过。 |

这是属性辅助代表性专项，本审计新增Boss胜利为0。opaqueSourceKey504/512/514不称角色actor、caster incarnation或runtime实例GUID。三组均没有运行1800秒父根自然到期；实际是正常来源离场的早期撤销。

## 原件与版本

规范资源Game SHA为21B311448CD9DAA31AC7DCCF3C31446B053709EA0B178E523F02D568080897D2，索引为F6CA849D0EFE10B99191CBC3F2F9F9B5EDA0C4D9DB233ECE7275035798600997。两批同C16 Map16564 / fe789d09-b870-4d9d-bfae-5f17f51bf7a1，Core/Game/Map生产快照相同；023与025是不同测试快照。读取8项冻结DLL均匹配run/checkpoint原SHA，不重新执行部署验证。

| 批次 | 冻结测试DLL SHA256 |
| --- | --- |
| 001 / ten-profession-cut16-wire023 | `5EF22E60853AAD4D6DB08EE38DA0737E28BE76162C2967FC110BC7F075912DE5` |
| 002 / ten-profession-cut16-wire025 | `F71E5F9EF04F7E02F88DA06A68DFC612BDEB0144566903093D3E40621803CACD` |

29项批次/console/post原件及2个冻结检查点在审计前后SHA相同；JSON保留31项完整前后manifest。旧原件未更改，也未创建缺失的Holy原始文件。

## 杖：真实输入与有效根

| 批次 | 发送At及原C41097 Hex | 原S40994接纳 | 原S16863动作 |
| --- | --- | --- | --- |
| 001 | 802949909209 / `89A098C9000000000000` | 802951265058 / accepted=1 | 802951267383 / cast64 / skill51608 |
| 002 | 808933989309 / `89A098C9000000000000` | 808934919993 / accepted=1 | 808934920372 / cast66 / skill51608 |

两批receipt均Accepted=true、Actions1、Failures0、Cancellations0、Rejected=false；general Frames分别938/648条，各实际保留S40994与S16863完整原Hex，不能只按receipt时间做精确相等检索。

| 批次 | 原S16863 Hex | receipt动作时间 | 与general tap差 |
| --- | --- | --- | --- |
| 001 | `DF4140000000940B000098C95B0000000048E54300F8224400000000FA07000000000000000000` | 802951267722 | 339 ticks |
| 002 | `DF4142000000940B000098C95B0000000048E54300F8224400000000FA07000000000000000000` | 808934920376 | 4 ticks |

独立Native观察回调分别差339ticks（001，0.0339ms）和4ticks（002，0.0004ms）。原回调时间分别保留；不是两个动作，不伪造相同At。

| 批次/本人 | Add At | effective root / opaque source / advertised TTL | 本人Remove At |
| --- | ---: | --- | ---: |
| 001 / 2964 | 802960204132 | 51656 / 504 / 17996t | 本人离场后未捕获 |
| 001 / 2962 | 802956404772 | 51656 / 504 / 18000t | 802986528399 |
| 002 / 2964 | 808939603454 | 51656 / 512 / 18000t | 本人离场后未捕获 |
| 002 / 2962 | 808941402187 | 51656 / 512 / 17999t | 808966493633 |

002原RootSelection明确OriginalRootIds[51608]、MappedRoot51656、EffectiveRootIds[51656]；当前C_Enchant51655 slot4宏2210原值(51608,51656)，其永久来源为adventure-road/8/40。旧evidence字符串含V15历史标签，本报告不将其升级；采用当前原值、实际effective root和原生行为。001报错“no current exact caster root”来自baseRoot-only观察门，不能当作真实技能拒绝。

## 受益者本人属性账

S8825整包56字节：Critical=u32 wire+2，CriticalDamage=float32 wire+22，MaxHP=u32 wire+10。包本身没有actor，只能用捕获的Observer本人流；下表不将双方广播重复累计。CD增加6是150→156的面板单位变化，不自行称为实际暴伤比率。

| 批次/本人 | 基线At / Crit / CD | 有效At / Crit / CD | 回落At / Crit / CD |
| --- | --- | --- | --- |
| 001 / peer2962 | 802922695315 / 907 / 150 | 802956408465 / 907 / 156 | 802986528598 / 907 / 150 |
| 001 / caster2964 | 802922258931 / 2570 / 156 | 802960214512 / 2570 / 162 | 本人离场后无完整流，不造回落 |
| 002 / peer2962 | 808887579073 / 907 / 150 | 808941412582 / 907 / 156 | 808966493810 / 907 / 150 |
| 002 / caster2964 | 808887155551 / 2570 / 156 | 808939603650 / 2570 / 162 | 本人离场后无完整流，不造回落 |

001受益者Add→Remove为3.0123627秒，Remove在paired/normal-release；002 source-normal-close起点808966035145→peer Remove808966493633→S8825回落808966493810。均是正常来源离场，不是offline expiry或1800秒自然到期。双方自己的面板变化分列；不由两个角色数值推断精确官方公式。

## 材料实例与持久核对

独立逐全字段比对setup Inventory与release Initial/Expected/Final：两批双方容器与全实例ID集合均一致。杖12个实例、盾15个实例保留；只有杖1119709（模板11112，container0/slot0）001数量97→96、002数量96→95；另一材料堆1119710保持100。无整实例消失、耐久变化、GM材料credit；Granted为空。每批有两条实际native debit包与精确消费计划，最终Expected/Final全部字段相同。

| 批次 | 杖2964 Before→After | 盾2962 Before→After | 核对 |
| --- | --- | --- | --- |
| 001 | e16/v196→e17/v200 | e40/v336→e41/v339 | Confirmed=true、owner=false/lease0；Road、Class/Level/Expert、Stock及原实例保留均匹配 |
| 002 | e18/v203→e19/v207 | e41/v339→e42/v342 | Confirmed=true、owner=false/lease0；Road、Class/Level/Expert、Stock及原实例保留均匹配 |

原release Confirmed来自正常Close/WaitReleased流程及原保存结果，本审计没有查询PG，不仅凭owner=false推断。原件无额外Archive receipt ID，不发明。原observer终态ChannelClosedException与Routes absent在正常Close后保留，不将它误作新增生产故障或抹掉001原业务观察失败。

## 圣剑002：已保存子集与缺口

原complete：顶层Passed=false、Error=null、Cases[0].Passed=true；Cleanup为NotSupportedException，定位到$.Observations.Programs.LevelAttributeBasis的System.Func序列化。console记录52608 Accepted=true、selfBuffs3、failures0、cancelled0，但完整receipt/admission/action原包未保存，不能把console当作其原包独立重解。

| peer2962本人原包 | At | 解码 |
| --- | ---: | --- |
| S8825 baseline | 809121942420 | Crit907 / CD150 / Max66331 |
| S8825 active | 809160678954 | Crit1191 / CD155 / Max66331 |
| S8825 returned | 809180763057 | Crit907 / CD150 / Max66331 |
| S28356 | 809180751792 | actor2962 / effect52655 / opaqueSource514 |

原source-normal-close起点为809177653337。complete中保留的Hex可以独立复核；它们是原保存的Frame/Removed子集，不是新构造的完整frames.json：

- active S8825：`7922A7040000271300001B0301000A380000462F000000001B43000000000000C8421200000048440000C842FDEC00001E0A0000F1910100`
- Remove：`C46E920B0000AFCD000002000000000202000000000000`
- returned S8825：`79228B030000271300001B0301000A380000462F000000001643000000000000C8421200000048440000C842FDEC00001E0A0000F1910100`

固定Map原字节记录：peer2962在08:56:38.1627169 Add52655/source514/TTL17996t；caster2967在08:56:38.1753949同根/source514/TTL17996t；peer08:56:40.1713505真实Remove。原生+284 Critical、+5 CD并回落成立，但不证明隔离的精确公式；runtime实例GUID未从opaqueSourceKey推造。其间50926/52641/52622属于caster的另一个实际事件链，原日志保留，不能混作peer52655或多个材料成功。

正常流程先逐角色Close/WaitReleased，之后才Save；case中的来源退出回落也在caster Close/WaitReleased之后记录。原Cleanup只有上述Func错误，正常释放顺序与metadata保存失败分开记；但release.json缺失，无法独立重读Holy/Shield最终OwnerEpoch/AssetVersion、Road、材料实例、完整库存及Confirmed报告。只有setup Before：Holy e19/v227、Shield e42/v342，均owner=false/lease0，不能用Before填造After。

本Holy目录没有evidence.json、frames.json、receipts.json、release.json；未发现本批另一份持久generic native trace。通用Native观察是内存observer/channel，后续raw-preserve源码不回填025旧原件。故不将Cases=true写成该批完整通过；后续单对真实重放尚不属此审计。

## 固定Map范围、健康和故障边界

仅按原setup/evidence起点读取saved raw同长度字节核对，不读取当前增长日志作本批证据。Holy没有终末Map元数据，其End仅由原setup Start+保存raw长度计算，并与同部署日志该原字节段匹配，不称原evidence已有终末Snapshot。

| Case | stdout固定区间 / 长度 | SHA256 | saved stderr |
| --- | --- | --- | --- |
| Staff001 | [389131,390564) / 1433 | `59D29DF79FB89A3264456DE61A5188554EEE586026701A9D3C4F07E827257997` | 0 bytes |
| Staff002 | [396259,397245) / 986 | `380B470617B060C7321F55A9F05AE5591EBB2F3F09EA5E263464599F9058E00B` | 0 bytes |
| Holy002 | [397245,405163) / 7918 | `D4047E4F56B7B74C65B88ECA4B51F62B31B2E303B77A904E6FAF9B70EA4EFD9B` | 0 bytes |

杖两批原SceneInterference=[]、ScopedFaultBlocks=[]；三段固定保存Map无clock/observer/native-collision等fault-like行，stderr均空。Holy缺完整scope/scene终态报告，不能由空的固定log扩成完整玩法或持久验收。两批post原快照五服务running/Ready/auth及四Gateway端口保留，仅引用保存证据，不启动新verifier。

## 保留边界

- 001原Passed=false与002 Holy顶层Passed=false均保留；缺失原帧、持久报告不重构。
- 每个源只以实际同opaque来源的Buff与受益者本人属性流核对，不冒runtimeGUID或每个caster incarnation已在wire证明。
- 正常来源退场撤销不称父根自然到期；原TTL照录，不等待1800秒。
- 代表性面板增益不等于官方精确公式、全部职业效果或Boss胜利。
- Holy材料扣除/最终版本/Road/库存完整验收仍需有完整原件的真实重放；不从Staff外推。
- B004在途与后续源码、后续批次均不并入本报告。

## 核心原件指纹

完整31项审前/审后SHA、8项冻结DLL、各原Hex、受益者本人属性、库存逐字段差异和固定Map偏移见同stem JSON。

| 原件 | bytes | SHA256 |
| --- | ---: | --- |
| `work/logs/20261018/paired-utilities-stats-cut16-001/probe/2964/complete.json` | 743 | `A6251694D9A40D32174F58898244347C1A237C4AE8B4FD2880AF48FCD3AAF678` |
| `work/logs/20261018/paired-utilities-stats-cut16-001/probe/2964/evidence.json` | 249923 | `236E549573673FE88963D071EF9CCBA55B1443562F5F187DC2FD5CD9750ABCA5` |
| `work/logs/20261018/paired-utilities-stats-cut16-001/probe/2964/release.json` | 117499 | `0D204EB427BA0F1054E71CD96FC27898A144105A5313C1DB028D250E57E3C34F` |
| `work/logs/20261018/paired-utilities-stats-cut16-001/probe/2964/setup.json` | 45439 | `B35088529F6C60BCBE1B388A3678D7A13222E7741BABB1AE3476D916719FAEB7` |
| `work/logs/20261018/paired-utilities-stats-cut16-002/probe/2964/complete.json` | 2632 | `EDE7879DA109DBDA3BF5E602CCFC7DEA0A91299D72746A5B129BBA486E85F9FD` |
| `work/logs/20261018/paired-utilities-stats-cut16-002/probe/2964/evidence.json` | 326742 | `EB52E457E73F859AA23A1E43A9B948D12D831B9C623144D444D3B1F705650FB4` |
| `work/logs/20261018/paired-utilities-stats-cut16-002/probe/2964/release.json` | 116902 | `DBA284AC104B8651D690259BD35A6BBE56F208E7207AD67EECAC59BD9D3BBF46` |
| `work/logs/20261018/paired-utilities-stats-cut16-002/probe/2964/setup.json` | 45439 | `8C17B9D1E88FDAF591F7D0957AFADB603FBB8343F81F5E096C8531426D901200` |
| `work/logs/20261018/paired-utilities-stats-cut16-002/probe/2967/complete.json` | 8667 | `06AB6022891F0B15D49C020DEC75657F4492B038946420F4ED8AC52BCFD6EDEA` |
| `work/logs/20261018/paired-utilities-stats-cut16-002/probe/2967/setup.json` | 45399 | `878D7AA9BE380BF0EC6489DF6E48FD2ADA47822C3104775D70C5C17A950380F3` |
