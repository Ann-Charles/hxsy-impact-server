# V15 NPC 对话与商店业务参考

状态：状态机与调用链已读清；作为 C# 业务候选参考。不能作为当前 Impact 协议、字段或消息 ID 证据。当前映射见 [Impact NPC 协议](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)。

样本 `ZoneServer`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，基址 `0x400000`。2026-10-09 先执行 `ida:check -- --port 13338`，经指定 MCP 核对实际模块/hash；原始结果 `work/exports/v15-server_ff7e039fe330/npc-interactions-20261009/`。反编译不可用的函数通过同一 MCP disasm 读取。

| 模块/函数 | 样本地址 | 业务结论 |
| --- | --- | --- |
| ZoneServerTalkToNPC::Execute | `0x796E80` | 路由到 PlayerFactory::TalkToNPC |
| PlayerFactory::TalkToNPC | `0x5737E0` | 同场景 GetMonster、NPC template、重置操作，建立 TalkOp，再向 MissionServer 请求 ListDialogue；另有精灵/土堆分支，不是所有 Biology 都是普通 NPC |
| Character::TargetInTalkingRange(int) | `0x9DC570` | 检查玩家 alive、目标可用；XY绝对差分别≤10；templateID/实例ID有不同分支 |
| ZoneServerReplyDialog::Execute | `0x782D40` | 检查当前 TalkOp、索引属于服务器 MissionDialogs、重新查交互距离；先清空服务器菜单，再送选择到 MissionServer |
| ZoneServerListDialogue::Execute | `0x854640` | 先清空旧菜单，保存有序选项，构造 ClientDisplayDialogView；客户端只发送索引 |
| ZoneServerReplyDialogue::Execute | `0x86D500` | 重置 TalkOp，存新菜单，再通知客户端新对话 |
| Character::ClearMissionDialogs | `0x9CBDC0` | 清服务器保存选项和字符串 |
| TC_Shop | `0x915910` | 宏读取 shop type 和 shop ID，按类型创建具体 shop，查禁用商店后 OpenShop |
| ItemShop::OpenShop | `0xBAC490` | 服务端 StoreDB 查询，缺失拒绝；建立 ShopOp(npc template,store,discount,type)，然后 ClientEnterShop；不是客户端随意指定 StoreDB 条目 |

候选状态机：`无对话 → 验证可见活 NPC 与范围 → 服务器保存有序菜单 → 发当前 Impact S19722 → 客户端 C58997 索引 → 重验目标与服务器菜单 → 消费菜单 → 下一对话或普通商店`。V15 的 MissionServer 条件、事件和任务子系统未完整移植，因此当前仅开放规范资料中简单无条件、无效果的 Talk/Service 选项；复杂脚本不能按普通服务直接接入。

V15 ClientDisplayDialogView::Serialize `0x64F030`、ClientEnterShop::Serialize `0x679A40` 为旧端协议证据；当前代码使用独立读清的 Impact C27827/C58997/S19722/S65429。10单位方框、普通 Service 类型候选及field38=0候选值在当前协议说明明确区分。未实机验证。
