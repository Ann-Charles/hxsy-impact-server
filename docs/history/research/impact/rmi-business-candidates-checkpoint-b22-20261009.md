# 46项RMI业务候选审计checkpoint（B22）

> 2026-10-09 文档校正：B22候选与暂停时点保持历史。后续四请求成功子链见[B23](../../implementation/combat/four-request-chain-b23-20261009.md)，当前台账见[RMI目录](../../snapshots/20261016/protocols/rmi-catalog.md)。候选、拒绝占位、codec与成功处理是独立轴，不合并成全业务完成率。

日期：2026-10-09。用户要求本轮做完后暂停梳理，候选扩展已停止。本页只保存已读观察，不新增业务对应或实现完成声明。

现有comparison-v11的46项business_candidate已完整保留原始身份和当前注解：客户端→Zone 16项、Zone→客户端 30项。46个当前目标均有注解，42项声明codec；handling为`{"partial": 41, "rejectOnly": 1, "unimplemented": 4}`，实机状态为`{"confirmedSubset": 28, "pending": 14, "packetObserved": 4}`。这些是精确scope的登记状态，不能合并为全业务移植完成数。

## 已读观察

严格业务对应12项只计两端职责链确认，不计全部已写业务代码。当前已有登录票据、库存/时装事务、药水恢复与buff生命周期、强化、NPC菜单以及共享场景/AI/生成器模块；本地规则、仅拒绝分支、未支持资料和实机验收各有独立范围。完整台账仍见[RMI进度v2](rmi-migration-progress-20261009-v2.md)。

Talk/ReplyDialog/DisplayDialog/EnterShop及ItemUse已经属于12个锚点，不能再加一次。BuyItems/C56923是不同候选，由另一代理独立研究。背包移动/拆分/丢弃、强化、初始化等已有当前实现，并不代表各项V15实际消费者链已经复核完成。

## 本checkpoint边界

仅通过13338 fresh MCP预检和实际ZoneServer身份读取，base`0x400000`、完整SHA-256`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。随后收到停止指令，没有开始新的函数发现、反编译或消费者查询。

46项全部`newEvidenceReview=pending`，新增confirmed anchor为0。工厂注册、同名、结构顺序和当前codec声明均不作为升级依据；下轮需逐项复核V15 Execute/Serialize→实际业务消费与当前producer/reader/consumer职责，并记录源码scope及具体缺口。

合并注册表方案也未实施。已读draft可形成1506个样本登记实例、287条明确peer链接和1219个接口定义，其中Central 7项实际wire仍为空，fresh-generator序号0–6不能充当发送编号；该口径不代表全部V15服务端。Mission frozen来源绑定待其独立最终index，本页不追加新比较版本。

## 归档

目录：`work/exports/v15-server_ff7e039fe330/rmi-business-candidates-b22-20261009/`。
`candidate-inventory-checkpoint.json`保留46项v11映射、当前消息原身份、完整注解/实现scope及pending缺口；CSV提供身份索引。`checkpoint.json`记录本次范围、输入SHA和暂停边界，manifest绑定所有新产物。

comparison-v11、进度v2、RMI语义catalog、已冻结工具/Taskfile、生产代码、规范资料库及运行服务均未修改；没有增加或重跑业务测试。
