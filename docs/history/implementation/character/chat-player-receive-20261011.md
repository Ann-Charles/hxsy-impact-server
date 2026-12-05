# 普通玩家聊天回包与路由研究续记

2026-10-11。当前Impact已确认的消息布局及调用链集中在[聊天协议](../../snapshots/20261016/protocols/chat-messages.18.0.1.58.md)；用户最新决定自行定义广播与跨服规则，集中在[本地路由设计](../../snapshots/20261016/project/chat-routing-policy.md)。本轮只改文档，不改业务或运行服。

## 当前已确认

- C52087/C49717 是 Zone 普通聊天/附加位置请求；斜杠命令另走C62137。
- Zone S41006 有场景玩家发言通路，按actor取名字并进入分类0；不是仅限怪物的消息。
- S52641 同时存在 Zone ordinal477 与 World ordinal66，布局不同，必须按连接区分。
- World S6340携带发送者、接收者、正文及附件；客户端自行比较发送者名与自身名，更新聊天窗和密语窗。
- World S26258承载位置密语；结构已确认，但链接类型和资料键待验证。
- World接收有连接状态及UI就绪缓存，不能把延迟显示误判为服务端必须重发。

当前样本哈希、地址与逐项原件在协议页。未将静态证据记作实机验收，未宣称普通聊天已接入现有服务端。

## 终止继续追踪的 V15 参考记录

下列是用户调整方向之前已经取得的独立历史证据，**不作为本地路由设计的依据，也不作为 Impact 协议或官服范围的证明**。不再请求 WorldServer 端点或继续扩大旧版分析。

| 模块 | MCP | 输入SHA-256 | 基址 |
| --- | --- | --- | --- |
| V15 ZoneServer | `http://127.0.0.1:13338/mcp` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `0x400000` |
| V15 MissionServer | `http://127.0.0.1:13339/mcp` | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` | `0x400000` |

两个端点均先执行对应 `ida:check -- --port`，再经MCP验证模块与完整哈希。Zone部分函数Hex-Rays报告call analysis failed，使用同一MCP只读汇编核对；没有改类型、修补样本或绕开MCP。

已读调用链：

```text
Zone 732560 CNE_CZ_ZoneServerChannelMsg::Execute
 → 57DB70 CPlayerFactory::ChannelMsg
   case0 → ClientSay → BroadCastToCanSee@621B50 + NotifyClient本人
   case2 → 遍历CForceTeam成员
           成员类型1 → WorldServerChannelMsg → World连接
           成员类型2 → Serialize → WorldTeamChannel
                        → NotifyRemoteWorldCmd@BAEED0
                        → NotifyTextExCmd@BAF510 → Mission连接
   case4 → 当前CNode.vfunc+78 → CNode::BroadCast@A47C30
   case6 → Battlefield/Colosseum/Familyfield阵营或队伍广播分支
   case1/3/7/8/11/17/21 → MissionServerChannelMsg

Mission 5C2540 CNC_ZMis_MissionServerChannelMsg::Execute
 → 密语目标查找/关系检查，公会资格，职业WeaponType[0]等分支
 → 构造内部转发消息 → BroadCastToWorldServer
```

Zone普通发言调用传入float48，但通用广播内部还使用SeenList/可见性、发送过滤和队伍过滤等分支，不能把它简化成所有版本“48米聊天距离”。Zone `7C62A0` 的 World回流分支还存在按AreaID筛选节点；这些均不替代本地sceneInstance定义。

Mission密语反编译中出现双向好友、DenyOptions及PS4OID相关处理，进一步说明不能按旧样本默认移植当前玩法限制。其最终 World端客户端分发未研究；不把“广播给World服务”误记成“广播给所有玩家”。

原件同目录 `work/exports/impact58_21b311448cd9/chat-receive-20261011/`，以 `v15-*` / `mission-*` 文件区分。`v15-routing-asm-calls.json`的大输出被MCP截断，完整结果经该端点返回的下载URL保存为`v15-routing-asm-calls-full.json`。`v15-cases.json`跳表仅有0..21有效，第22项越过表尾，不作为频道证据。初次定位中的析构函数及`.pdata`交叉引用没有被当成reader或handler虚表。

## 本轮交付与边界

问题：原先普通聊天回包身份不清、各频道范围未定、同号跨连接布局容易误用。处理：补齐Impact结构和接收调用链，按用户新指令建立独立本地路由契约，旧版结果单独留档。修改范围限协议、研究、设计与对应导航。

验证：当前factory/reader/handler/运行时虚表交叉核对；静态注册表身份对照；现有生产聊天相关源码定向查阅；文档链接和所改文件差异检查。没有运行全量检查、业务测试或实机收发，也没有发布、部署或重启。
