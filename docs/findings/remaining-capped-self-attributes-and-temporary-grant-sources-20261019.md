# 完整属性投影元数据与临时授技来源资格

2026-10-19。本批仅修改源码、只读当前静态资料和既有真实批次证据，未构建、部署、运行原生输入或访问业务PG。旧109/110拒绝结果保持原样，集中实打待新节点。

## 当前资料与证据边界

规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。先核 `source_tables/source_layouts/field_dictionary`，按原始 `client_key` 读取。当前 `C_Enchant.ini` 为63列、SHA256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；`C_Spell.ini` 为87列、SHA256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；`C_Parameter.ini` 为3列、SHA256 `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。宏槽与六原始参数、Parameter数值字段已有布局/读取依据；宏业务语义和封顶算法仍按现有显式本地候选，不升级为官服公式。

### 升龙棍109：元数据误拒

真实 `remaining-dragon-staff-all-right-109/input-2979-51552-2.json`：51552已登记88、self selector31；实际请求被拒，Action/Damage/HP均0。Map实例 `24a84172ba434ac3a8a097f74aed7e4d` 的 `stdout.log:420` 为 `self-spell-hit-effect122080: attribute-self-recipient-unqualified`，不是龙力不足的诊断。

实际来源50509用2215(51552,122080,150)挂接自体属性。122080完整四槽为2085(8,8,8,8,8,8)、2033(10,10,0,0,0,0)和两条2202：前五技能组51550/51551/51553/51554/51556加10，51557/51565/51566加10。当前说明为全基础8%、造成伤害10%、升龙棍技能伤害10%。该图无条件、事件、周期或执行命令，编译已覆盖四槽。

2033的现有decoder从当前Parameter439保留300作为投影上限。现有属性Factory、Buff状态与伤害消费者已使用该上限；自体2215资格却要求上限为null，因而把合法投影输入误当成额外受体能力。修复按整类元数据关系核准：2033/2305/2107必须带非负Damage上限，2046/2062必须带非负AgainstTarget上限；无该类槽不得凭空带对应上限。Parameter439/440当前原值都为300；字段数值确认不等于该战斗封顶语义已确认。

自体属性门同时复用完整纯属性源资格，保持Gaps0、宏槽全覆盖、Kind1、period0、全部执行/授技/交换/条件等原有排除；未知shape、缺上限或不一致元数据返回定位诊断。零系数仍保留来源和元数据，不过滤合法空增量。实际应用仍由原2215受体、施法等级、150t及公共效果生命周期持有，不增加额外伤害次数。

### 火炮110：已持有临时授技来源被公式门拒绝

真实 `remaining-cannon-all-right-110` 中52881/52882分别在Map同实例 `stdout.log:584/602` 因 `effect51398: source-spell-modifier-consumer-unavailable` 被拒。51398已在行568通过原公共出口Add，真实来源492，remaining=-2。52881拒绝观察窗中的HP−422254属于旧炮塔/残留链，不归给该被拒请求。

51398完整原值是3103(52831)和2301(51205)，Kind1、period0；现有Runtime在条件通过后按真实效果实例登记临时51205，清理时按同实例撤销。51205为当前火炮技能组51205、Kind2、target4、root51205/80t。2301已有完整原值校验、当前技能存在性检查及Runtime消费者；公式中性门已支持2304而漏2301，导致后续任意施法先被已有授技源阻断。

修复只核准2301完整typed授技槽的公式中性：当前decoder接受的P1..P3技能集合、P4=0/1、P5/P6=0必须完整，且本槽ID均存在于编译出的GrantedSkills。调用者另要求完整实际Runtime临时技能快照、同命名空间真实实例以及各授予技能的正值level1。永久被动授技仍经原精确Passive来源投影路径证明，不借临时实例豁免。条件3103、兄弟槽及整图Gaps继续保留；不重放授技，不取消条件，不把2301视为技能等级或持续时间增量，也不借其它来源的登记资格授予本次技能。

## 修改及集中验证

源码仅为 `CandidateEffectAttributeCapabilities.cs`、`PlayerSkillExecutionAdapter.SelfSpellHits.cs` 和 `CurrentSkillEffectCatalog.cs` 对应功能区。未更改Runtime、协议、PG、资源数值、技能ID或原生驱动。

待新节点真实验证：

- 同保留角色右51552：实际Action、源122080 Add/150t到期Remove、全四槽属性来源与后续合适技能的真实伤害；龙力各档和基础根另分账。只有登记/Action不算加成数值通过。
- 同保留火炮右分支：按原合法前置触发51398，核实际临时51205授予及结束撤销，再分别施放52881/52882；核完整来源资格、不出现相同拒绝，按C_Spell/C_Enchant精确命名空间和目标HP区分本体、旧炮塔与周期链。
- 无完整Runtime临时来源、缺失/未知2301参数、缺投影上限、执行属性及同源条件未满足的反例仍应拒绝或合法suppressed；不能凭旧窗HP变化补验被拒请求。

轻量静态检查与源文件hash另存 `work/tmp/remaining-capped-self-and-grant-source-stable.json`。这些检查不证明编译、部署、数值效果、GUI或Boss验收。
