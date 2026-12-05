# 聊天范围与投递


## 当前路由契约

普通聊天使用本项目范围策略；[V15已停止作为后续参考](../project/server-reference-policy.md#v15参考停用-2026-10-17)，不据其跨服设计补全能力。客户端包体保持当前Impact格式。Gateway负责World/Zone输出与连接代次，Game持可信在线角色/频道资格，Map提供准确场景/可见性；内部跨五服务转发不等于跨realm联邦已实现。

| 频道 | 接收集合 |
| --- | --- |
| 一般/附近 | 同一scene instance的合法可见集合，加本人后去重 |
| 区域 | 同scene instance，不按相同map ID扩大到其它实例 |
| 密语 | 精确可信在线目标及本人；名字不唯一时拒绝，不任选 |
| 队伍/公会/战场 | 当前可信成员/阵营，成员生产链缺失不能开放伪全服广播 |
| 世界/交易/职业/招募 | 本项目同realm范围及已确认资格；职业用真实主职业 |
| 系统/奖励/剧情/战斗 | 仅可信业务生产者，普通输入不能冒充 |

realm、频道线、scene instance与World TCP连接分别建模。跨realm federation尚属独立未开放能力，不能从五服务IPC推定跨服社交已完成。

## 有界普通投递

普通文本可丢失，使用有界异步投递，排队后密语可回显；接收者退出、过期或写失败可能丢失，不阻塞角色资产/实时战斗，不承诺玩家已读或端到端恰好一次。旧“必须远端可靠接受后才回显”设计不再作为当前普通聊天规则。

投递绑定消息ID、实际接收者及会话/路由代次；旧消息不发送给同账号新角色。可信发送者名字、频道/范围和关系在服务端确定；附件/位置、收费/禁言等未知资格返回明确诊断，不退成世界广播。涉及真实消耗时先完成原资产接纳，发送失败不重扣。

当前线格式与World/Zone区别见[聊天协议](../protocols/chat-messages.18.0.1.58.md)。跨realm、离线补发、未接成员生产链与完整附件/位置链接仍按实际范围记录。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [chat-player-implementation-20261011](../history/implementation/character/chat-player-implementation-20261011.md)
- [chat-lock-decoupling-20261012](../history/implementation/character/chat-lock-decoupling-20261012.md)
- [five-service-game-quest-chat-gm-business-20261015](../history/implementation/services/five-service-game-quest-chat-gm-business-20261015.md)
- [client-chat-retention-20261013](../history/research/impact/client-chat-retention-20261013.md)
