# 装备、品质、穿戴与永久属性


## 角色权威与公共入口

Game统一持有装备实例/位置、绑定、品质、耐久、职业与体型条件。购买、掉落、开箱、任务和GM复用公共实例创建/入包，不按样本ID加成功例外。穿戴/交换/卸下与属性来源计算形成完整内存提案，影响在线场景时由Map安装新永久视图并合并实时HP/Buff/职业资源。

## 当前映射与实例

五服务支持时装能力窗口的抽取、接受或保留候选、切换方案。Map 检查角色存活、战斗与施法状态，Game 将材料、金币和方案放在同一次角色修改中，提交后发送格位、余额和时装状态。拒绝时窗口恢复已保存的候选和方案。共享消息 C56951 按内层操作分发，豪礼领取继续使用操作 41。

在 Steam 18.0.1.62 的 Data 中，橙档五个部位各有 50 个候选。紫档和金档的候选中含有 `C_ItemCombo.ini` 原列 26 为 5 的记录，其作用待确认，目前在消耗材料和金币之前返回提示。游戏内抽取后的表现和重登恢复待实机复测。

当前普通武器type7..27与part9按客户端family/action/mask映射；主副武、护甲、饰品、战利品和钓具按真实组/部位与资格处理。支持钓具槽不等于钓鱼小游戏完成，副职业持久状态不等于解锁/转职任务完成。

DataItem地址为kind/group/slot，模板ID与内部实例ID分开。耐久型第一个u16为当前耐久，Field58为最大耐久，不能写0或用品质码替代；堆叠家族按当前数量语义。六品质、四槽组合、强化阶数各自编码，随机结果固定并保存，重登不重抽。

普通品质/词条生成使用当前定义、参数和组合池；既有算法中的V15来源保留为历史候选，依[参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)不再用于后续补全。空池/最低组、权重、去重与品质范围仍由现有公共实现处理，缺少当前依据的部分待复核。精铸、洗炼/附魔、体型/外观、期限及未知flags不随普通生成推定完成。

## 属性与战斗边界

等级核心、装备基础六轴、强化/潜力、六品质、组合宏、套装/幻象和常驻效果汇入公共贡献计划。未消费宏保留完整来源与诊断，属性投影成功不自动授予完整战斗资格。21种定义/动作映射契约不等于21职业技能和模型时序全部通过。

副手、技能mask0/非0、多武器条件和转攻击/转魔伤分支分别校验；耐久归零撤销正确贡献，不沿用损坏武器范围和非0技能资格。品质/词条数据不另建CSV/JSON运行副本。

套装等事件投影走公共Buff显示出口，使用当前客户端同一C_Enchant行的负编号事件分支，统一新增、刷新及移除，读取事件图标/说明/表现。普通部分保留正编号；[修复依据及边界](../history/implementation/combat/event-buff-native-icon-20261018.md)另记，图形客户端仍待重新触发确认。

## 外观与失败反馈

武器时装type31的parameter1非0时允许跨武器类型穿戴；战斗时的展示范围不能当作穿戴职业限制。Catalog保留原始parameter1与原69掩码，公共穿戴、永久属性重算和开发角色配装统一使用有效资格，避免星天球等职业被通用职业掩码再次拦住。parameter1为0的武器家族限制、其他装备职业条件、等级和体型条件仍分别校验。当前客户端说明确认非战斗跨武器展示，进出战斗的原生展示与原69实际渲染消费者尚待实机/定向证据，不因本次修复宣布全部外观通过。

穿戴先确认当前codec规定的ACK，再发布权威格位与派生/场景结果，不能触发双重本地交换。S4480的group2/group7空组分配是当前客户端展示依赖，与业务容器权限不同。选人列表时装走S60647已穿映射，运行中外观走当前自身/观察者出口；失败等级/职业/家族/体型提示用公共原因，不伪造成功。

来源见[库存协议](../protocols/inventory.md)及[外观协议](../protocols/character-appearance.18.0.1.58.md)。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [equipment-generation-rules-20261010](../history/implementation/items/equipment-generation-rules-20261010.md)
- [remaining-equipment-wearing-20261011](../history/implementation/items/remaining-equipment-wearing-20261011.md)
- [all-profession-main-weapon-combat-contracts-20261009](../history/implementation/combat/all-profession-main-weapon-combat-contracts-20261009.md)
- [five-service-game-equipment-items-20261015](../history/implementation/services/five-service-game-equipment-items-20261015.md)
- [costume-equip-rejection-feedback-20261015](../history/implementation/items/costume-equip-rejection-feedback-20261015.md)
- [武器时装展示与穿戴资格纠正](../history/implementation/items/costume-display-equip-correction-20261016.md)：纠正上一报告把展示范围当作穿戴限制的结论。
- [equipment-set-attack-trigger-completion-20261013](../history/implementation/items/equipment-set-attack-trigger-completion-20261013.md)
