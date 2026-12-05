# 背包、道具与公共消耗


## 库存与角色顺序

Game维护唯一库存/容器、实例、数量与自然来源。公共创建/入包/扣物/货币/快捷栏入口处理移动、合堆、拆分、丢弃、整理、购买/掉落/任务/GM产物。操作核account/character owner、位置/实例、容量与完整兼容条件，不接受客户端生成模板或伤害。

普通操作先完整内存提案，必要Map结果共同完成后进入可保存前缀，Archive后台一次固定批次落PG。不能为每次移动打开SQLite事务，不在网络发送后重做已接纳入包；未知提交先解析原根。

## 使用、数量与箱包

普通C21783和带数量C5016分别按当前正文/目标上下文解码。数量入口已有即时个人货币等明确子集，但不是所有持续恢复/箱包的万能批量接口。定义按当前类型、宏图、施用/冷却、目标及资格预检，未知或混合未支持效果不扣物、不伪成功。

开箱按当前经营/箱包定义、抽组/权重与实际实例创建规则固定奖励；素材/金币/所得/容量与领取来源共同规划，不能拿旧V15奖表覆盖当前经营内容或从C_DropItem缺项补造奖励。随机结果与防重根保存，ACK丢失不重抽。

## 资产与Map联动

道具消耗/CD/长期恢复投影归Game，实时HP、临时Buff/职业资源、目标生命周期归Map。药剂、耗材施法与任务工具使用固定两域提案，双方Finalize前不发布半结果。在线HP不定时写库，不用旧Profile覆盖新伤害。

纯准备型自身/目标任务道具从资料读取准备技能壳，开始只预检并记录Map施用，S40994呈现动作/读条；到期后复核原实例/目标incarnation及中断事实，再共同提交扣物、CD、任务与目标变化，S63186清准备。计时来自注明来源的候选，不把原列37直接认定最终官服时长。

## 协议与边界

见[库存](../protocols/inventory.md)、[物品使用](../protocols/item-use.md)、[快捷栏](../protocols/hotbars.18.0.1.58.md)和[Buff](../protocols/buffs.md)。主包、装备、仓库/辅助组与展示空组权限分别核对；未知期限/绑定/额外效果和完整客户端交互仍按类别保留缺口。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [ordinary-module-memory-20261013](../history/implementation/services/ordinary-module-memory-20261013.md)
- [inventory-organization-20261013](../history/implementation/items/inventory-organization-20261013.md)
- [item-batch-currency-chain-20261009](../history/implementation/items/item-batch-currency-chain-20261009.md)
- [weapon-box-opening-20261010](../history/implementation/items/weapon-box-opening-20261010.md)
- [five-service-game-equipment-items-20261015](../history/implementation/services/five-service-game-equipment-items-20261015.md)
- [quest-target-tool-preparation-20261016](../history/implementation/quests/quest-target-tool-preparation-20261016.md)
