# 玩家顶层治疗与准确友方目标公共入口

2026-10-18，属于[十职业、源神与Boss集中任务](../../validation/ten-profession-eidolon-boss-20261018.md)。本页是实现与候选算法记录；实际原生接纳、HP、队伍、部署及实机表现由集中记录逐项裁定。

## 故障与当前依据

当前 `C_Spell` 中小竖琴51703、51705、51707及专精52832使用target4、shape0、element7，但Map原顶层target4入口只接受可攻击生物，因而真实自身或队友均不能通过。51706、51709、52833是target3的element7；旧自施入口只施加Enchant根，遗漏C_Spell顶层恢复系数，51706/51707等无宏根尤其不能通过“收到Buff/起手”证明治疗。

来源是规范只读库 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、本轮真实setup的PackageIndex SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。初稿误记的旧同game索引 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`留此追溯，不作为本轮运行资料身份。当前C_Spell V.16/87列 SHA-256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。字段字典及已有当前消费者映射确认原55元素、原56攻击系数、原59公式系数和已登记公式引用；这些C表原值不冒充准确S端定义。

当前51703/52832原系数40/40，51706/52833为15/15，51707/51709为30/30；51705两系数为空，只有真实周期恢复根。没有按这些技能ID添加入口或固定治疗值。

## 公共执行

完整type2/18、target4、shape0、element7定义走准确友方玩家效果入口。Map仍完整核真实登记、装备、公式、专业变量、动作、CD和费用，目标必须是准确同场景玩家代次，且属于同一真实队伍或自己；客户端ActorId与距离不会自行建立友方。必须发送实际自身/队友ActorId，不把0或Boss目标自动替换成自己。死亡、退休、换代、队外及越距均明确拒绝。

同一个公共计划保留真实目标ActorId用于原生起手；接受预约加入该准确目标，不能只预约施法者。效果切点重新按真实队伍、存活、代次与距离选择；target3沿原队伍范围选择器，并在选择和提交间持同一成员准入。跟进的HOT沿原定时效果来源，不能把重连角色当原施法者。

`PlayerSkillExecutionAdapter.Recovery` 把有正顶层系数的element7定义转成带实际技能身份的恢复动作；不创造Buff或静态效果记录。正式主根、周期恢复、2069盾与顶层恢复均封入同一detached runtime proposal，通过同一场景HP准备、权威提交、实际夹限和治疗事件出口。source和recipient的恢复倍率读取同一提案阶段属性；先安装maxHP变化再夹限恢复。顶层恢复不消耗盾，正式盾仍按自己的根/lifetime生效。

顶层公式采用已注册主技能的当前B2公式系数项与正攻击系数项，再复用现有正恢复路径的治疗量/被治疗量修正。它与Enchant周期B5引用保持区别，顶层恢复不套DOT组17或敌方防御/闪躲/伤害倍率。正恢复不产生攻击Fury事件。当前直接治疗浮动、暴击与官服精确阶段尚未证明，该固定正系数合成是明确本地候选，不升级字段语义或官方算法状态。

满血夹限0仍是合法施法，冷却和音律只按一次普通接纳处理；不能为“证明回血”制造缺血。后续使用真实Boss/普通攻击造成实际缺血，再观测自身/队友实际HP变化、S53742/S219与正式根图。协议表现与实际HP必须分别记录。

## 验证边界

本批生产Map增量编译0警告/0错误；13个修改文件reuse及限定diff检查通过。没有创建/运行夹具、写持久数据或自行启停五服务。现代Map入口已接，旧兼容ZoneSession的target4友方分发未据此宣称支持；它不作为现代五服务回退。

待集中真实账号验证：51703自身/同队、51705真实叠层HOT/到期、51706队伍范围、51707空宏根顶层恢复、51709同时实际治疗和盾、专精替换与撤销；同时覆盖满血0、队外/怪物、死亡/退休、越距、目标换代、施法中离队、无资料根拒绝及正常断线保留。只见起手、Buff或编译不算HP验收。

## 真实小竖琴/法书批次001后的修复

原证据保留在 `work/logs/20261018/six-harp-right60-001/`。角色2963以本人0xB93请求51703/51706时，原Timing报低层资格拒绝；当前规范原值分别为bit41、准备20/30十分秒、准备动作381与施法动作2073/2074。补 `HasOrdinaryPreparation` 完整数据形状与当前模型动作资格，沿同一个Preparation、原生准备通知、pending推进与延迟命中生效。普通读条不再被误归为只允许圣剑/手里剑的职业准备；动作缺失、准备参数异常、多个准备owner冲突仍明确拒绝。时间缩减、移动打断和图形读条仍需当前实际验证。

法书实测另报 `periodic-health-source-snapshot-changed`：上批正恢复已采用同一提案的source/recipient预览属性，提交前却与底层factory快照引用比较。现在分别保存公式使用的 `SourceAttributes`/`TargetAttributes` 和实际 `SourceBaseline`/`TargetBaseline`；precommit校验两个底层owner代次及快照，提案自身的runtime revision/已知状态/控制和保留条件仍照常验证。预览只属于该不可变提案，不把预览对象冒充已发布底层快照；延迟恢复rebase重取两方底层fence和对应预览，保留已抽取的恢复量，不重复RNG或重复恢复。

本批Map隔离增量构建0警告/0错误、相关reuse通过。琴51705/51707接纳后被源revision取消的独立问题由同轮公共caster计划修复处理，原接纳和取消证据仍保留；本页不把该修复、GM制造缺血窗口或编译结果作为自然受伤治疗通过。

## 左60替换的真实预备门修复

`work/logs/20261018/six-harp-left60-road1-001/`的真实9输入中，52832/52833仍被Timing同一低层总门拒绝；其它7条接纳。26节点已由root真实native reset/learn并核持久一致；release-2963.json保留Confirmed、epoch5/version59、OwnerPresent=false。该完成记录是诊断批次完成，不是两条恢复或完整道路效果已验收。

本轮逐列核当前原行：基础51703/51706 flags为bit41，warning20/30tenths；左替换52832/52833 flags仅bit37+5，warning10/15tenths。四条准备动作均381、执行2073/2074、selector6、element7、正式根与音律资源形状一致。原5/6均空；已确认的原35 required_form_mask=0、原36 required_cast_item_id为空，所以这次不是有未知费用而被拒绝，而是原37有正准备时长、替换记录不携bit41。

公共`PlayerSkillPreparationPolicy`现在资格化两类普通读条：kind2/18，当前正warning与真实prepare动作，以及bit41或精确仅37+5的隐藏替换形状。bit37自身仍只是隐藏/替换登记标志，不解释成读条位；不是所有bit37都可读条。held bit34、selector8/34继续交各自唯一资源/蓄力owner，不同时安装普通Preparation。Timing的低层准入与`TryCreatePreparation`共用该形状，再核当前角色KFM有实际动作；Map沿原`HasOrdinaryPreparation`安装真实原生准备通知、pending及延迟命中，没有按技能ID放行。

原5/6的未知非零、未资格form/item、资源变量、动作缺失、非法准备时长、未知额外flags及主/副武资格仍照常拒绝。10/15tenths直接来自当前替换原值，没有额外再乘50%、从文字反推或回退到基础技能时长。当前精确读条效率、移动取消、自然缺血的自身/队友真实恢复仍待root第三cut后的定向复测。

必要检查：`work/build/shield-lance-holy/` Map隔离构建0警告0错误，三个修改生产文件reuse通过；没有操作账号、服务或默认build，没有运行测试。上述改动已冻结供root统一第三cut。
