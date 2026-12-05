# buff 到期后最后图标残留与闪烁

日期：2026-10-10。用户反馈有限 buff 的倒计时结束后图标不消失、一直闪烁，截图为红色药水图标。以下修复覆盖本地持续 HP 药水，以及已接入通知的通用技能、狂怒和复活清理；不表示全部 buff 宏已实现或真实客户端已验收。

## 当前样本与证据

Impact `18.0.1.58`，模块 `game.bin`，image base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。本轮先执行 `uv run --frozen task ida:check`，仅通过 `http://127.0.0.1:13336/mcp` 查询，每份任务断言模块、基址及完整哈希。检查日志为 `work/logs/20261010/buff-expiry-ida-check.log`；原始输出位于 `work/exports/impact58_21b311448cd9/buff-expiry-20261010/`。全部地址为本样本 VA，不使用 V15 证明当前消息。

已有持续恢复业务继续使用合格只读 Catalog 和规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`；资料索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本批没有重新导出资料作为另一数据源，也未修改客户端副本。

旧运行日志中存在药水 10534 / 效果 35001 的正确到期删除，例如 `work/logs/20261010/local-server-105439-970.out.log` 的 12:37:24.406 添加及 12:37:34.543 删除。因此不能把最初截图直接归因为服务器根本没有执行到期。最初截图文件时间早于 13:15 运行更新；随后用户对 13:41 新副本的复测仍失败，另见本文末尾，不能用最初截图时间否定后续反馈。

## 已确认：最后集合为空时 UI 保留旧计数

S28356 的 reader `141130390`、bridge `140409E70`、helper `1403EC0C0`、删除器 `1404CCAC0` 完整复核结果见 `remove-native.json`。它匹配 effect / source 删除 `PlayerData+1856` 主集合，删除空的外层 group0，并无条件删除同 effect 的 `+1872` 次索引。

BuffWnd 事件处理 `140746E10` 的 event17 仅将 dirty byte `+2580` 置 1。tick `140747EA0` 调用 `140748DE0`，但后者只有找到 group0 时才更新 WORD `+2560/+2562` 的显示数量。删除最后一个效果后找不到 group0，旧数量仍保留，几何刷新继续使用旧图标。`window-callers.json` 和 `empty-group-ui.json` 保存上述完整消费者；初期大函数的局部窗口不作为完整函数证据。

同一事件处理器的 event230，在本 actor 的外层集合 count `PlayerData+1864` 为 0 时明确隐藏窗口、清图标列表并将列表状态复位；有其他有效 group 时只触发重新构建。这解释了为何倒计时已经结束，最后图标仍处于闪烁提示。

## 已确认：S28336 的刷新合同

同版注册为 Zone:580 / S28336（原值 `0x6EB0`），factory `1410D6F60`，注册调用 `141153688`，ID 存储 `141153692` / `word_141F5EBE8`。完整注册 map 与本轮 MCP 一致。

reader wrapper `14113031C` → `141130330`，handler `14116FB20` → primary bridge `+744` / `14040A2D0` → `1403EC1E0` / `1404CD0D0`。该删除器只删除 `+1872` 次索引的同 effect；S28356 已做这一步，顺序补发具有幂等效果，不删除 `+1856` 中其他仍有效 buff。bridge 随后向自身 BuffWnd、BuffSelfTimeWnd 等发送 event230。

| Body 偏移 | 位宽 | 对象偏移 | 已确认内容 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | actor ID |
| 4 | u32 | +36 | effect ID |
| 8 | byte | +40 | 字节，完整业务语义未确认；本地沿用移除 revision |
| 9 | u32 | +44 | 附带 DWORD，完整业务语义未确认；本地 0 |

body 13 / 含 ID 15 字节，严格读到 EOF。证据为 `channel-dispatch.json`、`channel-message-vtable.json`、`channel-wire-proof.json`、`channel-reader-body.json`、`reset-contracts.json` 和 `group-refresh.json`。不能将 S28336 独立当作主 buff 的驱散消息，也不能把两个 opaque 字段命名成已经确认的游戏属性。

附带 ChannelWnd event21 的消费者也作了定向核查：`off_1414D3CF8+32` 指向 `1405ACDA0`；其低事件分派没有 case21，进入 default 直接 return1，没有停止另一状态或读取 opaque0 的逻辑。证据为 `channel-ui-vtable.json`、`channel-event-branches.json` 和 `channel-event-default.json`，这些是1251行函数的明确局部窗口，不声称完整导出。最初查询所有 ChannelWnd 引用过大，py_eval 的60秒执行期限超时且 stdout 截断；该结果 `channel-ui.json` 不作为结论依据。MCP握手正常，随后改为有界查询通过；没有绕过 MCP 或将该执行超时冒称连接握手失败。

正式采用的12份MCP输出逐份检查 toolError / stderr / stdout JSON，均通过；输出字节数与 SHA-256 保存在同目录 `evidence-manifest.json`，失败的宽查询明确排除。本地 Remove 合同仍限普通group0，此修复不声称所有特殊分组的显示与删除已闭合。

## 实现与定向验证

`BuffPackets.RemoveWithPresentationRefresh(actorId,effectId,sourceKey,revision)` 编码顺序 `[S28356,S28336]`，保留原 source-aware Remove API 和字节格式。药水 `ZoneSession.SynchronizeItemBuffsAsync` 只在提交到期后发送同一 actor / effect / source 的通知对，之后清本连接已显示记录；刷新仍使用原 S17501。

战斗负责人将同一通知对接入通用效果到期 / 来源迁移、狂怒撤销 / 替档、复活清理及延迟过期渲染。来源迁移与替档顺序为旧删除、原生刷新、新添加；第二消息不增加另一份 revision。业务范围及验证见 [buff 协议的通用战斗接线](../../snapshots/20261016/protocols/buffs.md#最后图标残留修复的通用战斗接线2026-10-10)。

本模块独立构建 `work/build/buff-expiry-20261010/` 为 0 warning / 0 error，日志 `work/logs/20261010/buff-expiry-build.log`。仅执行已登记 `BuffProtocolTests` 与 `ItemBuffSessionTests` 两组，日志 `work/logs/20261010/buff-expiry-directed-tests.log`，exit 0。新增独立原生 reader 的 15 字节精确 fixture；真实 SQLite / TCP / 250ms 恢复计时器的自然到期用例验证先移除后刷新、相同身份及 revision、持久恢复记录已过期且不重复发送。旧剩余时间恢复、同 effect 刷新及 HP 权威提交同组通过。

战斗负责人独立编译 0 warning / 0 error，通知帧、通用技能 TCP、狂怒 TCP 和 SQLite 完整复活四组通过，日志 `work/tmp/buff-removal-combat-20261010/build-r1.log`、`test-r1.log`。覆盖多观察连接、本人隔离、替档 / 来源迁移、自然到期、复活最后 buff 清理及裁剪恢复。没有执行全量检查或修改公共测试入口。

## 待验证与运行更新

真实客户端画面仍需重登后使用药水等待自然到期；同时保留另一有效 buff 时，应只消失已过期图标。协议消费者、持久到期和实际 TCP 顺序证据不能替代这次画面复测。本次统一运行更新已完成，身份与一致性核查见下节。

## 已确认：RMI登记与运行更新（2026-10-10 13:41）

总负责人将Zone:580/S28336登记为`BuffRemovalPresentationRefresh`，factory RVA `0x10d6f60`，
wireStatus confirmed、semanticStatus partial、clientValidation pending。body8的Field40及body9的Field44
保持unknown，不能因本地沿用revision/0就将完整业务语义确认。
不可变1140注册map SHA-256 `ddca9bbb72e143d8ae63eebdca81b0bf5c079d0629889d1a9d5374aa97b27c40`
已核对，126条现有语义注解均与原始channel/ordinal/wireId/factory吻合。
工作台增加效果分类项，将药水、通用技能和狂怒既有移除步骤关联Zone:580，仍为20条链。

药水两组和战斗四组已通过的定向结果沿用，没有重复执行。
本次只对新增元数据执行公共`RmiCatalogTests`一个注册组，exit0；同时核对当前身份及两个尾字段unknown。
独立构建0警告/0错误，395份源码/测试/项目输入在构建前后及运行更新后指纹一致。
日志为`work/logs/20261010/buff-expiry-runtime/build.log`、`rmi-directed.log`、
`source-before.json`、`source-after.json`。限定修改文件格式检查通过，未执行全量检查、提交或推送。

| 项目 | 本次运行核查结果 |
| --- | --- |
| 新服务 | PID19348，2026-10-10 13:41:45 +08:00启动，13:42:05 ready |
| 运行DLL | `work/runtime/server/baac31681daa4937a7b2fd187fad80f1/Impact.Server.dll` |
| DLL SHA-256 | `81358f5e8514001e787838790f795d97e0ad1ac72db9cb8d29dfcdbc33222ce0` |
| 启动日志 | `work/logs/20261010/local-server-134145-863.out.log`，对应stderr核查时0字节 |
| 监听 | 同一PID在127.0.0.1监听6545/6546/6547/6548 |
| 业务库 | schema12保持，27表结构及完整行摘要前后一致；quick_check与foreign_key_check通过 |
| 一致备份 | `work/runtime/sqlite/backups/buff-expiry-runtime-20261010.impact.db` |
| 备份SHA-256 | `f1e9be87bdfd339f97748063b9ef59b9a191993f568d761d0ba209dce0529c2c` |

旧PID52820/13:15快照经命令行核对后停止，在停止状态下对真实业务库取一致备份。
随后从独立构建复制固定快照并启动，保留既有面板比例与复活接线；没有手工调整角色HP、物品或状态。
就绪后才取数据库摘要比较，不将后台启动命令返回当作ready。原件为同日志目录的
`startup-ready.json`和`runtime-ready.json`，逐表摘要在`work/tmp/buff-expiry-runtime-20261010/`。
这些PID/监听记录描述核查时刻，不保证后续进程仍存活。

当前已可重登复测药水自然到期，以及另一buff仍有效时仅移除过期图标；真实画面尚未登记通过。
本模块另对上述运行 DLL 作只读 codec 调用，确认实际快照存在新 API，返回 S28356 / S28336 的23 / 15字节顺序对及相同字节9；同PID四端口监听再次确认。结果为 `work/exports/impact58_21b311448cd9/buff-expiry-20261010/runtime-removal-contract.json`，没有连接在线角色或修改数据库。初版 PowerShell 直接索引编译器只读集合不可用，改为其显式 IReadOnlyList / IReadOnlyCollection 接口的反射读取后通过；该辅助探针不替代客户端画面验收。
按用户最新协作要求结果直接记录，不发送例行聊天回执或重复集成请求。

## 13:41 副本实机失败与 14:05 药水时序候选更新

用户反馈“更新到最新了吗？我测试了还是没消失”。核对进程命令行、启动时间及运行 DLL 哈希，
用户测试的确是上述 PID19348 / `81358f5e…` 副本。对应日志在 13:49:38.659 添加药水10534 / 效果35001，
13:49:48.684898 已删除，恢复效果数回到0；随后仍有正常攻击和移动。
因此 13:41 的紧邻通知对没有解决用户所见的最后图标残留，不能归因为没更新，也不能登记实机通过。

本轮重新检查 MCP13336，任务仍断言本文完整 Impact 样本哈希、模块及基址。
原件位于 `work/exports/impact58_21b311448cd9/buff-expiry-retest-20261010/` 的
`native-retest.json`、`counter-writes.json`，相应查询 job 同目录保留。
已确认 `140746E10` 的 event230 空集合分支虽隐藏窗口并清列表，却没有清 dirty `+2580`
或 WORD 缓存 `+2560/+2562`。若紧邻 S28356 后立即 S28336，下一轮 `140747EA0`
仍会消费 event17 留下的 dirty，调用 `140748DE0`；group0 缺失时保留旧数量，
数量为正且窗口隐藏时调用 `14057B700` 再显示。
这是当前消费者代码确认的可发生顺序，与用户反馈吻合；未观测客户端帧序，不能声称已实机证明具体调度。

本轮仅修改药水路径：提交到期后先发送 S28356，同一连接保存 effect / 原 revision 与最早刷新时间，
在现有恢复计时器的后续轮次发送 S28336，最短间隔策略为250ms。
该间隔是本地候选时序策略，不是已确认的协议字段或客户端帧耗时保证。
不在 operationGate 中等待，不新增后台任务；没有下一次回血也仍处理到期刷新队列。
同 effect 重加会取消尚未发送的旧刷新，避免 S28336 删除新实例的次索引；场景租约失效时丢弃队列。
两个消息使用同一 actor / effect / revision，不增加第二次 revision。
`BuffPackets.RemovalPresentationRefresh` 提供独立编码；原通知对 API 保持不变。
通用技能、Fury 和复活的紧邻通知对在本轮没有改动，其画面与时序效果仍待各自实机核对。

仅运行公共入口已登记的 `BuffProtocolTests`、`ItemBuffSessionTests` 两组，exit0；
自然到期测试通过真实 TCP 独立收包时钟约束删除与刷新间隔不少于100ms，
并继续检查顺序、身份、持久到期及无重复发送。
新增删除后立即重加同效果的用例，跨后续计时器轮次确认不发送旧 S28336；
旧重连剩余时长、同效果刷新、HP提交用例同组通过。
独立构建0警告/0错误，日志为 `work/logs/20261010/buff-expiry-retest/build.log`、`directed-tests.log`。
395份本次构建输入在验证与运行更新前后指纹一致；只检查修改文件格式，没有跑全量、提交或推送。

| 项目 | 第二次运行更新核查结果 |
| --- | --- |
| 新服务 | PID40708，2026-10-10 14:04:53 +08:00启动，14:05:16 ready |
| 运行 DLL | `work/runtime/server/2141edaa78584754b673cf18b13a348a/Impact.Server.dll` |
| DLL SHA-256 | `7e237dadfcf9d94830c59646b7c5c1731f5972030406664357497d326fb15389` |
| 启动日志 | `work/logs/20261010/local-server-140453-631.out.log`；对应stderr核查时0字节 |
| 监听 | 同一PID在127.0.0.1监听6545/6546/6547/6548 |
| 业务库 | schema12及27表结构、完整行摘要保持；quick_check / foreign_key_check通过 |
| 一致备份 | `work/runtime/sqlite/backups/buff-expiry-retest-20261010.impact.db` |
| 备份 SHA-256 | `63339d611d008c2901e66c91fd771951939ffb46a3de5714129bb7f70d7affce` |

旧服务停止后备份，从本次独立构建复制新固定快照，再启动并核查真实监听；就绪后才比较业务库。
原件为同日志目录 `startup-ready.json`、`runtime-ready.json`、`source-before.json`、`source-after.json`，
逐表摘要位于 `work/tmp/buff-expiry-retest-20261010/`。没有手工改角色HP、物品或恢复状态。
本次 `clientVerified=false`：需重登使用药水等自然到期，另验证到期后立即重加及有其它有效buff时的显示。
定向 TCP 测试不能替代最后图标的真实画面验收。


2026-10-10 后续实施：物品恢复、普通战斗与 Fury 已统一来源快照和生命周期显示出口，
原生 sourceKey 移除后恢复其他存活来源的次索引；最后移除统一后续轮次250ms清理，同 effect 重加取消旧刷新。
持久 tick 和战斗事务保留，已撤销战斗/Fury 的紧邻清理接线。当前实现、定向验证和运行身份见
[Buff生命周期整合记录](buff-lifecycle-integration-20261010.md)。上述较早批次的通知时序和运行身份保留为历史；实机仍待验。
