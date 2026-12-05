# 当前客户端聊天框与本地测试 GM 命令

日期2026-10-10。已确认当前原生文本请求/输出布局和静态消费者；本地GM命令策略及定向TCP已接入，
真实客户端输入、文本可见性与生命/死亡/复活画面仍待用户验证。

## 样本与证据边界

Impact18.0.1.58，game.bin，image base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
开始前 `uv run --frozen task ida:check` 确认13336正常，所有查询断言上述实际模块、基址及完整输入哈希。
任务和原件位于 `work/exports/impact58_21b311448cd9/gm-chat-20261010/`。
初期跨版本进度中的TextCommand/TextOutput候选只用于找函数；下面结论都由当前客户端MCP与当前不可变注册map确认。
不将V15类名或旧编号视为当前协议证据。

首次job-strings因单项JSON未包装数组，在本地读任务层失败；v2重新查询通过。
`chat-input.json`、`chat-display.json` MCP输出截断，已按其_meta提供的同端点 `/output/` URL
分别保存 `chat-input-full.json`、`chat-display-full.json`。使用完整MCP下载原件和有明确行号的
`chat-input-bounded.json`，不用截断stdout作为证据，也没有读取IDA数据库或绕过MCP。
注册map `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json` SHA-256
`ddca9bbb72e143d8ae63eebdca81b0bf5c079d0629889d1a9d5374aa97b27c40` 保持不变。

## 已确认：聊天输入去掉斜杠后发送 C62137

`1405A0660` 的713–751行先判断首字节47(`/`)；`1405AF220` 只在此路径处理本地 `/batch` 等命令。
未被本地消费时，732行复制 `[text+1,length-1]`，749行调用 `1403B2000`。
所以在游戏输入 `/gm hp 100`，服务端收到的文本为 `gm hp 100`。

`1403B2000` 把文本放对象+16，创建同 `1410CA830` factory 的对象，调用 `14107EB40` 发送。
`1403989C0` 写 `word_14174C144` 的u16编号，再调用primary `140389030`，后者仅将对象+16
经 `141022D90` 写string16。后者先写u16字节长度再写string字节，不含终止0。
`14114B8A0` 注册函数2034行对该编号使用 `0xF2B9` / 62137；与当前Zone:3/factory RVA `0x10ca830` 一致。
证据 `chat-routes.json`、`chat-sender.json`、`chat-exact.json`、`chat-input-full.json`、`chat-display-full.json`。

body仅 `string16 text`；以 `gm hp 21` 为例，含ID的完整消息为
`B9 F2 08 00 67 6D 20 68 70 20 32 31`。编码字符集沿用项目当前UTF-8。

## 已确认：S23855 的 literal 输出分支

当前Zone:417/factory `1410EFF60`（RVA `0x10eff60`），wire23855。
reader wrapper `141082708` → `141082720`，handler `141168840` → primary bridge+552 → `140414A20`。
primary对象从 `140404360` 的最终vtable `1414C4BD0` 查询；构造时先设的基类vtable不能当作最终bridge表。

| body顺序 | 类型 | 对象偏移 | 当前证据与本地输出 |
| --- | --- | --- | --- |
| 0 | u8 | +64 | 传入ChannelWnd event1的channel值，本地0；全部channel名未确认 |
| 1 | string16 | +32 | 原始文本 |
| 字符串后 | u8 | +65 | 非0触发已读main.log分支；本地0 |
| 后一字节 | u8 | +96 | 非0走参数格式化分支；本地0 |
| 最后 | u32 | +68 | 非0取资源模板并读取参数向量；本地0 |

reader只有+96或+68非0才读附加参数向量；全0时body到此结束。
bridge literal分支把字符串、+64 channel值发到 `ChannelWnd` event1；不需要actor查找或实体说话对象。
本地文本带 `[GM]` 前缀，不使用资源模板替换标记，也不调用另外研究的S41006实体说话路径。
证据 `text-output.json`、`text-output-contract.json`、`text-output-consumer.json`。
`[GM] OK` 输出的完整fixture为 `2F5D0007005B474D5D204F4B000000000000`，18字节。
纯文本布局确认不代表其它channel、资源格式化参数和所有文本输出业务已完成。

## 本地实现、定向验证与待实机

游戏输入 `/gm help`、`hp N`、`hppct N`、`heal`、`damage N`、`kill`、`revive`、`status`。
详细用法见 [GM工作台与测试命令](../project/gm-console.md)。这些是本地测试策略，不声明官服使用相同语法或权限。
请求只能影响当前认证角色，不能在聊天文本中覆盖目标；返回消息只发当前连接，不广播。
`ZoneSession.HandleCoreAsync` 已持有operationGate，调用共用 `ExecuteGmCoreAsync`，避免再次等待同一锁。
辅助HTTP入口使用外层 `ExecuteGmAsync` 持锁后调用同一core，游戏聊天操作无需终端或GM网页。
HP事务及已有死亡/附近复活路径、恢复一致性沿用，未知命令或参数返回聊天错误。

`LocalGmCommandTests` 使用两个合成角色、SQLite和实际RSA/RC4 TCP，客户端peer发送C62137，
服务器Receive后走真实Zone dispatcher，再用独立字节偏移检查S23855和严格UTF-8。
覆盖去斜杠文本、兼容带斜杠文本、帮助、HP/比例/满血/扣血/死亡/1HP附近复活、状态、
禁止其它角色目标、缺值拒绝，以及共用HTTP边界和持续恢复不覆盖GM改血。
最终 `work/logs/20261010/gm-test-commands/chat-directed.log` exit0，独立构建0警告/0错误；
新消息只做RMI登记定向验证，没有全量回归。
真实游戏聊天显示、死亡窗口和实际生命显示待用户复测，不能把合成TCP成功登记为实机通过。
