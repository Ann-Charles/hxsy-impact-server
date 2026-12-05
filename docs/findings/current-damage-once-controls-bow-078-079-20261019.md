# 1003一次伤害控制值与战弓078/079有限修复

## 当前依据与真实失败

2026-10-19保留角色2974左078、右079均在52301准备前拒绝，reason为`held-skill-release-root-unqualified/51135`；未到真实keyup、Action或HP，不记为伤害验收。原件分别保留在`work/logs/20261019/remaining-bow-all-left-078/`、`remaining-bow-all-right-079/`。原Map实例为`b788e0611c3e442d896305dd23123bee`，左批原拒绝位于stdout第209行。两批释放终态由主批报告分别核对epoch5/v155、epoch6/v161 Confirmed；本修复没有读写业务PG。

当前只读规范库`impact_client_18_0_1_58_idx_f6ca849d0efe.db`的source_tables/source_layouts/field_dictionary与原行证据，保存于`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/current-damage-once-controls-bow078-079.json`。C_Enchant V.3/63的SHA256为`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；C_Spell V.16/87为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；Motion.ini为`48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。本次未使用旧版本依据，也没有新增IDA分析。

51135是Kind2，仅slot1有1003原值`(276,276,10,0,1,3)`，没有条件、事件或子根。52301 selector0/bit34的key1明确引用51135。当前文本描述满蓄力伤害提高100%，另造成一次可暴击伤害；276也与主技能138的两倍一致，不能据此反推官服伤害公式或P6位含义。当前全库1003有40个槽，P6=0/1/3分别17/16/7槽，P6=3的七个效果为51135、51188、51444、57696、57698、57708、57719。列表仅为原值覆盖记录，源码没有按这些ID放行。

原拒绝来自公共`DecodeDamageOnce`将P6限制为0或1并压缩为bool；Charge门仅展示外层root reason，隐藏了program gap。不是角色登记、蓄力资源或合法目标的拒绝。

## 公共typed本地候选

新增`CandidateDamageOnceControl.CurrentControl0/1/3`保留原值，名称不宣称任何官方bit语义。公共decoder只接受完整现有元素0..6、P5=0/1与P6=0/1/3形状；未知整数、分数或组合均返回`damage-once-control-unqualified/raw=...`。一次伤害command携带typed Control，普通Once、事件投影、所有者/召唤图和真实HP消费者均走同一能力校验；1999原无Spell合成分支机械迁移为Control0。全src/tests检索只有这两个生产构造点，没有残留bool构造或需迁移测试。

0/1保持原先行为。显式本地候选让3沿用1的hit-trigger出口，并共用已存在的一次effect-damage暴击计算与单HP提交，不强制暴击、不再做命中抽取、不把3解释为三段伤害。当前描述支持“单次额外伤害可暴击”，不足以确认P6=3的额外bit就是暴击位；0/1原先也有暴击计算，未因本次候选改变。真实HP保护、源与目标完整状态、阵营、owner/incarnation、法术图、事件和生命周期等其他门保留。

独立Fury无Spell目录仍需其既有完整source形状与raw P6=1，不因新公共枚举放宽到其他源或元素。新资格不等于所有七个3值图都整体通过：其兄弟宏、NPC、目标、周期、事件与生命周期仍各自核准。

52301当前action2092在b/g/l/s四个模型均有`_fhit1`、`_fhit2`、`fhit`三个伤害key，只有最后`fhit`符合现有effect-phase门。Charge的满蓄key1根只在该效果阶段加入，51135没有被复制到前两段。未修改时间线或伤害分段。原ordinary/半蓄/满蓄根和兄弟图都保留。Charge拒绝现在附带lookup reason、Kind与Program.Gaps，后续不能把同一外层错误都当成此控制值问题。

## 验证与待集中边界

首次源码冻结阶段只修改源码、保存当前只读原值并执行所选文件reuse与diff轻检，当时未构建、部署、运行native、访问业务PG或启停服务。078/079旧拒绝保持原结论，不回填新源码覆盖。检查结果及精确文件哈希见`work/tmp/remaining-damage-once-controls-source-stable.json`。

统一部署后，以同一保留角色最小重测52301满蓄：准备S40994为15t、真实keyup、Action、原三段C_Spell结果与其S53742 HP、仅一次C_Enchant51135的S45144 HP增量须分别记录；按精确target/source和窗内其余效果合计闭合HP。发生Miss、目标死亡或状态拒绝时不能借其他伤害补验。短放/半蓄不得产生满蓄key1根；如做对照，要保留真实stage与时序，不以输入名称代替实帧。

现有C_Enchant出口保持既有flags，不新增客户端暴击表现映射；看到额外伤害并不能仅凭一次数值或显示样式证明暴击分支，需额外记录实际计算或有控制的属性/伤害样本。未知P6必须拒绝、0/1应保持历史行为；NPC与其他3值完整图未逐项实打。没有据此宣称全职业、Boss、稳定性或官服公式验收。

## node100修后有限验收

公共实现已随node100/harness101必要构建及完整发布。[102左/103右](../history/validation/remaining-bow-tachi-public-fixes-102-104-20261019.md)分别真实取得15t准备、实际keyup、本体三段70295/58532及唯一51135额外70501/64125，与敌HP−140796/−122657闭合，均正常Confirmed。两次Action均早于keyup，保留公共满蓄自动开始可能，不写成keyup触发因果。只有51135一次额外伤害的当前最小正例；S45144 Flags0不证明暴击分支，原0/1、七个raw3其余图及短放/半蓄排除仍待验。078/079失败与首次冻结原文分别保留，不回填。
