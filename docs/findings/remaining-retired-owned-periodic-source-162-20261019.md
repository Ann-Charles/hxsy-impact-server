# 已退休owned来源的有限残留周期：162零伤害后的公共候选

162在node160/harness161已证明准确trap退休和敌方51208状态存在，但敌方HP差0、原S8941/S45144均0，原记录见[独立有限报告](../history/validation/remaining-frost-trap-retirement-162-20261019.md)。本批只完成公共源码及静态核对，没有构建、native、PG或服务操作；拟供后续节点统一编译，不能回填162。

## 资格与快照

只在原完整提案内出现真实、已资格的owned-trap1092退休，且同一提案实际Added/Refreshed有限敌方recipient instance时预备来源能力。收件program必须完整kind2、非event投影，负向普通PeriodicHealth阶段，无依赖死caster实时状态的Conditions/ActorConditions、PeriodicCommands或End，无目标最大HP成本或caster恢复。原Once/Start（包括51208的7004）照原提案只执行一次，不删掉它们来声称纯health整图。

新增`SharedSceneRetiredOwnedPeriodics`只在预备阶段读取数据；原完整效果/HP提案实际提交后，才于原RetireOwnedSummon之前登记能力。拒绝或abort不登记。每项保留准确Runtime、原trap incarnation、recipient GUID/AppliedAt/expiry/level/stack/完整定义来源、原owner lease、原native source key、完整不可变属性frame与CapturedAt。没有伪造actor、owner、alive或替换Caster；没有按51904、51208或模板ID成功例外。

源属性在原退休切点冻结，是明确本地候选策略。计算继续用完整frame的Core/Modifiers/Conditional与原CapturedAt验证原ValidFrom/ValidUntil，不抹掉快照期限；target等级、HP、当前属性/防御、护盾、免死与分流使用本tick真实状态。rank和3001参数由原真实recipient instance和已编译program保留，不填样本金额。现有随机和rebase固定结果语义保持，不在重试重新抽样。

普通来源仍沿原alive门。只有上述登记能力可在源死亡/移除后发原周期健康action；只投影这一完整周期阶段，不执行死源新的Once、条件或子图。准确instance刷新、移除、owner死亡/退出/换代会使旧能力失效；普通clock的迟到最终部分period仍只按原调度结算一次，不提前丢尾tick、不补多次追赶。能力有64/4096预算，沿场景自然清理，不新增持久真值。

## 原预约、HP与发布出口

typed残留action的预约参与者为真实target与原player lease；移除的trap仅作不可变来源，不补假runtime owner。普通actions、outcomes和未知caster资格不放宽。Domain ResolveHealthChange、目标盾/免死/分流及原joint-health提交保持；incoming attacker仍为原trap，internal typed credit只让原owner获得准确奖励/归属。源消失后不再以同号actor补实时通道；威胁采用准确原owner lease是本地归属策略，wire仍保留原trap source。

原`spellBuffSourceKeys`本来按exact incarnation保留至scene销毁；新proof仍显式固定原key并校验，不在tick时重分配。公共S45144/HP只由真实已提交结果产生；SummonOwner保持原lease，runtime/frame proof均internal/JsonIgnore。

发布侧只保留本观察者实际收到出生、在真实remove时已知该incarnation、且具有已提交残留能力的source历史。不生成假出生、不要求已退休actor继续AOI存在。原结果cursor/历史丢失、准确目标初始化/当前或terminal资格及源/目标身份门继续有效；最后有效recipient退出且现有journal已消费后清理历史。迟到观察者不会获得已跳过的结果。

## 文件与未验

必要14个功能区及SHA见`work/tmp/remaining-retired-owned-periodic-162-public-files.json`和`remaining-retired-owned-periodic-162-source-stable.json`。包括两个新增partial，以及Runtime periodic/typed participant、Program internal proof、WorldEffects原提交登记、PeriodicHealth/source baseline/rebase、Map/持久preflight、自然Owner清理、incoming credit、effect journal与准确已出生历史发布。没有改inventory的owned End时序文件或生产数值。

本批仅UTF8、冲突、diff及调用链静态核对；未完成本次额外交叉review，未编译、部署或实跑。下一真实批须核退休后的每个实际51208结果、原trap source/native key、逐帧敌HP闭合、原父/recipient结束、无重复HP/盾或错误归属；刷新、owner退出、死亡、源替换、迟到观察、同号不同incarnation、实际保护者分流和背景稳定性仍需按范围验证。没有因候选接线把162的零伤害升级为通过。
