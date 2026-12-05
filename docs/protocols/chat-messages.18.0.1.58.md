# 普通玩家聊天收发协议（Impact 18.0.1.58）

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/chat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 样本与证据

- 模块 `game.bin`，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 原证据查询先执行 `uv run --frozen task ida:check`；当时通过 `127.0.0.1:13336` 核对身份，再只读查询 factory、reader、handler、虚表与 UI 桥。
- 原证据文件：`work/exports/impact58_21b311448cd9/chat-receive-20261011/`；上轮请求及 UI 原件见[频道研究](../history/implementation/character/chat-channel-routing-20261011.md)。
- 编号对照当前不可变 `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json`；wire ID 来源状态为静态注册表模拟，尚未抓包确认。
- 下文地址均为本样本 VA。包体不含消息 ID；整数 little-endian，`string16` 沿用当前字符串 codec。对象偏移不是线偏移。

## 连接与身份

| 方向 / 连接 | wire ID | ordinal | factory | reader / writer | handler / 输入辅助 |
| --- | --- | --- | --- | --- | --- |
| C→S Zone | 52087 | 399 | `1410B6B90` | `140385EA0` writer | `1403B19F0` |
| C→S Zone | 49717 | 347 | `1410B6CD0` | `140385F90` writer | `1403B1C00` |
| S→C Zone | 41006 | 419 | `1410EA5B0` | `14113B9A0` | `14116C1C0` |
| S→C Zone | 52641 | 477 | `1410D2620` | `14112BAF0`，thunk `14112BAE0` | `14116DB60` |
| S→C World | 52641 | 66 | `141183F90` | `14043F820`，thunk `14043F814` | `14119AA50` |
| S→C World | 6340 | 64 | `1411883E0` | `1411944F0`，thunk `1411944DC` | `14119B870` |
| S→C World | 26258 | 122 | `141188550` | `141194590`，thunk `14119457C` | `1411A2210` |
| S→C Zone | 23855 | 417 | `1410EFF60` | `141082720` | `141168840` |

**S52641 不能仅按 wire ID 选择编码器：World 与 Zone 的包体不同。** World/Zone 是连接和注册表域，不是 UI 中的“世界频道/区域频道”。普通密语从 Zone 请求、从 World 回包，不能假定响应一定沿请求连接返回。

## C→S：普通文本与附加位置

```text
C52087:
  u8 channel
  string16 targetName
  string16 text
  u16 object80
  u16 object82
  u16 count
  count * (u16 entry0, u16 entry8, u16 entry10)

C49717:
  u8 channel
  string16 targetName
  string16 text
  u8 object9
  u16 object80
  u16 object82
  f32 coordinate0
  f32 coordinate1
```

输入总入口 `1405A0660`。密语拆目标与正文并使用 channel1；未被本地处理的斜杠命令去掉 `/`，另走 C62137。世界相关输入存在类型17及资源/物品预检；不能认为 UI 世界位5等于客户端一定发送 channel5。物品附加字段、位置类型和坐标轴语义仍待验证，不将未知字段重命名成物品ID或地图ID。

## S41006：依赖场景角色的说话

```text
u32 actorId          // object32
u8 kind              // object88
string16 text        // object40
u32 object120
u32 attachmentLength // object72
bytes[attachmentLength]
u32 textIndex        // object92
if textIndex != 0: indexed-text parameter vector
```

链：`14116C1C0 → qword_141F5E010.vfunc+0 → 140445250`。桥通过 `140316C30` 查场景角色，从角色虚方法取名字；角色类型7/15分支的纯文字调用 `140446690`，拼接名字与正文后发送 `ChannelWnd event1`，显示分类0。另有头顶文字 `14047AE60` 与其他生物类型分支。

因此 S41006 不只是怪物台词包，也有玩家说话通路；不能用它给未在接收者场景中注册的远方玩家充当通用公共聊天回包。kind 的全部枚举未确认，现有 `SceneScriptPackets.MonsterSay` 的候选 kind9 不应直接复用为玩家发言。

## S52641：显式发送者名的公共频道

```text
World:
  u8 channel                // object32
  string16 senderName       // object40
  string16 text             // object72
  u32 attachmentLength      // object104
  bytes[attachmentLength]
  u32 textIndex             // object120
  if textIndex != 0: indexed-text parameter vector

Zone:
  u8 channel                // object32
  string16 senderName       // object40
  string16 text             // object72
  u32 object104
  u8 nameOverrideFlag       // object152
  u32 nameTemplateId        // object156
  u32 attachmentLength      // object108
  bytes[attachmentLength]
  u32 textIndex             // object120
  if textIndex != 0: indexed-text parameter vector
```

Zone 链：`14116DB60 → vfunc+24 → 14043E170`。带名字段直接拼接 `name: text`，不依赖发言者 actor；可按 object152/156 从生物资料取显示名。正文可以为 literal 或索引格式文本；有附件时转 `ChannelWnd event18`，无附件时转 event1/channel。

World 链：`14119AA50 → vfunc+48 → 14044ABF0`。连接状态 `14107E670` 不满足立即执行条件时，克隆事件交给 `14107EBE0`；桥还有 UI/context 未就绪时的缓存支路。纯文本同样进入 event1；类型21有特殊表现，不能与普通文本一概处理。

两条链存在按发送者名字过滤的入口，包括 `1404CFA40`、`1404CFF10`。当前确认它们查询本地名字集合；集合的完整来源和黑名单/临时屏蔽差异未闭环，不臆测成服务器订阅状态。

纯文字候选：World 使用 `channel,name,text,u32(0),u32(0)`；Zone 额外字段以0关闭附加显示。需分别作 codec 和客户端实测，不能只改消息编号复用字节数组。

## S6340：普通密语

```text
string16 senderName        // object32
string16 recipientName     // object64
string16 text              // object96
u32 attachmentLength       // object128
bytes[attachmentLength]
u8 presentationType        // object144
```

`14119B870 → vfunc+40 → 14044DCC0`。纯文本桥比较 senderName 与本地角色名：

- 相等：显示“我发给 recipientName”，event7 的 incoming=0。
- 不等：显示“senderName 发给我”，incoming=1，并触发通知。
- 同时通知 `ChannelWnd` 与 `WhisperWnd`；附件分支另走 event18。

`1405ACDA0 case7` 固定显示分类1；event 参数的 presentationType==18另有特殊显示。末尾类型不决定收发方向，不可随意当布尔值；全部类型语义待验证。失败提示与成功回显分开处理，不能发送一次带 senderName 的公共频道文本替代密语。

## S26258：位置密语

```text
string16 senderName
string16 recipientName
string16 text
u8 object128
u16 object130
u16 object132
f32 coordinate0            // object136，reader以原始u32搬运
f32 coordinate1            // object140
u8 presentationType        // object144
```

`1411A2210 → vfunc+72 → 14044E030`；桥受 feature108 开关控制，先发送链接相关 event1240..1243，再按发送者与自身名字比较生成 event7。字段布局已确认，位置类型、两项u16的资料键和坐标轴未确认，暂不定义生产语义。

## S23855 与 UI 过滤

S23855 是分类文本输出，不带独立 senderName：`u8 channel,string16 text,u8 logFlag,u8 formatFlag,u32 textIndex`，index非零还有格式参数。literal 使用后3项0。系统/错误/奖励提示应走公共分类文本出口；普通密语、带身份的公共聊天不应拼字符串全部塞进该包。

所有入口最终经过聊天窗本地 mask。截图的勾选不会自动形成服务器频道订阅；本地显示过滤与服务端收件人集合是两层规则。细节见[初轮研究](../history/implementation/character/chat-channel-routing-20261011.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/chat-messages.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
