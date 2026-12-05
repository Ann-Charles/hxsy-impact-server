# 双枪真实原生005/007逐来源复核

2026-10-19只读复核 `work/logs/20261019/remaining-dual-pistol-left-005/` 与 `remaining-dual-pistol-right-007/`。两批是根代理执行的真实角色2971、node009/harness010；本复核没有新增输入、写PG、夹具、启停或构建。左9输入、右8输入及原 `matrix/receipts/frames` 均保留。完整逐技能/逐目标统计和Map原拒绝摘录写在 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/dual-pistol-native-audit-005-007.json`。

| 原批次/技能 | 准确原生事实 | 裁定边界 |
| --- | --- | --- |
| 左51902 | S8941 value0、flags0x8，目标无HP | 明确Miss；已消费51261，scope已撤；没有本次命中wrapper，不归纯effect-only或正伤。 |
| 左51909 | 7条本体伤害合计51440；目标C000034E HP为−22044/−14696/−14700，合计−51440 | 自中心targetMode1输入已造成准确敌方本体伤害。原TargetHpDelta=+3522是自己2971的2025+1497治疗，不能当本技伤害或回血依据。 |
| 左52822 | 本体49710，准确linked52863为10266+11512+10714=32492；目标HP−82202 | 父/子伤害分别成立并可闭合，不把子伤冒充本体，也不把已闭合项泛称未知混伤。 |
| 左51904/51905 | 实生38088/C000034F、38188/C0000350，位置与目标相同；自体根51904/05及trap生根51211/13、51954已发布 | 生成和来源成立，伤害子链明确失败，详见下文。51905窗中C000034F的−142118是旧trap替换清理，不是木桩伤害。 |
| 左51908 | 自身准确主武增强51955，剩余17999t | 是属性/队伍增益；没有HP正常，不能按Recovery布尔值宣称治疗。实际属性、受益队员及耗材消费须另核。 |
| 左51906 | 本体8/目标HP−8，无准确51906活Buff、AI重定向或到期撤销证据 | 魅惑完整效果未成立。应对当前可控且等级合格的真实非Boss AI目标观察持有、改目标和释放，不能用直接小伤害替代。 |
| 右51902 | 本体41592，目标C0000352 HP−41592 | 明确本体伤害；本次载弹51259产生51271/1t并撤销，准确恢复数值还须按自己的来源解释。 |
| 右52828 | 本体52033；玩家51273两次DOT各5048；黑炎trap C0000354的效果51202一跳6291；目标HP−68420 | 52033+10096+6291精确闭合；trap的S45144在原frames存在，却不在只筛玩家来源的Receipt.EffectResults。旧trap C0000353的−142118另计。 |
| 右51910 | 实际原生正值登记88，但输入planner拒绝`52883$1$1`而未发送 | 保留未执行/不支持输入，不能缩小requested覆盖。服务端也拒第三段1，必须公共能力修复后再实打。 |

## 陷阱来源门的实际失败

node009 Map stdout为 `work/logs/20261019/services/map/5a6d32b285134c289b940dc85769bf5c/stdout.log`。左批10:20重复出现：

```text
local area-child-rejected: effect=51212 ... reason=triggered-spell-source-modifiers-unqualified/skill51201: effect51954: source-spell-modifier-consumer-unavailable
local area-child-rejected: effect=51214 ... reason=triggered-spell-source-modifiers-unqualified/skill51202: effect51954: source-spell-modifier-consumer-unavailable
```

不是缺少父技原生输入或召唤位置：当前2077根已经按公式选择真实38088/38188，出生来源与周期生产也已执行。51954包含3109条件、2215两组附加和2208范围修饰；`DecodeCondition/TryMapStackCondition`已有3109，但 `CurrentSkillEffectCatalog`中性资格只列3101/02/03/04/05/07，Condition辅助门仅检查ActorConditions，未证明普通typed Conditions。下一修复应按实际编译条件的完整参数/subject证明公式中性并保留runtime owner，不能删除51954或按效果ID放行。此处仅定位，server冻结期间未实施。

右批换分支后，原生51202实际周期结果已经出现，应按自己的真实来源与批次记录，不用左失败抹掉右有效结果，也不能由右成功反向覆盖左51954缺口。

011发布后的下一源码节点已按完整typed条件证明补门：只有当前macro经 `TryMapStackCondition`成功映射，且完整predicate确实存在于compiled.Conditions，才证明该槽不生产技能等级/时长。SubjectOwner、SubjectCaster、ByType、存在/不存在和层数条件均保留执行；没有给51954例外或扩大未知bit。该后续单文件轻量复用/diff通过，未独立构建/实打，左批原失败不改写。

## 魔弹scope观察与不足

左批S49261原生序列与实际消费头为51260、51261、51258、51259、51259一致；载弹carrier每次有准确Add/Remove，没有在本窗末留下活carrier。部分装填保持既有进度，满匣消费后计时重新开始，原帧保存实际计时值而非测试代码填充。Miss仍在OnCast候选时点消费，命中wrapper没有因Miss被强发。

51260本次目标51272、51258本次自身51270等子效果实际存在，Timed子源在cast carrier撤销后独立继续，不能因此判scope泄漏。51259的当前恢复根原duration1t/period10t保持各自数值，不根据文字制造完整1秒tick。右批能看到51271 Add/Remove；HP的治疗来源仍应逐项核对。

这些原生记录只支持实际所见scope生命周期和子图；没有覆盖51256/51257的有效消费、全部随机分布、取消/死亡/离场等异常边界，也没有证明所有属性公式或图形UI。六族完整当前图与待测消费者见[资源矩阵](remaining-resource-native-matrix-20261019.md)。
