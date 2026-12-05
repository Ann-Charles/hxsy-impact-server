# 自角色 HUD 刷新

> 2026-10-09 文档校正：本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见[当前状态](../../snapshots/20261016/project/status.md)与[资料库约定](../../snapshots/20261016/project/client-reference-database.md)。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。

状态：HUD 刷新入口、S53742 属性增量和后期 World S63789 能力表刷新链已通过 MCP 确认。
22:08 检查后的真实客户端复测中，用户确认零增量策略仍未修好左上角。
新旧官服抓包均含玩家/UI 建立后的 S63789；本地已新增最小能力表编码。23:50–23:51 实机中
已收到 C22971 并发送 S63789，用户随后再次确认左上角仍未修好，能力表通知方案尚未达到目标。
后续定位 S4038 +844 的 HUD 面板资源编号遗漏，按默认 ID1 修正后，
2026-10-08 00:09 用户明确确认左上角姓名、职业、等级和血量均正常，HUD显示已通过实机验证。

样本为 Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，IDA 基址
`0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本轮分析前执行 `uv run --frozen task ida:check`，握手通过；所有代码查询仅通过 IDA MCP。
下列地址仅适用于该样本，不引用老版或 `.57` 地址。

## 已确认的刷新入口与时序

本轮后续定位到 `0x140630960` 在写姓名、等级、HP 控件前，会查询玩家 +3210 的 C_Panel 资源编号；
缺项即在 `0x140631210` 返回。本地 S4038 对象 +844 固定0，复制到此处；C_Panel 没有 ID0。
两官服完整读器核对都为1，当前静态表也明确 ID1 是 `panel0000` / 角色初始默认面板。
该遗漏已接入 `CharacterInitialProfile.HudPanelId` 与 S4038 编码，既有 JSON 缺项采用默认1；
完整字段/表/时序与实机结果见 [HUD 面板资源缺项](self-hud-panel-resource.md)。

用户截图中的左上角 HUD 保留占位姓名、`99999999` HP 和错误等级，而人物面板已显示正确姓名、
等级 1、HP 362/351 和三项 100%。这说明角色数据已经能够被人物面板读取，不能据此重建角色或
重复发送 S8383。

HUD 窗口为 `MiniInfoCharacter`，名称对象位于 VA `0x141F4CFE0`。
其事件处理器 `0x14062E5B0` 在收到 UI 事件 1004 时调用 `0x140630960`，读取当前玩家并刷新
等级、姓名和 HP 等控件。该入口不要求新的完整角色快照。

S8383 激活桥 `0x14040AA90` 先在 `0x14040AC20` 调用 `0x1403E0E70` 创建玩家，再在
`0x14040AC35` 调用 GameUI 加载入口 `0x14054CBD0` → `0x140583D90`。
HUD 构造函数 `0x14062B5E0` 绑定显示控件并更新头像，没有调用完整刷新函数 `0x140630960`。
GameUI 加载器虽发送一次 1004，但目标是另一窗口名称对象 `0x141F4CFC0`，不是 HUD。

初期 World S60647 stage 2 的处理器是 `0x140418DF0`，它会替换全局能力表，**没有调用**
后期能力资料桥 `0x14040CDA0`，也没有向 HUD 发送 1004。此前将这两条处理链关联为一次
早期 HUD 通知的判断有误，本轮按消息注册、vtable 和实际调用者纠正。

真正调用 `0x14040CDA0` 的是 **World S63789**，它在玩家/UI 建立后重新发送能力表并触发 HUD。
UI 路由 `0x14056DDE0` 对 1004 不创建缺失的窗口，查找失败或窗口指针为空时直接返回；因此
这条后期消息的时机有实际意义。当前 S4038/S8383 数据建立、S63709 控制位解除、S8825 派生
属性和 S55735 移交完成不能替代它的已确认通知。缺失 S63789 是有静态调用链及两份官服序列
支持的修复候选；在本地 HUD 复测通过前仍不称其为已完整解释所有占位显示的根因。

## World S63789 与初始化后的请求

注册 `0x14119810B` 的 base ID 为 63789，`0x141198124` 写入 `word_141F5F300`。
stub vtable `0x141592188` 的 factory 为 `0x141185FB0`，实际消息 vtable 为 `0x141590E10`。
读取器 adjuster `0x141192338` → `0x141192350` 按以下格式读取，消息 body 无 stage 字节：

| 字段 | 线格式 |
| --- | --- |
| 外层条目数 | u32 |
| 每条 key | u16 |
| 每条 value 数量 | u16 |
| 每个 value | u32 原始位模式 |

handler `0x1411A28C0` 在连接对象 `qword_141F5DF88+8` 有效时调用 primary bridge +1616 → `0x14040CDA0`。
桥先用 `0x141079FA0` 清空全局 map，再逐条用 `0x14107A200` 写入每条的首个值，空 value
集合按零处理。它与 S60647 stage 2 使用同一全局能力对象，而非独立 HUD 数据或增量表。
桥在 `0x14040D0C7` 设事件 1004、`0x14040D0D9` 调 `0x14054CCF0`，目标名称对象
`Buf1_2` 由 `0x1401DD602` 初始化为 `MiniInfoCharacter`。

S8383 结束处理 `0x141082E10` 在 `0x141082F53` 调 own-player/UI 激活槽之后，自动构造两条
独立 World 请求。C22971 的 getter `0x140380598` 读取 `word_14174C718`，注册
`0x141196948`；构造使用 vtable `0x1414C1380`，在 `0x1410832B4` 调 `0x14107EAC0` 发送。
C14285 的 getter `0x141085228` 读取 `word_141F5E068`，注册 `0x141197348`，构造使用
`0x14156CEC8`，在 `0x141084219` 单独调用相同 World 发送入口。二者没有业务 body 字段，
新旧官服抓包均为包含消息号的 2 字节。

两份官服序列均为 World C22971、C14285 后收到 S63789，且位于 Zone S8383 之后。
S63789 均含 214 条能力，按读取器解码严格到末尾，完整 key/value map 与此前 S60647 stage 2
相等，能力 133 均为 `[1]`。新捕获的完成 frame 为 S8383 333585 → C22971/C14285 335705 →
S63789 335712；旧参考为 820 → 828 → 837。

客户端没有显式 request/response correlation 字段；将本地已选角色 World 会话的 C22971
回应为 S63789 是按上述序列选择的本地策略，不能由相邻顺序单独证明官服一一配对。
C14285 是另一请求，当前不把它别名为能力表请求，也不猜其回应。

`GlobalPropertyPackets.InitialCapabilities()` 编码最小完整表 `{133: [1]}`。必须保留 133=1，
因为 S63789 会清空并重建能力表，遗漏会使 Dress/Slot6..10 wrapper 回到零能力路径，重新暴露
此前人物面板 null-wrapper 崩溃。其余未知官服 feature、账号或部署值不复制到本地。
协议测试验证独立 14 字节 fixture、u32/u16 两种计数宽度、多值和空集合、精确结束，以及清零
133 与超长集合的拒绝。它们验证线格式，不能证明本地 HUD 已显示正确。

## S53742 属性增量与 HUD 通知

注册顺序模拟覆盖 992 项，确认 base ID `0xD1EE` 和实际 ID 都是 **53742**，没有发生编号碰撞。
注册处 `0x14115209E` 写入全局 `word_141F5EA3C`。读取器按以下顺序读取固定 10 字节 body，
加 u16 消息号共 12 字节。

| Body 偏移 | 类型 | 消息对象偏移 | 已确认用途 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | 现有 actor ID |
| 4 | u16 | +36 | 属性编号；本地仅使用 0 |
| 6 | 4 字节整数位模式 | +40 | 增量，setter 按 int32 使用 |

handler `0x14116DC60` 调 primary bridge +680 → `0x1404100C0`。桥按 ID 查找已有 actor，
调用 actor 的 virtual +344 处理增量；找不到 actor 就不执行后续更新。匹配当前自身 actor ID 后，
桥在 `0x14041014D` 向 HUD 发送事件 1004。

当前玩家构造 `0x1403B9140` 使用 vtable `0x1414C27D0`，virtual +344 是 `0x1403CD660`。
属性编号小于 33 时，它转到 `0x1403ECF60`。**编号 0 对 PlayerData+8 的当前 HP 做加法**，
随后仅将负 HP 夹到零。这不是绝对值赋值；发送当前 HP 362 会再次加 362。
编号 1 会增加等级，编号 2 会改变基础速率，不能拿它们作为任意刷新标记。

## 本地零增量策略与验证边界

此前 `ActorStatePackets.RefreshOwnDisplay` 使用已认证角色的自身 actor ID、属性编号 0、增量 0。
本地在加载确认 C15433 后，按 S63709 → S8825 → S53742 → S55735 发送，意图让刷新读取新的
派生属性；实测没有达到目标 HUD 效果。后续能力表方案取代这条入场试探策略，S53742 编码及
增量处理语义仍可作为后续属性变化研究的已确认材料。不需要第二次 S8383。

这是利用已确认客户端增量处理器实现的本地刷新策略。参考官服已解密 stream 4 中没有 S53742，
不能称其为官服入场必发消息或把零增量当作官服原始行为。参考 PCAP SHA-256 为
`7b22b264666e499c141fdf15f2ff1c015a43d001d33e5be0ba0fe7a8f9878bce`。

刷新函数的 `0x1406317BB` 会取 `min(当前 HP, 最大 HP)`，随后夹负显示值到零。
因此当前本地 362/351 快照按该函数预计在 HUD 显示 351/351；人物面板仍可显示 362/351。
这是刷新函数作用于目标控件时的静态规则；最初零增量方案未实现，补齐面板资源编号后用户已确认HUD正常，
但本轮没有另外读取或要求用户报告精确的HP数字。
这只是 HUD 的显示规则，不能泛称所有界面都会夹取 HP，也不应重置 SQLite 中已经保存的 HP。

22:08 统一检查后的本轮复测中，用户明确反馈“左上角仍不行”。据此记录 HUD 修复未通过真实
客户端验证；不能把零增量消息的协议测试通过写成姓名、职业、等级和 HP 已显示正确。
S53742 是否在当时本地时序中满足全部条件尚未证实；后来 S63789 通知与缺失的 S4038 面板编号一起补齐后，
用户已确认HUD显示正常。
该消息也不代表战斗增减 HP、广播、属性持久化或所有属性编号已经实现。

## 地址与原始证据

| VA | RVA | 用途 |
| --- | --- | --- |
| `0x14115209E` | `0x115209E` | S53742 注册 |
| `0x141136F60` | `0x1136F60` | u32/u16/u32 读取器 |
| `0x14116DC60` | `0x116DC60` | 处理器与 primary bridge +680 |
| `0x1404100C0` | `0x4100C0` | actor 属性增量与自身 HUD 通知 |
| `0x1403CD660` | `0x3CD660` | 自身 actor virtual +344 |
| `0x1403ECF60` | `0x3ECF60` | 编号 0 的当前 HP 增量 |
| `0x14062E5B0` | `0x62E5B0` | HUD 事件分派 |
| `0x140630960` | `0x630960` | HUD 姓名、等级与 HP 刷新 |
| `0x14056DDE0` | `0x56DDE0` | UI 路由与缺失窗口返回 |
| `0x14062B5E0` | `0x62B5E0` | HUD 控件建立 |
| `0x14040AA90` | `0x40AA90` | 玩家建立与 GameUI 加载时序 |
| `0x140583D90` | `0x583D90` | GameUI 加载，不补发 HUD 1004 |
| `0x140418DF0` | `0x418DF0` | 早期 S60647 stage 2，能力表替换，无 HUD 1004 |
| `0x14119810B` | `0x119810B` | 后期 World S63789 注册 |
| `0x141192350` | `0x1192350` | S63789 能力表读取器 |
| `0x1411A28C0` | `0x11A28C0` | S63789 handler → primary +1616 |
| `0x14040CDA0` | `0x40CDA0` | 能力表替换及 MiniInfoCharacter 1004 |
| `0x1410832B4` | `0x10832B4` | S8383 激活后 C22971 World 发送 |
| `0x141084219` | `0x1084219` | 独立 C14285 World 发送 |

原始材料位于 `work/exports/18.0.1.58_21b311448cd9/`：
`hud-hp-delta-actual-id.json`、`hud-hp-delta-reader.json`、`hud-hp-delta-reader-*.json`、
`hud-hp-delta-official-safe.json`，以及 `self-hud-bridge-0x1404100C0.json`、
`self-hud-actor-property-setter344.json`、`self-hud-actor-property-low33.json`、
`self-hud-ui-event-router.json`、`self-hud-life-*`、`self-hud-game-ui-init-*` 和
`self-hud-refresh-summary.json`。本轮新增 `alignment-hud-input-sample.json`、
`alignment-hud-capability-late-63789-registration.json`、
`alignment-hud-capability-late-0x141192350.json`、`alignment-hud-capability-late-handler.json`、
`alignment-hud-22971-final-init-caller.json`、`alignment-hud-14285-final-init-caller.json` 和
`alignment-hud-requests-registration-asm.json`。私有原始资料不进入 Git。

安全对照保存为新捕获 `decryption/alignment-hud-properties-safe.json` 与
`alignment-hud-sequence-and-stats-safe.json`，仅输出白名单计数、frame、字段比较和初始属性。
新参考 PCAP SHA-256 为 `7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`，
World stream 2467、Zone stream 2477；旧参考 World stream 3、Zone stream 4。两份捕获均为
同一 `.58` 客户端样本，文件哈希不代表受保护运行进程模块哈希已读取。

相关边界见 [初始属性](../character/initial-character-profile.md)、[派生属性基线](../character/derived-stats-baseline.md)及
[场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)。统一检查与实机结果分别记录如下。

2026-10-07 22:08 的 `uv run --frozen task check` 全部通过，共 14 组 C# 测试，
另含 pre-commit、Python、RC4、解密和转储检查；记录为 `work/tmp/hud-jump-check.log`。
新增回归验证 S4480 跳跃登记、S8825 后一次零增量 HUD 刷新、
认证角色绑定的起跳响应及未知技能拒绝，原有移动/背包流程继续通过。
随后本轮真实客户端反馈左上角仍未修好；这一失败不抹除上述工具及合成回归通过的记录，
也不能由这些检查推出 HUD 界面修复成功。跳跃实测边界另见 [地面跳跃协议](../../snapshots/20261016/protocols/jumping.md)。

2026-10-07 23:43 统一 `uv run --frozen task check` 通过，共 17 组 C# 测试，记录为
`work/tmp/official-alignment-check.log`。World 已选角色会话对 C22971 严格检查空 body，
每次选择一次返回 S63789；C14285 仅严格消费空 body，不别名为能力请求。
Zone 入场零 S53742 试探发送已移除。新增能力表 codec 及 TCP 时序验证通过，但23:50–23:51
复测仍失败。随后定位面板编号缺项，00:05 的统一检查17组通过，记录为 `work/tmp/hud-panel-id-check.log`；
00:06 重开本地服与游戏后，00:09 用户已确认左上角姓名、职业、等级、血量正常。
