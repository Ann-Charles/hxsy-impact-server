# 聊天频道、消息收发与本地过滤

日期：2026-10-11。按用户截图研究频道和消息通路。本轮临时承担聊天模块静态研究，只新增研究记录与导航；不修改生产代码、资料库或运行服，不把静态分析记为实机验收。

同日续研已补齐[普通玩家回包与接收链](../../snapshots/20261016/protocols/chat-messages.18.0.1.58.md)，包括World/Zone的S52641不同布局和World密语。本文末尾“待验证”保留为初轮边界，以续研状态为准；广播及跨服按用户要求采用[本地自行定义策略](../../snapshots/20261016/project/chat-routing-policy.md)。

## 样本与验证

- Impact `18.0.1.58`，模块 `game.bin`，基址 `0x140000000`。
- 输入 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- MCP：`http://127.0.0.1:13336/mcp`；先执行 `uv run --frozen task ida:check`，随后经同端点核对模块、基址与完整输入哈希。没有使用 V15 证据。
- 原始任务、只读反编译及查询记录：`work/exports/impact58_21b311448cd9/channel-routing-20261011/`。
- 规范库：`work/runtime/sqlite/impact_client_18_0_1_58.db`；dataset 的游戏哈希与上述一致，资源索引 SHA-256 为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 查询 source_tables / source_layouts / field_dictionary / source_payloads 后，以原始 client_key 查询 source169 `data/db/T_TextIndex_cn.ini`。归档 payload 实算 SHA-256 与登记值均为 `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6`。本轮直接引用原列文本，没有改写字段字典的未验证状态或建立运行用副本。

`input-bridge.json` 首次大输出被 MCP 截断，仅用于定位；正文证据使用后续独立或有行号的 bounded 查询。`settings-locate.json` 中首次 VT 列表受 py_eval 作用域影响而重复错误地址，该部分弃用，以 `vt-save.json` 与 `config-bits.json` 重查结果为准。`db-labels.json` 查询 raw_text 得到 null，实际原列及来源证据使用 `db-labels-verified.json`、`db-source-verification.json`。

## 已确认：截图是每个聊天窗口的过滤配置

设置窗构建 `0x1405A4080` 从 `0x141730530` 的20项文本索引数组取标签，绑定 `/ConfigWnd/Checkbox` 系列控件。打开设置 `0x1405AEFF0` 按当前窗口 mask 恢复勾选；确认回调 `0x14059F3A0` 依次读取20个控件，将第 i 项置为 `1 << i`，保存到当前窗口对象 `+328`。

| 位号 | 文本 client_key | 设置名称 | 含义边界 |
| --- | --- | --- | --- |
| 0 | 113 | 一般频道 | 消息过滤 |
| 1 | 117 | 密语频道 | 消息过滤 |
| 2 | 114 | 队伍频道 | 消息过滤 |
| 3 | 115 | 公会频道 | 消息过滤 |
| 4 | 116 | 区域频道 | 消息过滤 |
| 5 | 120 | 世界频道 | 消息过滤 |
| 6 | 119 | 战场频道 | 消息过滤 |
| 7 | 4678 | 交易频道 | 消息过滤 |
| 8 | 2076 | 职业频道 | 消息过滤 |
| 9 | 5482 | 剧情频道 | 消息过滤 |
| 10 | 122 | 系统频道 | 消息过滤 |
| 11 | 4680 | 招募频道 | 消息过滤 |
| 12 | 124 | 获得经验 | 消息过滤 |
| 13 | 125 | 获得金钱 | 消息过滤 |
| 14 | 127 | 获得物品 | 消息过滤 |
| 15 | 128 | 造成伤害 | 消息过滤 |
| 16 | 129 | 受到伤害 | 消息过滤 |
| 17 | 4699 | 显示视窗 | 窗口显示控制，mask `0x20000` |
| 18 | 5483 | 关闭子频道 | 主窗口控制，mask `0x40000` |
| 19 | 9085 | 公会弹幕 | 特殊全局选项，配置对象 `+320` 的 bit0 |

位号依据控件绑定顺序，不直接按截图视觉行序猜测；尤其交易与战场不要互换。

公会弹幕虽然确认时参与 mask 汇总，打开设置时却从全局配置 bit0 读取，确认时也同步此全局位。不能把全部20项当成20个可发送的频道枚举。

确认后调用 `0x1405B9A80` 刷新显示；主窗口按 bit18 取反调用 `0x1405BB130`；`0x1405B8530` 将窗口名称和 mask 写入配置集合，并调用配置虚方法保存 `client.ini`。本轮所读确认链没有频道订阅消息发送。因此勾选控制本地显示，不能据此推导服务器停止发送该类消息。

证据：`labels-registration.json`、`checkbox-build.json`、`config-bits.json`、`filter-refresh.json`、`vt-save.json`。

## 已确认：消息进入窗口的通路

```text
S23855 reader 141082720 → handler 141168840
  → bridge 140414A20 → ChannelWnd event1
  → event dispatcher 1405ACDA0 → display 1405AFBF0
  → 遍历聊天窗口 → 检查窗口mask → 格式化及显示
```

S23855 的 literal body 是 `u8 channel + string16 text + u8 logFlag + u8 formatFlag + u32 textIndex`；后三项均0时无附加参数。已有布局证据见 [GM文本协议](../../snapshots/20261016/protocols/gm-chat.18.0.1.58.md)。本轮重读 bridge，确认 channel 原值放 event1 `+16`，dispatcher 以 u8 传给显示函数。

`0x1405AFBF0` 对值大于22的 channel 改为10。其最终窗口筛选使用 `_bittest(mask, effectiveChannel)`，并对有效类别18、19另有绕过该位检查的分支。另有17转5的显示分支。因此 **过滤位与网络类型有关联，但网络类型不能完整照搬这张20项UI表**，尤其17–19具有不同语义。0–16的普通显示分类可由上述直达路径对应表格。

dispatcher 的 event3 固定使用类别10；event7 走类别1的密语显示及 `WhisperWnd` 相关路径。普通玩家回包不能仅凭这些UI事件推定具体RMI身份、发送者名格式或actor字段。

证据：`bridge.json`、`mask-apply-codecs.json`、`display-mapping-bounded.json`、`channel-remap.json`、`input-channel-final.json`。

## 已确认：普通聊天与命令使用不同请求

输入总入口 `0x1405A0660`：未由本地命令处理的斜杠文本去掉 `/` 后调用 `0x1403B2000` 发送 C62137，已有GM沿用该支路。普通聊天走 `0x1403B19F0`；带特殊附加信息的输入分支走 `0x1403B1C00`。密语分支拆分目标名和正文，普通请求的 channel 低字节为1。

| 请求 | 当前注册身份 | 当前调用链 |
| --- | --- | --- |
| C52087 / `0xCB77` | Zone ordinal399，factory `0x1410B6B90` | `1403B19F0 → 14107EB40`；ID writer `140392040`；body writer `140385EA0` |
| C49717 / `0xC235` | Zone ordinal347，factory `0x1410B6CD0` | `1403B1C00 → 14107EB40`；ID writer `1403920A0`；body writer `140385F90` |
| C62137 / `0xF2B9` | Zone ordinal3 | 命令文本，见既有GM协议 |

编号由当前 `0x14114B8A0` 注册常量与不可变 `rmi-function-map.json` 对照确认；不能将聊天UI的频道号、Zone注册ordinal和wire ID混为一谈。

C52087 body 写入顺序：

```text
u8 channel
string16 targetName       // 普通聊天可为空；密语为拆出的目标
string16 text
u16 field80
u16 field82
u16 count
repeat count: u16 field0, u16 field8, u16 field10
```

对象偏移分别为 `+8 / +16 / +48 / +80 / +82 / +88(vector)`。两个u16及向量条目的完整业务语义待验证，不擅自命名为物品ID。普通输入所读路径使用 `FFFF/FFFF`，空附加列表时 count0；这不是所有频道通用的业务约束。

C49717 body：`u8 channel + string16 targetName + string16 text + u8 field9 + u16 field80 + u16 field82 + 两个float32`。发送构造取位置参数的前两个float，特殊类型、坐标轴及链接业务仍待验证。两种发送辅助函数都检查正文的客户端长度函数结果小于 `0x1000`，不能直接把它解释成服务端4096字节限制。

输入还有队伍、公会资格与发送间隔分支；世界相关分支会检查资源/物品并使用类型17，交易相关分支读取独立间隔参数。这里只确认客户端分支，服务端授权、消耗、距离、跨图/跨服转发仍没有当前官服证据，不把客户端预检直接作为服务端规则。

证据：`input-tail.json`、`senders-window.json`、`wire-wrappers.json`、`labels-registration.json`、`serializers-display-start.json`。

## 对现有服务端的影响与后续边界

已核对 `Protocol/ChannelTextPackets.cs`：`Literal` 固定写 channel0，GM输出和现有死亡奖励提示复用它。因此当前奖励文字受“一般频道”过滤；勾选“获得经验”并不会把 channel0 自动变成经验类别。系统文本分类10、经验分类12、金钱13、物品14可作为下一步公共编码器接入与实机验证目标；伤害15/16的消息来源还要与原生战斗回包生成日志的路径核对。

下一步实现宜复用公共文本编码器并显式选择已确认的显示分类；普通聊天单独接入 C52087 的解析、资格与收件人路由，不能把 `/gm` 文本处理器扩成所有频道广播。队伍、公会、区域、世界、交易、职业的收件人范围须分别取得当前证据或明确标为本地候选策略。

待验证：普通玩家聊天S2C完整回包及发送者身份；S41006实体说话与玩家频道回包的关系；频道17–22全部业务语义；物品/位置链接；离线密语错误；禁言/限流；跨图跨服范围；重登持久化和截图中各项实际显示。当前S41006已有独立场景说话记录，不能将其当作所有聊天广播的已确认出口。

验证范围为当前MCP静态调用链、注册表对照、规范库来源与原始payload哈希；没有运行全量检查、业务测试或实机收发。研究结论足以区分显示过滤、请求类型与服务端收件人路由，尚不代表完整聊天功能已实现。
