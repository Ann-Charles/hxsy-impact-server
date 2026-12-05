# 加载后玩家输入标志

状态：输入门控、S63709 线格式及 flags 写入链已确认；本地消息已实现，用户已确认镜头与移动恢复。

样本为 Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，IDA 基址 `0x140000000`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本文地址均为该样本 VA。分析开始和各轮查询前执行 `uv run --frozen task ida:check`，代码核对仅通过 MCP。

## 已确认的输入阻断

用户复测 S8825 属性与移动 ACK 后，仍无法移动或用鼠标调整镜头。
客户端 GameControl `0x140317860` 在 `0x14031796C` 执行
`test byte [component+0x7A], 1`，`0x140317970` 非零即跳到返回路径。
这等价于 component+120 的 ActorFlags DWORD 含 `0x10000`。
`0x140317982` 检查的是另一个场景加载标志，不能把两个门控混为一处。

组件取得路径为玩家+2768 的 virtual +16 → `0x1404EED00` → `0x140477D00` → 自身玩家+80。
上述提前返回发生在镜头分派 `0x14031843C`（virtual +56 → `0x140455760`）和
键盘分派 `0x14031851F`（virtual +88 → `0x140455BB0`）之前，因此该标志能同时阻断两者。
它不只是 S65238 所确认的移动请求 pending 状态。

## S63709 字段与消费链

| Body 偏移 | 类型 | 消息对象偏移 | 用途 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | 现有 actor ID |
| 4 | 4 字节 | +36 | ActorFlags 位模式，按 u32 编码 |
| 8 | byte | +40 | 独立状态字段，官服观测为 4；完整业务语义未确认 |

Body 固定 9 字节，含 u16 消息号共 11 字节。注册 `0x141151B08`，constructor `0x14109F7D0`，
factory `0x1410DC920`；reader `0x141133270` 读取 u32、raw 4B、byte。
handler `0x14116D470` 先按 actor ID 的有符号正负分支更新网络缓存：
正 ID 经 `0x14108C1A0` 写缓存+96 的 flags 和 +489 的 byte；非正 ID 经 `0x14107C380`
写另一缓存+112 和 +52。这里没有按末尾 byte=4 选择输入路径，也未发现服务器时钟或输入 dt 写入。

随后 handler 调 primary bridge +672 → `0x14040CD40`，按 ID 查已有 actor；找不到就忽略，
不创建 actor，也不修改当前玩家 ID。自身 actor 的 virtual +144 由 vtable `0x1414C27D0`
定位到 `0x1403C7760`，再经 `0x1403491B0` → `0x1403EC350` 调自身+80 组件的 virtual +48。
组件 vtable `0x1414CC288` 的该槽为 `0x140471E20`；它将收到的完整 flags 替换到 component+120，
有变化时调用 `0x140529E50`。这一写入可以清掉输入门控的 `0x10000`。
该自身消费链未使用末尾 byte，不能据此给 byte 4 命名为输入解锁开关。

## 官服时序与本地修正

参考 PCAP SHA-256 `7b22b264666e499c141fdf15f2ff1c015a43d001d33e5be0ba0fe7a8f9878bce`。
已解密 stream 4 的安全核对结果如下，actor ID 仅核对是否为自身，不保存到公开记录：

| 序号 | 消息 | 自身 flags | 末尾 byte |
| ---: | --- | --- | ---: |
| 4 | S63709 | `0x01010000` | 4 |
| 141 | C15433 | 加载完成空请求 | — |
| 143 | S63709 | `0x01000000` | 4 |
| 199 | S8825 | 派生属性 | — |
| 291 | S55735 | MigrationDone | — |

前后 flags 恰好只差 `0x10000`。先前本地 S4038 使用 `0x01010000`，却没有发送加载后的
状态更新，因而一直保留输入阻断位。早期“63709 仅更新已有对象，可在最小阶段省略”的建议只确认了
它不负责创建玩家；该省略建议不适用于加载完成后的输入恢复。

本地在十二轮资料响应完成并收到 C15433 后，按认证角色 ID 发送 S63709，清掉现有 ActorFlags
中的 `0x10000` 并保留其他位，再按 S8825 → S55735 顺序发送，重复 C15433 不重发。
`ActorStatePackets.ControlFlags(actorId, flags, field4 = 4)` 编码该消息；它本身不擅自改 flags。
只修改本地服务端响应，不改客户端代码或跳过检查。

该因果链有静态输入分支、实际官服加载后状态变化和客户端 setter 三种证据支持。
用户已确认镜头与移动恢复；这不等于碰撞、广播或移动持久化已实现。
其他移动条件与派生属性边界见 [移动协议](../../snapshots/20261016/protocols/movement.md)及
[派生属性基线](../character/derived-stats-baseline.md)。

## 排除项与验证材料

S25526 的完整链是注册 `0x141153AD4` → reader `0x14113BC10` → handler `0x14116FDE0`
→ primary +1064 / `0x140412C50`。格式为 u16 类别、String、u16、u32 格式类型，非零格式类型后有
u16 count 与 String[]；桥接替换文本并派发 UI 377/379/1037，未直接设置玩家输入标志。
官服 #43 的 41B body 已严格解析，文本和参数内容未公开。

S26291 注册 `0x141158E67`，reader `0x14113E200`，handler `0x141178810`，
secondary +1200 / `0x14042B240`。按 u16 case 更新 actor+3784..3808，并通知 StationaryFight /
RankDamageWnd；已观测 case 2 和 case 0 的标量均为零。未发现它设置当前输入门控或全局时钟。

原始 MCP 证据在 `work/exports/18.0.1.58_21b311448cd9/`：`input-scene-63709-*`、
`input-scene-25526-*`、`input-scene-26291-*` 与 `input-camera-*`。
安全捕获摘要为 `input-gate-official-63709-safe.json` 和 `input-scene-25526-26291-capture-safe.json`。
`ActorStateProtocolTests` 使用独立 11B fixture、非对称合成 actor ID、完整 flags 和独立 byte 检查布局，
不复制官服原始 ID、账号、token 或字符串。
2026-10-07 21:08 的 `uv run --frozen task check` 全部通过，包含 12 组 C# 检查。
TCP 回归将持久 profile 的合成 flags 设为 `0x21010000`，验证 ready 只清加载位为
`0x21000000`，且 S63709 在 S8825 与 S55735 前发送，重复 ready 不重复发送这些状态。
21:09 已重启本地服和独立客户端。21:10:21 日志确认向本地角色发送 ready flags
`0x01000000`；21:10:27 起连续收到 C46982，客户端报告的源坐标持续变化，S65238 正常确认。
本轮日志为 `work/logs/20261007/local-server-210941-432.out.log`，已确认移动请求链恢复。
用户随后明确确认移动与镜头恢复；另一项仅锁移动的动作待响应问题见 [玩家动作](../../snapshots/20261016/protocols/player-actions.md)。
