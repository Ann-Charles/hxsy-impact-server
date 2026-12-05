# 源神小助手显示门控

日期：2026-10-08。状态：名称、设置位和客户端显示门控已确认；本地恢复及实机表现待验证。

## 样本与验证方式

- 客户端版本：18.0.1.58，模块 `game.bin`。
- SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 先执行 `uv run --frozen task ida:check`，再通过固定端点
  `http://127.0.0.1:13336/mcp` 查询当前会话哈希、字符串引用与反编译。
- 静态文字先查询当前只读资料库
  `work/runtime/sqlite/impact_client_18_0_1_58.db` 的来源、字段字典和资料表。
- 本轮原始 MCP 输出放 `work/exports/assistant-20261008/`；未修改客户端、SDK、配置或服务端。

## 已确认

当前 `T_TextIndex_cn.ini` 的客户端原键 6047 为“源神小助手”，6048 为
“关闭、开启源神小助手的提示讯息。”。字段来自 `text_text_index_cn.field_002`；
字典仍标注该字段为 `unverified`，本轮仅确认这两条实际文字及其界面引用。

| 当前样本 VA / RVA | 证据 |
| --- | --- |
| `0x1406155E0` / `0x6155E0` | 设置界面将 `/TabSetting/LiHelperCheckBox` 绑定到成员索引 254，标签/提示分别使用 6047/6048 |
| `0x140305FB0` / `0x305FB0` | 保存 `EudemonLiHelper` 为设置对象 `+319` 的 bit 3；保存 `NoEudemonHello` 为 `+320` 的 bit 1 |
| `0x14084EBF0` / `0x84EBF0` | `EudemonHelloWnd` 的事件 1001 在 `+320 & 2` 非零时直接返回；进入显示路径后，成员 `+496` 的显隐要求能力 36 非零且 `+319 & 8` 非零 |
| `0x14107A030` / `0x107A030` | 查询全局能力键；36 属于有效键范围 |
| `0x141079DD0` / `0x1079DD0` | 能力键缺失时插入值为 0 的记录 |
| `0x14040CDA0` / `0x40CDA0` | 服务端全局能力更新写入助手路径使用的同一单例 `qword_141749668` |
| `0x14084E6A0` / `0x84E6A0` | 窗口显示还需要从角色运行状态取得有效源神对象；未取得时返回 0 |

本轮只读检查到官方安装目录及现有本地副本的 `client.ini` 均含
`EudemonLiHelper=0`、`NoEudemonHello=1`。这只说明当前磁盘配置，
不代表用户先前官服会话的配置，也不能替代运行中内存状态验证。

本地 `CharacterPackets.Complete()` 与 `GlobalPropertyPackets.InitialCapabilities()`
目前仅提供能力键 2 和 133，没有 36。按当前客户端缺省行为，36 的查询结果为 0。
因此现有本地初始化及磁盘设置都不满足助手提示的已确认显示条件。

## 推测与待验证

- 当前证据指向游戏内设置、全局能力及源神运行状态；没有发现“必须由官方加载器启动”这一要求。
  未对全部启动路径作穷尽分析，不把没有发现要求写成所有情况下的绝对结论。
- SDK 的 `Native_ShowAIHelp` 名字不能作为源神小助手的依赖证据。
  已确认的源神小助手标签直接对应游戏设置复选框；本轮显示链未关联到该 SDK 接口。
- 仅开启 `EudemonLiHelper` 不足以证明恢复：仍有源神问候开关、能力 36、
  角色状态、时间与有效源神对象等条件。能力 36 的其他消费者及官服具体值未完整验证。
- 若后续恢复，先核对同版本官服初始化与源神状态，再按授权修改独立运行副本和本地能力策略，
  保留能力 2/133；恢复结果须由真实客户端确认。

主要原始证据：`settings-helper-snippet-2.json`、`hello-config-save.json`、
`hello-events.json`、`helper-hello-create.json`、`global-capability-missing.json`、
`global-map-singleton.json`。
