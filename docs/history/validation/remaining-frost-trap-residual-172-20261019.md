# 寒霜陷阱172：退出后首个DOT与HP闭合，完整周期未通过

总负责人在node170/harness171使用保留真实角色2971、左分支、单51904、单真实GM47941和45秒观察执行172。当前角色已完成新的CDE配装，不能与162旧装备直接比较伤害数值。没有51901旧弹DOT混窗，未在战斗中人工补伤害。

**本批证明原trap真实退出后仍结算一次6291伤害，敌方HP准确闭合；6秒状态内仅该一次，完整周期未通过。** 诊断exit0、Completed或Confirmed不能升级效果结论。没有因后续源码修复回填本批、162、152或137。

实际原件是`work/logs/20261019/remaining-profession-native-072802/`。wrapper使用了错误的evidence变量名，原计划目录`remaining-pistol-frost-trap-residual-left-172`未生效；真实branch、输入及45000ms观察正确。保留原目录与配置偏差，不重命名、不重跑。本报告仅只读原JSON/hex与固定Map前缀，没有新增native、PG、构建或服务操作。

## 准确身份与唯一伤害

请求UTC=`2026-10-19T07:28:28.2020858Z`，原C41097 hex=`89A0C0CA000000000000`；target1仍按原协议target0，Accepted=true、Action1、Failures0、Cancellations0。父51904的receipt DamageResults0/TargetHpDelta0只描述父命名空间，不能用来否定或替代子周期。

| actor | 实际原帧与结果 |
| --- | --- |
| 敌方`C0000330`，Biology47941 | 真实XY(461.1875,653.375)，初始HP1999999999；key6 +1只把MaxHP改为2000000000，不是伤害。观察后HP1999993708，差−6291 |
| 原trap `C0000335`，Biology38088 | 同XY、HP/MaxHP142118、interaction4；S36124 optional mask含owner字段，实际owner2971。07:28:32.7295506Z的S53742 key0 −142118清其自身HP；07:28:33.2424365Z收到S34024 |
| 原trap incarnation | Map第80行=`05f983b183a24555b32feea0bd463c50`，准确51904退休一次，at=9.236；不把该自退场HP当敌伤 |

完整frames独立计数为273条，S8941=0、S45144=1。唯一S45144发生`07:28:33.7477185Z`，晚于trap移除约505ms：

`58B0350300C0300300C008C80000000001006DE7FFFF00000000`

按当前完整vector解码：Source=`C0000335`、Target=`C0000330`、Field40=`51208`（C_Enchant）、AttributeKey=0、count1、raw−6291、flags0。原caster没有改成玩家，也没有伪造actor出生；敌方没有额外S53742 key0，因此原S45144的−6291与完整实际HP差完全一致，未重复扣HP。该结果是C_Enchant，不能伪记为C_Spell51201或父51904命中。

## 来源、期限与仍失败的部分

| 实际状态 | 原归属/source key | 原件与验收边界 |
| --- | --- | --- |
| 51128、51904 | 玩家2971 /447 | 600t护盾与300t父源分别登记；父51904在输入后约32.67秒独立撤销。本批未受击，不证明护盾量/次数 |
| 51211、51954 | trap C0000335 /456 | 原出生永久根−2；准确退休后移除，source key没有重新分配 |
| 51207、51208、120599 | 敌方C0000330 /456 | `07:28:32.730`首次发布剩余56t，`07:28:38.774`各自移除；有限状态保留约6秒。未证明木桩实际位移/控制或属性数值因果 |
| 51208周期 | 原trap C0000335→敌方C0000330 | 输入后5544.554ms唯一6291结果；之后至45秒观察结束没有后续伤害，不因状态一直存在而判完整效果通过 |

本批没有收到51952实际Buff帧，不能把当前完整图存在7004 Once当成本批已展示该marker或其效果。末尾Map第95行GM清理发生观察后，不计为战斗击杀或周期伤害。

首个health commit之后的静态定位发现：现行普通非FixedDeadline时钟按实际迟到执行点重排下一期，Runtime.SetDeadline合法写回移动的ExpiresAt；170的残留proof却要求它恒等原capture expiry，下一次Prune遂撤销能力，后续dead-source门静默跳过。后续按准确Clock.Set generation的[公共最小修复](../../findings/remaining-retired-periodic-generation-172-20261019.md)处理。该定位不改变本批仅首tick的失败边界，也没有为了本样本改变全局时钟、数值或caster。

## 释放与固定证据

admission真实epoch10/v203、ownerAbsent→epoch11/v206、ownerPresent；最终Confirmed=true、epoch11/v208、OwnerPresent=false、LeaseUntilUtcMs0、Retained=true。真实账号、角色、装备、库存和进度保留；未fresh PG复查，没有新夹具或删除收尾。

派生为`work/tmp/remaining-frost-trap-172-derived.json`，包含原JSON完整SHA、独立opcode/出生optional mask/HP/result/Buff原hex、准确source key及HP闭合。Map170完整启动前缀至本角色退休为原行1–96、9619字节，SHA-256=`e5c782f17f78a5392062c598810de348ce45ed95903c7cb9cdcf7824530e0694`，副本`work/tmp/remaining-frost-trap-172-map-prefix.log`；173/174后来追加不在本报告范围。

[170部署](../deployments/remaining-professions-public-node170-20261019.md)与[162零伤害](remaining-frost-trap-retirement-162-20261019.md)分别留存。刷新/换源、owner离线或死亡、同号新incarnation、保护者分流、迟到观察以及整场景稳定性尚未通过本批验收。
