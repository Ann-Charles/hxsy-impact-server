# 五服务 S4：Game 角色生命周期入口迁入

本记录依据[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，只记录角色生命周期源码边界。架构参考仍为 AzerothCore；本批没有新增协议、字段或 V15 算法推断，没有查询数据库或调用 IDA。

## 已实施的公共入口

`GameCharacterLifecycle` 从原 `LocalServer` 提取完整 World 角色分派，负责认证后的角色列表、角色创建、选人、Zone 进入授权、返回选人以及 World 关闭。原 `CharacterSession` 的创建资格、唯一名称、槽位选择和列表算法保持唯一实现，没有复制到第二个执行者。World 商城查询、购买、领取继续调用已有公共资产入口；在线角色仍由同一 Zone 投影承接，商城不建立第二份角色内存。

Game 的连接泵只负责解包、按连接顺序调用入口和收尾；当前 Zone 构造、场景退出与聊天投影仍是同 Game 进程的场景兼容职责。入口间的局部委托只连接这一份对象，不进入 RPC，也不表示 Game/Map 已分进程。

物理迁入位置由本批工程整理统一完成：`Services/Impact.Game/Characters/` 放角色入口和 `CharacterSession`；场景兼容源码放 `Services/Impact.Game/SceneCompatibility/`。namespace 保留现有 `Impact.Server.Hosting`，不会因目录迁入重复编译算法。原 `LocalServer.Chat.cs` 只更新 World 状态类型，聊天算法未改写。

## 顺序、归属与退休约束

- World 状态绑定内部连接 ID、认证账号和真实传输 `Generation`；全部 World 业务及完整列表输出通过该连接自己的 FIFO gate，A 的 gate 不参与 B 的请求。
- 每次选人或清空选择推进 `SelectionVersion`。Zone 一次性票据绑定账号、角色、World ID、World Generation 和 SelectionVersion；旧选择即便再次选择同一角色，旧票据也无法重入。每个 World generation 至多保留一张未消费票据，关闭 World 清理其票据。
- Zone 授权先核对当前 World 状态与账号拥有关系，再预约角色；预约绑定准确 Zone ID/Generation 和原 World 选择版本。同一角色不能进入两个未退休 Zone；活动 Zone 未退休前不能直接替换选人状态。
- 回选人先预约准确 World 选择，释放 World gate 后完成该 Zone 的唯一退出/最终保存与输出排空，再重新校验连接/账号/角色/版本并发布新列表。其他角色不等待这份预约。
- 正常连接退出复用 `ZoneSession.DisposeAsync` 的同一完成任务。若最终保存/退休抛错，标记该连接 unresolved 并保留原角色预约；不再在 finally 中无条件释放，使新连接误接入仍未定的角色。
- 准确 Zone 预约释放与聊天/在线投影移除仍使用 ID/Generation 或对象实例配对；旧 finalizer 不能清理新连接的角色预约。

## 当前缺口

角色删除并未在旧入口实现，本批没有取得当前 Impact 删除消息与资格协议证据，因而不臆造消息号或返回包。创建、列表、选人、进入、退出的迁入不表示角色删除已支持。

本批保留同进程 Game/场景兼容协议；Map 的独立权威、共同完成值协议和故障退休仍属于 S5。普通保存和在线 HP 内存约定沿用现有实现，本批未新增在线 HP 入库或独立退出存档路径。

## 验证边界与待集中测试

已做修改文件的文本检查和旧状态引用检查；未单独编译、运行测试、修改开发数据库、部署或启停服务。整体生产编译与轻量检查由同批集成记录单独补充，不将源码提取当作客户端验收。

待集中测试：认证后完整选人列表与创建包序；两个 World 对同账号不同角色的并发创建/选人；同角色双 Zone 拒绝；旧 ticket 与选择版本重放；选人、Zone 建立和 World 关闭交错；正常菜单返回、自动切图、断线最终保存；退出保存 Unknown/失败时只隔离该角色；旧 finalizer 与新连接 generation 交错；在线/离线商城路径保持同一资产来源及防重；同角色输入 FIFO 与不同角色之间独立推进。

本轮实际程序集/物理路径和最终必要生产编译结果统一见[Game S4总记录](five-service-game-business-migration-20261014.md)；本页“子任务未编译”仅表示模块作者未重复启动检查，集中功能验证仍未运行。
