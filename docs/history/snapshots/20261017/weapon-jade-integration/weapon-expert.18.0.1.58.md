# Impact .58 武器专精包与状态

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/progression.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 消息与消费者

仅适用game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
经MCP13336追当前工厂、最终secondary桥与SelfData消费者；证据地址、静态资料及候选业务政策见
[实现记录](../history/implementation/combat/weapon-expert-integration-20261013.md)。整数均小端，ID均为原client_id/client_key。

| 消息 | ordinal | 正文 |
| --- | --- | --- |
| C64683选择 | 275 | i16 branch，允许0/1 |
| C53947加点 | 276 | u16 count，重复u32定义ID+i16 rank增量 |
| C39924重置 | 277 | 空 |
| S59414全量状态 | 815 | u16职业数；各u32 mask+u16分支数；各i16 side+i16 level+i64 XP+u16配置数；各u32定义ID+i16 rank |
| S25285等级经验 | 816 | i16 side+i16 level+i64 XP，仅当前主职业 |
| S5766清配置 | 817 | i16 side，仅清当前主职业该分支配置 |

S57191绝对float属性同步：u32 actor+u16 key+f32 value+u8 tail0。
key1049选择（-1表示未选），key23总点数预算；客户端自行扣除已分配成本显示余点。
全量S59414不是选择属性的替代，职业状态按mask隔离，预算不累计所有职业。

专精加点包没有请求幂等token，是增量命令；正增量全批校验，负值/重复ID/无来源/预算不足拒绝。
提交后发送失败不能重做加点或重置；重登恢复已提交状态。
重置当前实现发送全量替换、预算和选择，S5766保留codec但非必发。

技能绑定沿用S41655：u16 learnedKey+u16 definitionID+u16 rawLevel+u32 unknown0；
原生140435950保留前者作为登记键，后者作为定义查找。
S61419：u16 count+重复u16 learnedKey/u16 rawValue；原生140439570直接写WORD，raw0可撤销专精独占登记。
服务端同样拒绝raw0施法，面板有效等级修饰不处理已撤销登记。

C15597 ordinal279为候选初始化请求；尚未闭合其完整body与业务语义，本批不路由。
本实现在登录完成前、选择/加点/重置和切职业时主动发送完整状态。
客户端页面、快捷栏替换/撤销和跨级实际表现均待集中实机测试，本文静态确认不等于实机验收。

## 根分页与子页的独立能力

同一样本于2026-10-17经LAN MCP核对：`140826080`构造SkillWnd，只有全局键51非零才把native id3的WeaponExpertWnd加入根TabControl。`140C57570`处理type119物品右键，等级达到当前C_Parameter1166后直接发1361；`140CB12D0`的1361先向SkillWnd发1038/参数3，然后才进`140CB1940`切宝玉内页。根页未注册时，`140827310`回调调用`140FA8780`读取选中分页并抛出`TabControl::getSelectedTabIndex - Current tab not in list?`。这条根分页链与`140CACF50`的内页170/171显示开关不同。

S60647 stage2与S63789为完整能力替换，共享51=1发布与保留约束；只给后续刷新增加51不能证明已经构造的旧UI根分页会补建。本次须更新后完全退出并重新启动客户端复测。能力线格式最小组通过；运行版本未更新，尚未实机验收。不得据此宣布宝玉镶嵌协议或服务端生命周期已接通，详见[故障证据](../history/implementation/combat/weapon-jade-root-capability-crash-20261017.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/weapon-expert.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
