# 自角色 HUD 面板资源前置条件

状态：已通过 `.58` IDA MCP、完整官服 S4038 解码与客户端 C_Panel 资料确认，HUD 刷新需要有效的面板资源 ID。
此前本地 S4038 对应字段为零，查询失败会在姓名、等级和 HP 更新之前返回。
现已加入 `HudPanelId=1` 并保留旧角色 JSON 兼容；2026-10-08 00:05 统一检查通过，00:09 用户确认姓名、职业、等级和血量均已正常显示。

样本为 Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，基址 `0x140000000`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
以下地址均为该样本 VA。相关分析先执行 `uv run --frozen task ida:check`，再仅经
`http://127.0.0.1:13336/mcp` 查询并核对输入哈希；本文整理既有 MCP 和安全解码输出，没有新增 IDA 查询。

## 已确认的字段与因果链

S4038 reader `0x1411308B0` 读取消息对象的三个相邻 u16 字段 +840、+842、+844。
**这些是客户端对象偏移，不是固定的网络载荷偏移**；前面的字符串和集合使 wire 位置可变。
完整读器将 +844 经初始化状态复制到自身玩家数据，HUD 随后用它查询静态面板资源。

| 步骤 | 地址或偏移 | 已确认行为 |
| --- | --- | --- |
| 消息读取 | `0x1411308B0`，S4038 对象 +844 | 读取 u16 面板选择值 |
| 初始化复制 | `0x141086DC0` 的 `0x1410876C8` | 将消息 +844 复制到 init+820 |
| 自身玩家建立 | `0x1403C3970` 的 `0x1403C508D` | 将 init+820 写入 PlayerData+3210 |
| HUD 取值 | `0x1406311FF` | `movsx` 读取 PlayerData+3210 的 signed16 值 |
| 资源查询 | `0x140631207` → `0x1411DC130` | 调资料管理器 vtable `0x1415952E8` 的 +2032 槽 |
| 查询失败 | `0x140631210` | null 时直接跳到返回路径，尚未写姓名、等级和 HP 控件 |

`0x1411DC130` 查资料管理器 +`0x2FC0` 的 C_Panel map；找不到 ID 时返回
资料管理器 +`0x2FD0` 的 fallback。构造函数 `0x1411AB730` 将该 fallback 初始化为 null。
因此当前缺项 0 并不是“使用默认面板”，而是使这条已确认刷新链提前退出。
即使 S63789 或 S53742 已通知 HUD，缺少此资源仍可保留布局中的占位姓名、等级和 HP。

## 官服与静态资源交叉验证

两轮官服 S4038 均完整解码到末尾，body 为 536 字节；安全提取仅保留相邻字段和集合计数：

| 参考 | stream / 完成帧 | 对象 +840 | 对象 +842 | 对象 +844 |
| --- | --- | --- | --- | --- |
| 17:49 参考 | 4 / 787 | 0 | 8 | 1 |
| 22:26 玩法参考 | 2477 / 332635 | 0 | 8 | 1 |

两份样本中，这三项的实际 body 偏移分别为 500、502、504。
**+842 的 8 与 +844 的 1 是不同字段**；本轮只补 +844，不把邻项 8 改成面板 ID，也不据此复制其未知语义。

同客户端解出的 `C_Panel.ini` 含 329 项，SHA-256
`ae831e6d6f3c29ad6f5dc40633658eff674eaa3ae0889681b94b9e4f0c21efc3`。
ID 0 不存在；ID 1 的资源名称为 `panel0000`，表内名称为“預設面板”、描述为“角色初始預設面板”。
选用 1 有官服字段与客户端公开预设定义共同支持，没有构造不存在的资源 ID。

## 已实现修复与时序边界

`CharacterInitialProfile.HudPanelId` 的属性初始值为 1。
旧 SQLite `profile_json` 没有该成员时，反序列化保留初始值；不会为了补字段重建角色，
也不会重置已有等级、HP 或扩展属性。`ZoneCharacterPackets.State` 将其写入第三个相邻 u16，
即 S4038 对象 +844 对应位置，并拒绝显式零值。

此前失败轮日志归档为 `work/captures/20261007/local-hud-refresh2-235704-930/`。
服务端日志确认 World C22971 已收到、S63789 已发出，其发送早于 C15433 / MigrationDone；
这一本地发送顺序本身不能证明刷新被丢弃。MCP 已确认 S8383 激活同步建立玩家与 GameUI，
HUD 控件绑定完成并发布到窗口 map 后才构造 C22971。1004 事件同步分派，没有可见性、
布局完成或 C15433 等待分支；找不到窗口实例才直接返回，亦不排队重试。

S55735 的 `0x14040EDE8` 处 1004 通知目标是 `QuestAutoNotifyWnd`，并非 `MiniInfoCharacter`。
因此本轮不增加猜测性的延时、重复 S8383 或反复通知来掩盖缺失的静态资源字段。
World S63789 的能力表与其保留的 capability 133=1 仍是独立要求，不等同于这里的 panel ID 1。
原有通知和 HP 增量语义见 [HUD 刷新](self-hud-refresh.md)。

## 验证与后续边界

2026-10-08 00:05 的 `uv run --frozen task check` 全部通过，共 17 组 C# 测试，
记录为 `work/tmp/hud-panel-id-check.log`。
新增独立测试核对本地空集合下最后 12 字节的边界、第三个 u16 为面板 ID、替换为 2 的编码位置、
零值拒绝，以及旧 JSON 缺项时补 1 且保持既有进度。原有 TCP、协议及辅助工具检查继续通过。

2026-10-08 00:09 用户明确确认运行副本的姓名、职业、等级和血量“已正常”，本轮 HUD 显示已通过实机验收。
成功日志归档为 `work/captures/20261008/local-hud-success-001135-714/`。
字段来源、静态查询失败条件、修复编码与显示结果均已有对应证据；HP 显示夹取不代表战斗数学已完成，
也不能宣称任意非零 panel ID 都有效。后续面板切换、资源授权和非预设面板的持久化规则尚未研究。

原始与安全证据位于 `work/exports/18.0.1.58_21b311448cd9/`：

- `hud-failure2-4038-panel-safe.json`：两轮完整 S4038 的相邻字段、wire 位置及严格结束验证。
- `hud-failure2-self-panel-copy.json`：init+820 → PlayerData+3210 的建立路径。
- `hud-failure2-lookup-final-summary.json`、`hud-failure2-lookup-manager-slot2032.json`：C_Panel map、fallback 与 HUD null-return 分支。
- `hud-failure2-lookup-panel-data/summary.json`、`hud-failure2-lookup-panel-data/C_Panel.ini`：同样本的面板定义；原文只留忽略目录。
- `hud-failure2-timing-confirmed-summary.json`：同步绑定、C22971 顺序与事件路由边界。
- `hud-failure2-wire-final-crosscheck.json`：S63789 / S53742 消息号与读器边界复核，未以 wire 猜测替代面板字段证据。

本文不保存原始账号、角色身份、ticket、密钥或完整官服私有载荷。
