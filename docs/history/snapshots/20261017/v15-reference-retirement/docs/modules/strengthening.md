# 强化与加工


## 实际业务范围

C64136是通用加工请求，kind7才是当前强化子链，不把它算成全部加工完成。Game读取当前强化资料、材料/费用与运营规则，完整规划阶数、失败消耗、保底/潜力、倍率/绑定和实例变化；同一来源固定随机结果，不因发送失败重做尝试。

单次与批量均复用公共库存、货币、实例和属性能力。普通强化先一次完整角色内存接纳，后台经Archive保存相关组合前缀；影响Map永久属性时走共同提案/预约/完成。旧“每次SQLite事务后独立重算属性”的接线只保留历史，不能继续指导五服务实现。

## 数据、编码与配置

模板六轴、六档强化节点、2085六属性/2091命中等已资格宏与实例六品质/四词条按各自贡献阶段计算，未消费宏保留诊断和战斗保护。倍率、packed品质、阶数和耐久最大值是独立字段，不能把两字节品质当完整六品质，也不能用Field58=0创建耐久装备。

配置热读只管理明确本地规则，不复制静态装备定义；版本随提案固定。配置位置/键、开关、倍率范围等操作事实按归档原实现和当前源码核对，不从早期示例直接重置已选开发库或给角色自动补初始金币。

## 关联与边界

Game生成完整永久属性视图，Map合并在线状态；手续费、卷轴、失败尝试及结果一起保存/回退。其他加工kind、未映射精铸/进化/洗炼、跨职业全部战斗与客户端强化表现按实际范围验收。详细线格式见[加工协议](../protocols/equipment-strengthening.md)。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [strengthening-memory-admission-20261013](../history/implementation/items/strengthening-memory-admission-20261013.md)
- [strengthening-attribute-adaptation-20261009](../history/implementation/items/strengthening-attribute-adaptation-20261009.md)
- [strengthening-quality-attribute-adaptation-20261009](../history/implementation/items/strengthening-quality-attribute-adaptation-20261009.md)
- [strengthening-rmi-v15-audit-20261009](../history/validation/strengthening-rmi-v15-audit-20261009.md)
- [five-service-game-equipment-items-20261015](../history/implementation/services/five-service-game-equipment-items-20261015.md)
