# 寒霜陷阱182：准确退休后六次有限周期与敌HP闭合

总负责人在node180/harness181使用保留真实角色2971、左分支、单51904、单公共GM真实47941和45000ms观察执行182。独立只读解码确认**6次C_Enchant51208结果，各6291，合计37746，与敌方完整HP差准确一致；状态移除后余下约34.27秒没有额外结果**。本批通过准确退休来源的这次有限负向周期，不代表职业、Boss或所有来源生命周期场景完成。

原件为`work/logs/20261019/remaining-pistol-frost-trap-residual-left-182/`；本次正确使用`HXSY_REMAINING_PROFESSION_EVIDENCE`，没有172的路径配置偏差。新CDE装备保留，与172相同准备阶段，不和162旧装备做伤害数值比较。没有51901前置旧弹混窗，没有人为补伤害或把caster改成玩家。本报告未新增native、PG、构建、HTTP或服务操作。

## 身份、退休及有限状态

请求UTC=`2026-10-19T07:37:08.6420284Z`，C41097 hex=`89A0C0CA000000000000`，原target1按协议target0。Accepted=true、Action1、Failures0、Cancellations0；父51904的receipt DamageResults0不包含后续C_Enchant周期，单独保留。

| 实际身份 | 准确原件 |
| --- | --- |
| 敌方`C0000330`/Biology47941 | 初始真实XY(461.1875,653.375)，HP1999999999；输入前MaxHP已为2000000000。出生后key6 +1仅改变MaxHP，不计伤害 |
| trap `C0000336`/Biology38088 | 同XY，HP/MaxHP142118，interaction4；S36124 mask=`130100`，optional owner=2971。原HP0 S53742为`EED1360300C00000DAD4FDFF` |
| 准确原trap incarnation | `eec6e5e9d7c84f78b88f177f73627b57`；Map第80行在`07:37:13.2709332Z`记录owned trap retired一次，source51904，at9.633 |
| 观察者退场 | S34024 `E884360300C0`，`07:37:14.3397267Z`；真实actor没有被重新出生或伪装alive |

原玩家父51904和护盾51128的sourceKey为447；trap出生51211/51954及其命中后敌方51207/51208/120599均保持本次原sourceKey **457**，加/移除一致，没有重分配为旧162/172的456。实际敌方Buff首次剩余56t，原51208 S17501在07:37:13.321后的同一发布段，原S28356在`07:37:19.3696074Z`撤销。51207/120599也同turn有限退出；本批未证明木桩的真实位移/控制或这些属性的数值因果。

## 六条原结果与完整HP

完整frames共279条，独立计数S8941=0、S45144=6。六条均为同一原Source=`C0000336`、Target=`C0000330`、Field40=`51208`、AttributeKey0、单raw−6291、flags0；原hex均为：

`58B0360300C0300300C008C80000000001006DE7FFFF00000000`

| 输入后真实时间ms | 原结果UTC | 当前HP扣减 |
| ---: | --- | ---: |
| 5693.9883 | 07:37:14.3372447Z | −6291 |
| 6703.8540 | 07:37:15.3459086Z | −6291 |
| 7708.7117 | 07:37:16.3507655Z | −6291 |
| 8713.4976 | 07:37:17.3555531Z | −6291 |
| 9719.5794 | 07:37:18.3616424Z | −6291 |
| 10725.1149 | 07:37:19.3671811Z | −6291 |

首条已晚于准确Map退休，但比本observer S34024早2.482ms；后5条确在观察者退场之后。不能把六条都称为客户端remove后。末条先于实际51208 S28356撤销2.426ms；正常时钟的稍迟执行没有丢掉末次周期，也没有补造多次catch-up。这里不是长时间暂停/故障注入下的迟到验收，更不是官服精确时间公式确认。

敌方完整HP从1999999999变为1999962253，差 **−37746=6×−6291**。观察窗没有该敌方额外S53742 key0，避免将原S45144 HP变化重复计算；trap自退场−142118另列。最后伤害后到45000ms观察结束仍有34274.8851ms，没有新增S45144/S8941。原51904父源约32.83秒撤销，观察后GM清理不算战斗击杀。

## 与旧批次、Map及释放边界分列

[162](remaining-frost-trap-retirement-162-20261019.md)是退休/有限状态通过而敌伤0；[172](remaining-frost-trap-residual-172-20261019.md)是首tick6291闭合但后续缺失。[准确Clock.Set代次修复](../../findings/remaining-retired-periodic-generation-172-20261019.md)经[180部署](../deployments/remaining-professions-public-node180-20261019.md)后，本次六条有限周期才取得实际证据，旧失败不回填。

独立读取Map180完整启动前缀至本角色presentation退休：原行1–96、9619字节，SHA-256=`c1c1fe5b025b67396b66b97cecd99115d7a71afde7ee2b1a3a94689780f93088`，副本`work/tmp/remaining-frost-trap-182-map-prefix.log`。前缀仍有23条启动时静态能力gap，涉及46092出生event header、10092/86094被动宏、46143出生/模型与55629的43758技能类别等；另1条是GM47941无AI能力说明。它们不是本次运行时fault，也没有被本次修复宣称解决。

固定前缀中fault/unknown/Degraded/unresolved/rejected/exception运行标记为0；stderr于`2026-10-19T07:39:29.463598Z`只读为0字节。没有由空stderr推出全场景稳定；该前缀没有45926/112837触发原件，不能仅因没有报错宣布该链被实际覆盖。后续Boss追加不混入本报告。

真实admission为epoch11/v208 ownerAbsent→epoch12/v208 ownerPresent；最终Confirmed=true、epoch12/v211、OwnerPresent=false、LeaseUntilUtcMs0、Retained=true。真实账号、角色、装备、库存、进度和业务回执保留；没有fresh PG复查、新夹具或删除收尾。刷新/换源、owner离线/死亡、同GUID新generation、保护者分流、实际源替换与迟到新观察者仍属未验场景。

独立派生`work/tmp/remaining-frost-trap-182-derived.json`保存全部原JSON SHA、逐opcode、准确出生optional mask、Buff source key原帧、六条vector、HP闭合、原退场/状态移除排序、尾窗及固定Map分类。仅新增本有限报告，未改四共享当前入口。
