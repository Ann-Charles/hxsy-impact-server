# 普通玩家纯文本聊天接入

2026-10-12更新：[普通聊天锁拆分与可丢弃后台投递](chat-lock-decoupling-20261012.md)。旧同步投递/密语回显及持锁描述保留为本批历史；当前回显表示目标队列已接纳，异步写失败允许丢失，本次回归待集中测试。

2026-10-11。按[自行定义的频道方案](../../snapshots/20261016/project/chat-routing-policy.md)接入本地服务端；包体以[Impact 18.0.1.58协议](../../snapshots/20261016/protocols/chat-messages.18.0.1.58.md)为准，没有追加V15研究、修改资料库或部署运行服。

## 已实现

- `PlayerChatPackets`严格解析C52087：UTF-8、长度、控制字符、完整包体消费；纯文本要求两个附加u16为FFFF且count0。C49717位置请求、非空物品附件和未知收费字段给系统诊断，不消费物品、不伪造链接成功。
- `LocalServer.Chat`在已认证Zone请求循环接入，复用该Zone票据原始World连接。必须完成场景初始化才可发言；不按账号查“最新World”代发。错误提示经公共`ChannelTextPackets.Literal(text,10)`返回，默认参数0保留原有GM消费者行为。
- `PlayerChatService`对一般0、密语1、队伍2、公会3、区域4、世界5、战场6、交易7、职业8、招募11分别选择接收者。已知世界输入17映射分类5；本地纯文本世界频道不收费，附带道具字段仍拒绝。客户端自身世界发言前置检查是否影响操作，需要实机验证。
- 一般/区域/战场使用Zone S52641；其他公共频道使用World S52641，分别编码，Zone多出的9字节没有混用。密语使用World S6340，保留双方真实名字，先投目标再回显本人，给自己只投一次。presentationType0为本地普通显示候选，尚未实机确认。
- 全部身份、名字、主职业、场景和位置来自服务端；位置读取共享场景的当前角色快照。精确区分场景实例，职业频道按当前主职业筛选，世界/交易/招募只对当前已进入场景的在线角色广播。
- 发送默认间隔1秒，构造参数可调整；服务端可信成员入口提供禁言、屏蔽、队伍、公会、战场/阵营信息。玩家聊天包没有成员ID或范围授权入口。
- 退出/断线清理按同一Zone及ChatPeer对象身份执行，发送前核对会话代次、场景和该频道相关的位置/职业状态；不会误清理替换连接。发包锁顺序为目标World→目标Zone，发送者不持有Zone锁等待其他角色，避免互发时锁循环。

## 与设计的具体取舍

一般聊天：现有场景视图尚未向其他客户端注册玩家外观，因此本批采用已确认的带名S52641/class0，不冒用玩家S41006的未验证kind。距离直接使用目标场景现有`RuntimePolicy.SpawnRadius`和共享场景权威位置，未引入另一套固定数值；这是当前“附近”候选，不宣称完全等同原生玩家AOI列表及迟滞/数量上限。后续玩家外观/AOI接入后可替换此范围选择，不改协议入口。

队伍、公会、战场：范围过滤已实现并用多成员、异组、敌方及跨实例数据验证。**项目尚无可用的组队/公会/战场成员生产链**；生产默认未加入，明确拒绝发言。通过`LocalServer.Chat.SetMembership(characterId, ChatMembership)`供可信业务模块接入，不添加玩家自报成员、假公会或全服回退。该成员状态目前为进程内数据，重启清空；不代表相应社交玩法已经交付。

跨服：本轮实现单进程、单realm的在线路由。现有World连接只是客户端传输域，不代表跨realm传输。未创建跨进程broker、federation或离线聊天；没有重试队列，故不承诺网络故障恰好一次。目标发送失败不产生密语成功回显；目标写入后本人连接失败无法撤回已投内容，也不是已读回执。

公共广播中某个目标连接失败不会中止其他目标。成员与屏蔽会在投递前重读，目标状态变化则放弃过期投递；不将离线消息留到重登新角色。

## 修改范围与交叉问题

- 新增：`Protocol/PlayerChatPackets.cs`、`Hosting/PlayerChatService.cs`、`Hosting/LocalServer.Chat.cs`、`Hosting/ZoneSession.Chat.cs`。
- 共享文件仅新增必要区域：`LocalServer.cs`的注册/请求分派/释放入口，`ChannelTextPackets.cs`的可选分类参数；`Program.cs`登记3组定向测试，`Taskfile.yml`新增`server:chat:check`。
- 第一轮发现ChatPeer值相等可能使旧清理删除新连接，改用引用身份类并增加替换连接验证。
- 工作区存在其他模块在途变更；构建初次遇到商城新类型尚未落盘，后续文件自然到位后恢复编译，没有覆盖或改写商城实现。

## 验证

命令：`uv run --frozen task server:chat:check`。只构建服务端/测试项目并运行3组聊天测试，随后检查6个改动服务端文件的复用边界；构建输出隔离在`work/build/chat/`。

1. 原生codec：独立密语字节fixture、World/Zone同号异构布局、中文、截断、尾部、多余附件、非法UTF-8及控制字符。
2. 路由：各频道接收者、同图异实例、不同职业、队伍/公会/阵营、本人一次回显、屏蔽/禁言/限流、离线/失败目标、旧连接清理与替换。
3. 真实RSA/RC4 TCP：两个账号、三个World连接、两个Zone；世界/一般/区域广播、密语双向和回显、无关同账号World不收包、非法输入后连接继续可用、并发发送及目标退出拒绝。

直接关联验证：`Two-stage original World character selection, concurrent cleanup and lease-safe reentry`、`Local GM HP commands, online isolation, native death/revive and recovery consistency`，两组通过。所选9个C#文件格式检查通过；没有运行全量测试或全量格式检查。

日志：`work/tmp/chat-check.log`、`work/tmp/chat-related-check.log`、`work/tmp/chat-format.log`。当前仅自动验证，聊天颜色、密语窗、过滤勾选和客户端世界发送前置条件仍待实机验收。未自动重启、部署或推送。
