# 当前客户端聊天框与本地测试 GM 命令

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/gm.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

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

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/gm-chat.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
