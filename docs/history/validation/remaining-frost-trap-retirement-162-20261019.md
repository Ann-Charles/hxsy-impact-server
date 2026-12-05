# 寒霜陷阱162：准确退休与状态有限通过，敌方伤害仍零

总负责人在node160/harness161以保留真实角色2971、左分支、单51904、单公共GM真实47941及约45秒观察执行162。没有51901前置或旧弹DOT混窗。原件为`work/logs/20261019/remaining-pistol-frost-trap-template-left-162/`。本报告只读已保存原生hex、输入、释放和固定Map前缀，未新增native、PG、构建或服务操作。

**本批只证明准确陷阱首次触发退休和有限Buff生命周期；敌方伤害没有通过。** exit0/Completed、Action、Buff及真实释放不能代替DOT效果。后续残留周期来源修复只在源码，不属于本批运行。

## 与152失败分列

| 批次 | 实际节点与原结果 | 释放 |
| --- | --- | --- |
| 152 | node150/harness151；51212连续28次聚合proof拒绝，敌方HP差0，陷阱直至父自然撤销才结束。静态核定为proof误读interaction5专用CombatClassification；旧聚合日志不能排除secondary缺口 | 2971 epoch9/v178，Confirmed=true、ownerAbsent |
| 162 | node160/harness161；同一真实模板资格通过，准确trap首次触发后只退休一次；51207/51208/120599真实登记和移除；敌方HP差仍0 | 2971 epoch10/v181，Confirmed=true、ownerAbsent |

[152准确缺项及原失败](../../findings/remaining-owned-trap-template-proof-152-20261019.md)与[160独立部署](../deployments/remaining-professions-public-node160-20261019.md)分别留存，不将162结果回填152或137。

## 原始身份、HP与退出

162原输入为07:07:06.1557386Z，C41097原hex=`89A0C0CA000000000000`；Accepted=true、Action1、Failures0、Cancellations0，观察44999ms。原target1请求保持target0，没有改成敌方施法或人为制造选中锚点。当前7001 mode4从trap真实位置直接选择合格敌方，不依赖51901选敌。

| 实际actor | 原S36124身份和初始状态 | 本窗原帧与结论 |
| --- | --- | --- |
| `C0000330` | Biology47941，XY(461.1875,653.375)，HP/MaxHP均1999999999，interaction5 | S53742 key6 +1仅将MaxHP改为2000000000；不是伤害。观察后CurrentHP仍1999999999，HP差0 |
| `C0000335` | Biology38088，同一实际XY，HP/MaxHP142118，interaction4，原owner2971 | S53742 key0 −142118使自身HP清零；07:07:11.101977Z收到S34024退出AOI。不能把该自退场HP称为敌方伤害 |

实际出生packet是91字节的当前spawn布局，HP/MaxHP在75/79，interaction在83；trap的optional owner在87为2971。它与敌方target不是同一个actor，未从模板或名字推造拥有关系。trap HP0帧为`EED1350300C00000DAD4FDFF`；退出帧为`E884350300C0`。

Map160实例`7e9cd1042484455789786cc73d10f73f`原stdout第80行明确记录：`owned trap retired actor=0xC0000335 incarnation=8e4a4e2d1db54eeabdf69d1e837862d5 source=51904 at=9.090`。这是与实际出生/HP0/remove相符的准确退休，不靠父时长或静默推断。没有在该相关窗口重现51212 proof拒绝；本报告没有扫描或宣称全Map稳定性。

## 状态和结果来源

原native frames共269条，独立数原opcode得到**S8941=0、S45144=0**。父技能receipt DamageResults0与整窗无结果一致；不能因出现子Buff升级为伤害通过。

| 状态 | 实际归属/source key | 本窗证据和边界 |
| --- | --- | --- |
| 51904 | 玩家2971 / 447 | 实际父Buff；首次原帧剩余297t，约30秒后独立自然移除；不是出生后精确30秒计时验收 |
| 51128 | 玩家2971 / 447 | 护盾Buff存在，首次597t；本批没有受击，不证明5%/次数或吸收量 |
| 51211、51954 | trap C0000335 / 456 | 真实出生根，原剩余−2；实际退休前已登记 |
| 51207、51208、120599 | 敌方C0000330 / 456 | 首次触发后各60t登记，约6秒后各自移除；只证明状态存在与有限退出，未测木桩的实际移动/控制、属性数值因果 |
| 51952 | trap C0000335 / 456 | 同次Once7004实际登记60t；不把该已退休trap上的marker当玩家恢复、反馈伤害或重复触发通过 |

trap首次出生到HP0约1.346秒；父51904仍独立保留到输入后约33秒才移除，明确分离命中退休与父源结束。角色整个观察窗无新攻击，dummy原HP从头至尾不减；末尾公共GM清理位于观察后，不计为本次战斗伤害。

## 剩余机制缺口与证据

当前完整图为1999 Spell51201命中后经1081/纯1092退休原trap，同时1082给敌方有限51208，后者拥有3001 `(-166,-166)`周期与一次7004 marker。162之后源码定位发现：Runtime.EmitPeriodic在caster被RemoveOwner后跳过，公共health及rebase/来源baseline/奖励/发布又要求live caster；因此有限DOT虽然保留Buff，却无法在原trap退休后结算。下一候选必须保留准确原caster/recipient实例和ownerlease、原source key及完整源属性快照，通过原公共HP/盾/分流/结果出口，不能改Caster或伪alive。该修复另以[残留周期来源实现记录](../../findings/remaining-retired-owned-periodic-source-162-20261019.md)说明，尚未编译/部署/实打，不回填本批零伤害。

实际admission为2971 epoch9→10，最终release Confirmed=true、AssetVersion181、OwnerPresent=false、LeaseUntilUtcMs0、Retained=true。账号、角色、库存和进度保留，无fresh PG复查或新夹具/删除收尾。

只读派生为`work/tmp/remaining-frost-trap-162-derived.json`，含全部原JSON SHA、逐opcode数、准确birth/HP/remove原hex和Buff帧。固定Map原行1–95、9501字节，前缀SHA-256=`8cd7f9e3b01f5fc4f83bb84f8fcd88669a37c4f03fb1e679cd8c5661da826279`，副本`work/tmp/remaining-frost-trap-162-map-prefix.log`。后续163及其他职业追加不在本报告范围。三队Boss、完整职业/专精/Road、源神贡献和整场景稳定性仍未由162验收。
