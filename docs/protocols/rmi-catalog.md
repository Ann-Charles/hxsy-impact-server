# RMI 语义注解与完整标记表

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/resources.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 身份与独立进度轴

注册身份由channel/ordinal/factory/wire组成；当前注册映射原件及完整hash见[客户端登记证据](../history/research/impact/client-rmi-count.md)。同wire在World/Zone出现不代表同消息。登记到工厂不表示业务名、所有字段、成功处理或实机完成。

可提交主注解为[rmi-semantics.18.0.1.58.json](rmi-semantics.18.0.1.58.json)，工作台视图为[rmi-workbench.18.0.1.58.json](rmi-workbench.18.0.1.58.json)。可变注解数量按实际JSON读取，不在多篇文档维护115/121等“当前”常量；各阶段CSV/manifest计数冻结在原报告，不回填。

| 维度 | 记录内容 |
| --- | --- |
| wireStatus / fields | 当前样本线格式与单字段语义，未知Field保持中性 |
| semanticStatus | 消费者/业务名确认程度，不由反编译函数名猜测 |
| codecImplemented | 是否存在对应codec，不代表已接成功生产者 |
| handling / scope | parsedOnly/rejectOnly/partial/implemented及精确类型/模式/子集 |
| clientStatus / confirmedSubset | 对应构建、真实用户/抓包范围及独立子集，不扩为整类 |
| evidence / documents | 样本、地址/原始产物与本地可追溯文档，历史路径随归档重定向 |

## 维护与查询

复用`CurrentRmiCatalog`、GM RMI只读检索及Taskfile中的RMI查询/导出入口。查询无注解仅表示未登记语义，不表示客户端没有该消息。未知业务不能用request名字/子串推断为任务或当前新增。

更新一条成功链时按真实业务同时登记入口、资格、结果/通知、保存和Map/Archive依赖；只解析、返回统一失败或存在内部Store不计成功业务。某个kind/宏/职业子集通过，其他模式继续保持原状态。既有V15对应按[停用规则](../project/server-reference-policy.md#v15参考停用-2026-10-17)仅保留历史追溯，不再补新对应或用于判断当前语义、算法和实现；原样本来源不删改。

JSON中的业务归类、成功处理与实机标记分别维护。工作台允许仅按当前调用者/消费者确认moduleId、displayName与classificationBasis，无需虚构完整语义注解、codec或成功链。详情显示分类依据；共用消息只归一个主模块并注明交叉职责。同wire跨通道逐项核对，不批量继承语义。

业务模块以工作台元数据定义为准；可依据当前请求发送者、窗口/控件绑定与通知消费者增补分类，完整逐项依据及分批统计见[最新归类记录](../history/research/impact/rmi-classification-20261016-b7.md)。共用入口与尚未确认的操作/规则分别保留；可变数量以工作台JSON为准。新增归类不升级接入/实机状态，原CSV/manifest、旧计数和研究失败保持冻结。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/rmi-catalog.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；历史文档整理不构成重新验收；新增归类所用IDA及验证/停止边界见对应批次记录。
