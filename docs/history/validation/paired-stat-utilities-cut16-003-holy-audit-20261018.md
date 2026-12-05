# 圣剑双人属性与来源退场独审：C16 stats003（2026-10-18）

本批 **通过限定的双人属性与正常来源退场验收**。真实持久圣剑2967向本人施放一次52608，剑盾2962在8m实际位置收到有效根52655/source527，本人S8825暴击907→1191、暴伤150→155；圣剑正常Close/Confirmed后，剑盾收到准确来源Remove并恢复完整基线帧。原Passed=true、EvidenceErrors=[]；审计未改写原结果。

原件：[本批目录](../../../work/logs/20261018/paired-utilities-stats-cut16-003/)、[完整证据](../../../work/logs/20261018/paired-utilities-stats-cut16-003/probe/2967/evidence.json)、[释放账](../../../work/logs/20261018/paired-utilities-stats-cut16-003/probe/2967/release.json)。独立解码及前后原件SHA见[派生JSON](../../../work/tmp/paired-stat-utilities-cut16-003-holy-audit-20261018.json)。本次仅新增本文和派生JSON，没有PG查询、构建、实测、启停服务或修改源码。

## 原生入场与单次施放

双方共 **678完整原帧**（圣剑424／剑盾254），独立frames.json与rich evidence帧完全相同，opcode均与原始首字一致。双方都有12767 ACK、map3的28745、12项顺序初始化回复及55735 ready。S4480原始学习向量依当前canonical技能身份唯一解析，并应用随后实际注册变更；输入前52608原生值88。完整初始化库存原帧保留；本审计未独立重编码每个DataItem。

| 门 | 原帧单调时间戳 | 实际记录 |
| --- | ---: | --- |
| C41097 Request | 817239735833 | 89A080CD000000000000，一次输入 |
| S40994 | 817240792439 | 52608，accepted=1，准备=0 |
| S16863 | 817240794478 | cast88／target2967／skill52608 |
| 完整观测结束 | 817269729083 | 3000ms，未中断 |

同一输入公共窗口完成时间817269933238，当前hit823ms/end1500ms/gate800ms，加1500ms观测余量。单次Accepted/action1，无拒绝、Failure、Cancellation、伤害结果或重试。PartyCast内action与总原帧有微小独立采样差，本表使用完整原帧时间。

有效根资格来自真实profile、Road、右专精60、完整装备/套装经过公共Rebuild/AttributeBuildPlan的来源：adventure-road/4096/40的 **51189 slot3 macro2210(52608,52655)** 编译到skill.effect-replacement.52608，无本输入Expert swap/Rebuild diagnostic。当前静态C_Enchant行与原件来源对应。不是对白名单新增Buff判成功；原生88只供注册/资格及根形状核对，不冒称Map权威FormulaKey或官服最终公式，既有历史来源标签未改名。

## 本人根、本人属性与正常来源退场

| 本人流 | 准确root/source | Add时间 | 广告剩余 |
| --- | --- | ---: | ---: |
| 剑盾2962 | 52655/527 | 817250864732 | 17999t |
| 圣剑2967 | 52655/527 | 817253869338 | 17996t |

输入前双方无52608/52655根；准确根均在本Request后新建。source527为不透明原生键，不能等同运行时GUID。圣剑另有52641/source527短效事件根，单独保留，未冒充属性根。

| S8825本人 | 基线 | 根后 | 正常来源退出后 |
| --- | --- | --- | --- |
| 剑盾2962 | 暴击907／暴伤150 | 暴击1191／暴伤155 | 暴击907／暴伤150 |
| 圣剑2967 | 暴击13145／暴伤150 | 暴击13789／暴伤155 | 本人流正常关闭，未声称退出后本人回落帧 |

S8825无actor字段，仅按各自observer本人流解码：wire+2 U32暴击、wire+22 float暴伤；完整56字节保留。剑盾基线817207212265、增强817250875161；圣剑基线817240777435、增强817253881099。退出标记 **817270121188** 后，剑盾在 **817270916247** 收到52655/source527 Remove，随后 **817270916400** 收到回落，完整56字节与基线逐字节相等。

这是normal caster Close→WaitReleased/HasConfirmedArchiveRelease→对侧来源移除及属性回落，**没有等待1800秒自然到期**，也没有使用随机伤害比推算增益。公共Confirmed检查要求真实cold/ReleaseOwner operation Confirmed与准确owner epoch；随后导出PG owner/profile/全部库存快照。本审计未重新访问PG，也不补造未单独导出的逐operation receipt。

## 材料与持久数据

无GM补物。唯一消耗为圣剑container0/slot0、**instance1119718／template15978，97→96**；另一同模板100堆未变，总数197→196。公共PlanByTemplate准确实例与实际S17962＋S52719绝对库存更新均在原帧，随后Confirmed库存逐实例对应；未以同模板任意实例代替。该实例未清空，双方ConsumedExactInstanceIds均空。

| 角色 | owner epoch | asset version | 释放后owner／lease | 容器／实例 |
| --- | --- | --- | --- | --- |
| 圣剑2967 | 21→22 | 234→238 | false／0 | 5／12 |
| 剑盾2962 | 43→44 | 345→348 | false／0 | 5／15 |

独立比较完整容器及每个完整实例记录：Final与Expected完全一致，初始全部实例保留，唯一变化为上述材料数量扣1，耐久无变化。双方完整profile逐字段与setup相同，包括85级、Road、左右专精60及经验/分支/配置、原有生命与业务字段；账号和角色继续保留。本stats批无在线GM HP、Boss出生或击杀。

## 固定日志、冻结构建与原件

实际C16 Map PID16564、instance fe789d09-b870-4d9d-bfae-5f17f51bf7a1。stdout固定字节 **[502721,509924)** 长7203，原片段与服务原日志对应字节完全相同，SHA-256 **F66E5B59FF3B66A1A76FF631375C71E94CFBBD9F41104C8C9BE4F28AA43DDAB9**；stderr固定[0,0)为空。scope [2962,2967,3221226339]无scoped fault。旅行原帧完整保留；quiet assembly前旧Boss可见性没有冒称本批召唤或战斗机制。Map片段确有双方52655/source527 Add与剑盾准确Remove。

最终absent routes与channel-closed observer异常原文保留：此为正常Close后的观测终结，未虚报为施放期断路。原complete、独立raw、release、rich evidence均齐全；所有evidence/healing错误数组为空。

冻结harness026 build日志21.10秒、0警告0错误；Tests SHA **D303D3C976BDD146C1AF049AE51D930A7CC2D74CB747F6E853EFA6D05E1F5F3F**。Core **1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718**、Game **13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A**、Map **2C1A324C50FA0B994739A4CB9BC652AE9F3568FCD3EEEDCFF81A80D44637C6ED** 与run/checkpoint/冻结DLL一致。checkpoint源码逐项SHA匹配；前后 **48个原件与构建/源码pin** 长度及SHA完全不变，固定Map字节另行前后复读一致。底层Map可继续追加，后续批次未计入此固定片段。

保存的批后快照显示五服务Ready/authenticated、47项依赖hash相符、6545–6548监听，Gateway PID41008。该结论限保存时刻，不代表持续可用性；本审计未重新执行健康探针。

## 验收边界

仅接受圣剑2967＋剑盾2962本次真实双人中心属性、准确来源及正常来源退场。未宣布全部技能/左右专精/Road节点、范围边缘、1800秒自然期限、GUI、官方最终数值公式、盾15%独立吸收率、多Boss获胜或十角色稳定性通过。

Staff stats002通过部分复用原记录；stats001旧根资格失败、stats002圣剑富元数据序列化失败及缺失原件保持原样。本批是新的完整Holy补跑，不能回填旧批次。
