# 三阵 CUT9-002 核心生命周期独立原件审计

真实剑盾2962与小竖琴2963沿已发布CUT9生产、root冻结wire005执行，7个实际输入全部接纳、各有一个原生动作、0拒绝／0取消。此次完成五次阵法扣物、同源阵法互斥／普通族共存、真实恢复后的MaxHP下降夹限、范围外替换、重返和正常源退出的**core范围**。不宣称event4受击易伤、隔离攻防系数、缺物拒绝、原生组队UI或Boss通过；[001观察窗失败](granted-formations-cut9-001-healing-window-diagnosis-20261018.md)和迟到原帧保持原样，不回填。

## 原件与方法

目录为`work/logs/20261018/granted-formations-cut9-002/`；另读同前缀console及3份post，共14份原件，928条接收帧。审计独立重解S17501／S28356、S8825、S53742、S219、S16863、S65238和两种库存更新包，按双方各自的本人观察流核状态，不把同一变更的两方视图重复累计。未build、live、部署或查询业务库。

派生结果及完整14份SHA为`work/exports/20261018/granted-formations-cut9-002-independent-audit.json`，SHA256 `ad83546cdf20149a48a68fc782d26d8113b1fce5f4f82331b3ec04dbbb6f1fc4`；只读脚本为`work/tmp/granted-formations-cut9-002-independent-audit.py`。原件前后SHA与长度一致。Map捕获段原`Start=846662/Length=8358`，实际SHA与`map-capture.json`完全相等，不能据该有界片段宣称全图／整个Map生命周期无故障。

## 五次付费阵法与保留库存

实际输入顺序为52357→51410→52358→51703→52359→52357→52359；只有五次52357/58/59是本专项号角付费阵法，不能把51410或治疗算成另外两次扣物。

起始角色已有11110号角共193：bag slot0原instance1119703有93，slot1原instance1119704有100。缺物步骤明确`not-run-existing-real-stock`，补物步骤`no-grant-needed`，实际GrantedShortfall=0、Granted=0；没有临时清除旧库存、故意耗尽或猜测grant2。

| 真实阵法输入 | 库存总量变化 | slot0实际数量变化 | 原生库存证据 |
| --- | --- | --- | --- |
| 首52357 | 193→192 | 93→92 | S17962槽更新＋S52719绝对数量92 |
| 52358 | 192→191 | 92→91 | 同两出口，数量91 |
| 首52359 | 191→190 | 91→90 | 同两出口，数量90 |
| 范围外再52357 | 190→189 | 90→89 | 同两出口，数量89 |
| 重返再52359 | 189→188 | 89→88 | 同两出口，数量88 |

独立重解实际S17962的kind/group/slot、template11110、数量，及S52719的kind/slot/raw数量；每个ExpectedNative都在双方其中准确施法者2962的原frames和原stock.Native中出现，不能只信Matched布尔值。原生包没有instance1119703的独立持久ID字段；同一保留实例的93→88由原始前后实例快照与释放后PG库存绑定，slot1的100未变。`persistent-after`记录准确Confirmed后Expected=ActualAfterConfirmed=188、StockMatched=true，不能把这批写成缺物拒绝验收。

## 双方own根互斥、普通族共存

五个阵法cast的准确self根和受益者根都使用本批opaque sourceKey511。原生根ID分别为锋矢120864、重门120865、疾蛇120866，显示TTL约17996–17999t；这是原生剩余期限，不是完整服务端instance GUID。每次变化按本人流重放S17501/S28356后，任何时刻每人最多一个该族根；旧根Remove后再有新根Add。不能把sourceKey511升级成跨代固定GUID，也不因双方同key伪造未导出的incarnation。

| 输入 | 2962本人根 | 2963本人根 | 已核结果 |
| --- | --- | --- | --- |
| 首52357 | 120864/source511 | 120864/source511 | 两方实际添加 |
| 52358 | 移除120864→添加120865 | 移除120864→添加120865 | 两方互斥，普通族仍存 |
| 首52359 | 移除120865→添加120866 | 移除120865→添加120866 | 两方互斥，并见真实HP夹限 |
| 范围外再52357 | 移除120866→添加120864 | 移除旧120866，无新阵 | 不把远处旧受益者遗留或误发新根 |
| 重返再52359 | 移除120864→添加120866 | 重新添加120866 | 真实回到4m后重新受益 |

普通51410插在首锋矢与重门之间，2962／2963都有51410/source511，2962还实际有51443来源者盾；添加普通族没有移除已有锋矢，重门替换锋矢也没有移除当时仍活的普通51410。其原生TTL约8s，后续在治疗观察期间自然Remove，不能把该自然有限期限误作被阵法族替换；本次未以2075受击检验转伤比例，不借“共存”宣布转伤／来源者盾的数值验收。

## 一次51703的完整观察与真实夹限

当前实际registered88、appearance模型g、动作2073；公共Catalog完整时序为prep2000ms、last hit564ms、end1667ms、独立gate700ms，加显式本地出口余量1500ms，得到本次5167ms观察窗。Motion SHA `48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`，KFM SHA `7fb01ddb7648256c24998cf973bc99d2a9650e67dacee0f2fa3390b4678fab90`。这些是观察计划和当前来源，不冒称精确官服读条／伤害公式。

重门之前小琴HP=MaxHP51690；实际重门S8825将MaxHP增加至57893，HP仍51690，没有把提高上限当治疗。此时只发一次51703，请求At `673899865631`；本人完整39字节S16863于At `673920335129`到达（约2046.9498ms），cast88、target2963、skill51703。它没有独立source字段，不能重解成额外来源证明。

本人S53742在At `673925357097`实际+6203（约2549.1466ms），hex `EED1930B000000003B180000`；143 ticks即0.0143ms后有S219 `DB0000000000930B00003B1800000082FFFF0000`，source0、target2963、amount6203、flags8200、animationFFFF。双方都在本次5167ms窗口内，After为57893/57893，确实已高于旧Max51690。不是只看到Buff／Accepted，也没有重试未决结果、GM HP、宠物或伤害造空间。

`ResultFrames/EffectResults`为空、`ExactWireSkillSourceQualified=false`保留；本范围状态是`native-action-plus-positive-own-HP-with-anonymous-heal-source-boundary`。自指51703动作与正HP、匿名恢复配对证明本专项所需真实恢复，但不能唯一归属每一笔HP到51703、隔离治疗系数、其他被动恢复贡献或官服公式。

随后真实发52359蛇阵，2963的120865/source511实际Remove，并收到S8825 MaxHP51690与准确S53742 `-6203`（At `673960466198`，hex `EED1930B00000000C5E7FFFF`），After=51690/51690，等于`min(57893,51690)`。这是本轮蛇阵实际替换之后的夹限，区别于001尚未发蛇阵就进入finally的退出夹限。实测上限比57893/51690约1.120003869，受已有聚合来源影响，不由此强推隔离15%公式通过。

## 范围外替换、回到范围与正常Close

2962固定在`(511.0625,651.875)`；2963本人S65238先到`(527.0625,651.875)`，真实相距16m，大于当前R10。移出后快照旧蛇根仍活、此前没有准确Remove。等待真实52357原生CD后才新发该阵，At `674228573785`，受益者旧120866/source511于 `674236350694`实际Remove，晚于输入777.6909ms。该次准确观察窗内2963没有任何新阵根S17501，施法者则有新的120864；此处确实是后续换阵清旧范围外受益者，不能说成移动瞬间自动清除。

2963随后本人S65238确认回到`(515.0625,651.875)`，距施法者4m；再发52359并实际让双方重新得到120866/source511。之后源2962按正常Close，At `674376714063`；仍在线的2963于 `674381836932`收到准确该根S28356，差512.2869ms。此前原生TTL仍约17998t，远未自然到期；该证据来自真实源退出和受益者本人流，不是管理员删除、伪造owner清理或将TTL倒计时当实际Remove。

## 释放、健康和剩余范围

`release.Confirmed=true`，PrimaryFailure/CleanupFailure均null。2962 epoch21/v252、2963 epoch21/v216，两人OwnerPresent=false、LeaseUntilUtcMs=0；原库存、角色与业务数据保留。post五个原CUT9实例认证Ready，runtime/health/当时build主hash一致、47依赖全部Match、四个6545–6548端口由Gateway43264监听，UnresolvedOperations全0。ArchivePending1如实保留，不能把它当业务未决或把健康当玩法验收。

本批`complete.Passed=true/CoreFormationsOnly=true`，SuccessfulPaidFormationCasts5、FinalExpectedHorns188、ActualMissingItemTest=false。已证范围如上；event4受击易伤、隔离攻防／恢复公式、缺物失败、原生UI／外观、Boss胜利和反复战斗稳定性仍分别未验收。001原失败、当前源码修复、002实际通过及生产运行边界保持分开。

| 关键原件 | SHA256 |
| --- | --- |
| frames.json | c6fd1de7d228c1feda18424f1a07aa0539b7661cc3f783e7e2ee887fd8ff4104 |
| stock-ledger.json | 416dee0be7ff425118169e963846ee309ffeaf7d3d09c4f49003443fdcae28a2 |
| map-observed.log | 96a10993950ed233ed6ae26f89f8896fb3c440a4a6a2d3a4f182c3d9f7814590 |
| release.json | 630e2335b8a0fc5b3f240534f908b06a31f86c6493e9974ecaa6f94ff57a389d |
| complete.json | d66df4a044aa96accb6233363107fd6529aabe133f1d2c5d537392c509b829c2 |
