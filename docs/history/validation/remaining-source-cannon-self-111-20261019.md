# 源核炮111自体恢复、队伍增益及耗材证据边界

2026-10-19，只读审计 `work/logs/20261019/remaining-source-cannon-all-right-111/`，未查询业务PG、重跑、授物或修改源码。真实角色2981、mask1048576、右分支，沿node100/harness101执行链；setup未自带DLL pin，当前源哈希与构建/发布记录分别保留。后续source130门修不回填旧结果。

本报告只收口实际52339/52340；其余7输入仍在原件中，不把本报告视为模式/2115/全职业完成。原件hash、实际帧、当前完整根原值和成本消费者路径见 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/remaining-source-cannon-self-111-derived.json`。

52339元素力场实际登记88，06:08:41.4589112 UTC发送，Accepted、Action1、无Failure/Cancel。06:08:42.714604实际S53742对self2981加2621，紧随S219，金额2621、目标2981、flags0x8200。根120695经1082的120696执行恢复，self source493 Add120695剩余199t；0攻击结果，恢复不能混成伤害。这里只证明实际恢复2621和状态出现；当前说明的减伤、受爆击及闪避数值没有受击对照，未验。

52340霜炎乱舞实际登记88、target3友方中心，于06:08:46.2320594 UTC发送，Accepted、Action1、0Failure/Cancel、0本体结果/HP变化。之前原生HP准备帧06:08:46.2298608对self−3145将实际HP置1，属于驱动恢复空间准备，不是52340消耗生命或伤害。随后06:08:47.7337823实际Add120698、source493、剩余17998t；这是主武源核炮的替换增益，不能用HP1围栏把它误判为治疗失败。当前120697/120698都是属性状态，element7零恢复系数不自动产生治疗。单人状态出现不证明队友受益、加成数值或18000t全部自然到期。

耗材先前“可能缺110164”的猜测撤回为未执行推测。当前CSpell `RawFields[35]`（原始第36列，语义列`required_cast_item_id_raw`）明确52340=110164，文案为消耗一个霜炎燃料。既有真实准备 `remaining-profession-preparation-001/prepared.json` 的Prepared=true记录已为保留2981通过公共入口授110164×200，RequestId `41f30bac-533f-452f-9bb0-a3a881165e63`。因此111实际Accepted不构成无材料成功的证据，也无需再授物复现。

现有公共成本链为Map `ExecuteQualifiedSkillAsync`从实际definition取该字段，非零进入CastItem数量1；Game校验原武器/owner后经`PlanFixedSnapshotSkill`及`InventoryConsumptionStore.PlanByTemplate`从角色bag0按模板扣1；物品不足返回定位拒绝；Map要求原operation/owner/actor共同完成，才完成安装与响应。未见按该技能ID绕过成本的分支。

但111原生观察器只保存战斗相关帧，未保留4480/8383/17962/52719/8831库存原件，也没有本次施放前后库存快照及独立扣物数量回执。因此本次不能从Accepted或assetVersion变化直接宣称“实际数量已精确减1”，也不能从无库存包声称“无耗”。本批结论是材料原已准备、合法请求及状态实际发生，成本公共实现存在；准确本次库存数量差仍未闭合，保留这个验收边界，不另造PG探针或改写旧记录。

结束Confirmed，ownerEpoch13/assetVersion189、OwnerPresent=false，真实身份、库存和业务数据保留。
