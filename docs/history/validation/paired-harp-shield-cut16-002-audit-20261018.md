# 小竖琴左盾双人专项独审：C16 shield002（2026-10-18）

本批 **通过所限定的真实双人盾根／受击／自然到期／到期后新受击门**，原Passed=true与EvidenceErrors=[]保持原样。实际左专精授予51709后只施放一次，双方收到51709/source555；盾内1969与到期后新输入1677均有准确本人HP等值。该结果不包含15%独立吸收系数。

只读原件：[本批目录](../../../work/logs/20261018/paired-utilities-harp-shield-cut16-002/)、[完整evidence](../../../work/logs/20261018/paired-utilities-harp-shield-cut16-002/probe/2963/evidence.json)、[release](../../../work/logs/20261018/paired-utilities-harp-shield-cut16-002/probe/2963/release.json)。独立解码及前后SHA见[派生JSON](../../../work/tmp/paired-harp-shield-cut16-002-audit-20261018.json)。仅新增本文和派生JSON，无PG访问、运行操作、构建或源码修改。

## 原生选择、完整grant与单次施放

共 **1544完整原帧**（竖琴791／剑盾753），独立frames/receipts与rich evidence逐项相同；双方有map3 ACK、12项顺序初始化回复及ready。初始S4480学习向量按当前canonical技能身份唯一解码，再依真实S26144/S49406/S41655/S61419重放注册状态。

竖琴先有本人S57191 key1049=1，于 **826066611957** 收到key1049=0。随后 **826066622251** 的S41655真实注册51709/raw85，再由完整值表更新为输入前88；不是手写partyLearned或伪造临时资格。C64683选择由既有SelectWhipExpert入口发出；原件保存接收端状态证据，没有独立的该出包发送时间戳。

当前C_WeaponExpert key15/class128/branch0第一来源50838$99，50838 slot1为 **macro2301(51709)**。完整左路还包含50841/2304替换51703→52832、51706→52833；全grant集合为[51709,52832,52833]，实际输入前均正值88，旧右grant51710/51711与被替换基础51703/51706均不在实际集合。公共来源编译与Game真实注册发布、Map相同registeredSkills资格链一致；Kind18本身不是特殊成功例外。51709有效根保持51709，无本输入Expert swap／2210根替换／临时Book资格或Rebuild诊断。

| 门 | 完整原帧时间戳 | 实际内容 |
| --- | ---: | --- |
| 单次Request | 826139581506 | C41097，89A0FDC9000000000000 |
| S40994 | 826139877942 | skill51709／accepted1 |
| S16863 | 826139884237 | cast114／target2963／skill51709 |
| 完整观察结束 | 826168587495 | 2901ms，未中断 |

同一输入公共窗口完整完成826168953771，当前hit659ms/end1401ms/gate800ms，加1500ms观察余量。Accepted/action1/no failure/no cancellation/no重试；没有伤害技能结果。receipt的TargetHpDelta−3838属于当时竖琴本人遭Boss58046伤害，不能算盾吸收量。

## E点、旧Boss隔离与实际敌对来源

E **(363.107,307.633)** 当前碰撞资格和本人65238 ACK通过；剑盾集合点(365.107,307.633)，新Boss出生后分别移动到(367.107,307.633)/(368.107,307.633)。只证明实际端点。

quiet时间826087925190、frame index999。双方旅行期确曾见旧D Boss3221226352，分别有实际Remove，quiet时当前Boss视野均空。之后唯一新Boss为自然61103 **3221226357**（双流原生出生、HP/Max13643906），未覆盖AI/等级/HP、删除或操控旧Boss。附近原生40001/40005普通怪可见，但隔离窗口全部敌对S219/S8941来源都是当前3221226357，foreign-source数组与scoped fault均空。

剑盾先完成一次真实ordinary pull，30700正伤害／准确完成cut，无Miss重试；随后停止普通输入。该伤害仅建立仇恨，无Boss胜利。

## 准确root、自然期限与等值受击

当前C_Spell根期限60t，C_Enchant shield command2069(99999,15)。实际双方准确根：

| 本人流 | Add | 广告剩余 | Remove | Add→Remove |
| --- | ---: | ---: | ---: | ---: |
| 竖琴2963 | 826147977576 | 59t | 826208218777 | 6.0241201s |
| 剑盾2962 | 826146995389 | 59t | 826207265450 | 6.0270061s |

均为 **51709/source555**，无重复root Add或第二次施放。Remove仍在原输入观察phase，双方当时活着且source未退场；第一normal-release帧826277667549，晚于到期后验收cut。Map保存片段准确记同根Combat Add/Remove及随后DeferredRefresh，并非用短红音符根或来源正常退出冒充盾到期。

当前原期限6秒与接收端约6.024/6.027秒相符；59t是发布时剩余广告，不是新的完整技能期限。没有导出权威模拟AppliedAt/ExpiresAt，故**不声称精确6.000秒**。

| 验收事件 | 新Started | 完成cut | 本人HP |
| --- | ---: | ---: | --- |
| 盾内 | 826182179852 | 826187199037，1969 | 826187186710，−1969 |
| 真正到期后新输入 | 826262607422 | 826272660293，1677 | 826272645259，−1677 |

均为Boss3221226357→剑盾2962，普通animation由真实Started→FFFF，非Miss/治疗，附近仅一条准确本人HP。另有Started826202255009发生在Remove前，cut826212309515/HP−1677发生在Remove后；该跨边界cut **未被用作“到期后新输入”**，独审亦单列排除。

本次仅证明实际盾根、真实受击和期限；原生Started展示值与最终cut并非可直接相除的隔离前后输入，未用随机伤害比推算15%，未验收99999剩余次数或官服公式。

## 全库存、经验与保留左配置

无材料扣除、GM补物、新奖励或磨损。双方完整容器/完整实例记录与原setup、Expected、Final逐项相同：竖琴5容器13实例，剑盾5容器15实例。Harp001新增的 **instance1182028/template11029×1** 继续保留；不是重新放行任意新库存。

竖琴全局经验7960不变，左右专精均60，左经验0／右经验7960、两侧allocation完整保持。原右1经合法选择为左0，最终PG仍左0，SelectedExpertBranchesMatched=true，ChangeReadyUtcMs按真实选择更新；未发战斗中不合格恢复请求。Road原集合不变，剑盾专家/经验同样完整保持。左路重新编译使竖琴MaxHp51690→57893、相应派生缓存变化，单列为实际配置变化，不冒充数据丢失。该最终左配置不回写早前A005右配置证据。

正常Close+WaitReleased/HasConfirmedArchiveRelease随后PG账：

| 角色 | epoch | asset version | owner／lease |
| --- | --- | --- | --- |
| 竖琴2963 | 42→43 | 282→288 | false／0 |
| 剑盾2962 | 45→46 | 351→354 | false／0 |

原公共Confirmed检查要求真实cold/ReleaseOwner操作Confirmed与准确epoch；本审计只核原运行成功及导出快照，没有新查询PG，也没有补造单独未导出的operation receipt。

预生只对竖琴合法heal一次：40448+17445=57893。其完整本人HP可闭账 **40448+17445−3838−4906=49149**，与PG相等。剑盾原本人三条HP可算 **66331−1969−1677−1677=61008**，最终PG **59331**，尚差 **−1677**；最后normal-release期间确有新Started826287737525，但没有对应完成cut/HP原帧，不能把差额强配该输入或宣称全退出期HP闭账。此保留观测边界不改变上述两次实际等值case，角色与实际保存HP不回填。

## 固定原件与批后边界

Map PID16564／instance fe789d09-b870-4d9d-bfae-5f17f51bf7a1，stdout固定 **[696724,747816)** 共51092字节，保存片段与实际日志对应字节前后相同，SHA256 **FE714C4D7279DE5505EFAED4AF764DFBF88A012F6F2A9DAFEF74D69CD36947B5**；stderr固定[0,0)空。scope [2962,2963,3221226352,3221226357]无scoped fault。正常Close后的absent routes/channel-closed observer终结原文保留，不误当施放期断路。

冻结027 build21.21秒、0警告0错误，Tests SHA **D3EA3B4188A10A152DC85462C82A1DCEF378BE0B7C03DC3BC2A11CB7F6D5E1F3**。Core/Game/Map冻结DLL与run/checkpoint同一C16 pin；相关Paired源码pin相符。前后 **40个原件与pin** 长度/SHA完全不变，固定日志切片另行前后复读。

保存的批后快照五服务Ready/authenticated，47项依赖hash相符、6545–6548监听（Gateway41008）。只限该保存时刻，不代表持续可用性，审计没有运行新健康探针。

未据此宣布15%独立数值、完整技能/左右专精/Road节点、GUI、Boss获胜或十角色稳定性。先前Harp001整批失败及51709未发送记录完整保留，本批是合法左配置下的新独立专项。
